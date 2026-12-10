using System;
using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>依頼 (納品・生産) と到達チャレンジ (第5弾、Issue #44)。</summary>
    public class QuestTests
    {
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true };

        private static GameState RoundTrip(GameState s)
            => SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(SaveFormat.ToData(s), Opts), Opts));

        /// <summary>チュートリアルを終えた惑星0の新しいデータ。</summary>
        private static GameState Fresh(int ores = 1)
        {
            var s = TestWorld.Empty(0, ores);
            s.TutorialStep = TutorialStep.Done;
            return s;
        }

        private static Quest Make(QuestKind kind, ResourceId target, double amount, double credits = 100)
            => new Quest { Kind = kind, Target = target, Amount = amount, RewardCredits = credits };

        // ---- 生成の条件 ----

        [Fact]
        public void Board_StaysClosed_DuringTutorial()
        {
            var s = TestWorld.Empty();
            s.TutorialStep = TutorialStep.FirstSmelt;
            Assert.Equal(0, Quests.EnsureBoard(s));
            Assert.Empty(s.Quests);
            s.TutorialStep = TutorialStep.Done;
            Assert.Equal(Quests.BoardSize, Quests.EnsureBoard(s));
            Assert.Equal(3, s.Quests.Count);
        }

        [Fact]
        public void EarlyQuests_UseOnlyObtainableResources_AndLightAmounts()
        {
            for (int serial = 0; serial < 200; serial++)
            {
                var s = Fresh();
                s.QuestSerial = serial;
                Quests.EnsureBoard(s);
                foreach (var q in s.Quests)
                {
                    Assert.True(ResourceAvailability.IsObtainable(s, q.Target), $"{q.Target} は手に入らない");
                    var def = ResourceCatalog.All[q.Target];
                    Assert.True(Quests.KindAllows(q.Kind, def.Tier));
                    // 序盤 (進行度 0) は 120 Cr ぶん前後: 鉄鉱石 120 個・鉄 30 個・鉄板 15 個くらい
                    Assert.InRange(q.Amount * def.SellPrice, 50, 200);
                    Assert.InRange(q.RewardCredits, def.SellPrice * q.Amount * 1.5 - 10, def.SellPrice * q.Amount * 2.5 + 10);
                }
                // 同じ依頼は並ばない
                Assert.Equal(s.Quests.Count, s.Quests.Select(q => (q.Kind, q.Target)).Distinct().Count());
            }
        }

        [Fact]
        public void Deliver_AsksOnlyForRawAndMaterials_Produce_NeverAsksForRawOres()
        {
            var s = Fresh(6);
            s.TotalPartsProduced = FactorySim.AssemblerUnlockParts; // 組立機を置ける = 製品も候補になる
            // 納品は原料・素材だけ (部品は船のラインの材料なので渡さない。製品は自動で出荷される)
            Assert.All(Quests.Candidates(s, QuestKind.Deliver), r => Assert.Contains(ResourceCatalog.All[r].Tier, new[] { ResourceTier.Raw, ResourceTier.Material }));
            Assert.Contains(Quests.Candidates(s, QuestKind.Deliver), r => ResourceCatalog.All[r].Tier == ResourceTier.Material);
            Assert.Contains(Quests.Candidates(s, QuestKind.Produce), r => ResourceCatalog.All[r].Tier == ResourceTier.Part);
            Assert.DoesNotContain(Quests.Candidates(s, QuestKind.Produce), r => ResourceCatalog.All[r].Tier == ResourceTier.Raw);
            Assert.Contains(Quests.Candidates(s, QuestKind.Produce), r => ResourceCatalog.All[r].Tier == ResourceTier.Product);
        }

        [Fact]
        public void Amounts_ScaleWithProgress()
        {
            var early = Fresh();
            var late = Fresh(6);
            late.TotalPartsProduced = FactorySim.AssemblerUnlockParts;
            late.BeltTransport = true;
            Assert.Equal(0, Quests.Level(early));
            Assert.Equal(8, Quests.Level(late));
            Assert.True(Quests.ValueBudget(Quests.Level(late)) > 15 * Quests.ValueBudget(Quests.Level(early)));
            Assert.Equal(Quests.MaxLevel, Quests.Level(new GameState { PlanetIndex = 9, OresUnlocked = 9, TotalPartsProduced = 1e6, BeltTransport = true }));
        }

        [Fact]
        public void Generation_IsDeterministic_PerSerial()
        {
            var a = Fresh(); var b = Fresh();
            Quests.EnsureBoard(a); Quests.EnsureBoard(b);
            Assert.Equal(a.Quests.Select(q => (q.Kind, q.Target, q.Amount, q.RewardCredits)), b.Quests.Select(q => (q.Kind, q.Target, q.Amount, q.RewardCredits)));
            Assert.Equal(3, a.QuestSerial);
        }

        [Fact]
        public void NiceAmount_RoundsToFriendlySteps()
        {
            Assert.Equal(7, Quests.NiceAmount(7.2, 5));
            Assert.Equal(5, Quests.NiceAmount(0.3, 5));
            Assert.Equal(1, Quests.NiceAmount(0.3, 1));
            Assert.Equal(35, Quests.NiceAmount(33, 5));
            Assert.Equal(130, Quests.NiceAmount(133, 5));
            Assert.Equal(450, Quests.NiceAmount(461, 5));
        }

        // ---- 進み具合 (生産は受注後のみ) ----

        [Fact]
        public void Produce_CountsOnlyAfterAccepting()
        {
            var s = Fresh();
            s.Add(ResourceId.IronOre, 10_000);
            TestWorld.Comb(s, new[] { (FacilityKind.Smelter, ResourceId.Iron, 1) });
            for (int i = 0; i < 60; i++) FactorySim.Tick(s, 1.0); // 受注前に作った鉄 (数えない)
            Assert.True(s.Get(ResourceId.Iron) > 10);
            s.Quests.Add(Make(QuestKind.Produce, ResourceId.Iron, 20));
            Assert.Equal(0, s.Quests[0].Progress);
            for (int i = 0; i < 40; i++) FactorySim.Tick(s, 1.0); // 0.25/秒 x 40 秒 = 10 個
            Assert.Equal(10, s.Quests[0].Progress, 3);
            Assert.Empty(Quests.CompleteReady(s));
        }

        [Fact]
        public void Produce_CountsStockInCollectionPoint_AndCompletesOnce()
        {
            var s = Fresh();
            s.Add(ResourceId.IronOre, 10_000);
            TestWorld.Comb(s, new[] { (FacilityKind.Smelter, ResourceId.Iron, 1) }, connect: false); // 収取場所に貯まる
            s.Quests.Add(Make(QuestKind.Produce, ResourceId.Iron, 5, credits: 70));
            for (int i = 0; i < 30; i++) FactorySim.Tick(s, 1.0);
            Assert.Equal(5, s.Quests[0].Progress, 6); // 必要数で頭打ち
            double cr = s.Credits;
            var done = Quests.CompleteReady(s);
            Assert.Single(done);
            Assert.Equal(cr + 70, s.Credits);
            Assert.Equal(1, s.QuestsCompleted);
            Assert.Single(s.Quests); // 補充された
            Assert.NotSame(done[0], s.Quests[0]);
            Assert.Empty(Quests.CompleteReady(s));
            Assert.Equal(1, s.QuestsCompleted);
        }

        [Fact]
        public void Produce_IgnoresOtherResources()
        {
            var s = Fresh();
            s.Quests.Add(Make(QuestKind.Produce, ResourceId.IronPlate, 5));
            Quests.OnProduced(s, ResourceId.Iron, 100);
            Assert.Equal(0, s.Quests[0].Progress);
        }

        // ---- 納品の在庫チェック ----

        [Fact]
        public void Deliver_NeedsFullStock_AndShowsShortfall()
        {
            var s = Fresh();
            s.Quests.Add(Make(QuestKind.Deliver, ResourceId.Iron, 30, credits: 200));
            s.Add(ResourceId.Iron, 12);
            Assert.False(Quests.CanDeliver(s, 0));
            Assert.Equal(18, Quests.Shortfall(s, s.Quests[0]));
            Assert.Null(Quests.TryDeliver(s, 0));
            Assert.Equal(12, s.Get(ResourceId.Iron));

            s.Add(ResourceId.Iron, 20);
            Assert.True(Quests.CanDeliver(s, 0));
            Assert.Equal(0, Quests.Shortfall(s, s.Quests[0]));
            var q = Quests.TryDeliver(s, 0);
            Assert.NotNull(q);
            Assert.Equal(2, s.Get(ResourceId.Iron), 6);
            Assert.Equal(200, s.Credits);
            Assert.Single(s.Quests);
            Assert.Equal(1, s.QuestsCompleted);
        }

        [Fact]
        public void Deliver_OutOfRange_DoesNothing()
        {
            var s = Fresh();
            Assert.Null(Quests.TryDeliver(s, 0));
            Assert.Null(Quests.TryDeliver(s, -1));
        }

        // ---- 報酬 ----

        [Fact]
        public void Reward_GrantsOrnamentAndGauge()
        {
            var s = Fresh();
            var o = new Ornament(OrnamentRarity.Rare, FacilityKind.Smelter);
            var q = new Quest { Kind = QuestKind.Deliver, Target = ResourceId.Iron, Amount = 1, RewardCredits = 50, RewardOrnament = o.Code, RewardGaugeSeconds = 240 };
            s.RewardGaugeSeconds = PlayBoost.GaugeFullSeconds - 100;
            Quests.GrantReward(s, q);
            Assert.Equal(50, s.Credits);
            Assert.Equal(1, Ornaments.Count(s, o));
            Assert.True(s.HasFoundOrnament);
            Assert.Equal(PlayBoost.GaugeFullSeconds, s.RewardGaugeSeconds); // 満タンで止まる
        }

        [Fact]
        public void Reward_ExtrasFollowTheRule_OverManyQuests()
        {
            int orn = 0, rare = 0, gauge = 0, n = 0;
            var s = Fresh(4);
            for (int i = 0; i < 2000; i++)
            {
                var q = Quests.Generate(s, new Random(i));
                n++;
                if (q.RewardOrnament >= 0)
                {
                    orn++;
                    Assert.Equal(0, q.RewardGaugeSeconds); // 装飾品とゲージは同時に付かない
                    var o = Ornament.FromCode(q.RewardOrnament);
                    Assert.NotEqual(OrnamentRarity.Epic, o.Rarity);
                    if (o.Rarity == OrnamentRarity.Rare) rare++;
                }
                if (q.RewardGaugeSeconds > 0) { gauge++; Assert.Equal(240, q.RewardGaugeSeconds); }
            }
            Assert.InRange(orn / (double)n, 0.09, 0.15);
            Assert.InRange(rare / (double)orn, 0.1, 0.32);
            Assert.InRange(gauge / (double)n, 0.18, 0.26); // 0.88 x 0.25 = 0.22
        }

        // ---- 見送る (クールタイム) ----

        [Fact]
        public void Reroll_HasTenMinuteCooldown_ThatTicksDown()
        {
            var s = Fresh();
            Quests.EnsureBoard(s);
            var before = s.Quests[1];
            Assert.True(Quests.TryReroll(s, 1));
            Assert.NotSame(before, s.Quests[1]);
            Assert.Equal(3, s.Quests.Count);
            Assert.False(Quests.CanReroll(s));
            Assert.False(Quests.TryReroll(s, 0));
            Assert.Equal("10:00", Quests.CooldownText(s));
            FactorySim.Tick(s, 599);
            Assert.False(Quests.CanReroll(s));
            FactorySim.Tick(s, 1);
            Assert.True(Quests.CanReroll(s));
        }

        // ---- 脱出 ----

        [Fact]
        public void Escape_RegeneratesQuests_KeepsChallenges()
        {
            var s = Fresh();
            Quests.EnsureBoard(s);
            s.Quests[0].Progress = 1;
            s.QuestRerollCooldown = 300;
            s.ChallengesReached.Add(Challenges.Taps1K);
            s.ChallengesClaimed.Add(Challenges.Collect10);
            s.ShippedRocketParts = 1e9; s.ShippedHullPanels = 1e9;
            Assert.True(FactorySim.CanEscape(s));
            FactorySim.Escape(s);
            Assert.Equal(1, s.PlanetIndex);
            Assert.Equal(3, s.Quests.Count);
            Assert.All(s.Quests, q => Assert.Equal(0, q.Progress));
            Assert.Equal(0, s.QuestRerollCooldown);
            Assert.Contains(Challenges.Taps1K, s.ChallengesReached);
            Assert.Contains(Challenges.Collect10, s.ChallengesClaimed);
            // 惑星1の進行度 (惑星1 + 鉱石6種 + 組立機は解放済みのまま) で作る
            Assert.True(Quests.Level(s) >= 6);
        }

        // ---- チャレンジ ----

        [Fact]
        public void Challenges_HaveUniqueIds_AndRewards()
        {
            Assert.Equal(15, Challenges.All.Count);
            Assert.Equal(15, Challenges.All.Select(c => c.Id).Distinct().Count());
            Assert.All(Challenges.All, c => Assert.False(string.IsNullOrEmpty(Challenges.RewardText(c))));
            // 開拓データは節目に少量だけ
            Assert.Equal(10, Challenges.All.Sum(c => c.RewardFrontier));
        }

        [Fact]
        public void Challenge_LatchesWhenReached_AndClaimsOnce()
        {
            var s = Fresh();
            s.TotalTaps = 999;
            Assert.DoesNotContain(Challenges.Check(s), c => c.Id == Challenges.Taps1K);
            s.TotalTaps = 1000;
            var reached = Challenges.Check(s);
            Assert.Contains(reached, c => c.Id == Challenges.Taps1K);
            Assert.Empty(Challenges.Check(s)); // 二度は出ない
            Assert.Equal(1, Challenges.ClaimableCount(s));

            Assert.True(Challenges.TryClaim(s, Challenges.Taps1K, out var orn));
            Assert.Null(orn);
            Assert.Equal(1000, s.Credits);
            Assert.False(Challenges.TryClaim(s, Challenges.Taps1K, out _));
            Assert.Equal(1000, s.Credits);
            Assert.False(Challenges.TryClaim(s, Challenges.Taps10K, out _)); // 未達成は受け取れない
        }

        [Fact]
        public void Challenge_ShipPercent_StaysReached_AfterEscape()
        {
            var s = Fresh();
            s.PlanetShipBase = 100; s.PlanetExclusiveShare = 0.3;
            s.ShippedRocketParts = 1e9; s.ShippedHullPanels = 1e9;
            Challenges.Check(s);
            Assert.Contains(Challenges.Ship75, s.ChallengesReached);
            FactorySim.Escape(s);
            Assert.True(FactorySim.DevelopmentRate(s) < 0.01);
            Challenges.Check(s);
            Assert.True(Challenges.CanClaim(s, Challenges.Find(Challenges.Ship75)));
            double fd = s.FrontierData;
            Assert.True(Challenges.TryClaim(s, Challenges.Ship75, out _));
            Assert.Equal(fd + 5, s.FrontierData);
        }

        [Fact]
        public void Challenge_OrnamentReward_UsesItsRarity_AndGaugeFills()
        {
            var s = Fresh();
            s.QuestsCompleted = 50;
            Challenges.Check(s);
            Assert.True(Challenges.TryClaim(s, Challenges.Quests50, out var o));
            Assert.Equal(OrnamentRarity.Epic, o.Value.Rarity);
            Assert.Equal(1, Ornaments.Count(s, o.Value));
            Assert.Equal(15000, s.Credits);

            s.ShippedProductsAllTime = 1000;
            Challenges.Check(s);
            Assert.True(Challenges.TryClaim(s, Challenges.Products1K, out _));
            Assert.True(PlayBoost.GaugeFull(s));
        }

        [Fact]
        public void Collect_And_Belt_FeedChallenges()
        {
            var s = Fresh();
            s.Add(ResourceId.IronOre, 10_000);
            var cell = TestWorld.Comb(s, new[] { (FacilityKind.Smelter, ResourceId.Iron, 1) }, connect: false)[0];
            FactorySim.Tick(s, 10);
            Assert.True(Collection.Collect(s, cell) > 0);
            Assert.Equal(0, Collection.Collect(s, cell)); // 空の受け取りは数えない
            Assert.Equal(1, s.CollectCount);
            Assert.False(s.BeltDelivered);

            var t = Fresh();
            t.Add(ResourceId.IronOre, 10_000);
            TestWorld.Comb(t, new[] { (FacilityKind.Smelter, ResourceId.Iron, 1) }); // ベルトでつながっている
            FactorySim.Tick(t, 1);
            Assert.True(t.BeltDelivered);
            Assert.Contains(Challenges.Check(t), c => c.Id == Challenges.BeltFirst);
        }

        // ---- セーブと移行 ----

        [Fact]
        public void Save_RoundTrips_QuestsAndChallenges()
        {
            var s = Fresh();
            Quests.EnsureBoard(s);
            s.Quests[0] = new Quest { Kind = QuestKind.Produce, Target = ResourceId.IronPlate, Amount = 15, Progress = 4.5, RewardCredits = 270, RewardOrnament = new Ornament(OrnamentRarity.Rare).Code };
            s.QuestRerollCooldown = 123;
            s.QuestsCompleted = 7; s.CollectCount = 42; s.BeltDelivered = true;
            s.ChallengesReached.Add(Challenges.Collect10); s.ChallengesClaimed.Add(Challenges.Collect10);
            var back = RoundTrip(s);
            Assert.Equal(3, back.Quests.Count);
            var q = back.Quests[0];
            Assert.Equal((QuestKind.Produce, ResourceId.IronPlate, 15.0, 4.5, 270.0), (q.Kind, q.Target, q.Amount, q.Progress, q.RewardCredits));
            Assert.Equal(s.Quests[0].RewardOrnament, q.RewardOrnament);
            Assert.Equal(s.Quests[1].Target, back.Quests[1].Target);
            Assert.Equal(123, back.QuestRerollCooldown);
            Assert.Equal(s.QuestSerial, back.QuestSerial);
            Assert.Equal((7L, 42L, true), (back.QuestsCompleted, back.CollectCount, back.BeltDelivered));
            Assert.Contains(Challenges.Collect10, back.ChallengesClaimed);
            Assert.Equal(12, SaveFormat.ToData(back).version);
        }

        [Fact]
        public void Save_DropsBrokenQuests()
        {
            var d = SaveFormat.ToData(Fresh());
            d.quests.Add(new QuestEntry { kind = 5, target = 0, amount = 10 });
            d.quests.Add(new QuestEntry { kind = 0, target = 9999, amount = 10 });
            d.quests.Add(new QuestEntry { kind = 0, target = (int)ResourceId.Iron, amount = double.NaN });
            d.quests.Add(new QuestEntry { kind = 1, target = (int)ResourceId.Iron, amount = 10, progress = 50, rewardOrnament = 999 });
            d.questRerollCooldown = 1e9;
            var s = SaveFormat.FromData(d);
            Assert.Single(s.Quests);
            Assert.Equal(10, s.Quests[0].Progress);
            Assert.Equal(-1, s.Quests[0].RewardOrnament);
            Assert.Equal(Quests.RerollCooldownSeconds, s.QuestRerollCooldown);
        }

        [Fact]
        public void Migration_FromV11_MarksChallengesFromCurrentTotals_Unclaimed()
        {
            var old = Fresh();
            old.TotalTaps = 12_000;
            old.ShippedProductsAllTime = 1500;
            old.TotalPartsProduced = 600;
            var d = SaveFormat.ToData(old);
            d.version = 11;
            d.quests.Clear(); d.challengesReached.Clear(); d.challengesClaimed.Clear();
            var s = SaveFormat.FromData(d);
            foreach (var id in new[] { Challenges.Taps1K, Challenges.Taps10K, Challenges.Products100, Challenges.Products1K })
            {
                Assert.Contains(id, s.ChallengesReached);
                Assert.True(Challenges.CanClaim(s, Challenges.Find(id)));
            }
            Assert.DoesNotContain(Challenges.Products10K, s.ChallengesReached);
            Assert.DoesNotContain(Challenges.Ship25, s.ChallengesReached); // 惑星0で完成度0%
            Assert.DoesNotContain(Challenges.Collect10, s.ChallengesReached); // 受け取り回数は 0 から
            Assert.Empty(s.ChallengesClaimed);
            Assert.Empty(s.Quests);
            Assert.Equal(3, Quests.EnsureBoard(s)); // 依頼は新しく作る
        }

        [Fact]
        public void Migration_FromV11_EscapedData_HasShipChallengesReached()
        {
            var old = TestWorld.Empty(2, 8);
            old.EscapeCount = 2;
            old.BeltTransport = true;
            TestWorld.Comb(old, new[] { (FacilityKind.Smelter, ResourceId.Iron, 1) });
            var d = SaveFormat.ToData(old);
            d.version = 11;
            var s = SaveFormat.FromData(d);
            Assert.Contains(Challenges.Ship25, s.ChallengesReached);
            Assert.Contains(Challenges.Ship50, s.ChallengesReached);
            Assert.Contains(Challenges.Ship75, s.ChallengesReached);
            Assert.True(s.BeltDelivered);
            Assert.Contains(Challenges.BeltFirst, s.ChallengesReached);
        }

        [Fact]
        public void Clone_CopiesQuestsDeeply()
        {
            var s = Fresh();
            Quests.EnsureBoard(s);
            s.ChallengesReached.Add(Challenges.Taps1K);
            var c = s.Clone();
            c.Quests[0].Progress = 99;
            c.ChallengesReached.Add(Challenges.Taps10K);
            Assert.Equal(0, s.Quests[0].Progress);
            Assert.DoesNotContain(Challenges.Taps10K, s.ChallengesReached);
            Assert.Equal(s.QuestSerial, c.QuestSerial);
        }

        // ---- 文言 ----

        [Fact]
        public void Texts()
        {
            var s = Fresh();
            var q = Make(QuestKind.Deliver, ResourceId.Iron, 30, credits: 1200);
            q.RewardGaugeSeconds = 240;
            s.Add(ResourceId.Iron, 12.7);
            Assert.Equal("鉄を 30 個納品", Quests.Title(q));
            Assert.Equal("12 / 30", Quests.ProgressText(s, q));
            Assert.Equal("+1,200 Cr ・ ゲージ +20%", Quests.RewardText(q));
            Assert.Equal("依頼達成！「鉄を 30 個納品」  +1,200 Cr", Quests.BannerText(new[] { q }));
            Assert.Equal("鉄板を 15 個生産", Quests.Title(Make(QuestKind.Produce, ResourceId.IronPlate, 15)));
            Assert.Equal("+3,000 Cr ・ レアの装飾品", Challenges.RewardText(Challenges.Find(Challenges.Quests10)));
        }

        [Fact]
        public void MostAdvanced_PicksHighestRatio()
        {
            var s = Fresh();
            s.Quests.Add(Make(QuestKind.Deliver, ResourceId.Iron, 100));
            s.Quests.Add(Make(QuestKind.Produce, ResourceId.IronPlate, 10));
            s.Quests[1].Progress = 6;
            s.Add(ResourceId.Iron, 50);
            Assert.Same(s.Quests[1], Quests.MostAdvanced(s));
            Assert.Null(Quests.MostAdvanced(Fresh()));
        }
    }
}

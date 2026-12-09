using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>中間目標 (惑星ごとの小さな目標) と一度だけの案内。</summary>
    public class MilestoneTests
    {
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true };

        private static GameState RoundTrip(GameState s)
            => SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(SaveFormat.ToData(s), Opts), Opts));

        private static Milestone Get(GameState s, string id) => Milestones.For(s.PlanetIndex).Single(m => m.Id == id);

        // ---- 目標の並びと報酬 ----

        [Fact]
        public void Planet0_HasSevenGoals_InReachOrder()
        {
            var ids = Milestones.For(0).Select(m => m.Id).ToArray();
            Assert.Equal(new[] { Milestones.AssemblerUnlock, Milestones.OresUnlock, Milestones.FirstShipPart, Milestones.Products100,
                Milestones.Products2600, Milestones.Ship10, Milestones.Ship25 }, ids);
            Assert.Equal(14, Milestones.TotalReward(0));
            Assert.All(Milestones.For(0), m => Assert.InRange(m.StarReward, 1, 3));
        }

        /// <summary>空白を埋める目標は「追加のみ」: 元の目標の報酬は変わっていない。</summary>
        [Fact]
        public void OriginalGoals_KeepTheirRewards()
        {
            int R(int planet, string id) => Milestones.For(planet).Single(m => m.Id == id).StarReward;
            Assert.Equal(2, R(0, Milestones.AssemblerUnlock));
            Assert.Equal(2, R(0, Milestones.OresUnlock));
            Assert.Equal(1, R(0, Milestones.FirstShipPart));
            Assert.Equal(2, R(0, Milestones.Products100));
            Assert.Equal(3, R(0, Milestones.Ship25));
            Assert.Equal(2, R(1, Milestones.OresUnlock));
            Assert.Equal(1, R(1, Milestones.FirstShipPart));
            Assert.Equal(2, R(1, Milestones.FirstExclusivePart));
            Assert.Equal(1, R(1, Milestones.Products100));
            Assert.Equal(3, R(1, Milestones.Ship25));
        }

        [Fact]
        public void LaterPlanets_SwapAssemblerForExclusivePart()
        {
            for (int p = 1; p <= 5; p++)
            {
                var ids = Milestones.For(p).Select(m => m.Id).ToList();
                Assert.DoesNotContain(Milestones.AssemblerUnlock, ids);
                Assert.Contains(Milestones.FirstExclusivePart, ids);
                Assert.Equal(new[] { Milestones.OresUnlock, Milestones.FirstShipPart, Milestones.FirstExclusivePart, Milestones.Products100,
                    Milestones.Ship5, Milestones.Ship10, Milestones.Ship25 }, ids);
                Assert.Equal(12, Milestones.TotalReward(p));
                // その惑星には実際に専用部品がある
                Assert.True(PlanetSetup.ExclusiveHullPart(p).HasValue || PlanetSetup.ExclusiveRocketPart(p).HasValue);
            }
        }

        [Fact]
        public void AssemblerGoal_UsesExistingUnlockValue()
        {
            var s = TestWorld.Empty();
            Assert.Equal((0.0, FactorySim.AssemblerUnlockParts), Get(s, Milestones.AssemblerUnlock).Progress(s));
        }

        // ---- 達成の境界 (あと1個で未達成 / ちょうど / 超過) ----

        [Theory]
        [InlineData(499, false)]
        [InlineData(500, true)]
        [InlineData(731.5, true)]
        public void Assembler_Boundary(double parts, bool reached)
        {
            var s = TestWorld.Empty();
            s.TotalPartsProduced = parts;
            Milestones.CheckAndReward(s);
            Assert.Equal(reached, s.MilestonesDone.Contains(Milestones.AssemblerUnlock));
        }

        [Theory]
        [InlineData(99, false)]
        [InlineData(100, true)]
        [InlineData(250, true)]
        public void Products100_Boundary(double shipped, bool reached)
        {
            var s = TestWorld.Empty();
            s.TotalShippedProducts = shipped;
            Milestones.CheckAndReward(s);
            Assert.Equal(reached, s.MilestonesDone.Contains(Milestones.Products100));
        }

        [Theory]
        [InlineData(5, false)]
        [InlineData(6, true)]
        [InlineData(8, true)]
        public void Ores_Boundary(int ores, bool reached)
        {
            var s = TestWorld.Empty(ores: ores);
            Milestones.CheckAndReward(s);
            Assert.Equal(reached, s.MilestonesDone.Contains(Milestones.OresUnlock));
        }

        [Fact]
        public void FirstShipPart_And_Ship25_Boundary()
        {
            var s = TestWorld.Empty();
            s.ShippedRocketParts = 0.99;
            Milestones.CheckAndReward(s);
            Assert.DoesNotContain(Milestones.FirstShipPart, s.MilestonesDone);
            s.ShippedHullPanels = 0.01; // 合わせて 1 個
            Milestones.CheckAndReward(s);
            Assert.Contains(Milestones.FirstShipPart, s.MilestonesDone);

            // 完成度 25%: 惑星0は2項目の平均なので、片方を 50% にすると 25%
            var need = FactorySim.ShipRequirementBreakdown(s).First(p => p.Part == ResourceId.RocketPart).Need;
            s.ShippedHullPanels = 0;
            s.ShippedRocketParts = need * 0.5 - 1;
            Milestones.CheckAndReward(s);
            Assert.DoesNotContain(Milestones.Ship25, s.MilestonesDone);
            s.ShippedRocketParts = need * 0.5;
            Milestones.CheckAndReward(s);
            Assert.Contains(Milestones.Ship25, s.MilestonesDone);
        }

        [Fact]
        public void ExclusivePart_Boundary_OnPlanet1()
        {
            var s = TestWorld.Empty(planet: 1);
            s.ShippedColdHullPanels = 0.5;
            Milestones.CheckAndReward(s);
            Assert.DoesNotContain(Milestones.FirstExclusivePart, s.MilestonesDone);
            s.ShippedColdHullPanels = 1;
            Milestones.CheckAndReward(s);
            Assert.Contains(Milestones.FirstExclusivePart, s.MilestonesDone);
        }

        // ---- 報酬は一度だけ ----

        [Fact]
        public void Reward_GivenOnce()
        {
            var s = TestWorld.Empty();
            s.TotalPartsProduced = 600;
            var first = Milestones.CheckAndReward(s);
            Assert.Single(first);
            Assert.Equal(2, s.StarFragments);
            for (int i = 0; i < 5; i++) Assert.Empty(Milestones.CheckAndReward(s));
            s.TotalPartsProduced = 5000; // さらに増えても二度目はない
            Assert.Empty(Milestones.CheckAndReward(s));
            Assert.Equal(2, s.StarFragments);
            // セーブを往復しても二度目はない
            var back = RoundTrip(s);
            Assert.Empty(Milestones.CheckAndReward(back));
            Assert.Equal(2, back.StarFragments);
        }

        [Fact]
        public void AllPlanet0Goals_GiveTotalReward()
        {
            var s = TestWorld.Empty(ores: 6);
            var need = FactorySim.ShipRequirementBreakdown(s).Sum(p => p.Need);
            s.TotalPartsProduced = 500;
            s.ShippedRocketParts = need / 2 * 0.5;
            s.ShippedHullPanels = need / 2 * 0.5;
            s.TotalShippedProducts = need * 0.5;
            Assert.Equal(7, Milestones.CheckAndReward(s).Count);
            Assert.Equal(Milestones.TotalReward(0), s.StarFragments);
            Assert.Null(Milestones.Next(s));
            Assert.Contains("7/7 達成", Milestones.NextLine(s));
        }

        // ---- 次の目標の表示 ----

        [Fact]
        public void NextLine_ShowsRemaining()
        {
            var s = TestWorld.Empty();
            s.TotalPartsProduced = 377;
            Assert.Equal("目標 1/7: 組立機の解放まで 部品あと 123 個  ★2", Milestones.NextLine(s));
            s.TotalPartsProduced = 500;
            Milestones.CheckAndReward(s);
            // 鉱石の解放は買い物: 足りない間は次の解放までのクレジット、買えるようになったら買う場所
            s.Credits = 40;
            Assert.Equal("目標 2/7: 鉱石を6種まで解放 (次の解放まで あと 60 Cr)  ★2", Milestones.NextLine(s));
            s.Credits = OreUnlock.NextCost(s);
            Assert.Equal("目標 2/7: 鉱石を6種まで解放 (アップグレードから)  ★2", Milestones.NextLine(s));
            s.OresUnlocked = 6;
            Milestones.CheckAndReward(s);
            Assert.StartsWith("目標 3/7: 船の部品の初出荷まで あと 1 個", Milestones.NextLine(s));
        }

        [Fact]
        public void NextLine_SkipsGoalsDoneOutOfOrder()
        {
            var s = TestWorld.Empty(ores: 6); // 2番目の鉱石6種を先に達成
            Milestones.CheckAndReward(s);
            Assert.Contains(Milestones.OresUnlock, s.MilestonesDone);
            Assert.StartsWith("目標 1/7: 組立機の解放", Milestones.NextLine(s));
            Assert.Equal(1, Milestones.DoneCount(s));
        }

        // ---- 惑星ごと ----

        [Fact]
        public void Escape_SwitchesToNextPlanetGoals()
        {
            var s = TestWorld.Empty(ores: 6);
            foreach (var part in FactorySim.ShipRequirementBreakdown(s)) s.AddShipped(part.Part, part.Need);
            s.TotalShippedProducts = 3000;
            s.TotalPartsProduced = 500;
            Milestones.CheckAndReward(s);
            Assert.Equal(7, Milestones.DoneCount(s));
            Assert.True(FactorySim.Escape(s) > 0);
            Assert.Equal(1, s.PlanetIndex);
            Assert.Empty(s.MilestonesDone);
            Assert.StartsWith("目標 1/7: 鉱石を7種まで解放", Milestones.NextLine(s));
            // 組立機の解放は惑星1の目標に無いので、累計部品数が残っていても報酬は出ない
            Assert.Empty(Milestones.CheckAndReward(s));
        }

        // ---- 一度だけの案内 ----

        [Fact]
        public void Hint_GaugeFull_OnlyOnce_AcrossSave()
        {
            var s = TestWorld.Empty();
            s.RewardGaugeSeconds = PlayBoost.GaugeFullSeconds - 1;
            Assert.Null(OneTimeHints.TakeDue(s));
            s.RewardGaugeSeconds = PlayBoost.GaugeFullSeconds;
            Assert.Equal(OneTimeHints.GaugeFull, OneTimeHints.TakeDue(s));
            Assert.Null(OneTimeHints.TakeDue(s));
            var back = RoundTrip(s);
            Assert.True(OneTimeHints.Seen(back, OneTimeHints.GaugeFull));
            Assert.Null(OneTimeHints.TakeDue(back));
        }

        [Fact]
        public void Hint_StockPiling_ThresholdAndProductsExcluded()
        {
            var s = TestWorld.Empty();
            s.Add(ResourceId.RocketPart, 5000); // 製品は出荷されるので数えない
            s.Add(ResourceId.IronOre, OneTimeHints.StockPileThreshold - 1);
            Assert.Null(OneTimeHints.TakeDue(s));
            s.Add(ResourceId.IronOre, 1);
            Assert.Equal(OneTimeHints.StockPiling, OneTimeHints.TakeDue(s));
            Assert.Null(OneTimeHints.TakeDue(s));
        }

        [Fact]
        public void Hint_StockPiling_SkippedIfAutoSellAlreadyUsed()
        {
            var s = TestWorld.Empty();
            s.AutoSellKeep[ResourceId.IronOre] = 100;
            s.Add(ResourceId.Coal, 5000);
            Assert.Null(OneTimeHints.TakeDue(s));
            Assert.True(OneTimeHints.Seen(s, OneTimeHints.StockPiling));
        }

        [Fact]
        public void Hint_FirstEscape_AfterEscape_Once_AndSurvivesEscape()
        {
            var s = TestWorld.Empty();
            Assert.Null(OneTimeHints.TakeDue(s));
            foreach (var part in FactorySim.ShipRequirementBreakdown(s)) s.AddShipped(part.Part, part.Need);
            FactorySim.Escape(s);
            Assert.Equal(OneTimeHints.FirstEscape, OneTimeHints.TakeDue(s));
            var back = RoundTrip(s);
            foreach (var part in FactorySim.ShipRequirementBreakdown(back)) back.AddShipped(part.Part, part.Need);
            FactorySim.Escape(back); // 2回目の脱出
            Assert.Null(OneTimeHints.TakeDue(back));
        }

        [Fact]
        public void Migrate_V4_OnLaterPlanet_DoesNotShowFirstEscapeHint()
        {
            const string json = "{\"version\":4,\"gridSize\":5,\"planetIndex\":2,\"facilities\":[],\"veins\":[]}";
            var s = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opts));
            Assert.True(OneTimeHints.Seen(s, OneTimeHints.FirstEscape));
            Assert.Empty(s.MilestonesDone);
            const string json0 = "{\"version\":4,\"gridSize\":5,\"planetIndex\":0,\"facilities\":[],\"veins\":[]}";
            Assert.False(OneTimeHints.Seen(SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json0, Opts)), OneTimeHints.FirstEscape));
        }

        [Fact]
        public void Save_RoundTrip_KeepsMilestonesAndHints()
        {
            var s = TestWorld.Empty(ores: 6);
            Milestones.CheckAndReward(s);
            s.SeenHints.Add(OneTimeHints.StockPiling);
            var back = RoundTrip(s);
            Assert.Equal(s.MilestonesDone, back.MilestonesDone);
            Assert.Equal(s.SeenHints, back.SeenHints);
            Assert.Equal(SaveFormat.CurrentVersion, SaveFormat.ToData(back).version);
        }
        // ---- 5〜30時間の空白を埋める目標 (後から追加) ----

        [Theory]
        [InlineData(2599, false)]
        [InlineData(2600, true)]
        [InlineData(2601, true)]
        public void ProductsMany_Boundary(double shipped, bool reached)
        {
            var s = TestWorld.Empty();
            s.TotalShippedProducts = shipped;
            Milestones.CheckAndReward(s);
            Assert.Equal(reached, s.MilestonesDone.Contains(Milestones.Products2600));
        }

        [Fact]
        public void Ship10_Boundary_OnPlanet0()
        {
            // 惑星0は2項目の平均なので、ロケット部品だけで 20% 出すと完成度 10%
            var s = TestWorld.Empty();
            var need = FactorySim.ShipRequirementBreakdown(s).First(p => p.Part == ResourceId.RocketPart).Need;
            s.ShippedRocketParts = need * 0.2 - 1;
            Milestones.CheckAndReward(s);
            Assert.DoesNotContain(Milestones.Ship10, s.MilestonesDone);
            s.ShippedRocketParts = need * 0.2;
            Milestones.CheckAndReward(s);
            Assert.Contains(Milestones.Ship10, s.MilestonesDone);
            Assert.DoesNotContain(Milestones.Ship25, s.MilestonesDone);
        }

        [Fact]
        public void Ship5_Boundary_OnPlanet1_CountsExclusivePart()
        {
            var s = TestWorld.Empty(planet: 1);
            double total = FactorySim.ShipRequirementBreakdown(s).Sum(p => p.Need);
            s.ShippedRocketParts = total * 0.05 - 2;
            s.ShippedColdHullPanels = 1; // 専用部品も完成度に入る
            Milestones.CheckAndReward(s);
            Assert.DoesNotContain(Milestones.Ship5, s.MilestonesDone);
            s.ShippedColdHullPanels = 2;
            Milestones.CheckAndReward(s);
            Assert.Contains(Milestones.Ship5, s.MilestonesDone);
            Assert.DoesNotContain(Milestones.Ship10, s.MilestonesDone);
        }

        [Fact]
        public void Planet0_HasNoShip5()
        {
            Assert.DoesNotContain(Milestones.For(0), m => m.Id == Milestones.Ship5);
            var s = TestWorld.Empty();
            var need = FactorySim.ShipRequirementBreakdown(s).First(p => p.Part == ResourceId.RocketPart).Need;
            s.ShippedRocketParts = need * 0.1; // 完成度 5%
            Milestones.CheckAndReward(s);
            Assert.DoesNotContain(Milestones.Ship5, s.MilestonesDone);
        }

        [Fact]
        public void NextLine_ShowsNewGoals()
        {
            var s = TestWorld.Empty(ores: 6);
            s.TotalPartsProduced = 500;
            s.ShippedRocketParts = 1;
            s.TotalShippedProducts = 2000;
            Milestones.CheckAndReward(s);
            Assert.Equal("目標 5/7: 製品2,600個の出荷まで あと 600 個  ★2", Milestones.NextLine(s));
            s.TotalShippedProducts = 2600;
            Milestones.CheckAndReward(s);
            var need = FactorySim.ShipRequirementBreakdown(s).First(p => p.Part == ResourceId.RocketPart).Need;
            s.ShippedRocketParts = need * 0.1; // 完成度 5% → 10% まで あと 5%
            Assert.Equal("目標 6/7: 船の完成度10%まで あと 5%  ★2", Milestones.NextLine(s));

            var p1 = TestWorld.Empty(planet: 1, ores: 7);
            p1.ShippedRocketParts = 1;
            p1.ShippedColdHullPanels = 1;
            p1.TotalShippedProducts = 100;
            Milestones.CheckAndReward(p1);
            Assert.StartsWith("目標 5/7: 船の完成度5%まで あと ", Milestones.NextLine(p1));
            Assert.EndsWith("%  ★1", Milestones.NextLine(p1));
        }

        /// <summary>
        /// 追加前のセーブ (版5・元の5目標は達成済み・もう先まで進んでいる) を読むと、追加の目標は次の確認で一度だけ達成になる。
        /// 元の目標の報酬は二度出ない。セーブの版は変わらない (目標は ID の一覧で持つため)。
        /// </summary>
        [Fact]
        public void OldSave_WithOriginalGoalsDone_GetsNewGoalsOnce()
        {
            var s = TestWorld.Empty(ores: 6);
            var need = FactorySim.ShipRequirementBreakdown(s).First(p => p.Part == ResourceId.RocketPart).Need;
            string json = "{\"version\":5,\"gridSize\":6,\"planetIndex\":0,\"facilities\":[],\"veins\":[],\"starFragments\":10," +
                $"\"shippedRocketParts\":{need * 0.3},\"totalShippedProducts\":3000,\"totalPartsProduced\":5000," +
                "\"milestonesDone\":[\"assembler_unlock\",\"first_ship_part\",\"grid_6\",\"products_100\"]}";
            var loaded = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opts));
            var got = Milestones.CheckAndReward(loaded).Select(m => m.Id).ToList();
            Assert.Equal(new[] { Milestones.Products2600, Milestones.Ship10 }, got);
            Assert.Equal(14, loaded.StarFragments);
            Assert.Empty(Milestones.CheckAndReward(loaded));
            var back = RoundTrip(loaded);
            Assert.Empty(Milestones.CheckAndReward(back));
            Assert.Equal(6, back.MilestonesDone.Count);
            Assert.Equal("目標 7/7: 船の完成度25%まで あと 10%  ★3", Milestones.NextLine(back));
        }
    }
}

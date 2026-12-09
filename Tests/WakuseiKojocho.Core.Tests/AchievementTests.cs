using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 実績 (プロフィール単位): 条件を満たしたときだけ・一度だけ解放されること。
    /// 生涯統計で判定するものと、遊んでいるデータの状態で判定するものの両方を確かめる。
    /// </summary>
    public class AchievementTests
    {
        private const long Now = 1_800_000_000;

        private static GameState NewGame()
        {
            var s = new GameState();
            PlanetSetup.InitNewGame(s);
            return s;
        }

        private static string[] Ids(IEnumerable<Achievement> list) => list.Select(a => a.Id).ToArray();

        [Fact]
        public void Definitions_AreSixteen_WithUniqueIdsAndTexts()
        {
            Assert.Equal(16, Achievements.All.Count);
            Assert.Equal(16, Achievements.All.Select(a => a.Id).Distinct().Count());
            foreach (var a in Achievements.All)
            {
                Assert.False(string.IsNullOrWhiteSpace(a.Name));
                Assert.False(string.IsNullOrWhiteSpace(a.Condition)); // 未解放でも条件文を見せる (隠し実績は無い)
                Assert.True(a.Target > 0);
                Assert.Same(a, Achievements.Find(a.Id));
            }
            Assert.Contains("テンペスト", Achievements.Find(Achievements.ReachPlanet3).Condition);
            Assert.Contains("テンペスト III", Achievements.Find(Achievements.ReachPlanet5).Condition);
            Assert.Equal(FrontierTree.TotalLevels, Achievements.Find(Achievements.FrontierComplete).Target);
        }

        [Fact]
        public void NewGame_UnlocksNothing()
        {
            var p = new Profile();
            Assert.Empty(Achievements.Check(p, 1, NewGame(), Now));
            Assert.Empty(p.Unlocked);
            Assert.Equal(0, Achievements.UnlockedCount(p));
        }

        [Fact]
        public void Taps_UnlockAtThreshold_OnlyOnce()
        {
            var p = new Profile();
            var s = NewGame();
            s.TotalTaps = 999;
            Assert.Empty(Achievements.Check(p, 1, s, Now));

            s.TotalTaps = 1000;
            Assert.Equal(new[] { Achievements.Taps1K }, Ids(Achievements.Check(p, 1, s, Now + 10)));
            Assert.Equal(Now + 10, p.Unlocked[Achievements.Taps1K]);

            // 同じ状態でもう一度・さらに進めても、二度目は出ない (日時も最初のまま)
            Assert.Empty(Achievements.Check(p, 1, s, Now + 20));
            s.TotalTaps = 5000;
            Assert.Empty(Achievements.Check(p, 1, s, Now + 30));
            Assert.Equal(Now + 10, p.Unlocked[Achievements.Taps1K]);

            s.TotalTaps = 10000;
            Assert.Equal(new[] { Achievements.Taps10K }, Ids(Achievements.Check(p, 1, s, Now + 40)));
        }

        [Fact]
        public void LifetimeAchievements_AddUpAcrossSlots()
        {
            var p = new Profile();
            var a = NewGame();
            var b = NewGame();
            a.TotalTaps = 600;
            b.TotalTaps = 399;
            Assert.Empty(Achievements.Check(p, 1, a, Now));
            Assert.Empty(Achievements.Check(p, 2, b, Now));
            b.TotalTaps = 400; // 600 + 400 = 1,000
            Assert.Equal(new[] { Achievements.Taps1K }, Ids(Achievements.Check(p, 2, b, Now)));
        }

        [Fact]
        public void Unlocked_StaysWhenTheSlotIsGone()
        {
            var p = new Profile();
            var s = NewGame();
            s.OresUnlocked = OreUnlock.Order.Length;
            Assert.Contains(Achievements.GridMax, Ids(Achievements.Check(p, 1, s, Now)));

            // スロットを消して最初から: 実績は残り、もう一度解放されることもない
            LifetimeTally.ForgetSlot(p, 1);
            var fresh = NewGame();
            Assert.Empty(Achievements.Check(p, 1, fresh, Now + 1));
            fresh.OresUnlocked = OreUnlock.Order.Length;
            Assert.Empty(Achievements.Check(p, 1, fresh, Now + 2));
            Assert.True(p.IsUnlocked(Achievements.GridMax));
        }

        [Fact]
        public void PerSlotAchievements_NeedTheSlotState()
        {
            var p = new Profile();
            p.Stats.Taps = 1000; // 生涯統計で決まるものはタイトル画面 (状態なし) でも判定できる
            Assert.Equal(new[] { Achievements.Taps1K }, Ids(Achievements.NewlyReached(p, null)));

            var grid = Achievements.Find(Achievements.GridMax);
            Assert.Null(Achievements.Current(grid, p, null));
            Assert.False(Achievements.IsMet(grid, p, null));
            Assert.Equal("", Achievements.ProgressText(grid, p, null));
        }

        [Fact]
        public void GridMax_Assembler_FrontierTree_UseTheSlotState()
        {
            var p = new Profile();
            var s = NewGame();
            s.OresUnlocked = OreUnlock.Order.Length - 1;
            s.TotalPartsProduced = FactorySim.AssemblerUnlockParts - 1;
            foreach (var node in FrontierTree.Nodes) s.FrontierUpgrades[node.Id] = node.MaxLevel;
            s.FrontierUpgrades[FrontierTree.Nodes[0].Id] = FrontierTree.Nodes[0].MaxLevel - 1; // 1段だけ残す
            Assert.Empty(Achievements.Check(p, 1, s, Now));

            s.OresUnlocked = OreUnlock.Order.Length;
            Assert.Equal(new[] { Achievements.GridMax }, Ids(Achievements.Check(p, 1, s, Now)));

            s.TotalPartsProduced = FactorySim.AssemblerUnlockParts;
            Assert.True(FactorySim.CanPlace(s, FacilityKind.Assembler)); // ゲームの解放条件と同じ
            Assert.Equal(new[] { Achievements.AssemblerUnlocked }, Ids(Achievements.Check(p, 1, s, Now)));

            s.FrontierUpgrades[FrontierTree.Nodes[0].Id] = FrontierTree.Nodes[0].MaxLevel;
            Assert.Equal(new[] { Achievements.FrontierComplete }, Ids(Achievements.Check(p, 1, s, Now)));
        }

        [Fact]
        public void Ornaments_FirstEpicAndTen()
        {
            var p = new Profile();
            var s = NewGame();
            Ornaments.AddToInventory(s, new Ornament(OrnamentRarity.Normal));
            Assert.Equal(new[] { Achievements.FirstOrnament }, Ids(Achievements.Check(p, 1, s, Now)));

            Ornaments.AddToInventory(s, new Ornament(OrnamentRarity.Rare, FacilityKind.Miner), 8); // 9個 (エピックなし)
            Assert.Empty(Achievements.Check(p, 1, s, Now));

            // 装着中のエピックでも数える (外しても手持ちに戻るだけなので、持っている = 見つけた)
            int cell = TestWorld.Place(s, 1, 1, FacilityKind.Smelter, ResourceId.Iron);
            var epic = new Ornament(OrnamentRarity.Epic);
            Ornaments.AddToInventory(s, epic);
            Assert.True(Ornaments.TryAttach(s, cell, epic));
            Assert.Equal(new[] { Achievements.EpicOrnament, Achievements.Ornaments10 }, Ids(Achievements.Check(p, 1, s, Now)));
        }

        [Fact]
        public void Escape_CountsAsFirstEscape_AndPlanetsAreReached()
        {
            var p = new Profile();
            var s = NewGame();
            double need = FactorySim.ShipRequirement(s);
            s.ShippedRocketParts = need;
            s.ShippedHullPanels = need;
            s.TotalShippedProducts = 2 * need;
            Assert.True(FactorySim.Escape(s) > 0);
            Assert.Equal(1, s.EscapeCount);
            Assert.Equal(new[] { Achievements.FirstEscape }, Ids(Achievements.Check(p, 1, s, Now)));

            // 惑星3・5 は到達した最高の惑星で決まる。脱出の合計5回は全データの通算
            s.PlanetIndex = 3;
            s.EscapeCount = 3;
            Assert.Equal(new[] { Achievements.ReachPlanet3 }, Ids(Achievements.Check(p, 1, s, Now)));
            var other = NewGame();
            other.EscapeCount = 2;
            other.PlanetIndex = 2;
            Assert.Equal(new[] { Achievements.Escapes5 }, Ids(Achievements.Check(p, 2, other, Now)));
            s.PlanetIndex = 5;
            s.EscapeCount = 5;
            Assert.Equal(new[] { Achievements.ReachPlanet5 }, Ids(Achievements.Check(p, 1, s, Now)));
            Assert.Equal(5, p.Stats.MaxPlanet);
            Assert.Equal(7, p.Stats.Escapes);
        }

        [Fact]
        public void BoostActivation_IsCounted()
        {
            var p = new Profile();
            var s = TestWorld.Empty();
            int miner = TestWorld.PortAndMiner(s);
            FactorySim.Tick(s, 1.0); // 稼働率を入れる (発動の対象になる)
            s.RewardGaugeSeconds = PlayBoost.GaugeFullSeconds;
            Assert.Equal(miner, PlayBoost.Activate(s, 0.0));
            Assert.Equal(1, s.BoostActivations);
            Assert.Equal(new[] { Achievements.FirstBoost }, Ids(Achievements.Check(p, 1, s, Now)));
            Assert.Equal(1, p.Stats.BoostActivations);
        }

        [Fact]
        public void PartsAndProducts_UseTheLifetimeTotals()
        {
            var p = new Profile();
            var s = NewGame();
            s.TotalPartsProduced = 9999.6;
            s.ShippedProductsAllTime = 9999;
            Assert.DoesNotContain(Achievements.Parts10K, Ids(Achievements.Check(p, 1, s, Now)));
            s.TotalPartsProduced = 10000;
            s.ShippedProductsAllTime = 10000;
            var got = Ids(Achievements.Check(p, 1, s, Now));
            Assert.Contains(Achievements.Parts10K, got);
            Assert.Contains(Achievements.Products10K, got);
        }

        [Fact]
        public void ProgressText_ShowsHowFarToGo()
        {
            var p = new Profile();
            p.Stats.Taps = 320;
            Assert.Equal("累計タップ 320 / 1,000 回 (あと 680 回)", Achievements.ProgressText(Achievements.Find(Achievements.Taps1K), p, null));
            Assert.Equal("累計タップ 320 / 100,000 回 (あと 99,680 回)", Achievements.ProgressText(Achievements.Find(Achievements.Taps100K), p, null));
            // 1回で済む条件は出さない
            Assert.Equal("", Achievements.ProgressText(Achievements.Find(Achievements.FirstEscape), p, null));

            p.Stats.MaxPlanet = 1;
            Assert.Equal("到達した惑星 惑星1 / 惑星3", Achievements.ProgressText(Achievements.Find(Achievements.ReachPlanet3), p, null));

            var s = NewGame();
            s.OresUnlocked = 6;
            Assert.Equal("解放した鉱石 6 / 9 種 (あと 3 種)", Achievements.ProgressText(Achievements.Find(Achievements.GridMax), p, s));
            // 超えていても目標で止める
            p.Stats.Taps = 5000;
            Assert.Equal("累計タップ 1,000 / 1,000 回 (あと 0 回)", Achievements.ProgressText(Achievements.Find(Achievements.Taps1K), p, null));
        }

        [Fact]
        public void BannerText_NamesUpToTwo()
        {
            var a = Achievements.All;
            Assert.Equal("", Achievements.BannerText(new List<Achievement>()));
            Assert.Equal("実績を解放：「はじめての脱出」", Achievements.BannerText(new[] { a[0] }));
            Assert.Equal("実績を解放：「はじめての脱出」「惑星3に到達」 ほか2件", Achievements.BannerText(new[] { a[0], a[1], a[2], a[3] }));
        }
    }
}

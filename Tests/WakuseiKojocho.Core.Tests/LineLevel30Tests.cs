using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>設備の Lv30 化 (案1): Lv5 まではマージ、Lv6 からは同じ工程の設備を素材にして強化。</summary>
    public class LineLevel30Tests
    {
        /// <summary>職人の上限 I〜V を全部とレア設備の強化を取った形 (最高 Lv30・レアも強化できる)。</summary>
        private static LineState State(params int[] units)
        {
            var s = Bare(units);
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5;
            s.FrontierTree[LineFrontier.RareUpgrade] = 1;
            return s;
        }

        /// <summary>開拓ツリーを何も取っていない形 (最高 Lv5・レアは強化できない)。</summary>
        private static LineState Bare(params int[] units)
        {
            var s = LineDemo.MidGame(0);
            s.Boosts.Clear();
            s.Offers.Clear();
            s.SpecialId = null;
            s.FrontierTree.Clear();
            s.Units["Mine"] = new List<int>(units);
            LineUnit.SortDesc(s.Units["Mine"]);
            return s;
        }

        [Theory]
        [InlineData(5, 0)]
        [InlineData(6, 1)]
        [InlineData(10, 1)]
        [InlineData(11, 2)]
        [InlineData(20, 2)]
        [InlineData(21, 3)]
        [InlineData(30, 3)]
        [InlineData(31, 0)]
        public void MaterialsPerLevel(int toTier, int materials)
            => Assert.Equal(materials, LineDefs.UpgradeMaterials(toTier));

        [Fact]
        public void Multiplier_MergeUpTo5_Then13_Then118()
        {
            double m = LineDefs.MergeMultiplier;
            Assert.Equal(1.0, LineDefs.TierMultiplier(1), 9);
            Assert.Equal(Math.Pow(m, 4), LineDefs.TierMultiplier(5), 6);
            for (int t = 6; t <= 15; t++)
                Assert.Equal(1.3, LineDefs.TierMultiplier(t) / LineDefs.TierMultiplier(t - 1), 9);
            for (int t = 16; t <= 30; t++)
                Assert.Equal(1.18, LineDefs.TierMultiplier(t) / LineDefs.TierMultiplier(t - 1), 9);
            Assert.Equal(LineDefs.TierMultiplier(30), LineDefs.TierMultiplier(31), 9); // 30 が上限
        }

        [Fact]
        public void SameLevelMerge_StopsAtLevel5()
        {
            var s = State(4, 4);
            Assert.Equal(5, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(new[] { 5 }, s.Units["Mine"]);

            s = State(5, 5);
            Assert.False(LineShop.CanMerge(s, "Mine"));
            Assert.False(LineShop.CanMerge(s, "Mine", 5));
            Assert.Equal(0, LineShop.TryMerge(s, "Mine", 5));
            Assert.Equal(0, LineShop.LowestMergeableTier(s, "Mine"));
        }

        [Fact]
        public void Upgrade_ConsumesLowestUnits()
        {
            var s = State(5, 3, 1, 2);
            int merges = s.Merges;
            Assert.Equal(new[] { 1 }, LineShop.UpgradeMaterials(s, "Mine", 5));
            Assert.Equal(6, LineShop.TryUpgrade(s, "Mine", 5));
            Assert.Equal(new[] { 6, 3, 2 }, s.Units["Mine"]);
            Assert.Equal(merges + 1, s.Merges);
            Assert.True(s.BestTier >= 6);
        }

        [Fact]
        public void Upgrade_NeedsEnoughMaterials()
        {
            var s = State(10, 1); // Lv10 → 11 は2台
            Assert.False(LineShop.CanUpgrade(s, "Mine", 10));
            Assert.Equal(0, LineShop.TryUpgrade(s, "Mine", 10));
            s.Units["Mine"].Add(1);
            Assert.True(LineShop.CanUpgrade(s, "Mine", 10));
            Assert.Equal(11, LineShop.TryUpgrade(s, "Mine", 10));
            Assert.Equal(new[] { 11 }, s.Units["Mine"]);

            s = State(20, 1, 1); // Lv20 → 21 は3台
            Assert.False(LineShop.CanUpgrade(s, "Mine", 20));
            s.Units["Mine"].Add(2);
            Assert.Equal(21, LineShop.TryUpgrade(s, "Mine", 20));
            Assert.Equal(new[] { 21 }, s.Units["Mine"]);
        }

        [Fact]
        public void Upgrade_NotBelow5_NotAt30()
        {
            var s = State(4, 1, 1);
            Assert.False(LineShop.CanUpgrade(s, "Mine", 4));
            s = State(30, 1, 1, 1);
            Assert.False(LineShop.CanUpgrade(s, "Mine", 30));
            Assert.Equal(0, LineShop.HighestUpgradableTier(s, "Mine"));
        }

        [Fact]
        public void Upgrade_KeepsRarity_UsesPlainMaterialsFirst()
        {
            var s = State(LineUnit.Make(7, 2), LineUnit.Make(1, 1), 1);
            Assert.Equal(new[] { 1 }, LineShop.UpgradeMaterials(s, "Mine", 7));
            Assert.Equal(8, LineShop.TryUpgrade(s, "Mine", 7));
            Assert.Contains(LineUnit.Make(8, 2), s.Units["Mine"]);
            Assert.Contains(LineUnit.Make(1, 1), s.Units["Mine"]); // レアの素材は残る
        }

        [Fact]
        public void Upgrade_PicksTheRarestTargetOfThatLevel()
        {
            var s = State(6, LineUnit.Make(6, 1), 1);
            Assert.Equal(7, LineShop.TryUpgrade(s, "Mine", 6));
            Assert.Contains(LineUnit.Make(7, 1), s.Units["Mine"]);
            Assert.Contains(6, s.Units["Mine"]);
        }

        [Fact]
        public void From1To30_UsesTheRuleEveryStep()
        {
            // Lv5 から Lv30 まで: 1台×5 + 2台×10 + 3台×10 = 55 台の素材
            int need = 0;
            for (int t = 6; t <= 30; t++) need += LineDefs.UpgradeMaterials(t);
            Assert.Equal(55, need);
            var s = State(5);
            for (int t = 5; t < 30; t++)
            {
                for (int k = 0; k < LineShop.UpgradeCost(t); k++) s.Units["Mine"].Add(1);
                Assert.Equal(t + 1, LineShop.TryUpgrade(s, "Mine", t));
            }
            Assert.Equal(new[] { 30 }, s.Units["Mine"]);
        }

        [Fact]
        public void PreviewUpgrade_ShowsMaterialsAndDoesNotChangeState()
        {
            var s = State(5, 2, 1);
            var before = s.Units["Mine"].ToArray();
            var p = LineScreen.PreviewUpgrade(s, "Mine", 5);
            Assert.NotNull(p);
            Assert.True(p.Upgrade);
            Assert.Equal(5, p.FromTier);
            Assert.Equal(6, p.ToTier);
            Assert.Equal(new[] { 1 }, p.Materials);
            Assert.True(p.StageAfter > p.StageBefore * 0.99);
            Assert.Equal(before, s.Units["Mine"]);
            Assert.Equal("Lv1 ×1", LineScreen.MaterialsText(p.Materials));
            Assert.Null(LineScreen.PreviewUpgrade(s, "Mine", 2));
        }

        [Fact]
        public void Freeze_BlocksUpgrade()
        {
            var s = State(5, 1);
            Assert.True(LineShop.CanUpgrade(s, "Mine", 5));
            s.SpecialId = "freeze";
            s.SpecialPhase = LineSpecialPhase.Active;
            Assert.True(LineSpecial.MergeBlocked(s));
            Assert.False(LineShop.CanUpgrade(s, "Mine", 5));
        }

        [Fact]
        public void BottleneckItem_DoesNotGoPast30()
        {
            var s = State(30);
            foreach (var k in s.Units.Keys.ToList()) s.Units[k] = new List<int> { 30 };
            s.Items[LineItems.BottleneckUp] = 1;
            Assert.False(LineItems.CanUse(s, LineItems.BottleneckUp));
        }

        [Fact]
        public void TierCap_StartsAt5_AndEachCapLevelAddsOne()
        {
            var s = Bare(1);
            Assert.Equal(5, LineFrontier.TierCap(s));
            s.FrontierTree["mg_cap1"] = 3;
            Assert.Equal(8, LineFrontier.TierCap(s));
            s.FrontierTree["mg_cap5"] = 2;
            Assert.Equal(10, LineFrontier.TierCap(s));
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5;
            Assert.Equal(30, LineFrontier.TierCap(s));
            Assert.Equal(5, LineFrontier.TierCapNodes.Length);
            Assert.All(LineFrontier.TierCapNodes, id => Assert.False(LineFrontier.Find(id).Planned));
            Assert.Equal("Lv10", LineFrontier.Find("mg_cap1").EffectValue(5));
            Assert.Equal("Lv30", LineFrontier.Find("mg_cap5").EffectValue(5));
        }

        [Fact]
        public void Upgrade_StopsAtTheCap_UntilTheTreeOpensIt()
        {
            var s = Bare(5, 1, 1);
            Assert.False(LineShop.CanUpgrade(s, "Mine", 5));
            Assert.Null(LineScreen.PreviewUpgrade(s, "Mine", 5));
            Assert.Equal(0, LineShop.HighestUpgradableTier(s, "Mine"));
            s.FrontierTree["mg_cap1"] = 1; // 最高 Lv6
            Assert.Equal(6, LineShop.TryUpgrade(s, "Mine", 5));
            Assert.False(LineShop.CanUpgrade(s, "Mine", 6));
            // 上限より上の設備 (前の版で上げたものなど) はそのまま残る
            var high = Bare(9, 1);
            Assert.False(LineShop.CanUpgrade(high, "Mine", 9));
            Assert.Equal(9, high.Units["Mine"].Max(LineUnit.Tier));
        }

        [Fact]
        public void RareUpgrade_NeedsR41()
        {
            Assert.False(LineFrontier.Find(LineFrontier.RareUpgrade).Planned);
            var s = Bare(LineUnit.Make(6, 1), 1, 1);
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5;
            Assert.False(LineFrontier.CanUpgradeRare(s));
            Assert.False(LineShop.CanUpgrade(s, "Mine", 6)); // レアの Lv6 しかない
            // ふつうの Lv6 があれば、そちらを強化する (レアはそのまま)
            s.Units["Mine"].Add(6);
            LineUnit.SortDesc(s.Units["Mine"]);
            Assert.Equal(7, LineShop.TryUpgrade(s, "Mine", 6));
            Assert.Contains(LineUnit.Make(6, 1), s.Units["Mine"]);
            Assert.Contains(LineUnit.Make(7, 0), s.Units["Mine"]);
            // R41 を取るとレアも強化できる
            s = Bare(LineUnit.Make(6, 1), 1, 1);
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5;
            s.FrontierTree[LineFrontier.RareUpgrade] = 1;
            Assert.True(LineFrontier.CanUpgradeRare(s));
            Assert.Equal(7, LineShop.TryUpgrade(s, "Mine", 6));
            Assert.Contains(LineUnit.Make(7, 1), s.Units["Mine"]);
        }

        [Fact]
        public void BottleneckItem_StopsAtTheCap()
        {
            var s = Bare(5);
            foreach (var k in s.Units.Keys.ToList()) s.Units[k] = new List<int> { 5 };
            s.Items[LineItems.BottleneckUp] = 1;
            Assert.False(LineItems.CanUse(s, LineItems.BottleneckUp));
            s.FrontierTree["mg_cap1"] = 1;
            Assert.True(LineItems.CanUse(s, LineItems.BottleneckUp));
            Assert.True(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.True(s.BestTier >= 6);
        }

        [Fact]
        public void Save_ClampsTierTo30()
        {
            var s = State(30, 6);
            var d = LineSave.ToData(s);
            var back = LineSave.FromData(d);
            Assert.Equal(30, back.Units["Mine"].Max(LineUnit.Tier));
            Assert.Equal(30, LineSave.MaxTier);
        }
    }
}

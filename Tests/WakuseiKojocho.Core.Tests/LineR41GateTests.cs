using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>Lv6 以上を止める2つの門 (職人の上限・R41＝レア設備の強化) が、レベル無関係のマージ条件でも抜けないこと (Issue #285)。</summary>
    public class LineR41GateTests
    {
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

        /// <summary>マージの結果は、どの組み合わせ (Lv1〜30 × レア度) でも Lv5 を超えない。</summary>
        [Fact]
        public void MergeResultTier_NeverExceedsLv5_ForAllCombinations()
        {
            for (int a = 1; a <= LineDefs.MaxTier; a++)
                for (int b = 1; b <= LineDefs.MaxTier; b++)
                    Assert.True(LineShop.MergeResultTier(a, b) <= LineDefs.MergeMaxTier, $"Lv{a}+Lv{b}");
        }

        /// <summary>Lv5 以上の設備はマージの相手にならない。Lv5 の壁を越える組も、Lv6 以上を Lv5 へ下げる組もできない (レア混在も)。</summary>
        [Theory]
        [InlineData(5, 0, 1, 0)]
        [InlineData(5, 0, 5, 0)]
        [InlineData(6, 0, 6, 0)]
        [InlineData(6, 0, 5, 0)]
        [InlineData(6, 0, 1, 0)]
        [InlineData(30, 0, 1, 0)]
        [InlineData(5, 1, 1, 0)]
        [InlineData(6, 1, 1, 0)]
        [InlineData(5, 1, 5, 1)]
        public void HighUnits_CannotBeMergedAway(int tierA, int rarA, int tierB, int rarB)
        {
            var s = Bare(LineUnit.Make(tierA, rarA), LineUnit.Make(tierB, rarB));
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5; // 上限が高くても同じ
            s.FrontierTree[LineFrontier.RareUpgrade] = 1;
            var before = s.Units["Mine"].OrderBy(u => u).ToList();
            Assert.False(LineShop.CanMerge(s, "Mine"));
            Assert.Equal(0, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(before, s.Units["Mine"].OrderBy(u => u).ToList());
        }

        /// <summary>R41 なしでも、レアとふつうのマージは Lv5 まで (結果は Lv5 でクランプ。Lv6 以上は作れない)。</summary>
        [Fact]
        public void RareMerge_ClampsAtLv5_WithoutR41()
        {
            var s = Bare(LineUnit.Make(4, 1), 3);
            int up = LineShop.TryMerge(s, "Mine");
            Assert.Equal(LineDefs.MergeMaxTier, up);
            Assert.Equal(new[] { LineUnit.Make(5, 1) }, s.Units["Mine"]);
            Assert.Equal(0, LineShop.HighestUpgradableTier(s, "Mine")); // 強化は R41 と上限の門
            Assert.False(LineShop.CanUpgrade(s, "Mine", 5));
        }

        /// <summary>律速の工程 (stage) を作る: 全工程に同じ台を置いて律速を決め、その工程だけ units にし、ほかは強くして律速から外す。</summary>
        private static string MakeBottleneck(LineState s, params int[] units)
        {
            foreach (var k in s.Units.Keys.ToList()) s.Units[k] = new List<int>(units);
            string stage = LineAnalysis.Bottleneck(s);
            foreach (var k in s.Units.Keys.ToList())
                if (k != stage) s.Units[k] = new List<int> { 5, 5, 5, 5, 5 };
            Assert.Equal(stage, LineAnalysis.Bottleneck(s));
            return stage;
        }

        /// <summary>アイテム「律速の強化」: 上限を上げてあっても、R41 なしでレア設備を Lv6 以上にしない。ふつうの設備が別にあればそちらを上げる。</summary>
        [Fact]
        public void BottleneckItem_DoesNotRaiseRareAboveLv5_WithoutR41()
        {
            var s = Bare();
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5;
            string stage = MakeBottleneck(s, LineUnit.Make(5, 1));
            s.Items[LineItems.BottleneckUp] = 1;
            Assert.False(LineItems.CanUse(s, LineItems.BottleneckUp));
            Assert.False(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.Equal(new[] { LineUnit.Make(5, 1) }, s.Units[stage]);
            s.Units[stage].Add(5); // ふつうの Lv5 が加わればそちらが上がる
            LineUnit.SortDesc(s.Units[stage]);
            Assert.True(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.Contains(LineUnit.Make(5, 1), s.Units[stage]);
            Assert.Contains(6, s.Units[stage]);
            // R41 を取れば、レアも上がる
            s.FrontierTree[LineFrontier.RareUpgrade] = 1;
            stage = MakeBottleneck(s, LineUnit.Make(5, 1));
            s.Items[LineItems.BottleneckUp] = 1;
            Assert.True(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.Equal(new[] { LineUnit.Make(6, 1) }, s.Units[stage]);
        }

        /// <summary>レアの Lv5 未満は、R41 なしでもアイテムで Lv5 まで上げてよい (マージで届く範囲)。</summary>
        [Fact]
        public void BottleneckItem_RaisesRareBelowLv5_WithoutR41()
        {
            var s = Bare();
            string stage = MakeBottleneck(s, LineUnit.Make(3, 1));
            s.Items[LineItems.BottleneckUp] = 1;
            Assert.True(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.Equal(new[] { LineUnit.Make(4, 1) }, s.Units[stage]);
        }

        /// <summary>強化の素材は同じ工程の別設備で、形の条件は付けない (Issue #285 の案。現行どおり)。</summary>
        [Fact]
        public void UpgradeMaterials_DoNotNeedTheSameShape()
        {
            var s = Bare(5, 1);
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5;
            // 素材の選び方は工程と Lv・レア度だけを見る (形は見ない)。Lv1 の1台が Lv5 の強化の素材になる
            Assert.Equal(6, LineShop.TryUpgrade(s, "Mine", 5));
            Assert.Equal(new[] { 6 }, s.Units["Mine"]);
        }

        /// <summary>職人の上限 (はじめ Lv5) より上へは強化が届かない。上限のノードを取ると届く。</summary>
        [Fact]
        public void TierCap_StopsUpgrade_UntilCapNodeIsTaken()
        {
            var s = Bare(5, 1);
            Assert.False(LineShop.CanUpgrade(s, "Mine", 5)); // 上限 Lv5
            s.FrontierTree["mg_cap1"] = 1;
            Assert.True(LineShop.CanUpgrade(s, "Mine", 5));
        }
    }
}

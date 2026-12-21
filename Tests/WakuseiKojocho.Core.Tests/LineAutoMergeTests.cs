using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>自動マージの入／切 (Issue #198) と、同形＋同種ならレベル不問のマージ条件 (Issue #283・#284)。</summary>
    public class LineAutoMergeTests
    {
        private static LineState Game()
        {
            var s = LineState.NewGame();
            s.Units["Mine"].Clear();
            return s;
        }

        [Fact]
        public void IsOffFromTheStart_AndMergesPairsOfTheSameLevelWhenOn()
        {
            var s = Game();
            Assert.False(s.AutoMergeOn);
            s.Units["Mine"].AddRange(new[] { 1, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // 切のあいだは自動でまとまらない
            s.Units["Mine"].Clear();
            s.AutoMergeOn = true;
            s.Units["Mine"].AddRange(new[] { 1, 1, 1, 1 });
            // 1,1,1,1 → 2,2 → 3 とそろうところまで続く
            Assert.Equal(3, LineProtocols.Tick(s, 0.1));
            Assert.Equal(new[] { 3 }, s.Units["Mine"]);
            Assert.Equal(3, s.Merges);
        }

        [Fact]
        public void DoesNothing_WhenSwitchedOff_ButManualMergeStillWorks()
        {
            var s = Game();
            s.Units["Mine"].AddRange(new[] { 1, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1));
            Assert.Equal(new[] { 1, 1 }, s.Units["Mine"]);
            Assert.Equal(2, LineShop.TryMerge(s, "Mine")); // 手動はそのまま
            Assert.Equal(new[] { 2 }, s.Units["Mine"]);
        }

        [Fact]
        public void LeavesRareUnitsToTheHand()
        {
            var rare = LineUnit.Make(1, 1);
            var s = Game();
            s.AutoMergeOn = true;
            s.Units["Mine"].AddRange(new[] { rare, rare, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // ふつうの 1 台しかないのでマージしない
            Assert.Equal(3, s.Units["Mine"].Count);
            s.Units["Mine"].Add(1);
            Assert.Equal(1, LineProtocols.Tick(s, 0.1)); // ふつうの 2 台だけをマージ。レアは残る
            Assert.Equal(2, s.Units["Mine"].Count(u => LineUnit.Rarity(u) == 1));
            Assert.Contains(2, s.Units["Mine"]);
        }

        [Fact]
        public void MergeFeeProtocol_ReturnsCreditsPerMerge_AndNoLongerAutoMerges()
        {
            var s = Game();
            s.Protocols[LineProtocols.AutoMerge] = 1; // マージの手間賃 (P09)
            s.Units["Mine"].AddRange(new[] { 1, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // 自動マージは入れていないのでまとまらない
            double before = s.Credits, price = LineShop.Price(s, "Mine");
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(before + System.Math.Round(price * LineProtocols.MergeFeeRate), s.Credits, 6);
        }

        // ---- 新しいマージ条件 (同じ形＋同じ種類。レベルは問わない) ----

        [Theory]
        [InlineData(1, 1, 2)]   // 同 Lv: 現行と同じ +1
        [InlineData(2, 3, 4)]   // 差1: 高いほう +1
        [InlineData(3, 1, 3)]   // 差2以上: 高いほうのまま (低いほうを吸収)
        [InlineData(4, 1, 4)]
        [InlineData(4, 4, 5)]
        [InlineData(4, 3, 5)]
        [InlineData(5, 5, 5)]   // Lv5 でクランプ
        [InlineData(5, 4, 5)]
        public void MergeResultTier_FollowsPlanC(int a, int b, int expected)
        {
            Assert.Equal(expected, LineShop.MergeResultTier(a, b));
            Assert.Equal(expected, LineShop.MergeResultTier(b, a));
        }

        [Fact]
        public void MergesDifferentLevels_WhenOn_AndNothingWhenOff()
        {
            var s = Game();
            s.Units["Mine"].AddRange(new[] { 1, 2 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // 切のあいだは何も起きない
            Assert.Equal(2, s.Units["Mine"].Count); // 並びは変わらない
            s.AutoMergeOn = true;
            Assert.Equal(1, LineProtocols.Tick(s, 0.1)); // Lv1 + Lv2 (差1) → Lv3
            Assert.Equal(new[] { 3 }, s.Units["Mine"]);
        }

        [Fact]
        public void AbsorbsALowerLevel_WhenTheGapIsTwoOrMore()
        {
            var s = Game();
            s.AutoMergeOn = true;
            s.Units["Mine"].AddRange(new[] { 3, 1 });
            Assert.Equal(1, LineProtocols.Tick(s, 0.1));
            Assert.Equal(new[] { 3 }, s.Units["Mine"]); // Lv3 のまま (空きが1つできるだけ)
        }

        [Fact]
        public void DoesNotMergeLv5_BecauseItCannotGoUp()
        {
            var s = Game();
            s.AutoMergeOn = true;
            s.Units["Mine"].AddRange(new[] { 5, 4 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // Lv5 から先は強化 (手動)
            Assert.Equal(2, s.Units["Mine"].Count);
        }

        [Fact]
        public void Priority_RaisingPairsFirst_LowestFirst_SoNothingIsWasted()
        {
            var s = Game();
            s.AutoMergeOn = true;
            // Lv1 を Lv3 に食わせず、まず Lv1+Lv1 → Lv2、次に Lv2+Lv3 → Lv4 と上げる
            s.Units["Mine"].AddRange(new[] { 3, 1, 1 });
            Assert.Equal(2, LineProtocols.Tick(s, 0.1));
            Assert.Equal(new[] { 4 }, s.Units["Mine"]);
        }

        [Fact]
        public void KeepsThePositionOfTheHigherLevelPiece()
        {
            var s = Game();
            s.Units["Mine"].AddRange(new[] { 1, 2 });
            LineBoardOps.Reconcile(s);
            var low = s.Board.Pieces.First(p => p.Equipment.Kind == LineKind.Mine && p.Equipment.Tier == 1);
            var high = s.Board.Pieces.First(p => p.Equipment.Kind == LineKind.Mine && p.Equipment.Tier == 2);
            var pos = (high.X, high.Y, high.Rotation);
            Assert.Equal(3, LineShop.TryMerge(s, "Mine"));
            Assert.Null(s.Board.Find(low.Id));
            var kept = s.Board.Find(high.Id);
            Assert.NotNull(kept);
            Assert.Equal(3, kept.Equipment.Tier);
            Assert.Equal(pos, (kept.X, kept.Y, kept.Rotation));
        }

        [Fact]
        public void SameBoardGivesTheSameResult()
        {
            var a = Game();
            a.AutoMergeOn = true;
            a.Units["Mine"].AddRange(new[] { 1, 1, 2, 2, 3, 1 });
            LineBoardOps.Reconcile(a);
            var b = a.Clone();
            LineProtocols.Tick(a, 0.1);
            LineProtocols.Tick(b, 0.1);
            Assert.Equal(a.Units["Mine"], b.Units["Mine"]);
            Assert.Equal(
                a.Board.Pieces.Select(p => (p.Id, p.X, p.Y, p.Equipment.Unit)).ToList(),
                b.Board.Pieces.Select(p => (p.Id, p.X, p.Y, p.Equipment.Unit)).ToList());
        }

        [Fact]
        public void KeepsTheHigherRarity_AndStopsWhileFrozen()
        {
            var s = Game();
            s.Units["Mine"].AddRange(new[] { LineUnit.Make(1, 1), 2 });
            Assert.Equal(3, LineShop.TryMerge(s, "Mine")); // 手動: レアも使える。段位は高いほう(2)+1、レア度は高いほう(1)が残る
            Assert.Equal(new[] { LineUnit.Make(3, 1) }, s.Units["Mine"]);
            var f = Game();
            f.AutoMergeOn = true;
            f.Units["Mine"].AddRange(new[] { 1, 1 });
            LineSpecial.Start(f, "freeze");
            while (f.SpecialPhase == LineSpecialPhase.Omen) LineSpecial.Advance(f, 1); // 共通の前兆 (#384) を済ませる
            Assert.Equal(0, LineProtocols.Tick(f, 0.1)); // 凍結中は自動マージも止まる
        }

        [Fact]
        public void SurvivesSaveAndTheNextPlanet_AndOldSavesAreOff()
        {
            var s = LineState.NewGame();
            Assert.False(s.AutoMergeOn);
            s.AutoMergeOn = true;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.True(back.AutoMergeOn);
            var d = LineSave.ToData(LineState.NewGame());
            d.autoMergeOn = false; // 古いセーブ (この項目が無い) は false (切) で読まれる
            Assert.False(LineSave.FromData(d).AutoMergeOn);
        }
    }
}

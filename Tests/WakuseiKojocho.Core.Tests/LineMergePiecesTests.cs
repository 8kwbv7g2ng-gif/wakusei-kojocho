using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>盤の上で選んだ指定の2台をマージする入口 (Issue #290。盤の画面の「この2台を合わせる」)。</summary>
    public class LineMergePiecesTests
    {
        // 採掘の台を盤に置き、Units にも入れる (どれも稼働させるため AssumeConnected)
        private static (LineState s, int[] ids) Mines(params (LineShape shape, int unit, int x, int y)[] pieces)
        {
            var s = LineState.NewGame();
            s.AssumeConnected = true;
            s.Board.Clear();
            foreach (var d in s.Layout.Stages) s.Units[d.Id].Clear();
            s.Hand.Clear();
            var ids = new int[pieces.Length];
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i];
                ids[i] = s.Board.Place(LineEquipment.FromUnit(LineKind.Mine, p.shape, p.unit), p.x, p.y, 0);
                s.Units["Mine"].Add(p.unit);
            }
            LineUnit.SortDesc(s.Units["Mine"]);
            return (s, ids);
        }

        [Fact]
        public void MergesTheTwoChosenPieces_NotTheBestPairOnTheBoard()
        {
            // 盤には Lv1×2・Lv2×2 がある。自動の「一番よい組」は Lv1 側だが、選んだ Lv2 の2台を合わせられる
            var (s, ids) = Mines((LineShape.Domino, 1, 0, 0), (LineShape.Domino, 1, 0, 2), (LineShape.Domino, 2, 3, 0), (LineShape.Domino, 2, 3, 2));
            Assert.Equal(3, LineShop.TryMergePieces(s, ids[2], ids[3]));
            Assert.NotNull(s.Board.Find(ids[2])); // 同じ段位なら Id の小さいほうが残る
            Assert.Null(s.Board.Find(ids[3]));
            Assert.Equal(3, s.Board.Find(ids[2]).Equipment.Tier);
            Assert.Equal(new[] { 3, 1, 1 }, s.Units["Mine"]);
        }

        [Fact]
        public void HigherTierPieceStays_AndKeepsItsPlace()
        {
            var (s, ids) = Mines((LineShape.Domino, 1, 0, 0), (LineShape.Domino, 2, 4, 4));
            // 差が1以内なら高いほう+1 (案C)。残るのは Lv2 の台 (位置はそのまま)
            Assert.Equal(3, LineShop.TryMergePieces(s, ids[0], ids[1]));
            Assert.Null(s.Board.Find(ids[0]));
            var keep = s.Board.Find(ids[1]);
            Assert.Equal((4, 4), (keep.X, keep.Y));
        }

        [Fact]
        public void Refuses_DifferentShape_SamePiece_AndLv5()
        {
            var (s, ids) = Mines((LineShape.Domino, 1, 0, 0), (LineShape.Domino, 1, 0, 2));
            Assert.Equal(0, LineShop.TryMergePieces(s, ids[0], ids[0]));
            Assert.Equal(0, LineShop.TryMergePieces(s, ids[0], 999));

            var (s2, ids2) = Mines((LineShape.Domino, 1, 0, 0), (LineShape.O4, 1, 3, 3));
            Assert.Equal(0, LineShop.TryMergePieces(s2, ids2[0], ids2[1]));
            Assert.Equal(2, s2.Board.Pieces.Count);

            var (s3, ids3) = Mines((LineShape.Domino, LineDefs.MergeMaxTier, 0, 0), (LineShape.Domino, LineDefs.MergeMaxTier, 0, 2));
            Assert.Equal(0, LineShop.TryMergePieces(s3, ids3[0], ids3[1])); // Lv5 から先は強化
        }

        [Fact]
        public void Preview_MatchesTheRealMerge_AndLeavesTheStateAlone()
        {
            var (s, ids) = Mines((LineShape.Domino, 1, 0, 0), (LineShape.Domino, 1, 0, 2), (LineShape.Domino, 2, 3, 0), (LineShape.Domino, 2, 3, 2));
            var pv = LineScreen.PreviewMergePieces(s, ids[2], ids[3]);
            Assert.NotNull(pv);
            Assert.Equal("Mine", pv.Stage);
            Assert.Equal(2, pv.FromTier);
            Assert.Equal(3, pv.ToTier);
            Assert.True(pv.StageAfter > pv.StageBefore);
            Assert.Equal(4, s.Board.Pieces.Count); // 見込みを見ただけでは変わらない
            Assert.NotNull(LineScreen.PreviewMergePieces(s, ids[0], ids[2])); // 段位が違っても同じ形ならよい
        }
    }
}

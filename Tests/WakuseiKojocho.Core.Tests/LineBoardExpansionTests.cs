using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>盤の拡張 (Issue #291): 増設許可・スキル「増設」・開拓ツリー「盤の拡張」が盤の行・列を足し、一点集中が外周を塞ぐ。</summary>
    public class LineBoardExpansionTests
    {
        private static LineState Fresh() => LineState.NewGame(0);

        [Fact]
        public void SizeGrowsColumnFirstThenRow_AndStopsAtTheMax()
        {
            Assert.Equal((6, 7), LineBoardOps.SizeFor(0));
            Assert.Equal((7, 7), LineBoardOps.SizeFor(1));
            Assert.Equal((7, 8), LineBoardOps.SizeFor(2));
            Assert.Equal((8, 8), LineBoardOps.SizeFor(3));
            Assert.Equal((10, 11), LineBoardOps.SizeFor(8)); // 最大 (プロトコル3＋スキル1＋開拓ツリー4)
            Assert.Equal((10, 11), LineBoardOps.SizeFor(50));
            Assert.Equal((6, 7), LineBoardOps.SizeFor(-3));
        }

        [Theory]
        [InlineData(1, 7, 7)]
        [InlineData(2, 7, 8)]
        [InlineData(3, 8, 8)]
        public void ExtraSlotProtocol_ExpandsTheBoardByLevel(int level, int cols, int rows)
        {
            var s = Fresh();
            s.Protocols[LineProtocols.ExtraSlot] = level;
            LineBoardOps.SyncSize(s);
            Assert.Equal(cols, s.Board.Cols);
            Assert.Equal(rows, s.Board.Rows);
        }

        [Fact]
        public void PickingTheProtocolExpandsTheBoard_AndKeepsPiecePositions()
        {
            var s = Fresh();
            var before = new System.Collections.Generic.List<(int Id, int X, int Y)>();
            foreach (var p in s.Board.Pieces) before.Add((p.Id, p.X, p.Y));
            Assert.NotEmpty(before);
            s.ProtocolOffer.Add(LineProtocols.ExtraSlot);
            Assert.True(LineProtocols.Pick(s, 0));
            Assert.Equal(7, s.Board.Cols);
            foreach (var (id, x, y) in before)
            {
                var p = s.Board.Find(id);
                Assert.NotNull(p);
                Assert.Equal((x, y), (p.X, p.Y)); // 足すのは右と下だけ。位置は動かない
            }
            Assert.Equal(s.Board.CellTotal - s.Board.OccupiedCount(), s.Board.EmptyCount());
        }

        [Fact]
        public void SkillAndFrontierNodesAddToTheSameCount()
        {
            var s = Fresh();
            s.Tree[LineTree.ExtraSlotNode] = 1;
            s.FrontierTree["ln_slot_mine"] = 1;
            s.FrontierTree["ln_slot_assemble"] = 1;
            s.Protocols[LineProtocols.ExtraSlot] = 2;
            Assert.Equal(1 + 2 + 2, LineBoardOps.ExpansionCount(s));
            LineBoardOps.SyncSize(s);
            Assert.Equal((9, 9), (s.Board.Cols, s.Board.Rows));
        }

        [Fact]
        public void BuyingTheSkillExpandsTheBoard()
        {
            var s = Fresh();
            s.Credits = 1e6;
            s.Tree[LineTree.DiscountNode] = 1;
            s.Tree[LineTree.MergeTechNode] = 1;
            Assert.True(LineTree.TryBuy(s, LineTree.ExtraSlotNode));
            Assert.Equal((7, 7), (s.Board.Cols, s.Board.Rows));
        }

        [Fact]
        public void BoardNeverShrinks()
        {
            var s = Fresh();
            s.Protocols[LineProtocols.ExtraSlot] = 3;
            LineBoardOps.SyncSize(s);
            s.Protocols.Clear();
            LineBoardOps.SyncSize(s);
            Assert.Equal((8, 8), (s.Board.Cols, s.Board.Rows));
        }

        [Fact]
        public void PlanetsAloneDoNotExpandTheBoard_ButCarriedExpansionStays()
        {
            Assert.Equal((6, 7), (Fresh().Board.Cols, Fresh().Board.Rows));
            var p4 = LineState.NewGame(4);
            Assert.Equal((6, 7), (p4.Board.Cols, p4.Board.Rows));
            Assert.Contains("6×7", LineEscape.IntroBody(1));
            Assert.Contains("8×9", LineEscape.IntroBody(1, 1.0, 8, 9));
        }

        [Fact]
        public void FocusMine_BlocksTheOuterRing_AndFollowsTheBoardWhenItGrows()
        {
            var s = Fresh();
            s.Board.Clear();
            s.Protocols[LineProtocols.FocusMine] = 1;
            LineBoardOps.SyncSize(s);
            int ring = 2 * 6 + 2 * 7 - 4;
            Assert.Equal(ring, s.Board.BlockedCount(LineBoardOps.RingTag));
            Assert.Equal(LineCellKind.Blocked, s.Board.KindAt(0, 0));
            Assert.Equal(LineCellKind.Empty, s.Board.KindAt(1, 1));

            s.Protocols[LineProtocols.ExtraSlot] = 1; // 7×7 になると、古い外周の右端の列は内側になって空く
            LineBoardOps.SyncSize(s);
            Assert.Equal(2 * 7 + 2 * 7 - 4, s.Board.BlockedCount(LineBoardOps.RingTag));
            Assert.Equal(LineCellKind.Empty, s.Board.KindAt(5, 3));
            Assert.Equal(LineCellKind.Blocked, s.Board.KindAt(6, 3));
        }

        [Fact]
        public void FocusMine_KeepsPiecesOnTheRing_AndBlocksTheirCellsOnceFreed()
        {
            var s = Fresh();
            s.Protocols[LineProtocols.FocusMine] = 1;
            LineBoardOps.SyncSize(s);
            var onRing = new System.Collections.Generic.List<LinePiece>();
            foreach (var p in s.Board.Pieces)
                foreach (var c in p.Cells())
                    if (s.Board.OnRing(c.X, c.Y)) { onRing.Add(p); break; }
            foreach (var p in onRing) Assert.NotNull(s.Board.Find(p.Id)); // 載っている設備は消えない
            foreach (var p in onRing) s.Board.Remove(p.Id);
            LineBoardOps.SyncSize(s);
            Assert.Equal(2 * 6 + 2 * 7 - 4, s.Board.BlockedCount(LineBoardOps.RingTag));
        }

        [Fact]
        public void FocusMine_WithRingBlocked_NewEquipmentLandsInside()
        {
            var s = Fresh();
            s.Protocols[LineProtocols.FocusMine] = 1;
            s.Board.Clear();
            LineBoardOps.SyncSize(s);
            foreach (var shape in new[] { LineShape.Domino })
                Assert.True(s.Board.FirstPlacement(shape, out var at) && !s.Board.OnRing(at.X, at.Y));
        }

        [Fact]
        public void SaveRoundTrip_KeepsTheGrownBoard()
        {
            var s = Fresh();
            s.Protocols[LineProtocols.ExtraSlot] = 3;
            LineBoardOps.SyncSize(s);
            var loaded = LineSave.FromData(LineSave.ToData(s));
            Assert.NotNull(loaded);
            Assert.Equal((8, 8), (loaded.Board.Cols, loaded.Board.Rows));
        }
    }
}

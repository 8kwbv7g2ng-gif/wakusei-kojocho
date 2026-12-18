using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>設備の見た目 (Issue #343): 機械の絵を形のマスへ広げる配置 (LineMachineLayout)。10 形 × 全ての向きで同じ決まりが成り立つことを確かめる。</summary>
    public class LineMachineLayoutTests
    {
        private static LineMachineLayout Of(LineShape s, int rot = 0) => LineMachineLayout.Build(LineShapes.Cells(s, rot));

        [Fact]
        public void EveryShapeAndRotationHasExactlyOneHeroInsideTheShape()
        {
            foreach (var s in LineShapes.All)
                for (int r = 0; r < 4; r++)
                {
                    var l = Of(s, r);
                    Assert.Contains(l.Hero, l.Cells);
                    Assert.Equal(1, l.Cells.Count(c => l.PartAt(c) == LineMachinePart.Hero));
                    Assert.Equal(LineMachinePart.Hero, l.PartAt(l.Hero));
                }
        }

        [Fact]
        public void ConduitsJoinEveryTouchingPairOnceAndKeepTheShapeConnected()
        {
            foreach (var s in LineShapes.All)
                for (int r = 0; r < 4; r++)
                {
                    var l = Of(s, r);
                    foreach (var c in l.Conduits)
                    {
                        Assert.Contains(c.From, l.Cells);
                        Assert.Contains(c.To, l.Cells);
                        Assert.Equal(1, System.Math.Abs(c.From.X - c.To.X) + System.Math.Abs(c.From.Y - c.To.Y));
                    }
                    // 正方形だけは輪 (4 辺)、ほかは枝分かれだけの形 (マス数 − 1 本)
                    Assert.Equal(s == LineShape.O4 ? 4 : l.Cells.Count - 1, l.Conduits.Count);
                    Assert.Equal(l.Conduits.Count, l.Conduits.Select(c => (System.Math.Min(c.From.CompareTo(c.To), 0), c.From, c.To)).Distinct().Count());
                }
        }

        [Fact]
        public void HeroAndPartRolesFollowTheMock()
        {
            // ドミノ: 本体 + 端 1 つ
            var d = Of(LineShape.Domino);
            Assert.Equal(1, d.Cells.Count(c => d.PartAt(c) == LineMachinePart.End));
            // 直線 3: 真ん中が本体、両端が端
            var i3 = Of(LineShape.I3);
            Assert.Equal(new LineCell(1, 0), i3.Hero);
            Assert.Equal(2, i3.Cells.Count(c => i3.PartAt(c) == LineMachinePart.End));
            // 直線 4: 端・本体・つなぎ・端 (本体は上・左寄りの真ん中)
            var i4 = Of(LineShape.I4);
            Assert.Equal(new LineCell(1, 0), i4.Hero);
            Assert.Equal(1, i4.Cells.Count(c => i4.PartAt(c) == LineMachinePart.Link));
            Assert.Equal(2, i4.Cells.Count(c => i4.PartAt(c) == LineMachinePart.End));
            // T 字 (向き 0): 本体が上の列の真ん中、左右と下が端
            var t = Of(LineShape.T4);
            Assert.Equal(new LineCell(1, 0), t.Hero);
            Assert.Equal(3, t.Cells.Count(c => t.PartAt(c) == LineMachinePart.End));
            // 正方形: 本体 + つなぎ 3 つ (どのマスも 2 辺で接する)
            var o = Of(LineShape.O4);
            Assert.Equal(3, o.Cells.Count(c => o.PartAt(c) == LineMachinePart.Link));
        }

        [Fact]
        public void MaterialFlowsTowardTheHero()
        {
            // 直線 4 (本体 = (1,0)): (3,0) → (2,0) → (1,0) と (0,0) → (1,0)
            var l = Of(LineShape.I4);
            Assert.Contains(l.Conduits, c => c.From.Equals(new LineCell(3, 0)) && c.To.Equals(new LineCell(2, 0)));
            Assert.Contains(l.Conduits, c => c.From.Equals(new LineCell(2, 0)) && c.To.Equals(new LineCell(1, 0)));
            Assert.Contains(l.Conduits, c => c.From.Equals(new LineCell(0, 0)) && c.To.Equals(new LineCell(1, 0)));
        }

        [Fact]
        public void HeroDoesNotDependOnWhereTheShapeSitsOnTheBoard()
        {
            // 盤のどこに置いても (座標をずらしても) 同じマス (形の中の位置) が本体になる
            foreach (var s in LineShapes.All)
            {
                var a = Of(s);
                var moved = LineMachineLayout.Build(LineShapes.Cells(s, 0).Select(c => new LineCell(c.X + 5, c.Y + 3)));
                Assert.Equal(new LineCell(a.Hero.X + 5, a.Hero.Y + 3), moved.Hero);
            }
        }

        [Fact]
        public void EdgeBetweenFindsTheTouchingCells()
        {
            var left = new[] { new LineCell(0, 0), new LineCell(1, 0) };
            var right = new[] { new LineCell(2, 0), new LineCell(2, 1) };
            Assert.True(LineMachineLayout.EdgeBetween(left, right, out var a, out var b));
            Assert.Equal(new LineCell(1, 0), a);
            Assert.Equal(new LineCell(2, 0), b);
            // 斜めは接していない
            Assert.False(LineMachineLayout.EdgeBetween(left, new[] { new LineCell(2, 1) }, out _, out _));
        }

        private static LineState Factory(params (LineKind kind, int x, int y)[] items)
        {
            var s = LineState.NewGame(0, LineLayouts.Iron);
            s.Board = new LineBoard(12, 12);
            s.Hand.Clear();
            foreach (var def in s.Layout.Stages) s.Units[def.Id].Clear();
            foreach (var (kind, x, y) in items)
            {
                Assert.True(s.Board.Place(LineEquipment.FromUnit(kind, LineShape.Domino, 1), x, y, 0) > 0);
                s.Units[s.Layout.Stages.First(d => d.Kind == kind).Id].Add(1);
            }
            return s;
        }

        [Fact]
        public void SameStageLinksOnlyListsTouchingActivePieces()
        {
            // 採掘 2 台が横に並び (接する)、精錬・加工・組立が下へ続く: 全部つながって動く
            var s = Factory((LineKind.Mine, 0, 0), (LineKind.Mine, 2, 0), (LineKind.Smelt, 1, 1), (LineKind.Process, 1, 2), (LineKind.Assemble, 1, 3));
            var links = LineBoardOps.SameStageLinks(s);
            Assert.Single(links);
            // 離れた採掘は接していない
            var apart = Factory((LineKind.Mine, 0, 0), (LineKind.Mine, 3, 0), (LineKind.Smelt, 1, 1), (LineKind.Process, 1, 2), (LineKind.Assemble, 1, 3));
            Assert.Empty(LineBoardOps.SameStageLinks(apart));
        }

        [Fact]
        public void SameStageLinksIgnoresStoppedPieces()
        {
            // 組立が無い = 全部止まっている (大域判定)。接していても橋はかけない
            var s = Factory((LineKind.Mine, 0, 0), (LineKind.Mine, 2, 0), (LineKind.Smelt, 0, 1));
            Assert.Empty(LineBoardOps.SameStageLinks(s));
        }

        [Fact]
        public void EmptyShapeHasNoLayout() => Assert.Null(LineMachineLayout.Build(new LineCell[0]));
    }
}

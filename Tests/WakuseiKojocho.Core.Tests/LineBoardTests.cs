using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>配置システム (Issue #280): 盤 (LineBoard)・手持ち・置ける場所の列挙・持ち越し。</summary>
    public class LineBoardTests
    {
        private static LineEquipment Eq(LineShape shape, LineKind kind = LineKind.Mine, int tier = 1) => new LineEquipment(kind, shape, tier);

        // ---- 置く: 盤の内・重ならない・使えないマスでない ----

        [Fact]
        public void DefaultBoardIs6x7AndAllEmpty()
        {
            var b = new LineBoard();
            Assert.Equal(6, b.Cols);
            Assert.Equal(7, b.Rows);
            Assert.Equal(42, b.EmptyCount());
            Assert.Empty(b.Pieces);
            Assert.Equal(LineCellKind.Empty, b.KindAt(0, 0));
        }

        [Theory]
        [InlineData(-1, 0)]   // 左にはみ出す
        [InlineData(0, -1)]   // 上にはみ出す
        [InlineData(5, 0)]    // 右にはみ出す (ドミノは横2マス)
        [InlineData(6, 0)]    // 盤の外
        [InlineData(0, 7)]    // 下の外
        public void Place_RejectsOutOfBounds(int x, int y)
        {
            var b = new LineBoard();
            Assert.False(b.CanPlace(LineShape.Domino, x, y, 0));
            Assert.Equal(0, b.Place(Eq(LineShape.Domino), x, y, 0));
            Assert.Equal(42, b.EmptyCount()); // 盤は変わらない
        }

        [Fact]
        public void Place_RejectsOverlapButAllowsTouching()
        {
            var b = new LineBoard();
            int a = b.Place(Eq(LineShape.Domino), 0, 0, 0);
            Assert.True(a > 0);
            Assert.Equal(LineCellKind.Facility, b.KindAt(1, 0));
            Assert.Equal(0, b.Place(Eq(LineShape.Domino), 1, 0, 0));  // 1マス重なる
            Assert.Equal(0, b.Place(Eq(LineShape.O4), 0, 0, 0));      // 完全に重なる
            Assert.True(b.Place(Eq(LineShape.Domino), 2, 0, 0) > 0);  // 辺で接するのはよい
            Assert.Equal(38, b.EmptyCount());
        }

        [Fact]
        public void Place_RejectsBlockedCells_AndBlockOnlyTakesEmptyCells()
        {
            var b = new LineBoard();
            Assert.True(b.Block(2, 0));
            Assert.Equal(LineCellKind.Blocked, b.KindAt(2, 0));
            Assert.Equal(0, b.Place(Eq(LineShape.I3), 0, 0, 0)); // (2,0) を通る
            Assert.True(b.Place(Eq(LineShape.Domino), 0, 0, 0) > 0);
            Assert.False(b.Block(0, 0));  // 設備が載っているマスは使えなくできない
            Assert.False(b.Block(9, 9));  // 盤の外
            Assert.True(b.Unblock(2, 0));
            Assert.True(b.Place(Eq(LineShape.Domino), 2, 0, 0) > 0);
        }

        // ---- 回す: 90 度ずつ・4 通り・鏡像なし ----

        [Fact]
        public void Rotation_HasFourWaysForTheLShape_AndTheyAreAllDifferentCells()
        {
            var seen = new HashSet<string>();
            for (int r = 0; r < 4; r++) seen.Add(string.Join("|", LineShapes.Cells(LineShape.L4, r)));
            Assert.Equal(4, seen.Count);
            Assert.Equal(4, LineBoard.DistinctRotations(LineShape.L4).Length);
            Assert.Equal(new[] { 0 }, LineBoard.DistinctRotations(LineShape.O4));
            Assert.Equal(2, LineBoard.DistinctRotations(LineShape.I4).Length);
            Assert.Equal(2, LineBoard.DistinctRotations(LineShape.S4).Length);
            Assert.Equal(2, LineBoard.DistinctRotations(LineShape.Z4).Length);
        }

        [Fact]
        public void Rotate_TurnsNinetyDegreesAtATime_AndFourTurnsComeBack()
        {
            var b = new LineBoard();
            int id = b.Place(Eq(LineShape.L4), 2, 2, 0);
            var start = b.Find(id).Cells().ToList();
            var shapes = new List<string> { string.Join("|", start) };
            for (int i = 1; i <= 3; i++)
            {
                Assert.True(b.Rotate(id));
                Assert.Equal(i, b.Find(id).Rotation);
                shapes.Add(string.Join("|", b.Find(id).Cells()));
            }
            Assert.Equal(4, shapes.Distinct().Count());
            Assert.True(b.Rotate(id));
            Assert.Equal(start, b.Find(id).Cells().ToList()); // 4回で元に戻る (動かさず回せた)
            Assert.True(b.Rotate(id, -1)); // 反時計回り
            Assert.Equal(3, b.Find(id).Rotation);
        }

        [Fact]
        public void Rotate_NeverMirrors_LStaysLAndNeverBecomesJ()
        {
            var l = new HashSet<string>();
            for (int r = 0; r < 4; r++) l.Add(string.Join("|", LineShapes.Cells(LineShape.L4, r)));
            for (int r = 0; r < 4; r++) Assert.DoesNotContain(string.Join("|", LineShapes.Cells(LineShape.J4, r)), l);
            // 盤の上で回し続けても形 (Shape) は変わらない
            var b = new LineBoard();
            int id = b.Place(Eq(LineShape.L4), 2, 2, 0);
            for (int i = 0; i < 8; i++) { b.Rotate(id); Assert.Equal(LineShape.L4, b.Find(id).Equipment.Shape); }
        }

        [Fact]
        public void Rotate_SquareAndStraightLineCountAsSameShapeSoRotationIsCanonical()
        {
            var b = new LineBoard();
            int sq = b.Place(Eq(LineShape.O4), 0, 0, 3);
            Assert.Equal(0, b.Find(sq).Rotation); // 正方形はどの向きでも 0 にそろう
            Assert.True(b.Rotate(sq));
            Assert.Equal(0, b.Find(sq).Rotation);
        }

        [Fact]
        public void Rotate_NudgesIntoFreeCellsWhenTheSameAnchorHitsTheEdge_AndFailsWhenBoxedIn()
        {
            var b = new LineBoard();
            int id = b.Place(Eq(LineShape.I4), 0, 5, 0); // 横 4 マスを下から2行目に。縦にすると 4 行必要で下にはみ出す
            Assert.True(b.Rotate(id));
            Assert.Equal(1, b.Find(id).Rotation);
            Assert.All(b.Find(id).Cells(), c => Assert.True(b.InBounds(c.X, c.Y)));
            // まわりを使えないマスで囲むと回せない
            var c2 = new LineBoard(4, 1);
            int line = c2.Place(Eq(LineShape.I4), 0, 0, 0);
            Assert.False(c2.Rotate(line));
            Assert.Equal(0, c2.Find(line).Rotation); // 失敗しても元のまま
        }

        // ---- 動かす・外す ----

        [Fact]
        public void Move_ChecksTheSameRulesAndIgnoresItself()
        {
            var b = new LineBoard();
            int a = b.Place(Eq(LineShape.I3), 0, 0, 0);
            int o = b.Place(Eq(LineShape.O4), 0, 2, 0);
            Assert.True(b.Move(a, 1, 0));   // 自分自身とは重なってよい (1マスずらす)
            Assert.False(b.Move(a, 0, 2));  // ほかの設備に重なる
            Assert.False(b.Move(a, 4, 0));  // はみ出す
            Assert.Equal(1, b.Find(a).X);
            Assert.True(b.Move(o, 4, 5));
            Assert.Equal(LineCellKind.Empty, b.KindAt(0, 2)); // 元のマスは空く
            Assert.Equal(LineCellKind.Facility, b.KindAt(5, 6));
            Assert.False(b.Move(999, 0, 0));
        }

        [Fact]
        public void Remove_FreesTheCells()
        {
            var b = new LineBoard();
            int a = b.Place(Eq(LineShape.T4), 1, 1, 0);
            Assert.Equal(38, b.EmptyCount());
            Assert.True(b.Remove(a, out var eq));
            Assert.Equal(LineShape.T4, eq.Shape);
            Assert.Equal(42, b.EmptyCount());
            Assert.False(b.Remove(a));
        }

        // ---- 置ける場所の列挙 ----

        private static List<LinePlacement> BruteForce(LineBoard b, LineShape shape)
        {
            // 全アンカー × 全向き (4 つ) を総当たりで調べ、同じ形になる向きは 1 つにまとめる
            var list = new List<LinePlacement>();
            for (int y = -3; y < b.Rows + 3; y++)
                for (int x = -3; x < b.Cols + 3; x++)
                    for (int r = 0; r < 4; r++)
                    {
                        if (LineShapes.CanonicalRotation(shape, r) != r) continue;
                        bool ok = true;
                        foreach (var c in LineShapes.Cells(shape, r))
                        {
                            int cx = x + c.X, cy = y + c.Y;
                            if (b.KindAt(cx, cy) != LineCellKind.Empty) { ok = false; break; }
                        }
                        if (ok) list.Add(new LinePlacement(x, y, r));
                    }
            return list.OrderBy(p => p.Y).ThenBy(p => p.X).ThenBy(p => p.Rotation).ToList();
        }

        [Fact]
        public void Placements_OnAnEmptyBoard_MatchTheCountsByHand()
        {
            var b = new LineBoard();
            Assert.Equal(5 * 7 + 6 * 6, b.Placements(LineShape.Domino).Count);  // 横 5×7 + 縦 6×6
            Assert.Equal(5 * 6, b.Placements(LineShape.O4).Count);              // 正方形は 1 向き
            Assert.Equal(4 * 7 + 6 * 5, b.Placements(LineShape.I3).Count);      // 横 4×7 + 縦 6×5
        }

        [Fact]
        public void Placements_EqualBruteForce_ForEveryShape_OnBoardsWithObstacles()
        {
            var boards = new List<LineBoard>();
            boards.Add(new LineBoard());
            var b2 = new LineBoard();
            b2.Block(2, 3); b2.Block(0, 6); b2.Block(5, 0);
            b2.Place(Eq(LineShape.T4), 1, 1, 0);
            b2.Place(Eq(LineShape.S4), 3, 4, 1);
            boards.Add(b2);
            var b3 = new LineBoard(5, 5);
            for (int i = 0; i < 25; i += 3) b3.Block(i % 5, i / 5);
            boards.Add(b3);
            var b4 = new LineBoard(3, 2); // 小さい盤 (置けない形がある)
            boards.Add(b4);
            foreach (var board in boards)
                foreach (var shape in LineShapes.All)
                {
                    var got = board.Placements(shape);
                    Assert.Equal(BruteForce(board, shape), got);
                    Assert.Equal(got.Count > 0, board.HasPlacement(shape));
                    if (got.Count > 0)
                    {
                        Assert.True(board.FirstPlacement(shape, out var first));
                        Assert.Equal(got[0], first);
                        Assert.All(got, p => Assert.True(board.CanPlace(shape, p.X, p.Y, p.Rotation)));
                    }
                }
        }

        [Fact]
        public void Placements_DoNotChangeTheBoard_AndIgnoreIdLetsAPieceSeeItsOwnSpot()
        {
            var b = new LineBoard(4, 1);
            int id = b.Place(Eq(LineShape.I4), 0, 0, 0);
            Assert.Empty(b.Placements(LineShape.I4));
            Assert.Single(b.Placements(LineShape.I4, id));
            Assert.Equal(LineCellKind.Facility, b.KindAt(0, 0));
        }

        [Fact]
        public void Placements_ShrinkAsTheBoardFillsUp_UntilNothingFits()
        {
            var b = new LineBoard(2, 2);
            Assert.True(b.HasPlacement(LineShape.O4));
            b.Place(Eq(LineShape.Domino), 0, 0, 0);
            Assert.False(b.HasPlacement(LineShape.O4));
            Assert.True(b.HasPlacement(LineShape.Domino));
            b.Place(Eq(LineShape.Domino), 0, 1, 0);
            Assert.False(b.HasPlacement(LineShape.Domino));
        }

        // ---- Clone ----

        [Fact]
        public void Clone_CopiesPiecesAndBlocks_AndIsIndependent()
        {
            var b = new LineBoard();
            int a = b.Place(Eq(LineShape.L3), 1, 1, 2);
            b.Block(5, 6, 7);
            var c = b.Clone();
            Assert.Equal(b.ToString(), c.ToString());
            Assert.Equal(b.NextId, c.NextId);
            Assert.Equal(1, c.BlockedCount(7));
            c.Move(a, 3, 3);
            c.Remove(a);
            c.Unblock(5, 6);
            Assert.Single(b.Pieces);
            Assert.Equal(1, b.Find(a).X);
            Assert.Equal(LineCellKind.Blocked, b.KindAt(5, 6));
        }

        // ---- 手持ち・買う・置く・外す (LineState) ----

        [Fact]
        public void NewGame_PlacesOnePieceForEachStageOnTheBoard()
        {
            var s = LineState.NewGame();
            Assert.Equal(4, s.Board.Pieces.Count);
            Assert.Empty(s.Hand);
            Assert.Equal(0, LineBoardOps.Unplaced(s));
            Assert.Equal(new HashSet<LineKind>(LineKinds.All), new HashSet<LineKind>(s.Board.Pieces.Select(p => p.Equipment.Kind)));
        }

        [Fact]
        public void Buy_GoesToTheHand_ThenPlaceStartsProduction_RemoveGivesItBackToTheHand()
        {
            var s = LineState.NewGame();
            s.Credits = 1000;
            double before = LineSim.Capacity(s, "Smelt");
            Assert.True(LineShop.TryBuy(s, "Smelt"));
            Assert.Single(s.Hand);
            Assert.Equal(LineKind.Smelt, s.Hand[0].Kind);
            Assert.Equal(before, LineSim.Capacity(s, "Smelt"), 9); // 置くまで動かない
            var shape = s.Hand[0].Shape;
            Assert.True(s.Board.FirstPlacement(shape, out var at));
            Assert.False(LineBoardOps.TryPlaceFromHand(s, 0, -1, 0, 0)); // 盤の外には置けない
            Assert.True(LineBoardOps.TryPlaceFromHand(s, 0, at.X, at.Y, at.Rotation));
            Assert.Empty(s.Hand);
            Assert.True(LineSim.Capacity(s, "Smelt") > before);
            var piece = s.Board.PieceAt(at.X, at.Y);
            Assert.NotNull(piece);
            // 外すと手持ちに戻り、売らない (Cr は変わらない)。工程の台数も減る
            double credits = s.Credits;
            Assert.True(LineBoardOps.TryRemove(s, piece.Id));
            Assert.Equal(credits, s.Credits);
            Assert.Single(s.Hand);
            Assert.Equal(shape, s.Hand[0].Shape);
            Assert.Equal(before, LineSim.Capacity(s, "Smelt"), 9);
            Assert.Equal(0, LineBoardOps.Unplaced(s));
        }

        [Fact]
        public void BuyingIsAllowedWithNoRoomOnTheBoardUntilTheHandIsFull()
        {
            var s = LineState.NewGame();
            s.Credits = 1e9;
            for (int i = 0; i < s.Board.CellTotal; i++) s.Board.Block(i % s.Board.Cols, i / s.Board.Cols, 9); // 空きを使えなくする
            for (int i = 0; i < LineDefs.HandCap; i++) Assert.True(LineShop.TryBuy(s, "Mine"));
            Assert.Equal(LineDefs.HandCap, s.Hand.Count);
            Assert.False(LineShop.CanBuy(s, "Mine")); // 手持ちが満杯で置ける場所も無い
            Assert.False(LineShop.TryBuyDirect(s, "Mine"));
            // 空きができれば (置ける場所があれば) 手持ちが満杯でも買える
            for (int x = 0; x < s.Board.Cols; x++) for (int y = 0; y < s.Board.Rows; y++) s.Board.Unblock(x, y);
            Assert.True(LineShop.CanBuy(s, "Mine"));
        }

        [Fact]
        public void Remove_NeedsRoomInTheHand_AndMoveAndRotateOnlyTouchTheBoard()
        {
            var s = LineState.NewGame();
            var p = s.Board.Pieces[0];
            int tierSum = s.Units.Values.Sum(l => l.Count);
            Assert.True(LineBoardOps.TryRotate(s, p.Id));
            Assert.True(LineBoardOps.TryRotate(s, p.Id, -1));
            Assert.Equal(tierSum, s.Units.Values.Sum(l => l.Count)); // 動かす・回すは生産を変えない
            while (s.Hand.Count < LineDefs.HandCap) s.Hand.Add(Eq(LineShape.Domino));
            Assert.False(LineBoardOps.CanRemove(s, p.Id));
            Assert.False(LineBoardOps.TryRemove(s, p.Id));
            Assert.Equal(tierSum, s.Units.Values.Sum(l => l.Count));
            Assert.NotNull(s.Board.Find(p.Id));
        }

        [Fact]
        public void TheFactoryKeepsRunningWhileYouEditTheBoard()
        {
            var s = LineState.NewGame();
            s.Credits = 1e6;
            for (int i = 0; i < 50; i++) LineSim.Tick(s, 0.5);
            double shipped = s.Shipped, played = s.PlaySeconds;
            var p = s.Board.Pieces[0];
            LineBoardOps.TryRotate(s, p.Id);
            LineBoardOps.TryMove(s, p.Id, p.X, p.Y);
            LineSim.Tick(s, 0.5);
            Assert.Equal(played + 0.5, s.PlaySeconds, 9); // 操作で時間は止まらない
            for (int i = 0; i < 400; i++) LineSim.Tick(s, 0.5);
            Assert.True(s.Shipped > shipped);
        }

        [Fact]
        public void Merge_PutsTheResultWhereTheHigherUnitWas_AndFreesTheOtherCells()
        {
            var s = LineState.NewGame();
            s.Credits = 1000;
            LineShop.TryBuy(s, "Mine");
            LineBoardOps.AutoPlaceHand(s);
            var minePieces = s.Board.Pieces.Where(p => p.Equipment.Kind == LineKind.Mine).ToList();
            Assert.Equal(2, minePieces.Count);
            int occupied = s.Board.OccupiedCount();
            var hi = minePieces.OrderByDescending(p => p.Equipment.Unit).First(); // 同じ段位なら先に盤にあった台 (どちらも Lv1)
            var shapes = minePieces.Select(p => p.Equipment.Shape).ToList();
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            var after = s.Board.Pieces.Where(p => p.Equipment.Kind == LineKind.Mine).ToList();
            Assert.Single(after);
            Assert.Equal(2, after[0].Equipment.Tier);
            Assert.Equal(LineBoardOps.PlacedCount(s, "Mine"), after.Count);
            Assert.True(s.Board.OccupiedCount() < occupied); // 2台 → 1台でマスが空く
            Assert.Equal(0, LineBoardOps.Unplaced(s));
            Assert.Contains(after[0].Equipment.Shape, shapes); // できた台は元の2台のどちらかの形 (高いほうの台の位置・向き・形。仮)
            Assert.True(hi.Id > 0);
        }

        [Fact]
        public void Reconcile_FollowsUnitsThatWereChangedDirectly_AndKeepsTheOnesThatDoNotFit()
        {
            var s = LineState.NewGame();
            s.Units["Mine"].AddRange(new[] { 1, 1, 1 });
            LineBoardOps.Reconcile(s);
            Assert.Equal(4, s.Board.Pieces.Count(p => p.Equipment.Kind == LineKind.Mine));
            s.Units["Mine"].RemoveAt(0);
            LineBoardOps.Reconcile(s);
            Assert.Equal(3, s.Board.Pieces.Count(p => p.Equipment.Kind == LineKind.Mine));
            // 盤が狭くて置けない台は Units に残る (盤の外。生産は止めない)
            var tiny = LineState.NewGame();
            tiny.Board = new LineBoard(2, 2);
            LineBoardOps.Reconcile(tiny);
            tiny.Units["Process"].AddRange(new[] { 1, 1, 1, 1, 1, 1 });
            LineBoardOps.Reconcile(tiny);
            Assert.True(LineBoardOps.Unplaced(tiny) > 0);
            Assert.Equal(7, tiny.Units["Process"].Count);
        }

        // ---- ゴミ (使えないマス) ----

        [Fact]
        public void Debris_BlocksBoardCellsAndClearingGivesThemBack()
        {
            var s = LineState.NewGame(1);
            s.Credits = 100;
            int empty = s.Board.EmptyCount();
            LineSpecial.Start(s, "debris");
            int left = LineSpecial.DebrisLeft(s);
            Assert.True(left > 0);
            Assert.Equal(left, s.Board.BlockedCount(LineBoardOps.DebrisTag));
            Assert.Equal(empty - left, s.Board.EmptyCount());
            while (LineSpecial.DebrisLeft(s) > 0) LineSpecial.DebrisClear(s);
            Assert.Equal(0, s.Board.BlockedCount(LineBoardOps.DebrisTag));
            Assert.Equal(empty, s.Board.EmptyCount());
        }

        // ---- 惑星をまたぐ持ち越し・Clone・セーブ ----

        [Fact]
        public void LineState_Clone_CopiesTheBoardAndTheHand()
        {
            var s = LineState.NewGame();
            s.Credits = 1000;
            LineShop.TryBuy(s, "Process");
            var c = s.Clone();
            Assert.Equal(s.Board.ToString(), c.Board.ToString());
            Assert.Single(c.Hand);
            c.Board.Remove(c.Board.Pieces[0].Id);
            c.Hand.Clear();
            Assert.Equal(4, s.Board.Pieces.Count);
            Assert.Single(s.Hand);
        }

        [Fact]
        public void Escape_CarriesTheBoardLayoutAndTheHandToTheNextPlanet()
        {
            var s = LineState.NewGame();
            s.Credits = 1000;
            LineShop.TryBuy(s, "Mine");
            LineBoardOps.AutoPlaceHand(s);
            LineShop.TryBuy(s, "Smelt"); // 手持ちのまま持っていく
            // 位置を変えておく (自動の置き方のままではないことを確かめる)
            var p = s.Board.Pieces.First(x => x.Equipment.Kind == LineKind.Mine);
            Assert.True(s.Board.Placements(p.Equipment.Shape, p.Id).Count > 1);
            var other = s.Board.Placements(p.Equipment.Shape, p.Id).Last();
            Assert.True(LineBoardOps.TryReposition(s, p.Id, other.X, other.Y, other.Rotation));
            string layout = s.Board.ToString();
            var handShape = s.Hand[0].Shape;
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.NotSame(s.Board, n.Board);
            Assert.Equal(layout, n.Board.ToString()); // そのまま持ち越す (置き直さない)
            Assert.Single(n.Hand);
            Assert.Equal(handShape, n.Hand[0].Shape);
            Assert.Equal(0, LineBoardOps.Unplaced(n));
            Assert.Equal(n.Units.Values.Sum(l => l.Count), n.Board.Pieces.Count);
            // 元の盤は変わらない
            Assert.Equal(layout, s.Board.ToString());
            Assert.NotNull(n.Landing.Board);
        }

        [Fact]
        public void Save_WritesTheHandAsUnits_SoABoughtUnitIsNotLostBeforeTheBoardIsSaved()
        {
            var s = LineState.NewGame();
            s.Credits = 1000;
            LineShop.TryBuy(s, "Assemble");
            Assert.Single(s.Hand);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(2, back.Units["Assemble"].Count);
            Assert.Equal(0, LineBoardOps.Unplaced(back));
            Assert.Equal(back.Units.Values.Sum(l => l.Count), back.Board.Pieces.Count);
            Assert.Equal(LineSave.CurrentVersion, LineSave.ToData(s).version); // 版はこの Issue では上げない (#289)
        }

        // ---- 買えるかの判定が盤の形を見る ----

        [Fact]
        public void CanPlaceAnywhere_UsesTheShapeOfTheNextPurchase()
        {
            var s = LineState.NewGame();
            foreach (var list in s.Units.Values) list.Clear(); // 台の無い空の盤で、置ける場所だけを見る
            s.Board = new LineBoard();
            for (int i = 0; i < s.Board.CellTotal; i++) s.Board.Block(i % s.Board.Cols, i / s.Board.Cols, 9);
            s.Board.Unblock(0, 0);
            s.Board.Unblock(1, 0);
            Assert.True(LineBoardOps.CanPlaceAnywhere(s, LineShape.Domino));
            Assert.False(LineBoardOps.CanPlaceAnywhere(s, LineShape.I3));
            Assert.False(LineBoardOps.CanPlaceAnywhere(s, LineShape.O4));
        }

        [Fact]
        public void ShapeFor_IsDeterministicAndFollowsTheWeights()
        {
            var s = LineState.NewGame();
            Assert.Equal(LineBoardOps.ShapeFor(s, 3, 4), LineBoardOps.ShapeFor(s, 3, 4));
            var counts = new Dictionary<LineShape, int>();
            for (int i = 0; i < 9000; i++)
            {
                var sh = LineBoardOps.ShapeFor(s, i);
                counts[sh] = (counts.TryGetValue(sh, out var n) ? n : 0) + 1;
            }
            Assert.Equal(10, counts.Count); // どの形も出る
            Assert.True(counts[LineShape.Domino] > counts[LineShape.Z4]); // 小さい形ほど出やすい (重み 20 対 6)
        }
    }
}

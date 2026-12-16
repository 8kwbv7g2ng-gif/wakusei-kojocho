using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 隣接ボーナス (Issue #282): 同じ工程の設備が辺で接すると、1台ごとに速さ +10% (最大 +30%)。
    /// 数え方は「別々の設備の数」(何辺で接しても1台)、つながっていない設備はボーナスを受けず・与えず、他の倍率とは乗算。
    /// 工場は鉄 (採掘 → 精錬 → 加工 → 組立の順)。形は 直線4 (向き 0 = 横、1 = 縦)・ドミノを使う。
    /// </summary>
    public class LineAdjacencyBonusTests
    {
        private static readonly string[] Stages = { "Mine", "Smelt", "Process", "Assemble" };

        private static LineKind KindOf(string stage) => (LineKind)Array.IndexOf(Stages, stage);

        private sealed class Piece
        {
            public string Stage; public LineShape Shape; public int Unit, X, Y, Rot;
            public Piece(string stage, LineShape shape, int unit, int x, int y, int rot) { Stage = stage; Shape = shape; Unit = unit; X = x; Y = y; Rot = rot; }
        }

        private static (LineState s, List<int> ids) Build(IEnumerable<Piece> items)
        {
            var s = LineState.NewGame(0, LineLayouts.Iron);
            s.Board = new LineBoard(12, 12);
            s.Hand.Clear();
            foreach (var def in s.Layout.Stages) s.Units[def.Id].Clear();
            var ids = new List<int>();
            foreach (var p in items)
            {
                int id = s.Board.Place(LineEquipment.FromUnit(KindOf(p.Stage), p.Shape, p.Unit), p.X, p.Y, p.Rot);
                Assert.True(id > 0, $"置けない: {p.Stage} ({p.X},{p.Y})");
                s.Units[p.Stage].Add(p.Unit);
                ids.Add(id);
            }
            foreach (var def in s.Layout.Stages) LineUnit.SortDesc(s.Units[def.Id]);
            return (s, ids);
        }

        // 上だけの工場: 精錬 (横4) → 加工 (縦2) → 組立 (縦4)。採掘は精錬の真下 (y=1 から縦に置く) に接する
        private static List<Piece> Upper() => new List<Piece>
        {
            new Piece("Smelt", LineShape.I4, 1, 0, 0, 0),
            new Piece("Process", LineShape.Domino, 1, 4, 0, 1),
            new Piece("Assemble", LineShape.I4, 1, 5, 0, 1),
        };

        private static double Mult(LineState s, double mergeMult, int unit) => LineUnit.SpeedMultiplier(unit, mergeMult);

        // ---- 倍率の式 ----

        [Theory]
        [InlineData(0, 1.0)]
        [InlineData(1, 1.1)]
        [InlineData(2, 1.2)]
        [InlineData(3, 1.3)]
        [InlineData(4, 1.3)] // 4 台目以降は頭打ち
        [InlineData(9, 1.3)]
        public void Multiplier_FollowsNeighborCount(int n, double expected)
            => Assert.Equal(expected, LineAdjacency.BonusMultiplier(n), 9);

        // ---- 盤の上で数える ----

        // 中央の直線4 (縦) のまわりに、左右の上下 4 つのドミノを足していく。精錬は上下 (y=0・y=5) の 2 本で全部につなぐ
        private static List<Piece> Cross(int corners)
        {
            var l = new List<Piece>
            {
                new Piece("Mine", LineShape.I4, 1, 1, 1, 1), // 中央 (番号 1)
                new Piece("Smelt", LineShape.I4, 1, 0, 0, 0),
                new Piece("Smelt", LineShape.I4, 1, 0, 5, 0),
                new Piece("Process", LineShape.Domino, 1, 4, 0, 1),
                new Piece("Process", LineShape.Domino, 1, 4, 4, 1),
                new Piece("Assemble", LineShape.I4, 1, 5, 0, 1),
                new Piece("Assemble", LineShape.Domino, 1, 5, 4, 1),
            };
            var all = new[] { new Piece("Mine", LineShape.Domino, 1, 0, 1, 1), new Piece("Mine", LineShape.Domino, 1, 2, 1, 1),
                              new Piece("Mine", LineShape.Domino, 1, 0, 3, 1), new Piece("Mine", LineShape.Domino, 1, 2, 3, 1) };
            l.AddRange(all.Take(corners));
            return l;
        }

        [Theory]
        [InlineData(0, 1.0)]
        [InlineData(1, 1.1)]
        [InlineData(2, 1.2)]
        [InlineData(3, 1.3)]
        [InlineData(4, 1.3)]
        public void CenterPiece_GetsBonusByNeighborCount(int corners, double expected)
        {
            var (s, ids) = Build(Cross(corners));
            int center = ids[0];
            Assert.Equal(corners, LineAdjacency.NeighborCount(s, center));
            Assert.Equal(expected, LineAdjacency.BonusMultiplier(LineAdjacency.NeighborCount(s, center)), 9);
        }

        [Fact]
        public void BonusMultipliesEachPiece_NotTheStageTotal()
        {
            // 中央 (4 台と接触 → +30%) と、隅の 4 台 (中央と、同じ側のもう 1 台に接触 → 2 台 +20%)
            var (s, _) = Build(Cross(4));
            double m = LineTree.MergeMultiplier(s);
            double want = s.Layout.Get("Mine").BaseRate * Mult(s, m, 1) * (1.3 + 4 * 1.2);
            Assert.Equal(want, LineSim.Capacity(s, "Mine"), 9);
        }

        [Fact]
        public void LongPieceTouchingOnePieceOnThreeSides_CountsAsOne()
        {
            // 縦の直線4 を 2 本並べると 4 辺で接するが、1 台と数える (辺の数で数えない)
            var items = Upper();
            items.Add(new Piece("Mine", LineShape.I4, 1, 1, 1, 1));
            items.Add(new Piece("Mine", LineShape.I4, 1, 2, 1, 1));
            var (s, ids) = Build(items);
            Assert.Equal(1, LineAdjacency.NeighborCount(s, ids[3]));
            Assert.Equal(1, LineAdjacency.NeighborCount(s, ids[4]));
            double m = LineTree.MergeMultiplier(s);
            Assert.Equal(s.Layout.Get("Mine").BaseRate * Mult(s, m, 1) * 2 * 1.1, LineSim.Capacity(s, "Mine"), 9);
        }

        [Fact]
        public void DisconnectedPiece_NeitherReceivesNorGivesBonus()
        {
            // 下の採掘は精錬に接していない (つながっていない)。上の採掘は、それに接していてもボーナスなし
            var items = Upper();
            items.Add(new Piece("Mine", LineShape.Domino, 1, 1, 1, 1));
            items.Add(new Piece("Mine", LineShape.Domino, 1, 1, 3, 1));
            var (s, ids) = Build(items);
            Assert.Equal(0, LineAdjacency.NeighborCount(s, ids[3]));
            Assert.Equal(0, LineAdjacency.NeighborCount(s, ids[4]));
            Assert.Single(LineAdjacency.ActiveEntries(s, "Mine"));
            double m = LineTree.MergeMultiplier(s);
            Assert.Equal(s.Layout.Get("Mine").BaseRate * Mult(s, m, 1), LineSim.Capacity(s, "Mine"), 9);
        }

        [Fact]
        public void DifferentStagesTouching_GiveNoBonus()
        {
            var (s, ids) = Build(Upper());
            foreach (int id in ids) Assert.Equal(0, LineAdjacency.NeighborCount(s, id)); // 異なる工程の接触は数えない
        }

        [Fact]
        public void DifferentTierAndRarity_StillCount()
        {
            var items = Upper();
            items.Add(new Piece("Mine", LineShape.Domino, 1, 1, 1, 1));
            items.Add(new Piece("Mine", LineShape.Domino, LineUnit.Make(3, 2), 2, 1, 1)); // Lv3・レア
            var (s, _) = Build(items);
            double m = LineTree.MergeMultiplier(s);
            double want = s.Layout.Get("Mine").BaseRate * (Mult(s, m, 1) + Mult(s, m, LineUnit.Make(3, 2))) * 1.1;
            Assert.Equal(want, LineSim.Capacity(s, "Mine"), 9);
        }

        [Fact]
        public void BoostX3_MultipliesWithBonus()
        {
            var items = Upper();
            items.Add(new Piece("Mine", LineShape.Domino, 1, 1, 1, 1));
            items.Add(new Piece("Mine", LineShape.Domino, 2, 2, 1, 1));
            var (s, _) = Build(items);
            double m = LineTree.MergeMultiplier(s);
            s.BoostStage = "Mine"; s.BoostPieceId = s.Board.Pieces.First(p => p.Equipment.Kind == LineKind.Mine && p.Equipment.Unit == 2).Id; s.BoostLeft = 30;
            double want = s.Layout.Get("Mine").BaseRate * (Mult(s, m, 1) * 1.1 + Mult(s, m, 2) * 1.1 * LineFacilityBoost.Multiplier);
            Assert.Equal(want, LineSim.Capacity(s, "Mine"), 9);
        }

        // ---- LineSim と LineScreen の式の一致 ----

        [Fact]
        public void ScreenAndSim_AgreeOnPerUnitSpeed()
        {
            var items = Upper();
            items.Add(new Piece("Mine", LineShape.Domino, 1, 1, 1, 1));
            items.Add(new Piece("Mine", LineShape.Domino, 2, 2, 1, 1));
            var (s, _) = Build(items);
            var def = s.Layout.Get("Mine");
            double perMin = LineScreen.UnitPerMin(s, "Mine", 1) + LineScreen.UnitPerMin(s, "Mine", 2);
            Assert.Equal(LineSim.Capacity(s, "Mine") * 60 * def.OutputCount, perMin, 9);
            foreach (int u in new[] { 1, 2 })
                Assert.Equal(LineScreen.UnitPerMin(s, "Mine", u) / (60 * def.OutputCount), 1.0 / LineScreen.CycleSeconds(s, "Mine", u), 9);
            // 画面用の報告にも倍率が出る
            var rep = LineAnalysis.Report(s).Stages.First(r => r.Id == "Mine");
            Assert.All(rep.UnitBonus, b => Assert.Equal(1.1, b, 9));
        }

        // ---- 位置を見ない状態・盤の変化 ----

        [Fact]
        public void AssumeConnected_HasNoBonus()
        {
            var (s, _) = Build(Upper().Concat(new[] { new Piece("Mine", LineShape.Domino, 1, 1, 1, 1), new Piece("Mine", LineShape.Domino, 1, 2, 1, 1) }));
            s.AssumeConnected = true;
            double m = LineTree.MergeMultiplier(s);
            Assert.Equal(s.Layout.Get("Mine").BaseRate * Mult(s, m, 1) * 2, LineSim.Capacity(s, "Mine"), 9);
        }

        [Fact]
        public void RemovingNeighbor_DropsBonus()
        {
            var items = Upper();
            items.Add(new Piece("Mine", LineShape.Domino, 1, 1, 1, 1));
            items.Add(new Piece("Mine", LineShape.Domino, 1, 2, 1, 1));
            var (s, ids) = Build(items);
            Assert.Equal(1, LineAdjacency.NeighborCount(s, ids[3]));
            s.Board.Remove(ids[4]);
            s.Units["Mine"].RemoveAt(0);
            Assert.Equal(0, LineAdjacency.NeighborCount(s, ids[3]));
        }
    }
}

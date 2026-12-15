using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>設備の形 (ポリオミノ。Issue #278): マス数・回転・重複排除・速さ・出る確率。</summary>
    public class LineShapeTests
    {
        private static string Key(IEnumerable<LineCell> cells) => string.Join("|", cells);

        [Fact]
        public void TenShapesWithTwoToFourCells()
        {
            Assert.Equal(10, LineShapes.All.Length);
            Assert.Equal(10, LineShapes.All.Select(s => (int)s).Distinct().Count()); // 形の Id は重ならない
            Assert.Equal(new[] { 2, 3, 3, 4, 4, 4, 4, 4, 4, 4 }, LineShapes.All.Select(LineShapes.CellCount).ToArray());
        }

        [Theory]
        [InlineData(LineShape.Domino, 2)]
        [InlineData(LineShape.I3, 2)]
        [InlineData(LineShape.L3, 4)]
        [InlineData(LineShape.I4, 2)]
        [InlineData(LineShape.L4, 4)]
        [InlineData(LineShape.J4, 4)]
        [InlineData(LineShape.T4, 4)]
        [InlineData(LineShape.O4, 1)]
        [InlineData(LineShape.S4, 2)]
        [InlineData(LineShape.Z4, 2)]
        public void DistinctRotationsDropRepeats(LineShape s, int count)
        {
            Assert.Equal(count, LineShapes.DistinctRotationCount(s));
            var keys = LineShapes.DistinctRotations(s).Select(Key).ToList();
            Assert.Equal(count, keys.Distinct().Count());
            // 4回回すと全部の向きがこの中のどれかになる
            for (int r = 0; r < 4; r++) Assert.Contains(Key(LineShapes.Cells(s, r)), keys);
        }

        [Fact]
        public void RotatingFourTimesComesBack_AndCellsAreNormalized()
        {
            foreach (var s in LineShapes.All)
            {
                var c0 = LineShapes.Cells(s, 0);
                var c = c0;
                for (int i = 0; i < 4; i++) c = LineShapes.Rotate90(c);
                Assert.Equal(Key(c0), Key(c));
                Assert.Equal(Key(c0), Key(LineShapes.Cells(s, 4)));
                Assert.Equal(Key(LineShapes.Cells(s, 3)), Key(LineShapes.Cells(s, -1)));
                for (int r = 0; r < 4; r++)
                {
                    var cells = LineShapes.Cells(s, r);
                    Assert.Equal(LineShapes.CellCount(s), cells.Count);
                    Assert.Equal(0, cells.Min(x => x.X));   // 左上が (0,0)
                    Assert.Equal(0, cells.Min(x => x.Y));
                    Assert.Equal(cells.Count, cells.Distinct().Count());
                    // 全部のマスがつながっている (辺で接する)
                    var seen = new HashSet<LineCell> { cells[0] };
                    var todo = new Queue<LineCell>(seen);
                    while (todo.Count > 0)
                    {
                        var p = todo.Dequeue();
                        foreach (var q in cells)
                            if (System.Math.Abs(q.X - p.X) + System.Math.Abs(q.Y - p.Y) == 1 && seen.Add(q)) todo.Enqueue(q);
                    }
                    Assert.Equal(cells.Count, seen.Count);
                }
            }
        }

        [Fact]
        public void KnownCellsOfTheBaseOrientations()
        {
            Assert.Equal("(0,0)|(1,0)", Key(LineShapes.Cells(LineShape.Domino, 0)));
            Assert.Equal("(0,0)|(0,1)", Key(LineShapes.Cells(LineShape.Domino, 1)));          // 90度で縦に
            Assert.Equal("(0,0)|(0,1)|(1,1)", Key(LineShapes.Cells(LineShape.L3, 0)));
            Assert.Equal("(0,0)|(1,0)|(0,1)|(1,1)", Key(LineShapes.Cells(LineShape.O4, 0)));
            Assert.Equal("(0,0)|(1,0)|(2,0)|(1,1)", Key(LineShapes.Cells(LineShape.T4, 0)));
        }

        [Fact]
        public void MirrorImagesAreSeparateShapes()
        {
            // L字とJ字、S字とZ字は回しても重ならない (鏡像は別の形)。3マスのL字は鏡像が回転と同じなので1つだけ
            foreach (var (a, b) in new[] { (LineShape.L4, LineShape.J4), (LineShape.S4, LineShape.Z4) })
            {
                var ka = LineShapes.DistinctRotations(a).Select(Key).ToHashSet();
                Assert.DoesNotContain(Key(LineShapes.Cells(b, 0)), ka);
                Assert.Equal(LineShapes.DistinctRotationCount(a), LineShapes.DistinctRotationCount(b));
            }
            // 全形状の重ならない向きの合計
            Assert.Equal(2 + 2 + 4 + 2 + 4 + 4 + 4 + 1 + 2 + 2, LineShapes.All.Sum(LineShapes.DistinctRotationCount));
        }

        [Fact]
        public void NoTwoShapesAreTheSameUnderRotation()
        {
            var all = new List<string>();
            foreach (var s in LineShapes.All) all.AddRange(LineShapes.DistinctRotations(s).Select(Key));
            Assert.Equal(all.Count, all.Distinct().Count());
        }

        [Fact]
        public void NormalizeShiftsAndSorts()
        {
            var n = LineShapes.Normalize(new[] { new LineCell(5, 7), new LineCell(4, 7), new LineCell(4, 8) });
            Assert.Equal("(0,0)|(1,0)|(0,1)", Key(n));
            Assert.Empty(LineShapes.Normalize(new LineCell[0]));
        }

        [Fact]
        public void CanonicalRotationFoldsEqualOrientations()
        {
            Assert.Equal(0, LineShapes.CanonicalRotation(LineShape.O4, 3));
            Assert.Equal(0, LineShapes.CanonicalRotation(LineShape.I4, 2));
            Assert.Equal(1, LineShapes.CanonicalRotation(LineShape.I4, 3));
            Assert.Equal(3, LineShapes.CanonicalRotation(LineShape.L4, 3));
        }

        [Fact]
        public void BiggerShapesAreFaster_SpeedIsProportionalToCells()
        {
            foreach (var a in LineShapes.All)
                foreach (var b in LineShapes.All)
                    if (LineShapes.CellCount(a) > LineShapes.CellCount(b))
                        Assert.True(LineShapes.SpeedMultiplier(a) > LineShapes.SpeedMultiplier(b));
            Assert.Equal(1.0, LineShapes.SpeedMultiplier(LineShape.Domino), 9);
            Assert.Equal(1.5, LineShapes.SpeedMultiplier(LineShape.I3), 9);
            Assert.Equal(2.0, LineShapes.SpeedMultiplier(LineShape.T4), 9);
            Assert.Equal(LineShapes.SpeedMultiplier(LineShape.O4), LineShapes.SpeedMultiplier(LineShape.Domino) * 2, 9);
        }

        [Fact]
        public void PickFollowsTheWeights()
        {
            Assert.Equal(90, LineShapes.TotalWeight);
            Assert.Equal(LineShape.Domino, LineShapes.Pick(0));
            Assert.Equal(LineShape.Z4, LineShapes.Pick(0.9999999));
            var counts = new Dictionary<LineShape, int>();
            const int n = 9000;
            for (int i = 0; i < n; i++)
            {
                var s = LineShapes.Pick((i + 0.5) / n);
                counts[s] = counts.TryGetValue(s, out var c) ? c + 1 : 1;
            }
            foreach (var s in LineShapes.All) Assert.Equal(LineShapes.Weight(s) * (n / LineShapes.TotalWeight), counts[s]); // 重みの比どおり (等間隔の u なので ±1 以内)
            Assert.True(LineShapes.Weight(LineShape.Domino) > LineShapes.Weight(LineShape.I4)); // 小さい形ほど出やすい
        }

        [Fact]
        public void EquipmentKeepsUnitEncodingAndMultipliesBySpeed()
        {
            int unit = LineUnit.Make(3, 2);
            var e = LineEquipment.FromUnit(LineKind.Process, LineShape.T4, unit);
            Assert.Equal(3, e.Tier);
            Assert.Equal(2, e.Rarity);
            Assert.Equal(unit, e.Unit);
            Assert.Equal(4, e.CellCount);
            Assert.Equal(LineUnit.SpeedMultiplier(unit, 2.5) * 2.0, e.SpeedMultiplier(2.5), 9);
            Assert.Equal(new LineEquipment(LineKind.Process, LineShape.T4, 3, 2), e);
            Assert.Equal(1, new LineEquipment(LineKind.Mine, LineShape.Domino, -5, -1).Tier);
        }

        [Fact]
        public void KindsMapToTheOldFacilityKindsAndBack()
        {
            foreach (var k in LineKinds.All) Assert.Equal(k, LineKinds.FromFacilityKind(LineKinds.ToFacilityKind(k)));
            Assert.Equal("精錬", LineKinds.StageName(LineKind.Smelt));
            Assert.Equal("speed_smelt", LineKinds.SpeedNode(LineKind.Smelt)); // IDも「精錬」のまま (Smelt / speed_smelt / ln_smelt)
            Assert.Equal(4, LineKinds.All.Length);
        }
    }
}

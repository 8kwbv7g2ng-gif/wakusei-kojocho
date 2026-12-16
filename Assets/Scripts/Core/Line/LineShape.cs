using System;
using System.Collections.Generic;
using System.Linq;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 設備の形 (ポリオミノ。2〜4マス)。Issue #278・docs/shared-decisions.md「パズル配置式」。
    /// ドミノ(2)／直線・L字(3)／直線・L字・J字・T字・正方形・S字・Z字(4)。回転 (90度×4) は許し、鏡像は別の形として持つ
    /// (L字とJ字、S字とZ字。3マスのL字は鏡像が回転と同じ形になるので1つだけ)。
    /// 形の Id (整数) は仮の採番。盤面の置き方 (位置・向き) は #280 側で持つ。
    /// </summary>
    public enum LineShape
    {
        Domino = 1,
        I3 = 2,
        L3 = 3,
        I4 = 4,
        L4 = 5,
        J4 = 6,
        T4 = 7,
        O4 = 8,
        S4 = 9,
        Z4 = 10,
    }

    /// <summary>盤面のマス (x = 右、y = 下。回転の向き 0〜3 は時計回りの 90 度ずつ)。</summary>
    public readonly struct LineCell : IEquatable<LineCell>, IComparable<LineCell>
    {
        public readonly int X, Y;
        public LineCell(int x, int y) { X = x; Y = y; }
        public bool Equals(LineCell o) => X == o.X && Y == o.Y;
        public override bool Equals(object obj) => obj is LineCell c && Equals(c);
        public override int GetHashCode() => X * 397 ^ Y;
        public int CompareTo(LineCell o) => Y != o.Y ? Y.CompareTo(o.Y) : X.CompareTo(o.X);
        public override string ToString() => $"({X},{Y})";
    }

    public static class LineShapes
    {
        /// <summary>全形状 (Id の順)。</summary>
        public static readonly LineShape[] All =
        {
            LineShape.Domino, LineShape.I3, LineShape.L3, LineShape.I4, LineShape.L4,
            LineShape.J4, LineShape.T4, LineShape.O4, LineShape.S4, LineShape.Z4,
        };

        /// <summary>向き 0 の形 (行 = y、'#' がマス)。</summary>
        private static string[] Pattern(LineShape s) => s switch
        {
            LineShape.Domino => new[] { "##" },
            LineShape.I3 => new[] { "###" },
            LineShape.L3 => new[] { "#.", "##" },
            LineShape.I4 => new[] { "####" },
            LineShape.L4 => new[] { "#.", "#.", "##" },
            LineShape.J4 => new[] { ".#", ".#", "##" },
            LineShape.T4 => new[] { "###", ".#." },
            LineShape.O4 => new[] { "##", "##" },
            LineShape.S4 => new[] { ".##", "##." },
            LineShape.Z4 => new[] { "##.", ".##" },
            _ => throw new ArgumentOutOfRangeException(nameof(s)),
        };

        private static readonly Dictionary<LineShape, LineCell[]> Base = All.ToDictionary(s => s, s => FromPattern(Pattern(s)));
        private static readonly Dictionary<LineShape, LineCell[][]> Distinct = All.ToDictionary(s => s, s => BuildDistinct(Base[s]));

        private static LineCell[] FromPattern(string[] rows)
        {
            var cells = new List<LineCell>();
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] == '#') cells.Add(new LineCell(x, y));
            return Normalize(cells);
        }

        /// <summary>左上を (0,0) にそろえ、(y, x) の順に並べる (同じ形かどうかの比べ方に使う)。</summary>
        public static LineCell[] Normalize(IEnumerable<LineCell> cells)
        {
            var list = cells.ToList();
            if (list.Count == 0) return new LineCell[0];
            int minX = list.Min(c => c.X), minY = list.Min(c => c.Y);
            var r = list.Select(c => new LineCell(c.X - minX, c.Y - minY)).ToList();
            r.Sort();
            return r.ToArray();
        }

        /// <summary>時計回りに 90 度回す (x,y) → (−y,x) のあと左上にそろえる。</summary>
        public static LineCell[] Rotate90(IEnumerable<LineCell> cells)
            => Normalize(cells.Select(c => new LineCell(-c.Y, c.X)));

        private static LineCell[][] BuildDistinct(LineCell[] start)
        {
            var seen = new HashSet<string>();
            var list = new List<LineCell[]>();
            var cur = start;
            for (int i = 0; i < 4; i++)
            {
                if (seen.Add(string.Join("|", cur))) list.Add(cur);
                cur = Rotate90(cur);
            }
            return list.ToArray();
        }

        /// <summary>マス数 (2〜4)。</summary>
        public static int CellCount(LineShape s) => Base[s].Length;

        /// <summary>向き (0〜3。時計回りに 90 度ずつ) のマス。左上を (0,0) にそろえて (y, x) の順。向きは 4 で一周。</summary>
        public static IReadOnlyList<LineCell> Cells(LineShape s, int rotation)
        {
            var cur = Base[s];
            int r = ((rotation % 4) + 4) % 4;
            for (int i = 0; i < r; i++) cur = Rotate90(cur);
            return cur;
        }

        /// <summary>回して重ならない向きだけ (重複排除)。正方形は 1、直線・S字・Z字は 2、ほかは 4。</summary>
        public static IReadOnlyList<IReadOnlyList<LineCell>> DistinctRotations(LineShape s) => Distinct[s];

        public static int DistinctRotationCount(LineShape s) => Distinct[s].Length;

        /// <summary>向き (0〜3) を、同じ形になる向きのうち一番小さい向きにそろえる (回して同じ形なら同じ値)。</summary>
        public static int CanonicalRotation(LineShape s, int rotation)
        {
            string key = string.Join("|", Cells(s, rotation));
            for (int i = 0; i < 4; i++)
                if (string.Join("|", Cells(s, i)) == key) return i;
            return 0;
        }

        // ---- 速さ・出る確率 (仮置き。#295 で試算し直す) ----

        /// <summary>
        /// 形ごとの基礎の速さの倍率 (大きい形は速い。基礎の速さ ∝ マス数)。ドミノ (2マス) = 1、3マス = 1.5、4マス = 2。
        /// いまの設備 1 台の速さ (段位1 = 1) は 2マスの形を基準にする。
        /// </summary>
        public const int SpeedBaseCells = 2;
        public static double SpeedMultiplier(LineShape s) => (double)CellCount(s) / SpeedBaseCells;

        /// <summary>
        /// ショップに出る形の重み (表は LineDefs.ShapeWeights。仮置き。小さい形ほど出やすい。合計 <see cref="TotalWeight"/>):
        /// ドミノ20／直線3・L字3 各12／直線4・L字・J字・Z字・S字 各6〜7／T字7・正方形8。
        /// </summary>
        public static int Weight(LineShape s)
        {
            foreach (var (shape, w) in LineDefs.ShapeWeights) if (shape == s) return w;
            return 0;
        }

        public static int TotalWeight => All.Sum(Weight);

        /// <summary>レア度つきの重み (Issue #286。基本の重み × <see cref="LineDefs.RareShapeFactors"/>)。レア度 0 は <see cref="Weight(LineShape)"/> と同じ。</summary>
        public static int Weight(LineShape s, int rarity)
        {
            int r = Math.Max(0, Math.Min(LineUnit.MaxRarity, rarity));
            int cells = Math.Max(2, Math.Min(4, CellCount(s)));
            return Weight(s) * LineDefs.RareShapeFactors[r][cells - 2];
        }

        public static int TotalWeightOf(int rarity)
        {
            int n = 0;
            foreach (var s in All) n += Weight(s, rarity);
            return n;
        }

        /// <summary>0〜1 未満の乱数 u から形を選ぶ (重みつき。レア度が高いほど、レアの重みに偏る #286)。</summary>
        public static LineShape Pick(double u, int rarity = 0)
        {
            double total = TotalWeightOf(rarity);
            double t = Math.Min(Math.Max(u, 0), 0.999999999) * total, acc = 0;
            foreach (var s in All)
            {
                acc += Weight(s, rarity);
                if (t < acc) return s;
            }
            for (int i = All.Length - 1; i >= 0; i--) if (Weight(All[i], rarity) > 0) return All[i];
            return All[All.Length - 1];
        }

        public static string Name(LineShape s) => s switch
        {
            LineShape.Domino => "ドミノ",
            LineShape.I3 => "直線3",
            LineShape.L3 => "L字3",
            LineShape.I4 => "直線4",
            LineShape.L4 => "L字",
            LineShape.J4 => "J字",
            LineShape.T4 => "T字",
            LineShape.O4 => "正方形",
            LineShape.S4 => "S字",
            LineShape.Z4 => "Z字",
            _ => "",
        };
    }

    /// <summary>
    /// 設備1台 (種類・形・段位・レア度)。盤面の位置・向きは #280 側で持つ。
    /// 段位とレア度は既存の整数 (<see cref="LineUnit"/>。LineState.Units の中身) と同じ値で持ち、セーブの形は変えない
    /// (形をセーブに入れるのは #289 の版上げとまとめる)。
    /// </summary>
    public readonly struct LineEquipment : IEquatable<LineEquipment>
    {
        public readonly LineKind Kind;
        public readonly LineShape Shape;
        public readonly int Tier, Rarity;

        public LineEquipment(LineKind kind, LineShape shape, int tier = 1, int rarity = 0)
        {
            Kind = kind; Shape = shape;
            Tier = Math.Max(1, tier);
            Rarity = Math.Max(0, Math.Min(LineUnit.MaxRarity, rarity));
        }

        /// <summary>既存の整数 (段位 + 100×レア度) から作る。</summary>
        public static LineEquipment FromUnit(LineKind kind, LineShape shape, int unit)
            => new LineEquipment(kind, shape, LineUnit.Tier(unit), LineUnit.Rarity(unit));

        public int Unit => LineUnit.Make(Tier, Rarity);
        public int CellCount => LineShapes.CellCount(Shape);

        /// <summary>1台の速さの倍率 = 段位・レア度の倍率 × 形の倍率 (大きい形は速い)。</summary>
        public double SpeedMultiplier(double mergeMultiplier)
            => LineUnit.SpeedMultiplier(Unit, mergeMultiplier) * LineShapes.SpeedMultiplier(Shape);

        public bool Equals(LineEquipment o) => Kind == o.Kind && Shape == o.Shape && Tier == o.Tier && Rarity == o.Rarity;
        public override bool Equals(object obj) => obj is LineEquipment e && Equals(e);
        public override int GetHashCode() => ((((int)Kind * 31) + (int)Shape) * 31 + Tier) * 31 + Rarity;
    }
}

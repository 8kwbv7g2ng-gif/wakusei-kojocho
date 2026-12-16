using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 設備の生成 (Issue #279・docs/shared-decisions.md「パズル配置式」)。設備が手に入る道すじはすべてここを通る:
    /// ショップのカード・直接購入 (Lv1)・宝箱・レア設備ショップ・着陸時の設備。
    /// - 工程は呼び出し側が先に決める (いまの重なり回避・律速の工程などはそのまま)。形はその工程ごとに独立に引く
    /// - 形は <see cref="LineDefs.ShapeWeights"/> の重みで引く。レア度・段位・工程とは無関係 (高 Lv ほど大きい形、などにしない)
    /// - 決定的: 同じ種 (惑星・ショップの回数・入れ替え回数・カード番号・RunSeed) なら同じ形。乱数の状態はセーブしない。
    ///   形の引きは専用の乱数なので、段位・レア度・工程の引きの並びは変わらない
    /// 値を変えたら Tools/line_sim.py の SHAPE_WEIGHTS も合わせる。
    /// </summary>
    public static class LineGen
    {
        /// <summary>道すじごとの印 (種に混ぜる。ほかの道すじと同じ形が並ばないように)。</summary>
        public const int PathShop = 1, PathDirect = 2, PathChest = 3, PathRareShop = 4, PathLand = 5;

        /// <summary>
        /// 道すじ path の index 番目 (カード番号・買った台数・工程の番号など) の種。
        /// 惑星・ショップの回数・入れ替え回数・RunSeed は状態から取る。
        /// </summary>
        public static int SeedFor(LineState s, int path, int index)
        {
            unchecked
            {
                int h = 6007;
                h = h * 31 + (s?.Planet ?? 0);
                h = h * 31 + (s?.ShopVisits ?? 0);
                h = h * 31 + (s?.Rerolls ?? 0);
                h = h * 31 + index;
                h = h * 31 + path;
                return h;
            }
        }

        /// <summary>設備1台を生成する入口。形は seed と種類 (工程) から決まる。段位・レア度は呼び出し側が決めたものをそのまま持たせる。</summary>
        public static LineEquipment Roll(LineState s, int seed, LineKind kind, int tier = 1, int rarity = 0)
            => new LineEquipment(kind, RollShape(s, seed, kind), tier, rarity);

        /// <summary>形だけを引く (<see cref="Roll"/> と同じ引き)。</summary>
        public static LineShape RollShape(LineState s, int seed, LineKind kind)
        {
            unchecked
            {
                int h = seed;
                h = h * 31 + (s?.RunSeed ?? 0);
                h = h * 31 + (int)kind;
                return LineShapes.Pick(new Random(h).NextDouble());
            }
        }

        /// <summary>工程 stage の種類。工程が見つからなければ採掘。</summary>
        public static LineKind KindOf(LineState s, string stage) => s?.Layout?.Get(stage)?.Kind ?? LineKind.Mine;

        /// <summary>工程 stage の設備を生成する (<see cref="Roll"/> に工程の種類を渡すだけ)。</summary>
        public static LineEquipment RollFor(LineState s, int seed, string stage, int tier = 1, int rarity = 0)
            => Roll(s, seed, KindOf(s, stage), tier, rarity);

        /// <summary>
        /// 生成した設備を渡す: 工程に空き枠があれば置き、無ければ手持ち (置き待ち) に入れる (Issue #279)。
        /// 手持ちに入れたら true。なぜ: 置ける場所が無いときに設備が消えないようにするため (ショップの保証枚数は設けない)。
        /// </summary>
        public static bool Give(LineState s, string stage, LineEquipment e)
        {
            if (s == null || stage == null) return false;
            if (LineShop.HasFreeSlot(s, stage) && s.Units.TryGetValue(stage, out var units))
            {
                units.Add(e.Unit);
                LineUnit.SortDesc(units);
                s.BestTier = Math.Max(s.BestTier, e.Tier);
                return false;
            }
            s.Hand.Add(new LineHandItem(stage, e));
            return true;
        }

        /// <summary>手持ちの index 番目を、工程に空き枠があれば置く。置けたら true (盤面ができたら #280 側で置き方を決める)。</summary>
        public static bool PlaceFromHand(LineState s, int index)
        {
            if (s == null || index < 0 || index >= s.Hand.Count) return false;
            var h = s.Hand[index];
            if (!LineShop.HasFreeSlot(s, h.Stage) || !s.Units.TryGetValue(h.Stage, out var units)) return false;
            s.Hand.RemoveAt(index);
            units.Add(h.Equipment.Unit);
            LineUnit.SortDesc(units);
            s.BestTier = Math.Max(s.BestTier, h.Equipment.Tier);
            return true;
        }

        /// <summary>
        /// 手持ちの index 番目を捨てる (払い戻しは無い)。ショップを開いている間も捨てられる (Issue #279 の追加。ショップの開閉は見ない)。
        /// なぜ: 手持ちが置けない設備で埋まっても、ショップ中に整理できるようにするため。
        /// </summary>
        public static bool DiscardFromHand(LineState s, int index)
        {
            if (s == null || index < 0 || index >= s.Hand.Count) return false;
            s.Hand.RemoveAt(index);
            return true;
        }
    }

    /// <summary>手持ち (置き待ち) の設備1台: 置く工程と、形・段位・レア度。</summary>
    public readonly struct LineHandItem
    {
        public readonly string Stage;
        public readonly LineEquipment Equipment;
        public LineHandItem(string stage, LineEquipment e) { Stage = stage; Equipment = e; }
    }
}

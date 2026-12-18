using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 設備の生成の入口 (Issue #279・docs/shared-decisions.md「パズル配置式」)。設備が手に入る道すじ
    /// (ショップのカード・直接購入・宝箱・レア設備ショップ・着陸時) の形は、すべて <see cref="ShapeAt"/> を通る
    /// (LineBoardOps.ShapeFor / OfferShape / NextBuyShape / GoodShape は、ここへ種を渡すだけ)。
    /// - 工程は呼び出し側が先に決める (重なり回避・律速の工程はそのまま)。形は種ごとに独立に、<see cref="LineDefs.ShapeWeights"/> の重みで引く
    /// - 形は段位・工程の引きと独立 (高 Lv ほど大きい形、などはしない)。レア度だけは重みを変える (Issue #286・仮置き: レアは小さい形に偏り、伝説は4マスだけ。LineDefs.RareShapeFactors)
    /// - 決定的: 同じ種 (ラン・惑星・番号・ショップの回数・入れ替え回数) なら同じ形。乱数の状態はセーブしない
    /// 値を変えたら Tools/line_sim.py の SHAPE_WEIGHTS も合わせる。
    /// </summary>
    public static class LineGen
    {
        /// <summary>設備1台を生成する入口。形は seed と種類 (工程) から決まる。段位・レア度は呼び出し側が決めたものをそのまま持たせる。</summary>
        public static LineEquipment Roll(LineState s, int seed, LineKind kind, int tier = 1, int rarity = 0)
            => new LineEquipment(kind, ShapeAt(s, seed, (int)kind, rarity), tier, rarity);

        /// <summary>種 (ラン・惑星・a・b) から形を1つ選ぶ (重みつき。LineShapes.Pick)。同じ値なら同じ形。レア度 0 は #279 のまま (照合データも変わらない)。</summary>
        public static LineShape ShapeAt(LineState s, int a, int b = 0, int rarity = 0)
        {
            if (s?.ShapeOverride != null) return s.ShapeOverride.Value; // 確かめ用に形を固定
            if (s?.TutorialShape != null && LineStore.IsOpen(s)) return s.TutorialShape.Value; // 最初の案内のショップだけ (Issue #294。閉じたら効かない)
            unchecked
            {
                int h = 40503;
                h = h * 31 + (s?.RunSeed ?? 0);
                h = h * 31 + (s?.Planet ?? 0);
                h = h * 31 + a;
                h = h * 31 + b;
                h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12; h *= 0x297a2d39; h ^= h >> 15;
                return LineShapes.Pick((h & 0x7fffffff) / (double)0x80000000, rarity);
            }
        }
    }
}

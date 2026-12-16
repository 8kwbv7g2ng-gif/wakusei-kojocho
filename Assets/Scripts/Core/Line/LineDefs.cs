using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 新核 (マージ＋インクリメンタル＋ボトルネック最適化) の、どの惑星の工場にも共通の数字。
    /// 工程の並び・レシピ・速さ・値段・船の目標 (Cr)は、惑星ごとの工場の表 (LineLayout / LineLayouts) に書く。
    /// 旧核 (グリッド・ベルト・収取場所。FactorySim) とは別の型で持ち、旧核のコードには触らない。
    /// 値を変えたら Tools/line_sim.py も合わせる (照合テストが落ちる)。
    /// </summary>
    public static class LineDefs
    {
        /// <summary>マージで1段上がるごとの速さの倍率 (Lv5 まで)。2台 (1+1) を1台 (2.5) にするので、合計は 1.25 倍になり枠が1つ空く。</summary>
        public const double MergeMultiplier = 2.5;
        /// <summary>隣接ボーナス (Issue #282): 辺で接している同じ工程の設備 1 台ごとに足される速さの割合 (+10%)。</summary>
        public const double AdjacencyBonusPerNeighbor = 0.10;
        /// <summary>隣接ボーナスの上限 (+30%。3 台の接触で頭打ち)。</summary>
        public const double AdjacencyBonusMax = 0.30;
        /// <summary>
        /// 設備を買うたびに、その工程の次の値段が何倍になるか (変更前 1.35)。
        /// Issue #186: 買った台数は惑星をまたいで数えるので、2周目には組立の Lv1 が 1 万 Cr を超え、Lv3 のカードは目標に近い値段になっていた。
        /// </summary>
        public const double PriceGrowth = 1.25;
        /// <summary>
        /// 惑星に着いたとき、どの工程も「買った台数」をこの値 × 惑星番号にそろえる (Issue #226)。
        /// 前の惑星の買った台数をそのまま持ち越すと、着いたときの値段が工程ごと・遊び方ごとに 90 Cr〜14 万 Cr までばらついていた。
        /// そろえると、着いたときの値段は「基本の値段 × 1.25^(惑星番号)」の同じ比になる。目標額は変えない。
        /// </summary>
        public const int StartBoughtPerPlanet = 1;
        /// <summary>工程の間の置き場の上限 (個)。満杯なら前の工程が止まり、空なら後ろの工程が待つ。</summary>
        public const double BufferCap = 60;
        /// <summary>
        /// 手持ち (買ったあとの置き待ち) に入れられる設備の数 (仮。Issue #280。ユーザー決定は「手持ちあり」まで。数は未定)。
        /// (変更前: 1工程に置ける台数の上限 BaseSlotCap = 3 (+惑星番号)。台数の上限は盤の広さに置き換えた)
        /// </summary>
        public const int HandCap = 3;
        /// <summary>
        /// 盤の最大の大きさ (仮。Issue #291。拡張は 開拓ツリー4＋スキル1＋プロトコル最大3＝8 回までなので、足りる大きさにしてある)。
        /// 盤の基本は <see cref="LineBoard.DefaultCols"/>×<see cref="LineBoard.DefaultRows"/> (6×7)。数は #295 で試算し直す。
        /// </summary>
        public const int BoardMaxCols = 10, BoardMaxRows = 11;
        /// <summary>
        /// 形ごとの値段の係数 (仮。Issue #287): 基本の値段 × マス数に応じた係数。ドミノ ×1.0／3マス ×1.5／4マス ×2.0。
        /// なぜ: 形ごとの基礎の速さ (<see cref="LineShapes.SpeedMultiplier"/>。マス数÷2) と同じ比にして、速い形ほど高くする。
        /// 値を変えたら Tools/line_sim.py の shape_price_factor も合わせる。
        /// </summary>
        public static double ShapePriceFactor(LineShape shape) => LineShapes.SpeedMultiplier(shape);
        /// <summary>設備を売るときの売値の割合 (仮。Issue #280。売るかストック (手持ち) に入れるかは選べる。割合は未定)。</summary>
        public const double SellRate = 0.5;
        /// <summary>
        /// 始めたときのお金 (Cr)。最初の案内 (Issue #72) の手順1〜2で、一番安い工程 (惑星0 の採掘: 15 と 20 Cr) を
        /// 待たずに2台買える額。
        /// </summary>
        public const double StartCredits = 35;

        /// <summary>設備の最高 Lv (Lv30 化。docs/shared-decisions.md の案1)。</summary>
        public const int MaxTier = 30;
        /// <summary>同じ Lv の2台マージで届く最高の Lv。ここから先は同じ工程の設備を素材にして強化する (LineShop.TryUpgrade)。</summary>
        public const int MergeMaxTier = 5;
        /// <summary>強化1段の速さの倍率: Lv6〜<see cref="HighUpTo"/> は ×1.3、その先 Lv30 までは ×1.18。</summary>
        public const double HighMultiplier = 1.3, TopMultiplier = 1.18;
        public const int HighUpTo = 15;

        /// <summary>
        /// 段位 tier の設備1台の速さの倍率 (段位1 = 1)。Lv5 まではマージの倍率 (ふつう ×2.5) を段の数だけ、
        /// Lv6〜15 は1段 ×1.3、Lv16〜30 は1段 ×1.18 を掛ける。
        /// </summary>
        public static double TierMultiplier(int tier, double mergeMultiplier = MergeMultiplier)
        {
            tier = Math.Min(Math.Max(1, tier), MaxTier);
            return Math.Pow(mergeMultiplier, Math.Min(tier, MergeMaxTier) - 1)
                   * Math.Pow(HighMultiplier, Math.Max(0, Math.Min(tier, HighUpTo) - MergeMaxTier))
                   * Math.Pow(TopMultiplier, Math.Max(0, tier - HighUpTo));
        }

        /// <summary>
        /// Lv toTier へ強化するときに素材として消える、同じ工程の設備の台数 (案1): Lv6〜10 は1台、Lv11〜20 は2台、Lv21〜30 は3台。
        /// Lv5 まで (マージで上げる) と Lv30 より上は 0。
        /// </summary>
        public static int UpgradeMaterials(int toTier)
            => toTier <= MergeMaxTier || toTier > MaxTier ? 0 : toTier <= 10 ? 1 : toTier <= 20 ? 2 : 3;

        /// <summary>
        /// 設備の形の出現テーブル (形, 重み)。Issue #279。ショップ・直接購入・宝箱・レア設備ショップ・着陸時のすべてがこの表で引く (LineGen)。
        /// 仮置き (PR #299 の値のまま。#295 で試算し直す): ドミノ20／直線3・L字3 各12／直線4・T字 各7／L字・J字・S字・Z字 各6／正方形8、合計90。
        /// 形はレア度・段位・工程と無関係に引く (高 Lv ほど大きい形、などはしない)。値を変えたら Tools/line_sim.py の SHAPE_WEIGHTS も合わせる。
        /// </summary>
        public static readonly (LineShape Shape, int Weight)[] ShapeWeights =
        {
            (LineShape.Domino, 20),
            (LineShape.I3, 12),
            (LineShape.L3, 12),
            (LineShape.I4, 7),
            (LineShape.L4, 6),
            (LineShape.J4, 6),
            (LineShape.T4, 7),
            (LineShape.O4, 8),
            (LineShape.S4, 6),
            (LineShape.Z4, 6),
        };

        /// <summary>
        /// レア度ごとの形の重みの掛け率 (Issue #286・仮置き。#295 で試算し直す)。[レア度 0〜3][マス数 2〜4 → 0〜2]。
        /// ふつう・エピックは掛けない (形はレア度と独立)。レア (1) は小さい形 (2〜3マス) を 2 倍出やすくし、伝説 (3) は 4 マスの形だけ。
        /// 値を変えたら Tools/line_sim.py の RARE_SHAPE_FACTORS も合わせる。
        /// </summary>
        public static readonly int[][] RareShapeFactors =
        {
            new[] { 1, 1, 1 }, // ふつう
            new[] { 2, 2, 1 }, // レア: 小さい形に偏る
            new[] { 1, 1, 1 }, // エピック: 掛けない
            new[] { 0, 0, 1 }, // 伝説: 4マス固定
        };
    }
}

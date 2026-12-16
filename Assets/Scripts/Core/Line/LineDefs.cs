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
    }
}

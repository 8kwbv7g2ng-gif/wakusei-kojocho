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
        /// <summary>マージで1段上がるごとの速さの倍率。2台 (1+1) を1台 (2.5) にするので、合計は 1.25 倍になり枠が1つ空く。</summary>
        public const double MergeMultiplier = 2.5;
        /// <summary>設備を買うたびに、その工程の次の値段が何倍になるか。</summary>
        public const double PriceGrowth = 1.35;
        /// <summary>工程の間の置き場の上限 (個)。満杯なら前の工程が止まり、空なら後ろの工程が待つ。</summary>
        public const double BufferCap = 60;
        /// <summary>惑星0の1工程あたりの台数の上限。惑星が1つ進むごとに +1。置ける台数 N で、マージで届く段位も N まで。</summary>
        public const int BaseSlotCap = 3;
        /// <summary>
        /// 始めたときのお金 (Cr)。最初の案内 (Issue #72) の手順1〜2で、一番安い工程 (惑星0 の採掘: 15 と 20 Cr) を
        /// 待たずに2台買える額。
        /// </summary>
        public const double StartCredits = 35;

        /// <summary>段位 tier の設備1台の速さの倍率 (段位1 = 1)。</summary>
        public static double TierMultiplier(int tier, double mergeMultiplier = MergeMultiplier)
            => Math.Pow(mergeMultiplier, Math.Max(0, tier - 1));
    }
}

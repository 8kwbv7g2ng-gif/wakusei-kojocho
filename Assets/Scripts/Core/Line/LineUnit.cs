using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 設備1台の値 (LineState.Units の1つ)。段位とレア度を1つの整数で持つ: 値 = 段位 + <see cref="RareStep"/> × レア度。
    /// ふつうの設備はこれまでどおり段位そのもの (1, 2, 3 …) なので、古いセーブはそのまま読める。
    /// レア設備 (Issue #88。モック Tools/design-mock-rare):
    /// - レア度は3段階 (1 ◆レア / 2 ◆◆エピック / 3 ◆◆◆伝説)。速さはふつうの <see cref="RareMultiplier"/> 倍 (×1.5 / ×2 / ×3)
    /// - 同じ段位なら、ふつうの設備ともマージできる。マージした1台にはレア度の高いほうが残る
    /// - ショップの設備カードに低い確率で出る (LineStore.RareWeights)
    /// 値を変えたら Tools/line_sim.py (RARE_STEP / RARE_MULT) も合わせる。
    /// </summary>
    public static class LineUnit
    {
        public const int RareStep = 100;
        public const int MaxRarity = 3;

        public static int Tier(int unit) => Math.Max(1, unit % RareStep);
        public static int Rarity(int unit) => Math.Max(0, Math.Min(MaxRarity, unit / RareStep));
        public static int Make(int tier, int rarity) => Math.Max(1, tier) + RareStep * Math.Max(0, Math.Min(MaxRarity, rarity));
        public static bool IsRare(int unit) => Rarity(unit) > 0;

        /// <summary>レア度ごとの速さの倍率 (ふつう 1)。</summary>
        public static double RareMultiplier(int rarity) => rarity switch { 1 => 1.5, 2 => 2.0, 3 => 3.0, _ => 1.0 };

        /// <summary>レア度の名前 (ふつうは空)。</summary>
        public static string RarityName(int rarity) => rarity switch { 1 => "レア", 2 => "エピック", 3 => "伝説", _ => "" };

        /// <summary>レア度の印 (◆ をレア度の数だけ)。</summary>
        public static string Diamonds(int rarity) => rarity <= 0 ? "" : new string('◆', Math.Min(MaxRarity, rarity));

        /// <summary>表示の順 (段位の高い順、同じ段位ならレアな順)。</summary>
        public static int CompareDesc(int a, int b)
        {
            int c = Tier(b).CompareTo(Tier(a));
            return c != 0 ? c : Rarity(b).CompareTo(Rarity(a));
        }

        public static void SortDesc(List<int> units) => units?.Sort(CompareDesc);

        /// <summary>1台の速さの倍率 (段位とレア度。段位1のふつう = 1)。</summary>
        public static double SpeedMultiplier(int unit, double mergeMultiplier)
            => LineDefs.TierMultiplier(Tier(unit), mergeMultiplier) * RareMultiplier(Rarity(unit));
    }
}

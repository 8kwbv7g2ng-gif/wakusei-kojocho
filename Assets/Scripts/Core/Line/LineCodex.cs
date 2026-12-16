using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// レア設備の図鑑 (Issue #88。モック Tools/design-mock-rare)。設備の種類 4つ × レア度 3段階 = 12枠 (Issue #286: 出荷ポートは新核では盤面外の常設なので枠から外した)。形ごとの図鑑にはしない。
    /// レア設備を手に入れると、その種類 (LineScreen.Machine) とレア度の枠が埋まる。
    /// 図鑑は脱出・酸素切れのやり直しでも消えない (開拓データと同じく、スロットのデータに残る)。
    /// </summary>
    public static class LineCodex
    {
        /// <summary>図鑑の行の順 (設備の種類)。</summary>
        public static readonly IReadOnlyList<FacilityKind> Kinds = new[]
        {
            FacilityKind.Miner, FacilityKind.Smelter, FacilityKind.Processor, FacilityKind.Assembler, // 旧: + FacilityKind.Port (15枠)
        };

        public static int Total => Kinds.Count * LineUnit.MaxRarity;

        public static string Key(FacilityKind kind, int rarity) => $"{kind}:{rarity}";

        public static bool Has(LineState s, FacilityKind kind, int rarity) => s != null && s.Codex.Contains(Key(kind, rarity));

        public static int Count(LineState s)
        {
            if (s == null) return 0;
            int n = 0;
            foreach (var k in Kinds)
                for (int r = 1; r <= LineUnit.MaxRarity; r++)
                    if (Has(s, k, r)) n++;
            return n;
        }

        /// <summary>この工程の設備の種類。工程が工場に無ければ null。</summary>
        public static FacilityKind? KindOf(LineState s, string stage)
        {
            var def = s?.Layout?.Get(stage);
            return def == null ? (FacilityKind?)null : LineScreen.Machine(def);
        }

        /// <summary>この工程のレア設備が図鑑にまだ無いか (手に入れたら NEW)。</summary>
        public static bool IsNew(LineState s, string stage, int rarity)
        {
            var k = KindOf(s, stage);
            return rarity > 0 && k.HasValue && !Has(s, k.Value, rarity);
        }

        /// <summary>レア設備を図鑑に登録する。新しく埋まったら true。</summary>
        public static bool Register(LineState s, string stage, int rarity)
        {
            if (!IsNew(s, stage, rarity)) return false;
            s.Codex.Add(Key(KindOf(s, stage).Value, rarity));
            return true;
        }

        /// <summary>セーブから読んだ枠のうち、知っている形のものだけ残す。旧セーブの <c>Port:1〜3</c> は埋まらない枠なので捨てる (読み込みは壊れない。#286)。</summary>
        public static bool IsKnownKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return false;
            foreach (var k in Kinds)
                for (int r = 1; r <= LineUnit.MaxRarity; r++)
                    if (key == Key(k, r)) return true;
            return false;
        }
    }
}

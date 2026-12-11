using System;
using System.Globalization;
using WakuseiKojocho.Core.Bgm;

namespace WakuseiKojocho.Core
{
    /// <summary>設定のカテゴリ (Issue #60。左カラムの並び順)。</summary>
    public enum SettingsCategory { System = 0, Video = 1, Sound = 2 }

    /// <summary>「演出の動き」。</summary>
    public enum MotionLevel { Standard = 0, Reduced = 1 }

    /// <summary>「数値の表記」。</summary>
    public enum NumberStyle
    {
        /// <summary>1.2万 (初期値)。</summary>
        Man = 0,
        /// <summary>12,000。</summary>
        Comma = 1,
    }

    /// <summary>
    /// 設定の値 (Issue #60。全スロット共通)。読み書きは Unity 側 (PlayerPrefs)。ここは既定値と、壊れた値の直し方だけ。
    /// 音量は従来のキー (wk_bgm_volume・wk_se_volume) をそのまま使うので、ここには持たない。
    /// </summary>
    public static class GameSettings
    {
        /// <summary>初めて開いたときのカテゴリ (Issue: 初回はサウンド)。</summary>
        public const SettingsCategory DefaultCategory = SettingsCategory.Sound;

        /// <summary>保存されていた数 → カテゴリ (範囲外なら既定)。</summary>
        public static SettingsCategory Category(int saved)
            => saved >= 0 && saved <= 2 ? (SettingsCategory)saved : DefaultCategory;

        /// <summary>
        /// 保存されていた数 → 演出の動き。まだ一度も選んでいない (-1) なら、端末の「視差効果を減らす」(reduce motion) に合わせる。
        /// </summary>
        public static MotionLevel Motion(int saved, bool systemPrefersReduced)
        {
            if (saved == 0) return MotionLevel.Standard;
            if (saved == 1) return MotionLevel.Reduced;
            return systemPrefersReduced ? MotionLevel.Reduced : MotionLevel.Standard;
        }

        /// <summary>保存されていた数 → 数値の表記 (範囲外なら 1.2万)。</summary>
        public static NumberStyle Numbers(int saved) => saved == 1 ? NumberStyle.Comma : NumberStyle.Man;

        /// <summary>保存されていた曲 → 選べる曲 (選べない曲・知らない曲なら既定の曲)。</summary>
        public static string Bgm(string saved) => BgmCatalog.SanitizeSelection(saved);
    }

    /// <summary>
    /// 画面に出す数の書き方 (Issue #60「数値の表記」)。新核の画面の数 (Cr・生産量・個数など) はすべてここを通す。
    /// - 1.2万 の表記: 1万以上は 万・億・兆 (有効数字おおよそ3けた。1.23万・12.3万・123万)
    /// - 12,000 の表記: 100 以上は3けたごとのカンマ
    /// - 100 未満はどちらも同じ (10 以上は整数、10 未満は小数1けたまで。四捨五入。100 以上は切り捨て)
    /// </summary>
    public static class LineNumbers
    {
        private static readonly string[] Units = { "", "万", "億", "兆", "京" };

        /// <summary>今の設定 (設定を変えたら Unity 側が入れる)。</summary>
        public static NumberStyle Current { get; set; } = NumberStyle.Man;

        public static string Format(double v) => Format(v, Current);

        public static string Format(double v, NumberStyle style)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "0";
            if (v < 0) return "-" + Format(-v, style);
            var ci = CultureInfo.InvariantCulture;
            if (v < 10) return v.ToString("0.#", ci);   // 100 未満は今までの画面と同じ書き方
            if (v < 100) return v.ToString("0", ci);
            if (style == NumberStyle.Comma || v < 10000) return Math.Floor(v).ToString("N0", ci);
            int tier = Math.Min((int)(Math.Floor(Math.Log10(v)) / 4), Units.Length - 1);
            double scaled = v / Math.Pow(10000, tier);
            // 切り捨て (表示が実際より多く見えないように)
            string text = scaled < 10 ? (Math.Floor(scaled * 100) / 100).ToString("0.##", ci)
                : scaled < 100 ? (Math.Floor(scaled * 10) / 10).ToString("0.#", ci)
                : Math.Floor(scaled).ToString(tier == Units.Length - 1 ? "N0" : "0", ci);
            return text + Units[tier];
        }
    }
}

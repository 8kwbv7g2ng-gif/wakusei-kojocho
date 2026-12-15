using System;
using System.Globalization;
using WakuseiKojocho.Core.Bgm;

namespace WakuseiKojocho.Core
{
    /// <summary>設定のグループ (左カラムの並び順。設定の見直しで 4 つに: ゲーム・画面・サウンドと振動・データ)。</summary>
    public enum SettingsCategory { Game = 0, Screen = 1, Sound = 2, Data = 3 }

    /// <summary>「ショップのあとのカウントダウン」(酸素が動き出す前の 3・2・1)。</summary>
    public enum ShopCountdown { Three = 0, One = 1, None = 2 }

    /// <summary>「画面のゆれ」。</summary>
    public enum ShakeLevel { Normal = 0, Weak = 1, Off = 2 }

    /// <summary>「光の点滅」。</summary>
    public enum FlashLevel { Normal = 0, Weak = 1 }

    /// <summary>「文字の大きさ」。</summary>
    public enum TextSize { Normal = 0, Large = 1 }

    /// <summary>「振動」(スマホ)。</summary>
    public enum VibrationLevel { Strong = 0, Weak = 1, Off = 2 }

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
        /// <summary>初めて開いたときのグループ (モックの最初の画面: ゲーム)。</summary>
        public const SettingsCategory DefaultCategory = SettingsCategory.Game;

        /// <summary>保存されていた数 → グループ (範囲外なら既定)。</summary>
        public static SettingsCategory Category(int saved)
            => saved >= 0 && saved <= 3 ? (SettingsCategory)saved : DefaultCategory;

        /// <summary>警告音の音量の初期値 (ラスト1分・障害・マイナスの特殊イベントの知らせ)。</summary>
        public const float DefaultAlarmVolume = 0.9f;

        /// <summary>保存されていた数 → ショップのあとのカウントダウン (範囲外なら 3 秒)。</summary>
        public static ShopCountdown Countdown(int saved)
            => saved >= 0 && saved <= 2 ? (ShopCountdown)saved : ShopCountdown.Three;

        /// <summary>カウントダウンの秒数 (3・1・0)。</summary>
        public static int CountdownSeconds(ShopCountdown c) => c == ShopCountdown.Three ? 3 : c == ShopCountdown.One ? 1 : 0;

        /// <summary>保存されていた数 → 画面のゆれ (範囲外なら ふつう)。</summary>
        public static ShakeLevel Shake(int saved) => saved >= 0 && saved <= 2 ? (ShakeLevel)saved : ShakeLevel.Normal;

        /// <summary>ゆれの大きさの倍率。演出の動き「控えめ」ならゆらさない。</summary>
        public static float ShakeScale(ShakeLevel level, bool reducedMotion)
            => reducedMotion || level == ShakeLevel.Off ? 0f : level == ShakeLevel.Weak ? 0.4f : 1f;

        /// <summary>保存されていた数 → 光の点滅 (範囲外なら ふつう)。</summary>
        public static FlashLevel Flash(int saved) => saved == 1 ? FlashLevel.Weak : FlashLevel.Normal;

        /// <summary>点滅の強さの倍率 (明るさの振れ幅)。演出の動き「控えめ」なら弱く。</summary>
        public static float FlashScale(FlashLevel level, bool reducedMotion)
            => reducedMotion || level == FlashLevel.Weak ? 0.35f : 1f;

        /// <summary>保存されていた数 → 文字の大きさ。</summary>
        public static TextSize Text(int saved) => saved == 1 ? TextSize.Large : TextSize.Normal;

        /// <summary>
        /// 「大きい」で文字をどこまで大きくするか (枠に収まる範囲で)。倍率 1.2 だと 12 の倍数に丸めたとき 24 の文字が
        /// 変わらなかった (24×1.2=28.8→24) ので、Issue #196 で「ひとつ上の段」(12 足す) に変えた (変更前 LargeTextScale = 1.2)。
        /// </summary>
        public const float LargeTextStep = 12f;

        /// <summary>保存されていた数 → フレームレート (30 か 60。ほかは 60)。</summary>
        public static int FrameRate(int saved) => saved == 30 ? 30 : 60;

        /// <summary>保存されていた数 → 振動 (範囲外なら 弱い)。</summary>
        public static VibrationLevel Vibration(int saved)
            => saved >= 0 && saved <= 2 ? (VibrationLevel)saved : VibrationLevel.Weak;

        /// <summary>1 回の振動の長さ (ミリ秒)。大きな出来事 (発進) は strong で長め。切るなら 0。</summary>
        public static int VibrateMs(VibrationLevel level, bool big)
            => level == VibrationLevel.Off ? 0 : level == VibrationLevel.Strong ? (big ? 120 : 40) : (big ? 50 : 15);

        /// <summary>保存されていた 0/1 → bool (それ以外は fallback)。</summary>
        public static bool Flag(int saved, bool fallback) => saved == 1 ? true : saved == 0 ? false : fallback;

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

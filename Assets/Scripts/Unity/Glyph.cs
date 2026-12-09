namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// UI で使う記号。日本語フォント (Noto Sans JP など JIS X 0208 を含むもの) から
    /// TMP のフォントアセットを作れば必ず入っている文字だけを使う。
    /// ⚠ (U+26A0)・⚡ (U+26A1)・✨ (U+2728)・⬆ (U+2B06) は絵文字・記号フォントにしか無く、
    /// 日本語フォントのアセットでは豆腐 (□) になるので使わない。
    /// </summary>
    public static class Glyph
    {
        /// <summary>注意 (材料不足・未接続など)。</summary>
        public const string Warn = "！";
        /// <summary>手伝い中 (タップで加速している)。</summary>
        public const string Help = "≫";
        /// <summary>アップグレード。</summary>
        public const string Up = "↑";
        /// <summary>減っている (資源の ±/秒)。</summary>
        public const string Down = "↓";
        /// <summary>見つけた・うれしい知らせ。</summary>
        public const string Sparkle = "★";
    }
}

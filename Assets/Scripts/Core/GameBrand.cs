namespace WakuseiKojocho.Core
{
    /// <summary>
    /// ゲームの名前 (タイトル・ヘッダーに出す文字)。名前を変えるときはここだけ直す。
    /// ロゴ画像を入れるときも、画像が無い間はこの文字で出す (画面側でそう組む)。
    /// </summary>
    public static class GameBrand
    {
        /// <summary>主の名前 (ロゴの大きな文字)。</summary>
        public const string Name = "MERGELINE";
        /// <summary>副題 (ロゴの下の小さな文字)。</summary>
        public const string Subtitle = "Planet Factory";
        /// <summary>続けて書いた正式名 (「MERGELINE: Planet Factory」)。</summary>
        public const string FullName = Name + ": " + Subtitle;
    }
}

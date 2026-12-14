namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 倍速 (×2)。1回遊び終えたら (惑星を1つクリアして脱出した・酸素切れでやり直した) 使える。
    ///
    /// - 倍速のあいだは、ゲームの時間がまとめて2倍で進む: 工場・酸素・ショップまでの時間・天気と障害・特殊イベント・施設ブーストの残り。
    ///   ゲームの中の時間で数えるので、同じ時間で作れる量・酸素の残りの減り方の割合は変わらない (速く終わるだけ)。
    /// - ミニゲーム・ショップの画面・カウントダウンなど、手で遊ぶところはふつうの速さ。
    /// - 解放はスロットの記録 (脱出の回数・やり直しの回数) から決めるので、セーブに新しい項目は無い。
    ///   新しいランにしても記録は残るので、一度解放したらそのスロットではずっと使える。
    /// </summary>
    public static class LineSpeed
    {
        /// <summary>倍速の倍率。</summary>
        public const int Fast = 2;

        /// <summary>倍速を使えるか (1回遊び終えた)。</summary>
        public static bool Unlocked(LineState s) => s != null && (s.Escapes > 0 || s.Retries > 0);

        /// <summary>いまの倍率。wantFast (倍速のボタンを押している) でも、解放前なら 1。</summary>
        public static int Factor(LineState s, bool wantFast) => wantFast && Unlocked(s) ? Fast : 1;
    }
}

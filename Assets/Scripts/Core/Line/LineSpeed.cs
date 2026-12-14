using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 倍速 (×1 / ×2 / ×4 / ×8)。最初から使える (Issue #191。変更前: ×2 だけ、1回遊び終えたら解放)。
    ///
    /// - 倍速のあいだは、ゲームの時間がまとめて N 倍で進む: 工場・酸素・ショップまでの時間・天気と障害・特殊イベント・施設ブーストの残り。
    ///   ゲームの中の時間で数えるので、同じ時間で作れる量・酸素の残りの減り方の割合は変わらない (速く終わるだけ。×8 なら酸素10分が約75秒)。
    /// - ミニゲーム・ショップの画面・カウントダウンなど、手で遊ぶところはふつうの速さ。
    /// - 選んだ倍率は端末に覚える (画面の側。セーブには入れない)。
    /// </summary>
    public static class LineSpeed
    {
        /// <summary>選べる倍率 (ボタンを押すたびに順に回る)。</summary>
        public static readonly int[] Steps = { 1, 2, 4, 8 };
        /// <summary>いちばん速い倍率。</summary>
        public const int Max = 8;
        /// <summary>前の版の倍速 (×2)。端末に「倍速 ON」だけ覚えていたときは、これとして読む。</summary>
        public const int Fast = 2;

        /// <summary>倍速を使えるか。最初から使える (Issue #191。変更前: 脱出かやり直しを1回したら)。</summary>
        public static bool Unlocked(LineState s) => s != null;

        /// <summary>選べる倍率に丸める (覚えていた値が壊れていても 1・2・4・8 のどれか)。</summary>
        public static int Clamp(int want)
        {
            int best = 1;
            foreach (int x in Steps) if (x <= want) best = x;
            return best;
        }

        /// <summary>次の倍率 (×1 → ×2 → ×4 → ×8 → ×1)。</summary>
        public static int Next(int now)
        {
            int i = Array.IndexOf(Steps, Clamp(now));
            return Steps[(i + 1) % Steps.Length];
        }

        /// <summary>いまの倍率。want (選んでいる倍率) を丸める。状態が無ければ 1。</summary>
        public static int Factor(LineState s, int want) => Unlocked(s) ? Clamp(want) : 1;
    }
}

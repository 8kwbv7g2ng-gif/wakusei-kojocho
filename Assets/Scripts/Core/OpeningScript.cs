using System;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// オープニングムービー (モック Tools/design-mock-opening。30 秒・8 場面) の時刻表と、画面に出す数の決まり。
    /// 絵と音は Unity 側 (OpeningMovie)。ここは時刻だけから決まる値 (テストあり)。
    /// </summary>
    public static class OpeningScript
    {
        /// <summary>全体の長さ (秒)。</summary>
        public const float Length = 30f;

        /// <summary>場面の始まり (秒)。最後の場面は Length まで。</summary>
        public static readonly float[] SceneStart = { 0f, 3f, 7f, 10f, 13f, 19f, 25f, 28f };

        /// <summary>場面の名前 (モックの下の帯と同じ。確かめ用)。</summary>
        public static readonly string[] SceneNames = { "警報", "不時着", "目覚め", "調査", "工場を建てる", "船を作る", "発進", "タイトル" };

        public static int SceneCount => SceneStart.Length;

        /// <summary>時刻 t の場面 (0〜7)。</summary>
        public static int SceneAt(float t)
        {
            int i = 0;
            while (i + 1 < SceneStart.Length && t >= SceneStart[i + 1]) i++;
            return i;
        }

        public static float SceneEnd(int i) => i + 1 < SceneStart.Length ? SceneStart[i + 1] : Length;

        /// <summary>場面の重なり (前の場面が消えるのと次の場面が出るのを 0.25 秒かけて)。</summary>
        public const float CrossFade = 0.25f;

        /// <summary>場面 i の不透明度 (出るとき・消えるときに CrossFade 秒)。最後の場面は終わりまで出したまま。</summary>
        public static float SceneAlpha(int i, float t)
        {
            float start = SceneStart[i], end = SceneEnd(i);
            if (t < start) return 0f;
            float a = i == 0 ? 1f : Clamp01((t - start) / CrossFade);
            if (i == SceneStart.Length - 1 || t < end) return a;
            return Math.Min(a, Clamp01(1f - (t - end) / CrossFade));
        }

        /// <summary>「目覚め」の残り酸素 (8.6 秒から 1 秒に 1 ずつ減る。5:00 から)。</summary>
        public static float WakeOxygen(float t) => 300f - Math.Max(0f, t - 8.6f);

        /// <summary>「船を作る」の完成度 (19 秒から 5.5 秒で 0→100%)。</summary>
        public static int ShipPercent(float t) => (int)Math.Min(100, Math.Max(0, Math.Floor((t - 19f) / 5.5f * 100f)));

        /// <summary>「船を作る」の残り酸素 (早回し: 4:12 から 1 秒に 35 秒ずつ減る)。</summary>
        public static float RushOxygen(float t) => 252f - Math.Max(0f, t - 19f) * 35f;

        /// <summary>「発進」のカウントダウンの数字 (25 / 25.7 / 26.4 で 3・2・1、27.1 で消える)。</summary>
        public static string Countdown(float t)
        {
            if (t < 25f || t >= 27.1f) return "";
            return t < 25.7f ? "3" : t < 26.4f ? "2" : "1";
        }

        /// <summary>カウントダウンの数字が出た時刻 (出ていなければ負)。</summary>
        public static float CountdownSince(float t)
        {
            if (t < 25f || t >= 27.1f) return -1f;
            return t < 25.7f ? 25f : t < 26.4f ? 25.7f : 26.4f;
        }

        /// <summary>秒を「4:59」に (負は 0:00)。</summary>
        public static string Clock(float seconds)
        {
            int s = (int)Math.Floor(Math.Max(0f, seconds));
            return $"{s / 60}:{s % 60:00}";
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
    }

    /// <summary>
    /// オープニングの 2 段階のスキップ: 1 回目のタップで「スキップ」を出し、出ている間 (HintSeconds 秒) にもう一度タップすると飛ばす。
    /// 出たまま放っておくと消える (うっかり 1 回触っただけでは飛ばない)。時刻は呼ぶ側の実時間 (秒)。
    /// </summary>
    public sealed class OpeningSkip
    {
        public const float HintSeconds = 3f;

        private float _shownAt = float.NaN;

        /// <summary>「スキップ」が出ているか。</summary>
        public bool Shown(float now) => !float.IsNaN(_shownAt) && now - _shownAt < HintSeconds;

        /// <summary>出てからの秒 (出ていなければ負)。</summary>
        public float ShownFor(float now) => Shown(now) ? now - _shownAt : -1f;

        /// <summary>タップした。飛ばすなら true (2 回目)。1 回目は「スキップ」を出して false。</summary>
        public bool Tap(float now)
        {
            if (Shown(now)) return true;
            _shownAt = now;
            return false;
        }
    }
}

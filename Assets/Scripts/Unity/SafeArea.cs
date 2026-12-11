using System.Runtime.InteropServices;
using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// ノッチ・角の丸み・ホームバーで隠れない範囲 (Issue #71)。画面いっぱいに描くページ (?core=2 は viewport-fit=cover) で、
    /// ボタンや文字をこの範囲に収め、背景だけを画面の端まで広げるのに使う。
    /// WebGL ではブラウザの env(safe-area-inset-*) を、それ以外では Screen.safeArea を読む。
    /// </summary>
    internal static class SafeArea
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern float WakuseiSafeInset(int side);
        [DllImport("__Internal")] private static extern int WakuseiCanvasCssWidth();
        [DllImport("__Internal")] private static extern int WakuseiCanvasCssHeight();
#endif

        /// <summary>
        /// 隠れない範囲を、画面全体を 0〜1 とした anchor で返す (min = 左下、max = 右上)。
        /// </summary>
        public static void Anchors(out Vector2 min, out Vector2 max)
        {
            min = Vector2.zero;
            max = Vector2.one;
#if UNITY_WEBGL && !UNITY_EDITOR
            float w = WakuseiCanvasCssWidth(), h = WakuseiCanvasCssHeight();
            if (w < 1f || h < 1f) return;
            Fractions(WakuseiSafeInset(0), WakuseiSafeInset(1), WakuseiSafeInset(2), WakuseiSafeInset(3), w, h, out min, out max);
#else
            var r = Screen.safeArea;
            float w = Screen.width, h = Screen.height;
            if (w < 1f || h < 1f) return;
            Fractions(r.xMin, h - r.yMax, w - r.xMax, r.yMin, w, h, out min, out max);
#endif
        }

        /// <summary>左・上・右・下の幅 (画面と同じ単位) から anchor を作る。半分を超える値は半分で止める。</summary>
        internal static void Fractions(float left, float top, float right, float bottom, float w, float h,
            out Vector2 min, out Vector2 max)
        {
            float l = Mathf.Clamp(left / w, 0f, 0.45f), r = Mathf.Clamp(right / w, 0f, 0.45f);
            float t = Mathf.Clamp(top / h, 0f, 0.45f), b = Mathf.Clamp(bottom / h, 0f, 0.45f);
            min = new Vector2(l, b);
            max = new Vector2(1f - r, 1f - t);
        }
    }
}

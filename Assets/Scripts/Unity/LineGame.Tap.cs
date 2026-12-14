using UnityEngine;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 小さいボタンのタップしやすさ (Issue #195)。見た目は変えず、反応する範囲だけを広げる。
    /// </summary>
    public sealed partial class LineGame
    {
        // 基準 1920x1080 がスマホ (横 約 844pt) では 0.44 倍ほどになる。指で押しやすい 44pt ≒ 100 単位に近づける
        private const float TapMinSize = 88f;
        // 広げる量の上限 (片側)。縦は広めに、横は隣のボタンとの間 (8 前後) を食わない程度に
        private const float TapPadMaxY = 18f;
        private const float TapPadMaxX = 3f;

        /// <summary>
        /// 画面を組み立てたあとに呼ぶ。小さいボタンの押せる範囲 (raycastPadding) を、見た目の外側へ広げる。
        /// 画面の見た目はそのままなので、ボタンの絵や配置は触らない。
        /// なぜ: ヘッダーや速度ボタンは高さ 50 前後で、スマホの指では外しやすかったため。
        /// </summary>
        private void WidenTapTargets()
        {
            if (_canvasRoot == null) return;
            Canvas.ForceUpdateCanvases(); // 伸縮する配置の寸法を確定させてから測る
            foreach (var b in _canvasRoot.GetComponentsInChildren<Button>(true))
            {
                var g = b.targetGraphic;
                if (g == null) continue;
                var r = ((RectTransform)g.transform).rect;
                float padY = Mathf.Clamp((TapMinSize - r.height) * 0.5f, 0f, TapPadMaxY);
                float padX = Mathf.Clamp((TapMinSize - r.width) * 0.5f, 0f, TapPadMaxX);
                if (padX <= 0f && padY <= 0f) continue;
                // raycastPadding は正の値で内側へ縮む。外へ広げるので負にする (左, 下, 右, 上)
                g.raycastPadding = new Vector4(-padX, -padY, -padX, -padY);
            }
        }
    }
}

using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 縦にスクロールする一覧と、1行に収める文字の設定 (レイアウトの部品)。
    /// UI プロトタイプ (Tools/ui-prototype) の測定で、資源リスト・装飾品パネル・アップグレード画面が
    /// 画面の下へはみ出して操作できなくなることが分かったため (16:9 でも資源28行で 38、21:9 では 254 はみ出す)。
    /// </summary>
    public sealed partial class GameUI
    {
        private const float ScrollbarWidth = 10f;

        /// <summary>
        /// 縦スクロールの一覧を parent (VerticalLayoutGroup) の子として作る。残りの高さをすべて使い、
        /// 中身がはみ出すときだけ右にスクロールバーが出る (ホイール・ドラッグ・バーで動かせる)。
        /// 戻り値の content に行を足していく (縦に積む VerticalLayoutGroup 付き)。
        /// </summary>
        private Transform MakeScrollList(Transform parent, float spacing, out ScrollRect scroll)
        {
            var root = new GameObject("ScrollList", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            // 親の縦並びの中で、ほかの子 (見出し・閉じるボタン) を置いた残りの高さを全部もらう
            var le = root.AddComponent<LayoutElement>();
            le.minHeight = 60;
            le.preferredHeight = 0;
            le.flexibleHeight = 1;
            // 行の隙間をドラッグしてもスクロールできるよう、透明な当たり判定を敷く
            var hit = root.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);

            var viewport = new GameObject("Viewport", typeof(RectTransform));
            viewport.transform.SetParent(root.transform, false);
            var vrt = (RectTransform)viewport.transform;
            vrt.anchorMin = Vector2.zero;
            vrt.anchorMax = Vector2.one;
            vrt.pivot = new Vector2(0, 1);
            vrt.offsetMin = Vector2.zero;
            vrt.offsetMax = Vector2.zero;
            viewport.AddComponent<RectMask2D>(); // はみ出した行は枠で切る (下の行はスクロールで出す)

            var content = new GameObject("Content", typeof(RectTransform));
            content.transform.SetParent(viewport.transform, false);
            var crt = (RectTransform)content.transform;
            crt.anchorMin = new Vector2(0, 1);
            crt.anchorMax = new Vector2(1, 1);
            crt.pivot = new Vector2(0.5f, 1);
            crt.offsetMin = Vector2.zero;
            crt.offsetMax = Vector2.zero;
            var layout = content.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fit = content.AddComponent<ContentSizeFitter>();
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll = root.AddComponent<ScrollRect>();
            scroll.viewport = vrt;
            scroll.content = crt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            scroll.verticalScrollbar = MakeScrollbar(root.transform);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scroll.verticalScrollbarSpacing = 4f;
            return content.transform;
        }

        /// <summary>右端の細いスクロールバー (つまみはパネルより明るい色)。</summary>
        private static Scrollbar MakeScrollbar(Transform parent)
        {
            var go = new GameObject("Scrollbar", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 1);
            rt.sizeDelta = new Vector2(ScrollbarWidth, 0);
            var track = go.AddComponent<Image>();
            UiSkin.Round(track, 5);
            track.color = new Color(0, 0, 0, 0.30f);

            var area = new GameObject("SlidingArea", typeof(RectTransform));
            area.transform.SetParent(go.transform, false);
            var art = (RectTransform)area.transform;
            art.anchorMin = Vector2.zero;
            art.anchorMax = Vector2.one;
            art.offsetMin = Vector2.zero;
            art.offsetMax = Vector2.zero;

            var handle = new GameObject("Handle", typeof(RectTransform));
            handle.transform.SetParent(area.transform, false);
            var hrt = (RectTransform)handle.transform;
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            var himg = handle.AddComponent<Image>();
            UiSkin.Round(himg, 5);
            himg.color = new Color(TextColor.r, TextColor.g, TextColor.b, 0.55f);

            var bar = go.AddComponent<Scrollbar>();
            bar.direction = Scrollbar.Direction.BottomToTop;
            bar.handleRect = hrt;
            bar.targetGraphic = himg;
            bar.navigation = new Navigation { mode = Navigation.Mode.None }; // キー操作でバーに選択が移らないように
            return bar;
        }

        /// <summary>一覧を一番上へ戻す (パネルを開いたとき)。</summary>
        private static void ScrollToTop(ScrollRect scroll)
        {
            if (scroll == null) return;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = 1f;
        }

        /// <summary>
        /// 文字を折り返さず1行に収める: 幅に合わせて max〜min で縮め、それでも入らなければ末尾を「…」にする。
        /// (チップの名前が単語の途中で2行に切れる・クレジット行が折り返す問題の対策)
        /// </summary>
        private static void FitOneLine(TextMeshProUGUI t, float min, float max)
        {
            if (t == null) return;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.enableAutoSizing = true;
            t.fontSizeMin = min;
            t.fontSizeMax = ConsoleSkin.PixelSize(max);
            t.overflowMode = TextOverflowModes.Ellipsis;
        }

        private static void FitOneLine(Button b, float min, float max)
            => FitOneLine(b != null ? b.GetComponentInChildren<TextMeshProUGUI>() : null, min, max);
    }
}

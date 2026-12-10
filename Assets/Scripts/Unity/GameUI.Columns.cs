using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 左右カラム (資源リスト・ステータス) の折りたたみ。GameUI の続き (partial)。
    /// - 開いているカラムは見出しの右端に「△」(たたむ)。たたむと画面の端に細い帯が残り、帯の「▽」で開く
    /// - たたんだ分だけ中央カラム (工場グリッド) が横に広がり、マスの大きさを測り直す
    /// - 開閉の状態は PlayerPrefs に持つ (演出 ON/OFF と同じ流儀。セーブ形式は変えない。全スロット共通)
    /// - チュートリアルの吹き出しは画面の最上段 (全幅) にあり、カラムの開閉では動かない (UI 修正 第2弾)
    /// </summary>
    public sealed partial class GameUI
    {
        public const string LeftCollapsedPrefKey = "wk_left_collapsed";
        public const string RightCollapsedPrefKey = "wk_right_collapsed";
        // UI 修正 第3弾: スマホで押しやすく、帯の幅 52 → 76、たたむボタン 44x40 → 76x60 (文字 20 → 32)
        private const float CollapsedStripWidth = 76f; // たたんだカラムの帯の幅 (タップしやすい幅)
        private const float CollapseButtonWidth = 76f;
        private const float CollapseButtonHeight = 60f;
        private const float TutorialBubbleHeight = 84f;
        private const float TutorialAckWidth = 180f; // 吹き出しの「わかった」の幅 (吹き出しは全幅になったので固定の幅に)

        private GameObject _leftColumn, _centerColumn, _rightColumn;
        private Button _leftStrip, _rightStrip;
        private bool _leftCollapsed, _rightCollapsed;

        private void BuildColumnToggles(Transform root)
        {
            _leftCollapsed = PlayerPrefs.GetInt(LeftCollapsedPrefKey, 0) != 0;
            _rightCollapsed = PlayerPrefs.GetInt(RightCollapsedPrefKey, 0) != 0;
            AddCollapseButton(_leftColumn.transform, () => SetColumnCollapsed(left: true, collapsed: true));
            AddCollapseButton(_rightColumn.transform, () => SetColumnCollapsed(left: false, collapsed: true));
            _leftStrip = MakeStrip(root, "▽\n資\n源", () => SetColumnCollapsed(left: true, collapsed: false));
            _rightStrip = MakeStrip(root, "▽\nス\nテ\n｜\nタ\nス", () => SetColumnCollapsed(left: false, collapsed: false));
            // 右カラムをたたんでも設定・実績・タイトルに戻るは押せるよう、帯の下端にアイコンを縦に並べる
            var icons = new GameObject("StripFooterIcons", typeof(RectTransform));
            icons.transform.SetParent(_rightStrip.transform, false);
            var vl = icons.AddComponent<VerticalLayoutGroup>();
            vl.spacing = FooterIconHitHeight - FooterIconHeight; // 押せる範囲 (上下に広げた分) が隣と重ならない間
            vl.padding = new RectOffset(4, 4, 4, 6);
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = false;
            vl.childForceExpandHeight = false;
            vl.childAlignment = TextAnchor.LowerCenter;
            SetAnchors((RectTransform)icons.transform, new Vector2(0, 0), new Vector2(1, 0), Vector2.zero, new Vector2(0, 3 * FooterIconHitHeight + 10));
            AddFooterIcons(icons.transform, FooterIconHeight);
            // 帯は細い (内側 44) ので、ピルの幅を帯に合わせる
            foreach (var le in icons.GetComponentsInChildren<LayoutElement>())
                if (le.transform.parent == icons.transform) le.minWidth = le.preferredWidth = CollapsedStripWidth - 12f;
            // 吹き出しは帯やカラムより手前に出す
            _tutorialBubble.transform.SetAsLastSibling();
            ApplyColumnLayout();
        }

        /// <summary>見出しの右端の「△」。レイアウトグループの外 (ignoreLayout) に置く。</summary>
        private void AddCollapseButton(Transform column, UnityEngine.Events.UnityAction onClick)
        {
            var btn = MakeButton(column, "△", CellColor, onClick, 32, CollapseButtonHeight);
            btn.gameObject.name = "CollapseButton";
            btn.GetComponent<LayoutElement>().ignoreLayout = true;
            // 見出しの行 (高さ CollapseButtonHeight。右に CollapseButtonWidth の余白) の右端にちょうど重ねる
            SetAnchors((RectTransform)btn.transform, new Vector2(1, 1), new Vector2(1, 1),
                new Vector2(-(PanelPad + CollapseButtonWidth), -(PanelPad + 2 + CollapseButtonHeight)), new Vector2(-PanelPad, -(PanelPad + 2)));
        }

        /// <summary>たたんだカラムの代わりに出す細い帯 (全体がボタン)。</summary>
        private Button MakeStrip(Transform root, string label, UnityEngine.Events.UnityAction onClick)
        {
            var btn = MakeButton(root, label, CellColor, onClick, 26, 56); // 文字 18 → 26 (▽ を大きく)
            btn.gameObject.name = "CollapsedColumnStrip";
            var tmp = btn.GetComponentInChildren<TextMeshProUGUI>();
            tmp.alignment = TextAlignmentOptions.Top;
            tmp.lineSpacing = -10;
            ((RectTransform)tmp.transform).offsetMax = new Vector2(-2, -12);
            return btn;
        }

        private void SetColumnCollapsed(bool left, bool collapsed)
        {
            if (left) _leftCollapsed = collapsed; else _rightCollapsed = collapsed;
            PlayerPrefs.SetInt(left ? LeftCollapsedPrefKey : RightCollapsedPrefKey, collapsed ? 1 : 0);
            PlayerPrefs.Save();
            ApplyColumnLayout();
        }

        /// <summary>
        /// 3カラムと帯・吹き出しの位置を開閉の状態に合わせる。開いているときの位置は BuildUI の元の値と同じ
        /// (左 0〜0.24、中央 0.25〜0.74、右 0.75〜1)。
        /// </summary>
        private void ApplyColumnLayout()
        {
            if (_leftColumn == null || _centerColumn == null || _rightColumn == null) return;
            _leftColumn.SetActive(!_leftCollapsed);
            _rightColumn.SetActive(!_rightCollapsed);
            _leftStrip.gameObject.SetActive(_leftCollapsed);
            _rightStrip.gameObject.SetActive(_rightCollapsed);
            SetAnchors((RectTransform)_leftStrip.transform, new Vector2(0, 0), new Vector2(0, 1),
                new Vector2(EdgeGap, EdgeGap), new Vector2(EdgeGap + CollapsedStripWidth, -ColumnTop));
            SetAnchors((RectTransform)_rightStrip.transform, new Vector2(1, 0), new Vector2(1, 1),
                new Vector2(-(EdgeGap + CollapsedStripWidth), EdgeGap), new Vector2(-EdgeGap, -ColumnTop));

            // 中央カラムの左右の端: 開いていれば元の比率、たたんでいれば帯の内側まで
            float minX = _leftCollapsed ? 0f : 0.25f;
            float maxX = _rightCollapsed ? 1f : 0.74f;
            float offL = _leftCollapsed ? EdgeGap + CollapsedStripWidth + 2f * ColumnGap : ColumnGap;
            float offR = _rightCollapsed ? -(EdgeGap + CollapsedStripWidth + 2f * ColumnGap) : -ColumnGap;
            SetAnchors((RectTransform)_centerColumn.transform, new Vector2(minX, 0), new Vector2(maxX, 1),
                new Vector2(offL, EdgeGap), new Vector2(offR, -ColumnTop));

            // フィールドの窓の大きさが変わったので、ズームの範囲を測り直す (KeepViewportFitted。作り直しは次の更新で)
            Canvas.ForceUpdateCanvases();
            _gridDirty = true;
        }

        private RectTransform _body;
        private bool _bodyInsetApplied;

        /// <summary>吹き出しを出している間は、本体 (ヘッダー・フィールド・3カラム) を吹き出しの高さだけ下げる。</summary>
        private void ApplyBodyInset()
        {
            if (_body == null || _tutorialBubble == null) return;
            bool show = _tutorialBubble.activeSelf;
            if (show == _bodyInsetApplied) return;
            _bodyInsetApplied = show;
            _body.offsetMax = new Vector2(0f, show ? -(TutorialBubbleHeight + EdgeGap) : 0f);
            // 見える窓が動いたので、ズームの範囲と位置を測り直す (KeepViewportFitted)
            Canvas.ForceUpdateCanvases();
            KeepViewportFitted();
        }

        /// <summary>
        /// パネルのタップを素通しにする (下のグリッドやパレットに届く)。<paramref name="keep"/> の下の部品 (ボタン) だけは押せるまま。
        /// </summary>
        private static void MakeTapThrough(GameObject panel, Transform keep)
        {
            foreach (var g in panel.GetComponentsInChildren<Graphic>(true))
            {
                if (keep != null && g.transform.IsChildOf(keep)) continue;
                g.raycastTarget = false;
            }
        }
    }
}

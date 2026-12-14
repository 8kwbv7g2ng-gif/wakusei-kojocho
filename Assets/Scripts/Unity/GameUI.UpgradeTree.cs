using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// アップグレードのツリー画面 (第4弾)。以前の一覧 (行のリスト) をやめて、全部のアップグレードをノードと線で出す。
    /// - 路線ごとに色を分ける (ノードの縁・線・路線名)。ノードの塗りは状態: 購入済み / 購入できる / 資金不足 / ロック中
    /// - ドラッグでパン、ホイール・ピンチ・＋／－で拡大縮小 (スマホ前提でノードは大きめ)
    /// - ノードを押すと右の欄に詳細 (効果・価格・前提) と購入ボタン
    /// - 上のタブで「開拓ツリー」(開拓データの恒久強化) に切り替える。こちらは従来どおりの一覧
    /// ツリーの中身 (ノード・前提・価格・効果) は Core の UpgradeTree。ここは見せ方だけ。
    /// </summary>
    public sealed partial class GameUI
    {
        // ノードの大きさと並び (ツリーの中の単位。拡大縮小の前)
        private const float TreeNodeW = 214f, TreeNodeH = 116f;
        private const float TreePitchX = 252f, TreePitchY = 170f;
        private const float TreePad = 36f, TreeLineHeader = 64f;
        private const float TreeLinkWidth = 6f;
        private const float TreeDetailWidth = 520f;
        private const float TreeZoomMin = 0.35f, TreeZoomMax = 1.6f, TreeZoomStep = 1.25f;

        private GameObject _treeTabRoot, _frontierTabRoot;
        private Button _treeTabButton, _frontierTabButton;
        private bool _frontierTabOpen;
        private RectTransform _treeViewport, _treeContent;
        private float _treeZoom = 0.9f;
        private bool _treeViewSet;
        private bool _treeDragging;
        private Vector2 _treeDragLast;
        private float _treePinchLast = -1f;
        private string _treeSelected;
        private string _treeSignature;
        private TextMeshProUGUI _treeDetailTitle, _treeDetailLine, _treeDetailBody;
        private Button _treeBuyButton;
        private TextMeshProUGUI _treeBuyLabel;
        private readonly Dictionary<string, TreeNodeView> _treeNodeViews = new Dictionary<string, TreeNodeView>();
        private readonly List<TreeLinkView> _treeLinks = new List<TreeLinkView>();

        private sealed class TreeNodeView
        {
            public TreeNode Node;
            public Button Button;
            public Image Fill, Frame, SelectRing;
            public TextMeshProUGUI Name, Sub;
        }

        private sealed class TreeLinkView
        {
            public TreeNode Parent, Child;
            public readonly List<Image> Segments = new List<Image>();
        }

        /// <summary>路線の色 (ノードの縁・線・路線名)。</summary>
        private static Color TreeLineColor(TreeLine line) => line switch
        {
            TreeLine.Tap => UiSkin.Orange,
            TreeLine.Automation => UiSkin.Teal,
            TreeLine.Grid => UiSkin.Green,
            TreeLine.Bonus => new Color(0.949f, 0.757f, 0.306f), // #f2c14e
            TreeLine.Logistics => new Color(0.478f, 0.655f, 1f),  // #7aa7ff
            _ => UiSkin.SubText,
        };

        /// <summary>状態の塗り。</summary>
        private static Color TreeStateFill(TreeNodeState st, TreeLine line) => st switch
        {
            TreeNodeState.Owned => Color.Lerp(new Color(0.05f, 0.08f, 0.10f), TreeLineColor(line), 0.55f),
            TreeNodeState.Available => new Color(0.10f, 0.45f, 0.30f),
            TreeNodeState.TooExpensive => new Color(0.22f, 0.15f, 0.06f),
            _ => new Color(0.07f, 0.08f, 0.10f),
        };

        private static string TreeStateLabel(TreeNodeState st) => st switch
        {
            TreeNodeState.Owned => "購入済み",
            TreeNodeState.Available => "購入できる",
            TreeNodeState.TooExpensive => "資金不足",
            _ => "ロック中",
        };

        private static Color TreeStateTextColor(TreeNodeState st) => st switch
        {
            TreeNodeState.Owned => UiSkin.Text,
            TreeNodeState.Available => new Color(0.75f, 1f, 0.82f),
            TreeNodeState.TooExpensive => UiSkin.OrangeLight,
            _ => UiSkin.SubText,
        };

        // ---------------- 作る ----------------

        /// <summary>アップグレード画面 (オーバーレイ) を作る。上にタイトル・タブ・閉じる、下にツリーか開拓ツリー。</summary>
        private void BuildUpgradePanel(Transform root)
        {
            _upgradePanel = MakePanel(root, PanelColor); // 本体の中 (吹き出しの下に出し、吹き出しと重ならない)
            // ツリーは横に広いので、ほぼ全面を使う (以前の一覧は横 60%)
            SetAnchors((RectTransform)_upgradePanel.transform, new Vector2(0.025f, 0.03f), new Vector2(0.975f, 0.97f), Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(_upgradePanel, PanelColor, OverlayPanelAlpha);

            // 上の帯: タイトル / ツリー / 開拓ツリー / (空き) / 閉じる
            var bar = new GameObject("TopBar", typeof(RectTransform));
            bar.transform.SetParent(_upgradePanel.transform, false);
            SetAnchors((RectTransform)bar.transform, new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(OverlayPad, -OverlayPad - 64f), new Vector2(-OverlayPad, -OverlayPad));
            var hl = bar.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 14;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            var title = MakeText(bar.transform, "アップグレード", 30);
            title.fontStyle = FontStyles.Bold;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            _treeTabButton = MakeButton(bar.transform, "ツリー", AccentTeal, () => SetUpgradeTab(false), 24, 60);
            SetMinWidth(_treeTabButton, 190, flexible: false);
            _frontierTabButton = MakeButton(bar.transform, "開拓ツリー", CellColor, () => SetUpgradeTab(true), 24, 60);
            SetMinWidth(_frontierTabButton, 230, flexible: false);
            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(bar.transform, false);
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1;
            var close = MakeButton(bar.transform, "閉じる", CellColor, () => _upgradePanel.SetActive(false), 24, 60);
            SetMinWidth(close, 180, flexible: false);

            var bodyOffsetTop = -OverlayPad - 64f - 14f;

            // ツリーのタブ: 左にツリー (パン・ズーム)、右に詳細
            _treeTabRoot = new GameObject("TreeTab", typeof(RectTransform));
            _treeTabRoot.transform.SetParent(_upgradePanel.transform, false);
            SetAnchors((RectTransform)_treeTabRoot.transform, Vector2.zero, Vector2.one,
                new Vector2(OverlayPad, OverlayPad), new Vector2(-OverlayPad, bodyOffsetTop));
            BuildTreeViewport(_treeTabRoot.transform);
            BuildTreeDetail(_treeTabRoot.transform);

            // 開拓ツリーのタブ: 従来どおりの一覧 (開拓データで買う恒久強化。脱出しても残る)
            _frontierTabRoot = new GameObject("FrontierTab", typeof(RectTransform));
            _frontierTabRoot.transform.SetParent(_upgradePanel.transform, false);
            SetAnchors((RectTransform)_frontierTabRoot.transform, Vector2.zero, Vector2.one,
                new Vector2(OverlayPad, OverlayPad), new Vector2(-OverlayPad, bodyOffsetTop));
            var fl = _frontierTabRoot.AddComponent<VerticalLayoutGroup>();
            fl.spacing = 9;
            fl.childControlWidth = true;
            fl.childControlHeight = true;
            fl.childForceExpandWidth = true;
            fl.childForceExpandHeight = false;
            var note = MakeText(_frontierTabRoot.transform, "開拓データで買う恒久強化。脱出しても残る (惑星の中のアップグレードは「ツリー」のタブ)", 20);
            note.color = UiSkin.SubText;
            _upgradeList = MakeScrollList(_frontierTabRoot.transform, 9, out _upgradeScroll);
            _frontierTabRoot.SetActive(false);

            _upgradePanel.SetActive(false);
        }

        private void BuildTreeViewport(Transform parent)
        {
            var vp = new GameObject("TreeViewport", typeof(RectTransform));
            vp.transform.SetParent(parent, false);
            _treeViewport = (RectTransform)vp.transform;
            SetAnchors(_treeViewport, Vector2.zero, Vector2.one, Vector2.zero, new Vector2(-TreeDetailWidth - 16f, 0));
            var bg = vp.AddComponent<Image>();
            bg.color = new Color(0.01f, 0.03f, 0.05f, 0.55f); // ドラッグを拾う下地 (ノードの隙間を押してもパンできる)
            vp.AddComponent<RectMask2D>();
            var input = vp.AddComponent<FieldViewportInput>();
            input.Began = OnTreeDragBegin;
            input.Moved = OnTreeDrag;
            input.Ended = _ => _treeDragging = false;
            input.Scrolled = OnTreeScroll;

            var content = new GameObject("TreeContent", typeof(RectTransform));
            content.transform.SetParent(vp.transform, false);
            _treeContent = (RectTransform)content.transform;
            _treeContent.anchorMin = _treeContent.anchorMax = new Vector2(0, 1);
            _treeContent.pivot = new Vector2(0, 1);
            _treeContent.sizeDelta = TreeContentSize();

            // 路線の名前 (路線の列の上)。線とノードはその下
            var cols = new Dictionary<TreeLine, (int min, int max)>();
            foreach (var n in UpgradeTree.Nodes)
                cols[n.Line] = cols.TryGetValue(n.Line, out var c) ? (Math.Min(c.min, n.Col), Math.Max(c.max, n.Col)) : (n.Col, n.Col);
            foreach (var kv in cols)
            {
                float x0 = TreePad + kv.Value.min * TreePitchX, x1 = TreePad + kv.Value.max * TreePitchX + TreeNodeW;
                var head = MakeText(_treeContent, UpgradeTree.LineName(kv.Key) + "路線", 26, TextAlignmentOptions.Center);
                head.fontStyle = FontStyles.Bold;
                head.color = TreeLineColor(kv.Key);
                head.raycastTarget = false;
                head.textWrappingMode = TextWrappingModes.NoWrap;
                head.enableAutoSizing = true; // 1列だけの路線 (グリッド拡張) は幅がノード1つぶんなので、入らなければ縮める
                head.fontSizeMin = 16;
                head.fontSizeMax = ConsoleSkin.PixelSize(26);
                PlaceInTree((RectTransform)head.transform, new Vector2(x0, -TreePad * 0.5f), new Vector2(x1 - x0, 40f));
                var bar = MakeImage(_treeContent, "LineBar", null, TreeLineColor(kv.Key), Vector2.zero, Vector2.zero, preserveAspect: false);
                PlaceInTree(bar.rectTransform, new Vector2(x0, -TreePad * 0.5f - 44f), new Vector2(x1 - x0, 4f));
            }

            // 線 (前提 → 次)。ノードより先に作って後ろに置く
            _treeLinks.Clear();
            foreach (var n in UpgradeTree.Nodes)
                foreach (var p in UpgradeTree.Parents(n))
                    _treeLinks.Add(BuildTreeLink(p, n));

            _treeNodeViews.Clear();
            foreach (var n in UpgradeTree.Nodes) _treeNodeViews[n.Id] = BuildTreeNode(n);

            // ＋ / － / 全体 (窓の左下に重ねる。ツリーと一緒には動かない)
            var zoomBar = new GameObject("TreeZoom", typeof(RectTransform));
            zoomBar.transform.SetParent(vp.transform, false);
            var zrt = (RectTransform)zoomBar.transform;
            zrt.anchorMin = zrt.anchorMax = new Vector2(0, 0);
            zrt.pivot = new Vector2(0, 0);
            zrt.anchoredPosition = new Vector2(12, 12);
            zrt.sizeDelta = new Vector2(3 * 84 + 2 * 10, 72);
            var zl = zoomBar.AddComponent<HorizontalLayoutGroup>();
            zl.spacing = 10;
            zl.childControlWidth = true;
            zl.childControlHeight = true;
            zl.childForceExpandWidth = true;
            zl.childForceExpandHeight = true;
            MakeButton(zoomBar.transform, "－", CellColor, () => ZoomTreeAtLocal(TreeViewportCenterLocal(), 1f / TreeZoomStep), 34, 72);
            MakeButton(zoomBar.transform, "＋", CellColor, () => ZoomTreeAtLocal(TreeViewportCenterLocal(), TreeZoomStep), 34, 72);
            MakeButton(zoomBar.transform, "全体", CellColor, FitTree, 24, 72);
        }

        private static Vector2 TreeContentSize()
        {
            int maxCol = 0, maxRow = 0;
            foreach (var n in UpgradeTree.Nodes) { maxCol = Math.Max(maxCol, n.Col); maxRow = Math.Max(maxRow, n.Row); }
            return new Vector2(TreePad * 2 + maxCol * TreePitchX + TreeNodeW,
                               TreePad + TreeLineHeader + maxRow * TreePitchY + TreeNodeH + TreePad);
        }

        /// <summary>ノードの左上の位置 (ツリーの中。y は下向きに負)。</summary>
        private static Vector2 TreeNodeTopLeft(TreeNode n)
            => new Vector2(TreePad + n.Col * TreePitchX, -(TreePad + TreeLineHeader + n.Row * TreePitchY));

        /// <summary>ツリーの中の左上 (topLeft) に大きさ size で置く (アンカーは左上)。</summary>
        private static void PlaceInTree(RectTransform rt, Vector2 topLeft, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = topLeft;
            rt.sizeDelta = size;
        }

        private TreeNodeView BuildTreeNode(TreeNode n)
        {
            var v = new TreeNodeView { Node = n };
            var go = new GameObject("TreeNode_" + n.Id, typeof(RectTransform));
            go.transform.SetParent(_treeContent, false);
            var rt = (RectTransform)go.transform;
            PlaceInTree(rt, TreeNodeTopLeft(n), new Vector2(TreeNodeW, TreeNodeH));

            // 縁 (路線の色) → 塗り (状態の色) → 文字。選んでいるノードは外側に白い輪
            v.SelectRing = MakeImage(go.transform, "Select", null, UiSkin.SelectFrameColor, Vector2.zero, Vector2.one, preserveAspect: false);
            v.SelectRing.rectTransform.offsetMin = new Vector2(-7, -7);
            v.SelectRing.rectTransform.offsetMax = new Vector2(7, 7);
            v.SelectRing.enabled = false;
            v.Frame = go.AddComponent<Image>();
            v.Frame.color = TreeLineColor(n.Line);
            v.Fill = MakeImage(go.transform, "Fill", null, TreeStateFill(TreeNodeState.Locked, n.Line), Vector2.zero, Vector2.one, preserveAspect: false);
            v.Fill.rectTransform.offsetMin = new Vector2(5, 5);
            v.Fill.rectTransform.offsetMax = new Vector2(-5, -5);

            v.Button = go.AddComponent<Button>();
            v.Button.targetGraphic = v.Frame;
            v.Button.navigation = new Navigation { mode = Navigation.Mode.None };
            string id = n.Id;
            v.Button.onClick.AddListener(() => SelectTreeNode(id));
            v.Button.onClick.AddListener(OnAnyButtonClicked);

            v.Name = MakeText(go.transform, n.Name, 24, TextAlignmentOptions.Center);
            v.Name.raycastTarget = false;
            v.Name.fontStyle = FontStyles.Bold;
            v.Name.enableAutoSizing = true;
            v.Name.fontSizeMin = 16;
            v.Name.fontSizeMax = ConsoleSkin.PixelSize(24);
            var nrt = v.Name.rectTransform;
            nrt.anchorMin = new Vector2(0, 0.42f);
            nrt.anchorMax = new Vector2(1, 1);
            nrt.offsetMin = new Vector2(10, 0);
            nrt.offsetMax = new Vector2(-10, -8);

            v.Sub = MakeText(go.transform, "", 19, TextAlignmentOptions.Center);
            v.Sub.raycastTarget = false;
            v.Sub.enableAutoSizing = true;
            v.Sub.fontSizeMin = 14;
            v.Sub.fontSizeMax = ConsoleSkin.PixelSize(19);
            var srt = v.Sub.rectTransform;
            srt.anchorMin = new Vector2(0, 0);
            srt.anchorMax = new Vector2(1, 0.42f);
            srt.offsetMin = new Vector2(8, 8);
            srt.offsetMax = new Vector2(-8, 0);
            return v;
        }

        /// <summary>前提 → 次の線。同じ列なら縦1本、列が違えば「下 → 横 → 下」の折れ線。</summary>
        private TreeLinkView BuildTreeLink(TreeNode parent, TreeNode child)
        {
            var link = new TreeLinkView { Parent = parent, Child = child };
            var a = TreeNodeTopLeft(parent) + new Vector2(TreeNodeW * 0.5f, -TreeNodeH); // 前提の下の真ん中
            var b = TreeNodeTopLeft(child) + new Vector2(TreeNodeW * 0.5f, 0);           // 次の上の真ん中
            if (Mathf.Approximately(a.x, b.x))
            {
                link.Segments.Add(TreeSegment(a, b));
            }
            else
            {
                float midY = a.y - (TreePitchY - TreeNodeH) * 0.5f; // 前提のすぐ下の隙間
                var m1 = new Vector2(a.x, midY);
                var m2 = new Vector2(b.x, midY);
                link.Segments.Add(TreeSegment(a, m1));
                link.Segments.Add(TreeSegment(m1, m2));
                link.Segments.Add(TreeSegment(m2, b));
            }
            return link;
        }

        /// <summary>縦か横の線分 (ツリーの中の2点)。</summary>
        private Image TreeSegment(Vector2 p, Vector2 q)
        {
            var img = MakeImage(_treeContent, "Link", null, UiSkin.SubText, Vector2.zero, Vector2.zero, preserveAspect: false);
            float left = Mathf.Min(p.x, q.x) - TreeLinkWidth * 0.5f, top = Mathf.Max(p.y, q.y) + TreeLinkWidth * 0.5f;
            float w = Mathf.Abs(p.x - q.x) + TreeLinkWidth, h = Mathf.Abs(p.y - q.y) + TreeLinkWidth;
            PlaceInTree(img.rectTransform, new Vector2(left, top), new Vector2(w, h));
            return img;
        }

        private void BuildTreeDetail(Transform parent)
        {
            var col = new GameObject("TreeDetail", typeof(RectTransform));
            col.transform.SetParent(parent, false);
            var rt = (RectTransform)col.transform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 0.5f);
            rt.offsetMin = new Vector2(-TreeDetailWidth, 0);
            rt.offsetMax = Vector2.zero;
            var img = col.AddComponent<Image>();
            img.raycastTarget = false;
            UiSkin.StyleCard(img);
            var vl = col.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(20, 20, 18, 18);
            vl.spacing = 12;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;

            _treeDetailLine = MakeText(col.transform, "", 20);
            _treeDetailTitle = MakeText(col.transform, "ノードを選ぶと詳細が出る", 30);
            _treeDetailTitle.fontStyle = FontStyles.Bold;
            _treeDetailBody = MakeText(col.transform, "", 22);
            _treeDetailBody.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            _treeDetailBody.alignment = TextAlignmentOptions.TopLeft;
            _treeDetailBody.enableAutoSizing = true;
            _treeDetailBody.fontSizeMin = 16;
            _treeDetailBody.fontSizeMax = ConsoleSkin.PixelSize(22);
            _treeBuyButton = MakeButton(col.transform, "購入", AccentTeal, OnTreeBuy, 26, 76);
            _treeBuyLabel = _treeBuyButton.GetComponentInChildren<TextMeshProUGUI>();
            _treeBuyButton.interactable = false;

            // 凡例 (状態の色)
            var legend = MakeText(col.transform,
                $"<color=#{ColorUtility.ToHtmlStringRGB(TreeStateFill(TreeNodeState.Available, TreeLine.Tap) * 1.6f)}>■</color> 購入できる  " +
                $"<color=#{ColorUtility.ToHtmlStringRGB(UiSkin.OrangeLight)}>■</color> 資金不足  " +
                $"<color=#{ColorUtility.ToHtmlStringRGB(UiSkin.SubText)}>■</color> ロック中  " +
                $"<color=#{ColorUtility.ToHtmlStringRGB(UiSkin.Text)}>■</color> 購入済み (路線の色)", 18);
            legend.color = UiSkin.SubText;
        }

        // ---------------- 開く・タブ ----------------

        private void SetUpgradeTab(bool frontier)
        {
            _frontierTabOpen = frontier;
            if (_treeTabRoot != null) _treeTabRoot.SetActive(!frontier);
            if (_frontierTabRoot != null) _frontierTabRoot.SetActive(frontier);
            if (_treeTabButton != null) Tint(_treeTabButton, frontier ? CellColor : AccentTeal);
            if (_frontierTabButton != null) Tint(_frontierTabButton, frontier ? AccentTeal : CellColor);
            RefreshUpgradePanel(force: true);
            if (frontier) ScrollToTop(_upgradeScroll);
        }

        /// <summary>ツリーを開いたとき: 最初の1回は、タップ路線の左上が見える倍率・位置にする (以後は前の見え方のまま)。</summary>
        private void EnsureTreeView()
        {
            if (_treeViewSet || _treeViewport == null || _treeViewport.rect.width < 1f) return;
            _treeViewSet = true;
            _treeZoom = Mathf.Clamp(_treeViewport.rect.height / (TreePad + TreeLineHeader + 4.2f * TreePitchY), TreeZoomMin, 1f);
            _treeContent.anchoredPosition = Vector2.zero;
            ApplyTreeTransform();
        }

        // ---------------- パン・ズーム ----------------

        /// <summary>画面の点を、ツリーの窓の中の座標 (窓の左上が原点、y は上向き) にする。</summary>
        private bool ScreenToTreeViewport(Vector2 screen, Camera cam, out Vector2 local)
        {
            local = Vector2.zero;
            if (_treeViewport == null) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_treeViewport, screen, cam, out var p)) return false;
            var r = _treeViewport.rect;
            local = new Vector2(p.x - r.xMin, p.y - r.yMax);
            return true;
        }

        private void OnTreeDragBegin(PointerEventData e)
        {
            _treeDragging = ScreenToTreeViewport(e.position, e.pressEventCamera, out _treeDragLast);
        }

        private void OnTreeDrag(PointerEventData e)
        {
            if (!_treeDragging || _treePinchLast > 0f) return; // ピンチ中はパンしない
            if (!ScreenToTreeViewport(e.position, e.pressEventCamera, out var p)) return;
            _treeContent.anchoredPosition += p - _treeDragLast;
            _treeDragLast = p;
            ApplyTreeTransform();
        }

        private void OnTreeScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            if (!ScreenToTreeViewport(e.position, e.enterEventCamera, out var p)) p = TreeViewportCenterLocal();
            ZoomTreeAtLocal(p, Mathf.Pow(WheelZoomStep, Mathf.Clamp(e.scrollDelta.y, -3f, 3f)));
        }

        /// <summary>窓の真ん中 (窓の左上が原点の座標)。</summary>
        private Vector2 TreeViewportCenterLocal()
            => _treeViewport != null ? new Vector2(_treeViewport.rect.width * 0.5f, -_treeViewport.rect.height * 0.5f) : Vector2.zero;

        /// <summary>窓の中の点 (窓の左上が原点) を中心に factor 倍する。</summary>
        private void ZoomTreeAtLocal(Vector2 local, float factor)
        {
            if (_treeContent == null) return;
            float next = Mathf.Clamp(_treeZoom * factor, TreeZoomMin, TreeZoomMax);
            if (Mathf.Approximately(next, _treeZoom)) return;
            var pos = _treeContent.anchoredPosition;
            _treeContent.anchoredPosition = local - (local - pos) * (next / _treeZoom);
            _treeZoom = next;
            ApplyTreeTransform();
        }

        /// <summary>ツリー全体が窓に入る倍率にする。</summary>
        private void FitTree()
        {
            if (_treeViewport == null) return;
            var size = TreeContentSize();
            var vp = _treeViewport.rect.size;
            _treeZoom = Mathf.Clamp(Mathf.Min(vp.x / size.x, vp.y / size.y), TreeZoomMin, TreeZoomMax);
            _treeContent.anchoredPosition = Vector2.zero;
            ApplyTreeTransform();
        }

        /// <summary>倍率を当て、ツリーが窓の外へ逃げないように位置を収める (窓より小さければ左上に寄せる)。</summary>
        private void ApplyTreeTransform()
        {
            if (_treeContent == null || _treeViewport == null) return;
            _treeContent.localScale = new Vector3(_treeZoom, _treeZoom, 1f);
            var size = TreeContentSize() * _treeZoom;
            var vp = _treeViewport.rect.size;
            var pos = _treeContent.anchoredPosition;
            float minX = Mathf.Min(0f, vp.x - size.x), maxY = Mathf.Max(0f, size.y - vp.y);
            pos.x = Mathf.Clamp(pos.x, minX, 0f);
            pos.y = Mathf.Clamp(pos.y, 0f, maxY);
            _treeContent.anchoredPosition = pos;
        }

        /// <summary>毎フレーム: ツリーを開いている間の2本指のピンチ。</summary>
        private void HandleTreePinch()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            bool open = _upgradePanel != null && _upgradePanel.activeSelf && !_frontierTabOpen && _treeViewport != null;
            if (!open || Input.touchCount < 2)
            {
                _treePinchLast = -1f;
                return;
            }
            var a = Input.GetTouch(0).position;
            var b = Input.GetTouch(1).position;
            float dist = Vector2.Distance(a, b);
            var cam = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
            if (!ScreenToTreeViewport((a + b) * 0.5f, cam, out var mid)) return;
            if (_treePinchLast > 0f && dist > 1f) ZoomTreeAtLocal(mid, dist / _treePinchLast);
            _treePinchLast = dist;
            _treeDragging = false; // ピンチの後に残った1本指でパンが跳ねないように
#endif
        }

        // ---------------- 状態の反映・選択・購入 ----------------

        /// <summary>ノードの色・文字と詳細の欄を、状態に合わせて直す (変わったときだけ)。</summary>
        private void RefreshTree(bool force)
        {
            var s = State;
            if (s == null || _treeContent == null) return;
            EnsureTreeView();
            var sig = new System.Text.StringBuilder(_treeSelected ?? "-");
            foreach (var n in UpgradeTree.Nodes)
                sig.Append('|').Append((int)UpgradeTree.StateOf(s, n)).Append(UpgradeTree.Level(s, n));
            // 詳細の欄は価格と手持ちを出すので、手持ちの変化でも直す (0.25 秒ごと。変わらなければ何もしない)
            sig.Append('|').Append(Math.Floor(s.Credits)).Append('|').Append(Math.Floor(s.StarFragments)).Append('|').Append(s.TotalTaps / 100).Append('|').Append(Math.Floor(s.TotalPartsProduced));
            string signature = sig.ToString();
            if (!force && signature == _treeSignature) return;
            _treeSignature = signature;

            foreach (var v in _treeNodeViews.Values)
            {
                var st = UpgradeTree.StateOf(s, v.Node);
                v.Fill.color = TreeStateFill(st, v.Node.Line);
                v.Frame.color = st == TreeNodeState.Locked ? Color.Lerp(TreeLineColor(v.Node.Line), Color.black, 0.55f) : TreeLineColor(v.Node.Line);
                v.Name.color = st == TreeNodeState.Locked ? UiSkin.SubText : UiSkin.Text;
                v.Sub.color = TreeStateTextColor(st);
                v.Sub.text = TreeNodeSubText(s, v.Node, st);
                v.SelectRing.enabled = v.Node.Id == _treeSelected;
            }
            foreach (var link in _treeLinks)
            {
                bool lit = UpgradeTree.Level(s, link.Parent) > 0;
                var c = lit ? TreeLineColor(link.Child.Line) : new Color(UiSkin.SubText.r, UiSkin.SubText.g, UiSkin.SubText.b, 0.35f);
                foreach (var seg in link.Segments) seg.color = c;
            }
            RefreshTreeDetail(s);
        }

        /// <summary>ノードの下の段の文字: 段 (段のあるノード) と、価格か状態。</summary>
        private static string TreeNodeSubText(GameState s, TreeNode n, TreeNodeState st)
        {
            string lv = n.Repeatable ? $"Lv{UpgradeTree.Level(s, n)}  " : "";
            if (st == TreeNodeState.Owned) return lv + "購入済み";
            if (st == TreeNodeState.Locked) return lv + "ロック中";
            return lv + TreeCostText(n, UpgradeTree.NextCost(s, n));
        }

        private static string TreeCostText(TreeNode n, double cost)
            => n.Currency == TreeCurrency.Stars ? $"★{NumFormat.Jp(cost)}" : $"{NumFormat.Jp(cost)} Cr";

        private void SelectTreeNode(string id)
        {
            _treeSelected = id;
            RefreshTree(force: true);
        }

        private void RefreshTreeDetail(GameState s)
        {
            var n = _treeSelected != null ? UpgradeTree.Find(_treeSelected) : null;
            if (n == null)
            {
                _treeDetailLine.text = "";
                _treeDetailTitle.text = "ノードを選ぶと詳細が出る";
                _treeDetailBody.text = "ドラッグで動かし、ピンチ・ホイール・＋／－で拡大縮小。\n線は前提: 上のノードを買うと、線の先のノードが買えるようになる。";
                _treeBuyLabel.text = "購入";
                _treeBuyButton.interactable = false;
                Tint(_treeBuyButton, CellColor);
                return;
            }
            var st = UpgradeTree.StateOf(s, n);
            int lv = UpgradeTree.Level(s, n);
            _treeDetailLine.text = $"<color=#{ColorUtility.ToHtmlStringRGB(TreeLineColor(n.Line))}>{UpgradeTree.LineName(n.Line)}路線</color>  /  " +
                                   $"<color=#{ColorUtility.ToHtmlStringRGB(TreeStateTextColor(st))}>{TreeStateLabel(st)}</color>";
            _treeDetailTitle.text = n.Repeatable ? $"{n.Name}  Lv{lv}" : n.Name;

            var body = new System.Text.StringBuilder();
            body.Append(UpgradeTree.EffectText(s, n));
            body.Append("\n\n");
            if (st != TreeNodeState.Owned)
            {
                double cost = UpgradeTree.NextCost(s, n);
                double have = UpgradeTree.Funds(s, n);
                body.Append($"価格: {TreeCostText(n, cost)} (手持ち {(n.Currency == TreeCurrency.Stars ? "★" + NumFormat.Jp(have) : NumFormat.Jp(have) + " Cr")})\n");
            }
            string missing = UpgradeTree.MissingRequirementsText(s, n);
            if (n.Requires.Length == 0) body.Append("前提: なし\n");
            else if (missing.Length > 0) body.Append($"前提: <color=#{ColorUtility.ToHtmlStringRGB(UiSkin.OrangeLight)}>{missing} を先に買う</color>\n");
            else body.Append("前提: 満たしている\n");
            string cond = UpgradeTree.UnmetCondition(s, n);
            if (cond != null && st != TreeNodeState.Owned) body.Append($"条件: <color=#{ColorUtility.ToHtmlStringRGB(UiSkin.OrangeLight)}>{cond}</color>\n");
            body.Append(n.PerPlanet ? "この惑星の中だけ (脱出すると戻る)" : "脱出しても残る");
            _treeDetailBody.text = body.ToString();

            bool can = st == TreeNodeState.Available;
            _treeBuyButton.interactable = can;
            Tint(_treeBuyButton, can ? AccentTeal : CellColor);
            _treeBuyLabel.text = st switch
            {
                TreeNodeState.Owned => "購入済み",
                TreeNodeState.Locked => "前提が足りない",
                TreeNodeState.TooExpensive => cond != null ? "条件が足りない" : $"資金不足 ({TreeCostText(n, UpgradeTree.NextCost(s, n))})",
                _ => $"購入 ({TreeCostText(n, UpgradeTree.NextCost(s, n))})",
            };
        }

        private void OnTreeBuy()
        {
            var s = State;
            var n = _treeSelected != null ? UpgradeTree.Find(_treeSelected) : null;
            if (s == null || n == null) return;
            double cr = s.Credits, stars = s.StarFragments, data = s.FrontierData;
            int oresBefore = s.OresUnlocked;
            bool ok = UpgradeTree.TryBuy(s, n.Id);
            Sound(ok && Spent(cr, stars, data, s) ? Sfx.Purchase : Sfx.Fail);
            if (ok && s.OresUnlocked > oresBefore)
            {
                // 鉱石の解放: 以前の一覧と同じく、知らせてフィールドを広げる
                var ore = OreUnlock.Order[s.OresUnlocked - 1];
                ShowBanner($"{Glyph.Sparkle} {ResourceCatalog.All[ore].Name}を解放した！ 採掘場の外周に新しい鉱脈が出た", 3f, important: true);
                CheckFieldGrowth(s);
            }
            else if (ok && n.Id == "logi_belt")
            {
                ShowBanner($"{Glyph.Sparkle} ベルト輸送を解放した！ パレットの「ベルト」を外周までつなごう", 3f, important: true);
                RefreshBeltPalette(s);
            }
            else if (ok) ShowBanner($"{n.Name} を買った", 2f);
            RefreshTree(force: true);
        }

        /// <summary>チュートリアルで光らせるノード (ピッケル・鉱石の解放)。いま買える次の段。</summary>
        private Button TreeTargetButton(GameState s, TutorialTarget target)
        {
            if (_frontierTabOpen) return _treeTabButton; // 開拓ツリーを見ていれば、まずツリーのタブ
            TreeNode want = null;
            foreach (var n in UpgradeTree.Nodes)
            {
                bool match = target == TutorialTarget.PickaxeUpgradeRow ? n.Id.StartsWith("tap_pickaxe_", StringComparison.Ordinal)
                    : target == TutorialTarget.UnlockOreRow && n.Id.StartsWith("grid_ore_", StringComparison.Ordinal);
                if (!match || UpgradeTree.IsMaxed(s, n) || !UpgradeTree.PrerequisitesMet(s, n)) continue;
                want = n;
                break;
            }
            if (want == null) return null;
            // 選んでいれば購入ボタン、まだなら そのノード
            if (_treeSelected == want.Id) return _treeBuyButton;
            return _treeNodeViews.TryGetValue(want.Id, out var v) ? v.Button : null;
        }

        /// <summary>チュートリアルで光らせるノードが窓に見えるように、ツリーを動かす (見えていれば動かさない)。</summary>
        private void RevealTreeNode(Button nodeButton)
        {
            if (nodeButton == null || _treeViewport == null || nodeButton.transform.parent != _treeContent) return;
            var rt = (RectTransform)nodeButton.transform;
            var tl = rt.anchoredPosition * _treeZoom + _treeContent.anchoredPosition; // 窓の左上が原点
            var size = rt.sizeDelta * _treeZoom;
            var vp = _treeViewport.rect.size;
            if (tl.x >= 0 && tl.x + size.x <= vp.x && -tl.y >= 0 && -tl.y + size.y <= vp.y) return;
            var pos = _treeContent.anchoredPosition;
            pos.x += vp.x * 0.5f - (tl.x + size.x * 0.5f);
            pos.y += -vp.y * 0.5f - (tl.y - size.y * 0.5f);
            _treeContent.anchoredPosition = pos;
            ApplyTreeTransform();
        }
    }
}

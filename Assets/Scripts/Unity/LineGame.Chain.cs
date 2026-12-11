using System;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 工程チェーン画面 (Issue #52、Claude Design のモック Tools/design-mock-chain)。1920x1080 を基準に、6つの区画に分ける:
    ///
    /// - 上: ヘッダー (y16 h72) と、工程ごとの流れの帯 (y104 h136。最後のマスは出荷の目標)
    /// - 左: 資源 (x24 w340)。置き場の物の在庫と増減
    /// - 中: 工程チェーン (x380〜右から380)。工程ごとの縦の枠に設備のタイル、枠の間にベルト。
    ///   横長 (21:9) で広がった分はここが受け取る (左右の区画は幅を変えない)
    /// - 右: ステータス (w340)。ライン効率・律速の改善率と「設備を選ぶ」・船の完成度・FEVER (まだ無い)
    /// - 下: ひとことと色の凡例 (y976 h80)。2台を選ぶと、ここがマージの確認 (y856 h200) に変わる
    ///
    /// 色は役割で分ける: オレンジ = 律速 (直す場所) と押すボタン、ティール = 情報・選択中、
    /// 淡い赤 = 減速中、灰 = 材料待ち。強い赤 (#FF5D5D) は使わない (警告・削除だけの色)。
    /// 設備の枠と Lv の札はレベル色 (Lv1 鉄 → Lv2 青 → Lv3 紫 → Lv4 桃 → Lv5 以上 虹)。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float HeaderY = 16, HeaderH = 72, BandY = 104, BandH = 136;
        private const float SideX = 24, SideW = 340, ColumnTop = 256;
        private const float ChainX = 380, BlockW = 168, BlockTop = 318, BlockH = 532;
        private const float TileW = 148, TileH = 132, TileGap = 8;
        // 半分の高さの枠 (1列に工程が2つ) は、小さいタイルを2列に並べる (3台＋空き枠まで、スクロールせずに見える)
        private const float MiniW = (TileW - TileGap) / 2f, MiniH = 80;
        private const float BottomH = 80, MergeH = 200;
        private const float TargetW = 300;
        private const float DimAlpha = 0.32f;

        private TextMeshProUGUI _hdrCredits;
        private readonly Dictionary<string, FlowCell> _cells = new Dictionary<string, FlowCell>();
        private TextMeshProUGUI _targetValue, _targetTag;
        private readonly Dictionary<string, ResRow> _resRows = new Dictionary<string, ResRow>();
        private readonly Dictionary<string, BlockView> _blocks = new Dictionary<string, BlockView>();
        private readonly List<BeltView> _belts = new List<BeltView>();
        private RectTransform _chain, _tagRow;
        private TextMeshProUGUI _tagText;
        private TextMeshProUGUI _effValue, _bnTitle, _bnRate, _bnGain, _bnText, _complValue, _etaValue, _etaAfter, _feverNote;
        private RectTransform _effFill, _complFill;
        private Image _bnCard, _bnChip;
        private Button _bnButton;
        private string _bnAction = "";
        private GameObject _hintBar, _mergePanel;
        private TextMeshProUGUI _hintText;
        private TextMeshProUGUI _mpStage, _mpLine, _mpGain, _mpNext;
        private readonly TileView[] _mpTiles = new TileView[3];
        private readonly TextMeshProUGUI[] _mpNames = new TextMeshProUGUI[3];

        // 選んだ設備 (同じ工程の中の並びの番号。高い段位から並ぶ)。2台そろうとマージの確認を出す
        private string _selStage;
        private readonly List<int> _sel = new List<int>();
        private LineMergePreview _preview;
        private int _bnColumn = -1;
        private bool _jam;

        private sealed class FlowCell
        {
            public Image Fill, Edge;
            public TextMeshProUGUI Name, Value, Tag;
        }

        private sealed class ResRow
        {
            public TextMeshProUGUI Stock, Rate;
        }

        private sealed class TileView
        {
            public Button Button;
            public RectTransform Rect;
            public CanvasGroup Group;
            public Image Glow, Ring, Fill, Badge, SelBadge;
            public TextMeshProUGUI BadgeText, Rate, SelText;
            public int Tier;
            public bool Rainbow;
            // まとめて出る工程 (充電) の進み具合: 1回 (60秒で4個) のうちどこまで進んだか
            public Image Gauge;
            public TextMeshProUGUI GaugeText;
            public float Phase, CycleSec;
        }

        private sealed class BlockView
        {
            public string Id;
            public LineStageDef Def;
            public RectTransform Root, Viewport, Content;
            public ScrollRect Scroll;
            public Image Fill, Edge, ChipFill, ChipEdge;
            public TextMeshProUGUI Name, Count, Chip;
            public readonly List<TileView> Tiles = new List<TileView>();
            public Button Empty;
            public CanvasGroup EmptyGroup;
            public TextMeshProUGUI EmptyText;
            public string Signature = "";
            public bool Compact;
        }

        private sealed class BeltView
        {
            public int Column;
            public RectTransform Rect;
            public readonly List<RectTransform> Items = new List<RectTransform>();
            public RectTransform Pile;
            public TextMeshProUGUI PileText;
        }

        // ================= 作る =================

        private void BuildChainScreen()
        {
            var cgo = new GameObject("LineCanvas");
            var canvas = cgo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = cgo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            // スマホでも 1920x1080 の基準のまま (モックの寸法どおり)。横長・縦長のどちらでも基準の全体が画面に入る
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            cgo.AddComponent<GraphicRaycaster>();
            EnsureEventSystem();
            _root = cgo.transform;

            var bg = S.Image(_root, "Background", null, S.Bg);
            S.Stretch(bg.rectTransform);
            var tex = IconLibrary.Background(_s.Planet);
            if (tex != null)
            {
                var raw = S.Rect(_root, "Backdrop").gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                raw.color = new Color(0.55f, 0.6f, 0.62f, 1f);
                raw.raycastTarget = false;
                var fit = raw.gameObject.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = (float)tex.width / Mathf.Max(1, tex.height);
            }
            // 背景は画面の端まで、ボタンや文字はノッチ・ホームバーで隠れない範囲に (Issue #71)
            _canvasRoot = _root;
            _safe = S.Rect(_canvasRoot, "SafeArea");
            S.Stretch(_safe);
            _root = _safe;
            ApplySafeArea();

            BuildHeader();
            BuildFlowBand();
            BuildResources();
            BuildChain();
            BuildStatus();
            BuildBottom();
            BuildMergePanel();
            BuildTreePanel();
            BuildFrontierPanel(); // 開拓ツリー (Issue #77。LineGame.Frontier.cs)
            BuildCompletePanel();
            BuildAwayPanel(); // 留守の間の知らせ (完成の表示より手前。LineGame.Away.cs)
            BuildSettingsPanel(); // 設定 (Issue #60。LineGame.Settings.cs)
            BuildEscapeLayers(); // 脱出の確認・演出・次の惑星の紹介 (Issue #76。LineGame.Escape.cs)
            BuildOxygenLayers(); // 酸素の警告・数え・酸素切れ (Issue #80。LineGame.Oxygen.cs)
        }

        /// <summary>上から y、左右の余白 side で横いっぱい (高さ h)。</summary>
        private static void TopBand(RectTransform rt, float y, float h, float left, float right)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(left, -(y + h));
            rt.offsetMax = new Vector2(-right, -y);
        }

        private TextMeshProUGUI L(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left)
            => S.Label(parent, name, text, size, color, align, _font);

        private void BuildHeader()
        {
            var h = S.Panel(_root, "Header");
            TopBand(h.rectTransform, HeaderY, HeaderH, SideX, SideX);
            var t = h.transform;

            var planet = S.Image(t, "PlanetMark", S.Disc(), PlanetColor(_s.Planet));
            S.Place(planet.rectTransform, 24, 14, 44, 44);
            var ring = S.Image(planet.transform, "Ring", S.Glow(), new Color(1, 1, 1, 0.25f));
            S.Stretch(ring.rectTransform, -10, -10, -10, -10);

            var brand = L(t, "Brand", GameBrand.Name, 24, S.Sub);
            S.Place(brand.rectTransform, 86, 20, 170, 32);
            S.Fit(brand, 16);
            var div = S.Image(t, "Divider", null, S.Line);
            S.Place(div.rectTransform, 264, 20, 2, 32);
            var name = L(t, "PlanetName", PlanetSetup.PlanetNames[Math.Max(0, _s.Planet) % PlanetSetup.PlanetNames.Length], 36, S.Text);
            S.Place(name.rectTransform, 282, 12, 300, 48);
            S.Fit(name, 22);
            var line = L(t, "LineName", _s.Layout.Name + (_demo ? "  (見本)" : ""), 22, S.Dim);
            S.Place(line.rectTransform, 520, 22, 300, 32);
            S.Fit(line, 16);

            // 右から: 開拓データ (Issue #77)・スキルツリー・設定・所持金 (「やり直す」は無くした。Issue #75)
            var right = S.Rect(t, "Right");
            right.anchorMin = right.anchorMax = new Vector2(1, 0.5f);
            right.pivot = new Vector2(1, 0.5f);
            right.anchoredPosition = new Vector2(-12, 0);
            right.sizeDelta = new Vector2(876, 56);
            var tree = S.Button(right, "OpenTree", "スキルツリー", S.ButtonKind.Normal, 24, OpenTree, _font);
            _treeButton = tree; // 案内で光らせる (LineGame.Tutorial.cs)
            S.Place((RectTransform)tree.transform, 412, 2, 180, 52);
            var settings = S.Button(right, "OpenSettings", "", S.ButtonKind.Normal, 24, OpenSettings, _font);
            S.Place((RectTransform)settings.transform, 340, 2, 64, 52);
            var gear = S.Image(settings.transform, "Icon", MaskSprite("hdr-gear", IconGear), S.Text, false);
            S.Place(gear.rectTransform, 16, 10, 32, 32);
            var credits = S.Image(right, "Credits", S.Cut(8), S.Cell);
            S.Place(credits.rectTransform, 0, 0, 332, 56);
            var cedge = S.Image(credits.transform, "Edge", S.CutRing(8, 1), S.Line);
            S.Stretch(cedge.rectTransform);
            _hdrCredits = L(credits.transform, "Value", "", 38, S.Text, TextAlignmentOptions.Right);
            S.Stretch(_hdrCredits.rectTransform, 12, 2, 16, 2);
            S.Fit(_hdrCredits, 22);
            BuildFrontierButton(right, 604, 272); // LineGame.Frontier.cs
        }

        private static Color PlanetColor(int planet) => (Math.Max(0, planet) % 4) switch
        {
            0 => S.Hex(0x46D6C8),
            1 => S.Hex(0x9FE0FF),
            2 => S.Hex(0xFF9A5C),
            _ => S.Hex(0xB59BFF),
        };

        private void BuildFlowBand()
        {
            var band = S.Panel(_root, "FlowBand");
            TopBand(band.rectTransform, BandY, BandH, SideX, SideX);
            var cells = S.Rect(band.transform, "Cells");
            S.Stretch(cells, 12, 12, TargetW + 28, 12);
            var stages = _s.Layout.Stages;
            int n = stages.Count;
            // 8工程の惑星では1マスが狭い (1920 で約 190)。名前・値・状態の3行に分けて、どれも縮めて収める
            for (int i = 0; i < n; i++)
            {
                var def = stages[i];
                var c = new FlowCell();
                var cell = S.Image(cells, "Cell-" + def.Id, S.Cut(10), S.Cell);
                var rt = cell.rectTransform;
                rt.anchorMin = new Vector2((float)i / n, 0);
                rt.anchorMax = new Vector2((float)(i + 1) / n, 1);
                rt.offsetMin = new Vector2(i == 0 ? 0 : 12, 0);
                rt.offsetMax = new Vector2(i == n - 1 ? 0 : -12, 0);
                c.Fill = cell;
                c.Edge = S.Image(cell.transform, "Edge", S.CutRing(10, 2), S.Line);
                S.Stretch(c.Edge.rectTransform);
                var icon = MachineIcon(cell.transform, def, 40);
                S.Place(icon, 12, 10, 40, 40);
                c.Name = L(cell.transform, "Name", def.Name, 24, S.Text);
                S.Stretch(c.Name.rectTransform, 60, 10, 10, 72);
                S.Fit(c.Name, 14);
                c.Value = L(cell.transform, "Value", "", 46, S.Text);
                S.Stretch(c.Value.rectTransform, 12, 46, 10, 26);
                S.Fit(c.Value, 22);
                c.Tag = L(cell.transform, "Tag", "", 19, S.Sub);
                S.Stretch(c.Tag.rectTransform, 12, 86, 10, 4);
                S.Fit(c.Tag, 13);
                _cells[def.Id] = c;
                if (i < n - 1)
                {
                    var arrow = L(cells, "Arrow", "›", 34, S.TealDeep, TextAlignmentOptions.Center);
                    var art = arrow.rectTransform;
                    art.anchorMin = art.anchorMax = new Vector2((float)(i + 1) / n, 0.5f);
                    art.sizeDelta = new Vector2(24, 40);
                }
            }
            var target = S.Image(band.transform, "Target", S.Cut(10), S.Cell);
            var trt = target.rectTransform;
            trt.anchorMin = new Vector2(1, 0);
            trt.anchorMax = new Vector2(1, 1);
            trt.pivot = new Vector2(1, 0.5f);
            trt.offsetMin = new Vector2(-(TargetW + 12), 12);
            trt.offsetMax = new Vector2(-12, -12);
            var tedge = S.Image(target.transform, "Edge", S.CutRing(10, 2), S.Line);
            S.Stretch(tedge.rectTransform);
            var tl = L(target.transform, "Label", "出荷 / 目標", 24, S.Text);
            S.Stretch(tl.rectTransform, 16, 10, 100, 72);
            S.Fit(tl, 16);
            _targetTag = L(target.transform, "Tag", "", 20, S.Gold, TextAlignmentOptions.Right);
            S.Stretch(_targetTag.rectTransform, 150, 10, 14, 72);
            _targetValue = L(target.transform, "Value", "", 48, S.Text);
            S.Stretch(_targetValue.rectTransform, 16, 44, 14, 8);
            S.Fit(_targetValue, 22);
        }

        private RectTransform MachineIcon(Transform parent, LineStageDef def, float size)
        {
            var kind = LineScreen.Machine(def);
            var sprite = IconLibrary.Facility(kind);
            if (sprite != null)
            {
                var img = S.Image(parent, "Icon", sprite, Color.white, false);
                img.preserveAspect = true;
                return img.rectTransform;
            }
            // 絵が無いとき (フォールバックの確認・取り込み前) は設備の名前の頭文字
            var box = S.Image(parent, "Icon", S.Cut(6), S.Well);
            var t = L(box.transform, "Glyph", LineScreen.MachineName(kind).Substring(0, 1), size * 0.5f, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(t.rectTransform);
            return box.rectTransform;
        }

        private Sprite ItemSprite(string item) => IconLibrary.LoadSprite(IconLibrary.IconFolder + "res_" + IconLibrary.ToSnake(item ?? ""));

        private void BuildResources()
        {
            var p = S.Panel(_root, "Resources");
            var rt = p.rectTransform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.offsetMin = new Vector2(SideX, SideX);
            rt.offsetMax = new Vector2(SideX + SideW, -ColumnTop);
            var title = L(p.transform, "Title", "資源", 32, S.Teal);
            S.Place(title.rectTransform, 20, 18, 160, 44);
            var head = L(p.transform, "Head", "在庫 / 増減", 18, S.Dim, TextAlignmentOptions.Right);
            S.Place(head.rectTransform, 150, 28, 170, 28);
            float y = 76;
            const float rowH = 72;
            foreach (var item in _s.Layout.BufferItems)
            {
                var row = S.Rect(p.transform, "Res-" + item);
                S.Place(row, 16, y, SideW - 32, rowH);
                var well = S.Image(row, "Well", S.Cut(6), S.Well);
                S.Place(well.rectTransform, 2, 10, 52, 52);
                var sp = ItemSprite(item);
                if (sp != null)
                {
                    var icon = S.Image(well.transform, "Icon", sp, Color.white, false);
                    icon.preserveAspect = true;
                    S.Stretch(icon.rectTransform, 5, 5, 5, 5);
                }
                var name = L(row, "Name", _s.Layout.ItemName(item), 20, S.Sub);
                S.Place(name.rectTransform, 66, 6, 150, 26);
                S.Fit(name, 14);
                var r = new ResRow();
                r.Stock = L(row, "Stock", "", 30, S.Text);
                S.Place(r.Stock.rectTransform, 66, 32, 130, 36);
                S.Fit(r.Stock, 18);
                r.Rate = L(row, "Rate", "", 20, S.Sub, TextAlignmentOptions.Right);
                S.Place(r.Rate.rectTransform, 170, 22, SideW - 32 - 172, 32);
                S.Fit(r.Rate, 13);
                var sep = S.Image(row, "Sep", null, new Color(S.Line.r, S.Line.g, S.Line.b, 0.6f));
                S.Place(sep.rectTransform, 0, rowH - 1, SideW - 32, 1);
                _resRows[item] = r;
                y += rowH;
            }
        }

        // ---- 工程チェーン ----

        private void BuildChain()
        {
            _chain = S.Rect(_root, "Chain");
            _chain.anchorMin = new Vector2(0, 0);
            _chain.anchorMax = new Vector2(1, 1);
            _chain.offsetMin = new Vector2(ChainX, 0);
            _chain.offsetMax = new Vector2(-ChainX, 0);
            int cols = Math.Max(1, _s.Layout.Columns);

            // 枠の間のベルト (枠より先に作って、枠の後ろに置く)
            for (int c = 0; c < cols - 1; c++)
            {
                float a0 = ColAnchor(c, cols), a1 = ColAnchor(c + 1, cols);
                var b = new BeltView { Column = c };
                var rt = S.Rect(_chain, "Belt-" + c);
                rt.anchorMin = new Vector2(a0, 1);
                rt.anchorMax = new Vector2(a1, 1);
                rt.pivot = new Vector2(0.5f, 0.5f);
                float y = BlockTop + BlockH / 2;
                rt.offsetMin = new Vector2(BlockW * (1 - a0) - 4, -(y + 16));
                rt.offsetMax = new Vector2(-BlockW * a1 + 4, -(y - 16));
                var stripes = S.Image(rt, "Stripes", S.BeltStripes(), Color.white);
                stripes.type = Image.Type.Tiled;
                S.Stretch(stripes.rectTransform);
                var edge = S.Image(rt, "Edge", null, S.Line);
                edge.rectTransform.anchorMin = new Vector2(0, 1);
                edge.rectTransform.anchorMax = new Vector2(1, 1);
                edge.rectTransform.offsetMin = new Vector2(0, -2);
                edge.rectTransform.offsetMax = Vector2.zero;
                string item = FirstOutputOfColumn(c);
                var sp = ItemSprite(item);
                for (int k = 0; k < 3; k++)
                {
                    var it = sp != null ? S.Image(rt, "Item", sp, Color.white, false) : S.Image(rt, "Item", S.Cut(4), S.Sub);
                    it.preserveAspect = true;
                    var irt = it.rectTransform;
                    irt.anchorMin = irt.anchorMax = new Vector2(0, 0.5f);
                    irt.pivot = new Vector2(0.5f, 0.5f);
                    irt.sizeDelta = new Vector2(24, 24);
                    b.Items.Add(irt);
                }
                // 律速の前の山 (幅があるときだけ絵で積む。数は上の札にも出す)
                b.Pile = S.Rect(rt, "Pile");
                b.Pile.anchorMin = new Vector2(0, 1);
                b.Pile.anchorMax = new Vector2(1, 1);
                b.Pile.pivot = new Vector2(0.5f, 0);
                b.Pile.offsetMin = new Vector2(0, 4);
                b.Pile.offsetMax = new Vector2(0, 190);
                for (int k = 0; k < 10; k++)
                {
                    int row = k < 4 ? 0 : k < 7 ? 1 : k < 9 ? 2 : 3;
                    int inRow = k < 4 ? k : k < 7 ? k - 4 : k < 9 ? k - 7 : 0;
                    int rowCount = 4 - row;
                    var it = sp != null ? S.Image(b.Pile, "P", sp, Color.white, false) : S.Image(b.Pile, "P", S.Cut(4), S.Sub);
                    it.preserveAspect = true;
                    var irt = it.rectTransform;
                    irt.anchorMin = irt.anchorMax = new Vector2(0.5f, 0);
                    irt.sizeDelta = new Vector2(20, 20);
                    irt.anchoredPosition = new Vector2((inRow - (rowCount - 1) / 2f) * 18, 10 + row * 17);
                }
                b.PileText = L(b.Pile, "Count", "", 22, S.Text, TextAlignmentOptions.Center);
                var prt = b.PileText.rectTransform;
                prt.anchorMin = new Vector2(0, 0);
                prt.anchorMax = new Vector2(1, 0);
                prt.pivot = new Vector2(0.5f, 0);
                prt.offsetMin = new Vector2(-8, 82);
                prt.offsetMax = new Vector2(8, 140);
                b.PileText.textWrappingMode = TextWrappingModes.Normal;
                S.Fit(b.PileText, 14);
                b.Rect = rt;
                _belts.Add(b);
            }

            foreach (var def in _s.Layout.Stages) BuildBlock(def, cols);

            // 律速の札 (律速の列の上)
            _tagRow = S.Rect(_chain, "BottleneckTag");
            _tagRow.sizeDelta = new Vector2(400, 36);
            var chip = S.Image(_tagRow, "Chip", S.Cut(4), S.OrangeFill);
            S.Place(chip.rectTransform, 0, 0, 64, 36);
            var chipEdge = S.Image(chip.transform, "Edge", S.CutRing(4, 2), S.Orange);
            S.Stretch(chipEdge.rectTransform);
            var chipText = L(chip.transform, "Label", "律速", 22, S.Orange, TextAlignmentOptions.Center);
            S.Stretch(chipText.rectTransform);
            _tagText = L(_tagRow, "Gain", "", 22, S.Text);
            S.Place(_tagText.rectTransform, 74, 0, 326, 36);
            S.Fit(_tagText, 14);
        }

        private static float ColAnchor(int c, int cols) => cols <= 1 ? 0.5f : (float)c / (cols - 1);

        private string FirstOutputOfColumn(int c)
        {
            foreach (var def in _s.Layout.Stages)
                if (def.Column == c && def.Output != null) return def.Output;
            return null;
        }

        private void BuildBlock(LineStageDef def, int cols)
        {
            var v = new BlockView { Id = def.Id, Def = def, Compact = def.LaneCount > 1 };
            float a = ColAnchor(def.Column, cols);
            const float laneGap = 12;
            float h = (BlockH - laneGap * (def.LaneCount - 1)) / def.LaneCount;
            float y = BlockTop + def.Lane * (h + laneGap);
            var fill = S.Image(_chain, "Stage-" + def.Id, S.Cut(12), S.PanelFill);
            var rt = fill.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(a, 1);
            rt.pivot = new Vector2(a, 1);
            rt.anchoredPosition = new Vector2(0, -y);
            rt.sizeDelta = new Vector2(BlockW, h);
            v.Root = rt;
            v.Fill = fill;
            v.Edge = S.Image(fill.transform, "Edge", S.CutRing(12, 2), S.Line);
            S.Stretch(v.Edge.rectTransform);

            float headH = v.Compact ? 40 : 48, chipH = v.Compact ? 32 : 38;
            v.Name = L(fill.transform, "Name", def.Name, v.Compact ? 22 : 26, S.Text);
            S.Place(v.Name.rectTransform, 10, 6, 100, headH - 8);
            S.Fit(v.Name, 13);
            v.Count = L(fill.transform, "Count", "", v.Compact ? 18 : 20, S.Sub, TextAlignmentOptions.Right);
            S.Place(v.Count.rectTransform, 98, 8, BlockW - 106, headH - 10);
            S.Fit(v.Count, 12);

            var vp = S.Rect(fill.transform, "Viewport");
            S.Stretch(vp, 10, headH, 10, chipH + 14);
            vp.gameObject.AddComponent<RectMask2D>();
            var hit = vp.gameObject.AddComponent<Image>(); // スクロールを指で掴めるように (見えない)
            hit.color = new Color(0, 0, 0, 0);
            v.Viewport = vp;
            v.Content = S.Rect(vp, "Content");
            v.Content.anchorMin = new Vector2(0, 1);
            v.Content.anchorMax = new Vector2(1, 1);
            v.Content.pivot = new Vector2(0.5f, 1);
            v.Content.offsetMin = v.Content.offsetMax = Vector2.zero;
            v.Scroll = fill.gameObject.AddComponent<ScrollRect>();
            v.Scroll.viewport = vp;
            v.Scroll.content = v.Content;
            v.Scroll.horizontal = false;
            v.Scroll.vertical = true;
            v.Scroll.movementType = ScrollRect.MovementType.Clamped;
            v.Scroll.scrollSensitivity = 30;
            v.Scroll.inertia = true;

            var chipFill = S.Image(fill.transform, "StateChip", S.Cut(6), S.Cell);
            var crt = chipFill.rectTransform;
            crt.anchorMin = new Vector2(0, 0);
            crt.anchorMax = new Vector2(1, 0);
            crt.pivot = new Vector2(0.5f, 0);
            crt.offsetMin = new Vector2(14, 8);
            crt.offsetMax = new Vector2(-14, 8 + chipH);
            v.ChipFill = chipFill;
            v.ChipEdge = S.Image(chipFill.transform, "Edge", S.CutRing(6, 2), S.Line);
            S.Stretch(v.ChipEdge.rectTransform);
            v.Chip = L(chipFill.transform, "Label", "", v.Compact ? 18 : 21, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(v.Chip.rectTransform, 4, 0, 4, 0);
            S.Fit(v.Chip, 12);
            _blocks[def.Id] = v;
        }

        /// <summary>設備の並びか台数の上限が変わったら、タイルを作り直す。</summary>
        private void RebuildTiles(BlockView v, LineStageReport sr)
        {
            foreach (var t in v.Tiles) Destroy(t.Rect.gameObject);
            v.Tiles.Clear();
            if (v.Empty != null) Destroy(v.Empty.gameObject);
            v.Empty = null;
            float tw = v.Compact ? MiniW : TileW, th = v.Compact ? MiniH : TileH;
            int cols = v.Compact ? 2 : 1;
            for (int i = 0; i < sr.Tiers.Count; i++)
            {
                var tile = MakeTile(v.Content, $"Tile-{v.Id}-{i}", v.Def, sr.Tiers[i], v.Compact, LineScreen.UnitPerMin(_s, v.Id, sr.Tiers[i]));
                S.Place(tile.Rect, (i % cols) * (tw + TileGap), (i / cols) * (th + TileGap), tw, th);
                string id = v.Id;
                int idx = i;
                tile.Button.onClick.AddListener(() => OnTile(id, idx));
                v.Tiles.Add(tile);
            }
            int cells = sr.Tiers.Count;
            if (sr.Units < sr.SlotCap)
            {
                // 空き枠は1つだけ見せる (タップで1台買う。いくつ空いているかは見出しの「2/3台」)
                var img = S.Image(v.Content, "Empty-" + v.Id, S.Dashed(), S.EmptyDash);
                img.type = Image.Type.Tiled;
                img.raycastTarget = true;
                S.Place(img.rectTransform, (cells % cols) * (tw + TileGap), (cells / cols) * (th + TileGap), tw, th);
                v.Empty = img.gameObject.AddComponent<Button>();
                v.Empty.transition = Selectable.Transition.None;
                v.Empty.navigation = new Navigation { mode = Navigation.Mode.None };
                string id = v.Id;
                v.Empty.onClick.AddListener(() => OnBuy(id));
                v.EmptyGroup = img.gameObject.AddComponent<CanvasGroup>();
                v.EmptyText = L(img.transform, "Label", "", v.Compact ? 17 : 24, S.Sub, TextAlignmentOptions.Center);
                v.EmptyText.textWrappingMode = TextWrappingModes.Normal;
                S.Stretch(v.EmptyText.rectTransform, 6, 6, 6, 6);
                S.Fit(v.EmptyText, 11);
                cells++;
            }
            int rows = (cells + cols - 1) / cols;
            float contentH = Mathf.Max(0, rows * (th + TileGap) - TileGap);
            v.Content.sizeDelta = new Vector2(0, contentH);
            v.Scroll.enabled = true;
            v.Scroll.vertical = contentH > v.Viewport.rect.height + 1f;
            v.Content.anchoredPosition = Vector2.zero;
        }

        private TileView MakeTile(Transform parent, string name, LineStageDef def, int tier, bool compact, double perMin)
        {
            var look = S.Level(tier);
            var t = new TileView { Tier = tier, Rainbow = look.Rainbow };
            var hit = S.Image(parent, name, S.Cut(10), new Color(0, 0, 0, 0));
            hit.raycastTarget = true;
            t.Rect = hit.rectTransform;
            t.Button = hit.gameObject.AddComponent<Button>();
            t.Button.transition = Selectable.Transition.None;
            t.Button.navigation = new Navigation { mode = Navigation.Mode.None };
            t.Group = hit.gameObject.AddComponent<CanvasGroup>();
            t.Glow = S.Image(hit.transform, "Glow", S.Glow(), new Color(look.Glow.r, look.Glow.g, look.Glow.b, look.GlowAlpha));
            S.Stretch(t.Glow.rectTransform, -14, -14, -14, -14);
            t.Fill = S.Image(hit.transform, "Fill", S.Cut(10), Color.Lerp(look.FillTop, look.FillBottom, 0.45f));
            S.Stretch(t.Fill.rectTransform);
            var shade = S.Image(t.Fill.transform, "Shade", S.VerticalGradient(new Color(1, 1, 1, 0.07f), new Color(0, 0, 0, 0.18f)), Color.white, false);
            S.Stretch(shade.rectTransform, 6, 6, 6, 6);
            t.Ring = S.Image(hit.transform, "Ring", S.CutRing(10, look.Rainbow ? 3 : 2), look.Frame);
            S.Stretch(t.Ring.rectTransform);

            var icon = MachineIcon(hit.transform, def, compact ? 44 : 92);
            if (compact) S.Place(icon, 4, 3, 44, 44);
            else
            {
                icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 1);
                icon.pivot = new Vector2(0.5f, 1);
                icon.anchoredPosition = new Vector2(0, -6);
                icon.sizeDelta = new Vector2(88, 88);
            }

            t.Badge = S.Image(hit.transform, "Badge", S.Cut(4), look.Frame);
            var brt = t.Badge.rectTransform;
            if (compact) { brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0); brt.anchoredPosition = new Vector2(4, 4); brt.sizeDelta = new Vector2(30, 20); }
            else { brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0); brt.anchoredPosition = new Vector2(8, 8); brt.sizeDelta = new Vector2(48, 26); }
            t.BadgeText = L(t.Badge.transform, "Lv", "Lv" + tier, compact ? 14 : 19, look.BadgeText, TextAlignmentOptions.Center);
            S.Stretch(t.BadgeText.rectTransform);
            S.Fit(t.BadgeText, compact ? 10 : 12);

            t.Rate = L(hit.transform, "Rate", Num(perMin) + "<size=62%> /分</size>", compact ? 17 : 24, S.Text, TextAlignmentOptions.Right);
            var rrt = t.Rate.rectTransform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1, 0);
            rrt.anchoredPosition = compact ? new Vector2(-4, 3) : new Vector2(-8, 6);
            rrt.sizeDelta = compact ? new Vector2(MiniW - 38, 22) : new Vector2(84, 30);
            S.Fit(t.Rate, compact ? 10 : 12);

            t.SelBadge = S.Image(hit.transform, "SelBadge", S.Cut(4), S.Teal);
            var srt = t.SelBadge.rectTransform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1, 1);
            srt.anchoredPosition = new Vector2(-6, -6);
            srt.anchoredPosition = compact ? new Vector2(-3, -3) : new Vector2(-6, -6);
            srt.sizeDelta = compact ? new Vector2(20, 22) : new Vector2(28, 30);
            t.SelText = L(t.SelBadge.transform, "N", "1", 20, S.Bg, TextAlignmentOptions.Center);
            S.Stretch(t.SelText.rectTransform);
            t.SelBadge.gameObject.SetActive(false);
            if (LineScreen.IsBatchStage(def)) AddBatchGauge(t, hit.transform, def, tier, compact);
            if (look.Rainbow)
            {
                t.Ring.gameObject.AddComponent<RainbowTint>();
                t.Badge.gameObject.AddComponent<RainbowTint>().Phase = 0.3f;
            }
            return t;
        }

        /// <summary>
        /// まとめて出る工程 (充電: 1回60秒で4個) のタイルに、次の1回までのゲージと残り秒数を出す。
        /// 設備ごとに進み、満ちると4個まとめて出る (流れの計算は均した速さのままで、見せ方だけ)。
        /// </summary>
        private void AddBatchGauge(TileView t, Transform tile, LineStageDef def, int tier, bool compact)
        {
            t.CycleSec = (float)LineScreen.CycleSeconds(_s, def.Id, tier);
            t.Phase = Mathf.Repeat(_rng01 += 0.37f, 1f); // 同じ工程の設備が揃って光らないよう、ずらして始める
            var well = S.Image(tile, "GaugeWell", null, new Color(0, 0, 0, 0.45f));
            var wrt = well.rectTransform;
            wrt.anchorMin = new Vector2(0, 0);
            wrt.anchorMax = new Vector2(1, 0);
            wrt.pivot = new Vector2(0.5f, 0);
            float y = compact ? 26 : 38;
            wrt.offsetMin = new Vector2(compact ? 4 : 8, y);
            wrt.offsetMax = new Vector2(compact ? -4 : -8, y + (compact ? 5 : 8));
            t.Gauge = S.Image(well.transform, "Fill", null, S.Teal);
            var frt = t.Gauge.rectTransform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = new Vector2(0, 1);
            frt.pivot = new Vector2(0, 0.5f);
            frt.offsetMin = frt.offsetMax = Vector2.zero;
            if (compact) return; // 小さいタイルは秒数を出さない (ゲージだけ)
            // 残り秒数は左上の隅 (アイコンは中央なので、隅はほぼ空いている)。何個まとめて出るかは工程名の「(4個ずつ)」
            t.GaugeText = L(tile, "GaugeText", "", 17, S.Teal, TextAlignmentOptions.Left);
            var grt = t.GaugeText.rectTransform;
            grt.anchorMin = grt.anchorMax = grt.pivot = new Vector2(0, 1);
            grt.anchoredPosition = new Vector2(6, -4);
            grt.sizeDelta = new Vector2(56, 22);
            var sh = t.GaugeText.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.8f);
            sh.effectDistance = new Vector2(1, -1);
        }

        private float _rng01;

        /// <summary>充電のゲージを進める (毎フレーム)。材料待ち・置き場が満杯の分だけゆっくり進む。</summary>
        private void AnimateBatchGauges(float dt)
        {
            foreach (var v in _blocks.Values)
            {
                if (!LineScreen.IsBatchStage(v.Def) || v.Tiles.Count == 0) continue;
                float u = (float)LineScreen.Utilization(_s, v.Id);
                foreach (var t in v.Tiles)
                {
                    if (t.Gauge == null || t.CycleSec <= 0 || float.IsInfinity(t.CycleSec)) continue;
                    t.Phase += dt * u / t.CycleSec;
                    bool done = t.Phase >= 1f;
                    if (done) t.Phase -= Mathf.Floor(t.Phase);
                    var frt = t.Gauge.rectTransform;
                    frt.anchorMax = new Vector2(Mathf.Clamp01(t.Phase), 1);
                    // 満ちる直前はオレンジ (もうすぐ4個まとめて出る)
                    t.Gauge.color = t.Phase > 0.9f ? S.Orange : S.Teal;
                    if (t.GaugeText == null) continue;
                    t.GaugeText.text = u < 0.02f ? "<color=#9BB6B4>待ち</color>"
                        : $"{Mathf.CeilToInt((1f - t.Phase) * t.CycleSec / Mathf.Max(0.02f, u))}秒";
                }
            }
        }

        // ---- 右: ステータス ----

        private void BuildStatus()
        {
            var p = S.Panel(_root, "Status");
            var rt = p.rectTransform;
            rt.anchorMin = new Vector2(1, 0);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(1, 1);
            rt.offsetMin = new Vector2(-(SideX + SideW), SideX);
            rt.offsetMax = new Vector2(-SideX, -ColumnTop);
            var t = p.transform;
            const float w = SideW - 40;
            var title = L(t, "Title", "ステータス", 32, S.Teal);
            S.Place(title.rectTransform, 20, 18, 220, 44);

            var effL = L(t, "EffLabel", "ライン効率", 22, S.Teal);
            S.Place(effL.rectTransform, 20, 84, 160, 32);
            _effValue = L(t, "EffValue", "", 52, S.Text, TextAlignmentOptions.Right);
            S.Place(_effValue.rectTransform, 160, 66, w - 140, 56);
            _effFill = Bar(t, "EffBar", 20, 126, w, S.Teal);

            _bnCard = S.Panel(t, "BottleneckCard", S.OrangeFill, S.Orange, 10);
            S.Place(_bnCard.rectTransform, 16, 158, SideW - 32, 270);
            var c = _bnCard.transform;
            _bnChip = S.Image(c, "Chip", S.Cut(4), new Color(0, 0, 0, 0.2f));
            S.Place(_bnChip.rectTransform, 16, 16, 190, 34);
            var chipEdge = S.Image(_bnChip.transform, "Edge", S.CutRing(4, 2), S.Orange);
            S.Stretch(chipEdge.rectTransform);
            _bnTitle = L(_bnChip.transform, "Label", "", 21, S.Orange, TextAlignmentOptions.Center);
            S.Stretch(_bnTitle.rectTransform, 6, 0, 6, 0);
            S.Fit(_bnTitle, 13);
            _bnRate = L(c, "Rate", "", 19, S.Sub, TextAlignmentOptions.Right);
            S.Place(_bnRate.rectTransform, 200, 20, SideW - 32 - 216, 28);
            S.Fit(_bnRate, 12);
            _bnGain = L(c, "Gain", "", 54, S.Teal);
            S.Place(_bnGain.rectTransform, 16, 56, SideW - 64, 60);
            S.Fit(_bnGain, 22);
            _bnText = L(c, "Text", "", 21, S.Sub);
            _bnText.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_bnText.rectTransform, 16, 120, SideW - 64, 62);
            S.Fit(_bnText, 13);
            _bnButton = S.Button(c, "BottleneckAction", "", S.ButtonKind.Normal, 24, OnBottleneckAction, _font);
            S.Place((RectTransform)_bnButton.transform, 16, 194, SideW - 64, 60);

            var cl = L(t, "ComplLabel", "船の完成度", 22, S.Teal);
            S.Place(cl.rectTransform, 20, 456, 160, 32);
            _complValue = L(t, "ComplValue", "", 52, S.Text, TextAlignmentOptions.Right);
            S.Place(_complValue.rectTransform, 160, 438, w - 140, 56);
            _complFill = Bar(t, "ComplBar", 20, 498, w, S.Orange);
            var el = L(t, "EtaLabel", "完成まで", 21, S.Sub);
            S.Place(el.rectTransform, 20, 516, 120, 32);
            _etaValue = L(t, "EtaValue", "", 24, S.Text, TextAlignmentOptions.Right);
            S.Place(_etaValue.rectTransform, 130, 516, w - 110, 32);
            S.Fit(_etaValue, 14);
            _etaAfter = L(t, "EtaAfter", "", 21, S.Teal);
            S.Place(_etaAfter.rectTransform, 20, 554, w, 30);
            S.Fit(_etaAfter, 13);
            BuildEscapeButton(t, w); // 完成したら「脱出する」(Issue #76)
            BuildOxygenBlock(t, w); // 残り酸素 (Issue #80。LineGame.Oxygen.cs)

            // FEVER (まだ無い仕組み。先の惑星で使えるようになる場所だけ見せる)
            var fever = S.Rect(t, "Fever");
            fever.anchorMin = new Vector2(0, 0);
            fever.anchorMax = new Vector2(1, 0);
            fever.pivot = new Vector2(0.5f, 0);
            fever.offsetMin = new Vector2(20, 22);
            fever.offsetMax = new Vector2(-20, 86);
            var fl = L(fever, "Label", "FEVER", 24, new Color(S.Gold.r, S.Gold.g, S.Gold.b, 0.45f));
            S.Place(fl.rectTransform, 0, 0, 120, 34);
            _feverNote = L(fever, "Note", "先の惑星で使える", 18, S.Dim, TextAlignmentOptions.Right);
            S.Place(_feverNote.rectTransform, 110, 4, w - 110, 28);
            S.Fit(_feverNote, 12);
            var fb = S.Image(fever, "Bar", null, S.WaitFill);
            S.Place(fb.rectTransform, 0, 44, w, 8);
        }

        private RectTransform Bar(Transform parent, string name, float x, float y, float w, Color color)
        {
            var back = S.Image(parent, name, null, S.WaitFill);
            S.Place(back.rectTransform, x, y, w, 8);
            var fill = S.Image(back.transform, "Fill", null, color);
            var rt = fill.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = new Vector2(0, 1);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        // ---- 下: ひとこと・凡例 / マージの確認 ----

        private RectTransform ChainBottom(string name, float h, float bottom)
        {
            var rt = S.Rect(_root, name);
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(ChainX, bottom);
            rt.offsetMax = new Vector2(-ChainX, bottom + h);
            return rt;
        }

        private void BuildBottom()
        {
            var rt = ChainBottom("HintBar", BottomH, SideX);
            var p = S.Panel(rt, "Panel", null, null, 10);
            S.Stretch(p.rectTransform);
            _hintBar = rt.gameObject;
            var q = L(rt, "Mark", "？", 30, S.Teal, TextAlignmentOptions.Center);
            S.Place(q.rectTransform, 16, 18, 40, 44);
            _hintText = L(rt, "Hint", "", 24, S.Text);
            _hintText.rectTransform.anchorMin = new Vector2(0, 0);
            _hintText.rectTransform.anchorMax = new Vector2(1, 1);
            _hintText.rectTransform.offsetMin = new Vector2(62, 8);
            _hintText.rectTransform.offsetMax = new Vector2(-560, -8);
            _hintText.textWrappingMode = TextWrappingModes.Normal;
            S.Fit(_hintText, 15);

            // 凡例: レベルの色
            var legend = S.Rect(rt, "Legend");
            legend.anchorMin = legend.anchorMax = legend.pivot = new Vector2(1, 0.5f);
            legend.anchoredPosition = new Vector2(-16, 0);
            legend.sizeDelta = new Vector2(540, 40);
            var ll = L(legend, "Label", "レベルの色", 18, S.Dim, TextAlignmentOptions.Right);
            S.Place(ll.rectTransform, 0, 6, 96, 28);
            string[] names = { "鉄", "青", "紫", "桃", "虹" };
            for (int i = 0; i < 5; i++)
            {
                var look = S.Level(i + 1);
                float x = 108 + i * 86;
                var badge = S.Image(legend, "Lv" + (i + 1), S.Cut(4), look.Frame);
                S.Place(badge.rectTransform, x, 7, 46, 26);
                var bt = L(badge.transform, "T", "Lv" + (i + 1), 17, look.BadgeText, TextAlignmentOptions.Center);
                S.Stretch(bt.rectTransform);
                if (look.Rainbow) badge.gameObject.AddComponent<RainbowTint>();
                var nt = L(legend, "N", names[i], 18, S.Sub);
                S.Place(nt.rectTransform, x + 50, 6, 32, 28);
            }
        }

        private void BuildMergePanel()
        {
            var rt = ChainBottom("MergePanel", MergeH, SideX);
            var p = S.Panel(rt, "Panel", S.PanelFill, S.Orange, 14);
            S.Stretch(p.rectTransform);
            _mergePanel = rt.gameObject;
            var t = rt.transform;
            float[] xs = { 24, 172, 330 };
            for (int i = 0; i < 3; i++)
            {
                var box = S.Rect(t, "Mini" + i);
                S.Place(box, xs[i], 28, i == 2 ? 108 : 96, i == 2 ? 108 : 96);
                _mpNames[i] = L(t, "MiniName" + i, "", 20, S.Text, TextAlignmentOptions.Center);
                S.Place(_mpNames[i].rectTransform, xs[i] - 20, i == 2 ? 142 : 132, (i == 2 ? 108 : 96) + 40, 30);
                S.Fit(_mpNames[i], 12);
            }
            var plus = L(t, "Plus", "+", 40, S.Sub, TextAlignmentOptions.Center);
            S.Place(plus.rectTransform, 124, 52, 44, 48);
            var arrow = L(t, "Arrow", "→", 40, S.Teal, TextAlignmentOptions.Center);
            S.Place(arrow.rectTransform, 274, 52, 52, 48);
            var div = S.Image(t, "Divider", null, S.Line);
            S.Place(div.rectTransform, 462, 24, 2, MergeH - 48);

            var info = S.Rect(t, "Info");
            info.anchorMin = new Vector2(0, 0);
            info.anchorMax = new Vector2(1, 1);
            info.offsetMin = new Vector2(484, 16);
            info.offsetMax = new Vector2(-270, -16);
            _mpStage = L(info, "Stage", "", 42, S.Text);
            Row(_mpStage.rectTransform, 0, 58);
            S.Fit(_mpStage, 20);
            _mpLine = L(info, "Line", "", 30, S.Text);
            Row(_mpLine.rectTransform, 60, 44);
            S.Fit(_mpLine, 16);
            _mpGain = L(info, "Gain", "", 22, S.Teal);
            Row(_mpGain.rectTransform, 112, 36);
            S.Fit(_mpGain, 13);
            _mpNext = _mpGain; // 改善率と次の律速は1行にまとめる

            var merge = S.Button(t, "MergeConfirm", "マージ", S.ButtonKind.Primary, 32, ConfirmMerge, _font);
            _mergeConfirm = merge;
            var mrt = (RectTransform)merge.transform;
            mrt.anchorMin = mrt.anchorMax = mrt.pivot = new Vector2(1, 1);
            mrt.anchoredPosition = new Vector2(-24, -24);
            mrt.sizeDelta = new Vector2(220, 76);
            var cancel = S.Button(t, "MergeCancel", "やめる", S.ButtonKind.Normal, 26, ClearSelection, _font);
            var crt = (RectTransform)cancel.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 0);
            crt.anchoredPosition = new Vector2(-24, 24);
            crt.sizeDelta = new Vector2(220, 60);
            _mergePanel.SetActive(false);
        }

        private static void Row(RectTransform rt, float y, float h)
        {
            rt.anchorMin = new Vector2(0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(0, 1);
            rt.offsetMin = new Vector2(0, -(y + h));
            rt.offsetMax = new Vector2(0, -y);
        }

        // ================= 選ぶ・マージ =================

        private void OnTile(string stage, int idx)
        {
            var tiers = LineShop.Tiers(_s, stage);
            if (idx < 0 || idx >= tiers.Count) return;
            int tier = tiers[idx];
            Sound(Sfx.Click);
            if (_selStage == stage && _sel.Contains(idx))
            {
                _sel.Remove(idx);
                if (_sel.Count == 0) _selStage = null;
            }
            else if (_selStage == stage && _sel.Count == 1 && tiers[_sel[0]] == tier)
            {
                _sel.Add(idx);
            }
            else
            {
                _selStage = stage;
                _sel.Clear();
                _sel.Add(idx);
                int same = 0;
                foreach (int x in tiers) if (x == tier) same++;
                string machine = LineScreen.MachineName(LineScreen.Machine(_s.Layout.Get(stage)));
                Say(same >= 2 ? $"もう1台、同じ Lv{tier} の{machine}をタップ"
                    : $"Lv{tier} の{machine}はこの1台だけ。マージには同じ Lv が2台要る");
            }
            UpdatePreview();
            Refresh();
        }

        private void UpdatePreview()
        {
            _preview = null;
            if (_selStage != null && _sel.Count == 2)
            {
                var tiers = LineShop.Tiers(_s, _selStage);
                if (_sel[0] < tiers.Count) _preview = LineScreen.PreviewMerge(_s, _selStage, tiers[_sel[0]]);
                if (_preview == null) ClearSelectionQuiet();
            }
        }

        private void ClearSelectionQuiet()
        {
            _selStage = null;
            _sel.Clear();
            _preview = null;
        }

        private void ClearSelection()
        {
            ClearSelectionQuiet();
            Refresh();
        }

        private void ConfirmMerge()
        {
            if (_preview == null) return;
            string stage = _preview.Stage;
            int from = _preview.FromTier;
            ClearSelectionQuiet();
            int tier = LineShop.TryMerge(_s, stage, from);
            if (tier > 0)
            {
                Sound(Sfx.Boost);
                Say($"{StageName(stage)}: 2台をマージして Lv{tier} にした");
                Save();
            }
            else Sound(Sfx.Fail);
            Refresh();
        }

        /// <summary>律速のカードのボタン: マージできる2台があれば選ぶ、無ければ買い足す、買えなければスキルツリー。</summary>
        private void OnBottleneckAction()
        {
            string bn = LineAnalysis.Bottleneck(_s);
            switch (_bnAction)
            {
                case "select":
                {
                    int tier = LineScreen.SuggestMergeTier(_s, bn);
                    var tiers = LineShop.Tiers(_s, bn);
                    ClearSelectionQuiet();
                    _selStage = bn;
                    for (int i = 0; i < tiers.Count && _sel.Count < 2; i++) if (tiers[i] == tier) _sel.Add(i);
                    UpdatePreview();
                    Sound(Sfx.Click);
                    if (_blocks.TryGetValue(bn, out var v)) ScrollTo(v, _sel.Count > 0 ? _sel[0] : 0);
                    Refresh();
                    break;
                }
                case "buy": OnBuy(bn); break;
                case "tree": OpenTree(); break;
            }
        }

        private void ScrollTo(BlockView v, int idx)
        {
            if (!v.Scroll.vertical) return;
            float th = (v.Compact ? MiniH : TileH) + TileGap;
            int row = v.Compact ? idx / 2 : idx;
            float max = Mathf.Max(0, v.Content.sizeDelta.y - v.Viewport.rect.height);
            v.Content.anchoredPosition = new Vector2(0, Mathf.Clamp(row * th, 0, max));
        }

        private void OpenTree()
        {
            Sound(Sfx.Click);
            ShowTree();
        }

        // ================= 表示の更新 =================

        /// <summary>画面の数はすべてここ (設定の「数値の表記」: 1.2万 / 12,000。Core の LineNumbers)。</summary>
        private static string Num(double v) => LineNumbers.Format(v);

        private void RefreshChain()
        {
            var r = LineAnalysis.Report(_s);
            _jam = LineScreen.HasJam(r);
            var bnDef = _s.Layout.Get(r.Bottleneck);
            _bnColumn = _jam && bnDef != null ? bnDef.Column : -1;
            if (_selStage != null && _preview == null && _sel.Count == 2) UpdatePreview();

            _hdrCredits.text = Num(_s.Credits) + "<size=58%><color=#9BB6B4> Cr</color></size>";

            // ---- 流れの帯 ----
            foreach (var sr in r.Stages)
            {
                var c = _cells[sr.Id];
                var st = LineScreen.FlowState(r, sr);
                c.Value.text = Num(sr.FlowPerMin) + "<size=48%><color=#9BB6B4> /分</color></size>";
                switch (st)
                {
                    case LineFlowState.Bottleneck:
                        c.Tag.text = "<color=#FF8A3D>律速</color>";
                        c.Fill.color = new Color(0.25f, 0.13f, 0.06f, 0.95f);
                        c.Edge.color = S.Orange;
                        break;
                    case LineFlowState.Slowed:
                        c.Tag.text = "<color=#FF8F84>▼ 減速中</color>";
                        c.Fill.color = S.Cell;
                        c.Edge.color = S.Line;
                        break;
                    case LineFlowState.Waiting:
                        c.Tag.text = $"材料待ち  <color=#5D7A7B>能力 {Num(sr.CapacityPerMin)}</color>";
                        c.Fill.color = S.Cell;
                        c.Edge.color = S.Line;
                        break;
                    default:
                        c.Tag.text = "<color=#46D6C8>稼働中</color>";
                        c.Fill.color = S.Cell;
                        c.Edge.color = S.Line;
                        break;
                }
            }
            bool done = _s.ShipComplete;
            _targetValue.text = $"{Num(Math.Floor(_s.Shipped))}<size=52%><color=#9BB6B4> / {Num(_s.ShipNeed)} 個</color></size>";
            _targetTag.text = done ? "達成" : "";

            // ---- 資源 ----
            foreach (var (item, stock, perSec) in LineScreen.ItemRates(_s))
            {
                if (!_resRows.TryGetValue(item, out var row)) continue;
                row.Stock.text = Num(stock);
                if (perSec > 0.005) row.Rate.text = $"<color=#46D6C8>▲ +{perSec:0.00}/秒</color>";
                else if (perSec < -0.005) row.Rate.text = $"<color=#FF8F84>▼ {perSec:0.00}/秒</color>";
                else row.Rate.text = "<color=#5D7A7B>± 0/秒</color>";
            }

            // ---- 工程の枠 ----
            foreach (var sr in r.Stages)
            {
                var v = _blocks[sr.Id];
                string sig = string.Join(",", sr.Tiers) + "|" + sr.SlotCap + "|" + LineTree.MergeMultiplier(_s) + "|" + LineTree.StageSpeedMultiplier(_s, sr.Id);
                if (sig != v.Signature)
                {
                    v.Signature = sig;
                    if (_selStage == sr.Id) ClearSelectionQuiet();
                    RebuildTiles(v, sr);
                }
                RefreshBlock(v, r, sr);
            }

            // ---- 律速の札・ベルトの山 ----
            var pile = LineScreen.PileBefore(r);
            _tagRow.gameObject.SetActive(_jam && bnDef != null);
            if (_jam && bnDef != null)
            {
                float a = ColAnchor(bnDef.Column, _s.Layout.Columns);
                _tagRow.anchorMin = _tagRow.anchorMax = new Vector2(a, 1);
                _tagRow.pivot = new Vector2(a, 1);
                _tagRow.anchoredPosition = new Vector2(a < 0.5f ? 0 : 0, -(BlockTop - 46));
                var bsr = r.Stages.Find(x => x.IsBottleneck);
                string who = bnDef.LaneCount > 1 ? bnDef.Name + "  " : "";
                string pileText = pile.HasValue && pile.Value.count >= 5 ? $"  <color=#9BB6B4>山積み {Num(pile.Value.count)}個</color>" : "";
                _tagText.text = $"{who}改善率 <color=#46D6C8>+{(bsr.GainIfFixed - 1) * 100:0}%</color>{pileText}";
                _tagText.alignment = a > 0.5f ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
            }
            foreach (var b in _belts)
            {
                bool show = _jam && pile.HasValue && b.Column == _bnColumn - 1 && pile.Value.count >= 5 && b.Rect.rect.width >= 64;
                b.Pile.gameObject.SetActive(show);
                if (show)
                {
                    int n = Mathf.Clamp(Mathf.CeilToInt((float)pile.Value.count / 6f), 1, 10);
                    for (int k = 0; k < b.Pile.childCount; k++)
                    {
                        var ch = b.Pile.GetChild(k);
                        if (ch.name == "P") ch.gameObject.SetActive(k < n);
                    }
                    b.PileText.text = $"<size=75%><color=#9BB6B4>山積み</color></size>\n{Num(pile.Value.count)}";
                }
            }

            RefreshStatus(r, bnDef);
            RefreshBottom();
        }

        private void RefreshBlock(BlockView v, LineReport r, LineStageReport sr)
        {
            var st = LineScreen.FlowState(r, sr);
            v.Count.text = $"{sr.Units}/{sr.SlotCap}台";
            bool bn = st == LineFlowState.Bottleneck;
            v.Fill.color = bn ? new Color(0.16f, 0.10f, 0.07f, 0.9f) : S.PanelFill;
            v.Edge.color = bn ? S.Orange : st == LineFlowState.Waiting ? S.WaitFill : S.Line;
            v.Name.color = bn ? S.Orange : S.Text;

            bool selecting = _selStage != null;
            bool mine = _selStage == sr.Id;
            if (mine)
            {
                v.Chip.text = _sel.Count >= 2 ? "2台を選択中" : "1台を選択中";
                v.Chip.color = S.Bg;
                v.ChipFill.color = S.Teal;
                v.ChipEdge.color = S.Teal;
            }
            else
            {
                switch (st)
                {
                    case LineFlowState.Bottleneck:
                        v.Chip.text = $"律速 {Num(sr.FlowPerMin)}/分"; v.Chip.color = S.Orange; v.ChipFill.color = S.OrangeFill; v.ChipEdge.color = S.Orange; break;
                    case LineFlowState.Slowed:
                        v.Chip.text = "▼ 減速中"; v.Chip.color = S.SlowRed; v.ChipFill.color = S.SlowFill; v.ChipEdge.color = S.SlowRed; break;
                    case LineFlowState.Waiting:
                        v.Chip.text = "材料待ち"; v.Chip.color = S.Sub; v.ChipFill.color = S.WaitFill; v.ChipEdge.color = S.WaitFill; break;
                    default:
                        v.Chip.text = $"稼働中 {Num(sr.FlowPerMin)}/分"; v.Chip.color = S.Teal; v.ChipFill.color = S.Cell; v.ChipEdge.color = S.TealDeep; break;
                }
            }

            int firstTier = mine && _sel.Count > 0 && _sel[0] < sr.Tiers.Count ? sr.Tiers[_sel[0]] : 0;
            for (int i = 0; i < v.Tiles.Count; i++)
            {
                var t = v.Tiles[i];
                int pos = mine ? _sel.IndexOf(i) : -1;
                bool selected = pos >= 0;
                t.SelBadge.gameObject.SetActive(selected);
                if (selected) t.SelText.text = (pos + 1).ToString();
                var look = S.Level(t.Tier);
                if (!t.Rainbow) t.Ring.color = selected ? S.Teal : look.Frame;
                t.Ring.enabled = true;
                // 選んでいる間は、組にできる設備 (同じ工程・同じ Lv) だけ明るく、ほかは暗く
                float alpha = 1f;
                if (selecting)
                {
                    if (_sel.Count >= 2) alpha = selected ? 1f : DimAlpha;
                    else alpha = selected || (mine && t.Tier == firstTier) ? 1f : DimAlpha;
                }
                t.Group.alpha = alpha;
            }
            if (v.Empty != null)
            {
                bool can = sr.CanBuy;
                v.EmptyText.text = $"＋ 空き\n<size=80%>{Num(sr.Price)} Cr</size>";
                v.EmptyText.color = can ? S.Teal : S.Dim;
                v.EmptyGroup.alpha = selecting ? DimAlpha : 1f;
                v.Empty.GetComponent<Image>().color = can ? S.TealDeep : S.EmptyDash;
            }
        }

        private void RefreshStatus(LineReport r, LineStageDef bnDef)
        {
            double eff = LineScreen.Efficiency(r);
            _effValue.text = $"{eff * 100:0}<size=50%>%</size>";
            _effFill.anchorMax = new Vector2((float)eff, 1);

            var bsr = r.Stages.Find(x => x.IsBottleneck);
            string machine = bnDef != null ? LineScreen.MachineName(LineScreen.Machine(bnDef)) : "";
            var cardEdge = _bnCard.transform.Find("Edge").GetComponent<Image>();
            var cardCorner = _bnCard.transform.Find("Corner").GetComponent<Image>();
            var chipEdge = _bnChip.transform.Find("Edge").GetComponent<Image>();
            Color tone = _jam && bsr != null ? S.Orange : S.TealDeep;
            cardEdge.color = cardCorner.color = chipEdge.color = tone;
            _bnTitle.color = _jam && bsr != null ? S.Orange : S.Teal;
            if (_jam && bsr != null)
            {
                _bnCard.color = S.OrangeFill;
                _bnTitle.text = $"律速：{bsr.Name}";
                _bnRate.text = $"{Num(bsr.FlowPerMin)}/分";
                _bnGain.text = $"<size=40%><color=#9BB6B4>改善率 </color></size>+{(bsr.GainIfFixed - 1) * 100:0}<size=50%> %</size>";
                double now = r.LineProductsPerMin;
                if (bsr.CanMerge)
                {
                    int tier = LineScreen.SuggestMergeTier(_s, bsr.Id);
                    var p = LineScreen.PreviewMerge(_s, bsr.Id, tier);
                    _bnText.text = $"{machine}をマージで強化\nライン全体 {Num(now)}→{Num(p?.LineAfter ?? now)}/分";
                    _bnAction = "select";
                    S.SetLabel(_bnButton, $"{machine}を選ぶ");
                    S.SetEnabled(_bnButton, true);
                }
                else if (bsr.HasFreeSlot)
                {
                    _bnText.text = $"{machine}を1台買い足す\nライン全体 {Num(now)}→{Num(LineScreen.LineAfterBuy(_s, bsr.Id))}/分";
                    _bnAction = "buy";
                    S.SetLabel(_bnButton, bsr.CanBuy ? $"買い足す {Num(bsr.Price)} Cr" : $"{Num(bsr.Price)} Cr で買える");
                    S.SetEnabled(_bnButton, bsr.CanBuy);
                }
                else
                {
                    _bnText.text = $"{machine}は満杯で、同じ Lv の組が無い\nスキルツリーで{bsr.Name}を速くする";
                    _bnAction = "tree";
                    S.SetLabel(_bnButton, "スキルツリーを開く");
                    S.SetEnabled(_bnButton, true);
                }
            }
            else
            {
                _bnCard.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.06f);
                _bnTitle.text = "詰まりなし";
                _bnRate.text = "";
                _bnGain.text = "<size=40%><color=#9BB6B4>どの工程も</color></size> ほぼ同じ速さ";
                _bnText.text = "設備を足すかマージして、\nライン全体を上げよう";
                _bnAction = "tree";
                S.SetLabel(_bnButton, "スキルツリーを開く");
                S.SetEnabled(_bnButton, true);
            }

            _complValue.text = $"{Math.Floor(_s.Completion * 100):0}<size=50%>%</size>";
            _complFill.anchorMax = new Vector2((float)_s.Completion, 1);
            _etaValue.text = _s.ShipComplete ? "完成" : LineScreen.EtaText(r.EtaSeconds);
            _etaAfter.text = _preview != null && !_s.ShipComplete ? $"マージ後  {LineScreen.EtaText(_preview.EtaAfterSeconds)}" : "";
            RefreshEscapeButton();
        }

        private void RefreshBottom()
        {
            bool merging = _preview != null;
            _mergePanel.SetActive(merging);
            _hintBar.SetActive(!merging);
            _hintText.text = Time.unscaledTime < _messageUntil ? _message
                : _jam ? "同じ設備・同じ Lv を<color=#46D6C8>2台タップ</color>でマージ。オレンジの<color=#FF8A3D>律速</color>を直すと全体が速くなる"
                : "同じ設備・同じ Lv を<color=#46D6C8>2台タップ</color>でマージ。点線の空き枠をタップで1台買う";
            if (!merging) return;

            var p = _preview;
            var def = _s.Layout.Get(p.Stage);
            string machine = LineScreen.MachineName(LineScreen.Machine(def));
            for (int i = 0; i < 3; i++)
            {
                int tier = i < 2 ? p.FromTier : p.ToTier;
                var box = (RectTransform)_mergePanel.transform.Find("Mini" + i);
                var old = _mpTiles[i];
                if (old == null || old.Tier != tier || old.Rect.parent != box || old.Rect.name != "M-" + p.Stage)
                {
                    if (old != null) Destroy(old.Rect.gameObject);
                    var t = MakeTile(box, "M-" + p.Stage, def, tier, false, 0);
                    t.Button.interactable = false;
                    t.Rect.GetComponent<Image>().raycastTarget = false;
                    t.Rate.gameObject.SetActive(false);
                    t.Rect.localScale = Vector3.one * (i == 2 ? 108f / 148f : 96f / 148f);
                    t.Rect.anchorMin = t.Rect.anchorMax = new Vector2(0, 1);
                    t.Rect.pivot = new Vector2(0, 1);
                    t.Rect.anchoredPosition = Vector2.zero;
                    t.Rect.sizeDelta = new Vector2(TileW, TileW);
                    if (i == 2 && !t.Rainbow) t.Ring.color = S.Teal;
                    _mpTiles[i] = t;
                }
                _mpNames[i].text = $"{machine} <color=#{ColorUtility.ToHtmlStringRGB(S.Level(tier).Frame)}>Lv{tier}</color>";
            }
            _mpStage.text = $"<size=55%><color=#9BB6B4>{def.Name}</color></size>  {Num(p.StageBefore)} <color=#9BB6B4>→</color> <color=#46D6C8>{Num(p.StageAfter)}</color><size=50%><color=#9BB6B4> /分</color></size>";
            _mpLine.text = $"<size=75%><color=#9BB6B4>ライン全体</color></size>  {Num(p.LineBefore)} → <color=#46D6C8>{Num(p.LineAfter)}</color><size=60%><color=#9BB6B4> /分</color></size>";
            string next = _s.Layout.Get(p.NextBottleneck)?.Name ?? p.NextBottleneck;
            _mpNext.text = p.Gain > 0.005
                ? $"改善率 +{p.Gain * 100:0}%   <color=#9BB6B4>次の律速：{next} ({Num(p.NextBottleneckPerMin)}/分)</color>"
                : $"<color=#9BB6B4>ライン全体は変わらない (律速は{next})。枠が1つ空く</color>";
        }

        // ================= 毎フレームの動き =================

        private void AnimateChain()
        {
            AnimateBatchGauges(Mathf.Min(Time.deltaTime, 0.5f)); // 流れの計算と同じ時間で進める
            if (_belts.Count == 0) return;
            float time = Time.unscaledTime;
            foreach (var b in _belts)
            {
                // 律速より後ろのベルトはまばら (1個 / 3.6秒)。ほかは 3個 / 1.4秒
                bool slow = _jam && b.Column >= _bnColumn && _bnColumn >= 0;
                int n = slow ? 1 : 3;
                float period = slow ? 3.6f : 1.4f;
                float w = b.Rect.rect.width;
                for (int k = 0; k < b.Items.Count; k++)
                {
                    var it = b.Items[k];
                    bool on = k < n && w >= 28;
                    if (it.gameObject.activeSelf != on) it.gameObject.SetActive(on);
                    if (!on) continue;
                    // 演出の動き「控えめ」(Issue #60): 流れずに等間隔で止めて置く
                    float f = MotionPrefs.Reduced ? ((float)k + 0.5f) / n : Mathf.Repeat(time / period + (float)k / n, 1f);
                    it.anchoredPosition = new Vector2(Mathf.Lerp(-4, w + 4, f), 0);
                }
            }
        }
    }

    /// <summary>Lv5 以上 (虹) の枠と札: 色をゆっくり巡らせる。</summary>
    public sealed class RainbowTint : MonoBehaviour
    {
        public float Phase;
        private Graphic _g;

        private void Awake() => _g = GetComponent<Graphic>();

        private void Update()
        {
            // 控えめ (Issue #60) では色を巡らせない (その札の色で止める)
            if (_g != null) _g.color = ConsoleSkin.RainbowAt(MotionPrefs.Reduced ? 0f : Time.unscaledTime, Phase);
        }
    }
}

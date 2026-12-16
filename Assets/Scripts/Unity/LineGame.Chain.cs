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
    /// - 上: ヘッダー (y16 h72)。右に所持金・「ラインを広く」・スキル・図鑑・設定
    /// - 左の欄 (資源) は無くした (Issue #85)。置き場の在庫は枠の間のベルトの山で見せる
    /// - 中: 工程チェーン。工程ごとの縦の枠 (y120 h836) に設備のタイル、枠の間にベルト。
    ///   枠の見出しに 工程名・台数・大きな「NN /分」・状態の札、下に「マージできる」の札 (Issue #85)
    /// - 右: ステータス (w300)。ライン効率・律速の改善率と「設備を選ぶ」・船の完成度・アイテム・FEVER (まだ無い)。畳むと幅64の帯
    /// - 下: ひとことと色の凡例 (y976 h80)。2台を選ぶと、ここがマージの確認 (y856 h200) に変わる
    ///
    /// 色は役割で分ける: オレンジ = 律速 (直す場所) と押すボタン、ティール = 情報・選択中、
    /// 淡い赤 = 減速中、灰 = 材料待ち。強い赤 (#FF5D5D) は使わない (警告・削除だけの色)。
    /// 設備の枠と Lv の札はレベル色 (Lv1 鉄 → Lv2 青 → Lv3 紫 → Lv4 桃 → Lv5 以上 虹)。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float HeaderY = 16, HeaderH = 72;
        private const float SideX = 24, SideW = 380, RailW = 64, ColumnTop = 104; // ステータスの欄は押しやすいよう 300 → 380
        // 枠は上 y120 から、下の帯の上 (下から124) まで伸ばす (16:9 で高さ836。16:10 などの縦に長い画面ではもっと高い)
        private const float BlockTop = 120, BlockBottom = 124, TileGap = 10;
        private const float BottomH = 80, MergeH = 200;
        private const float DimAlpha = 0.32f;
        private const string SidesPref = "line.sides.collapsed";

        // 枠とタイルの大きさは、列の数と右の欄を畳んでいるかで決まる (LayoutChain)
        private float BlockW = 200, TileW = 180, TileH = 160, MiniW = 85, MiniH = 96;
        private bool _sidesCollapsed;
        // 左の欄 (資源) は無くした (Issue #85 の追加決定)。チェーンは左端から、右はステータスの欄 (畳むと帯) の手前まで
        private float ChainL => SideX + 8;
        private float ChainR => SideX + (_sidesCollapsed ? RailW : SideW) + 16;
        private RectTransform _statusPanel, _railR, _hintRt, _mergeRt;
        private Button _sidesButton;
        private TextMeshProUGUI _railEff, _railShip;
        private RectTransform _railShipFill;
        private Image _railBnIcon;
        private string _railBnStage;

        private TextMeshProUGUI _hdrCredits;
        private readonly Dictionary<string, BlockView> _blocks = new Dictionary<string, BlockView>();
        private readonly List<BeltView> _belts = new List<BeltView>();
        // _tagRow: 律速の枠の状態の札 (案内で光らせる。LineGame.Tutorial.cs)
        private RectTransform _chain, _chainArea, _tagRow;

        // 惑星の背景を見せるため、パネルは透かす (Issue #122。Tools/design-mock-planets の値)
        private static readonly Color HdrFill = new Color(8 / 255f, 24 / 255f, 32 / 255f, 0.7f);
        private static readonly Color RailFill = new Color(9 / 255f, 26 / 255f, 34 / 255f, 0.7f);
        private static readonly Color LaneFill = new Color(4 / 255f, 12 / 255f, 17 / 255f, 0.42f);
        private static readonly Color ColFill = new Color(9 / 255f, 26 / 255f, 34 / 255f, 0.34f);
        private static readonly Color ColFillSlow = new Color(0.16f, 0.10f, 0.07f, 0.62f);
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
            // 施設ブースト (LineGame.Boost.cs): 右上の札・金の枠・「×3 0:24」
            public Button BoostBtn;
            public Image BoostRing, BoostTag;
            public TextMeshProUGUI BoostTagText;
        }

        private sealed class BlockView
        {
            public string Id;
            public LineStageDef Def;
            public RectTransform Root, Viewport, Content;
            public ScrollRect Scroll;
            public Image Fill, Edge, ChipFill, ChipEdge, PillFill, PillEdge;
            public TextMeshProUGUI Name, Count, Chip, Rate, Pill;
            public readonly List<TileView> Tiles = new List<TileView>();
            public Button Empty;
            public CanvasGroup EmptyGroup;
            public TextMeshProUGUI EmptyText;
            public string Signature = "";
            public bool Compact;
            public GameObject FaultTag; // 障害の札 (LineGame.Events.cs)
            public TextMeshProUGUI FaultText;
            public TextMeshProUGUI Calm; // 「待ちなし」(フルライン。LineGame.Rank.cs)
            public float RateFlashUntil; // マージ・スキルのあと、見出しの速さを水色にしておく (LineGame.Fx.cs)
        }

        private sealed class BeltView
        {
            public int Column;
            public RectTransform Rect;
            public readonly List<RectTransform> Items = new List<RectTransform>();
            public RectTransform Pile;
            public TextMeshProUGUI PileText;
            public TextMeshProUGUI Rate; // ベルトの下の「N/分 ›」(前の工程が送っている数。モック design-mock-chain)
            public float FastUntil; // マージ・購入・スキルのあと、しばらく速く流す (演出。LineGame.Fx.cs)
            public float Phase; // 流れの進み (速さが変わっても品物が飛ばないように、時間ではなく足していく)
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
            var tex = IconLibrary.Background(LineLayouts.PlanetIndex(_s.Planet));
            if (tex != null)
            {
                var raw = S.Rect(_root, "Backdrop").gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                raw.color = Color.white; // 背景はそのままの明るさ (Issue #122)。読みやすさはパネルの透け具合で取る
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

            _sidesCollapsed = PlayerPrefs.GetInt(SidesPref, 0) == 1;
            BuildHeader();
            BuildChain();
            BuildStatus();
            BuildRails();
            BuildBottom();
            BuildMergePanel();
            BuildFxLayer(); // マージ・購入・スキルの演出 (Issue #85。LineGame.Fx.cs)
            LayoutChain();
            BuildTreePanel();
            BuildFrontierPanel(); // 開拓ツリー (Issue #77。LineGame.Frontier.cs)
            BuildAchievementsPanel(); // 実績の一覧 (LineGame.Achievements.cs)
            BuildCompletePanel();
            BuildShopPanel(); // ラウンド (酸素の1分ごと) のショップ (完成の表示より手前。LineGame.Shop.cs)
            BuildCodexPanel(); // 図鑑 (Issue #88。LineGame.Codex.cs)
            BuildUfoLayers(); // 交易UFO (Issue #81。LineGame.Ufo.cs)
            BuildSpecialLayers(); // 特殊イベント (Issue #94〜#117。LineGame.Special.cs)
            BuildBoostLayers(); // 施設ブーストの確認・ミニゲーム (LineGame.Boost.cs)
            BuildProtocolLayers(); // 着陸プロトコルを選ぶ・一覧 (Issue #132。LineGame.Protocol.cs)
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

        /// <summary>
        /// 文字。読む文字は 18 未満の指定を 18 (→ 24) に引き上げる (Issue #196。<see cref="ConsoleSkin.Readable"/>)。
        /// 飾りの小さな印は readable: false で、指定どおり (PixelSize の丸めだけ)。
        /// </summary>
        private TextMeshProUGUI L(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool readable = true)
            => S.Label(parent, name, text, readable ? S.Readable(size) : size, color, align, _font);

        private void BuildHeader()
        {
            var h = S.Panel(_root, "Header", HdrFill);
            TopBand(h.rectTransform, HeaderY, HeaderH, SideX, SideX);
            var t = h.transform;

            var planet = S.Image(t, "PlanetMark", S.Disc(), PlanetColor(_s.Planet));
            S.Place(planet.rectTransform, 24, 14, 44, 44);
            var ring = S.Image(planet.transform, "Ring", S.Glow(), new Color(1, 1, 1, 0.25f));
            S.Stretch(ring.rectTransform, -10, -10, -10, -10);

            // ゲームの名前と区切りは、速さの段位の札 (Issue #129) を置くために外した
            var name = L(t, "PlanetName", LineLayouts.PlanetName(_s.Planet), 34, S.Text);
            S.Place(name.rectTransform, 86, 12, 190, 48); // 右は天気の札 (LineGame.Events.cs)
            S.Fit(name, 20);
            BuildWeatherChip(t); // 天気の札 (Issue #82。LineGame.Events.cs)
            BuildRankChip(t); // 速さの段位 (Issue #129。LineGame.Rank.cs)

            // 左から: 所持金・「ラインを広く」(右の欄を畳む)・図鑑 (Issue #88)・設定・開拓データ (Issue #77) (「やり直す」は無くした。Issue #75)
            // 「スキル」は外した (Issue #193。スキルはショップのカードでだけ買うので、上から選べるように見えて紛らわしい)。
            // 持っているスキルはスキルショップの「持っているスキル」で見る (LineGame.Shop.cs)。外した分だけ右の並びを詰めた (変更前 幅 990)
            var right = S.Rect(t, "Right");
            right.anchorMin = right.anchorMax = new Vector2(1, 0.5f);
            right.pivot = new Vector2(1, 0.5f);
            right.anchoredPosition = new Vector2(-12, 0);
            right.sizeDelta = new Vector2(872, 56);
            _sidesButton = S.Button(right, "ToggleSides", "", S.ButtonKind.Normal, 24, ToggleSides, _font);
            S.Place((RectTransform)_sidesButton.transform, 240, 2, 170, 52);
            BuildCodexButton(right, 418, 140); // 図鑑 n/15 (LineGame.Codex.cs。変更前 x 536)
            var settings = S.Button(right, "OpenSettings", "", S.ButtonKind.Normal, 24, OpenSettings, _font);
            S.Place((RectTransform)settings.transform, 566, 2, 64, 52); // (変更前 x 684)
            var gear = S.Image(settings.transform, "Icon", MaskSprite("hdr-gear", IconGear), S.Text, false);
            S.Place(gear.rectTransform, 16, 10, 32, 32);
            var credits = S.Image(right, "Credits", S.Cut(8), S.Cell);
            S.Place(credits.rectTransform, 0, 0, 232, 56);
            var cedge = S.Image(credits.transform, "Edge", S.CutRing(8, 1), S.Line);
            S.Stretch(cedge.rectTransform);
            _hdrCredits = L(credits.transform, "Value", "", 38, S.Text, TextAlignmentOptions.Right);
            S.Stretch(_hdrCredits.rectTransform, 12, 2, 16, 2);
            S.Fit(_hdrCredits, 22);
            BuildFrontierButton(right, 638, 234); // LineGame.Frontier.cs (変更前 x 756)
            BuildShopChip(right); // 次のショップまで (LineGame.Shop.cs)
        }

        private static Color PlanetColor(int planet) => LineLayouts.PlanetIndex(planet) switch
        {
            0 => S.Hex(0x46D6C8),
            1 => S.Hex(0x9FE0FF),
            2 => S.Hex(0xFF9A5C),
            3 => S.Hex(0xB59BFF),
            _ => S.Hex(0x7FE0A8),
        };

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

        // ---- 工程チェーン ----

        private void BuildChain()
        {
            // _chainArea が枠の並ぶ範囲 (左右は LayoutChain)。_chain はその中いっぱいで、演出の揺れだけ動かす
            _chainArea = S.Rect(_root, "ChainArea");
            _chainArea.anchorMin = new Vector2(0, 0);
            _chainArea.anchorMax = new Vector2(1, 1);
            _chainArea.offsetMin = new Vector2(ChainL, BlockBottom);
            _chainArea.offsetMax = new Vector2(-ChainR, -BlockTop);
            // 枠の並ぶ帯の下敷き (枠より少し広く。揺れない)
            var lane = S.Image(_chainArea, "Lane", S.Cut(16), LaneFill);
            S.Stretch(lane.rectTransform);
            lane.rectTransform.offsetMin = new Vector2(-14, -14);
            lane.rectTransform.offsetMax = new Vector2(14, 14);
            lane.raycastTarget = false;
            _chain = S.Rect(_chainArea, "Chain");
            S.Stretch(_chain);
            int cols = Math.Max(1, _s.Layout.Columns);

            // 枠の間のベルト (枠より先に作って、枠の後ろに置く)
            for (int c = 0; c < cols - 1; c++)
            {
                float a0 = ColAnchor(c, cols), a1 = ColAnchor(c + 1, cols);
                var b = new BeltView { Column = c };
                var rt = S.Rect(_chain, "Belt-" + c);
                rt.anchorMin = new Vector2(a0, 0.5f);
                rt.anchorMax = new Vector2(a1, 0.5f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = new Vector2(0, -16);
                rt.offsetMax = new Vector2(0, 16); // 横は LayoutChain (枠の幅で変わる)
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
                b.Rate = L(rt, "Rate", "", 20, S.Sub, TextAlignmentOptions.Center);
                var rrt = b.Rate.rectTransform;
                rrt.anchorMin = new Vector2(0, 0);
                rrt.anchorMax = new Vector2(1, 0);
                rrt.pivot = new Vector2(0.5f, 1);
                rrt.offsetMin = new Vector2(-6, -34);
                rrt.offsetMax = new Vector2(6, -6);
                b.Rate.raycastTarget = false;
                S.Fit(b.Rate, 13);
                b.Rect = rt;
                _belts.Add(b);
            }

            foreach (var def in _s.Layout.Stages) BuildBlock(def, cols);

        }

        private static float ColAnchor(int c, int cols) => cols <= 1 ? 0.5f : (float)c / (cols - 1);

        /// <summary>親の上から y・高さ h で、左右の余白 left/right の行 (right=true なら右寄せの小さな欄)。</summary>
        private static void TopRow(RectTransform rt, float y, float h, float left, float right, bool rightSide = false)
        {
            rt.anchorMin = new Vector2(rightSide ? 1 : 0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(rightSide ? 1 : 0, 1);
            rt.offsetMin = new Vector2(rightSide ? -left : left, -(y + h));
            rt.offsetMax = new Vector2(-right, -y);
        }

        /// <summary>
        /// 右の欄の幅 (広い / 畳んだ帯) に合わせて、チェーンの範囲・枠とタイルの大きさ・ベルト・下の欄を置き直す。
        /// 枠の幅は「1列ぶんの幅 − 56」を 150〜248 に収める (基準の 1920 幅で計算。横長の画面では間が広がる)。
        /// </summary>
        private void LayoutChain()
        {
            int cols = Math.Max(1, _s.Layout.Columns);
            float chainW = 1920f - ChainL - ChainR;
            BlockW = Mathf.Clamp(chainW / cols - 56, 150, 248);
            TileW = BlockW - 20;
            TileH = Mathf.Clamp(TileW * 0.8f, 132, 172);
            MiniW = (TileW - TileGap) / 2f;
            MiniH = 96;
            _chainArea.offsetMin = new Vector2(ChainL, BlockBottom);
            _chainArea.offsetMax = new Vector2(-ChainR, -BlockTop);
            foreach (var v in _blocks.Values)
            {
                v.Root.sizeDelta = new Vector2(BlockW, v.Root.sizeDelta.y);
                v.Signature = ""; // タイルを作り直す
            }
            foreach (var b in _belts)
            {
                float a0 = ColAnchor(b.Column, cols), a1 = ColAnchor(b.Column + 1, cols);
                b.Rect.offsetMin = new Vector2(BlockW * (1 - a0) - 4, b.Rect.offsetMin.y);
                b.Rect.offsetMax = new Vector2(-BlockW * a1 + 4, b.Rect.offsetMax.y);
            }
            foreach (var rt in new[] { _hintRt, _mergeRt })
            {
                if (rt == null) continue;
                rt.offsetMin = new Vector2(ChainL, rt.offsetMin.y);
                rt.offsetMax = new Vector2(-ChainR, rt.offsetMax.y);
            }
            if (_statusPanel != null) _statusPanel.gameObject.SetActive(!_sidesCollapsed);
            if (_railR != null) _railR.gameObject.SetActive(_sidesCollapsed);
            if (_sidesButton != null) S.SetLabel(_sidesButton, _sidesCollapsed ? "∧ 元に戻す" : "∨ ラインを広く");
        }

        private void ToggleSides() => SetSidesCollapsed(!_sidesCollapsed);

        private void SetSidesCollapsed(bool on)
        {
            Sound(Sfx.Click);
            _sidesCollapsed = on;
            PlayerPrefs.SetInt(SidesPref, on ? 1 : 0);
            ClearSelectionQuiet();
            LayoutChain();
            Refresh();
        }

        /// <summary>畳んだときの左右の帯 (幅64)。タップで元に戻す。</summary>
        private void BuildRails()
        {
            _railR = RailPanel("RailRight", false);
            var bnl = L(_railR, "BnLabel", "律速", 16, S.Orange, TextAlignmentOptions.Center);
            S.Place(bnl.rectTransform, 0, 14, RailW, 22);
            _railBnIcon = S.Image(_railR, "BnIcon", null, Color.white, false);
            _railBnIcon.preserveAspect = true;
            S.Place(_railBnIcon.rectTransform, 10, 38, 44, 44);
            var effl = L(_railR, "EffLabel", "効率", 16, S.Teal, TextAlignmentOptions.Center);
            S.Place(effl.rectTransform, 0, 100, RailW, 22);
            _railEff = L(_railR, "Eff", "", 22, S.Text, TextAlignmentOptions.Center);
            S.Place(_railEff.rectTransform, 0, 122, RailW, 30);
            S.Fit(_railEff, 12);
            var shipl = L(_railR, "ShipLabel", "船", 16, S.Orange, TextAlignmentOptions.Center);
            S.Place(shipl.rectTransform, 0, 172, RailW, 22);
            var back = S.Image(_railR, "ShipBar", null, S.WaitFill);
            S.Place(back.rectTransform, 26, 198, 12, 420);
            var fill = S.Image(back.transform, "Fill", null, S.Orange);
            _railShipFill = fill.rectTransform;
            _railShipFill.anchorMin = Vector2.zero;
            _railShipFill.anchorMax = new Vector2(1, 0);
            _railShipFill.offsetMin = _railShipFill.offsetMax = Vector2.zero;
            _railShip = L(_railR, "Ship", "", 20, S.Text, TextAlignmentOptions.Center);
            S.Place(_railShip.rectTransform, 0, 624, RailW, 28);
            S.Fit(_railShip, 12);
            var fv = L(_railR, "Fever", "FV", 18, new Color(S.Gold.r, S.Gold.g, S.Gold.b, 0.45f), TextAlignmentOptions.Center);
            fv.rectTransform.anchorMin = fv.rectTransform.anchorMax = fv.rectTransform.pivot = new Vector2(0.5f, 0);
            fv.rectTransform.anchoredPosition = new Vector2(0, 18);
            fv.rectTransform.sizeDelta = new Vector2(RailW, 26);
            BuildSpeedRailButton(_railR); // 倍速 (LineGame.Speed.cs)
            BuildAutoMergeRailButton(_railR); // 自動マージの入／切 (LineGame.AutoMerge.cs)
        }

        private RectTransform RailPanel(string name, bool left)
        {
            var p = S.Panel(_root, name, RailFill, null, 10);
            var rt = p.rectTransform;
            rt.anchorMin = new Vector2(left ? 0 : 1, 0);
            rt.anchorMax = new Vector2(left ? 0 : 1, 1);
            rt.pivot = new Vector2(left ? 0 : 1, 1);
            rt.offsetMin = new Vector2(left ? SideX : -(SideX + RailW), SideX);
            rt.offsetMax = new Vector2(left ? SideX + RailW : -SideX, -ColumnTop);
            p.raycastTarget = true;
            var btn = p.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => SetSidesCollapsed(false));
            rt.gameObject.SetActive(false);
            return rt;
        }

        private void RefreshRails(LineReport r, LineStageDef bnDef)
        {
            if (!_sidesCollapsed || _railR == null) return;
            double eff = LineScreen.Efficiency(r);
            _railEff.text = $"{eff * 100:0}<size=60%>%</size>";
            // 完成したら「脱出」(タップで欄を戻すと「脱出する」のボタンがある)
            _railShip.text = LineEscape.CanEscape(_s) ? "<color=#FF8A3D>脱出</color>" : $"{Math.Floor(_s.Completion * 100):0}<size=60%>%</size>";
            _railShipFill.anchorMax = new Vector2(1, (float)_s.Completion);
            string bn = _jam && bnDef != null ? bnDef.Id : null;
            if (bn != _railBnStage)
            {
                _railBnStage = bn;
                var sp = bnDef != null && bn != null ? IconLibrary.Facility(LineScreen.Machine(bnDef)) : null;
                _railBnIcon.sprite = sp;
                _railBnIcon.enabled = sp != null;
            }
        }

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
            // 1列に工程が n 個なら、高さを n 等分 (間に 12)
            const float laneGap = 12;
            int n = Math.Max(1, def.LaneCount);
            var fill = S.Image(_chain, "Stage-" + def.Id, S.Cut(12), ColFill);
            var rt = fill.rectTransform;
            rt.anchorMin = new Vector2(a, (float)(n - 1 - def.Lane) / n);
            rt.anchorMax = new Vector2(a, (float)(n - def.Lane) / n);
            rt.pivot = new Vector2(a, 0.5f);
            rt.anchoredPosition = new Vector2(0, n > 1 ? ((n - 1) / 2f - def.Lane) * laneGap / (n - 1) : 0);
            rt.sizeDelta = new Vector2(BlockW, n > 1 ? -laneGap : 0);
            v.Root = rt;
            v.Fill = fill;
            v.Edge = S.Image(fill.transform, "Edge", S.CutRing(12, 2), S.Line);
            S.Stretch(v.Edge.rectTransform);

            // 見出し: 工程名と台数 / 大きな「NN /分」/ 状態の札。半分の高さの枠は、速さと札を1行に
            float headH = v.Compact ? 82 : 142, pillH = v.Compact ? 30 : 36;
            v.Name = L(fill.transform, "Name", def.Name, v.Compact ? 22 : 26, S.Text);
            TopRow(v.Name.rectTransform, 6, 34, 12, 84);
            S.Fit(v.Name, 13);
            v.Count = L(fill.transform, "Count", "", v.Compact ? 17 : 19, S.Sub, TextAlignmentOptions.Right);
            TopRow(v.Count.rectTransform, 10, 28, 80, 12, true);
            S.Fit(v.Count, 12);
            v.Rate = L(fill.transform, "Rate", "", v.Compact ? 30 : 54, S.Text);
            if (v.Compact) TopRow(v.Rate.rectTransform, 40, 36, 12, 12);
            else TopRow(v.Rate.rectTransform, 38, 58, 12, 12);
            S.Fit(v.Rate, 18);

            var chipFill = S.Image(fill.transform, "StateChip", S.Cut(4), S.Cell);
            var crt = chipFill.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(v.Compact ? 1 : 0, 1);
            crt.anchoredPosition = v.Compact ? new Vector2(-10, -42) : new Vector2(12, -100);
            crt.sizeDelta = new Vector2(v.Compact ? 96 : 150, v.Compact ? 30 : 34);
            v.ChipFill = chipFill;
            v.ChipEdge = S.Image(chipFill.transform, "Edge", S.CutRing(4, 2), S.Line);
            S.Stretch(v.ChipEdge.rectTransform);
            v.Chip = L(chipFill.transform, "Label", "", v.Compact ? 16 : 19, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(v.Chip.rectTransform, 4, 0, 4, 0);
            S.Fit(v.Chip, 11);

            var vp = S.Rect(fill.transform, "Viewport");
            S.Stretch(vp, 10, headH, 10, pillH + 16);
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

            // 下の札: 「マージできる」/「n台を選択中」
            var pill = S.Image(fill.transform, "Pill", S.Cut(6), S.Cell);
            var prt = pill.rectTransform;
            prt.anchorMin = new Vector2(0, 0);
            prt.anchorMax = new Vector2(1, 0);
            prt.pivot = new Vector2(0.5f, 0);
            prt.offsetMin = new Vector2(12, 8);
            prt.offsetMax = new Vector2(-12, 8 + pillH);
            v.PillFill = pill;
            v.PillEdge = S.Image(pill.transform, "Edge", S.CutRing(6, 2), S.Line);
            S.Stretch(v.PillEdge.rectTransform);
            v.Pill = L(pill.transform, "Label", "", v.Compact ? 16 : 20, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(v.Pill.rectTransform, 4, 0, 4, 0);
            if (!v.Compact) S.Fit(v.Pill, 11); // 小さい札は縮めない (縮めると「ー」が欠けた)
            BuildFaultTag(v, pillH); // 障害の札 (Issue #83。LineGame.Events.cs)
            BuildCalmTag(v, pillH); // 「待ちなし」(Issue #129。LineGame.Rank.cs)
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
                int unit = i < sr.UnitValues.Count ? sr.UnitValues[i] : sr.Tiers[i];
                var tile = MakeTile(v.Content, $"Tile-{v.Id}-{i}", v.Def, sr.Tiers[i], v.Compact, LineScreen.UnitPerMin(_s, v.Id, unit), LineUnit.Rarity(unit));
                S.Place(tile.Rect, (i % cols) * (tw + TileGap), (i / cols) * (th + TileGap), tw, th);
                string id = v.Id;
                int idx = i;
                tile.Button.onClick.AddListener(() => OnTile(id, idx));
                AddBoostBits(tile, id, idx, v.Compact); // 施設ブースト (LineGame.Boost.cs)
                v.Tiles.Add(tile);
            }
            int cells = sr.Tiers.Count;
            if (sr.CanStore)
            {
                // 空き枠は1つだけ見せる (タップで Lv1 を直接買う。Lv2 から上はショップ。いくつ空いているかは見出しの「2/3台」)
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
                v.EmptyText = L(img.transform, "Label", "", v.Compact ? 17 : 26, S.Sub, TextAlignmentOptions.Center);
                v.EmptyText.textWrappingMode = TextWrappingModes.NoWrap; // 折り返さずに縮める (Issue #173)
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

        private TileView MakeTile(Transform parent, string name, LineStageDef def, int tier, bool compact, double perMin, int rarity = 0)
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
            if (compact) S.Place(icon, 4, 3, Mathf.Min(56, MiniH - 34), Mathf.Min(56, MiniH - 34));
            else
            {
                icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 1);
                icon.pivot = new Vector2(0.5f, 1);
                icon.anchoredPosition = new Vector2(0, -6);
                float isz = Mathf.Clamp(Mathf.Min(TileW - 48, TileH - 44), 80, 124);
                icon.sizeDelta = new Vector2(isz, isz);
            }

            t.Badge = S.Image(hit.transform, "Badge", S.Cut(4), look.Frame);
            var brt = t.Badge.rectTransform;
            if (compact) { brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0); brt.anchoredPosition = new Vector2(4, 4); brt.sizeDelta = new Vector2(30, 20); }
            else { brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0); brt.anchoredPosition = new Vector2(8, 8); brt.sizeDelta = new Vector2(48, 26); }
            t.BadgeText = L(t.Badge.transform, "Lv", "Lv" + tier, compact ? 14 : 20, look.BadgeText, TextAlignmentOptions.Center);
            S.Stretch(t.BadgeText.rectTransform);
            S.Fit(t.BadgeText, compact ? 10 : 12);

            if (rarity > 0)
            {
                // レア設備 (Issue #88): 金の枠と、左上に金の◆ (◆の数がレア度)
                var gold = S.Image(hit.transform, "RareRing", S.CutRing(10, 2), S.Gold);
                S.Stretch(gold.rectTransform, 3, 3, 3, 3);
                gold.raycastTarget = false;
                var dia = L(hit.transform, "Rare", LineUnit.Diamonds(rarity), compact ? 14 : 20, S.Gold, TextAlignmentOptions.Left);
                var drt = dia.rectTransform;
                drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0, 1);
                drt.anchoredPosition = compact ? new Vector2(4, -2) : new Vector2(8, -6);
                drt.sizeDelta = new Vector2(compact ? 50 : 80, compact ? 18 : 26);
            }

            t.Rate = L(hit.transform, "Rate", Num(perMin) + "<size=62%> /分</size>", compact ? 17 : 26, S.Text, TextAlignmentOptions.Right);
            var rrt = t.Rate.rectTransform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1, 0);
            rrt.anchoredPosition = compact ? new Vector2(-4, 3) : new Vector2(-8, 6);
            rrt.sizeDelta = compact ? new Vector2(MiniW - 38, 22) : new Vector2(Mathf.Max(84, TileW - 70), 32);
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
            rt.offsetMin = new Vector2(ChainL, bottom);
            rt.offsetMax = new Vector2(-ChainR, bottom + h);
            return rt;
        }

        private void BuildBottom()
        {
            var rt = ChainBottom("HintBar", BottomH, SideX);
            _hintRt = rt;
            var p = S.Panel(rt, "Panel", RailFill, null, 10);
            S.Stretch(p.rectTransform);
            _hintBar = rt.gameObject;
            var q = L(rt, "Mark", "？", 30, S.Teal, TextAlignmentOptions.Center);
            S.Place(q.rectTransform, 16, 18, 40, 44);
            _hintText = L(rt, "Hint", "", 24, S.Text);
            _hintText.rectTransform.anchorMin = new Vector2(0, 0);
            _hintText.rectTransform.anchorMax = new Vector2(1, 1);
            _hintText.rectTransform.offsetMin = new Vector2(62, 8);
            _hintText.rectTransform.offsetMax = new Vector2(-776, -8); // 右は施設ブースト・フルライン・プロトコルの札
            _hintText.textWrappingMode = TextWrappingModes.Normal;
            S.Fit(_hintText, 15);

            // 右: フルラインの札 (Issue #129) と、持っているプロトコル (Issue #132)。レベルの色の凡例はここから外した
            BuildFullChip(rt); // LineGame.Rank.cs
            BuildProtocolStrip(rt); // LineGame.Protocol.cs
            BuildBoostChip(rt); // 施設ブースト (LineGame.Boost.cs)
        }

        private void BuildMergePanel()
        {
            var rt = ChainBottom("MergePanel", MergeH, SideX);
            _mergeRt = rt;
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
            if (tier >= LineDefs.MergeMaxTier)
            {
                OnHighTile(stage, idx, tier); // Lv5 から先は1台タップで強化 (Lv30 化)
                return;
            }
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

        /// <summary>Lv5 以上の1台をタップ: 同じ工程のほかの設備を素材にして強化する見込みを出す (もう一度タップでやめる)。</summary>
        private void OnHighTile(string stage, int idx, int tier)
        {
            if (_selStage == stage && _sel.Count == 1 && _sel[0] == idx)
            {
                ClearSelection();
                return;
            }
            ClearSelectionQuiet();
            string machine = LineScreen.MachineName(LineScreen.Machine(_s.Layout.Get(stage)));
            if (tier >= LineDefs.MaxTier)
            {
                Say($"Lv{LineDefs.MaxTier} の{machine}は、これ以上強化できない (最高 Lv)");
                Refresh();
                return;
            }
            int cap = LineFrontier.TierCap(_s);
            if (tier >= cap)
            {
                Say($"いまの最高 Lv は Lv{cap}。開拓ツリーの「職人の上限」で上げられる");
                Refresh();
                return;
            }
            var units = _s.Units.TryGetValue(stage, out var us) ? us : null;
            if (units != null && idx < units.Count && LineUnit.Rarity(units[idx]) > 0 && !LineFrontier.CanUpgradeRare(_s))
            {
                Say("レア設備の強化は、開拓ツリーの「レア設備の強化」を取ると開く");
                Refresh();
                return;
            }
            int cost = LineShop.UpgradeCost(tier);
            if (!LineShop.CanUpgrade(_s, stage, tier))
            {
                int have = LineShop.Count(_s, stage) - 1;
                Say(LineSpecial.MergeBlocked(_s) ? "凍結中は強化もできない"
                    : $"Lv{tier} → Lv{tier + 1} の強化には、同じ工程のほかの設備が {cost} 台要る (素材として消える。あと {Mathf.Max(1, cost - have)} 台)");
                Refresh();
                return;
            }
            _selStage = stage;
            _sel.Add(idx);
            UpdatePreview();
            if (_preview != null)
                Say($"Lv{tier} の{machine}を強化: {LineScreen.MaterialsText(_preview.Materials)} を素材にして Lv{tier + 1} へ");
            Refresh();
        }

        private void UpdatePreview()
        {
            _preview = null;
            if (_selStage != null && _sel.Count == 1)
            {
                var tiers = LineShop.Tiers(_s, _selStage);
                if (_sel[0] < tiers.Count && tiers[_sel[0]] >= LineDefs.MergeMaxTier)
                {
                    _preview = LineScreen.PreviewUpgrade(_s, _selStage, tiers[_sel[0]]);
                    if (_preview == null) ClearSelectionQuiet();
                }
            }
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
            var pv = _preview;
            string stage = pv.Stage;
            int from = pv.FromTier;
            ClearSelectionQuiet();
            string bnBefore = LineAnalysis.Bottleneck(_s);
            string mats = pv.Upgrade ? LineScreen.MaterialsText(pv.Materials) : null;
            int tier = pv.Upgrade ? LineShop.TryUpgrade(_s, stage, from) : LineShop.TryMerge(_s, stage, from);
            if (tier > 0)
            {
                PlaceHandForNow(); // 同上 (LineGame.Board.cs)
                if (_audio != null) _audio.PlayMerge(Mathf.Min(tier, LineDefs.MergeMaxTier));
                Say(pv.Upgrade ? $"{StageName(stage)}: {mats} を素材にして Lv{tier} に強化した" : $"{StageName(stage)}: 2台をマージして Lv{tier} にした");
                Save();
            }
            else Sound(Sfx.Fail);
            Refresh();
            if (tier > 0) PlayMergeFx(stage, tier, pv, bnBefore); // LineGame.Fx.cs
        }

        private void ScrollTo(BlockView v, int idx)
        {
            if (!v.Scroll.vertical) return;
            float th = (v.Compact ? MiniH : TileH) + TileGap;
            int row = v.Compact ? idx / 2 : idx;
            float max = Mathf.Max(0, v.Content.sizeDelta.y - v.Viewport.rect.height);
            v.Content.anchoredPosition = new Vector2(0, Mathf.Clamp(row * th, 0, max));
        }

        /// <summary>持っているスキルを見る (スキルショップの「持っているスキル」から。Issue #193)。ショップの上に重ねる。</summary>
        private void OpenTree()
        {
            Sound(Sfx.Click);
            ShowTree();
            _treePanel.transform.SetAsLastSibling();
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
            if (_selStage != null && _preview == null && _sel.Count >= 1) UpdatePreview();

            _hdrCredits.text = Num(_s.Credits) + "<size=58%><color=#9BB6B4> Cr</color></size>";

            // ---- 工程の枠 ----
            foreach (var sr in r.Stages)
            {
                var v = _blocks[sr.Id];
                string sig = string.Join(",", sr.UnitValues) + "|" + sr.CanStore + "|" + LineBoardOps.HandCount(_s, sr.Id) + "|" + LineItems.SpeedMultiplier(_s) + "|" + LineTree.MergeMultiplier(_s) + "|" + LineTree.StageSpeedMultiplier(_s, sr.Id)
                             + "|" + LineEvents.WeatherMultiplier(_s, sr.Id) + "|" + LineEvents.FaultMultiplier(_s, sr.Id)
                             + "|" + LineScreen.UnitPerMin(_s, sr.Id, 1).ToString("G4"); // フルライン・プロトコルの倍率 (Issue #129 / #132)
                if (sig != v.Signature)
                {
                    v.Signature = sig;
                    if (_selStage == sr.Id) ClearSelectionQuiet();
                    RebuildTiles(v, sr);
                }
                RefreshBlock(v, r, sr);
            }

            // ---- ベルトの山 (律速の手前) ----
            var pile = LineScreen.PileBefore(r);
            _tagRow = _jam && bnDef != null && _blocks.TryGetValue(bnDef.Id, out var bnBlock) ? bnBlock.ChipFill.rectTransform : null;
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
                // ベルトの下の「N/分 ›」: 前の列が 1 工程のときだけ (枝分かれの列は品物が混ざるので出さない)
                LineStageReport from = null;
                int inCol = 0;
                foreach (var sr in r.Stages)
                {
                    var d = _s.Layout.Get(sr.Id);
                    if (d == null || d.Column != b.Column) continue;
                    inCol++;
                    from = sr;
                }
                bool rate = inCol == 1 && from != null && b.Rect.rect.width >= 56;
                b.Rate.gameObject.SetActive(rate);
                if (rate) b.Rate.text = $"{Num(from.FlowPerMin)}<size=80%>/分 ›</size>";
            }

            RefreshStatus(r); // 右のステータス (LineGame.Status.cs)
            RefreshRails(r, bnDef);
            RefreshBottom();
        }

        private void RefreshBlock(BlockView v, LineReport r, LineStageReport sr)
        {
            var st = LineScreen.FlowState(r, sr);
            // 台数の上限は無くなった (#280。変更前: 「n/上限台」)。手持ちに置き待ちがあれば添える
            int inHand = LineBoardOps.HandCount(_s, sr.Id);
            v.Count.text = inHand > 0 ? $"{sr.Units}台 (手持ち{inHand})" : $"{sr.Units}台";
            bool bn = st == LineFlowState.Bottleneck;
            v.Fill.color = bn ? ColFillSlow : ColFill;
            v.Edge.color = bn ? S.Orange : st == LineFlowState.Waiting ? S.WaitFill : S.Line;
            v.Edge.sprite = bn ? S.CutRing(12, 4) : S.CutRing(12, 2); // 律速の工程は太いオレンジの枠
            v.Name.color = bn ? S.Orange : S.Text;

            v.Rate.text = Num(sr.FlowPerMin) + "<size=40%><color=#9BB6B4> /分</color></size>";
            v.Rate.color = Time.unscaledTime < v.RateFlashUntil ? S.Teal : bn ? S.Orange : S.Text;
            bool selecting = _selStage != null;
            bool mine = _selStage == sr.Id;
            switch (st)
            {
                case LineFlowState.Bottleneck:
                    v.Chip.text = sr.GainIfFixed > 1.005 ? $"▼ 律速 <color=#46D6C8>+{(sr.GainIfFixed - 1) * 100:0}%</color>" : "▼ 律速";
                    v.Chip.color = S.Orange; v.ChipFill.color = S.OrangeFill; v.ChipEdge.color = S.Orange; break;
                case LineFlowState.Disconnected:
                    // 設備はあるのに前後の工程につながっていない (配置の問題。速さは 0)。律速の札より先に出す。モックが無いので仮 (Issue #288)。
                    // 赤は警告だけの色。枠の太さは変えず、札だけで見せる
                    v.Chip.text = "未接続"; v.Chip.color = S.SlowRed; v.ChipFill.color = S.WaitFill; v.ChipEdge.color = S.SlowRed; break;
                case LineFlowState.Slowed:
                    // 後ろの置き場が満杯で出せずに待っているだけ (故障や災害ではない)。赤だと悪いことが起きているように見えるので、
                    // 「材料待ち」と対になる「出口待ち」として灰で見せる (Issue #165)
                    v.Chip.text = "出口待ち"; v.Chip.color = S.Sub; v.ChipFill.color = S.WaitFill; v.ChipEdge.color = S.Sub; break;
                case LineFlowState.Waiting:
                    v.Chip.text = "材料待ち"; v.Chip.color = S.Sub; v.ChipFill.color = S.WaitFill; v.ChipEdge.color = S.WaitFill; break;
                default:
                    v.Chip.text = "稼働中"; v.Chip.color = S.Teal; v.ChipFill.color = S.Cell; v.ChipEdge.color = S.TealDeep; break;
            }

            // 下の札: 選んでいる台数 / マージできる組の数
            int pairs = 0;
            for (int i = 0; i < sr.Tiers.Count; )
            {
                int j = i;
                while (j < sr.Tiers.Count && sr.Tiers[j] == sr.Tiers[i]) j++;
                if (sr.Tiers[i] < LineDefs.MergeMaxTier) pairs += (j - i) / 2; // Lv5 から先はマージではなく強化
                i = j;
            }
            bool upgradable = pairs == 0 && !mine && LineShop.HighestUpgradableTier(_s, sr.Id) > 0;
            if (mine)
            {
                v.Pill.text = _preview != null && _preview.Upgrade ? "強化を選択中" : $"{_sel.Count}台を選択中";
                v.Pill.color = S.Bg; v.PillFill.color = S.Teal; v.PillEdge.color = S.Teal;
                v.PillFill.gameObject.SetActive(true);
            }
            else if (pairs > 0)
            {
                v.Pill.text = pairs > 1 ? $"{pairs}組 マージできる" : "マージできる";
                v.Pill.color = S.Teal; v.PillFill.color = S.Cell; v.PillEdge.color = S.TealDeep;
                v.PillFill.gameObject.SetActive(true);
            }
            else if (upgradable)
            {
                v.Pill.text = "強化できる";
                v.Pill.color = S.Teal; v.PillFill.color = S.Cell; v.PillEdge.color = S.TealDeep;
                v.PillFill.gameObject.SetActive(true);
            }
            else v.PillFill.gameObject.SetActive(false);

            // 強化を選んでいるときは、素材として消える設備 (Lv の低い順) を明るくして「素」の札をつける
            var matIdx = new HashSet<int>();
            if (mine && _preview != null && _preview.Upgrade)
            {
                var left = new List<int>(_preview.Materials);
                for (int i = sr.UnitValues.Count - 1; i >= 0 && left.Count > 0; i--)
                    if (!_sel.Contains(i) && left.Remove(sr.UnitValues[i])) matIdx.Add(i);
            }

            int firstTier = mine && _sel.Count > 0 && _sel[0] < sr.Tiers.Count ? sr.Tiers[_sel[0]] : 0;
            for (int i = 0; i < v.Tiles.Count; i++)
            {
                var t = v.Tiles[i];
                int pos = mine ? _sel.IndexOf(i) : -1;
                bool selected = pos >= 0;
                bool material = matIdx.Contains(i);
                t.SelBadge.gameObject.SetActive(selected || material);
                if (selected) t.SelText.text = (pos + 1).ToString();
                else if (material) t.SelText.text = "素";
                var look = S.Level(t.Tier);
                if (!t.Rainbow) t.Ring.color = selected ? S.Teal : look.Frame;
                t.Glow.color = new Color(look.Glow.r, look.Glow.g, look.Glow.b, look.GlowAlpha);
                RefreshBoostTile(t, sr.Id, i, selecting); // 施設ブースト (LineGame.Boost.cs)
                t.Ring.enabled = true;
                // 選んでいる間は、組にできる設備 (同じ工程・同じ Lv) だけ明るく、ほかは暗く
                float alpha = 1f;
                if (selecting)
                {
                    if (_sel.Count >= 2 || matIdx.Count > 0) alpha = selected || material ? 1f : DimAlpha;
                    else alpha = selected || (mine && t.Tier == firstTier) ? 1f : DimAlpha;
                }
                t.Group.alpha = alpha;
            }
            if (v.Empty != null)
            {
                // タップで Lv1 を直接買う (LineShop.TryBuyDirect)。小さい枠 (1列に2段ある工程) は値段だけ (Issue #173)
                string price = Num(LineShop.DirectPrice(_s, sr.Id)) + " Cr";
                bool can = LineShop.CanBuyDirect(_s, sr.Id);
                v.EmptyText.text = v.Compact ? "+ " + price : $"Lv1 を買う\n<size=80%>{price}</size>";
                v.EmptyText.color = can ? S.Teal : S.Dim;
                v.EmptyGroup.alpha = selecting ? DimAlpha : 1f;
                v.Empty.GetComponent<Image>().color = S.EmptyDash;
            }
            RefreshEventTag(v); // 天気の ▼ と障害の「直す」(LineGame.Events.cs)
        }

        private void RefreshBottom()
        {
            bool merging = _preview != null;
            _mergePanel.SetActive(merging);
            _hintBar.SetActive(!merging);
            _hintText.text = Time.unscaledTime < _messageUntil ? _message
                : !MotionPrefs.Hints ? "" // 設定「ヒントの表示: 出さない」(知らせのひとことは出す)
                : _jam ? "同じ設備・同じ Lv を<color=#46D6C8>2台タップ</color>でマージ (Lv5 から先は1台タップで<color=#46D6C8>強化</color>)。オレンジの<color=#FF8A3D>律速</color>を直すと全体が速くなる"
                : "同じ設備・同じ Lv を<color=#46D6C8>2台タップ</color>でマージ。Lv5 から先は1台タップで、同じ工程のほかの設備を素材に<color=#46D6C8>強化</color> (Lv30 まで)";
            if (!merging) return;

            var p = _preview;
            var def = _s.Layout.Get(p.Stage);
            string machine = LineScreen.MachineName(LineScreen.Machine(def));
            S.SetLabel(_mergeConfirm, p.Upgrade ? "強化" : "マージ");
            int matTier = p.Upgrade && p.Materials.Count > 0 ? LineUnit.Tier(p.Materials[0]) : p.FromTier;
            for (int i = 0; i < 3; i++)
            {
                int tier = i == 0 ? p.FromTier : i == 1 ? matTier : p.ToTier;
                var box = (RectTransform)_mergePanel.transform.Find("Mini" + i);
                var old = _mpTiles[i];
                if (old == null || old.Tier != tier || old.Rect.parent != box || old.Rect.name != "M-" + p.Stage)
                {
                    if (old != null) Destroy(old.Rect.gameObject);
                    var t = MakeTile(box, "M-" + p.Stage, def, tier, false, 0);
                    t.Button.interactable = false;
                    t.Rect.GetComponent<Image>().raycastTarget = false;
                    t.Rate.gameObject.SetActive(false);
                    t.Rect.localScale = Vector3.one * (i == 2 ? 108f / TileW : 96f / TileW);
                    t.Rect.anchorMin = t.Rect.anchorMax = new Vector2(0, 1);
                    t.Rect.pivot = new Vector2(0, 1);
                    t.Rect.anchoredPosition = Vector2.zero;
                    t.Rect.sizeDelta = new Vector2(TileW, TileW);
                    if (i == 2 && !t.Rainbow) t.Ring.color = S.Teal;
                    _mpTiles[i] = t;
                }
                _mpNames[i].text = p.Upgrade && i == 1
                    ? $"素材 <color=#{ColorUtility.ToHtmlStringRGB(S.Level(tier).Frame)}>{LineScreen.MaterialsText(p.Materials)}</color>"
                    : $"{machine} <color=#{ColorUtility.ToHtmlStringRGB(S.Level(tier).Frame)}>Lv{tier}</color>";
            }
            _mpStage.text = $"<size=55%><color=#9BB6B4>{def.Name}</color></size>  {Num(p.StageBefore)} <color=#9BB6B4>→</color> <color=#46D6C8>{Num(p.StageAfter)}</color><size=50%><color=#9BB6B4> /分</color></size>";
            _mpLine.text = $"<size=75%><color=#9BB6B4>ライン全体</color></size>  {Num(p.LineBefore)} → <color=#46D6C8>{Num(p.LineAfter)}</color><size=60%><color=#9BB6B4> /分</color></size>";
            string next = _s.Layout.Get(p.NextBottleneck)?.Name ?? p.NextBottleneck;
            _mpNext.text = p.Gain > 0.005
                ? $"改善率 +{p.Gain * 100:0}%   <color=#9BB6B4>次の律速：{next} ({Num(p.NextBottleneckPerMin)}/分)</color>"
                : p.Upgrade ? $"<color=#9BB6B4>ライン全体は変わらない (律速は{next})。枠が {p.Materials.Count} つ空く</color>"
                : $"<color=#9BB6B4>ライン全体は変わらない (律速は{next})。枠が1つ空く</color>";
        }

        // ================= 毎フレームの動き =================

        private void AnimateChain()
        {
            AnimateBatchGauges(Mathf.Min(Time.deltaTime, 0.5f) * GameSpeed); // 流れの計算と同じ時間で進める (倍速なら2倍)
            if (_belts.Count == 0) return;
            float time = Time.unscaledTime;
            foreach (var b in _belts)
            {
                // 律速より後ろのベルトはまばら (1個 / 3.6秒)。ほかは 3個 / 1.4秒
                bool slow = _jam && b.Column >= _bnColumn && _bnColumn >= 0;
                bool fast = time < b.FastUntil; // マージ・購入・スキルのあと (LineGame.Fx.cs)
                int n = slow && !fast ? 1 : 3;
                float period = fast ? 0.7f : slow ? 3.6f : 1.4f;
                b.Phase = Mathf.Repeat(b.Phase + Mathf.Min(Time.unscaledDeltaTime, 0.1f) * GameSpeed / period, 1f); // 倍速なら流れも速く
                float w = b.Rect.rect.width;
                for (int k = 0; k < b.Items.Count; k++)
                {
                    var it = b.Items[k];
                    bool on = k < n && w >= 28;
                    if (it.gameObject.activeSelf != on) it.gameObject.SetActive(on);
                    if (!on) continue;
                    // 演出の動き「控えめ」(Issue #60): 流れずに等間隔で止めて置く
                    float f = MotionPrefs.Reduced ? ((float)k + 0.5f) / n : Mathf.Repeat(b.Phase + (float)k / n, 1f);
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

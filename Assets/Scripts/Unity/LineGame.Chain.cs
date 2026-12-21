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
    /// 工場の画面 (Issue #52・#290、Claude Design のモック Tools/design-mock-chain)。1920x1080 を基準に、6つの区画に分ける:
    ///
    /// - 上: ヘッダー (y16 h72)。右に所持金・「ラインを広く」・スキル・図鑑・設定
    /// - 中の左: 盤 (6×7 から。LineGame.BoardView.cs)。設備はポリオミノの形で置く。置く操作のゴースト・隣接ボーナスの印・つながりの印を重ねる
    /// - 中の右 (幅 520): 工程ごとの帯 (採掘 → 組立の4つ。速さ・状態の札・マージできる札・「Lv1 を買う」) と、その下の手持ち (LineGame.BoardPick.cs)
    /// - 右: ステータス (w380)。ライン効率・律速の改善率と「設備を選ぶ」・船の完成度・アイテム・FEVER (まだ無い)。畳むと幅64の帯
    /// - 下: ひとことと色の凡例 (y976 h80)。設備を選ぶと操作の帯 (置く・回す・手持ちへ・売る) に、2台を選ぶとマージの確認 (y856 h200) に変わる
    ///
    /// 盤の見た目はモックが無いので「仮」(#296 で Design に依頼)。色は役割で分ける: オレンジ = 律速 (直す場所) と押すボタン、ティール = 情報・選択中・置ける場所、
    /// 淡い赤 = 置けない場所・つながっていない設備 (警告)、灰 = 材料待ち。強い赤 (#FF5D5D) は使わない (警告・削除だけの色)。
    /// 設備の枠と Lv の札はレベル色 (Lv1 鉄 → Lv2 青 → Lv3 紫 → Lv4 桃 → Lv5 以上 虹)。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float HeaderY = 16, HeaderH = 72;
        private const float SideX = 24, SideW = 380, RailW = 64, ColumnTop = 104; // ステータスの欄は押しやすいよう 300 → 380
        // 盤と帯の範囲は上 y120 から、下の帯の上 (下から124) まで (16:9 で高さ836。16:10 などの縦に長い画面ではもっと高い)
        private const float BlockTop = 120, BlockBottom = 124;
        private const float BottomH = 80, MergeH = 200, ActionH = 96;
        private const string SidesPref = "line.sides.collapsed";
        // マージの確認パネルの小さい設備の絵 (MakeTile) の大きさ
        private const float TileW = 180, TileH = 160;

        private bool _sidesCollapsed;
        // 左の欄 (資源) は無くした (Issue #85 の追加決定)。盤は左端から、右はステータスの欄 (畳むと帯) の手前まで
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

        // 選んだ設備 (盤の設備の番号。LinePiece.Id)。1台 = 置く・動かす・回す、2台 = マージ (同じ工程・同じ形)。選んだ設備の工程が _selStage
        private string _selStage;
        private readonly List<int> _sel = new List<int>();
        private LineMergePreview _preview;
        // マージの確認が出ているとき、合わせる2台 (強化の確認のときは 0)
        private int _mergeA, _mergeB;
        private bool _jam;

        /// <summary>盤の設備1台の絵と、マージの確認パネルの小さい設備の絵。</summary>
        private sealed class TileView
        {
            public Button Button;
            public RectTransform Rect;
            public CanvasGroup Group;
            public Image Glow, Ring, Fill, Badge, SelBadge;
            public TextMeshProUGUI BadgeText, Rate, SelText;
            public int Tier;
            public bool Rainbow;
            /// <summary>工程の設備の並びの位置 (施設ブーストの番号。LineFacilityBoost.PieceIdAt)。盤の設備の絵だけ。</summary>
            public int Index;
            // 施設ブースト (LineGame.Boost.cs): 右上の札・金の枠・「×3 0:24」
            public Button BoostBtn;
            public Image BoostRing, BoostTag;
            public TextMeshProUGUI BoostTagText;
        }

        /// <summary>工程ごとの帯 (右の列)。Tiles は盤の設備の絵で、工程の設備の並びと同じ順 (演出・施設ブーストが位置で指す)。</summary>
        private sealed class BlockView
        {
            public string Id;
            public LineStageDef Def;
            public RectTransform Root;
            public Image Fill, Edge, ChipFill, ChipEdge, PillFill, PillEdge;
            public TextMeshProUGUI Name, Count, Chip, Rate, Pill;
            public Button Buy;
            public readonly List<TileView> Tiles = new List<TileView>();
            public GameObject FaultTag; // 障害の札 (LineGame.Events.cs)
            public TextMeshProUGUI FaultText;
            public GameObject BmTag; // 闇市の札 (LineGame.SpecialFx.Blackmarket.cs。Issue #271)
            public TextMeshProUGUI BmText;
            public Image BmEdge;
            public TextMeshProUGUI Calm; // 「待ちなし」(フルライン。LineGame.Rank.cs)
            public float RateFlashUntil; // マージ・スキルのあと、見出しの速さを水色にしておく (LineGame.Fx.cs)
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
            BuildActionBar(); // 設備を選んだときの操作の帯 (LineGame.BoardPick.cs)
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

        // ---- 盤と工程の帯 ----

        // 右の列 (工程の帯 + 手持ち) の幅と、手持ちの高さ
        private const float BandW = 520, HandH = 196;

        private void BuildChain()
        {
            // _chainArea が盤と帯の並ぶ範囲 (左右は LayoutChain)。_chain はその中いっぱいで、演出の揺れだけ動かす
            _chainArea = S.Rect(_root, "ChainArea");
            _chainArea.anchorMin = new Vector2(0, 0);
            _chainArea.anchorMax = new Vector2(1, 1);
            _chainArea.offsetMin = new Vector2(ChainL, BlockBottom);
            _chainArea.offsetMax = new Vector2(-ChainR, -BlockTop);
            // 盤と帯の下敷き (少し広く。揺れない)
            var lane = S.Image(_chainArea, "Lane", S.Cut(16), LaneFill);
            S.Stretch(lane.rectTransform);
            lane.rectTransform.offsetMin = new Vector2(-14, -14);
            lane.rectTransform.offsetMax = new Vector2(14, 14);
            lane.raycastTarget = false;
            _chain = S.Rect(_chainArea, "Chain");
            S.Stretch(_chain);

            BuildBoard(); // 盤 (LineGame.BoardView.cs)
            BuildShipPanel(_chain); // 盤の右の出荷パネル (LineGame.BoardExtras.cs)

            // 右の列: 上に工程の帯 (採掘 → 組立)、下に手持ち
            var col = S.Rect(_chain, "Bands");
            col.anchorMin = new Vector2(1, 0);
            col.anchorMax = new Vector2(1, 1);
            col.pivot = new Vector2(1, 0.5f);
            col.anchoredPosition = Vector2.zero;
            col.sizeDelta = new Vector2(BandW, 0);
            var area = S.Rect(col, "Stages");
            S.Stretch(area);
            area.offsetMin = new Vector2(0, HandH + 12);
            int n = _s.Layout.Stages.Count, i = 0;
            foreach (var def in _s.Layout.Stages) BuildBlock(area, def, i++, n);
            BuildHand(col); // 手持ち (LineGame.BoardPick.cs)
        }

        /// <summary>
        /// 右の欄の幅 (広い / 畳んだ帯) に合わせて、盤と帯の範囲・下の欄を置き直す。
        /// 盤のマスの大きさは範囲から決まる (LineGame.BoardView.cs の LayoutBoard)。
        /// </summary>
        private void LayoutChain()
        {
            _chainArea.offsetMin = new Vector2(ChainL, BlockBottom);
            _chainArea.offsetMax = new Vector2(-ChainR, -BlockTop);
            foreach (var rt in new[] { _hintRt, _mergeRt, _actionRt })
            {
                if (rt == null) continue;
                rt.offsetMin = new Vector2(ChainL, rt.offsetMin.y);
                rt.offsetMax = new Vector2(-ChainR, rt.offsetMax.y);
            }
            if (_statusPanel != null) _statusPanel.gameObject.SetActive(!_sidesCollapsed);
            if (_railR != null) _railR.gameObject.SetActive(_sidesCollapsed);
            if (_sidesButton != null) S.SetLabel(_sidesButton, _sidesCollapsed ? "∧ 元に戻す" : "∨ ラインを広く");
            _boardSig = ""; // 盤を描き直す
        }

        /// <summary>
        /// 工程ごとの帯 (右の列。Issue #290 で、工程ごとの縦の枠から変えた)。見出しに 工程名・台数・「NN /分」・状態の札、下に「マージできる」の札と「Lv1 を買う」。
        /// 設備そのものは盤に置く (帯には並べない)。モックが無いので帯の作りは仮。
        /// </summary>
        private void BuildBlock(Transform parent, LineStageDef def, int index, int count)
        {
            var v = new BlockView { Id = def.Id, Def = def };
            const float gap = 12, pillH = 40;
            var fill = S.Image(parent, "Stage-" + def.Id, S.Cut(12), ColFill);
            var rt = fill.rectTransform;
            rt.anchorMin = new Vector2(0, (float)(count - 1 - index) / count);
            rt.anchorMax = new Vector2(1, (float)(count - index) / count);
            rt.offsetMin = new Vector2(0, gap / 2);
            rt.offsetMax = new Vector2(0, -gap / 2);
            v.Root = rt;
            v.Fill = fill;
            v.Edge = S.Image(fill.transform, "Edge", S.CutRing(12, 2), S.Line);
            S.Stretch(v.Edge.rectTransform);

            v.Name = L(fill.transform, "Name", def.Name, 26, S.Text);
            TopRow(v.Name.rectTransform, 6, 34, 12, 160);
            S.Fit(v.Name, 13);
            v.Count = L(fill.transform, "Count", "", 22, S.Sub, TextAlignmentOptions.Right);
            TopRow(v.Count.rectTransform, 8, 30, 150, 12, true);
            S.Fit(v.Count, 12);
            v.Rate = L(fill.transform, "Rate", "", 36, S.Text);
            TopRow(v.Rate.rectTransform, 40, 46, 12, 176);
            S.Fit(v.Rate, 18);

            var chipFill = S.Image(fill.transform, "StateChip", S.Cut(4), S.Cell);
            var crt = chipFill.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 1);
            crt.anchoredPosition = new Vector2(-12, -46);
            crt.sizeDelta = new Vector2(150, 34);
            v.ChipFill = chipFill;
            v.ChipEdge = S.Image(chipFill.transform, "Edge", S.CutRing(4, 2), S.Line);
            S.Stretch(v.ChipEdge.rectTransform);
            v.Chip = L(chipFill.transform, "Label", "", 19, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(v.Chip.rectTransform, 4, 0, 4, 0);
            S.Fit(v.Chip, 11);

            // 下の札 (左半分): 「マージできる」/「n台を選択中」
            var pill = S.Image(fill.transform, "Pill", S.Cut(6), S.Cell);
            var prt = pill.rectTransform;
            prt.anchorMin = new Vector2(0, 0);
            prt.anchorMax = new Vector2(0.5f, 0);
            prt.pivot = new Vector2(0, 0);
            prt.offsetMin = new Vector2(12, 8);
            prt.offsetMax = new Vector2(-4, 8 + pillH);
            v.PillFill = pill;
            v.PillEdge = S.Image(pill.transform, "Edge", S.CutRing(6, 2), S.Line);
            S.Stretch(v.PillEdge.rectTransform);
            v.Pill = L(pill.transform, "Label", "", 20, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(v.Pill.rectTransform, 4, 0, 4, 0);
            S.Fit(v.Pill, 11);

            // 下の右半分: Lv1 を直接買う (LineShop.TryBuyDirect。買うと手持ちに入る。Lv2 から上はショップ)
            string id = def.Id;
            v.Buy = S.Button(fill.transform, "Buy-" + id, "", S.ButtonKind.Chip, 22, () => OnBuy(id), _font);
            var brt = (RectTransform)v.Buy.transform;
            brt.anchorMin = new Vector2(0.5f, 0);
            brt.anchorMax = new Vector2(1, 0);
            brt.pivot = new Vector2(0.5f, 0);
            brt.offsetMin = new Vector2(4, 8);
            brt.offsetMax = new Vector2(-12, 8 + pillH);

            BuildFaultTag(v, pillH); // 障害の札 (Issue #83。LineGame.Events.cs)
            BuildBlackTag(v); // 闇市の札 (Issue #271。LineGame.SpecialFx.Blackmarket.cs)
            BuildCalmTag(v, pillH); // 「待ちなし」(Issue #129。LineGame.Rank.cs)
            _blocks[def.Id] = v;
        }

        /// <summary>マージの確認パネルの小さい設備の絵 (盤の設備の絵は LineGame.BoardView.cs)。</summary>
        private TileView MakeTile(Transform parent, string name, LineStageDef def, int tier, double perMin, int rarity = 0)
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

            var icon = MachineIcon(hit.transform, def, 92);
            icon.anchorMin = icon.anchorMax = new Vector2(0.5f, 1);
            icon.pivot = new Vector2(0.5f, 1);
            icon.anchoredPosition = new Vector2(0, -6);
            float isz = Mathf.Clamp(Mathf.Min(TileW - 48, TileH - 44), 80, 124);
            icon.sizeDelta = new Vector2(isz, isz);

            t.Badge = S.Image(hit.transform, "Badge", S.Cut(4), look.Frame);
            var brt = t.Badge.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0, 0);
            brt.anchoredPosition = new Vector2(8, 8);
            brt.sizeDelta = new Vector2(48, 26);
            t.BadgeText = L(t.Badge.transform, "Lv", "Lv" + tier, 20, look.BadgeText, TextAlignmentOptions.Center);
            S.Stretch(t.BadgeText.rectTransform);
            S.Fit(t.BadgeText, 12);

            if (rarity > 0)
            {
                // レア設備 (Issue #88): 金の枠と、左上に金の◆ (◆の数がレア度)
                var gold = S.Image(hit.transform, "RareRing", S.CutRing(10, 2), S.Gold);
                S.Stretch(gold.rectTransform, 3, 3, 3, 3);
                gold.raycastTarget = false;
                var dia = L(hit.transform, "Rare", LineUnit.Diamonds(rarity), 20, S.Gold, TextAlignmentOptions.Left);
                var drt = dia.rectTransform;
                drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0, 1);
                drt.anchoredPosition = new Vector2(8, -6);
                drt.sizeDelta = new Vector2(80, 26);
            }

            t.Rate = L(hit.transform, "Rate", Num(perMin) + "<size=62%> /分</size>", 26, S.Text, TextAlignmentOptions.Right);
            var rrt = t.Rate.rectTransform;
            rrt.anchorMin = rrt.anchorMax = rrt.pivot = new Vector2(1, 0);
            rrt.anchoredPosition = new Vector2(-8, 6);
            rrt.sizeDelta = new Vector2(Mathf.Max(84, TileW - 70), 32);
            S.Fit(t.Rate, 12);
            if (look.Rainbow)
            {
                t.Ring.gameObject.AddComponent<RainbowTint>();
                t.Badge.gameObject.AddComponent<RainbowTint>().Phase = 0.3f;
            }
            return t;
        }

        // ================= 表示の更新 =================

        private void RefreshChain()
        {
            var r = LineAnalysis.Report(_s);
            _jam = LineScreen.HasJam(r);
            var bnDef = _s.Layout.Get(r.Bottleneck);
            if (_preview != null) RefreshPreview(); // 盤が変わったら確認の見込みを取り直す (取り直せなければ閉じる)

            _hdrCredits.text = Num(_s.Credits) + "<size=58%><color=#9BB6B4> Cr</color></size>";

            RefreshShipPanel(r.ShippedPerMin);
            RefreshBoard(); // 盤の絵・ゴースト (LineGame.BoardView.cs。工程の設備の絵 Tiles もここで作る)
            foreach (var sr in r.Stages) RefreshBlock(_blocks[sr.Id], r, sr);
            _tagRow = _jam && bnDef != null && _blocks.TryGetValue(bnDef.Id, out var bnBlock) ? bnBlock.ChipFill.rectTransform : null;

            RefreshHand(); // 手持ち (LineGame.BoardPick.cs)
            RefreshStatus(r); // 右のステータス (LineGame.Status.cs)
            RefreshRails(r, bnDef);
            RefreshBottom();
        }

        private void RefreshBlock(BlockView v, LineReport r, LineStageReport sr)
        {
            var st = LineScreen.FlowState(r, sr);
            // 台数の上限は無くなった (#280。変更前: 「n/上限台」)。手持ちの置き待ちは手持ちの欄で見せる
            v.Count.text = $"{sr.Units}台";
            bool bn = st == LineFlowState.Bottleneck;
            v.Fill.color = bn ? ColFillSlow : ColFill;
            v.Edge.color = bn ? S.Orange : st == LineFlowState.Waiting ? S.WaitFill : S.Line;
            v.Edge.sprite = bn ? S.CutRing(12, 4) : S.CutRing(12, 2); // 律速の工程は太いオレンジの枠
            v.Name.color = bn ? S.Orange : S.Text;

            v.Rate.text = Num(sr.FlowPerMin) + "<size=40%><color=#9BB6B4> /分</color></size>";
            v.Rate.color = Time.unscaledTime < v.RateFlashUntil ? S.Teal : bn ? S.Orange : S.Text;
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

            // 下の札: 選んでいる台数 / マージできる組の数 (同じ形・同じ種類の2台。Lv5 から先はマージではなく強化)
            int pairs = MergePairCount(v.Def.Kind);
            bool mine = _selStage == sr.Id && _sel.Count > 0;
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

            // 施設ブーストの札 (盤の設備の絵に付く。LineGame.Boost.cs)
            bool selecting = _pickKind != PickKind.None || _preview != null;
            foreach (var t in v.Tiles) RefreshBoostTile(t, sr.Id, t.Index, selecting);

            RefreshEventTag(v); // 天気の ▼ と障害の「直す」(LineGame.Events.cs)

            // 「Lv1 を買う」: 買うと手持ちに入る。障害の札が下の帯を使っているあいだは隠す
            S.SetLabel(v.Buy, "＋ Lv1  " + Num(LineShop.DirectPrice(_s, sr.Id)) + " Cr");
            S.SetEnabled(v.Buy, LineShop.CanBuyDirect(_s, sr.Id));
            bool fault = v.FaultTag != null && v.FaultTag.activeSelf;
            if (v.Buy.gameObject.activeSelf == fault) v.Buy.gameObject.SetActive(!fault);
        }

        // ================= 毎フレームの動き =================

        private void AnimateChain() => AnimateBoard(); // つながりの印・マウスの追従・キー (LineGame.BoardView.cs)

        /// <summary>親の上から y・高さ h で、左右の余白 left/right の行 (right=true なら右寄せの小さな欄)。</summary>
        private static void TopRow(RectTransform rt, float y, float h, float left, float right, bool rightSide = false)
        {
            rt.anchorMin = new Vector2(rightSide ? 1 : 0, 1);
            rt.anchorMax = new Vector2(1, 1);
            rt.pivot = new Vector2(rightSide ? 1 : 0, 1);
            rt.offsetMin = new Vector2(rightSide ? -left : left, -(y + h));
            rt.offsetMax = new Vector2(-right, -y);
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
            BuildConvoyTag(rt); // 商船団の前兆の札 (Issue #266)
            BuildCommonOmenTag(rt); // 共通の前兆の札 (右端。LineGame.SpecialFx.Omen.cs。Issue #384 の3)
            BuildPlanetSongTag(rt); // 惑星の歌の前兆の札 (右端。LineGame.SpecialFx.PlanetSong.cs。Issue #358)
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

        // ================= スキルを見る =================

        /// <summary>持っているスキルを見る (スキルショップの「持っているスキル」から。Issue #193)。ショップの上に重ねる。</summary>
        private void OpenTree()
        {
            Sound(Sfx.Click);
            ShowTree();
            _treePanel.transform.SetAsLastSibling();
        }

        // ================= 下の欄 =================

        /// <summary>画面の数はすべてここ (設定の「数値の表記」: 1.2万 / 12,000。Core の LineNumbers)。</summary>
        private static string Num(double v) => LineNumbers.Format(v);

        private void RefreshBottom()
        {
            bool merging = _preview != null;
            bool acting = !merging && _pickKind != PickKind.None; // 設備を選んでいる = 操作の帯 (置く・回す・手持ちへ・売る)
            _mergePanel.SetActive(merging);
            _actionRt.gameObject.SetActive(acting);
            _hintBar.SetActive(!merging && !acting);
            if (acting) RefreshAction();
            string broken = LineAdjacency.FirstBreak(_s);
            _hintText.text = Time.unscaledTime < _messageUntil ? _message
                : _tuHint != null ? _tuHint // 交易UFOのひとこと (前兆・来た・去る前。LineGame.Ufo.Fx.cs。Issue #268)
                : !MotionPrefs.Hints ? "" // 設定「ヒントの表示: 出さない」(知らせのひとことは出す)
                : PlanetSongHintText() != null ? PlanetSongHintText() // 惑星の歌の前兆〜終わり (Issue #358)
                : ConvoyHintText() != null ? ConvoyHintText() // 商船団の前兆 (Issue #266)
                : CommonOmenHintText() != null ? CommonOmenHintText() // 共通の前兆 (オーロラ・時空のゆがみ・地震・凍結。Issue #384 の3)
                : broken != null ? $"<color=#FF8F84>！ 「{StageName(broken)}」が前の工程につながっていない</color>。工程どうしを盤で<color=#46D6C8>隣り合わせ</color>に置くと動く"
                : _jam ? "設備をタップして選び、置きたい場所をタップ。<color=#46D6C8>同じ形・同じ種類の2台</color>でマージ。オレンジの<color=#FF8A3D>律速</color>を直すと全体が速くなる"
                : "設備をタップして選び、置きたい場所をタップ (回す: ボタン・R・ホイール)。同じ工程どうしが接すると <color=#46D6C8>+10%</color> (最大 +30%)。同じ形・同じ種類の2台でマージ";
            if (!merging) return;

            var p = _preview;
            var def = _s.Layout.Get(p.Stage);
            string machine = LineScreen.MachineName(LineScreen.Machine(def));
            S.SetLabel(_mergeConfirm, p.Upgrade ? "強化" : "マージ");
            int matTier = p.Upgrade ? (p.Materials.Count > 0 ? LineUnit.Tier(p.Materials[0]) : p.FromTier) : _mergeLoTier > 0 ? _mergeLoTier : p.FromTier;
            for (int i = 0; i < 3; i++)
            {
                int tier = i == 0 ? p.FromTier : i == 1 ? matTier : p.ToTier;
                var box = (RectTransform)_mergePanel.transform.Find("Mini" + i);
                var old = _mpTiles[i];
                if (old == null || old.Tier != tier || old.Rect.parent != box || old.Rect.name != "M-" + p.Stage)
                {
                    if (old != null) Destroy(old.Rect.gameObject);
                    var t = MakeTile(box, "M-" + p.Stage, def, tier, 0);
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
                : p.Upgrade ? $"<color=#9BB6B4>ライン全体は変わらない (律速は{next})。盤のマスが空く ({p.Materials.Count}台分)</color>"
                : $"<color=#9BB6B4>ライン全体は変わらない (律速は{next})。盤のマスが空く</color>";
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

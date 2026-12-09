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
    /// メイン画面 (横向きワンスクリーン) の実装。
    /// 左 = 資源・売却、中央 = 工場グリッド + 設備パレット、右 = ステータス・出荷・脱出。
    /// UI はコードで組み立てる (シーンに Canvas を置き、このコンポーネントを付けるだけで動く)。
    ///
    /// 見た目: 設備・資源・鉱脈はアイコン (Resources/Icons) で描き、背面に惑星の背景を敷く。
    /// アイコンや背景が読み込めないときは、そのマスだけ従来の色ボックス + 文字表示に戻る (IconLibrary 参照)。
    ///
    /// TODO (Editor 側作業):
    /// - 日本語表示には TMP フォントアセット (Noto Sans JP 等) を fontAsset に割り当てること。
    ///   割り当てが無ければ Resources/Fonts/MPLUSRounded1c-Regular.ttf から実行時に作る (GameUI.Font.cs)
    /// - UI の記号は Glyph (！ ≫ ↑ ★) と ◆ ← → ＋ だけを使う。どれも JIS X 0208 の文字なので
    ///   日本語フォントのアセットに入る (⚠ ⚡ ✨ ⬆ のような絵文字系の記号は豆腐になるので使わない)。
    ///   例外はアップグレード行の「—」(U+2014)。JIS の文字一覧によっては U+2015 になっているので、
    ///   フォントアセットの文字一覧に U+2014 が入っているか確認すること
    /// - 演出 (タップのポップアップ、ラインの流れ) は別コンポーネントで足す
    ///
    /// PC (Steam) 向けのキー・マウス操作は GameUI.PcInput.cs にある (同じクラスの続き)。
    /// 起動直後はタイトル画面 (GameUI.Title.cs)。本編の画面一式は _gameRoot の下にあり、スロットを始めたときに出す。
    /// GameBootstrap はインスペクターで繋がなくても Awake で自分で探す (見つからなければ画面にエラーを出す)。
    /// </summary>
    public sealed partial class GameUI : MonoBehaviour
    {
        [SerializeField] private GameBootstrap bootstrap;
        [SerializeField] private TMP_FontAsset fontAsset;
        [Tooltip("外すとアイコン・背景を使わない従来表示になる (フォールバックの確認用)")]
        [SerializeField] private bool useIcons = true;

        private GameState State => bootstrap != null ? bootstrap.State : null;

        // 配色: 画面モック (Tools/screen-mockup) の値に寄せた (UiSkin の色)
        private static readonly Color BgColor = new Color(0.10f, 0.14f, 0.19f);
        private static readonly Color PanelColor = UiSkin.PanelFill; // rgba(8,22,36) (変更前 0.11,0.15,0.20)
        private static readonly Color CellColor = new Color(0.20f, 0.28f, 0.36f);
        private static readonly Color VeinColor = new Color(0.55f, 0.42f, 0.25f);
        private static readonly Color AccentTeal = new Color(0.25f, 0.65f, 0.63f);
        private static readonly Color AccentOrange = new Color(0.88f, 0.54f, 0.30f);
        // 稼働率の色分け (緑=順調 / 黄=一部不足 / 赤=停止気味)
        private static readonly Color UtilGood = new Color(0.30f, 0.62f, 0.38f);
        private static readonly Color UtilWarn = new Color(0.72f, 0.62f, 0.25f);
        private static readonly Color UtilBad = new Color(0.72f, 0.34f, 0.30f);
        private static readonly Color TextColor = UiSkin.Text; // #e6eef2 (変更前 0.91,0.89,0.85)
        // 鉱脈マスの下地 (暗い岩の色。原料ごとのアクセント色を薄く混ぜる)
        private static readonly Color VeinRock = new Color(0.22f, 0.19f, 0.17f);
        // パネルの不透明度 (背面の惑星が透ける。文字の多い左右は濃く、グリッドの中央は少し薄く)。
        // UI密度の見直しで下げた (変更前: 左右 0.90 / 中央 0.80 / オーバーレイ 0.97)。
        // 下げた分は PanelColor を暗くして (変更前 0.16,0.23,0.30)、背景の明るい所でも文字が沈まないようにしている
        // モックのパネルの不透明度 78% に合わせた (変更前: 左右 0.80 / 中央 0.75 / オーバーレイ 0.85)
        private const float SidePanelAlpha = 0.78f;
        private const float CenterPanelAlpha = 0.78f;
        private const float OverlayPanelAlpha = 0.90f;
        // 余白 (UI密度の見直しで約1.3〜1.5倍に。変更前: 画面の端 8 / カラムの内側 4 / パネル内 12 / オーバーレイ内 16)。
        // 3カラムの横の余白は、資源の行の文字 (自動サイズ) が縮まない所までに留めている
        private const float EdgeGap = 12f;     // 画面の端とカラムの間
        // ヘッダーバー (全幅1本) の高さと、その下の3カラムとの間。3カラムの上端はこの分だけ下がる
        private const float HeaderHeight = 64f;
        private const float HeaderGap = 8f;
        private const float ColumnTop = EdgeGap + HeaderHeight + HeaderGap;
        private const float ColumnGap = 8f;    // カラムの内側 (隣のカラムとの間は 画面幅の1% + 2倍これ。1920 幅で 27 → 35)
        private const int PanelPad = 16;       // 3カラムの内側
        private const int OverlayPad = 24;     // アップグレード・装飾品・レポートの内側
        // グリッドのマスの間と外周 (変更前 6 / 12)
        // グリッドの上端を中央カラムの見出し (「工場グリッド」) の分だけ下げる (中央パネルの上端から。見出しの下端 52 + 4)
        private const float GridTopInset = 56f;
        // グリッドの外周の余白 (変更前 16。マスを大きくするため最小限に)
        private const int GridPad = 4;
        // マスの一辺の上限 (変更前 120。5x5・6x6 で中央カラムいっぱいまで大きくする)
        private const float GridCellMax = 150f;
        // 中央カラムの下の帯の高さ (パレット・選択中のマスの情報・操作チップ) と間
        private const float PaletteBandHeight = 66f;
        private const float InfoBandHeight = 52f;
        private const float ChipsBandHeight = 68f; // チップ (アイコン + 名前) 52 + 上下 8
        private const float CenterBandGap = 4f;
        // 横並び (情報とチップをグリッドの右へ) にするときの右の列の幅と、グリッドとの間
        private const float SideColumnMin = 300f;
        private const float SideColumnMax = 420f;
        private const float SideColumnGap = 12f;
        // 資源の行のボタンの高さ (変更前 26。行の間を空けたので、ボタンも少しだけ高くして押しやすく)
        private const float RowButtonHeight = 28f;
        // 優先度の低い文字 (内訳・残量・説明・±/秒) の色。消さずに一歩引かせる
        private static readonly Color DimTextColor = UiSkin.SubText; // #93a8b4 (変更前 0.72,0.75,0.76)

        private TextMeshProUGUI _creditsText;   // ヘッダー: クレジット
        private TextMeshProUGUI _starsText;     // ヘッダー: 星のかけら
        private TextMeshProUGUI _frontierText;  // ヘッダー: 開拓データ
        private TextMeshProUGUI _devText;       // 右カラム「出荷状況」: 製品の出荷数と船の部品の 出荷数/必要数
        private TextMeshProUGUI _devPctText;    // 右カラム「船の完成度」: 大きな %
        private TextMeshProUGUI _planetText;
        private Button _escapeButton;
        private Button _maintainAllButton;
        private TextMeshProUGUI _escapeLabel;
        private Transform _resourceList;
        private Transform _gridRoot;
        private TextMeshProUGUI _infoText;
        private Transform _recipeChips;
        private GameObject _upgradePanel;
        private Transform _upgradeList;
        private ScrollRect _upgradeScroll;
        private TextMeshProUGUI _tutorialText;
        private GameObject _tutorialBubble;
        private Button _tutorialAckButton;
        private bool _escapeTutorialOpen;   // 脱出の説明 (EscapeReady) を表示中か
        private TextMeshProUGUI _keepLabel;
        private GameObject _reportPanel;
        private TextMeshProUGUI _reportText;
        private readonly Dictionary<ResourceId, Button> _autoSellButtons = new Dictionary<ResourceId, Button>();
        private readonly Dictionary<ResourceId, int> _catalogOrder = new Dictionary<ResourceId, int>();
        private float _lastSortAt = -10f;
        private ResourceId? _sellAllArmed;
        private float _sellAllArmUntil = -1;

        private FacilityKind _paletteKind = FacilityKind.Miner;
        private bool _buildMode; // 建設モード中だけ空きマスへの設置が起きる (連打の誤設置防止)
        private float _escapeArmUntil = -1;
        private string _bannerText = "";
        private float _bannerUntil;
        // 材料不足だった設備の最終観測時刻: cell -> 時刻 (不足解消の瞬間に「ライン復旧！」を出す)
        private readonly Dictionary<int, float> _shortageSeen = new Dictionary<int, float>();
        private int _selectedCell = -1;
        private bool _gridDirty = true;
        private float _refreshTimer;
        private float _saveTimer;
        private readonly Dictionary<int, CellView> _cells = new Dictionary<int, CellView>();
        private readonly Dictionary<GameObject, int> _cellByObject = new Dictionary<GameObject, int>(); // マスのボタン -> セル番号

        // ---- ベルトのドラッグ配置 (パレットでベルトを選んだ建設モード中だけ有効) ----
        private GridDragPainter _gridPainter;
        private bool _painting;
        private int _paintPointerId;
        private int _paintPressCell = -1;   // 押したマス
        private int _paintLastCell = -1;    // 直前にいたマス (-1 = グリッドの外から戻ってきたところ)
        private bool _paintMoved;           // 押したマスから出たか (出ずに離したら通常のタップとして扱う)
        private bool _paintStopped;         // クレジット切れで止めた
        private int _paintCount;
        private double _paintSpent;
        private int _paintSkippedVeins; // なぞった中で飛ばした鉱脈のマス (ベルトは置けない。終わったときに知らせる)
        private int _paintLastPlaced = -1;
        private readonly HashSet<int> _paintVisited = new HashSet<int>(); // このドラッグで通ったマス (同じマスは1回だけ試す)
        private const string TutorialVeinFrameName = "TutorialVeinFrame";
        private static readonly Color TutorialVeinColor = new Color(1f, 0.92f, 0.55f, 1f); // 吹き出しと同じ系統の黄色
        private const string PaintFrameName = "PaintFrame";
        private static readonly Color PaintFrameColor = new Color(1f, 0.86f, 0.45f, 1f);
        private readonly Dictionary<FacilityKind, Button> _paletteButtons = new Dictionary<FacilityKind, Button>();
        private Button _buildModeButton;
        private RectTransform _devGaugeFill;
        private TextMeshProUGUI _milestoneText;

        /// <summary>グリッド1マスの表示部品。</summary>
        private sealed class CellView
        {
            public Button Button;
            public Image Bg;
            public TextMeshProUGUI Label;
            public bool IconMode;            // アイコン表示 (false なら従来の文字表示)
            public bool RecipeAsIcon;        // レシピをアイコンで出しているか
            public string Signature;         // 作ったときの中身 (設備の種類・レシピ / 鉱脈)。変わったら作り直す
            public Image Icon;
            public GameObject Badge;
            public TextMeshProUGUI BadgeText;
            // 装飾品の印とブーストの残り時間 (生産設備のマスだけ。GameUI.Ornaments.cs)
            public GameObject OrnamentRoot;
            public Image OrnamentIcon;
            public TextMeshProUGUI OrnamentText;
            public GameObject BoostPill;
            public TextMeshProUGUI BoostText;
        }
        private readonly Dictionary<ResourceId, TextMeshProUGUI> _resourceLabels = new Dictionary<ResourceId, TextMeshProUGUI>();
        private readonly Dictionary<ResourceId, TextMeshProUGUI> _rateLabels = new Dictionary<ResourceId, TextMeshProUGUI>();
        // 中央カラムの配置 (LayoutCenter)
        private RectTransform _centerRect, _gridRect, _paletteRect, _chipsRowRect, _chipsSideRect;
        private Vector2 _centerLaidOutFor = new Vector2(-1f, -1f);
        private bool _centerSideMode;
        private Vector2 _gridArea; // グリッドの枠の大きさ (外周の余白込み)

        private void Awake()
        {
            // インスペクターで繋ぎ忘れても動くよう、シーンの GameBootstrap を自分で探す (見つからなければ Start で画面に出す)
            if (bootstrap == null) bootstrap = FindBootstrap();
            // fontAsset が未割り当てなら Resources の日本語フォントから実行時に作る (GameUI.Font.cs)
            EnsureFontAsset();
        }

        private static GameBootstrap FindBootstrap()
        {
#if UNITY_2023_1_OR_NEWER
            return FindFirstObjectByType<GameBootstrap>();
#else
            return FindObjectOfType<GameBootstrap>();
#endif
        }

        private void Start()
        {
            if (bootstrap == null)
            {
                ShowMissingBootstrapError(); // 何も押せない画面のまま黙って止まらないように (GameUI.Title.cs)
                return;
            }
            BuildUI();
            SyncScreen(); // 起動直後はタイトル画面 (GameUI.Title.cs)
        }

        private void Update()
        {
            if (bootstrap == null) return;
            SyncScreen();         // タイトル ↔ 本編の切り替え (GameUI.Title.cs)
            var s = State;
            if (s == null)
            {
                UpdateTitle();    // タイトル画面: 確認待ちの時間切れと Esc / 戻る
                return;
            }

            // 画面の大きさ・向きが変わったら中央カラムを配置し直し、マスの大きさも決め直す
            if (_centerRect != null && _centerRect.rect.size != _centerLaidOutFor)
            {
                LayoutCenter();
                _gridDirty = true;
            }
            HandlePcInput(s);     // キー・マウス (PC 向け。タッチ端末では何も起きない)
            UpdateTooltipPosition();
            AnimateCellFx(s);     // マスの稼働アニメ (見た目だけ。GameUI.CellFx.cs)
            AnimateJuice();       // タップの数字・マスの光 (見た目だけ。GameUI.Juice.cs)

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0)
            {
                _refreshTimer = 0.25f;
                RefreshHud();
                RefreshSwitchSuggestions(s);
                CheckShipPartCompletion(s);
                ExpireRemoveArm();
                RefreshResources();
                RefreshTutorial();
                ShowPendingReport();
                if (_gridDirty) RebuildGrid();
                else RefreshCellLabels();
                RefreshCellFxSpeeds(s);
                CheckRecovery();
                if (Time.time < _bannerUntil) _infoText.text = _bannerText;
                else UpdateInfoText();
                if (_upgradePanel.activeSelf) RefreshUpgradePanel();
                if (_attachPick.HasValue && Ornaments.Count(s, _attachPick.Value) <= 0) CancelAttach(silent: true);
                DrainShipDrops(s);
                CheckMilestones(s);
                CheckOneTimeHints(s);
                CheckAchievements(); // 実績の解放はバナーで (吹き出しは使わない。GameUI.Title.cs)
                RefreshSharedPanels();
                RefreshSelectionVisuals();
                RefreshTooltip();
            }

            _saveTimer -= Time.deltaTime;
            if (_saveTimer <= 0)
            {
                _saveTimer = 15f;
                // 遊んでいるスロットとプロフィール (実績) を保存する。失敗し始めたら知らせる (GameUI.Settings.cs)。
                // アプリの中断・前面から外れたときの保存は GameBootstrap がする
                ReportSaveResult(bootstrap.SaveNow());
            }
        }

        // ---------------- UI 構築 ----------------

        private TextMeshProUGUI MakeText(Transform parent, string text, float size = 20, TextAlignmentOptions align = TextAlignmentOptions.Left)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (fontAsset != null) tmp.font = fontAsset;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = TextColor;
            tmp.alignment = align;
            return tmp;
        }

        private Button MakeButton(Transform parent, string label, Color color, UnityEngine.Events.UnityAction onClick,
            float fontSize = 20, float height = 56)
        {
            var go = new GameObject("Button");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            // クリックしたボタンが「選択中」として残らないようにする。残ると Enter/Space で同じボタンが
            // もう一度押され、矢印キーでもボタン間を移動してしまい、グリッドのカーソル操作とぶつかる
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            var tmp = MakeText(go.transform, label, fontSize, TextAlignmentOptions.Center);
            tmp.raycastTarget = false;
            // ラベルはボタンいっぱいに広げる (長い文言がボタンの幅で折り返すように)
            var lrt = (RectTransform)tmp.transform;
            lrt.anchorMin = Vector2.zero;
            lrt.anchorMax = Vector2.one;
            lrt.offsetMin = new Vector2(4, 2);
            lrt.offsetMax = new Vector2(-4, -2);
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(0, height);
            // レイアウトグループが子の大きさを決める設定でも、ボタンの高さが 0 にならないようにする
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            UiSkin.StyleButton(btn);
            UiSkin.SetTone(btn, ToneOf(color)); // 色はピル型の塗りと枠線の組み合わせに読み替える
            btn.onClick.AddListener(onClick);
            // ごく小さいクリック音。押した処理より後に足すので、同じ操作でほかの音 (購入・失敗など) が鳴ればそちらだけになる
            btn.onClick.AddListener(OnAnyButtonClicked);
            return btn;
        }

        /// <summary>
        /// ボタンの色 (従来の指定色) を、モックのボタンの役割に読み替える:
        /// ティール = 決定・選択中、オレンジ = 脱出・確認中・撤去、金 = ごほうび、灰 = 押せない、それ以外 = オレンジ枠の標準。
        /// </summary>
        private static UiSkin.Tone ToneOf(Color c)
        {
            if (SameColor(c, AccentTeal)) return UiSkin.Tone.Teal;
            if (SameColor(c, AccentOrange)) return UiSkin.Tone.Orange;
            if (SameColor(c, BoostButtonColor)) return UiSkin.Tone.Gold;
            if (SameColor(c, DisabledButtonColor) || SameColor(c, FxOffButtonColor)) return UiSkin.Tone.Disabled;
            return UiSkin.Tone.Neutral;
        }

        private static bool SameColor(Color a, Color b)
            => Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;

        /// <summary>ボタンの色を変える (状態の切り替え用。塗りだけでなく枠線も役割に合わせる)。</summary>
        private static void Tint(Button btn, Color color) => UiSkin.SetTone(btn, ToneOf(color));

        private static readonly Color BoostButtonColor = new Color(0.78f, 0.58f, 0.20f);
        private static readonly Color FxOffButtonColor = new Color(0.14f, 0.18f, 0.22f);

        /// <summary>
        /// カラムの見出し (モックの .phead): アイコン + 太字のティール + 右へ伸びる細い線。
        /// アイコンが無ければ (Use Icons を外したとき) 文字と線だけ。
        /// </summary>
        private Transform MakeHeading(Transform parent, Sprite icon, string text, float rightInset = 0f)
        {
            var row = new GameObject("Heading", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 10;
            hl.padding = new RectOffset(0, Mathf.RoundToInt(rightInset), 0, 0);
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            var le = row.AddComponent<LayoutElement>();
            le.minHeight = 34;
            le.preferredHeight = 34;
            if (icon != null)
            {
                var ic = MakeImage(row.transform, "Icon", icon, Color.white, Vector2.zero, Vector2.zero);
                var ile = ic.gameObject.AddComponent<LayoutElement>();
                ile.minWidth = ile.preferredWidth = 30;
                ile.minHeight = ile.preferredHeight = 30;
            }
            var label = MakeText(row.transform, text, 24);
            label.fontStyle = FontStyles.Bold;
            label.color = UiSkin.TealLight;
            label.characterSpacing = 4;
            label.raycastTarget = false;
            var line = MakeImage(row.transform, "Line", null, new Color(UiSkin.Teal.r, UiSkin.Teal.g, UiSkin.Teal.b, 0.35f),
                Vector2.zero, Vector2.zero, preserveAspect: false);
            var lle = line.gameObject.AddComponent<LayoutElement>();
            lle.flexibleWidth = 1;
            lle.minHeight = lle.preferredHeight = 2;
            return row.transform;
        }

        /// <summary>ヘッダーの数値のチップ (カード + 太字の数字)。文字の幅に合わせて広がる。</summary>
        private TextMeshProUGUI MakeHeaderChip(Transform parent, Color color)
        {
            var chip = new GameObject("Chip", typeof(RectTransform));
            chip.transform.SetParent(parent, false);
            var img = chip.AddComponent<Image>();
            img.raycastTarget = false;
            UiSkin.StyleCard(img);
            var hl = chip.AddComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(18, 18, 4, 4);
            hl.childAlignment = TextAnchor.MiddleCenter;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            var le = chip.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 46;
            var text = MakeText(chip.transform, "", 24, TextAlignmentOptions.Center);
            text.fontStyle = FontStyles.Bold;
            text.color = color;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        /// <summary>右カラムのカード (縦並び)。中身を足す Transform を返す。</summary>
        private Transform MakeCard(Transform parent, float spacing)
        {
            var card = new GameObject("Card", typeof(RectTransform));
            card.transform.SetParent(parent, false);
            var img = card.AddComponent<Image>();
            img.raycastTarget = false;
            UiSkin.StyleCard(img);
            var vl = card.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(14, 14, 10, 10);
            vl.spacing = spacing;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            return card.transform;
        }

        private static void SetTextIfChanged(TextMeshProUGUI tmp, string text)
        {
            if (tmp != null && tmp.text != text) tmp.text = text;
        }

        /// <summary>UI 用の Image を作る (クリックは拾わない)。</summary>
        private static Image MakeImage(Transform parent, string name, Sprite sprite, Color color,
            Vector2 anchorMin, Vector2 anchorMax, bool preserveAspect = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.preserveAspect = preserveAspect;
            img.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return img;
        }

        /// <summary>
        /// ボタンの左側にアイコンを置き、ラベルを右へ寄せる (パレット・レシピ切替のチップ)。
        /// アイコンが無ければ何もしない (文字だけの従来表示のまま)。
        /// </summary>
        private static void AttachIcon(Button btn, Sprite icon, float size)
        {
            if (btn == null || icon == null) return;
            var img = MakeImage(btn.transform, "Icon", icon, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f));
            var rt = (RectTransform)img.transform;
            rt.pivot = new Vector2(0, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = new Vector2(8, 0);
            var label = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
            {
                var lrt = (RectTransform)label.transform;
                lrt.offsetMin = new Vector2(size + 12, 2);
            }
        }

        /// <summary>
        /// チップ用: アイコンを上に、名前を下に置く (レシピの数が多くてチップが細くても読めるように)。
        /// アイコンが無ければ何もせず null を返す (文字だけの従来表示のまま)。
        /// </summary>
        private static Image AttachIconTop(Button btn, Sprite icon, float size = 34)
        {
            if (btn == null || icon == null) return null;
            var img = MakeImage(btn.transform, "Icon", icon, Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            var rt = (RectTransform)img.transform;
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(size, size);
            rt.anchoredPosition = new Vector2(0, -4);
            var label = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null)
            {
                var lrt = (RectTransform)label.transform;
                lrt.offsetMax = new Vector2(-2, -(size + 4));
                lrt.offsetMin = new Vector2(2, 2);
                // 2行に折り返すと「採掘ドロー／ン」のように単語の途中で切れるので、1行のまま縮める (入らなければ「…」)
                FitOneLine(label, 9, 15);
            }
            return img;
        }

        /// <summary>レイアウトの中でボタンが細くなりすぎないように最小幅を決める。</summary>
        private static void SetMinWidth(Button btn, float width, bool flexible = true)
        {
            var le = btn.GetComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;
            if (!flexible) le.flexibleWidth = 0;
        }

        private GameObject MakePanel(Transform parent, Color color)
        {
            var go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return go;
        }

        private void SetAnchors(RectTransform rt, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
        {
            rt.anchorMin = min; rt.anchorMax = max;
            rt.offsetMin = offsetMin; rt.offsetMax = offsetMax;
        }

        /// <summary>
        /// ボタンやマスのクリックには EventSystem が要る。Canvas と同じく、シーンに無ければ作る
        /// (無いと UI は表示されるのに何も押せない)。BuildUI は Start から呼ぶので、
        /// シーンに置いた EventSystem は OnEnable 済みで EventSystem.current に入っている。
        /// </summary>
        private static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_LEGACY_INPUT_MANAGER
            go.AddComponent<StandaloneInputModule>();
#else
            // 新 Input System だけの設定では InputSystemUIInputModule (パッケージ側) が要る。ここでは付けられない
            Debug.LogWarning("EventSystem を作ったが入力モジュールを付けていない。Player Settings の Active Input Handling を Both にするか、シーンに InputSystemUIInputModule 付きの EventSystem を置くこと");
#endif
        }

        /// <summary>UI を載せる Canvas (シーンに無ければ作る)。</summary>
        private Canvas FindOrCreateCanvas()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null)
            {
                var cgo = new GameObject("Canvas");
                canvas = cgo.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                cgo.AddComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                ((CanvasScaler)cgo.GetComponent<CanvasScaler>()).referenceResolution = new Vector2(1920, 1080);
                cgo.AddComponent<GraphicRaycaster>();
            }
            return canvas;
        }

        private void BuildUI()
        {
            var canvas = FindOrCreateCanvas();
            EnsureEventSystem();
            SetupAudio(); // 音 (GameUI.Sound.cs)。設定パネルが音量を読むので画面より先に
            // 本編の画面一式はこの下に置く (タイトル画面では丸ごと隠す)
            _gameRoot = new GameObject("GameRoot", typeof(RectTransform));
            _gameRoot.transform.SetParent(canvas.transform, false);
            SetAnchors((RectTransform)_gameRoot.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var root = _gameRoot.transform;
            IconLibrary.ForceFallback = !useIcons;
            UiSkin.Textured = useIcons; // 面取り・マスの素材感もアイコンと一緒に切り替える

            var bg = MakePanel(root, BgColor);
            SetAnchors((RectTransform)bg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // 背景: 大きな惑星の弧と岩肌の地面 (画像が無ければ単色の背景のまま)
            _backdropPlanet = State != null ? State.PlanetIndex : 0; // 惑星ごとの背景 (無ければ共通の背景)
            var bgTex = IconLibrary.Background(_backdropPlanet);
            if (bgTex != null)
            {
                var art = new GameObject("PlanetBackdrop");
                art.transform.SetParent(bg.transform, false);
                var raw = art.AddComponent<RawImage>();
                _backdrop = raw;
                raw.texture = bgTex;
                raw.raycastTarget = false;
                // 画面の縦横比が変わっても歪ませず、はみ出す側を切る
                var fit = art.AddComponent<AspectRatioFitter>();
                fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fit.aspectRatio = (float)bgTex.width / bgTex.height;
            }

            // ヘッダーバー (全幅1本): 左に惑星アイコン + 「惑星工場長」 + 区切り + 惑星名、右にクレジット・星のかけら・開拓データ。
            // 実装にある情報だけ (日目・一時停止は置かない)。以前は右カラムの上端の2行だった
            var header = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)header.transform, new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(EdgeGap, -(EdgeGap + HeaderHeight)), new Vector2(-EdgeGap, -EdgeGap));
            UiSkin.StylePanel(header, PanelColor, SidePanelAlpha, 8, accent: 16); // 高さ 64 に収まる小さめの切り込みと角のオレンジ
            var hl = header.AddComponent<HorizontalLayoutGroup>();
            hl.padding = new RectOffset(22, 22, 8, 8);
            hl.spacing = 14;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            var planetIcon = MakeImage(header.transform, "PlanetIcon", UiSkin.PlanetIcon(), Color.white, Vector2.zero, Vector2.zero);
            var pile = planetIcon.gameObject.AddComponent<LayoutElement>();
            pile.minWidth = pile.preferredWidth = 44;
            pile.minHeight = pile.preferredHeight = 44;
            var logo = MakeText(header.transform, "惑星工場長", 30);
            logo.fontStyle = FontStyles.Bold;
            logo.color = UiSkin.Orange;
            logo.characterSpacing = 4;
            logo.raycastTarget = false;
            var divider = MakeImage(header.transform, "Divider", null, new Color(UiSkin.Teal.r, UiSkin.Teal.g, UiSkin.Teal.b, 0.8f),
                Vector2.zero, Vector2.zero, preserveAspect: false);
            var dle = divider.gameObject.AddComponent<LayoutElement>();
            dle.minWidth = dle.preferredWidth = 2;
            dle.minHeight = dle.preferredHeight = 36;
            _planetText = MakeText(header.transform, "", 24);
            _planetText.fontStyle = FontStyles.Bold;
            _planetText.color = UiSkin.TealLight;
            _planetText.raycastTarget = false;
            var headerSpacer = new GameObject("Spacer", typeof(RectTransform));
            headerSpacer.transform.SetParent(header.transform, false);
            headerSpacer.AddComponent<LayoutElement>().flexibleWidth = 1;
            _creditsText = MakeHeaderChip(header.transform, UiSkin.OrangeLight);
            _starsText = MakeHeaderChip(header.transform, new Color(1f, 0.84f, 0.48f));
            _frontierText = MakeHeaderChip(header.transform, UiSkin.TealLight);

            // 左カラム: 資源リスト
            var left = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)left.transform, new Vector2(0, 0), new Vector2(0.24f, 1), new Vector2(EdgeGap, EdgeGap), new Vector2(-ColumnGap, -ColumnTop));
            UiSkin.StylePanel(left, PanelColor, SidePanelAlpha);
            MakeHeading(left.transform, IconLibrary.Resource(ResourceId.IronOre), "資源リスト");
            var leftLayout = left.AddComponent<VerticalLayoutGroup>();
            leftLayout.padding = new RectOffset(PanelPad, PanelPad, PanelPad + 2, PanelPad);
            leftLayout.spacing = 8;
            leftLayout.childForceExpandHeight = false;
            // 自動売却の残量 (全資源共通)。タップで 50/100/500/1000 を巡回
            var keepRow = new GameObject("KeepRow");
            keepRow.transform.SetParent(left.transform, false);
            var keepLayout = keepRow.AddComponent<HorizontalLayoutGroup>();
            keepLayout.spacing = 9; keepLayout.childForceExpandHeight = false;
            keepLayout.childAlignment = TextAnchor.MiddleLeft;
            _keepLabel = MakeText(keepRow.transform, "", 16);
            _keepLabel.color = DimTextColor; // 設定値の表示は一歩引かせる (ボタンはそのまま)
            MakeButton(keepRow.transform, "残量変更", CellColor, CycleAutoSellKeep, 16, 30);
            // 資源の行はスクロールする一覧に入れる (中盤は28行ほどになり、縦に収まらない)。見出しと残量の行は固定
            _resourceList = MakeScrollList(left.transform, 6, out _); // 行の間 (変更前 4)

            // 中央カラム: 工場グリッド
            var center = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)center.transform, new Vector2(0.25f, 0), new Vector2(0.74f, 1), new Vector2(ColumnGap, EdgeGap), new Vector2(-ColumnGap, -ColumnTop));
            UiSkin.StylePanel(center, PanelColor, CenterPanelAlpha);
            // 見出し (右上の「演出 ON/OFF」のボタンと重ならないよう、線は手前で止める)
            var centerHeading = MakeHeading(center.transform, IconLibrary.Facility(FacilityKind.Belt), "工場グリッド", 108f);
            SetAnchors((RectTransform)centerHeading, new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(PanelPad + 2, -(PanelPad + 2 + 34)), new Vector2(-PanelPad, -(PanelPad + 2)));
            var gridGo = new GameObject("Grid");
            gridGo.transform.SetParent(center.transform, false);
            var gridLayout = gridGo.AddComponent<GridLayoutGroup>();
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.spacing = new Vector2(GridSpacingFor(5), GridSpacingFor(5));
            gridLayout.padding = new RectOffset(GridPad, GridPad, GridPad, GridPad);
            // 枠 (LayoutCenter が決める) の中で上下左右とも中央に置く。マスの判定はレイキャストなので位置が動いても変わらない
            gridLayout.childAlignment = TextAnchor.MiddleCenter;
            _gridRoot = gridGo.transform;
            // ベルトのドラッグ配置: マス (Button) で始まったドラッグは親のこのグリッドに届く。
            // ベルト選択中以外は無効にしておく (無効ならドラッグの受け手にならず、ボタンのタップは従来どおり)
            _gridPainter = gridGo.AddComponent<GridDragPainter>();
            _gridPainter.enabled = false;
            _gridPainter.Began = OnPaintBegin;
            _gridPainter.Moved = OnPaintMove;
            _gridPainter.Ended = OnPaintEnd;
            _gridPainter.Cancelled = () => FinishPaint(false);
            // 位置と大きさは LayoutCenter が中央パネルの実寸から決める (見出しの下〜パレットの上)
            _centerRect = (RectTransform)center.transform;
            _gridRect = (RectTransform)gridGo.transform;
            BuildFxLayer(center.transform, (RectTransform)gridGo.transform); // タップの数字・マスの光と演出の設定 (GameUI.Juice.cs)

            // パレット (設備の選択)
            var palette = new GameObject("Palette");
            palette.transform.SetParent(center.transform, false);
            var palLayout = palette.AddComponent<HorizontalLayoutGroup>();
            palLayout.spacing = 9; palLayout.padding = new RectOffset(PanelPad, PanelPad, 8, 8); // 変更前 6 / (12,12,6,6)
            _paletteRect = (RectTransform)palette.transform;
            _buildModeButton = MakeButton(palette.transform, "建設モード", CellColor, ToggleBuildMode, 18);
            AddPaletteButton(palette.transform, "採掘機", FacilityKind.Miner);
            AddPaletteButton(palette.transform, "精錬炉", FacilityKind.Smelter);
            AddPaletteButton(palette.transform, "加工機", FacilityKind.Processor);
            AddPaletteButton(palette.transform, "組立機", FacilityKind.Assembler);
            AddPaletteButton(palette.transform, "ポート", FacilityKind.Port);
            AddPaletteButton(palette.transform, "ベルト", FacilityKind.Belt);

            // 選択中セルの情報 + レシピ切替
            _infoText = MakeText(center.transform, "", 20);
            _infoText.enableAutoSizing = true; // 帯 (2行分) や右の列に収まるよう縮める
            _infoText.fontSizeMin = 14;
            _infoText.fontSizeMax = 20;
            var chips = new GameObject("RecipeChips");
            chips.transform.SetParent(center.transform, false);
            var chipLayout = chips.AddComponent<HorizontalLayoutGroup>();
            chipLayout.spacing = 9; chipLayout.padding = new RectOffset(PanelPad, PanelPad, 8, 8); // 変更前 6 / (12,12,6,6)
            _chipsRowRect = (RectTransform)chips.transform;
            // 横並びのときのチップ (グリッドの右の列に折り返して並べる)
            var chipsSide = new GameObject("RecipeChipsSide", typeof(RectTransform));
            chipsSide.transform.SetParent(center.transform, false);
            var chipGrid = chipsSide.AddComponent<GridLayoutGroup>();
            chipGrid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            chipGrid.spacing = new Vector2(8, 8);
            chipGrid.childAlignment = TextAnchor.UpperLeft;
            _chipsSideRect = (RectTransform)chipsSide.transform;
            _recipeChips = chips.transform;
            LayoutCenter();

            // 右カラム: ステータス。モックの流れ (出荷状況 → 船の完成度 → 次の目標 → ごほうびゲージ → 脱出 → アップグレード) に並べ、
            // 一括整備・装飾品はその下、バージョンと設定・実績・タイトルに戻るは下端
            var right = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)right.transform, new Vector2(0.75f, 0), new Vector2(1, 1), new Vector2(ColumnGap, EdgeGap), new Vector2(-EdgeGap, -ColumnTop));
            UiSkin.StylePanel(right, PanelColor, SidePanelAlpha);
            var rightLayout = right.AddComponent<VerticalLayoutGroup>();
            rightLayout.padding = new RectOffset(PanelPad, PanelPad, PanelPad + 2, PanelPad);
            // 21:9 (基準の高さ 810) でも全部が収まるよう、ヘッダーに移した2行の分だけ行の間を詰めた (変更前 12)
            rightLayout.spacing = 8;
            rightLayout.childForceExpandHeight = false;
            MakeHeading(right.transform, IconLibrary.Resource(ResourceId.RocketPart), "ステータス");
            // 出荷状況: 見出し + 製品の出荷数 (1行) と、船の部品の 出荷数/必要数 (惑星専用部品は「＋」で下に)
            var ship = MakeCard(right.transform, 4);
            _devText = MakeText(ship, "", 17);
            _devText.raycastTarget = false;
            // 船の完成度: 大きな % とティール → オレンジのゲージ (「完成まで◯分」は出さない)
            var dev = MakeCard(right.transform, 6);
            var devRow = new GameObject("DevRow", typeof(RectTransform));
            devRow.transform.SetParent(dev, false);
            var drl = devRow.AddComponent<HorizontalLayoutGroup>();
            drl.childAlignment = TextAnchor.LowerLeft;
            drl.childControlWidth = true;
            drl.childControlHeight = true;
            drl.childForceExpandWidth = false;
            drl.childForceExpandHeight = false;
            var devLabel = MakeText(devRow.transform, "船の完成度", 20);
            devLabel.fontStyle = FontStyles.Bold;
            devLabel.color = UiSkin.TealLight;
            devLabel.raycastTarget = false;
            devLabel.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            _devPctText = MakeText(devRow.transform, "", 46, TextAlignmentOptions.Right);
            _devPctText.fontStyle = FontStyles.Bold;
            _devPctText.color = Color.white;
            _devPctText.raycastTarget = false;
            var gauge = MakePanel(dev, new Color(0f, 0f, 0f, 0.45f));
            UiSkin.Round(gauge.GetComponent<Image>(), 6);
            gauge.GetComponent<Image>().raycastTarget = false;
            var gaugeEdge = UiSkin.AddFrame(gauge, "Edge", new Color(UiSkin.Teal.r, UiSkin.Teal.g, UiSkin.Teal.b, 0.35f), 6, 1);
            gaugeEdge.gameObject.SetActive(true);
            var gaugeLe = gauge.AddComponent<LayoutElement>();
            gaugeLe.minHeight = 18;
            gaugeLe.preferredHeight = 18;
            var gaugeFill = MakePanel(gauge.transform, Color.white);
            var gfi = gaugeFill.GetComponent<Image>();
            gfi.sprite = UiSkin.GradientSprite("dev", UiSkin.Teal, new Color(0.62f, 0.82f, 0.54f), UiSkin.Orange);
            gfi.raycastTarget = false;
            _devGaugeFill = (RectTransform)gaugeFill.transform;
            SetAnchors(_devGaugeFill, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1));
            // 中間目標 (1行。次の目標と残り)
            _milestoneText = MakeText(right.transform, "", 17);
            _milestoneText.color = new Color(1f, 0.92f, 0.55f);
            // いちばん長い文言 (「目標 5/7: 製品2,600個の出荷まで あと 2,600 個  ★2」) はプロトタイプで枠の 93%。
            // フォントの差で折り返さないよう、1行のまま縮める (第8弾レビュー)
            FitOneLine(_milestoneText, 13, 17);
            // ごほうびゲージ (満タンのときだけボタンが出る。GameUI.Ornaments.cs)
            BuildRewardUI(right.transform);
            _escapeButton = MakeButton(right.transform, "脱出する", AccentOrange, OnEscape, 22, 56);
            _escapeLabel = _escapeButton.GetComponentInChildren<TextMeshProUGUI>();
            _escapeLabel.fontStyle = FontStyles.Bold;
            // 確認中の長い文言 (3行ほど) もボタンの高さに収まるよう、文字を自動で縮める
            _escapeLabel.enableAutoSizing = true;
            _escapeLabel.fontSizeMin = 12;
            _escapeLabel.fontSizeMax = 22;
            MakeButton(right.transform, $"{Glyph.Up} アップグレード", AccentTeal, OpenUpgradePanel, 20, 48);
            // 一括整備 (組立機の解放後に表示される後半の手間対策)
            _maintainAllButton = MakeButton(right.transform, "一括整備", CellColor, () =>
            {
                if (State == null) return;
                int n = FactorySim.MaintainAll(State);
                _bannerText = n > 0 ? $"{n} 基を整備した (上限まで満タン)" : "全部整備済みだよ";
                _bannerUntil = Time.time + 2f;
            }, 18, 44);
            BuildOrnamentButton(right.transform); // ◆ 装飾品 (GameUI.Ornaments.cs)
            // 右カラムの下端: バージョン表示と「設定」「実績」「タイトルに戻る」(GameUI.Settings.cs)
            BuildSettingsFooter(right.transform);

            // アップグレードパネル (オーバーレイ)
            _upgradePanel = MakePanel(root, PanelColor);
            // 行数が多い (基本6行 + 開拓ツリー7行) ので縦はほぼ全面を使う
            SetAnchors((RectTransform)_upgradePanel.transform, new Vector2(0.2f, 0.04f), new Vector2(0.8f, 0.96f), Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(_upgradePanel, PanelColor, OverlayPanelAlpha);
            var upLayout = _upgradePanel.AddComponent<VerticalLayoutGroup>();
            upLayout.padding = new RectOffset(OverlayPad, OverlayPad, OverlayPad, OverlayPad);
            upLayout.spacing = 9; // 変更前 6
            upLayout.childForceExpandHeight = false;
            MakeText(_upgradePanel.transform, "アップグレード", 30);
            MakeButton(_upgradePanel.transform, "閉じる", CellColor, () => _upgradePanel.SetActive(false), 20, 48);
            // 行 (基本6行 + 開拓ツリー7行) はスクロールする一覧に入れる (21:9 では最後の行が画面外に出ていた)
            _upgradeList = MakeScrollList(_upgradePanel.transform, 9, out _upgradeScroll); // 行の間 (変更前 6)
            _upgradePanel.SetActive(false);

            // チュートリアルの吹き出し (下部)
            _tutorialBubble = MakePanel(root, new Color(0.98f, 0.85f, 0.55f));
            SetAnchors((RectTransform)_tutorialBubble.transform, new Vector2(0.25f, 0), new Vector2(0.74f, 0.10f), new Vector2(ColumnGap, EdgeGap), new Vector2(-ColumnGap, -4));
            UiSkin.StylePanel(_tutorialBubble, new Color(0.98f, 0.85f, 0.55f), 1f);
            _tutorialText = MakeText(_tutorialBubble.transform, "", 20);
            _tutorialText.color = new Color(0.15f, 0.12f, 0.08f);
            // 長いステップ (脱出・整備の説明は3行ほど) も吹き出しに収まるよう、文字を自動で縮める
            _tutorialText.enableAutoSizing = true;
            _tutorialText.fontSizeMin = 14;
            _tutorialText.fontSizeMax = 20;
            SetAnchors((RectTransform)_tutorialText.transform, Vector2.zero, Vector2.one, new Vector2(16, 8), new Vector2(-140, -8));
            _tutorialAckButton = MakeButton(_tutorialBubble.transform, "わかった", AccentTeal, () =>
            {
                // 脱出の説明 (割り込み) を出しているときは、それを閉じるだけ
                if (_escapeTutorialOpen) { _escapeTutorialOpen = false; return; }
                if (CloseHint()) return; // 一度だけの案内を閉じる
                if (State != null) State.TutorialAcknowledged = true;
            }, 18);
            SetAnchors((RectTransform)_tutorialAckButton.transform, new Vector2(0.82f, 0.15f), new Vector2(0.98f, 0.85f), Vector2.zero, Vector2.zero);
            _tutorialAckLabel = _tutorialAckButton.GetComponentInChildren<TextMeshProUGUI>();

            // 不在中レポート (オーバーレイ)
            _reportPanel = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)_reportPanel.transform, new Vector2(0.25f, 0.15f), new Vector2(0.75f, 0.85f), Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(_reportPanel, PanelColor, OverlayPanelAlpha);
            var repLayout = _reportPanel.AddComponent<VerticalLayoutGroup>();
            repLayout.padding = new RectOffset(OverlayPad, OverlayPad, OverlayPad, OverlayPad);
            repLayout.spacing = 12; // 変更前 8
            repLayout.childForceExpandHeight = false;
            _reportText = MakeText(_reportPanel.transform, "", 22);
            MakeButton(_reportPanel.transform, "閉じる", AccentTeal, () => _reportPanel.SetActive(false));
            _reportPanel.SetActive(false);

            // 装飾品の一覧 (オーバーレイ)
            BuildOrnamentPanel(root);

            // 終了の確認 (Esc / Android の戻るボタンで、閉じる物が何も無いときに出す)。タイトル画面でも出すので本編の外に置く
            BuildQuitPanel(canvas.transform);

            // タイトル画面・スロット選択と、タイトル・本編の両方から開く設定・実績 (GameUI.Title.cs)
            BuildTitleUI(canvas.transform);

            // 設備のホバー情報 (PC 向け)。どのパネルよりも手前に出すので最後に作る
            BuildTooltip(canvas);

            RebuildGrid();
            RefreshResources(force: true);
            RefreshSelectionVisuals();
        }

        private void CycleAutoSellKeep()
        {
            var s = State;
            if (s == null) return;
            double[] options = { 50, 100, 500, 1000 };
            int idx = Array.IndexOf(options, s.AutoSellKeepDefault);
            s.AutoSellKeepDefault = options[(idx + 1) % options.Length];
            // 既定値の変更は、すでに自動ONの資源にも反映する
            var keys = new List<ResourceId>(s.AutoSellKeep.Keys);
            foreach (var k in keys) s.AutoSellKeep[k] = s.AutoSellKeepDefault;
        }

        /// <summary>起動・復帰で届いた不在中レポートを表示する。</summary>
        private void ShowPendingReport()
        {
            if (bootstrap == null || bootstrap.PendingReport == null) return;
            var r = bootstrap.PendingReport;
            bootstrap.PendingReport = null;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"おかえり！ {HoursMinutes(r.SecondsApplied)}の間に");
            // 上限より長く離れていたら、止まっていた時間を知らせる (以前は黙って切られ、なぜ少ないのか分からなかった)
            if (r.AwaySeconds - r.SecondsApplied >= 60)
                sb.AppendLine($"<color={DimTextHex}>(離れていたのは {HoursMinutes(r.AwaySeconds)}。工場が動けるのは最大 {HoursMinutes(r.CapSeconds)}で、残りは止まっていた。開拓ツリー「留守番」で延びる)</color>");
            // 船の完成度がどれだけ進んだか (いちばん知りたい数字)
            if (r.DevelopmentAfter > r.DevelopmentBefore)
                sb.AppendLine($"船の完成度 {DevPercent(r.DevelopmentBefore, r.DevelopmentAfter)}");
            sb.AppendLine($"クレジット +{NumFormat.Jp(r.CreditsEarned)} Cr");
            if (r.RocketShipped > 0 || r.HullShipped > 0 || r.HeatRocketShipped > 0 || r.ColdHullShipped > 0)
            {
                string line = $"出荷: ロケット部品 +{NumFormat.Jp(r.RocketShipped)} / 船体パネル +{NumFormat.Jp(r.HullShipped)}";
                if (r.HeatRocketShipped > 0) line += $" / 耐熱ロケット部品 +{NumFormat.Jp(r.HeatRocketShipped)}";
                if (r.ColdHullShipped > 0) line += $" / 耐寒船体パネル +{NumFormat.Jp(r.ColdHullShipped)}";
                sb.AppendLine(line);
            }
            var produced = new List<KeyValuePair<ResourceId, double>>(r.Produced);
            produced.Sort((a, b) => b.Value.CompareTo(a.Value));
            int shown = 0;
            foreach (var kv in produced)
            {
                if (kv.Value < 1 || shown >= 5) continue;
                sb.AppendLine($"生産: {ResourceCatalog.All[kv.Key].Name} +{NumFormat.Jp(kv.Value)}");
                shown++;
            }
            if (r.MaintenanceShipParts >= 1)
                sb.AppendLine($"整備のおかげで 船の部品 +{NumFormat.Jp(r.MaintenanceShipParts)} (整備なしより +{r.MaintenanceShipPercent:0}%)");
            if (r.FoundOrnament.HasValue)
                sb.AppendLine($"<color=#F0B440>装飾品を見つけた: {r.FoundOrnament.Value.Name}</color>  (「◆ 装飾品」から付けられる)");
            foreach (var o in r.ShipOrnaments)
                sb.AppendLine($"<color=#F0B440>出荷の中から装飾品を見つけた: {o.Name}</color>  (「◆ 装飾品」から付けられる)");
            if (r.FoundOrnament.HasValue || r.ShipOrnaments.Count > 0) MaybeQueueOrnamentHint(State);
            _reportText.text = sb.ToString().TrimEnd(); // AppendLine の最後の改行で、閉じるボタンの上に空行が出ていた
            _reportPanel.SetActive(true);
        }

        /// <summary>「3時間5分」「45分」の形 (不在中レポート用)。</summary>
        internal static string HoursMinutes(double seconds)
        {
            int hours = (int)(seconds / 3600);
            int mins = (int)(seconds % 3600 / 60);
            return $"{(hours > 0 ? hours + "時間" : "")}{(hours > 0 && mins == 0 ? "" : mins + "分")}";
        }

        /// <summary>完成度の前後 (例: 「12% → 15% (+3%)」)。差が 1% 未満なら小数1桁で出す。</summary>
        internal static string DevPercent(double before, double after)
        {
            double b = before * 100, a = after * 100, d = a - b;
            string f = d < 1 ? "0.0" : "0";
            return $"{b.ToString(f)}% → {a.ToString(f)}% (+{d.ToString(f)}%)";
        }

        private void AddPaletteButton(Transform parent, string label, FacilityKind kind)
        {
            var btn = MakeButton(parent, label, CellColor, () => SelectPalette(kind), 18);
            AttachKeyHint(btn, kind);
            AttachIcon(btn, IconLibrary.Facility(kind), 34);
            _paletteButtons[kind] = btn;
        }

        /// <summary>パレットで設備を選ぶ (ボタン・数字キー共通)。選んだら建設モードに入る。</summary>
        private void SelectPalette(FacilityKind kind)
        {
            _paletteKind = kind;
            CancelAttach(silent: true); // 装飾品の装着モードは抜ける
            _buildMode = true; // パレットを選んだら建設モードに入る
            _selectedCell = -1;
            // 価格と置き場所の案内 (選んだときだけ短く出す。ボタン・数字キー共通。ベルトはドラッグ配置の案内も兼ねる)
            if (State != null) ShowBanner(PaletteHintText(State, kind), 3f);
            RefreshInfo();
            RefreshSelectionVisuals();
        }

        /// <summary>「建設モード」ボタン: 入るときは選んでいる設備の案内を出す。</summary>
        private void ToggleBuildMode()
        {
            _buildMode = !_buildMode;
            if (_buildMode) CancelAttach(silent: true);
            if (State != null)
                ShowBanner(_buildMode ? PaletteHintText(State, _paletteKind) : "建設モードを解除した", _buildMode ? 3f : 1.5f);
            RefreshSelectionVisuals();
        }

        /// <summary>
        /// 選択状態の表示 (色 + 枠): 建設モード、パレットで選んでいる設備、選択中のマス。
        /// </summary>
        private void RefreshSelectionVisuals()
        {
            if (_buildModeButton != null)
            {
                Tint(_buildModeButton, _buildMode ? AccentOrange : CellColor);
                UiSkin.SetSelected(_buildModeButton, _buildMode);
            }
            foreach (var kv in _paletteButtons)
            {
                bool sel = _buildMode && _paletteKind == kv.Key;
                Tint(kv.Value, sel ? AccentTeal : CellColor);
                UiSkin.SetSelected(kv.Value, sel);
            }
            foreach (var kv in _cells) UiSkin.SetSelected(kv.Value.Button, kv.Key == _selectedCell);
            RefreshCursorVisual(); // キーボードのカーソル (PC 向け)
            // ドラッグ配置はベルト選択中だけ (それ以外はドラッグを受けないので、ボタンのタップと競合しない)
            if (_gridPainter != null)
            {
                bool paint = IsBeltPaintMode();
                if (_gridPainter.enabled != paint) _gridPainter.enabled = paint; // 無効にするとドラッグ中でも終了処理が走る
            }
        }

        // ---------------- グリッド ----------------

        private void RebuildGrid()
        {
            var s = State;
            if (s == null || _gridRoot == null) return;
            _gridDirty = false;
            foreach (Transform child in _gridRoot) Destroy(child.gameObject);
            _cells.Clear();
            _cellFx.Clear(); // 稼働アニメの部品はマスと一緒に消える (GameUI.CellFx.cs)
            // 消したマスからはポインタの「出た」が届かないので、ホバーはここで切る (マウスが乗っていれば作り直したマスに入り直す)
            _hoverCell = -1;
            HideTooltip();
            _cellByObject.Clear();

            var layout = _gridRoot.GetComponent<GridLayoutGroup>();
            layout.constraintCount = s.GridSize;
            layout.spacing = new Vector2(GridSpacingFor(s.GridSize), GridSpacingFor(s.GridSize));
            layout.cellSize = new Vector2(GridCellSize(s.GridSize), GridCellSize(s.GridSize));

            var connected = FactorySim.ConnectedCells(s);
            for (int y = 0; y < s.GridSize; y++)
            {
                for (int x = 0; x < s.GridSize; x++)
                {
                    int cell = s.CellIndex(x, y);
                    int captured = cell;
                    var btn = MakeButton(_gridRoot, "", CellColor, () => OnCellTapped(captured), 16);
                    UiSkin.StyleCell(btn); // マスは角を小さく、枠は淡いティール (状態の色は UpdateCell が塗る)
                    var view = new CellView
                    {
                        Button = btn,
                        Bg = (Image)btn.targetGraphic,
                        Label = btn.GetComponentInChildren<TextMeshProUGUI>(),
                        Signature = CellSignature(s, cell)
                    };
                    SetupCellMaterial(s, cell, view, layout.cellSize.x);
                    SetupCellIcons(s, cell, view);
                    SetupCellExtras(s, cell, view);
                    SetupCellFx(s, cell, view);
                    UpdateCell(s, cell, view, connected, null, null, 0f);
                    _cells[cell] = view;
                    AttachCellPointer(btn, cell); // マウスホバー (ツールチップ・右クリック撤去の対象)
                    _cellByObject[btn.gameObject] = cell;
                }
            }
            RefreshSelectionVisuals();
        }

        /// <summary>
        /// マスの一辺: グリッドの枠 (LayoutCenter が決めた、見出しの下〜パレットの上) に縦横とも収まる大きさ。最大 GridCellMax。
        /// (変更前は中央パネルの上 70% から外周 16 を引いた枠・最大 120)
        /// </summary>
        private float GridCellSize(int gridSize)
        {
            var layout = _gridRoot.GetComponent<GridLayoutGroup>();
            var rect = ((RectTransform)_gridRoot).rect;
            float w = rect.width > 1f ? rect.width : _gridArea.x;
            float h = rect.height > 1f ? rect.height : _gridArea.y;
            float availW = w - layout.padding.horizontal - layout.spacing.x * (gridSize - 1);
            float availH = h - layout.padding.vertical - layout.spacing.y * (gridSize - 1);
            return Mathf.Max(24f, Mathf.Min(Mathf.Min(availW, availH) / gridSize, GridCellMax));
        }

        /// <summary>マスの間 (変更前は常に 8)。広げてマスが小さくなったら少し詰めて、マス本体を優先する。</summary>
        private static int GridSpacingFor(int gridSize) => gridSize <= 6 ? 8 : gridSize <= 8 ? 6 : 5;

        /// <summary>中央カラムのグリッドの一辺 (外周の余白込み) の候補。</summary>
        internal struct CenterLayout
        {
            public bool Side;           // 情報とチップをグリッドの右に置くか
            public float GridX, GridY, GridW, GridH; // グリッドの枠 (中央パネルの左下から)
            public float PaletteY;      // パレットの帯の下端
            public float InfoX, InfoY, InfoW, InfoH;
            public float ChipsX, ChipsY, ChipsW, ChipsH;
        }

        /// <summary>
        /// 中央カラムの配置を決める (w, h = 中央パネルの大きさ、canvasH = 画面の高さ。どちらも基準解像度の単位)。
        /// 縦積み: 下から 操作チップ → 情報 → パレット → グリッド。チップの帯は今までどおりチュートリアルの吹き出し
        /// (画面の下 10%) と下側が重なり、上側は見える。
        /// 横並び: パレットは吹き出しのすぐ上、情報とチップはグリッドの右の列。横に余裕がある画面 (21:9・スマホの横向き) で
        /// グリッドの方が大きくなるときだけ使う。どちらもグリッドは見出しの下〜パレットの上で、幅と高さの小さい方に合わせる。
        /// </summary>
        internal static CenterLayout ComputeCenterLayout(float w, float h, float canvasH)
        {
            float bubbleTop = 0.10f * canvasH - 4f - EdgeGap; // 吹き出しの上端 (中央パネルの下端から)
            float top = h - GridTopInset;
            float innerW = w - 2f * PanelPad;
            float chipsY = Mathf.Max(8f, bubbleTop - 20f);
            float stackGridY = chipsY + ChipsBandHeight + InfoBandHeight + PaletteBandHeight + CenterBandGap;
            float stackSide = Mathf.Min(innerW, top - stackGridY);
            float sidePaletteY = bubbleTop + CenterBandGap;
            float sideGridY = sidePaletteY + PaletteBandHeight + CenterBandGap;
            float sideSide = Mathf.Min(top - sideGridY, innerW - SideColumnGap - SideColumnMin);
            var c = new CenterLayout();
            if (sideSide > stackSide + 8f)
            {
                float sideW = Mathf.Clamp(innerW - SideColumnGap - sideSide, SideColumnMin, SideColumnMax);
                float left = PanelPad + (innerW - (sideSide + SideColumnGap + sideW)) / 2f; // グリッドと右の列をまとめて中央に
                float colH = top - sideGridY;
                float infoH = Mathf.Clamp(colH * 0.30f, 96f, 150f);
                c.Side = true;
                c.GridX = left; c.GridY = sideGridY; c.GridW = sideSide; c.GridH = colH;
                c.PaletteY = sidePaletteY;
                c.InfoX = left + sideSide + SideColumnGap; c.InfoY = top - infoH; c.InfoW = sideW; c.InfoH = infoH;
                c.ChipsX = c.InfoX; c.ChipsY = sideGridY; c.ChipsW = sideW; c.ChipsH = colH - infoH - 8f;
            }
            else
            {
                c.GridX = PanelPad; c.GridY = stackGridY; c.GridW = innerW; c.GridH = top - stackGridY;
                c.PaletteY = chipsY + ChipsBandHeight + InfoBandHeight;
                c.InfoX = PanelPad; c.InfoY = chipsY + ChipsBandHeight; c.InfoW = innerW; c.InfoH = InfoBandHeight;
                c.ChipsX = 0f; c.ChipsY = chipsY; c.ChipsW = w; c.ChipsH = ChipsBandHeight;
            }
            return c;
        }

        /// <summary>中央カラムのグリッド・パレット・情報・チップを置く (起動時と、画面の大きさが変わったとき)。</summary>
        private void LayoutCenter()
        {
            if (_centerRect == null) return;
            var size = _centerRect.rect.size;
            _centerLaidOutFor = size;
            // 起動直後でまだ大きさが決まっていないときは基準解像度 (1920x1080) での大きさを使う
            float w = size.x > 1f ? size.x : 0.49f * 1920f - 2f * ColumnGap;
            float h = size.y > 1f ? size.y : 1080f - ColumnTop - EdgeGap;
            var c = ComputeCenterLayout(w, h, h + ColumnTop + EdgeGap);
            Place(_gridRect, c.GridX, c.GridY, c.GridW, c.GridH);
            _gridArea = new Vector2(c.GridW, c.GridH);
            if (_fxLayer != null) Place(_fxLayer, c.GridX, c.GridY, c.GridW, c.GridH); // 演出の層もグリッドに重ねる
            Place(_paletteRect, 0f, c.PaletteY, w, PaletteBandHeight);
            var info = _infoText.rectTransform;
            Place(info, c.InfoX, c.InfoY, c.InfoW, c.InfoH);
            _infoText.alignment = c.Side ? TextAlignmentOptions.TopLeft : TextAlignmentOptions.Left;
            Place(_chipsRowRect, c.ChipsX, c.ChipsY, c.ChipsW, c.ChipsH);
            Place(_chipsSideRect, c.ChipsX, c.ChipsY, c.ChipsW, c.ChipsH);
            var chipGrid = _chipsSideRect.GetComponent<GridLayoutGroup>();
            int cols = c.ChipsW >= 390f ? 3 : 2;
            chipGrid.constraintCount = cols;
            chipGrid.cellSize = new Vector2((c.ChipsW - 8f * (cols - 1)) / cols, 52f);
            bool changed = c.Side != _centerSideMode || _recipeChips == null;
            _centerSideMode = c.Side;
            _chipsRowRect.gameObject.SetActive(!c.Side);
            _chipsSideRect.gameObject.SetActive(c.Side);
            var target = c.Side ? _chipsSideRect : _chipsRowRect;
            if (_recipeChips != target)
            {
                // チップは使う方の入れ物だけに作る (もう一方は空にする)
                if (_recipeChips != null) foreach (Transform child in _recipeChips) Destroy(child.gameObject);
                _recipeChips = target;
                changed = true;
            }
            if (changed && State != null) RefreshInfo();
        }

        /// <summary>親 (中央パネル) の左下を原点に、位置と大きさで置く。</summary>
        private void Place(RectTransform rt, float x, float y, float w, float h)
        {
            if (rt == null) return;
            SetAnchors(rt, Vector2.zero, Vector2.zero, new Vector2(x, y), new Vector2(x + w, y + h));
        }

        /// <summary>マスの中身の識別子。これが変わったマスは作り直す (アイコンの差し替えが要るため)。</summary>
        private static string CellSignature(GameState s, int cell)
        {
            if (s.Facilities.TryGetValue(cell, out var f))
                return "F" + (int)f.Kind + ":" + (f.Recipe.HasValue ? ((int)f.Recipe.Value).ToString() : "-");
            if (s.Veins.TryGetValue(cell, out var r)) return "V" + (int)r;
            return "E";
        }

        /// <summary>
        /// アイコンが用意できたマスだけアイコン表示にする:
        ///   設備 = 設備アイコン (大) + 左上にレシピの資源アイコン (小) + 右上に隣接ボーナス + 下に名前ラベル
        ///   鉱脈 = 鉱石アイコン + 資源色の下地 + 下に資源名
        /// アイコンが無ければ何もしない (従来の色ボックス + 文字表示のまま)。
        /// </summary>
        private void SetupCellIcons(GameState s, int cell, CellView view)
        {
            bool hasFacility = s.Facilities.TryGetValue(cell, out var fac);
            bool hasVein = s.Veins.TryGetValue(cell, out var veinRes);
            Sprite main = null;
            if (hasFacility) main = IconLibrary.Facility(fac.Kind);
            else if (hasVein) main = IconLibrary.Resource(veinRes);
            if (main == null) return;

            view.IconMode = true;
            var root = view.Button.transform;
            view.Icon = MakeImage(root, "Icon", main, Color.white, new Vector2(0.14f, 0.30f), new Vector2(0.86f, 0.95f));

            // 名前ラベルの下敷き (稼働率の色の上でも文字が読めるように)
            var strip = MakeImage(root, "LabelStrip", UiSkin.Rounded(8), new Color(0f, 0f, 0f, 0.32f),
                new Vector2(0.04f, 0.03f), new Vector2(0.96f, 0.32f), preserveAspect: false);
            strip.type = Image.Type.Sliced;
            var lrt = (RectTransform)view.Label.transform;
            lrt.anchorMin = new Vector2(0.05f, 0.03f);
            lrt.anchorMax = new Vector2(0.95f, 0.32f);
            lrt.offsetMin = Vector2.zero;
            lrt.offsetMax = Vector2.zero;
            view.Label.enableAutoSizing = true;
            view.Label.fontSizeMin = 9;
            view.Label.fontSizeMax = 15;
            view.Label.transform.SetAsLastSibling();

            if (hasFacility && fac.Recipe.HasValue)
            {
                var recipeIcon = IconLibrary.Resource(fac.Recipe.Value);
                if (recipeIcon != null)
                {
                    view.RecipeAsIcon = true;
                    MakeImage(root, "RecipeBack", UiSkin.Circle(), new Color(0.08f, 0.12f, 0.15f, 0.88f),
                        new Vector2(0.02f, 0.64f), new Vector2(0.36f, 0.98f));
                    MakeImage(root, "RecipeIcon", recipeIcon, Color.white, new Vector2(0.05f, 0.67f), new Vector2(0.33f, 0.95f));
                }
            }
            if (hasFacility)
            {
                var badge = MakeImage(root, "Badge", UiSkin.Rounded(6), new Color(0.10f, 0.28f, 0.17f, 0.92f),
                    new Vector2(0.56f, 0.78f), new Vector2(0.98f, 0.98f), preserveAspect: false);
                badge.type = Image.Type.Sliced;
                view.Badge = badge.gameObject;
                view.BadgeText = MakeText(badge.transform, "", 13, TextAlignmentOptions.Center);
                view.BadgeText.fontStyle = FontStyles.Bold;
                view.BadgeText.color = new Color(0.72f, 0.95f, 0.72f);
                view.BadgeText.raycastTarget = false;
                view.BadgeText.enableAutoSizing = true;
                view.BadgeText.fontSizeMin = 8;
                view.BadgeText.fontSizeMax = 13;
                var brt = (RectTransform)view.BadgeText.transform;
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                view.Badge.SetActive(false);
            }
        }

        /// <summary>マスの表示を状態に合わせる (文字・下地の色・アイコンの濃さ・ボーナス)。</summary>
        private void UpdateCell(GameState s, int cell, CellView v, HashSet<int> connected,
            HashSet<ResourceId> bottleneck, HashSet<int> bottleneckCells, float pulse)
        {
            bool hasFacility = s.Facilities.TryGetValue(cell, out var fac);
            bool hasVein = s.Veins.TryGetValue(cell, out var veinRes);
            string label = "";
            if (hasVein && !hasFacility)
                label = v.IconMode ? ResourceCatalog.All[veinRes].Name : ResourceCatalog.All[veinRes].Name + "\n鉱脈";
            else if (hasFacility)
                label = v.IconMode ? CompactFacilityLabel(fac, v.RecipeAsIcon, SwitchHint(fac)) : FacilityLabel(s, cell, fac);
            if (v.Label.text != label) v.Label.text = label;

            if (hasFacility)
            {
                bool isConnected = connected.Contains(cell);
                var tint = CellTint(s, cell, fac, isConnected);
                if (bottleneckCells != null && bottleneckCells.Contains(cell)) tint = Color.Lerp(tint, AccentOrange, pulse);
                v.Bg.color = tint;
                // ポートに繋がっていない設備はアイコンを薄くする (止まっていることが形でも分かる)
                if (v.Icon != null) v.Icon.color = isConnected ? Color.white : new Color(1f, 1f, 1f, 0.55f);
            }
            else if (hasVein)
            {
                var baseColor = v.IconMode ? VeinTint(veinRes) : VeinColor;
                v.Bg.color = bottleneck != null && bottleneck.Contains(veinRes) ? Color.Lerp(baseColor, AccentOrange, pulse) : baseColor;
            }
            else v.Bg.color = CellColor;
            // チュートリアル「光っている鉱脈をタップ」: 設備の無い鉄鉱石の鉱脈を光る枠で示す (文面どおりにする)。
            // 次の「採掘機を置く」でも同じ鉱脈を示し続ける (以前は枠が消え、文面の「この鉱脈」がどれか分からなかった)
            bool tutorialVein = hasVein && !hasFacility && veinRes == ResourceId.IronOre
                && (s.TutorialStep == TutorialStep.TapVein || s.TutorialStep == TutorialStep.PlaceMiner);
            UiSkin.SetFrame(v.Button, TutorialVeinFrameName, TutorialVeinColor, tutorialVein, 10, 4, inset: 1f);
            if (tutorialVein)
            {
                var frame = v.Button.transform.Find(TutorialVeinFrameName);
                var img = frame != null ? frame.GetComponent<Image>() : null;
                if (img != null) img.color = new Color(TutorialVeinColor.r, TutorialVeinColor.g, TutorialVeinColor.b, 0.35f + 0.65f * pulse);
            }
            // 必要数に届いた船部品を作り続けている組立機: レシピ切替を促す枠
            UiSkin.SetFrame(v.Button, SwitchFrameName, SwitchFrameColor, hasFacility && SwitchSuggestion(fac).HasValue, 10, 3, inset: 7f);

            if (v.Badge != null)
            {
                double bonus = hasFacility ? FactorySim.AdjacencyBonus(s, cell, connected) : 0;
                bool show = bonus > 0;
                if (v.Badge.activeSelf != show) v.Badge.SetActive(show);
                if (show)
                {
                    string t = $"+{bonus * 100:F0}%";
                    if (v.BadgeText.text != t) v.BadgeText.text = t;
                }
            }
            UpdateCellExtras(s, cell, v, pulse);
        }

        /// <summary>鉱脈マスの下地: 暗い岩の色に原料のアクセント色を薄く混ぜる。</summary>
        private static Color VeinTint(ResourceId res)
        {
            var accent = IconLibrary.ResourceAccent(res);
            return accent.HasValue ? Color.Lerp(VeinRock, accent.Value, 0.35f) : VeinColor;
        }

        private static string KindName(FacilityKind kind) => kind switch
        {
            FacilityKind.Miner => "採掘機",
            FacilityKind.Smelter => "精錬炉",
            FacilityKind.Processor => "加工機",
            FacilityKind.Assembler => "組立機",
            FacilityKind.Port => "ポート",
            FacilityKind.Belt => "ベルト",
            _ => "?"
        };

        /// <summary>
        /// アイコン表示のマスの名前ラベル (2行まで)。設備の種類はアイコンで分かるので、
        /// 1行目は「作っている物の名前 + Lv」(ポート・ベルトは設備名)、2行目は状態。
        /// 隣接ボーナスは右上のバッジに出す。
        /// </summary>
        private static string CompactFacilityLabel(PlacedFacility f, bool recipeAsIcon, string hint = "")
        {
            string name = f.Recipe.HasValue ? ResourceCatalog.All[f.Recipe.Value].Name : KindName(f.Kind);
            if (f.Recipe.HasValue && !recipeAsIcon) name = KindName(f.Kind) + " " + name; // レシピのアイコンが無いときは種類も文字で
            string lv = f.Kind != FacilityKind.Belt && f.Kind != FacilityKind.Port ? $" Lv{f.Level}" : "";
            string state = StateText(f, hint);
            return state.Length > 0 ? name + lv + "\n" + state : name + lv;
        }

        /// <summary>
        /// 設備の状態の一言 (手伝い中 / 材料不足 / 未接続 / 鉱脈違い / hint / 整備の残り)。無ければ空文字。
        /// hint は「必要数に届いた船部品を作っている → レシピ切替」の促し (SwitchHint)。止まっている理由より後、整備より先。
        /// </summary>
        private static string StateText(PlacedFacility f, string hint = "", bool includeMaintenance = true)
        {
            if (f.HelpSecondsLeft > 0) return $"{Glyph.Help}手伝い中";
            if (f.Stall == StallReason.InputShortage && f.MissingInput.HasValue)
                return $"{Glyph.Warn}{ResourceCatalog.All[f.MissingInput.Value].Name}不足";
            if (f.Stall == StallReason.NotConnected) return $"{Glyph.Warn}未接続";
            if (f.Stall == StallReason.WrongVein) return $"{Glyph.Warn}鉱脈違い";
            if (!string.IsNullOrEmpty(hint)) return hint;
            if (includeMaintenance && f.MaintainedSecondsLeft > 0) return $"整備 {FormatDuration(f.MaintainedSecondsLeft)}";
            return "";
        }

        private string FacilityLabel(GameState s, int cell, PlacedFacility f, bool includeMaintenance = true)
        {
            string kind = f.Kind switch
            {
                FacilityKind.Miner => "採掘",
                FacilityKind.Smelter => "精錬",
                FacilityKind.Processor => "加工",
                FacilityKind.Assembler => "組立",
                FacilityKind.Port => "ポート",
                FacilityKind.Belt => "ベルト",
                _ => "?"
            };
            string recipe = f.Recipe.HasValue ? "\n" + ResourceCatalog.All[f.Recipe.Value].Name : "";
            string lv = f.Kind != FacilityKind.Belt && f.Kind != FacilityKind.Port ? $"\nLv{f.Level}" : "";
            double bonus = s != null ? FactorySim.AdjacencyBonus(s, cell) : 0;
            string bonusText = bonus > 0 ? $"\n+{bonus * 100:F0}%" : "";
            string st = StateText(f, SwitchHint(f), includeMaintenance);
            string state = st.Length > 0 ? "\n" + st : "";
            return kind + recipe + lv + bonusText + state;
        }

        private static string FormatDuration(double seconds)
        {
            if (seconds >= 3600) return $"{seconds / 3600:F1}h";
            return $"{Mathf.Ceil((float)seconds / 60f)}分";
        }

        /// <summary>セルの色: 生産設備は稼働率で色分け、その他は接続状態で決める。</summary>
        private Color CellTint(GameState s, int cell, PlacedFacility fac, bool connected)
        {
            if (!connected) return CellColor;
            if (fac.Recipe == null) return AccentTeal; // ポート・ベルト
            if (fac.Utilization >= 0.9) return UtilGood;
            if (fac.Utilization >= 0.4) return UtilWarn;
            return UtilBad;
        }

        private void RefreshCellLabels()
        {
            var s = State;
            if (s == null) return;
            // 中身が変わったマス (撤去・設置・レシピ変更・脱出・拡張) があれば作り直す
            if (_cells.Count != s.GridSize * s.GridSize) { _gridDirty = true; return; }
            foreach (var kv in _cells)
            {
                if (kv.Value.Signature != CellSignature(s, kv.Key)) { _gridDirty = true; return; }
            }
            var connected = FactorySim.ConnectedCells(s);
            // ボトルネックを上流へ辿り、原因の原料 (鉱脈) と原因の設備 (能力不足) を脈動させる
            var bottleneck = new HashSet<ResourceId>();
            var bottleneckCells = new HashSet<int>();
            foreach (var kv in s.Facilities)
            {
                if (kv.Value.Stall != StallReason.InputShortage) continue;
                var trace = FactorySim.TraceBottleneck(s, kv.Key);
                if (trace.RawResource.HasValue) bottleneck.Add(trace.RawResource.Value);
                if (trace.FacilityCell >= 0) bottleneckCells.Add(trace.FacilityCell);
            }
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 6f);
            foreach (var kv in _cells) UpdateCell(s, kv.Key, kv.Value, connected, bottleneck, bottleneckCells, pulse);
        }

        /// <summary>
        /// 復旧の検出 (全設備が対象): 直前まで材料不足だった設備が稼働率90%以上へ戻ったら
        /// 「ライン復旧！」を出す。手伝いに限らず、鉱脈タップや上流の増強でも出る。
        /// </summary>
        private void CheckRecovery()
        {
            var s = State;
            if (s == null) return;
            var done = new List<int>();
            foreach (var kv in s.Facilities)
            {
                var f = kv.Value;
                if (f.Stall == StallReason.InputShortage) _shortageSeen[kv.Key] = Time.time;
                else if (_shortageSeen.TryGetValue(kv.Key, out var seenAt))
                {
                    if (f.Utilization >= 0.9f && Time.time - seenAt <= 1.3f)
                    {
                        GlowRecovery(kv.Key); // そのマスに小さな光 (演出)
                        if (Time.time >= _importantBannerUntil)
                        {
                            _bannerText = "ライン復旧！";
                            _bannerUntil = Time.time + 1.5f;
                        }
                    }
                    done.Add(kv.Key);
                }
            }
            foreach (var c in done) _shortageSeen.Remove(c);
        }

        private void OnCellTapped(int cell)
        {
            var s = State;
            if (s == null) return;

            // 振り分けは Core (CellTap.Resolve)。建設モードで採掘機を選んでいれば、鉱脈のタップは手掘りではなく設置
            switch (CellTap.Resolve(s, cell, _attachPick.HasValue, _buildMode, _paletteKind))
            {
                case CellTapAction.Attach:
                    // 装飾品の装着モード: タップしたマスに付ける (採掘・手伝い・設置はしない)
                    HandleAttachTap(s, cell);
                    return;
                case CellTapAction.MineVein:
                {
                    // 鉱脈 (設備なし) はタップ採掘 (装飾品のレアドロップは星のかけらの隣で TapMine が引く)
                    var tap = TapSystem.TapMine(s, s.Veins[cell]);
                    PopTap(cell, tap); // 獲得量の数字とバースト (演出)
                    PlayTapSound(tap); // 音は演出の ON/OFF と関係なく鳴らす
                    NotifyOrnamentFound(tap.FoundOrnament, cell: cell);
                    RefreshCellLabels();
                    return;
                }
                case CellTapAction.TouchFacility:
                {
                    // 設備があるセルは選択 + 生産設備なら「手伝い」と「整備」も発動する (コンボにも数える)
                    var fac = s.Facilities[cell];
                    _selectedCell = cell;
                    if (fac.Recipe.HasValue)
                    {
                        bool helped = FactorySim.HelpFacility(s, cell);
                        if (helped) TapSystem.RegisterTapCombo(s);
                        bool maintained = FactorySim.MaintainFacility(s, cell);
                        PopFacilityTap(s, cell, helped, maintained); // 「≫ x2」「整備 満タン」(演出)
                        if (helped) Sound(Sfx.Tap, ComboTier(TapSystem.ComboMultiplier(s))); // 手伝いもタップの音 (選んだだけならクリック音)
                    }
                    NotifyOrnamentFound(TapSystem.TapFacility(s), cell: cell); // 設備タップ (手伝いを含む) 1回ぶんの抽選
                    RefreshInfo();
                    RefreshSelectionVisuals();
                    return;
                }
                case CellTapAction.PlaceFacility:
                    // 空きセル (採掘機なら鉱脈) への設置は建設モード中だけ (鉱脈の連打で指がずれて誤購入しないように)
                    TryPlace(cell);
                    return;
            }
        }

        private void TryPlace(int cell)
        {
            var s = State;
            var result = PlaceFacility(s, cell, _paletteKind, out double cost);
            if (result != PlaceResult.Placed)
            {
                // 置けない理由を出す (以前は黙って何も起きず、押せていないのか置けないのか分からなかった)
                string why = PlaceFailText(s, cell, _paletteKind, result);
                if (why.Length > 0) ShowBanner(why, 3f);
                Sound(Sfx.Fail);
                return;
            }
            Sound(Sfx.Place);
            _selectedCell = cell;
            _gridDirty = true;
            if (_paletteKind != FacilityKind.Belt)
                ShowBanner(cost > 0 ? $"{KindName(_paletteKind)}を置いた (-{NumFormat.Jp(cost)} Cr)" : $"{KindName(_paletteKind)}を置いた (設計図の無料枠)", 2f);
            RefreshInfo();
        }

        /// <summary>設置できなかった理由の一言 (無ければ空)。</summary>
        internal static string PlaceFailText(GameState s, int cell, FacilityKind kind, PlaceResult result)
        {
            switch (result)
            {
                case PlaceResult.NoCredits:
                {
                    double cost = PlacementCost(s, cell, kind);
                    return $"クレジットが足りない: {KindName(kind)} {NumFormat.Jp(cost)} Cr (あと {NumFormat.Jp(Math.Ceiling(cost - s.Credits))} Cr)";
                }
                case PlaceResult.WrongCell:
                    return kind == FacilityKind.Miner
                        ? "採掘機は鉱脈 (資源の出るマス) の上にだけ置ける"
                        : $"鉱脈のマスには採掘機だけ置ける。{KindName(kind)}は空きマスへ";
                case PlaceResult.Locked:
                    return AssemblerLockText(s);
                default:
                    return "";
            }
        }

        private static string AssemblerLockText(GameState s)
            => $"組立機は部品を累計 {NumFormat.Jp(FactorySim.AssemblerUnlockParts)} 個作ると解放 (あと {NumFormat.Jp(Math.Max(0, Math.Ceiling(FactorySim.AssemblerUnlockParts - s.TotalPartsProduced)))} 個)";

        /// <summary>そのマスに置くときの代金 (設計図の無料枠も込み)。PlaceFacility と同じ決め方。</summary>
        private static double PlacementCost(GameState s, int cell, FacilityKind kind)
        {
            var recipe = DefaultRecipe(s, cell, kind);
            bool useFree = s.FreePlacements > 0 && kind != FacilityKind.Belt && kind != FacilityKind.Port;
            return useFree ? 0 : FactorySim.FacilityCost(kind, recipe, FactorySim.CountOwned(s, kind, recipe));
        }

        /// <summary>置いた直後のレシピ (採掘機はそのマスの鉱脈、ほかは各設備の最初のレシピ)。</summary>
        private static ResourceId? DefaultRecipe(GameState s, int cell, FacilityKind kind)
        {
            switch (kind)
            {
                case FacilityKind.Miner: return s.Veins.TryGetValue(cell, out var vein) ? vein : (ResourceId?)null;
                case FacilityKind.Smelter: return ResourceId.Iron;
                case FacilityKind.Processor: return ResourceId.IronPlate;
                case FacilityKind.Assembler: return ResourceId.IndustrialMachine;
                default: return null;
            }
        }

        /// <summary>
        /// パレットで設備を選んだときの一言: 価格と置き場所 (第9弾レビュー: 価格がどこにも出ておらず、
        /// 足りないと黙って置けなかった)。採掘機は空いている鉱脈のうち一番安い価格を出す (資源ごとに価格が上がる)。
        /// </summary>
        internal static string PaletteHintText(GameState s, FacilityKind kind)
        {
            if (kind == FacilityKind.Belt)
                return $"ベルト: マスをなぞると続けて敷ける (1マス {NumFormat.Jp(FactorySim.FacilityCost(FacilityKind.Belt, null, 0))} Cr。鉱脈には置けない)";
            if (kind == FacilityKind.Assembler && !FactorySim.CanPlace(s, kind)) return AssemblerLockText(s);
            string price;
            if (kind == FacilityKind.Miner)
            {
                double min = double.MaxValue, max = 0;
                foreach (var kv in s.Veins)
                {
                    if (s.Facilities.ContainsKey(kv.Key)) continue;
                    double c = PlacementCost(s, kv.Key, kind);
                    min = Math.Min(min, c);
                    max = Math.Max(max, c);
                }
                if (min == double.MaxValue) return "採掘機: 空いている鉱脈がない (グリッドを広げると新しい鉱脈が出る)";
                price = min <= 0 ? "無料 (設計図の無料枠)" : $"{NumFormat.Jp(min)} Cr{(max > min ? "〜" : "")}";
                return $"採掘機 {price}: 鉱脈のマスをタップして置く (同じ資源の2台目からは高くなる)";
            }
            double cost = PlacementCost(s, -1, kind);
            price = cost <= 0 ? "無料 (設計図の無料枠)" : $"{NumFormat.Jp(cost)} Cr";
            string recipe = DefaultRecipe(s, -1, kind) is ResourceId r ? $"最初は「{ResourceCatalog.All[r].Name}」。置いた後にレシピを切り替えられる" : "";
            // 何を作る設備かを先に言う (第10弾レビュー: 最初の目標「組立機の解放まで 部品あと 500 個」の部品を
            // どの設備が作るのか、どこにも書かれていなかった)
            string what = kind switch
            {
                FacilityKind.Port => "出荷が毎秒 0.5個 増える",
                FacilityKind.Smelter => $"掘った資源から素材を作る。{recipe}",
                FacilityKind.Processor => $"素材から部品を作る。{recipe}",
                FacilityKind.Assembler => $"部品から製品・船の部品を作る。{recipe}",
                _ => recipe
            };
            return $"{KindName(kind)} {price}: 空きマスをタップして置く ({what})";
        }

        internal enum PlaceResult { Placed, Occupied, WrongCell, Locked, NoCredits }

        /// <summary>
        /// 空きマスに設備を1基置いて代金を払う (表示の更新はしない)。タップ配置とドラッグ配置の共通部分。
        /// </summary>
        private static PlaceResult PlaceFacility(GameState s, int cell, FacilityKind kind, out double cost)
        {
            cost = 0;
            if (s.Facilities.ContainsKey(cell)) return PlaceResult.Occupied;
            bool isVein = s.Veins.ContainsKey(cell);
            if (kind == FacilityKind.Miner && !isVein) return PlaceResult.WrongCell;  // 採掘機は鉱脈の上だけ
            if (kind != FacilityKind.Miner && isVein) return PlaceResult.WrongCell;   // 鉱脈マスは採掘機専用
            if (kind == FacilityKind.Assembler && !FactorySim.CanPlace(s, kind)) return PlaceResult.Locked; // 解放条件

            ResourceId? recipe = DefaultRecipe(s, cell, kind);
            // 設計図の持ち越し: 生産設備は無料枠から置ける (ベルト・ポートは対象外)。代金の決め方は PlacementCost と共通
            bool useFree = s.FreePlacements > 0 && kind != FacilityKind.Belt && kind != FacilityKind.Port;
            cost = PlacementCost(s, cell, kind);
            if (s.Credits < cost) return PlaceResult.NoCredits;
            s.Credits -= cost;
            if (useFree) s.FreePlacements--;
            s.Facilities[cell] = new PlacedFacility
            {
                Kind = kind,
                Recipe = recipe,
                Level = FrontierTree.StartLevelFor(s, kind), // 開拓ツリー「熟練工」
                PaidAmount = cost
            };
            return PlaceResult.Placed;
        }

        // ---------------- ベルトのドラッグ配置 ----------------
        //
        // 仕様:
        // - パレットでベルトを選んだ建設モード中だけ、マスを押したまま滑らせると通ったマスにベルトを敷く
        // - 1マスごとに通常のベルト価格を払う (無料配置枠は使わない)。クレジットが足りなくなったらそこで止める (置けた分は残す)
        // - 鉱脈マス・設備のあるマス・グリッドの外は飛ばす (ドラッグは続く)
        // - 指が速くてマスを飛ばしても、直前のマスとの間を辺でつながる道で埋める
        // - 押したマスから出ずに離したときは通常のタップと同じ (設置・選択・整備・手伝い・タップ採掘)

        private bool IsBeltPaintMode() => _buildMode && _paletteKind == FacilityKind.Belt;

        /// <summary>レイキャストで当たったオブジェクトからマスを探す。マスでなければ -1。</summary>
        private int CellFromObject(GameObject go)
        {
            for (var t = go != null ? go.transform : null; t != null && t != _gridRoot; t = t.parent)
                if (_cellByObject.TryGetValue(t.gameObject, out int cell)) return cell;
            return -1;
        }

        private void OnPaintBegin(PointerEventData e)
        {
            if (_painting || State == null || !IsBeltPaintMode()) return;
            // マウスは左ボタンのドラッグだけ (右・中ボタンでは置かない)。タッチは常に Left として届く
            if (e.button != PointerEventData.InputButton.Left) return;
            int press = CellFromObject(e.pointerPressRaycast.gameObject);
            if (press < 0) press = CellFromObject(e.pointerPress);
            if (press < 0) return;
            BeginPaint(e.pointerId, press);
            OnPaintMove(e);
        }

        private void BeginPaint(int pointerId, int pressCell)
        {
            _painting = true;
            _paintPointerId = pointerId;
            _paintPressCell = pressCell;
            _paintLastCell = pressCell;
            _paintMoved = false;
            _paintStopped = false;
            _paintCount = 0;
            _paintSpent = 0;
            _paintSkippedVeins = 0;
            _paintLastPlaced = -1;
            _paintVisited.Clear();
        }

        private void OnPaintMove(PointerEventData e)
        {
            // 2本目の指などほかのポインタは無視する
            if (!_painting || e.pointerId != _paintPointerId) return;
            var s = State;
            if (s == null) return;
            int cell = CellFromObject(e.pointerCurrentRaycast.gameObject);
            if (cell >= 0)
            {
                PaintTo(s, cell);
                return;
            }
            // マスの間の隙間では何もしない。グリッドの外へ出たら、戻ってきたマスから引き直す
            if (!RectTransformUtility.RectangleContainsScreenPoint((RectTransform)_gridRoot, e.position, e.pressEventCamera))
                PaintLeftGrid(s);
        }

        /// <summary>今いるマスまで敷く (直前のマスとの間も埋める)。</summary>
        private void PaintTo(GameState s, int cell)
        {
            if (cell == _paintLastCell) return;
            if (!_paintMoved)
            {
                // 押したマスから出た = ドラッグ配置の開始。押したマスから敷く
                _paintMoved = true;
                PaintCell(s, _paintPressCell);
            }
            if (_paintLastCell < 0) PaintCell(s, cell);
            else foreach (int c in GridLine(s, _paintLastCell, cell)) PaintCell(s, c);
            _paintLastCell = cell;
        }

        private void PaintLeftGrid(GameState s)
        {
            if (!_paintMoved)
            {
                _paintMoved = true;
                PaintCell(s, _paintPressCell);
            }
            _paintLastCell = -1;
        }

        /// <summary>1マス分: 置ければ置いてその場で表示を更新する。クレジットが足りなければ以後は止める。</summary>
        private void PaintCell(GameState s, int cell)
        {
            if (_paintStopped || !_paintVisited.Add(cell)) return;
            var (x, y) = GameState.CellXY(cell);
            if (!s.InBounds(x, y)) return; // グリッドの外
            var result = PlaceFacility(s, cell, FacilityKind.Belt, out double cost);
            if (result == PlaceResult.NoCredits)
            {
                _paintStopped = true; // ここで止める (置けた分はそのまま)
                return;
            }
            if (result == PlaceResult.WrongCell) _paintSkippedVeins++;
            if (result != PlaceResult.Placed) return; // 鉱脈・設備のあるマスは飛ばす
            _paintCount++;
            _paintSpent += cost;
            _paintLastPlaced = cell;
            Sound(Sfx.Place);
            ShowPaintedCell(s, cell);
            _bannerText = $"ベルトを敷いています: {_paintCount} マス (-{NumFormat.Jp(_paintSpent)} Cr)";
            _bannerUntil = Time.time + 1f;
        }

        /// <summary>
        /// 敷いたマスの表示をその場で更新し、ドラッグ中だけの枠を付ける。
        /// グリッド全体は作り直さない (このマスの中身の識別子も更新するので、定期更新でも作り直しにならない)。
        /// </summary>
        private void ShowPaintedCell(GameState s, int cell)
        {
            if (!_cells.TryGetValue(cell, out var v) || v.Button == null) return;
            v.Signature = CellSignature(s, cell);
            SetupCellIcons(s, cell, v);
            UpdateCell(s, cell, v, FactorySim.ConnectedCells(s), null, null, 0f);
            var frame = UiSkin.AddFrame(v.Button.gameObject, PaintFrameName, PaintFrameColor, 10, 3);
            frame.gameObject.SetActive(true);
        }

        private void OnPaintEnd(PointerEventData e)
        {
            if (!_painting || e.pointerId != _paintPointerId) return;
            // 押したマスから出ずに、そのマスの上で離した = 通常のタップ (ボタンのクリックはドラッグ開始で取り消されている)
            bool tap = !_paintMoved && CellFromObject(e.pointerCurrentRaycast.gameObject) == _paintPressCell;
            int press = _paintPressCell;
            FinishPaint(true);
            if (tap) OnCellTapped(press);
        }

        /// <summary>ドラッグ配置を終える: 一時的な枠を消し、結果を知らせ、最後に置いたベルトを選択する。</summary>
        private void FinishPaint(bool notify)
        {
            if (!_painting) return;
            _painting = false;
            foreach (int cell in _paintVisited)
            {
                if (!_cells.TryGetValue(cell, out var v) || v.Button == null) continue;
                var frame = v.Button.transform.Find(PaintFrameName);
                if (frame != null) Destroy(frame.gameObject);
            }
            if (!notify) return;
            if (_paintCount > 0)
            {
                _selectedCell = _paintLastPlaced;
                RefreshInfo();
                RefreshSelectionVisuals();
            }
            if (_paintStopped)
            {
                Sound(Sfx.Fail);
                _bannerText = _paintCount > 0
                    ? $"クレジットが足りなくなったので止めた: ベルト {_paintCount} マス (-{NumFormat.Jp(_paintSpent)} Cr)"
                    : $"クレジットが足りない (ベルト 1マス {NumFormat.Jp(FactorySim.FacilityCost(FacilityKind.Belt, null, 0))} Cr)";
                _bannerUntil = Time.time + 2.5f;
            }
            else if (_paintCount > 0)
            {
                _bannerText = $"ベルトを {_paintCount} マス敷いた (-{NumFormat.Jp(_paintSpent)} Cr)";
                _bannerUntil = Time.time + 2f;
            }
            // 鉱脈は黙って飛ばしていたので、途中が切れているのに気づけなかった (最初の惑星はポートの周りが鉱脈)
            if (_paintSkippedVeins > 0 && !_paintStopped)
            {
                _bannerText = (_paintCount > 0 ? _bannerText + "  " : "")
                    + $"鉱脈 {_paintSkippedVeins} マスは飛ばした (ベルトは置けない。採掘機を置くと、そこもラインの一部になる)";
                _bannerUntil = Time.time + 4f;
            }
        }

        /// <summary>
        /// from から to までのマスを、辺でつながる (斜めに飛ばない) 道で返す。from は含めず to は含める。
        /// 縦横どちらへ進むかは、まっすぐな線に近い方を選ぶ。
        /// </summary>
        private static IEnumerable<int> GridLine(GameState s, int from, int to)
        {
            var (x0, y0) = GameState.CellXY(from);
            var (x1, y1) = GameState.CellXY(to);
            int nx = Math.Abs(x1 - x0), ny = Math.Abs(y1 - y0);
            int sx = Math.Sign(x1 - x0), sy = Math.Sign(y1 - y0);
            int x = x0, y = y0;
            for (int ix = 0, iy = 0; ix < nx || iy < ny;)
            {
                if ((0.5 + ix) * ny < (0.5 + iy) * nx) { x += sx; ix++; }
                else { y += sy; iy++; }
                yield return s.CellIndex(x, y);
            }
        }

        /// <summary>選択中設備の情報テキスト (名前・強化費・稼働状態) だけを更新する軽い版。</summary>
        private void UpdateInfoText()
        {
            var s = State;
            if (_attachPick.HasValue)
            {
                _infoText.text = AttachHint();
                return;
            }
            if (s == null || _selectedCell < 0 || !s.Facilities.TryGetValue(_selectedCell, out var fac))
            {
                _infoText.text = "設備を選ぶか、空きマスに設備を置こう (止まった設備のタップで「手伝い」ブースト)";
                return;
            }
            // 整備の残りは後ろの「整備あと …」で出すので、名前の側には入れない (二重に出ていた)
            string name = FacilityLabel(s, _selectedCell, fac, includeMaintenance: false).Replace("\n", " ");
            string status;
            if (fac.HelpSecondsLeft > 0) status = $"{Glyph.Help}手伝い中 あと{Mathf.Ceil((float)fac.HelpSecondsLeft)}秒";
            else if (fac.Recipe == null) status = "";
            else if (fac.Stall == StallReason.NotConnected) status = $"{Glyph.Warn} ポートに繋がっていない";
            else if (fac.Stall == StallReason.WrongVein) status = $"{Glyph.Warn} 鉱脈の上にない";
            else if (fac.Stall == StallReason.InputShortage && fac.MissingInput.HasValue)
                status = $"{Glyph.Warn} {ResourceCatalog.All[fac.MissingInput.Value].Name}不足 (稼働率 {fac.Utilization * 100:F0}%)";
            else status = $"稼働率 {fac.Utilization * 100:F0}%";
            var suggest = SwitchSuggestion(fac);
            if (suggest.HasValue)
                status += $"  /  {ResourceCatalog.All[fac.Recipe.Value].Name}は必要数に到達: レシピを「{ResourceCatalog.All[suggest.Value].Name}」に切り替えよう";
            else if (fac.Recipe.HasValue)
                status += fac.MaintainedSecondsLeft > 0
                    ? $"  /  整備あと {FormatDuration(fac.MaintainedSecondsLeft)} (オフラインでも高効率)"
                    : "  /  タップで整備 (上限まで満タン)";
            var orn = Ornaments.AttachedAt(s, _selectedCell);
            if (orn.HasValue) status += $"  /  ◆{orn.Value.Name}";
            if (PlayBoost.IsActive(s) && s.BoostCell == _selectedCell) status += $"  /  ★2倍 あと {FormatMmSs(s.BoostSecondsLeft)}";
            // 強化は生産設備だけ (ベルト・ポートは Lv で変わらない)
            string upgrade = fac.Recipe.HasValue ? $"  /  強化: {NumFormat.Jp(FactorySim.FacilityLevelUpCost(fac, s))} Cr" : "";
            _infoText.text = $"{name}{upgrade}  {status}";
        }

        private void RefreshInfo()
        {
            foreach (Transform child in _recipeChips) Destroy(child.gameObject);
            var s = State;
            if (s == null || _selectedCell < 0 || !s.Facilities.TryGetValue(_selectedCell, out var fac))
            {
                _infoText.text = "設備を選ぶか、空きマスに設備を置こう";
                return;
            }
            UpdateInfoText();

            int cell = _selectedCell;
            // 強化は生産設備だけ (ベルト・ポートは Lv で何も変わらないのに、押すとクレジットだけ減っていた)
            if (fac.Recipe.HasValue)
                MakeButton(_recipeChips, "強化", AccentTeal, () => LevelUpFacility(s, cell, fac), 16);
            bool armed = IsRemoveArmed(cell);
            FitOneLine(MakeButton(_recipeChips, armed ? "もう一度で撤去" : "撤去", AccentOrange, () => RequestRemove(cell, "もう一度「撤去」"), 16), 11, 16);
            AddOrnamentChip(s, cell, fac);

            // レシピ切替チップ (生産設備のみ)
            if (fac.Recipe.HasValue)
            {
                var pool = PlanetSetup.VeinPool(s.PlanetIndex, s.GridSize);
                foreach (var def in ResourceCatalog.All.Values)
                {
                    if (def.MadeBy != fac.Kind) continue;
                    // 惑星専用部品は、それを必要とする惑星でだけ選べる (プロメテウスでは出さない)
                    if (!PlanetSetup.IsRecipeAvailable(s.PlanetIndex, def.Id)) continue;
                    if (fac.Kind == FacilityKind.Miner && (!s.Veins.TryGetValue(cell, out var vr) || vr != def.Id)) continue;
                    var captured = def.Id;
                    var chip = MakeButton(_recipeChips, def.Name, def.Id == fac.Recipe.Value ? AccentTeal : CellColor,
                        () => SwitchRecipe(s, fac, captured), 16);
                    // アイコンは 26 (変更前 34)。チップの高さが 52 になったので、名前の行 (最大 15) を残す
                    var chipIcon = AttachIconTop(chip, IconLibrary.Resource(def.Id), 26);
                    UiSkin.SetSelected(chip, def.Id == fac.Recipe.Value);
                    // 必要数に届いた船部品の組立機: 切替先のおすすめを枠で示す
                    UiSkin.SetFrame(chip, SwitchFrameName, SwitchFrameColor, SwitchSuggestion(fac) == def.Id, 10, 3, inset: 4f);
                    // その惑星で手に入らない原料を使うレシピはグレーアウト
                    foreach (var input in def.Recipe)
                    {
                        var idef = ResourceCatalog.All[input.Key];
                        if (idef.Tier == ResourceTier.Raw && System.Array.IndexOf(pool, input.Key) < 0)
                            chip.interactable = false;
                    }
                    if (!chip.interactable && chipIcon != null) chipIcon.color = new Color(1f, 1f, 1f, 0.35f);
                }
            }
        }

        /// <summary>「強化」チップ: 生産設備の Lv を1つ上げる。足りなければ残りの額を知らせる (以前は黙って何も起きなかった)。</summary>
        private void LevelUpFacility(GameState s, int cell, PlacedFacility fac)
        {
            double upCost = FactorySim.FacilityLevelUpCost(fac);
            if (!FactorySim.TryLevelUp(s, cell))
            {
                ShowBanner($"クレジットが足りない: 強化 {NumFormat.Jp(upCost)} Cr (あと {NumFormat.Jp(Math.Ceiling(upCost - s.Credits))} Cr)", 2.5f);
                Sound(Sfx.Fail);
                return;
            }
            _gridDirty = true;
            Sound(Sfx.Purchase);
            ShowBanner($"{FacilityDisplayName(fac)}を Lv{fac.Level} に強化した (-{NumFormat.Jp(upCost)} Cr。生産 +100%/Lv)", 2f);
            RefreshInfo();
        }

        /// <summary>
        /// レシピ切替チップ。切替は有料: 新レシピの現在価格と支払済み額の差額を払う
        /// (安い既定レシピで置いてから切り替える価格すり抜けを防ぐ)。払った額・足りない額をバナーで知らせる
        /// (第9弾レビュー: 以前は黙ってクレジットが減るか、足りなければ黙って何も起きなかった)。
        /// </summary>
        private void SwitchRecipe(GameState s, PlacedFacility fac, ResourceId to)
        {
            if (to == fac.Recipe) return;
            double newPrice = FactorySim.FacilityCost(fac.Kind, to, FactorySim.CountOwned(s, fac.Kind, to));
            double charge = Math.Max(0, newPrice - fac.PaidAmount);
            string name = ResourceCatalog.All[to].Name;
            if (s.Credits < charge)
            {
                ShowBanner($"クレジットが足りない: 「{name}」への切替 {NumFormat.Jp(charge)} Cr (あと {NumFormat.Jp(Math.Ceiling(charge - s.Credits))} Cr。新しいレシピの価格との差額)", 3f);
                Sound(Sfx.Fail);
                return;
            }
            s.Credits -= charge;
            fac.PaidAmount += charge;
            fac.Recipe = to;
            _gridDirty = true;
            Sound(Sfx.Purchase);
            ShowBanner(charge > 0
                ? $"レシピを「{name}」に切り替えた (-{NumFormat.Jp(charge)} Cr: 新しいレシピの価格との差額)"
                : $"レシピを「{name}」に切り替えた (追加の支払いなし)", 2.5f);
            RefreshInfo();
        }

        /// <summary>
        /// 設備を撤去する (撤去ボタン・右クリック共通)。返金は「実際に払った額」の50%
        /// (レシピ切替で返金が増える抜け道を塞ぐ)。戻り値は返金額 (設備が無ければ -1)。
        /// </summary>
        private double RemoveFacility(int cell)
        {
            var s = State;
            if (s == null || !s.Facilities.TryGetValue(cell, out var fac)) return -1;
            double refund = fac.PaidAmount / 2;
            s.Credits += refund;
            s.Facilities.Remove(cell);
            Ornaments.ReleaseCell(s, cell); // 付いていた装飾品は手持ちに戻し、このマスのブーストは終える
            if (_selectedCell == cell) _selectedCell = -1;
            _gridDirty = true;
            RefreshInfo();
            return refund;
        }

        // ---------------- HUD / 資源 ----------------

        private void RefreshHud()
        {
            var s = State;
            if (s == null) return;
            // ヘッダー: 「惑星工場長」(固定) の右に惑星名、右端にクレジット・星のかけら・開拓データ (文言は従来の右カラムと同じ)
            SetTextIfChanged(_planetText, PlanetSetup.DisplayName(s.PlanetIndex));
            RefreshBackdrop(s.PlanetIndex);
            SetTextIfChanged(_creditsText, $"{NumFormat.Jp(s.Credits)} Cr");
            SetTextIfChanged(_starsText, $"★{NumFormat.Jp(s.StarFragments)}");
            SetTextIfChanged(_frontierText, $"開拓データ {NumFormat.Jp(s.FrontierData)}");
            if (_devGaugeFill != null)
            {
                float dev = Mathf.Clamp01((float)FactorySim.DevelopmentRate(s));
                _devGaugeFill.anchorMax = new Vector2(dev, 1f);
                bool showFill = dev >= 0.005f; // 0% のときは角丸の点が残らないように消す
                if (_devGaugeFill.gameObject.activeSelf != showFill) _devGaugeFill.gameObject.SetActive(showFill);
            }
            SetTextIfChanged(_devText, DevelopmentText(s));
            SetTextIfChanged(_devPctText, $"{FactorySim.DevelopmentRate(s) * 100:F0}<size=55%>%</size>");
            if (_milestoneText != null) _milestoneText.text = Milestones.NextLine(s);
            RefreshReward(s);
            bool can = FactorySim.CanEscape(s);
            // 一括整備は組立機の解放 (部品500個生産) 後にだけ出す
            if (_maintainAllButton != null)
                _maintainAllButton.gameObject.SetActive(s.TotalPartsProduced >= FactorySim.AssemblerUnlockParts);
            _escapeButton.interactable = can;
            if (Time.time > _escapeArmUntil) // 確認メッセージ表示中は上書きしない
                _escapeLabel.text = can ? $"脱出する (開拓データ +{NumFormat.Jp(FactorySim.EscapeGainPreview(s))})" : "脱出する (船の完成で解放)";
        }

        /// <summary>
        /// 船の完成度と必要数の内訳。惑星専用部品はその側の従来部品の下に「＋」で並べる
        /// (例: 船体パネル 6000/1.34万 の下に ＋耐寒船体パネル 1500/5760)。必要数に届いた項目は色を変える。
        /// 完成度 (ゲージと %) は内訳の合算。
        /// </summary>
        private const string DimTextHex = "#93A8B4"; // DimTextColor (UiSkin.SubText) と同じ色

        private static string DevelopmentText(GameState s)
        {
            // 右カラム「出荷状況」のカード: 1行目に見出しと製品の出荷数、その下に船の部品の 出荷数/必要数
            // (完成度の % は下の「船の完成度」のカードに大きく出す)
            var sb = new System.Text.StringBuilder();
            sb.Append($"<b><color=#8FE8E2>出荷状況</color></b>   <color={DimTextHex}>製品の出荷</color> <b>{NumFormat.Jp(s.TotalShippedProducts)}</b> 個");
            foreach (var part in FactorySim.ShipRequirementBreakdown(s))
            {
                string line = $"{ResourceCatalog.All[part.Part].Name} {NumFormat.Jp(part.Shipped)}/{NumFormat.Jp(part.Need)}";
                if (FactorySim.IsExclusivePart(part.Part)) line = "  ＋" + line;
                // 内訳は完成度の補足なので、小さめ・淡い色で一歩引かせる (済んだ行は従来どおり青緑)
                sb.Append('\n').Append(part.Done ? $"<size=85%><color=#8FD6CF>{line}</color></size>" : $"<size=85%><color={DimTextHex}>{line}</color></size>");
            }
            return sb.ToString();
        }

        private void RefreshResources(bool force = false)
        {
            var s = State;
            if (s == null) return;
            if (_keepLabel != null) _keepLabel.text = $"自動売却の残量: {NumFormat.Jp(s.AutoSellKeepDefault)}";
            // 初回だけ行を構築し、以降は数値だけ更新する
            if (_resourceLabels.Count == 0 || force)
            {
                if (_resourceLabels.Count > 0 && !force) return;
                // 見出しと残量行以外の既存行を消す
                var toRemove = new List<GameObject>();
                for (int i = 0; i < _resourceList.childCount; i++) toRemove.Add(_resourceList.GetChild(i).gameObject);
                foreach (var go in toRemove) Destroy(go);
                _resourceLabels.Clear();
                _autoSellButtons.Clear();
                _rateLabels.Clear();
                _catalogOrder.Clear();

                int orderIdx = 0;
                foreach (var def in ResourceCatalog.All.Values)
                {
                    _catalogOrder[def.Id] = orderIdx++;
                    var row = new GameObject("Row");
                    row.transform.SetParent(_resourceList, false);
                    // 行は角丸のカード (アイコン・名前・大きな所持数・右に ±/秒、売却ボタンもカードの中)
                    var rowBg = row.AddComponent<Image>();
                    UiSkin.StyleCard(rowBg);
                    rowBg.raycastTarget = false;
                    row.AddComponent<LayoutElement>().minHeight = 56; // 変更前 36 (名前と所持数の2行)
                    var hl = row.AddComponent<HorizontalLayoutGroup>();
                    hl.spacing = 6; hl.childForceExpandHeight = false; hl.childForceExpandWidth = false;
                    hl.childAlignment = TextAnchor.MiddleLeft;
                    var resIcon = IconLibrary.Resource(def.Id);
                    hl.padding = resIcon != null ? new RectOffset(50, 8, 4, 4) : new RectOffset(12, 8, 4, 4);
                    var label = MakeText(row.transform, "", 24);
                    label.enableAutoSizing = true; // 長い数値でも折り返さず縮める
                    label.fontSizeMin = 12;
                    label.fontSizeMax = 24;
                    label.lineSpacing = -8;
                    label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
                    _resourceLabels[def.Id] = label;
                    // ±/秒 (増えていれば緑の↑、減っていれば赤の↓)
                    var rateLabel = MakeText(row.transform, "", 15, TextAlignmentOptions.MidlineRight);
                    rateLabel.textWrappingMode = TextWrappingModes.NoWrap;
                    rateLabel.fontStyle = FontStyles.Bold;
                    rateLabel.enableAutoSizing = true;
                    rateLabel.fontSizeMin = 11;
                    rateLabel.fontSizeMax = 15;
                    var rle = rateLabel.gameObject.AddComponent<LayoutElement>();
                    rle.minWidth = rle.preferredWidth = 70;
                    _rateLabels[def.Id] = rateLabel;
                    if (resIcon != null)
                    {
                        // 資源アイコン (カードの左端・36px)。レイアウトの計算からは外して左の余白に置く
                        var ic = MakeImage(row.transform, "Icon", resIcon, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f));
                        var icrt = (RectTransform)ic.transform;
                        icrt.pivot = new Vector2(0, 0.5f);
                        icrt.sizeDelta = new Vector2(36, 36);
                        icrt.anchoredPosition = new Vector2(8, 0);
                        ic.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    }
                    // 製品は売却できない (開拓率に直結するため自動出荷専用)
                    if (def.Tier != ResourceTier.Product)
                    {
                        var captured = def.Id;
                        SetMinWidth(MakeButton(row.transform, "x10", CellColor, () => { SellWithSound(s, captured, 10); }, 15, RowButtonHeight), 40, false);
                        var sellAll = MakeButton(row.transform, "全部", CellColor, () =>
                        {
                            // 工場で使っている資源の全売却は確認を挟む (行の並べ替えで誤タップしやすいため)
                            bool usedByFactory = false;
                            foreach (var fk in s.Facilities.Values)
                                if (fk.Recipe.HasValue && ResourceCatalog.All[fk.Recipe.Value].Recipe.ContainsKey(captured))
                                { usedByFactory = true; break; }
                            if (usedByFactory && !(_sellAllArmed == captured && Time.time <= _sellAllArmUntil))
                            {
                                _sellAllArmed = captured;
                                _sellAllArmUntil = Time.time + 3f;
                                _bannerText = $"{ResourceCatalog.All[captured].Name}は工場で使用中。もう一度「全部」で本当に売る";
                                _bannerUntil = Time.time + 2f;
                                return;
                            }
                            _sellAllArmed = null;
                            SellWithSound(s, captured, s.Get(captured));
                        }, 15, RowButtonHeight);
                        SetMinWidth(sellAll, 46, false);
                        var autoBtn = MakeButton(row.transform, "自動", CellColor, () =>
                        {
                            if (s.AutoSellKeep.ContainsKey(captured)) s.AutoSellKeep.Remove(captured);
                            else s.AutoSellKeep[captured] = s.AutoSellKeepDefault;
                        }, 15, RowButtonHeight);
                        SetMinWidth(autoBtn, 60, false);
                        _autoSellButtons[def.Id] = autoBtn;
                    }
                }
            }
            // 表示更新: 在庫・±/秒・自動ボタンの状態。減っている資源は赤くして上へ寄せる
            var ordered = new List<ResourceDef>(ResourceCatalog.All.Values);
            ordered.Sort((a, b) =>
            {
                double ra = s.NetRates.TryGetValue(a.Id, out var va) ? va : 0;
                double rb = s.NetRates.TryGetValue(b.Id, out var vb) ? vb : 0;
                int ga = ra < -0.01 ? 0 : 1, gb = rb < -0.01 ? 0 : 1;
                if (ga != gb) return ga.CompareTo(gb);
                if (ga == 0 && ra != rb) return ra.CompareTo(rb);
                return _catalogOrder[a.Id].CompareTo(_catalogOrder[b.Id]);
            });
            // 並べ替えは5秒に1回まで (行が動いて誤タップするのを防ぐ)
            bool doSort = Time.time - _lastSortAt >= 5f;
            if (doSort) _lastSortAt = Time.time;
            int sibling = 0; // 一覧 (スクロールの中身) には資源の行だけが入っている
            foreach (var def in ordered)
            {
                double amount = s.Get(def.Id);
                double rate = s.NetRates.TryGetValue(def.Id, out var rv) ? rv : 0;
                var label = _resourceLabels[def.Id];
                // 名前は小さく淡く、所持数を大きく太く。±/秒は右に小さく (増えていれば緑の↑、減っていれば赤の↓)
                SetTextIfChanged(label, $"<size=62%><color={DimTextHex}>{def.Name}</color></size>\n<b>{NumFormat.Jp(amount)}</b>");
                label.color = rate < -0.01 ? UtilBad : TextColor;
                if (_rateLabels.TryGetValue(def.Id, out var rl))
                {
                    SetTextIfChanged(rl, Math.Abs(rate) < 0.05 ? ""
                        : rate < 0 ? $"{Glyph.Down}{rate:+0.0;-0.0}/s" : $"{Glyph.Up}{rate:+0.0;-0.0}/s");
                    rl.color = rate < 0 ? UtilBad : UiSkin.Green;
                }
                var rowGo = label.transform.parent.gameObject;
                if (doSort) rowGo.transform.SetSiblingIndex(sibling++);
                rowGo.SetActive(amount > 0 || def.Tier == ResourceTier.Raw);
                if (_autoSellButtons.TryGetValue(def.Id, out var ab))
                {
                    bool on = s.AutoSellKeep.ContainsKey(def.Id);
                    Tint(ab, on ? AccentTeal : CellColor);
                    ab.GetComponentInChildren<TextMeshProUGUI>().text = on ? "自動ON" : "自動";
                    UiSkin.SetSelected(ab, on); // 自動売却ONは色に加えて枠でも示す
                }
            }
        }

        // ---------------- アップグレード ----------------

        private void OpenUpgradePanel()
        {
            // パネルは同時に1枚だけ (装飾品パネルの上に重ねない)
            if (_ornamentPanel != null) _ornamentPanel.SetActive(false);
            CancelAttach(silent: true);
            HideTooltip();
            _upgradePanel.SetActive(true);
            _upgradePanel.transform.SetAsLastSibling();
            if (_tooltip != null) _tooltip.SetAsLastSibling();
            RefreshUpgradePanel(force: true);
            ScrollToTop(_upgradeScroll);
        }

        /// <summary>アップグレードパネルの1行分 (見出しなら Header = true)。</summary>
        private struct UpgradeRowSpec
        {
            public string Label, CostLabel;
            public bool Affordable, Header;
            public UnityEngine.Events.UnityAction OnBuy;
        }

        private readonly List<UpgradeRowSpec> _upgradeSpecs = new List<UpgradeRowSpec>();
        private string _upgradeSignature;

        /// <summary>
        /// アップグレードパネルを更新する。パネルを開いている間は 0.25 秒ごとに呼ばれるので、
        /// 表示内容 (文言・価格・買えるか) が変わったときだけ行を作り直す。
        /// 毎回作り直すと、押している途中のボタンが消えて押し損じが起きる。
        /// </summary>
        private void RefreshUpgradePanel(bool force = false)
        {
            var s = State;
            if (s == null) return;
            _upgradeSpecs.Clear();

            AddUpgradeRow($"タップ強化 Lv{s.TapPowerLevel} — 1タップ {NumFormat.Jp(TapSystem.TapPower(s))} 個",
                $"{NumFormat.Jp(TapSystem.TapPowerCost(s.TapPowerLevel))} Cr",
                s.Credits >= TapSystem.TapPowerCost(s.TapPowerLevel),
                () => { double c = TapSystem.TapPowerCost(s.TapPowerLevel); if (s.Credits >= c) { s.Credits -= c; s.TapPowerLevel++; } });

            int nextMulti = s.MultiTapLevel + 1;
            if (nextMulti <= 4)
            {
                long req = TapSystem.MultiTapRequirement(nextMulti);
                double cost = TapSystem.MultiTapCost(s.MultiTapLevel);
                AddUpgradeRow($"マルチタップ x{nextMulti + 1} — 累計タップ {s.TotalTaps}/{req}",
                    $"{NumFormat.Jp(cost)} Cr",
                    s.TotalTaps >= req && s.Credits >= cost,
                    () => { if (s.TotalTaps >= req && s.Credits >= cost) { s.Credits -= cost; s.MultiTapLevel++; } });
            }

            if (s.GridSize < FactorySim.GridSizeLimit)
            {
                double cost = FactorySim.GridExpandCost(s.GridSize);
                AddUpgradeRow($"グリッド拡張 {s.GridSize}x{s.GridSize} → {s.GridSize + 1}x{s.GridSize + 1} (新しい鉱脈が出る)",
                    $"{NumFormat.Jp(cost)} Cr",
                    s.Credits >= cost,
                    () =>
                    {
                        if (s.Credits < cost) return;
                        s.Credits -= cost;
                        s.GridSize++;
                        PlanetSetup.OnGridExpanded(s);
                        _gridDirty = true;
                    });
            }

            // 効果の説明は「いま → 次」(第9弾レビュー: 名前と Lv だけで、何が変わるのか分からなかった)
            AddStarRow(TapSystem.StarRateKey, "星のかけら率アップ", 3,
                lv => $"鉱脈タップで星のかけらが出る確率 {TapSystem.StarChanceAt(lv) * 100:0.##}% → {TapSystem.StarChanceAt(lv + 1) * 100:0.##}%");
            AddStarRow(TapSystem.StarCritKey, "クリティカル強化", 5,
                lv => $"クリティカルの倍率 x{TapSystem.CritMultiplierAt(lv):0.#} → x{TapSystem.CritMultiplierAt(lv + 1):0.#}");
            AddStarRow(TapSystem.StarProductionKey, "全体生産アップ", 8,
                lv => $"全設備の生産 +{TapSystem.StarProductionPerLevel * lv * 100:0}% → +{TapSystem.StarProductionPerLevel * (lv + 1) * 100:0}%");

            _upgradeSpecs.Add(new UpgradeRowSpec { Label = "開拓ツリー", Header = true });
            foreach (var node in FrontierTree.Nodes) AddTreeRow(node);

            var sig = new System.Text.StringBuilder();
            foreach (var r in _upgradeSpecs)
                sig.Append(r.Header ? 'H' : r.Affordable ? '1' : '0').Append(r.Label).Append('\t').Append(r.CostLabel).Append('\n');
            string signature = sig.ToString();
            if (!force && signature == _upgradeSignature) return;
            _upgradeSignature = signature;

            // 見出しと閉じるボタン以外を作り直す
            var toRemove = new List<GameObject>();
            for (int i = 0; i < _upgradeList.childCount; i++) toRemove.Add(_upgradeList.GetChild(i).gameObject);
            foreach (var go in toRemove) Destroy(go);
            foreach (var r in _upgradeSpecs)
            {
                if (r.Header) MakeText(_upgradeList, r.Label, 24);
                else BuildUpgradeRow(r);
            }
        }

        private void AddTreeRow(FrontierTree.Node node)
        {
            var s = State;
            int lv = FrontierTree.LevelOf(s, node.Id);
            double cost = FrontierTree.NextCost(s, node);
            string costLabel = cost < 0 ? "MAX" : $"開拓データ {NumFormat.Jp(cost)}";
            AddUpgradeRow($"【開拓】{node.Name} Lv{lv}/{node.MaxLevel} — {node.Description}",
                costLabel,
                cost >= 0 && s.FrontierData >= cost,
                () => { FrontierTree.TryBuy(s, node.Id); });
        }

        private void AddStarRow(string key, string name, double baseCost, Func<int, string> effect)
        {
            var s = State;
            int lv = TapSystem.StarLevel(s, key);
            double cost = baseCost * Mathf.Pow(2, lv);
            AddUpgradeRow($"{name} Lv{lv} — {effect(lv)}", $"★{NumFormat.Jp(cost)}",
                s.StarFragments >= cost,
                () => { if (s.StarFragments >= cost) { s.StarFragments -= cost; s.StarUpgrades[key] = lv + 1; } });
        }

        private void AddUpgradeRow(string label, string costLabel, bool affordable, UnityEngine.Events.UnityAction onBuy)
            => _upgradeSpecs.Add(new UpgradeRowSpec { Label = label, CostLabel = costLabel, Affordable = affordable, OnBuy = onBuy });

        private void BuildUpgradeRow(UpgradeRowSpec spec)
        {
            var row = new GameObject("UpgradeRow");
            row.transform.SetParent(_upgradeList, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 12; hl.childForceExpandHeight = false; // 変更前 8
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childForceExpandWidth = false; // 余った幅は説明文だけが使う (ボタンは固定幅)
            var text = MakeText(row.transform, spec.Label, 20);
            text.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            var onBuy = spec.OnBuy;
            var btn = MakeButton(row.transform, spec.CostLabel, spec.Affordable ? AccentTeal : CellColor,
                () =>
                {
                    var st = State;
                    double cr = st != null ? st.Credits : 0, stars = st != null ? st.StarFragments : 0, data = st != null ? st.FrontierData : 0;
                    onBuy();
                    Sound(Spent(cr, stars, data, st) ? Sfx.Purchase : Sfx.Fail);
                    RefreshUpgradePanel(force: true);
                }, 18, 44);
            SetMinWidth(btn, 220, flexible: false);
            btn.interactable = spec.Affordable;
        }

        // ---------------- その他 ----------------

        private void RefreshTutorial()
        {
            var s = State;
            if (s == null) return;
            // 脱出の説明は船が完成した瞬間に一度だけ割り込む (通常のステップより優先)。
            // TryTriggerEscapeTutorial はセーブ上の EscapeExplained を立てるので、
            // 表示中かどうかはこのクラスで持ち、「わかった」で閉じる。
            if (_escapeTutorialOpen || TutorialDirector.TryTriggerEscapeTutorial(s))
            {
                _escapeTutorialOpen = true;
                _tutorialBubble.SetActive(true);
                _tutorialText.text = TutorialDirector.Lines[TutorialStep.EscapeReady];
                _tutorialAckButton.gameObject.SetActive(true);
                return;
            }
            // 最後のステップを終えた瞬間に「基礎は以上」を一度だけ出す (以前は Done の文面が一度も表示されなかった)
            if (TutorialDirector.AdvanceIfComplete(s) && s.TutorialStep == TutorialStep.Done)
                QueueHint(TutorialDirector.Lines[TutorialStep.Done]);
            if (ShowHintIfAny(s)) return;
            var step = s.TutorialStep;
            if (step == TutorialStep.Done)
            {
                _tutorialBubble.SetActive(false);
                return;
            }
            _tutorialBubble.SetActive(true);
            _tutorialText.text = TutorialDirector.BubbleText(s); // 文面 + 進み具合 (例: 「(12/30回)」「(いま 12/30 Cr)」)
            _tutorialAckButton.gameObject.SetActive(step == TutorialStep.Welcome);
        }

        private void OnEscape()
        {
            var s = State;
            if (s == null) return;
            // 脱出はやり直しがきかないので2段階確認にする
            if (Time.time > _escapeArmUntil)
            {
                _escapeArmUntil = Time.time + 4f; // 文言が長いので読み切れる長さにする
                _escapeLabel.text = "本当に脱出？ 工場・在庫・クレジットはリセット (開拓データ・恒久強化・装飾品は残る)。もう一度タップで確定";
                return;
            }
            _escapeArmUntil = -1;
            double gained = FactorySim.Escape(s);
            if (gained > 0)
            {
                _selectedCell = -1;
                CancelAttach(silent: true); // 装飾品は Core が手持ちに戻している
                _gridDirty = true;
                bootstrap.SaveNow();
                // 着いた惑星の特徴を知らせる (以前は何も出ず、名前が変わるだけで新しい惑星の違いが分からなかった)
                ShowBanner(ArrivalText(s, gained), 8f, important: true);
                Sound(Sfx.Fanfare);
            }
        }

        /// <summary>脱出して着いた惑星の一言: 名前・生産の補正・専用部品・持ってきた開拓データ。</summary>
        internal static string ArrivalText(GameState s, double gained)
        {
            var sb = new System.Text.StringBuilder($"{Glyph.Sparkle} 惑星「{PlanetSetup.DisplayName(s.PlanetIndex)}」に着いた！ 開拓データ +{NumFormat.Jp(gained)}");
            string trait = PlanetSetup.TraitText(s.PlanetIndex);
            if (trait.Length > 0) sb.Append($"  /  この惑星: {trait}");
            var parts = new List<string>();
            var hull = PlanetSetup.ExclusiveHullPart(s.PlanetIndex);
            var rocket = PlanetSetup.ExclusiveRocketPart(s.PlanetIndex);
            if (hull.HasValue) parts.Add(ResourceCatalog.All[hull.Value].Name);
            if (rocket.HasValue) parts.Add(ResourceCatalog.All[rocket.Value].Name);
            if (parts.Count > 0) sb.Append($"  /  専用部品: {string.Join("・", parts)} (組立機で作る)");
            return sb.ToString();
        }
    }

    /// <summary>
    /// グリッドのドラッグを GameUI へ渡すだけの部品 (グリッドの親オブジェクトに付ける)。
    /// マスの Button はドラッグの受け手を持たないので、マスで始まったドラッグはこの部品に届く。
    /// ドラッグが始まるとボタンのクリックは EventSystem が取り消すので、タップと二重に動かない。
    /// 無効 (enabled = false) の間はドラッグの受け手にならない。
    /// </summary>
    internal sealed class GridDragPainter : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public Action<PointerEventData> Began;
        public Action<PointerEventData> Moved;
        public Action<PointerEventData> Ended;
        public Action Cancelled;

        public void OnBeginDrag(PointerEventData eventData) => Began?.Invoke(eventData);
        public void OnDrag(PointerEventData eventData) => Moved?.Invoke(eventData);
        public void OnEndDrag(PointerEventData eventData) => Ended?.Invoke(eventData);
        // ドラッグ中に無効になった (ベルト以外を選んだ・建設モードを切った) ときは OnEndDrag が来ないので、ここで終える
        private void OnDisable() => Cancelled?.Invoke();
    }
}

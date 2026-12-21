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
    ///   割り当てが無ければ Resources/Fonts/PixelMplus12-Regular.ttf から実行時に作る (GameUI.Font.cs)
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
        private const float HeaderHeight = 76f; // UI 修正 第3弾: 64 → 76 (スマホで読みやすく)
        private const float HeaderGap = 8f;
        private const float ColumnTop = EdgeGap + HeaderHeight + HeaderGap;
        private const float ColumnGap = 8f;    // カラムの内側 (隣のカラムとの間は 画面幅の1% + 2倍これ。1920 幅で 27 → 35)
        private const int PanelPad = 16;       // 3カラムの内側
        private const int OverlayPad = 24;     // アップグレード・装飾品・レポートの内側
        // グリッドのマスの間と外周 (変更前 6 / 12)
        // グリッドの上端を中央カラムの見出し (「工場グリッド」) の分だけ下げる
        private const float GridTopInset = 56f; // ステージのタブの高さぶん (UI 修正 第3弾: タブ 40 → 52)
        // 中央の下の操作パネル (パレット・情報・レシピ) の上端 (中央カラムの高さに対する比)。その上がフィールドの見える窓
        // 下の操作パネルの高さ (UI 修正 第3弾: 中央カラムの 30% → 固定の高さ。縦の短いスマホでパレットのボタンが潰れていた)。
        // 中身は上から パレット 84・選んだマスの情報 52・レシピ 88 (+ 上下の余白)
        private const float CenterDockHeight = 248f;
        private const int GridSpacing = 8;
        private const int GridPad = 16;
        // 資源の行のボタンの高さ (変更前 26 → 28 → 40 (UI 修正 第2弾)。第4弾で資源リストを大きくして 46)
        private const float RowButtonHeight = 46f;
        private const float RowButtonFont = 20f;   // 行のボタンの文字 (変更前 15 → 18)
        private const float ResourceRowHeight = 86f; // 資源の行の高さ (変更前 56 → 72)
        private const float ResourceIconSize = 54f;  // 資源の行のアイコン (変更前 36 → 44)
        private const float UpgradeBuyHeight = 60f;  // アップグレード画面の購入ボタンの高さ (変更前 44)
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

        private const string TutorialVeinFrameName = "TutorialVeinFrame";
        private static readonly Color TutorialVeinColor = new Color(1f, 0.92f, 0.55f, 1f); // 吹き出しと同じ系統の黄色
        private readonly Dictionary<FacilityKind, Button> _paletteButtons = new Dictionary<FacilityKind, Button>();
        private Button _buildModeButton;
        private RectTransform _devGaugeFill;
        private TextMeshProUGUI _milestoneText;
        private ScrollRect _rightScroll;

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
            // 収取場所のたまっている数 (精錬・加工・組立のマスだけ。GameUI.Collection.cs)
            public GameObject StockBadge;
            public TextMeshProUGUI StockText;
            // 見える窓の外では薄くして押せなくする (GameUI.Field.cs の UpdateCellWindowMask)
            public CanvasGroup WindowGroup;
            public bool InsideWindow = true;
        }
        private readonly Dictionary<ResourceId, TextMeshProUGUI> _resourceLabels = new Dictionary<ResourceId, TextMeshProUGUI>(); // 所持数 (大きく太く)
        private readonly Dictionary<ResourceId, TextMeshProUGUI> _resourceNames = new Dictionary<ResourceId, TextMeshProUGUI>();  // 名前と ±/秒 (小さく淡く)
        private readonly Dictionary<ResourceId, GameObject> _resourceRows = new Dictionary<ResourceId, GameObject>();

        private void Awake()
        {
            // 新核の見本 (?core=2&core2demo=1) では旧核の画面を作らない (Start・Update も呼ばれない)。画面は LineGame が出す。
            // ?core=2 だけなら、タイトルはこの画面で出し、「はじめから」「続きから」で LineGame へ渡す (Issue #68)
            if (LineEntry.Requested && LineEntry.Demo)
            {
                enabled = false;
                return;
            }
            // インスペクターで繋ぎ忘れても動くよう、シーンの GameBootstrap を自分で探す (見つからなければ Start で画面に出す)
            if (bootstrap == null) bootstrap = FindBootstrap();
            // fontAsset が未割り当てなら Resources の日本語フォントから実行時に作る (GameUI.Font.cs)
            EnsureFontAsset();
        }

        /// <summary>
        /// 新核の画面から「タイトルへ戻る」(Issue #60。GameBootstrap.ResumeFromLineGame から)。起動時に ?core=2 で止めていたので、
        /// Awake でしなかった準備をして動かす (Start がここで初めて呼ばれ、タイトル画面を作る)。
        /// </summary>
        public void ResumeAfterLineGame(GameBootstrap boot)
        {
            if (enabled) return;
            if (bootstrap == null) bootstrap = boot != null ? boot : FindBootstrap();
            EnsureFontAsset();
            if (_titleRoot != null) // タイトルから新核へ入っていた: 隠した画面を戻し、次のフレームでタイトルを出し直す
            {
                ShowOwnCanvas(true);
                _shownSession = ScreenNone;
            }
            enabled = true;
        }

        /// <summary>
        /// ?core=2 のタイトルから新核の画面へ (Issue #68)。この画面 (タイトル・本編・縦画面の覆い) を隠して止め、
        /// GameBootstrap に新核を始めてもらう。戻るときは ResumeAfterLineGame。
        /// </summary>
        private void EnterLineGameFromTitle(int slot, bool newGame)
        {
            if (bootstrap == null) return;
            CloseSlotPanel();
            CloseSharedPanels();
            if (_titleRoot != null) _titleRoot.SetActive(false);
            if (_gameRoot != null) _gameRoot.SetActive(false);
            ShowOwnCanvas(false);
            enabled = false;
            bootstrap.EnterLineGame(slot, newGame);
        }

        /// <summary>この画面の Canvas を出す・隠す (新核の画面と重ねない)。縦画面の覆いは新核の画面が自分で持たないので、出すときだけ戻す。</summary>
        private void ShowOwnCanvas(bool show)
        {
            if (_canvas != null) _canvas.enabled = show;
            if (!show && _portraitLock != null) _portraitLock.SetActive(false);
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
            // 縦画面の「横画面専用」表示はタイトルより先に用意し、最初のフレームから被せる (GameUI.Portrait.cs)
            BuildPortraitLock();
            UpdatePortraitLock();
            StartViewportWatch(); // スマホのページのずれを戻す見張りと、sizelog=1 の記録 (GameUI.Portrait.cs)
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
            UpdatePortraitLock(); // 縦長なら操作を止めるオーバーレイを出す。時間 (工場・保存) は止めない (GameUI.Portrait.cs)
            UpdateSizeLog();      // URL に sizelog=1 のときだけ: 大きさと指の位置の記録 (GameUI.Portrait.cs)
            if (bootstrap == null) return;
            SyncScreen();         // タイトル ↔ 本編の切り替え (GameUI.Title.cs)
            UpdateProbe();        // 確かめ用の窓口 (URL に touchprobe=1 のときだけ。GameUI.Probe.cs)
            var s = State;
            if (s == null)
            {
                UpdateTitle();    // タイトル画面: 確認待ちの時間切れと Esc / 戻る
                return;
            }

            HandlePcInput(s);     // キー・マウス (PC 向け。タッチ端末では何も起きない)
            HandlePinch();        // 2本指のピンチでズーム (GameUI.Field.cs)
            HandleTreePinch();    // アップグレードのツリーを開いている間のピンチ (GameUI.UpgradeTree.cs)
            UpdatePickaxe(s);     // ピッケルの長押し・Space (GameUI.Field.cs)
            UpdateTutorialFocus(s); // チュートリアルの次の操作対象を光らせる (GameUI.TutorialFocus.cs)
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
                CheckFieldGrowth(s); // 鉱石の解放で広がったら作り直して光らせる (GameUI.Field.cs)
                if (_gridDirty) RebuildGrid();
                else RefreshCellLabels();
                RefreshStageTabs(s);
                RefreshPickaxeButton(s);
                RefreshBeltPalette(s); // ベルト輸送を解放したらパレットに「ベルト」を出す (GameUI.Collection.cs)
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
            tmp.fontSize = ConsoleSkin.PixelSize(size);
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
        private Transform MakeHeading(Transform parent, Sprite icon, string text, float rightInset = 0f, float height = 34f)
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
            le.minHeight = height;
            le.preferredHeight = height;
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
            le.minHeight = le.preferredHeight = 56;
            var text = MakeText(chip.transform, "", 30, TextAlignmentOptions.Center);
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

        /// <summary>
        /// スマホ・タブレット (モバイルのブラウザ) で UI 全体を大きくする倍率 (UI 修正 第3弾)。
        /// 横向きのスマホは CSS で幅 730〜960px しかなく、基準の 1920 幅のままだと 0.4〜0.5 倍に縮んで文字が 8px 前後になる。
        /// 倍率を上げるほどフィールドの見える窓 (縦) が狭くなるので、文字・ボタンを読める・押せる大きさにする最小限にとどめる。
        /// </summary>
        private const float MobileUiScale = 1.15f;

        private static float UiScale()
        {
            float k = Application.isMobilePlatform ? MobileUiScale : 1f;
            // 確かめ用 (URL に touchprobe=1 があるときだけ): uiscale=1.0 などで倍率を上書きして前後を比べる
            string url = Application.absoluteURL ?? "";
            if (url.IndexOf("touchprobe=1", StringComparison.Ordinal) >= 0)
            {
                int i = url.IndexOf("uiscale=", StringComparison.Ordinal);
                if (i >= 0)
                {
                    int j = i + "uiscale=".Length, e = j;
                    while (e < url.Length && (char.IsDigit(url[e]) || url[e] == '.')) e++;
                    if (float.TryParse(url.Substring(j, e - j), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out var v) && v >= 0.5f && v <= 2f)
                        k = v;
                }
            }
            return k;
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
                // スマホ・タブレットでは基準の幅を狭めて、UI 全体を UiScale() 倍に大きくする (UI 修正 第3弾)
                float k = UiScale();
                ((CanvasScaler)cgo.GetComponent<CanvasScaler>()).referenceResolution = new Vector2(1920f / k, 1080f / k);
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

            // 本体: ヘッダー・フィールド・3カラム。チュートリアルの吹き出しを出している間は、吹き出しの高さだけ下にずらす
            // (吹き出しは画面の最上段。UI 修正 第2弾。ApplyBodyInset)。吹き出しと惑星名の入力 (全面の暗幕) は _gameRoot の直下に置く
            var body = new GameObject("Body", typeof(RectTransform));
            body.transform.SetParent(root, false);
            _body = (RectTransform)body.transform;
            SetAnchors(_body, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var overlayRoot = root;
            root = body.transform;

            // フィールド (採掘場のマス) は画面全体に敷き、左右カラム・ヘッダー・下のパレットはその上に重ねる (UI 修正 第2弾)。
            // パネルの部分はパネルの Image がタップを受けるので、隠れたマスは押せない。ドラッグでパン、ピンチ・ホイールでズーム (GameUI.Field.cs)
            var viewport = BuildFieldViewport(root, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            // タップの数字・マスの光の層 (フィールドと同じ範囲。パネルより奥なので、隠れたマスの演出はパネルの下に出る)
            BuildFxLayer(root, viewport);

            // ヘッダーバー (全幅1本): 左に惑星アイコン + ゲーム名 (GameBrand.Name) + 区切り + 惑星名、右にクレジット・星のかけら・開拓データ。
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
            pile.minWidth = pile.preferredWidth = 52;
            pile.minHeight = pile.preferredHeight = 52;
            var logo = MakeText(header.transform, GameBrand.Name, 34);
            logo.fontStyle = FontStyles.Bold;
            logo.color = UiSkin.Orange;
            logo.characterSpacing = 4;
            logo.raycastTarget = false;
            var divider = MakeImage(header.transform, "Divider", null, new Color(UiSkin.Teal.r, UiSkin.Teal.g, UiSkin.Teal.b, 0.8f),
                Vector2.zero, Vector2.zero, preserveAspect: false);
            var dle = divider.gameObject.AddComponent<LayoutElement>();
            dle.minWidth = dle.preferredWidth = 2;
            dle.minHeight = dle.preferredHeight = 44;
            _planetText = MakeText(header.transform, "", 30);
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
            _leftColumn = left;
            SetAnchors((RectTransform)left.transform, new Vector2(0, 0), new Vector2(0.24f, 1), new Vector2(EdgeGap, EdgeGap), new Vector2(-ColumnGap, -ColumnTop));
            UiSkin.StylePanel(left, PanelColor, SidePanelAlpha);
            MakeHeading(left.transform, IconLibrary.Resource(ResourceId.IronOre), "資源リスト", CollapseButtonWidth + 8f, CollapseButtonHeight);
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
            _keepLabel = MakeText(keepRow.transform, "", 18);
            _keepLabel.color = DimTextColor; // 設定値の表示は一歩引かせる (ボタンはそのまま)
            SetMinWidth(MakeButton(keepRow.transform, "残量変更", CellColor, CycleAutoSellKeep, RowButtonFont, RowButtonHeight), 108, false);
            // 資源の行はスクロールする一覧に入れる (中盤は28行ほどになり、縦に収まらない)。見出しと残量の行は固定
            _resourceList = MakeScrollList(left.transform, 6, out _); // 行の間 (変更前 4)

            // 中央カラム: 地のパネルは無く (下のフィールドが見える)、上端のステージのタブ・ピッケルのボタン・下の操作パネルだけを置く。
            // 自身は Graphic を持たないので、タブとパネルの間 (フィールドが見える窓) のタップはフィールドに届く
            var center = new GameObject("CenterColumn", typeof(RectTransform));
            center.transform.SetParent(root, false);
            _centerColumn = center;
            SetAnchors((RectTransform)center.transform, new Vector2(0.25f, 0), new Vector2(0.74f, 1), new Vector2(ColumnGap, EdgeGap), new Vector2(-ColumnGap, -ColumnTop));
            // 上端はステージのタブ (採掘 / 精錬 / 加工 / 組立。右上の「演出 ON/OFF」のボタンの手前まで)。フェーズ2
            BuildStageTabs(center.transform);
            AddFxToggle(center.transform); // 右上の「演出 ON/OFF」(GameUI.Juice.cs)
            // フィールドの「見える窓」: タブと下の操作パネルの間。ズームの範囲・初期の大きさ・パンの範囲はこの枠で決める (GameUI.Field.cs)
            BuildFieldFocus(center.transform, Vector2.zero, new Vector2(1, 1),
                new Vector2(PanelPad, CenterDockHeight + 4f), new Vector2(-PanelPad, -GridTopInset - 8f));
            // 下の操作パネル (パレット・選んだマスの情報・レシピ)。ここは地のパネルを敷く (文字を読みやすく、下のマスを押させない)
            var dock = MakePanel(center.transform, PanelColor);
            dock.name = "CenterDock";
            SetAnchors((RectTransform)dock.transform, Vector2.zero, new Vector2(1, 0), Vector2.zero, new Vector2(0, CenterDockHeight));
            UiSkin.StylePanel(dock, PanelColor, CenterPanelAlpha);
            BuildPickaxeButton(center.transform);     // 見える窓の右下に重ねるピッケルのボタン

            // パレット (設備の選択)
            var palette = new GameObject("Palette");
            palette.transform.SetParent(dock.transform, false);
            var palLayout = palette.AddComponent<HorizontalLayoutGroup>();
            palLayout.spacing = 9; palLayout.padding = new RectOffset(PanelPad, PanelPad, 8, 8); // 変更前 6 / (12,12,6,6)
            SetAnchors((RectTransform)palette.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -88f), new Vector2(0, -4f));
            _buildModeButton = MakeButton(palette.transform, "建設モード", CellColor, ToggleBuildMode, 18);
            AddPaletteButton(palette.transform, "採掘機", FacilityKind.Miner);
            AddPaletteButton(palette.transform, "精錬炉", FacilityKind.Smelter);
            AddPaletteButton(palette.transform, "加工機", FacilityKind.Processor);
            AddPaletteButton(palette.transform, "組立機", FacilityKind.Assembler);
            // フェーズ2: ポートは中央に固定。UI 修正 第3弾: ベルトは「ベルト輸送」を解放してから出す (RefreshBeltPalette)
            AddPaletteButton(palette.transform, "ベルト", FacilityKind.Belt);
            _paletteButtons[FacilityKind.Belt].gameObject.SetActive(false);

            // 選択中セルの情報 + レシピ切替
            _infoText = MakeText(dock.transform, "", 20);
            SetAnchors((RectTransform)_infoText.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(PanelPad, -140f), new Vector2(-PanelPad, -88f));
            // 長い説明 (選んだ設備の状態・収取場所の数) も2行に収まるよう、文字を自動で縮める
            _infoText.enableAutoSizing = true;
            _infoText.fontSizeMin = 14;
            _infoText.fontSizeMax = ConsoleSkin.PixelSize(20);
            var chips = new GameObject("RecipeChips");
            chips.transform.SetParent(dock.transform, false);
            var chipLayout = chips.AddComponent<HorizontalLayoutGroup>();
            chipLayout.spacing = 9; chipLayout.padding = new RectOffset(PanelPad, PanelPad, 8, 8); // 変更前 6 / (12,12,6,6)
            _recipeChips = chips.transform;
            SetAnchors((RectTransform)chips.transform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -232f), new Vector2(0, -144f));

            // 右カラム: ステータス。モックの流れ (出荷状況 → 船の完成度 → 次の目標 → ごほうびゲージ → 脱出 → アップグレード) に並べ、
            // 一括整備・装飾品はその下、バージョンと設定・実績・タイトルに戻るは下端
            var right = MakePanel(root, PanelColor);
            _rightColumn = right;
            SetAnchors((RectTransform)right.transform, new Vector2(0.75f, 0), new Vector2(1, 1), new Vector2(ColumnGap, EdgeGap), new Vector2(-EdgeGap, -ColumnTop));
            UiSkin.StylePanel(right, PanelColor, SidePanelAlpha);
            var rightLayout = right.AddComponent<VerticalLayoutGroup>();
            rightLayout.padding = new RectOffset(PanelPad, PanelPad, PanelPad + 2, PanelPad);
            // 21:9 (基準の高さ 810) でも全部が収まるよう、ヘッダーに移した2行の分だけ行の間を詰めた (変更前 12)
            // UI 修正 第2弾: アップグレードのボタンを 16 高くした分、行の間を 8 → 6 に詰めて吸収する
            rightLayout.spacing = 6;
            rightLayout.childForceExpandHeight = false;
            MakeHeading(right.transform, IconLibrary.Resource(ResourceId.RocketPart), "ステータス", CollapseButtonWidth + 8f, CollapseButtonHeight);
            // UI 修正 第3弾: 中身 (出荷状況〜装飾品) はスクロールする一覧に入れる。文字とゲージを大きくしても、
            // 縦の短い画面 (21:9 のスマホ) で下の行が切れない。下端の設定・実績・タイトルに戻るは一覧の外で固定
            var rightBody = MakeScrollList(right.transform, 6, out _rightScroll);
            // 出荷状況: 見出し + 製品の出荷数 (1行) と、船の部品の 出荷数/必要数 (惑星専用部品は「＋」で下に)
            var ship = MakeCard(rightBody, 4);
            _devText = MakeText(ship, "", 20);
            _devText.raycastTarget = false;
            // 船の完成度: 大きな % とティール → オレンジのゲージ (「完成まで◯分」は出さない)
            var dev = MakeCard(rightBody, 6);
            var devRow = new GameObject("DevRow", typeof(RectTransform));
            devRow.transform.SetParent(dev, false);
            var drl = devRow.AddComponent<HorizontalLayoutGroup>();
            drl.childAlignment = TextAnchor.LowerLeft;
            drl.childControlWidth = true;
            drl.childControlHeight = true;
            drl.childForceExpandWidth = false;
            drl.childForceExpandHeight = false;
            var devLabel = MakeText(devRow.transform, "船の完成度", 23);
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
            gaugeLe.minHeight = 28; // UI 修正 第3弾: 18 → 28
            gaugeLe.preferredHeight = 28;
            var gaugeFill = MakePanel(gauge.transform, Color.white);
            var gfi = gaugeFill.GetComponent<Image>();
            gfi.sprite = UiSkin.GradientSprite("dev", UiSkin.Teal, new Color(0.62f, 0.82f, 0.54f), UiSkin.Orange);
            gfi.raycastTarget = false;
            _devGaugeFill = (RectTransform)gaugeFill.transform;
            SetAnchors(_devGaugeFill, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1));
            // 中間目標 (1行。次の目標と残り)
            _milestoneText = MakeText(rightBody, "", 20);
            _milestoneText.color = new Color(1f, 0.92f, 0.55f);
            // いちばん長い文言 (「目標 5/7: 製品2,600個の出荷まで あと 2,600 個  ★2」) はプロトタイプで枠の 93%。
            // フォントの差で折り返さないよう、1行のまま縮める (第8弾レビュー)
            FitOneLine(_milestoneText, 14, 20);
            // ごほうびゲージ (満タンのときだけボタンが出る。GameUI.Ornaments.cs)
            BuildRewardUI(rightBody);
            _escapeButton = MakeButton(rightBody, "脱出する", AccentOrange, OnEscape, 26, 68);
            _escapeLabel = _escapeButton.GetComponentInChildren<TextMeshProUGUI>();
            _escapeLabel.fontStyle = FontStyles.Bold;
            // 確認中の長い文言 (3行ほど) もボタンの高さに収まるよう、文字を自動で縮める
            _escapeLabel.enableAutoSizing = true;
            _escapeLabel.fontSizeMin = 12;
            _escapeLabel.fontSizeMax = ConsoleSkin.PixelSize(26);
            // アップグレード (UI 修正 第2弾でスマホの指で押しやすく。変更前 文字 20 / 高さ 48)
            _upgradeButton = MakeButton(rightBody, $"{Glyph.Up} アップグレード", AccentTeal, OpenUpgradePanel, 26, 64);
            // 一括整備 (組立機の解放後に表示される後半の手間対策)
            _maintainAllButton = MakeButton(rightBody, "一括整備", CellColor, () =>
            {
                if (State == null) return;
                int n = FactorySim.MaintainAll(State);
                _bannerText = n > 0 ? $"{n} 基を整備した (上限まで満タン)" : "全部整備済みだよ";
                _bannerUntil = Time.time + 2f;
            }, 22, 56);
            BuildOrnamentButton(rightBody); // ◆ 装飾品 (GameUI.Ornaments.cs)
            // 右カラムの下端: バージョン表示と「設定」「実績」「タイトルに戻る」(GameUI.Settings.cs)
            BuildSettingsFooter(right.transform);

            // アップグレード画面 (オーバーレイ)。第4弾でツリー画面にした (GameUI.UpgradeTree.cs)。開拓ツリーは同じ画面のタブ
            BuildUpgradePanel(root);

            // チュートリアルの吹き出し: 画面の最上段 (ヘッダーより上) に全幅で固定する (UI 修正 第2弾。変更前はヘッダーの下で中央カラムの上)。
            // 出している間は本体 (ヘッダー・フィールド・3カラム) を吹き出しの高さだけ下げる (ApplyBodyInset)。
            // 下を塞がないよう、吹き出しはタップを素通しにし、「わかった」だけを押せるようにする (末尾で設定)
            _tutorialBubble = MakePanel(overlayRoot, new Color(0.98f, 0.85f, 0.55f));
            SetAnchors((RectTransform)_tutorialBubble.transform, new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(EdgeGap, -(EdgeGap + TutorialBubbleHeight)), new Vector2(-EdgeGap, -EdgeGap));
            UiSkin.StylePanel(_tutorialBubble, new Color(0.98f, 0.85f, 0.55f), 1f);
            _tutorialText = MakeText(_tutorialBubble.transform, "", 20);
            _tutorialText.color = new Color(0.15f, 0.12f, 0.08f);
            // 長いステップ (脱出・整備の説明は3行ほど) も吹き出しに収まるよう、文字を自動で縮める
            _tutorialText.enableAutoSizing = true;
            _tutorialText.fontSizeMin = 14;
            _tutorialText.fontSizeMax = ConsoleSkin.PixelSize(20);
            SetAnchors((RectTransform)_tutorialText.transform, Vector2.zero, Vector2.one, new Vector2(20, 8), new Vector2(-(TutorialAckWidth + 32), -8));
            _tutorialAckButton = MakeButton(_tutorialBubble.transform, "わかった", AccentTeal, () =>
            {
                // 脱出の説明 (割り込み) を出しているときは、それを閉じるだけ
                if (_escapeTutorialOpen) { _escapeTutorialOpen = false; return; }
                if (CloseHint()) return; // 一度だけの案内を閉じる
                if (State != null) State.TutorialAcknowledged = true;
            }, 18);
            SetAnchors((RectTransform)_tutorialAckButton.transform, new Vector2(1f, 0.15f), new Vector2(1f, 0.85f), new Vector2(-(TutorialAckWidth + 16), 0), new Vector2(-16, 0));
            _tutorialAckLabel = _tutorialAckButton.GetComponentInChildren<TextMeshProUGUI>();
            MakeTapThrough(_tutorialBubble, _tutorialAckButton.transform);
            // 左右カラムの折りたたみ (▽/△)。開閉の状態は PlayerPrefs に持つ (GameUI.Columns.cs)
            BuildColumnToggles(root);
            // ヘッダーの惑星名をタップで命名 (GameUI.PlanetName.cs)
            BuildPlanetNameUI(overlayRoot);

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
            if (kind == FacilityKind.Belt && (State == null || !State.BeltTransport)) return; // 解放前 (数字キーの 5)
            _paletteKind = kind;
            CancelAttach(silent: true); // 装飾品の装着モードは抜ける
            _buildMode = true; // パレットを選んだら建設モードに入る
            _selectedCell = -1;
            // その設備を置くステージへ切り替える (採掘機なら採掘場、精錬炉なら精錬…)
            var stage = Board.StageFor(kind);
            if (stage.HasValue && stage.Value != _stage) SwitchStage(stage.Value, false);
            if (kind == FacilityKind.Belt && !Belts.AllowedOn(_stage)) SwitchStage(Stage.Smelting, false); // ベルトは採掘場以外
            // 価格と置き場所の案内 (選んだときだけ短く出す。ボタン・数字キー共通)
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

            // いま表示しているステージだけを作る (採掘場は解放数で広がる中央寄せの正方形、ほかは 8×8)
            var (x0, y0, size) = Board.Bounds(s, _stage);
            var layout = _gridRoot.GetComponent<GridLayoutGroup>();
            layout.constraintCount = size;
            layout.cellSize = new Vector2(FieldCellSize, FieldCellSize);
            LayoutFieldContent(s, size);

            for (int y = y0; y < y0 + size; y++)
            {
                for (int x = x0; x < x0 + size; x++)
                {
                    int cell = Board.Cell(_stage, x, y);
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
                    SetupStockBadge(s, cell, view); // 収取場所のたまっている数 (GameUI.Collection.cs)
                    SetupCellFx(s, cell, view);
                    UpdateCell(s, cell, view, null, null, 0f);
                    view.WindowGroup = btn.gameObject.AddComponent<CanvasGroup>();
                    _cells[cell] = view;
                    AttachCellPointer(btn, cell); // マウスホバー (ツールチップ・右クリック撤去の対象)
                    _cellByObject[btn.gameObject] = cell;
                }
            }
            FlushRingGlow();
            RefreshSelectionVisuals();
            UpdateCellWindowMask(force: true); // 見える窓の外のマスは薄く・押せなく (GameUI.Field.cs)
        }

        /// <summary>マスの中身の識別子。これが変わったマスは作り直す (アイコンの差し替えが要るため)。</summary>
        private static string CellSignature(GameState s, int cell)
        {
            if (s.Facilities.TryGetValue(cell, out var f))
                return "F" + (int)f.Kind + ":" + (f.Recipe.HasValue ? ((int)f.Recipe.Value).ToString() : "-");
            if (s.Veins.TryGetValue(cell, out var r)) return "V" + (int)r;
            if (cell == Board.PortCell) return "P";
            return "E";
        }

        /// <summary>
        /// アイコンが用意できたマスだけアイコン表示にする:
        ///   設備 = 設備アイコン (大) + 左上にレシピの資源アイコン (小) + 下に名前ラベル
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
            else if (cell == Board.PortCell) main = IconLibrary.Facility(FacilityKind.Port); // 中央の固定ポート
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
            view.Label.fontSizeMax = ConsoleSkin.PixelSize(15);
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
        }

        /// <summary>マスの表示を状態に合わせる (文字・下地の色・アイコンの濃さ・ボーナス)。</summary>
        private void UpdateCell(GameState s, int cell, CellView v,
            HashSet<ResourceId> bottleneck, HashSet<int> bottleneckCells, float pulse)
        {
            bool hasFacility = s.Facilities.TryGetValue(cell, out var fac);
            bool hasVein = s.Veins.TryGetValue(cell, out var veinRes);
            string label = "";
            if (hasVein && !hasFacility)
                label = v.IconMode ? ResourceCatalog.All[veinRes].Name : ResourceCatalog.All[veinRes].Name + "\n鉱脈";
            else if (hasFacility && fac.Kind == FacilityKind.Belt)
                label = Belts.IsBeltConnected(s, cell) ? "ベルト\n搬出中" : $"ベルト\n{Glyph.Warn}未接続";
            else if (hasFacility)
                label = v.IconMode ? CompactFacilityLabel(fac, v.RecipeAsIcon, SwitchHint(fac)) : FacilityLabel(s, cell, fac);
            else if (cell == Board.PortCell)
                label = v.IconMode ? $"ポート Lv{s.PortLevel}" : $"出荷\nポート\nLv{s.PortLevel}";
            if (v.Label.text != label) v.Label.text = label;

            if (hasFacility)
            {
                var tint = fac.Kind == FacilityKind.Belt ? (Belts.IsBeltConnected(s, cell) ? BeltOnColor : BeltOffColor) : CellTint(fac);
                if (bottleneckCells != null && bottleneckCells.Contains(cell)) tint = Color.Lerp(tint, AccentOrange, pulse);
                v.Bg.color = tint;
            }
            else if (cell == Board.PortCell) v.Bg.color = AccentTeal;
            else if (hasVein)
            {
                var baseColor = v.IconMode ? VeinTint(veinRes) : VeinColor;
                v.Bg.color = bottleneck != null && bottleneck.Contains(veinRes) ? Color.Lerp(baseColor, AccentOrange, pulse) : baseColor;
            }
            else v.Bg.color = CellColor;
            // チュートリアルの「光っている鉱脈」などの強調は GameUI.TutorialFocus.cs (毎フレーム。ステップの定義で対象を決める)
            // 必要数に届いた船部品を作り続けている組立機: レシピ切替を促す枠
            UiSkin.SetFrame(v.Button, SwitchFrameName, SwitchFrameColor, hasFacility && SwitchSuggestion(fac).HasValue, 10, 3, inset: 7f);

            UpdateCollectionCell(s, cell, v, pulse); // たまっている数・満杯の印・ベルトのつながり (GameUI.Collection.cs)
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
        /// 1行目は「作っている物の名前 + Lv」、2行目は状態。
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
        /// 設備の状態の一言 (手伝い中 / 材料不足 / 鉱脈違い / hint / 整備の残り)。無ければ空文字。
        /// hint は「必要数に届いた船部品を作っている → レシピ切替」の促し (SwitchHint)。止まっている理由より後、整備より先。
        /// </summary>
        private static string StateText(PlacedFacility f, string hint = "", bool includeMaintenance = true)
        {
            if (f.HelpSecondsLeft > 0) return $"{Glyph.Help}手伝い中";
            if (f.Stall == StallReason.InputShortage && f.MissingInput.HasValue)
                return $"{Glyph.Warn}{ResourceCatalog.All[f.MissingInput.Value].Name}不足";
            if (f.Stall == StallReason.WrongVein) return $"{Glyph.Warn}鉱脈違い";
            if (f.Stall == StallReason.StockFull) return $"{Glyph.Warn}満杯 タップで受取";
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
            string st = StateText(f, SwitchHint(f), includeMaintenance);
            string state = st.Length > 0 ? "\n" + st : "";
            return kind + recipe + lv + state;
        }

        private static string FormatDuration(double seconds)
        {
            if (seconds >= 3600) return $"{seconds / 3600:F1}h";
            return $"{Mathf.Ceil((float)seconds / 60f)}分";
        }

        /// <summary>セルの色: 生産設備は稼働率で色分け (フェーズ2で接続は無くなった)。</summary>
        private static Color CellTint(PlacedFacility fac)
        {
            if (fac.Recipe == null) return AccentTeal; // 旧セーブの残り (ポート・ベルト)
            if (fac.Utilization >= 0.9) return UtilGood;
            if (fac.Utilization >= 0.4) return UtilWarn;
            return UtilBad;
        }

        private void RefreshCellLabels()
        {
            var s = State;
            if (s == null) return;
            // 中身が変わったマス (撤去・設置・レシピ変更・脱出・拡張) があれば作り直す
            int side = Board.Bounds(s, _stage).size;
            if (_cells.Count != side * side) { _gridDirty = true; return; }
            foreach (var kv in _cells)
            {
                if (kv.Value.Signature != CellSignature(s, kv.Key)) { _gridDirty = true; return; }
            }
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
            foreach (var kv in _cells) UpdateCell(s, kv.Key, kv.Value, bottleneck, bottleneckCells, pulse);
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
            // ピンチの最中・直後のタップは受けない (2本指の片方を離したときに、その下のマスが押されたことになる。GameUI.Field.cs)
            if (CellTapBlockedByPinch()) return;
            ProbeNoteTap(cell); // 確かめ用 (URL に touchprobe=1 のときだけ。GameUI.Probe.cs)

            // 振り分けは Core (CellTap.Resolve)。建設モードで採掘機を選んでいれば、鉱脈のタップは選択ではなく設置
            var action = CellTap.Resolve(s, cell, _attachPick.HasValue, _buildMode, _paletteKind);
            switch (action)
            {
                case CellTapAction.Attach:
                    // 装飾品の装着モード: タップしたマスに付ける (採掘・手伝い・設置はしない)
                    HandleAttachTap(s, cell);
                    return;
                case CellTapAction.SelectVein:
                    // フェーズ2: 鉱脈は選ぶだけ。掘るのは右下のピッケルのボタン (押しっぱなしで連続)
                    _selectedCell = cell;
                    RefreshInfo();
                    RefreshSelectionVisuals();
                    return;
                case CellTapAction.TouchPort:
                    _selectedCell = cell;
                    RefreshInfo();
                    RefreshSelectionVisuals();
                    return;
                case CellTapAction.TouchFacility:
                case CellTapAction.TouchMinedVein:
                {
                    // 設備があるセルは選択 + 生産設備なら「手伝い」と「整備」も発動する。
                    // 採掘機の載った鉱脈はピッケルの対象にもなる (掘るのはボタン。フェーズ1の「自動化したマスも掘れる」を残す)
                    var fac = s.Facilities[cell];
                    _selectedCell = cell;
                    // 収取場所: たまっている物を全部受け取る (音と数字。手伝い・整備はこのあと今まで通り)
                    CollectStockAt(s, cell);
                    if (fac.Recipe.HasValue)
                    {
                        bool helped = FactorySim.HelpFacility(s, cell);
                        bool maintained = FactorySim.MaintainFacility(s, cell);
                        PopFacilityTap(s, cell, helped, maintained); // 「≫ x2」「整備 満タン」(演出)
                        if (helped) Sound(Sfx.Tap); // 手伝いもタップの音 (選んだだけならクリック音)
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
            var result = Placement.Place(s, cell, _paletteKind, out double cost);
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
                    double cost = Placement.Cost(s, cell, kind);
                    return $"クレジットが足りない: {KindName(kind)} {NumFormat.Jp(cost)} Cr (あと {NumFormat.Jp(Math.Ceiling(cost - s.Credits))} Cr)";
                }
                case PlaceResult.WrongCell:
                {
                    var stage = Board.StageFor(kind);
                    if (stage.HasValue && Board.StageOf(cell) != stage.Value)
                        return $"{KindName(kind)}は「{Board.StageName(stage.Value)}」のステージに置く (上のタブで切り替え)";
                    if (kind == FacilityKind.Belt && Board.StageOf(cell) == Stage.Mining)
                        return "ベルトは精錬・加工・組立のステージに置く (採掘場は出荷ポートへ直接届く)";
                    return kind == FacilityKind.Miner
                        ? "採掘機は鉱脈 (資源の出るマス) の上にだけ置ける"
                        : "そのマスには置けない";
                }
                case PlaceResult.Occupied:
                    return cell == Board.PortCell ? "中央は出荷ポート (設備は置けない)" : "";
                case PlaceResult.Locked:
                    return kind == FacilityKind.Belt ? "ベルトはアップグレードの「ベルト輸送」を解放すると置ける" : AssemblerLockText(s);
                default:
                    return "";
            }
        }

        private static string AssemblerLockText(GameState s)
            => $"組立機は部品を累計 {NumFormat.Jp(FactorySim.AssemblerUnlockParts)} 個作ると解放 (あと {NumFormat.Jp(Math.Max(0, Math.Ceiling(FactorySim.AssemblerUnlockParts - s.TotalPartsProduced)))} 個)";

        /// <summary>
        /// パレットで設備を選んだときの一言: 価格と置き場所 (第9弾レビュー: 価格がどこにも出ておらず、
        /// 足りないと黙って置けなかった)。採掘機は空いている鉱脈のうち一番安い価格を出す (資源ごとに価格が上がる)。
        /// </summary>
        internal static string PaletteHintText(GameState s, FacilityKind kind)
        {
            if (kind == FacilityKind.Assembler && !FactorySim.CanPlace(s, kind)) return AssemblerLockText(s);
            if (kind == FacilityKind.Belt)
                return $"ベルト {NumFormat.Jp(Belts.BeltCost)} Cr: 精錬・加工・組立のステージに置く。外周のマスまでつなぐと、隣の設備の生産物が自動で在庫に入る";
            string price;
            if (kind == FacilityKind.Miner)
            {
                double min = double.MaxValue, max = 0;
                foreach (var kv in s.Veins)
                {
                    if (s.Facilities.ContainsKey(kv.Key)) continue;
                    double c = Placement.Cost(s, kv.Key, kind);
                    min = Math.Min(min, c);
                    max = Math.Max(max, c);
                }
                if (min == double.MaxValue) return "採掘機: 空いている鉱脈がない (アップグレードの「鉱石の解放」で新しい鉱脈が出る)";
                price = min <= 0 ? "無料 (設計図の無料枠)" : $"{NumFormat.Jp(min)} Cr{(max > min ? "〜" : "")}";
                return $"採掘機 {price}: 鉱脈のマスをタップして置く (同じ資源の2台目からは高くなる)";
            }
            int sample = Board.Cell(Board.StageFor(kind) ?? Stage.Smelting, 0, 0);
            double cost = Placement.Cost(s, sample, kind);
            price = cost <= 0 ? "無料 (設計図の無料枠)" : $"{NumFormat.Jp(cost)} Cr";
            string recipe = Placement.DefaultRecipe(s, sample, kind) is ResourceId r ? $"最初は「{ResourceCatalog.All[r].Name}」。置いた後にレシピを切り替えられる" : "";
            // 何を作る設備かを先に言う (第10弾レビュー: 最初の目標「組立機の解放まで 部品あと 500 個」の部品を
            // どの設備が作るのか、どこにも書かれていなかった)
            string what = kind switch
            {
                FacilityKind.Smelter => $"掘った資源から素材を作る。{recipe}",
                FacilityKind.Processor => $"素材から部品を作る。{recipe}",
                FacilityKind.Assembler => $"部品から製品・船の部品を作る。{recipe}",
                _ => recipe
            };
            var st = Board.StageFor(kind);
            string where = st.HasValue ? $"「{Board.StageName(st.Value)}」の空きマスをタップして置く" : "空きマスをタップして置く";
            return $"{KindName(kind)} {price}: {where} ({what})";
        }

        /// <summary>レイキャストで当たったオブジェクトからマスを探す。マスでなければ -1。</summary>
        private int CellFromObject(GameObject go)
        {
            for (var t = go != null ? go.transform : null; t != null && t != _gridRoot; t = t.parent)
                if (_cellByObject.TryGetValue(t.gameObject, out int cell)) return cell;
            return -1;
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
            if (s != null && _selectedCell == Board.PortCell)
            {
                _infoText.text = PortInfoText(s);
                return;
            }
            if (s != null && _selectedCell >= 0 && !s.Facilities.ContainsKey(_selectedCell) && s.Veins.ContainsKey(_selectedCell))
            {
                _infoText.text = VeinInfoText(s, _selectedCell);
                return;
            }
            if (s == null || _selectedCell < 0 || !s.Facilities.TryGetValue(_selectedCell, out var fac))
            {
                _infoText.text = _stage == Stage.Mining
                    ? "鉱脈を選んで右下のピッケルで掘ろう (ドラッグで移動・ピンチやホイールで拡大縮小)"
                    : "設備を選ぶか、空きマスに設備を置こう (止まった設備のタップで「手伝い」ブースト)";
                return;
            }
            if (fac.Kind == FacilityKind.Belt)
            {
                _infoText.text = BeltInfoText(s, _selectedCell);
                return;
            }
            // 整備の残りは後ろの「整備あと …」で出すので、名前の側には入れない (二重に出ていた)
            string name = FacilityLabel(s, _selectedCell, fac, includeMaintenance: false).Replace("\n", " ");
            string status;
            if (fac.HelpSecondsLeft > 0) status = $"{Glyph.Help}手伝い中 あと{Mathf.Ceil((float)fac.HelpSecondsLeft)}秒";
            else if (fac.Recipe == null) status = "";
            else if (fac.Stall == StallReason.WrongVein) status = $"{Glyph.Warn} 鉱脈の上にない";
            else if (fac.Stall == StallReason.StockFull) status = $"{Glyph.Warn} 収取場所が満杯で停止中";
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
            // 強化は生産設備だけ
            string upgrade = fac.Recipe.HasValue ? $"  /  強化: {NumFormat.Jp(FactorySim.FacilityLevelUpCost(fac, s))} Cr" : "";
            _infoText.text = $"{name}{upgrade}  {status}{StockInfoText(s, _selectedCell, fac)}";
        }

        private void RefreshInfo()
        {
            foreach (Transform child in _recipeChips) Destroy(child.gameObject);
            var s = State;
            if (s == null || _selectedCell < 0 || !s.Facilities.TryGetValue(_selectedCell, out var fac))
            {
                UpdateInfoText(); // 鉱脈・ポート・何も選んでいないときの一言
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
                foreach (var def in ResourceCatalog.All.Values)
                {
                    if (def.MadeBy != fac.Kind) continue;
                    // 惑星専用部品は、それを必要とする惑星でだけ選べる (プロメテウスでは出さない)
                    if (!PlanetSetup.IsRecipeAvailable(s.PlanetIndex, def.Id)) continue;
                    if (fac.Kind == FacilityKind.Miner && (!s.Veins.TryGetValue(cell, out var vr) || vr != def.Id)) continue;
                    var captured = def.Id;
                    var chip = MakeButton(_recipeChips, def.Name, def.Id == fac.Recipe.Value ? AccentTeal : CellColor,
                        () => SwitchRecipe(s, cell, fac, captured), 16);
                    var chipIcon = AttachIconTop(chip, IconLibrary.Resource(def.Id));
                    UiSkin.SetSelected(chip, def.Id == fac.Recipe.Value);
                    // 必要数に届いた船部品の組立機: 切替先のおすすめを枠で示す
                    UiSkin.SetFrame(chip, SwitchFrameName, SwitchFrameColor, SwitchSuggestion(fac) == def.Id, 10, 3, inset: 4f);
                    // まだ解放していない原料を使うレシピはグレーアウト (フェーズ2: 鉱石は解放制)
                    foreach (var input in def.Recipe)
                    {
                        var idef = ResourceCatalog.All[input.Key];
                        if (idef.Tier == ResourceTier.Raw && !OreUnlock.IsUnlocked(s, input.Key))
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
        private void SwitchRecipe(GameState s, int cell, PlacedFacility fac, ResourceId to)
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
            CollectStockAt(s, cell, quiet: true); // たまっていた前のレシピの物は受け取ってから切り替える (消えないように)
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
            CollectStockAt(s, cell, quiet: true); // たまっていた物は受け取ってから撤去する (消えないように)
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
            // ヘッダー: ゲーム名 (GameBrand.Name。固定) の右に惑星名、右端にクレジット・星のかけら・開拓データ (文言は従来の右カラムと同じ)
            SetTextIfChanged(_planetText, PlanetSetup.DisplayName(s)); // 付けた名前があればそれ (タップで名前を付ける。GameUI.PlanetName.cs)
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
            // 「脱出する」は船の完成度 100% (脱出できる) になってから出す。確認中 (2段階目) は出したまま。
            // 非表示の間は右カラムのレイアウトが詰める
            bool showEscape = can || Time.time <= _escapeArmUntil;
            if (_escapeButton.gameObject.activeSelf != showEscape) _escapeButton.gameObject.SetActive(showEscape);
            if (Time.time > _escapeArmUntil) // 確認メッセージ表示中は上書きしない
                _escapeLabel.text = $"脱出する (開拓データ +{NumFormat.Jp(FactorySim.EscapeGainPreview(s))})";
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
                _resourceNames.Clear();
                _resourceRows.Clear();
                _autoSellButtons.Clear();
                _sellAllButtons.Clear();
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
                    row.AddComponent<LayoutElement>().minHeight = ResourceRowHeight; // 名前の行と、所持数・ボタンの行の2段 (変更前 36 → 56 → 72 → 86)
                    var hl = row.AddComponent<HorizontalLayoutGroup>();
                    hl.spacing = 6; hl.childForceExpandHeight = false; hl.childForceExpandWidth = false;
                    hl.childAlignment = TextAnchor.MiddleLeft;
                    var resIcon = IconLibrary.Resource(def.Id);
                    // 名前の行はカードの上端に横幅いっぱいで置き (レイアウトの外)、その下の行に所持数と売却ボタンを並べる。
                    // 第4弾: 名前と所持数を縦に並べてボタンの左に入れていたときは、スマホで名前の幅が 35 CSS px ほどしかなく、
                    // 文字が最小まで縮んで「燃料タンク」が省略された (実行 #22 のプローブ)。名前はボタンの上も使って大きく出す
                    const float nameTop = 4f, nameHeight = 30f; // 4 + 30 + ボタン 46 + 下 6 = 行の高さ 86
                    int leftPad = resIcon != null ? (int)ResourceIconSize + 16 : 12;
                    hl.padding = new RectOffset(leftPad, 8, (int)(nameTop + nameHeight), 6);
                    var nameText = MakeText(row.transform, def.Name, 21);
                    nameText.color = DimTextColor;
                    nameText.textWrappingMode = TextWrappingModes.NoWrap;
                    nameText.enableAutoSizing = true;
                    nameText.fontSizeMin = 12;
                    nameText.fontSizeMax = ConsoleSkin.PixelSize(24); // 横幅いっぱいになったので 21 → 24 (所持数の 70%)
                    nameText.overflowMode = TextOverflowModes.Ellipsis;
                    nameText.alignment = TextAlignmentOptions.BottomLeft;
                    nameText.raycastTarget = false;
                    nameText.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    var nrt = nameText.rectTransform;
                    nrt.anchorMin = new Vector2(0, 1);
                    nrt.anchorMax = new Vector2(1, 1);
                    nrt.pivot = new Vector2(0, 1);
                    nrt.offsetMin = new Vector2(leftPad, -(nameTop + nameHeight));
                    nrt.offsetMax = new Vector2(-8, -nameTop);
                    _resourceNames[def.Id] = nameText;
                    var label = MakeText(row.transform, "", 34);
                    label.fontStyle = FontStyles.Bold;
                    label.textWrappingMode = TextWrappingModes.NoWrap;
                    label.enableAutoSizing = true; // 長い数値でも折り返さず縮める
                    label.fontSizeMin = 16;
                    label.fontSizeMax = ConsoleSkin.PixelSize(34); // 変更前 24 → 30
                    label.raycastTarget = false;
                    var labelLayout = label.gameObject.AddComponent<LayoutElement>();
                    labelLayout.flexibleWidth = 1;
                    labelLayout.minWidth = 0;
                    labelLayout.preferredHeight = RowButtonHeight;
                    _resourceLabels[def.Id] = label;
                    _resourceRows[def.Id] = row;
                    // ±/秒は名前の行の右に入れる (UI 修正 第2弾。以前は右端の別の欄 (幅 70)。ボタンを大きくした分の幅を空けた)
                    if (resIcon != null)
                    {
                        // 資源アイコン (カードの左端・54px。変更前 36 → 44)。レイアウトの計算からは外して左の余白に置く
                        var ic = MakeImage(row.transform, "Icon", resIcon, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f));
                        var icrt = (RectTransform)ic.transform;
                        icrt.pivot = new Vector2(0, 0.5f);
                        icrt.sizeDelta = new Vector2(ResourceIconSize, ResourceIconSize);
                        icrt.anchoredPosition = new Vector2(8, 0);
                        ic.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                    }
                    // 製品は売却できない (開拓率に直結するため自動出荷専用)
                    if (def.Tier != ResourceTier.Product)
                    {
                        var captured = def.Id;
                        SetMinWidth(MakeButton(row.transform, "x10", CellColor, () => { SellWithSound(s, captured, 10); }, RowButtonFont, RowButtonHeight), 58, false);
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
                        }, RowButtonFont, RowButtonHeight);
                        SetMinWidth(sellAll, 64, false);
                        _sellAllButtons[def.Id] = sellAll; // チュートリアルの強調 (売る場所) に使う
                        var autoBtn = MakeButton(row.transform, "自動", CellColor, () =>
                        {
                            if (s.AutoSellKeep.ContainsKey(captured)) s.AutoSellKeep.Remove(captured);
                            else s.AutoSellKeep[captured] = s.AutoSellKeepDefault;
                        }, RowButtonFont, RowButtonHeight);
                        SetMinWidth(autoBtn, 78, false);
                        var autoLabel = autoBtn.GetComponentInChildren<TextMeshProUGUI>();
                        autoLabel.enableAutoSizing = true; // 「自動ON」も幅に収める
                        autoLabel.fontSizeMin = 13;
                        autoLabel.fontSizeMax = ConsoleSkin.PixelSize(RowButtonFont);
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
                // 名前は小さく淡く、所持数を大きく太く。±/秒は名前の後ろに小さく (増えていれば緑の↑、減っていれば赤の↓)
                SetTextIfChanged(_resourceNames[def.Id], def.Name + RateSuffix(rate));
                SetTextIfChanged(label, NumFormat.Jp(amount));
                label.color = rate < -0.01 ? UtilBad : TextColor;
                var rowGo = _resourceRows[def.Id];
                if (doSort) rowGo.transform.SetSiblingIndex(sibling++);
                // 第4弾: 出すのは「いま手に入るもの」だけ (解放済みの鉱石と、いま作れる物。在庫がある物も出す)。
                // 以前は在庫が 0 でも原料は全部出ていて、まだ解放していない鉱石が並んでいた
                rowGo.SetActive(ResourceAvailability.ShowInList(s, def.Id));
                if (_autoSellButtons.TryGetValue(def.Id, out var ab))
                {
                    bool on = s.AutoSellKeep.ContainsKey(def.Id);
                    Tint(ab, on ? AccentTeal : CellColor);
                    ab.GetComponentInChildren<TextMeshProUGUI>().text = on ? "自動ON" : "自動";
                    UiSkin.SetSelected(ab, on); // 自動売却ONは色に加えて枠でも示す
                }
            }
        }

        /// <summary>資源の行の名前の後ろに付ける ±/秒 (例: 「 <color=緑>↑+1.2/s</color>」)。ほぼ 0 なら空。</summary>
        internal static string RateSuffix(double rate)
        {
            if (Math.Abs(rate) < 0.05) return "";
            string hex = rate < 0 ? "B8574C" : "6BE38A"; // UtilBad / UiSkin.Green
            string text = rate < 0 ? $"{Glyph.Down}{rate:+0.0;-0.0}/s" : $"{Glyph.Up}{rate:+0.0;-0.0}/s";
            return $"  <color=#{hex}><b>{text}</b></color>";
        }

        // ---------------- アップグレード ----------------

        /// <summary>アップグレード画面を開く (前に見ていたタブのまま。チュートリアル中はツリーのタブ)。</summary>
        private void OpenUpgradePanel() => OpenUpgradePanel(frontier: _frontierTabOpen && (State == null || State.TutorialStep == TutorialStep.Done));

        /// <summary>開拓ツリーのタブで開く (初めての脱出の案内から)。</summary>
        private void OpenFrontierTreePanel() => OpenUpgradePanel(frontier: true);

        private void OpenUpgradePanel(bool frontier)
        {
            // パネルは同時に1枚だけ (装飾品パネルの上に重ねない)
            if (_ornamentPanel != null) _ornamentPanel.SetActive(false);
            CancelAttach(silent: true);
            HideTooltip();
            _upgradePanel.SetActive(true);
            _upgradePanel.transform.SetAsLastSibling();
            if (_tooltip != null) _tooltip.SetAsLastSibling();
            SetUpgradeTab(frontier);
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
        /// アップグレード画面を更新する。開いている間は 0.25 秒ごとに呼ばれるので、表示が変わったときだけ作り直す
        /// (毎回作り直すと、押している途中のボタンが消えて押し損じが起きる)。
        /// ツリーのタブはノードの色と詳細の欄だけを直す (GameUI.UpgradeTree.cs)。開拓ツリーのタブは従来どおりの一覧。
        /// 以前の一覧にあった惑星の中のアップグレード (ピッケル・鉱石の解放・ポート・ベルト・マルチタップ・★) は全部ツリーのノードに移した。
        /// </summary>
        private void RefreshUpgradePanel(bool force = false)
        {
            var s = State;
            if (s == null) return;
            if (!_frontierTabOpen)
            {
                RefreshTree(force);
                return;
            }
            _upgradeSpecs.Clear();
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
            var text = MakeText(row.transform, spec.Label, 24); // 変更前 20 (UI 修正 第2弾でスマホ向けに大きく)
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
                }, 22, UpgradeBuyHeight);
            SetMinWidth(btn, 260, flexible: false); // 変更前 220 x 44 / 文字 18
            btn.interactable = spec.Affordable;
        }

        // ---------------- その他 ----------------

        private void RefreshTutorial()
        {
            RefreshTutorialBubble();
            ApplyBodyInset(); // 吹き出しを出し入れしたら本体を上下にずらす (GameUI.Columns.cs)
        }

        /// <summary>吹き出しの中身と、強調するステップ (_tutorialShownStep。GameUI.TutorialFocus.cs) を決める。</summary>
        private void RefreshTutorialBubble()
        {
            var s = State;
            _tutorialShownStep = null;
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
                _tutorialShownStep = TutorialStep.EscapeReady;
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
            _tutorialShownStep = step;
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
                if (_audio != null) _audio.PlayEscape(); // 脱出の曲 (10) を1回だけ。終わったら本編の曲へ (Issue #60)
                _selectedCell = -1;
                CancelAttach(silent: true); // 装飾品は Core が手持ちに戻している
                _stageViews.Clear();        // 新しい惑星の採掘場は小さく始まるので、ズームと位置を取り直す
                _stage = Stage.Mining;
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
            var sb = new System.Text.StringBuilder($"{Glyph.Sparkle} 惑星「{PlanetSetup.DisplayName(s)}」に着いた！ 開拓データ +{NumFormat.Jp(gained)}");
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
}

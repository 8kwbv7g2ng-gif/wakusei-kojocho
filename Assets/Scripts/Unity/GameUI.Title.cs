using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// タイトル画面・スロット選択と、タイトル・本編の両方から開く「設定」「実績」のパネル。GameUI の続き (partial)。
    ///
    /// 画面の流れ: 起動 → タイトル →「はじめから」「続きから」→ スロット選択 → 本編 →「タイトルに戻る」→ タイトル。
    /// どちらの画面かは GameBootstrap の状態 (InTitle / Session) に合わせる (SyncScreen)。本編の画面一式は _gameRoot の下にあり、
    /// タイトル画面では丸ごと隠す (作り直さない。スロットを始めたときに前のデータの表示を片付ける)。
    /// 設定と実績のパネルは Canvas の直下に置き、開いたときに一番手前へ出す (後ろは暗幕で押せない)。
    ///
    /// 決まりごと (スロットを押したときに何が起きるか・Esc の階層・文面) は static にして、ハーネスで確かめる。
    /// </summary>
    public sealed partial class GameUI
    {
        // ---------------- 色と大きさ ----------------

        private static readonly Color ScrimColor = new Color(0.03f, 0.05f, 0.07f, 0.55f);
        private static readonly Color DisabledButtonColor = new Color(0.16f, 0.19f, 0.22f);
        private static readonly Color EmptySlotColor = new Color(0.15f, 0.21f, 0.27f);
        private static readonly Color TitleTextColor = new Color(0.98f, 0.93f, 0.80f);
        private static readonly Color NoteTextColor = new Color(1f, 0.92f, 0.55f); // 中間目標の行と同じ黄色
        private static readonly Color UnlockedRowColor = new Color(0.063f, 0.243f, 0.259f, 0.80f); // ティールの濃い下地
        private static readonly Color LockedRowColor = UiSkin.CardFill;
        private const string TealHex = "#8FD6CF";
        private const string ProgressHex = "#F0D58C";
        private const float SlotRowHeight = 100f;

        /// <summary>スロットの上書き・消す・読めないデータで始めるの確認待ち (この秒数以内にもう一度押すと実行)。</summary>
        internal const float SlotConfirmSeconds = 4f;

        /// <summary>シーンに GameBootstrap が無いときに画面に出す文面 (何も押せない画面のまま黙って止まらないように)。</summary>
        internal const string MissingBootstrapText =
            "ゲームを始められなかった (シーンに GameBootstrap が無い)。\nGameBootstrap を付けた GameObject をシーンに置いてから、もう一度起動してほしい";

        // ---------------- 画面の切り替え ----------------

        private const int ScreenNone = -2;  // まだ何も出していない
        private const int ScreenTitle = -1; // タイトル画面
        private int _shownSession = ScreenNone; // 本編を出しているときは、そのときの GameBootstrap.Session

        private GameObject _gameRoot;   // 本編の画面一式 (GameUI.cs の BuildUI が作る)
        private GameObject _titleRoot;  // タイトル画面 (スロット選択もこの中)

        // ---------------- タイトル画面 ----------------

        private RawImage _titleBackdrop;
        private AspectRatioFitter _titleBackdropFit;
        private int _titleBackdropPlanet = -1;
        private Button _continueButton;
        private TextMeshProUGUI _titleNote;
        private bool _startupNoteSeen; // 起動時の知らせ (引き継ぎ・実績の数え直し) は、スロットを始めるまで出しておく

        // ---------------- スロット選択 ----------------

        private sealed class SlotRow
        {
            public Button Main;
            public TextMeshProUGUI Label;
            public Button Delete;
            public TextMeshProUGUI DeleteLabel;
        }

        /// <summary>確認待ちの種類。</summary>
        internal enum SlotArm { None, Overwrite, Unreadable, Delete }

        /// <summary>スロットの行を押したときにやること (ResolveSlotPress)。</summary>
        internal enum SlotPress { Ignore, StartNew, Resume, ArmOverwrite, ArmUnreadable }

        /// <summary>タイトル画面での Esc / 戻るボタン1回でやること (上から1つだけ)。</summary>
        internal enum TitleBack { CloseQuitDialog, CloseSharedPanel, CancelSlotConfirm, CloseSlotPanel, AskQuit, None }

        private GameObject _slotPanel;
        private TextMeshProUGUI _slotHeader;
        private TextMeshProUGUI _slotGuide;
        private TextMeshProUGUI _slotStatus;
        private readonly SlotRow[] _slotRows = new SlotRow[SaveSystem.SlotCount];
        private readonly SlotSummary[] _slotSummaries = new SlotSummary[SaveSystem.SlotCount];
        private bool _slotResumeMode;   // false = はじめから、true = 続きから
        private SlotArm _slotArm;
        private int _slotArmSlot;
        private float _slotArmUntil;
        private string _slotMessage = ""; // 確認待ちでないときに行の下に出す一言 (消した・取り消した など)

        // ---------------- 設定・実績 (タイトルと本編で共用) ----------------

        private sealed class AchievementRow
        {
            public Achievement Def;
            public Image Bg;
            public TextMeshProUGUI Text;
        }

        private GameObject _settingsPanel;      // 暗幕 (全面) + 中央のパネル
        private Button _settingsFxButton;
        private GameObject _achievementsPanel;  // 暗幕 (全面) + 中央のパネル
        private TextMeshProUGUI _achievementsHeader;
        private TextMeshProUGUI _achievementsStats;
        private ScrollRect _achievementsScroll;
        private readonly List<AchievementRow> _achievementRows = new List<AchievementRow>();
        private readonly List<Achievement> _pendingAchievements = new List<Achievement>(); // バナーを出す順番待ち

        // ================= 組み立て =================

        /// <summary>BuildUI から: タイトル画面 (スロット選択を含む) と、共用の設定・実績のパネル。</summary>
        private void BuildTitleUI(Transform canvas)
        {
            _titleRoot = new GameObject("TitleRoot", typeof(RectTransform));
            _titleRoot.transform.SetParent(canvas, false);
            SetAnchors((RectTransform)_titleRoot.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // 背景: 本編と同じ惑星の背景 (最後に遊んだデータの惑星。画像が無ければ単色のまま)
            var bg = MakePanel(_titleRoot.transform, BgColor);
            SetAnchors((RectTransform)bg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var tex = IconLibrary.Background(0);
            if (tex != null)
            {
                var art = new GameObject("TitleBackdrop");
                art.transform.SetParent(bg.transform, false);
                _titleBackdrop = art.AddComponent<RawImage>();
                _titleBackdrop.texture = tex;
                _titleBackdrop.raycastTarget = false;
                // 画面の縦横比が変わっても歪ませず、はみ出す側を切る (本編の背景と同じ)
                _titleBackdropFit = art.AddComponent<AspectRatioFitter>();
                _titleBackdropFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                _titleBackdropFit.aspectRatio = (float)tex.width / tex.height;
                _titleBackdropPlanet = 0;
            }

            // 画面下の工場のシルエット (全幅。パネルより奥)
            var skyline = new GameObject("FactorySilhouette", typeof(RectTransform));
            skyline.transform.SetParent(_titleRoot.transform, false);
            var skyImg = skyline.AddComponent<RawImage>();
            skyImg.texture = UiSkin.FactorySilhouette();
            skyImg.raycastTarget = false;
            SetAnchors((RectTransform)skyline.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), Vector2.zero, new Vector2(0f, 150f));

            // 左のパネル: ロゴ・区切り線・縦並びのピルボタン・下にタグライン (惑星は右に大きく見せる)
            var panel = MakePanel(_titleRoot.transform, PanelColor);
            SetAnchors((RectTransform)panel.transform, new Vector2(0.047f, 0.074f), new Vector2(0.37f, 0.926f), Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(panel, PanelColor, OverlayPanelAlpha);
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(44, 44, 40, 28);
            layout.spacing = 12;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var title = MakeText(panel.transform, "惑星工場長", 80, TextAlignmentOptions.Center);
            title.fontStyle = FontStyles.Bold;
            title.color = UiSkin.Orange;
            title.characterSpacing = 4;
            title.raycastTarget = false;
            title.enableAutoSizing = true; // 狭い画面でも1行に収める
            title.fontSizeMin = 48;
            title.fontSizeMax = 80;
            title.textWrappingMode = TextWrappingModes.NoWrap;
            var glow = title.gameObject.AddComponent<Shadow>(); // ロゴの下の濃い影 (モックの文字の厚み)
            glow.effectColor = new Color(0.42f, 0.16f, 0.03f, 1f);
            glow.effectDistance = new Vector2(0f, -4f);
            var sub = MakeText(panel.transform, "不時着した惑星で工場を築き、帰る船を完成させよう", 19, TextAlignmentOptions.Center);
            sub.color = DimTextColor;
            sub.raycastTarget = false;
            BuildTitleDivider(panel.transform);
            MakeButton(panel.transform, "はじめから", CellColor, () => OpenSlotPanel(resume: false), 28, 68);
            _continueButton = MakeButton(panel.transform, "続きから", CellColor, () => OpenSlotPanel(resume: true), 28, 68);
            MakeButton(panel.transform, "設定", CellColor, OpenSettingsPanel, 24, 58);
            MakeButton(panel.transform, "実績", CellColor, OpenAchievementsPanel, 24, 58);
            _titleNote = MakeText(panel.transform, "", 16, TextAlignmentOptions.Center);
            _titleNote.color = NoteTextColor;
            _titleNote.raycastTarget = false;
            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(panel.transform, false);
            spacer.AddComponent<LayoutElement>().flexibleHeight = 1;
            // タグライン (パネルの下端。上に細いティールの線)
            var line = MakeImage(panel.transform, "TaglineRule", null, new Color(UiSkin.Teal.r, UiSkin.Teal.g, UiSkin.Teal.b, 0.25f),
                Vector2.zero, Vector2.one);
            var lle = line.gameObject.AddComponent<LayoutElement>();
            lle.minHeight = lle.preferredHeight = 1;
            var tagline = MakeText(panel.transform, "惑星管理・工場建設シミュレーション", 19, TextAlignmentOptions.Center);
            tagline.color = DimTextColor;
            tagline.raycastTarget = false;

            // バージョン (右下。本編の右カラムの表示と同じ文面)
            var version = MakeText(_titleRoot.transform, VersionLabel(Application.version, SaveFormat.CurrentVersion), 16,
                TextAlignmentOptions.BottomRight);
            version.color = DimTextColor;
            version.raycastTarget = false;
            SetAnchors((RectTransform)version.transform, new Vector2(0.6f, 0f), new Vector2(1f, 0.1f),
                new Vector2(0, EdgeGap), new Vector2(-EdgeGap * 2, 0));

            BuildSlotPanel(_titleRoot.transform);
            BuildSettingsPanel(canvas);
            BuildAchievementsPanel(canvas);
            _titleRoot.SetActive(false); // どちらの画面を出すかは SyncScreen が決める
        }

        /// <summary>タイトルのロゴの下の区切り線: オレンジとティールの短い線を並べる (モックの区切り)。</summary>
        private void BuildTitleDivider(Transform parent)
        {
            var row = new GameObject("Divider", typeof(RectTransform));
            row.transform.SetParent(parent, false);
            var le = row.AddComponent<LayoutElement>();
            le.minHeight = le.preferredHeight = 4;
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 6;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = true;
            float[] flex = { 3f, 1f, 0.4f, 2f, 0.4f, 1f };
            for (int i = 0; i < flex.Length; i++)
            {
                var seg = MakeImage(row.transform, "Seg", null, i % 2 == 0 ? UiSkin.Orange : UiSkin.Teal, Vector2.zero, Vector2.one);
                seg.gameObject.AddComponent<LayoutElement>().flexibleWidth = flex[i];
            }
        }

        /// <summary>オーバーレイの見出し (太字のティール。本編のカラムの見出しと同じ色)。</summary>
        private TextMeshProUGUI MakeOverlayTitle(Transform parent, string text)
        {
            var tmp = MakeText(parent, text, 30);
            tmp.fontStyle = FontStyles.Bold;
            tmp.color = UiSkin.TealLight;
            tmp.characterSpacing = 4;
            return tmp;
        }

        /// <summary>縦並びの中の空き (高さ固定)。</summary>
        private static void AddGap(Transform parent, float height)
        {
            var go = new GameObject("Gap", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
        }

        /// <summary>全面の暗幕 (後ろの画面を押せないようにする)。パネルはこの子に置く。</summary>
        private GameObject MakeScrim(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            SetAnchors((RectTransform)go.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var img = go.AddComponent<Image>();
            img.color = ScrimColor; // raycastTarget は既定の true のまま (後ろを押させない)
            return go;
        }

        /// <summary>暗幕の上の中央のパネル (縦並び)。</summary>
        private GameObject MakeOverlayBox(Transform scrim, Vector2 min, Vector2 max, float spacing)
        {
            var box = MakePanel(scrim, PanelColor);
            SetAnchors((RectTransform)box.transform, min, max, Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(box, PanelColor, OverlayPanelAlpha);
            var layout = box.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(OverlayPad, OverlayPad, OverlayPad, OverlayPad);
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return box;
        }

        private void BuildSlotPanel(Transform titleRoot)
        {
            _slotPanel = MakeScrim(titleRoot, "SlotPanel");
            var box = MakeOverlayBox(_slotPanel.transform, new Vector2(0.2f, 0.06f), new Vector2(0.8f, 0.94f), 12);
            _slotHeader = MakeOverlayTitle(box.transform, "");
            _slotGuide = MakeText(box.transform, "", 18);
            _slotGuide.color = DimTextColor;
            for (int i = 0; i < _slotRows.Length; i++)
            {
                int slot = i + 1;
                var row = new GameObject("SlotRow", typeof(RectTransform));
                row.transform.SetParent(box.transform, false);
                var hl = row.AddComponent<HorizontalLayoutGroup>();
                hl.spacing = 10;
                hl.childControlWidth = true;
                hl.childControlHeight = true;
                hl.childForceExpandWidth = false; // 余った幅は行の本体だけが使う (「消す」は固定幅)
                hl.childForceExpandHeight = true;
                var rle = row.AddComponent<LayoutElement>();
                rle.minHeight = SlotRowHeight;
                rle.preferredHeight = SlotRowHeight;

                var main = MakeButton(row.transform, "", CellColor, () => OnSlotPressed(slot), 22, SlotRowHeight);
                main.GetComponent<LayoutElement>().flexibleWidth = 1;
                var label = main.GetComponentInChildren<TextMeshProUGUI>();
                label.alignment = TextAlignmentOptions.Left;
                label.enableAutoSizing = true; // 2行目 (最終プレイ・開拓データ) まで行の高さに収める
                label.fontSizeMin = 13;
                label.fontSizeMax = 22;
                var lrt = (RectTransform)label.transform;
                lrt.offsetMin = new Vector2(20, 6);
                lrt.offsetMax = new Vector2(-20, -6);

                var del = MakeButton(row.transform, "消す", CellColor, () => OnSlotDeletePressed(slot), 18, SlotRowHeight);
                SetMinWidth(del, 136, flexible: false);
                FitOneLine(del, 12, 18);

                _slotRows[i] = new SlotRow
                {
                    Main = main,
                    Label = label,
                    Delete = del,
                    DeleteLabel = del.GetComponentInChildren<TextMeshProUGUI>()
                };
            }
            // 確認の文面と結果 (2行ぶんの高さを取っておく: 文面が変わっても行の位置が動かないように)
            _slotStatus = MakeText(box.transform, "", 18);
            _slotStatus.color = NoteTextColor;
            _slotStatus.enableAutoSizing = true;
            _slotStatus.fontSizeMin = 13;
            _slotStatus.fontSizeMax = 18;
            var sle = _slotStatus.gameObject.AddComponent<LayoutElement>();
            sle.minHeight = 52;
            sle.preferredHeight = 52;
            MakeButton(box.transform, "戻る", CellColor, CloseSlotPanel, 20, 52);
            _slotPanel.SetActive(false);
        }

        private void BuildSettingsPanel(Transform canvas)
        {
            _settingsPanel = MakeScrim(canvas, "SettingsPanel");
            // 音の段を足したので縦に広げた (21:9 で基準の高さが 810 前後でも収まる大きさ)
            var box = MakeOverlayBox(_settingsPanel.transform, new Vector2(0.30f, 0.15f), new Vector2(0.70f, 0.85f), 14);
            MakeOverlayTitle(box.transform, "設定");

            var row = new GameObject("FxRow", typeof(RectTransform));
            row.transform.SetParent(box.transform, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 12;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            var rle = row.AddComponent<LayoutElement>();
            rle.minHeight = 52;
            rle.preferredHeight = 52;
            var label = MakeText(row.transform, "演出 (タップの数字・マスの動き・光)", 20);
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            _settingsFxButton = MakeButton(row.transform, "", CellColor, () => SetFxEnabled(!CellFxEnabled), 20, 48);
            SetMinWidth(_settingsFxButton, 140, flexible: false);

            // 音: BGM と効果音の音量 (GameUI.Sound.cs)
            BuildSoundSettings(box.transform);

            var note = MakeText(box.transform,
                "設定はすべてのスロットで共通。演出を OFF にしても、バナーや枠などの知らせと音はそのまま (演出は本編の中央パネル右上のボタンでも切り替えられる)。音量は 0% で無音になる", 16);
            note.color = DimTextColor;
            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(box.transform, false);
            spacer.AddComponent<LayoutElement>().flexibleHeight = 1;
            MakeButton(box.transform, "閉じる", CellColor, CloseSharedPanels, 20, 48);
            _settingsPanel.SetActive(false);
            RefreshSettingsPanel();
        }

        private void BuildAchievementsPanel(Transform canvas)
        {
            _achievementsPanel = MakeScrim(canvas, "AchievementsPanel");
            var box = MakeOverlayBox(_achievementsPanel.transform, new Vector2(0.17f, 0.04f), new Vector2(0.83f, 0.96f), 10);
            _achievementsHeader = MakeOverlayTitle(box.transform, "");
            _achievementsStats = MakeText(box.transform, "", 15);
            _achievementsStats.color = DimTextColor;
            // 16件はスクロールする一覧に入れる (21:9 では全部は入らない)
            var list = MakeScrollList(box.transform, 8, out _achievementsScroll);
            foreach (var a in Achievements.All)
            {
                var row = new GameObject("AchievementRow", typeof(RectTransform));
                row.transform.SetParent(list, false);
                var rowBg = row.AddComponent<Image>();
                UiSkin.StyleCard(rowBg, LockedRowColor); // 行は角丸のカード (本編の資源の行と同じ)
                rowBg.raycastTarget = false; // 行の上でもドラッグでスクロールできるように (下の透明な当たり判定に通す)
                var le = row.AddComponent<LayoutElement>();
                le.minHeight = 84;
                le.preferredHeight = 84;
                var text = MakeText(row.transform, "", 18, TextAlignmentOptions.Left);
                text.raycastTarget = false;
                text.enableAutoSizing = true; // 名前・条件・進み具合の3行を行の高さに収める
                text.fontSizeMin = 12;
                text.fontSizeMax = 18;
                SetAnchors((RectTransform)text.transform, Vector2.zero, Vector2.one, new Vector2(16, 6), new Vector2(-16, -6));
                _achievementRows.Add(new AchievementRow { Def = a, Bg = rowBg, Text = text });
            }
            MakeButton(box.transform, "閉じる", CellColor, CloseSharedPanels, 20, 48);
            _achievementsPanel.SetActive(false);
        }

        // ================= 画面の切り替え =================

        /// <summary>
        /// GameBootstrap の状態に画面を合わせる (毎フレーム)。タイトルならタイトル画面、スロットを始めていれば本編。
        /// 別のスロットに切り替わった (Session が変わった) ときも、本編の表示を片付けて出し直す。
        /// </summary>
        private void SyncScreen()
        {
            if (bootstrap == null || _titleRoot == null || _gameRoot == null) return;
            if (bootstrap.InTitle)
            {
                if (_shownSession != ScreenTitle) EnterTitleScreen();
            }
            else if (_shownSession != bootstrap.Session)
            {
                EnterGameScreen();
            }
        }

        /// <summary>タイトル画面を出す (起動直後・「タイトルに戻る」の後)。本編の表示は片付けて隠す。</summary>
        private void EnterTitleScreen()
        {
            _shownSession = ScreenTitle;
            ResetUiForNewGame(); // 前のデータの選択・確認待ち・パネル・バナーを片付ける
            _pendingAchievements.Clear();
            CloseSharedPanels();
            if (_gameRoot != null) _gameRoot.SetActive(false);
            if (_titleRoot != null) _titleRoot.SetActive(true);
            CloseSlotPanel();
            RefreshTitle();
        }

        /// <summary>本編を出す (スロットを始めたとき)。前のデータの表示を片付けて、このデータで作り直す。</summary>
        private void EnterGameScreen()
        {
            if (bootstrap == null) return;
            _shownSession = bootstrap.Session;
            _startupNoteSeen = true;
            CloseSharedPanels();
            CloseSlotPanel();
            if (_titleRoot != null) _titleRoot.SetActive(false);
            if (_gameRoot != null) _gameRoot.SetActive(true);
            _saveFailing = false;
            _pendingAchievements.Clear();
            ResetUiForNewGame(); // 資源の行・グリッドを、このデータで作り直す (前のデータのボタンを残さない)
            _refreshTimer = 0f;  // 次のフレームですぐ表示を更新する
            ShowLoadNotice();    // このスロットのセーブが読めなかった・1世代前から再開した、を一度だけ
        }

        /// <summary>タイトル画面の表示を今の状態に合わせる (「続きから」を押せるか・知らせ・背景)。</summary>
        private void RefreshTitle()
        {
            if (_titleRoot == null || bootstrap == null) return;
            RefreshSlotSummaries();
            bool any = AnySlotData(_slotSummaries);
            if (_continueButton != null)
            {
                // データのあるスロットが1つも無ければ押せない (グレー)
                _continueButton.interactable = any;
                Tint(_continueButton, any ? CellColor : DisabledButtonColor);
                var label = _continueButton.GetComponentInChildren<TextMeshProUGUI>();
                if (label != null) label.color = any ? TextColor : DimTextColor;
            }
            if (_titleNote != null)
            {
                _titleNote.text = _startupNoteSeen ? ""
                    : TitleNoteText(bootstrap.MigratedLegacy, ProfileStore.LastLoadOutcome, bootstrap.UnlockedAtStartup);
            }
            SetTitleBackdrop(TitleBackdropPlanet(_slotSummaries, bootstrap.Profile.LastSlot));
        }

        private void SetTitleBackdrop(int planet)
        {
            if (_titleBackdrop == null || planet == _titleBackdropPlanet) return;
            var tex = IconLibrary.Background(planet);
            if (tex == null) return;
            _titleBackdrop.texture = tex;
            if (_titleBackdropFit != null) _titleBackdropFit.aspectRatio = (float)tex.width / tex.height;
            _titleBackdropPlanet = planet;
        }

        /// <summary>タイトルの背景にする惑星: 最後に遊んだデータの惑星 (読めなければ最初の惑星)。</summary>
        internal static int TitleBackdropPlanet(IReadOnlyList<SlotSummary> slots, int lastSlot)
        {
            if (slots == null || !Profile.IsValidSlot(lastSlot) || lastSlot > slots.Count) return 0;
            var s = slots[lastSlot - 1];
            return s != null && s.Readable ? Math.Max(0, s.Planet) : 0;
        }

        internal static bool AnySlotData(IReadOnlyList<SlotSummary> slots)
        {
            if (slots == null) return false;
            foreach (var s in slots) if (s != null && s.HasData) return true;
            return false;
        }

        /// <summary>
        /// 起動直後のタイトル画面に出す知らせ (旧セーブの引き継ぎ・実績の記録の読み込み・セーブから数え直して解放した実績)。
        /// 何も無ければ空。スロットを始めたら出さない。
        /// </summary>
        internal static string TitleNoteText(bool migrated, SaveLoadOutcome profileOutcome, int unlockedAtStartup)
        {
            var lines = new List<string>();
            if (migrated) lines.Add(SaveNotice.MigratedText);
            string profile = SaveNotice.ProfileLoadText(profileOutcome);
            if (profile.Length > 0) lines.Add(profile);
            if (unlockedAtStartup > 0) lines.Add($"これまでのセーブから数えて、実績を {unlockedAtStartup} 件解放した (「実績」で見られる)。");
            return string.Join("\n", lines);
        }

        /// <summary>
        /// タイトル画面の Esc / 戻るボタン: 終了の確認 → 設定・実績 → スロット選択の確認待ち → スロット選択 → 終了の確認を出す。
        /// 終了できない環境 (WebGL・iOS) で何も開いていなければ何もしない。
        /// </summary>
        internal static TitleBack ResolveTitleBack(bool quitDialogOpen, bool sharedPanelOpen, bool slotPanelOpen,
            bool slotConfirmArmed, bool quitSupported)
        {
            if (quitDialogOpen) return TitleBack.CloseQuitDialog;
            if (sharedPanelOpen) return TitleBack.CloseSharedPanel;
            if (slotPanelOpen) return slotConfirmArmed ? TitleBack.CancelSlotConfirm : TitleBack.CloseSlotPanel;
            return quitSupported ? TitleBack.AskQuit : TitleBack.None;
        }

        /// <summary>タイトル画面の毎フレーム: 確認待ちの時間切れと Esc / 戻るボタン。</summary>
        private void UpdateTitle()
        {
            if (_slotArm != SlotArm.None && Time.time > _slotArmUntil)
            {
                DisarmSlot();
                RefreshSlotPanel();
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) OnTitleBackKey();
#endif
        }

        private void OnTitleBackKey()
        {
            switch (ResolveTitleBack(IsQuitDialogOpen(), IsSharedPanelOpen(), IsSlotPanelOpen(), IsAnySlotArmed(), QuitSupported()))
            {
                case TitleBack.CloseQuitDialog: _quitPanel.SetActive(false); break;
                case TitleBack.CloseSharedPanel: CloseTopSharedPanel(); break;
                case TitleBack.CancelSlotConfirm:
                    DisarmSlot();
                    _slotMessage = "確認を取り消した";
                    RefreshSlotPanel();
                    break;
                case TitleBack.CloseSlotPanel: CloseSlotPanel(); break;
                case TitleBack.AskQuit: OpenQuitDialog(); break;
            }
        }

        // ================= スロット選択 =================

        private bool IsSlotPanelOpen() => _slotPanel != null && _slotPanel.activeSelf;

        private void OpenSlotPanel(bool resume)
        {
            if (_slotPanel == null) return;
            RefreshSlotSummaries();
            if (resume && !AnySlotData(_slotSummaries)) // 「続きから」はグレーで押せないはずだが、ファイルが消えていたら
            {
                RefreshTitle();
                return;
            }
            CloseSharedPanels();
            _slotResumeMode = resume;
            DisarmSlot();
            _slotMessage = "";
            _slotPanel.SetActive(true);
            _slotPanel.transform.SetAsLastSibling();
            RefreshSlotPanel();
        }

        private void CloseSlotPanel()
        {
            DisarmSlot();
            if (_slotPanel != null) _slotPanel.SetActive(false);
        }

        /// <summary>各スロットのセーブを覗いて一覧の中身を作る (ファイルを読むだけ。何も変えない)。</summary>
        private void RefreshSlotSummaries()
        {
            for (int i = 0; i < _slotSummaries.Length; i++) _slotSummaries[i] = SummarizeSlot(i + 1);
        }

        private static SlotSummary SummarizeSlot(int slot)
        {
            if (!SaveSystem.HasData(slot)) return SlotSummary.Empty(slot);
            long last = SaveSystem.LastSavedUnix(slot);
            return SaveSystem.TryPeek(slot, out var s) ? SlotSummary.Of(slot, s, last) : SlotSummary.Unreadable(slot, last);
        }

        private static TimeSpan LocalUtcOffset()
        {
            try { return DateTimeOffset.Now.Offset; }
            catch (Exception) { return TimeSpan.Zero; } // 時差が分からない環境では UTC のまま出す
        }

        /// <summary>
        /// スロットの行を押したときにやること。
        /// はじめから: 空きならすぐ新しく始める。データがあれば1回目は上書きの確認、確認中にもう一度で上書きして始める。
        /// 続きから: 読めるデータならすぐ再開。読めないデータは1回目で確認 (このスロットで最初から始めることになるので)、
        /// もう一度で始める (読めなかったデータは別の名前で残る)。空きは押せない。
        /// </summary>
        internal static SlotPress ResolveSlotPress(bool resumeMode, SlotSummary slot, bool armedHere)
        {
            if (slot == null) return SlotPress.Ignore;
            if (resumeMode)
            {
                if (!slot.HasData) return SlotPress.Ignore;
                if (slot.Readable) return SlotPress.Resume;
                return armedHere ? SlotPress.Resume : SlotPress.ArmUnreadable;
            }
            if (!slot.HasData) return SlotPress.StartNew;
            return armedHere ? SlotPress.StartNew : SlotPress.ArmOverwrite;
        }

        private bool IsSlotArmed(SlotArm kind, int slot)
            => _slotArm == kind && _slotArmSlot == slot && Time.time <= _slotArmUntil;

        private bool IsAnySlotArmed() => _slotArm != SlotArm.None && Time.time <= _slotArmUntil;

        private void ArmSlot(SlotArm kind, int slot)
        {
            _slotArm = kind;
            _slotArmSlot = slot;
            _slotArmUntil = Time.time + SlotConfirmSeconds;
            _slotMessage = "";
        }

        private void DisarmSlot()
        {
            _slotArm = SlotArm.None;
            _slotArmSlot = 0;
            _slotArmUntil = -1f;
        }

        private SlotSummary SummaryOf(int slot)
            => Profile.IsValidSlot(slot) ? (_slotSummaries[slot - 1] ?? SlotSummary.Empty(slot)) : null;

        private void OnSlotPressed(int slot)
        {
            var sum = SummaryOf(slot);
            if (sum == null) return;
            var kind = _slotResumeMode ? SlotArm.Unreadable : SlotArm.Overwrite;
            switch (ResolveSlotPress(_slotResumeMode, sum, IsSlotArmed(kind, slot)))
            {
                case SlotPress.StartNew: StartSlot(slot, newGame: true); break;
                case SlotPress.Resume: StartSlot(slot, newGame: false); break;
                case SlotPress.ArmOverwrite: ArmSlot(SlotArm.Overwrite, slot); RefreshSlotPanel(); break;
                case SlotPress.ArmUnreadable: ArmSlot(SlotArm.Unreadable, slot); RefreshSlotPanel(); break;
            }
        }

        /// <summary>「消す」: 1回目で確認、確認中にもう一度でスロットのファイル一式を消す (実績と生涯統計は残る)。</summary>
        private void OnSlotDeletePressed(int slot)
        {
            var sum = SummaryOf(slot);
            if (sum == null || !sum.HasData || bootstrap == null) return;
            if (!IsSlotArmed(SlotArm.Delete, slot))
            {
                ArmSlot(SlotArm.Delete, slot);
                RefreshSlotPanel();
                return;
            }
            DisarmSlot();
            bool ok = bootstrap.DeleteSlot(slot);
            RefreshSlotSummaries();
            _slotMessage = SlotDeletedText(slot, ok, _slotResumeMode && !AnySlotData(_slotSummaries));
            RefreshSlotPanel();
            RefreshTitle();
        }

        /// <summary>スロットを始めて本編へ (はじめから = newGame)。</summary>
        private void StartSlot(int slot, bool newGame)
        {
            DisarmSlot();
            if (bootstrap == null) return;
            if (!bootstrap.BeginSlot(slot, newGame))
            {
                _slotMessage = $"スロット{slot}を始められなかった";
                RefreshSlotPanel();
                return;
            }
            EnterGameScreen();
        }

        private void RefreshSlotPanel()
        {
            if (_slotPanel == null || _slotHeader == null) return;
            _slotHeader.text = _slotResumeMode ? "続きから — スロットを選ぶ" : "はじめから — スロットを選ぶ";
            _slotGuide.text = _slotResumeMode
                ? "続きを遊ぶデータを選ぶ。留守の間に工場が動いた分も進む"
                : "空きスロットを選ぶと、すぐ新しく始める。データのあるスロットは上書きの確認が出る";
            var offset = LocalUtcOffset();
            int lastSlot = bootstrap != null ? bootstrap.Profile.LastSlot : 0;
            for (int i = 0; i < _slotRows.Length; i++)
            {
                var row = _slotRows[i];
                if (row == null) continue;
                int slot = i + 1;
                var sum = SummaryOf(slot);
                bool armedMain = IsSlotArmed(SlotArm.Overwrite, slot) || IsSlotArmed(SlotArm.Unreadable, slot);
                bool armedDelete = IsSlotArmed(SlotArm.Delete, slot);
                bool pressable = !_slotResumeMode || sum.HasData; // 続きからでは空きスロットを押せない
                row.Main.interactable = pressable;
                Tint(row.Main, armedMain ? AccentOrange
                    : !pressable ? DisabledButtonColor
                    : sum.HasData ? CellColor : EmptySlotColor);
                row.Label.text = armedMain
                    ? SlotArmedRowText(sum, IsSlotArmed(SlotArm.Unreadable, slot))
                    : SlotRowText(sum, slot == lastSlot, offset);
                row.Label.color = pressable ? TextColor : DimTextColor;
                // 「消す」はデータのあるスロットだけ
                if (row.Delete.gameObject.activeSelf != sum.HasData) row.Delete.gameObject.SetActive(sum.HasData);
                row.DeleteLabel.text = armedDelete ? "もう一度で消す" : "消す";
                Tint(row.Delete, armedDelete ? AccentOrange : CellColor);
                UiSkin.SetSelected(row.Delete, armedDelete);
            }
            _slotStatus.text = _slotArm != SlotArm.None && Time.time <= _slotArmUntil
                ? SlotConfirmText(_slotArm, SummaryOf(_slotArmSlot))
                : _slotMessage;
        }

        /// <summary>
        /// スロットの行の文面 (2行目は小さく淡く)。空き:「スロット1　― 空きデータ ―」。
        /// データあり:「スロット1　惑星2 ヴォルカン　船の完成度 45%」+「最終プレイ …　開拓データ 累計 …」。
        /// 前回遊んだデータには「前回のデータ」と添える。
        /// </summary>
        internal static string SlotRowText(SlotSummary sum, bool lastPlayed, TimeSpan utcOffset)
        {
            if (sum == null) return "";
            string head = sum.Headline();
            if (!sum.HasData) return $"<color={DimTextHex}>{head}</color>";
            if (lastPlayed) head += $"  <size=75%><color={TealHex}>前回のデータ</color></size>";
            string details = sum.Details(utcOffset);
            if (!sum.Readable) details = details.Length > 0 ? details + "　(中身を読めない)" : "(中身を読めない)";
            return details.Length > 0 ? $"{head}\n<size=80%><color={DimTextHex}>{details}</color></size>" : head;
        }

        /// <summary>確認待ちの行の文面: 1行目はスロットの概要のまま、2行目に「もう一度押すと…」。</summary>
        internal static string SlotArmedRowText(SlotSummary sum, bool unreadable)
        {
            if (sum == null) return "";
            string action = unreadable ? "もう一度押すと、このスロットで最初から始める" : "もう一度押すと、このデータに上書きして はじめから";
            return $"{sum.Headline()}\n<b>{action}</b>";
        }

        /// <summary>確認待ちのときに行の下に出す説明 (概要・何秒以内か・元に戻せないこと)。</summary>
        internal static string SlotConfirmText(SlotArm arm, SlotSummary sum)
        {
            if (sum == null) return "";
            string secs = SlotConfirmSeconds.ToString("0", CultureInfo.InvariantCulture);
            switch (arm)
            {
                case SlotArm.Overwrite:
                    return $"スロット{sum.Slot} ({sum.Brief()}) に上書きして はじめから？ {secs}秒以内にもう一度押すと、"
                        + "このデータは消えて元に戻せない (実績は残る)";
                case SlotArm.Unreadable:
                    return $"スロット{sum.Slot}のセーブは読めない。{secs}秒以内にもう一度押すと、このスロットで最初から始める "
                        + "(読めなかったデータは別の名前で残す)";
                case SlotArm.Delete:
                    return $"スロット{sum.Slot} ({sum.Brief()}) を消す？ {secs}秒以内に「もう一度で消す」を押すと消える。"
                        + "元に戻せない (実績は残る)";
                default:
                    return "";
            }
        }

        /// <summary>消したあとの一言。noDataLeft は「続きから」で開いていて、データのあるスロットが無くなったとき。</summary>
        internal static string SlotDeletedText(int slot, bool ok, bool noDataLeft)
        {
            string text = ok
                ? $"スロット{slot}のデータを消した (実績はそのまま)"
                : $"スロット{slot}のファイルを一部消せなかった。もう一度「消す」を試すか、アプリを開き直してほしい";
            if (ok && noDataLeft) text += "。続きから遊べるデータが無くなったので、「戻る」から「はじめから」で始めてほしい";
            return text;
        }

        // ================= 設定・実績 (共用のパネル) =================

        private bool IsSharedPanelOpen()
            => (_settingsPanel != null && _settingsPanel.activeSelf) || (_achievementsPanel != null && _achievementsPanel.activeSelf);

        /// <summary>設定・実績のパネルを閉じる (同時に開くのは1枚だけなので、開いているほうを閉じる)。</summary>
        private void CloseTopSharedPanel() => CloseSharedPanels();

        private void CloseSharedPanels()
        {
            if (_audio != null) _audio.FlushVolumes(); // 動かした音量をすぐ書き出す (閉じてすぐブラウザを閉じても残るように)
            if (_settingsPanel != null) _settingsPanel.SetActive(false);
            if (_achievementsPanel != null) _achievementsPanel.SetActive(false);
        }

        private void OpenSettingsPanel()
        {
            OpenSharedPanel(_settingsPanel);
            RefreshSettingsPanel();
        }

        private void OpenAchievementsPanel()
        {
            OpenSharedPanel(_achievementsPanel);
            RefreshAchievementsPanel();
            ScrollToTop(_achievementsScroll);
        }

        /// <summary>設定・実績のパネルを一番手前に開く。本編ではほかのパネル・装着モード・ツールチップを片付ける (パネルは1枚だけ)。</summary>
        private void OpenSharedPanel(GameObject panel)
        {
            if (panel == null) return;
            CloseSharedPanels();
            if (_upgradePanel != null) _upgradePanel.SetActive(false);
            if (_ornamentPanel != null) _ornamentPanel.SetActive(false);
            CancelAttach(silent: true);
            HideTooltip();
            panel.SetActive(true);
            panel.transform.SetAsLastSibling();
        }

        /// <summary>設定パネルの表示を合わせる (演出の ON/OFF。中央パネルのボタンで切り替えたときも呼ばれる)。</summary>
        private void RefreshSettingsPanel()
        {
            if (_settingsFxButton == null) return;
            var label = _settingsFxButton.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null) label.text = CellFxEnabled ? "ON" : "OFF";
            Tint(_settingsFxButton, CellFxEnabled ? AccentTeal : DisabledButtonColor);
            UiSkin.SetSelected(_settingsFxButton, CellFxEnabled);
            RefreshSoundSettings();
        }

        /// <summary>開いているパネルの中身を更新する (本編で 0.25 秒ごと。実績の進み具合はタップで動く)。</summary>
        private void RefreshSharedPanels()
        {
            if (_achievementsPanel != null && _achievementsPanel.activeSelf) RefreshAchievementsPanel();
        }

        private void RefreshAchievementsPanel()
        {
            if (_achievementsPanel == null || bootstrap == null || _achievementsHeader == null) return;
            var p = bootstrap.Profile;
            var s = bootstrap.State; // タイトル画面では null (データごとの実績は進み具合を出さない)
            _achievementsHeader.text = $"実績　{Achievements.UnlockedCount(p)} / {Achievements.All.Count}";
            _achievementsStats.text = "これまでの記録 (全データの通算。データを消しても減らない)\n" + Achievements.StatsText(p);
            var offset = LocalUtcOffset();
            foreach (var row in _achievementRows)
            {
                bool unlocked = p.IsUnlocked(row.Def.Id);
                row.Bg.color = unlocked ? UnlockedRowColor : LockedRowColor;
                row.Text.text = AchievementRowText(row.Def, p, s, offset);
            }
        }

        /// <summary>
        /// 実績の行の文面。解放済み: 明るく「★ 名前  解放 日時」+ 条件。
        /// 未解放: 名前と条件を淡く出し、数えられるものは進み具合 (例: 累計タップ 320 / 1,000 回 (あと 680 回))。
        /// 隠し実績は無い (目標として見えるように)。
        /// </summary>
        internal static string AchievementRowText(Achievement a, Profile p, GameState s, TimeSpan utcOffset)
        {
            if (a == null || p == null) return "";
            if (p.Unlocked.TryGetValue(a.Id, out long when))
            {
                string date = DateText.Format(when, utcOffset);
                string dateText = date.Length > 0 ? $"  <size=80%><color={TealHex}>解放 {date}</color></size>" : "";
                return $"<b>{Glyph.Sparkle} {a.Name}</b>{dateText}\n<size=85%>{a.Condition}</size>";
            }
            var sb = new StringBuilder();
            sb.Append($"<color={DimTextHex}>{a.Name}</color>\n<size=85%><color={DimTextHex}>{a.Condition}</color></size>");
            string progress = Achievements.ProgressText(a, p, s);
            if (progress.Length > 0) sb.Append($"\n<size=85%><color={ProgressHex}>{progress}</color></size>");
            return sb.ToString();
        }

        // ================= 本編での実績の解放 =================

        /// <summary>
        /// 実績の解放を調べてバナーで知らせる (本編で 0.25 秒ごと)。チュートリアルの吹き出しは使わない。
        /// 目標達成などの大事なバナーを出している間は待ち、終わってから出す (組立機の解放は中間目標と同時に来る)。
        /// 待っている間に解放が重なったら1本にまとめる。
        /// </summary>
        private void CheckAchievements()
        {
            if (bootstrap == null) return;
            var newly = bootstrap.PollAchievements();
            if (newly.Count > 0)
            {
                _pendingAchievements.AddRange(newly);
                RefreshSharedPanels();
            }
            if (_pendingAchievements.Count == 0 || Time.time < _importantBannerUntil) return;
            ShowBanner($"{Glyph.Sparkle} {Achievements.BannerText(_pendingAchievements)}", 4f, important: true);
            Sound(Sfx.Fanfare);
            _pendingAchievements.Clear();
        }

        // ================= GameBootstrap が無いとき =================

        /// <summary>
        /// シーンに GameBootstrap が無い (自動で探しても見つからない) ときに、画面いっぱいにエラーを出す。
        /// 以前は何も表示されないまま止まり、原因が分からなかった。
        /// </summary>
        private void ShowMissingBootstrapError()
        {
            Debug.LogError("GameUI: シーンに GameBootstrap が見つからない。GameBootstrap を付けた GameObject をシーンに置くこと");
            var canvas = FindOrCreateCanvas();
            var bg = MakePanel(canvas.transform, BgColor);
            SetAnchors((RectTransform)bg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var text = MakeText(bg.transform, MissingBootstrapText, 28, TextAlignmentOptions.Center);
            text.raycastTarget = false;
            SetAnchors((RectTransform)text.transform, Vector2.zero, Vector2.one, new Vector2(80, 80), new Vector2(-80, -80));
        }
    }
}

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 装飾品 (レアドロップ) とプレイ時間ブースト (ごほうびゲージ) の表示と操作。GameUI の続き (partial)。
    /// - 「装飾品」パネル: 手持ちと装着中の一覧。手持ちの品を選ぶ → 付けるマスを選ぶ (付けられるマスが光る)
    /// - マスの右側に装飾品の小さなアイコンと効果量、ブースト中のマスは光る枠と残り時間
    /// - 右カラムにごほうびゲージ (常時) と、満タンのときのブーストボタン
    /// ルール (抽選・装着・効果・ブースト) は Core の Ornaments / OrnamentDrops / PlayBoost にあり、ここは表示と入力だけ。
    /// </summary>
    public sealed partial class GameUI
    {
        private const string AttachFrameName = "AttachFrame";
        private static readonly Color AttachFrameColor = new Color(0.55f, 0.90f, 1f, 1f);
        private const string BoostFrameName = "BoostFrame";
        private static readonly Color BoostColor = new Color(1f, 0.80f, 0.30f, 1f);
        /// <summary>手持ち・装着中の一覧に出す装着中の行の上限 (多いときは「ほか N 個」にまとめる)。</summary>
        private const int AttachedRowsShown = 8;
        private const int MaxOrnamentRows = 16; // 手持ち + 装着中の行の合計の目安 (1080p でパネルに収まる数)

        private static readonly System.Random UiRng = new System.Random();

        private GameObject _ornamentPanel;
        private Transform _ornamentList;
        private ScrollRect _ornamentScroll;
        /// <summary>付けるマスを選んでいる装飾品 (null = 装着モードではない)。</summary>
        private Ornament? _attachPick;

        private RectTransform _rewardFill;
        private TextMeshProUGUI _rewardText;
        private Button _boostButton;
        private TextMeshProUGUI _boostLabel;

        private bool IsAttachMode => _attachPick.HasValue;
        private bool IsOrnamentPanelOpen() => _ornamentPanel != null && _ornamentPanel.activeSelf;

        // ---------------- 右カラム: ごほうびゲージ・ブースト・装飾品ボタン ----------------

        private void BuildRewardUI(Transform right)
        {
            // ごほうびゲージ (バーに文字を重ねる。常に出す)。暗い溝 + 金の細い縁 + オレンジ → 金のグラデーション (モックの見た目)
            var gauge = MakePanel(right, new Color(0f, 0f, 0f, 0.45f));
            UiSkin.Round(gauge.GetComponent<Image>(), 6);
            var gaugeEdge = UiSkin.AddFrame(gauge, "Edge", new Color(1f, 0.80f, 0.30f, 0.5f), 6, 1);
            gaugeEdge.gameObject.SetActive(true);
            var le = gauge.AddComponent<LayoutElement>();
            le.minHeight = 26;
            le.preferredHeight = 26;
            var fill = MakePanel(gauge.transform, Color.white);
            var fillImg = fill.GetComponent<Image>();
            fillImg.sprite = UiSkin.GradientSprite("reward", UiSkin.OrangeLight, new Color(1f, 0.77f, 0.30f));
            fillImg.color = new Color(1f, 1f, 1f, 0.85f);
            fillImg.raycastTarget = false;
            _rewardFill = (RectTransform)fill.transform;
            SetAnchors(_rewardFill, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1));
            _rewardText = MakeText(gauge.transform, "", 15, TextAlignmentOptions.Center);
            _rewardText.fontStyle = FontStyles.Bold;
            _rewardText.raycastTarget = false;
            // 塗りの明るい所でも読めるように、文字に濃い縁を付ける
            _rewardText.outlineWidth = 0.18f;
            _rewardText.outlineColor = new Color32(20, 16, 8, 255);
            SetAnchors((RectTransform)_rewardText.transform, Vector2.zero, Vector2.one, new Vector2(6, 0), new Vector2(-6, 0));

            // 満タンのときだけ出すボタン
            _boostButton = MakeButton(right, "", BoostButtonColor, OnBoostPressed, 17, 44);
            _boostLabel = _boostButton.GetComponentInChildren<TextMeshProUGUI>();
            _boostButton.gameObject.SetActive(false);
        }

        /// <summary>右カラムの「◆ 装飾品」(一括整備の下)。</summary>
        private void BuildOrnamentButton(Transform right)
        {
            MakeButton(right, "◆ 装飾品", CellColor, OpenOrnamentPanel, 18, 44);
        }

        private void RefreshReward(GameState s)
        {
            if (_rewardFill == null) return;
            float p = (float)PlayBoost.GaugeProgress(s);
            _rewardFill.anchorMax = new Vector2(p, 1f);
            bool showFill = p >= 0.005f;
            if (_rewardFill.gameObject.activeSelf != showFill) _rewardFill.gameObject.SetActive(showFill);

            string gaugeText;
            if (PlayBoost.IsActive(s) && s.Facilities.TryGetValue(s.BoostCell, out var bf))
                gaugeText = $"2倍中: {FacilityDisplayName(bf)} あと {FormatMmSs(s.BoostSecondsLeft)}";
            else if (PlayBoost.GaugeFull(s)) gaugeText = "ごほうびゲージ 満タン！";
            else gaugeText = $"ごほうびゲージ {p * 100:0}%  (あと {Mathf.CeilToInt((float)(PlayBoost.GaugeFullSeconds - s.RewardGaugeSeconds) / 60f)}分)";
            if (_rewardText.text != gaugeText) _rewardText.text = gaugeText;

            bool full = PlayBoost.GaugeFull(s);
            if (_boostButton.gameObject.activeSelf != full) _boostButton.gameObject.SetActive(full);
            if (!full) return;
            bool can = PlayBoost.CanActivate(s);
            _boostButton.interactable = can;
            string label;
            if (can) label = "★ ごほうび: ランダムな1マスを5分間 2倍";
            else if (PlayBoost.IsActive(s)) label = "ブースト中 (終わったら使える)";
            else label = "稼働中の設備がないので使えない";
            if (_boostLabel.text != label) _boostLabel.text = label;
        }

        private void OnBoostPressed()
        {
            var s = State;
            if (s == null) return;
            int cell = PlayBoost.Activate(s, UiRng);
            if (cell < 0 || !s.Facilities.TryGetValue(cell, out var f))
            {
                ShowBanner("稼働中の設備がないので使えない", 2f);
                Sound(Sfx.Fail);
                return;
            }
            ShowBanner($"{FacilityDisplayName(f)}のマスが5分間 2倍！", 4f, important: true);
            Sound(Sfx.Boost);
            GlowStrong(cell, BoostColor); // 対象マスを強めに光らせる (演出)
            RefreshReward(s);
            RefreshCellLabels();
        }

        /// <summary>「鉄インゴット（精錬炉）」の形の名前 (レシピの無い設備は設備名だけ)。</summary>
        private static string FacilityDisplayName(PlacedFacility f)
            => f.Recipe.HasValue ? $"{ResourceCatalog.All[f.Recipe.Value].Name}（{KindName(f.Kind)}）" : KindName(f.Kind);

        private static string FormatMmSs(double seconds)
        {
            int t = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return $"{t / 60}:{t % 60:00}";
        }

        // ---------------- ドロップの知らせ ----------------

        /// <summary>最初の1個の案内 (吹き出し)。同じセーブでは一度だけ。</summary>
        public const string FirstOrnamentHint =
            "装飾品を手に入れた！右の「◆ 装飾品」を開いて「付ける」を押し、光ったマスを選ぶと、その設備の生産が上がる。付け替えは自由。";

        private void NotifyOrnamentFound(Ornament? found, bool fromShipment = false, int cell = -1)
        {
            if (!found.HasValue) return;
            // 見つけたマス (タップしたマス / 出荷ならつながったポート) を強めに光らせる (演出)
            if (cell >= 0) GlowStrong(cell, DropGlowColor);
            else if (fromShipment && State != null)
                foreach (var kv in State.Facilities)
                    if (kv.Value.Kind == FacilityKind.Port) GlowStrong(kv.Key, DropGlowColor);
            string where = fromShipment ? "出荷の中から" : "";
            Sound(Sfx.Star);
            ShowBanner($"{Glyph.Sparkle} {where}装飾品を見つけた！「{found.Value.Name}」  右の「◆ 装飾品」から設備に付けられる", 5f, important: true);
            if (IsOrnamentPanelOpen()) RefreshOrnamentPanel();
            MaybeQueueOrnamentHint(State);
        }

        /// <summary>
        /// 初めて装飾品を手に入れたときだけ、付け方の案内を積む (表示済みはセーブに残す)。
        /// チュートリアルの途中なら積まずに待つ (終わった後に CheckOneTimeHints がここを呼び直す)。
        /// </summary>
        private void MaybeQueueOrnamentHint(GameState s)
        {
            if (s == null || s.OrnamentHintShown) return;
            if (HintWaitsForTutorial(s.TutorialStep, urgent: false)) return;
            s.OrnamentHintShown = true;
            QueueHint(FirstOrnamentHint);
        }

        /// <summary>自動出荷で見つけた装飾品 (Tick が積む) をバナーで知らせる。</summary>
        private void DrainShipDrops(GameState s)
        {
            if (s.PendingShipDrops.Count == 0) return;
            foreach (var o in s.PendingShipDrops) NotifyOrnamentFound(o, fromShipment: true);
            s.PendingShipDrops.Clear();
        }

        // ---------------- 装飾品パネル ----------------

        private void BuildOrnamentPanel(Transform root)
        {
            _ornamentPanel = MakePanel(root, PanelColor);
            // 全15種 + 装着中の一覧が入るよう、縦はほぼ全面を使う (行数は RefreshOrnamentPanel で抑える)
            SetAnchors((RectTransform)_ornamentPanel.transform, new Vector2(0.2f, 0.04f), new Vector2(0.8f, 0.96f), Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(_ornamentPanel, PanelColor, OverlayPanelAlpha);
            var layout = _ornamentPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(OverlayPad, OverlayPad, OverlayPad, OverlayPad);
            layout.spacing = 9; // 変更前 6
            layout.childForceExpandHeight = false;
            MakeText(_ornamentPanel.transform, "装飾品", 30);
            var desc = MakeText(_ornamentPanel.transform,
                "マスに1個付けると、そのマスの設備の生産が上がる (隣接ボーナスとは別に掛け算)。付け替え・取り外しは自由。\n" +
                "汎用は全設備に、専用品は対象の設備にだけ付けられて +20% 上乗せ。タップ・出荷・長い放置 (8時間以上) でまれに見つかる", 16);
            desc.color = DimTextColor; // 説明は一歩引かせる (一覧と閉じるボタンを主役に)
            // 一覧はスクロールする (全15種を持つと 21:9 で「閉じる」が画面外に出ていた)。閉じるボタンは一覧の外で常に見える
            _ornamentList = MakeScrollList(_ornamentPanel.transform, 6, out _ornamentScroll); // 行の間 (変更前 4)
            MakeButton(_ornamentPanel.transform, "閉じる", CellColor, () => _ornamentPanel.SetActive(false), 20, 48);
            _ornamentPanel.SetActive(false);
        }

        private void OpenOrnamentPanel()
        {
            if (_ornamentPanel == null) return;
            CancelAttach(silent: true);
            HideTooltip();
            // パネルは同時に1枚だけ (重なると「閉じる」がどちらのものか分からなくなる)
            if (_upgradePanel != null) _upgradePanel.SetActive(false);
            RefreshOrnamentPanel();
            _ornamentPanel.SetActive(true);
            ScrollToTop(_ornamentScroll);
            _ornamentPanel.transform.SetAsLastSibling();
            if (_tooltip != null) _tooltip.SetAsLastSibling();
        }

        private void RefreshOrnamentPanel()
        {
            var s = State;
            if (s == null || _ornamentList == null) return;
            foreach (Transform child in _ornamentList) Destroy(child.gameObject);

            MakeText(_ornamentList, $"手持ち ({CountInventory(s)} 個)", 22);
            int kinds = 0;
            foreach (var o in Ornament.All) // レア度 → 汎用・採掘機用… の順
            {
                int n = Ornaments.Count(s, o);
                if (n <= 0) continue;
                kinds++;
                var captured = o;
                bool placeable = HasAttachTarget(s, o);
                AddOrnamentRow(o, $"{o.Name}  ×{n}", placeable ? "付ける" : "付け先なし", placeable, () => BeginAttach(captured));
            }
            if (kinds == 0) MakeText(_ornamentList, "まだない (鉱脈・設備のタップや製品の出荷でまれに、8時間以上の放置から戻ると 30% で見つかる。タップ300回までに1個は必ず見つかる)", 16);

            MakeText(_ornamentList, $"装着中 ({s.CellOrnaments.Count} 個)", 22);
            var cells = new List<int>(s.CellOrnaments.Keys);
            cells.Sort();
            // パネルからはみ出さないよう、手持ちの種類が多いほど装着中の行を減らす (全15種でも3行は出す)
            int attachedRows = Mathf.Clamp(MaxOrnamentRows - kinds, 3, AttachedRowsShown);
            int shown = 0;
            foreach (var cell in cells)
            {
                var o = Ornaments.AttachedAt(s, cell);
                if (!o.HasValue) continue;
                if (shown >= attachedRows)
                {
                    MakeText(_ornamentList, $"…ほか {cells.Count - shown} 個 (マスを選ぶと「飾りを外す」がある)", 16);
                    break;
                }
                shown++;
                var (x, y) = GameState.CellXY(cell);
                string where = s.Facilities.TryGetValue(cell, out var f) ? FacilityDisplayName(f) : "?";
                int captured = cell;
                AddOrnamentRow(o.Value, $"{o.Value.Name}  →  {where} [{x + 1},{y + 1}]", "外す", true, () =>
                {
                    Ornaments.Detach(s, captured);
                    RefreshOrnamentPanel();
                    if (_selectedCell == captured) RefreshInfo();
                });
            }
            if (cells.Count == 0) MakeText(_ornamentList, "なし", 16);
        }

        private static int CountInventory(GameState s)
        {
            int n = 0;
            foreach (var kv in s.OrnamentInventory) n += kv.Value;
            return n;
        }

        private void AddOrnamentRow(Ornament o, string text, string buttonLabel, bool interactable, UnityEngine.Events.UnityAction onClick)
        {
            var row = new GameObject("OrnamentRow");
            row.transform.SetParent(_ornamentList, false);
            var h = row.AddComponent<HorizontalLayoutGroup>();
            h.spacing = 12; // 変更前 8
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childForceExpandWidth = false;
            h.childForceExpandHeight = false;
            row.AddComponent<LayoutElement>().minHeight = 38; // 変更前 34

            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(row.transform, false);
            var icon = iconGo.AddComponent<Image>();
            var sprite = IconLibrary.Ornament(o);
            icon.sprite = sprite != null ? sprite : UiSkin.Circle();
            icon.color = sprite != null ? Color.white : IconLibrary.RarityColor(o.Rarity);
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var ile = iconGo.AddComponent<LayoutElement>();
            ile.minWidth = ile.preferredWidth = 30;
            ile.minHeight = ile.preferredHeight = 30;

            var label = MakeText(row.transform, text, 18);
            label.color = Color.Lerp(TextColor, IconLibrary.RarityColor(o.Rarity), 0.45f);
            label.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            var btn = MakeButton(row.transform, buttonLabel, interactable ? AccentTeal : CellColor, onClick, 16, 34); // 変更前 32
            SetMinWidth(btn, 110, flexible: false);
            btn.interactable = interactable;
        }

        // ---------------- 装着モード ----------------

        /// <summary>この品を付けられる設備が今のグリッドにあるか。</summary>
        private static bool HasAttachTarget(GameState s, Ornament o)
        {
            foreach (var kv in s.Facilities)
                if (Ornaments.CanAttach(s, kv.Key, o)) return true;
            return false;
        }

        private void BeginAttach(Ornament o)
        {
            var s = State;
            if (s == null) return;
            if (!HasAttachTarget(s, o))
            {
                ShowBanner(o.IsSpecialist ? $"{KindName(o.Target.Value)}がまだないので付けられない" : "生産設備がまだないので付けられない", 2f);
                Sound(Sfx.Fail);
                return;
            }
            _attachPick = o;
            _ornamentPanel.SetActive(false);
            if (_buildMode)
            {
                _buildMode = false; // 装着先のタップで設備を置いてしまわないように
                RefreshSelectionVisuals();
            }
            RefreshCellLabels(); // 付けられるマスを光らせる
        }

        private void CancelAttach(bool silent = false)
        {
            if (!_attachPick.HasValue) return;
            _attachPick = null;
            RefreshCellLabels();
            if (!silent) ShowBanner("装飾品の装着をやめた", 1.5f);
        }

        /// <summary>装着モード中のマスのタップ。付けられれば付けてモードを終える。付けられないマスは理由を出して待つ。</summary>
        private void HandleAttachTap(GameState s, int cell)
        {
            var o = _attachPick.Value;
            if (Ornaments.TryAttach(s, cell, o))
            {
                _attachPick = null;
                var f = s.Facilities[cell];
                ShowBanner($"{FacilityDisplayName(f)}に「{o.Name}」を付けた", 2.5f);
                Sound(Sfx.Place);
                _selectedCell = cell;
                RefreshInfo();
                RefreshSelectionVisuals();
                RefreshCellLabels();
                return;
            }
            if (Ornaments.Count(s, o) <= 0) { CancelAttach(silent: true); return; } // 手持ちが無くなっていた
            if (!s.Facilities.TryGetValue(cell, out var fac) || !fac.Recipe.HasValue)
                ShowBanner("光っている設備のマスを選んでね (Esc / 戻るで取消)", 2f);
            else if (o.IsSpecialist)
                ShowBanner($"{o.TargetName}の飾りは{KindName(o.Target.Value)}にしか付けられない", 2f);
            else ShowBanner("このマスには付けられない", 2f);
            Sound(Sfx.Fail);
        }

        private string AttachHint()
            => $"「{_attachPick.Value.Name}」を付けるマスを選んでね (光っているマス。Esc / 戻るで取消)";

        // ---------------- マスの表示 ----------------

        /// <summary>生産設備のマスに、装飾品の印 (右側) とブーストの残り時間 (中央) の部品を作っておく (普段は隠す)。</summary>
        private void SetupCellExtras(GameState s, int cell, CellView view)
        {
            if (!s.Facilities.TryGetValue(cell, out var fac) || !fac.Recipe.HasValue) return;
            var root = view.Button.transform;

            var orn = new GameObject("Ornament");
            orn.transform.SetParent(root, false);
            var ort = orn.AddComponent<RectTransform>();
            ort.anchorMin = new Vector2(0.62f, 0.32f);
            ort.anchorMax = new Vector2(1.0f, 0.72f);
            ort.offsetMin = Vector2.zero;
            ort.offsetMax = Vector2.zero;
            view.OrnamentRoot = orn;
            view.OrnamentIcon = MakeImage(orn.transform, "OrnamentIcon", null, Color.white, new Vector2(0.2f, 0.28f), new Vector2(0.98f, 1f));
            view.OrnamentText = MakeText(orn.transform, "", 12, TextAlignmentOptions.Center);
            view.OrnamentText.raycastTarget = false;
            view.OrnamentText.fontStyle = FontStyles.Bold;
            view.OrnamentText.enableAutoSizing = true;
            view.OrnamentText.fontSizeMin = 7;
            view.OrnamentText.fontSizeMax = 12;
            view.OrnamentText.outlineWidth = 0.25f;
            view.OrnamentText.outlineColor = new Color32(0x1d, 0x2b, 0x33, 0xff);
            SetAnchors((RectTransform)view.OrnamentText.transform, new Vector2(0f, 0f), new Vector2(1f, 0.36f), Vector2.zero, Vector2.zero);
            orn.SetActive(false);

            var pill = MakeImage(root, "BoostPill", UiSkin.Rounded(8), BoostColor, new Vector2(0.20f, 0.42f), new Vector2(0.80f, 0.60f), preserveAspect: false);
            pill.type = Image.Type.Sliced;
            view.BoostPill = pill.gameObject;
            view.BoostText = MakeText(pill.transform, "", 13, TextAlignmentOptions.Center);
            view.BoostText.raycastTarget = false;
            view.BoostText.fontStyle = FontStyles.Bold;
            view.BoostText.color = new Color(0.15f, 0.12f, 0.08f);
            view.BoostText.enableAutoSizing = true;
            view.BoostText.fontSizeMin = 7;
            view.BoostText.fontSizeMax = 13;
            SetAnchors((RectTransform)view.BoostText.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            view.BoostPill.SetActive(false);
        }

        /// <summary>UpdateCell の続き: 装飾品の印・ブーストの枠と残り時間・装着モードの光る枠。</summary>
        private void UpdateCellExtras(GameState s, int cell, CellView v, float pulse)
        {
            if (v.OrnamentRoot != null)
            {
                var o = Ornaments.AttachedAt(s, cell);
                double bonus = Ornaments.Bonus(s, cell);
                bool show = o.HasValue;
                if (v.OrnamentRoot.activeSelf != show) v.OrnamentRoot.SetActive(show);
                if (show)
                {
                    var sprite = IconLibrary.Ornament(o.Value);
                    var sp = sprite != null ? sprite : UiSkin.Circle();
                    if (v.OrnamentIcon.sprite != sp) v.OrnamentIcon.sprite = sp;
                    v.OrnamentIcon.color = sprite != null ? Color.white : IconLibrary.RarityColor(o.Value.Rarity);
                    string t = $"+{bonus * 100:0}%";
                    if (v.OrnamentText.text != t) v.OrnamentText.text = t;
                    v.OrnamentText.color = Color.Lerp(Color.white, IconLibrary.RarityColor(o.Value.Rarity), 0.6f);
                    v.OrnamentRoot.transform.SetAsLastSibling();
                }
            }

            bool boosted = PlayBoost.IsActive(s) && s.BoostCell == cell && s.Facilities.ContainsKey(cell);
            if (v.BoostPill != null)
            {
                if (v.BoostPill.activeSelf != boosted) v.BoostPill.SetActive(boosted);
                if (boosted)
                {
                    string t = $"x2 {FormatMmSs(s.BoostSecondsLeft)}";
                    if (v.BoostText.text != t) v.BoostText.text = t;
                    v.BoostPill.transform.SetAsLastSibling();
                }
            }
            UiSkin.SetFrame(v.Button, BoostFrameName, BoostColor, boosted, 10, 5, inset: 0f);
            if (boosted)
            {
                // 光る枠: 明るさを脈動させる
                var frame = v.Button.transform.Find(BoostFrameName);
                var img = frame != null ? frame.GetComponent<Image>() : null;
                if (img != null) img.color = new Color(BoostColor.r, BoostColor.g, BoostColor.b, 0.55f + 0.45f * pulse);
            }

            bool attachable = _attachPick.HasValue && Ornaments.CanAttach(s, cell, _attachPick.Value);
            UiSkin.SetFrame(v.Button, AttachFrameName, AttachFrameColor, attachable, 10, 3, inset: 2f);
            if (attachable)
            {
                var frame = v.Button.transform.Find(AttachFrameName);
                var img = frame != null ? frame.GetComponent<Image>() : null;
                if (img != null) img.color = new Color(AttachFrameColor.r, AttachFrameColor.g, AttachFrameColor.b, 0.45f + 0.55f * pulse);
            }
        }

        /// <summary>選択中の設備の情報チップに足す「飾りを外す / 付ける」。</summary>
        private void AddOrnamentChip(GameState s, int cell, PlacedFacility fac)
        {
            if (!fac.Recipe.HasValue) return;
            var attached = Ornaments.AttachedAt(s, cell);
            if (attached.HasValue)
            {
                var detach = MakeButton(_recipeChips, "飾りを外す", CellColor, () =>
                {
                    if (Ornaments.Detach(s, cell)) ShowBanner($"「{attached.Value.Name}」を外した (手持ちに戻った)", 2f);
                    RefreshInfo();
                    RefreshCellLabels();
                    if (IsOrnamentPanelOpen()) RefreshOrnamentPanel();
                }, 16);
                FitOneLine(detach, 11, 16); // チップ幅 (約85) で「飾りを外／す」と折り返していたので1行で縮める
                return;
            }
            foreach (var o in Ornament.All)
            {
                if (Ornaments.Count(s, o) > 0 && o.CanAttachTo(fac.Kind))
                {
                    FitOneLine(MakeButton(_recipeChips, "飾りを付ける", CellColor, OpenOrnamentPanel, 16), 11, 16); // 折り返して「飾りを付け／る」にならないように
                    return;
                }
            }
        }

        /// <summary>ツールチップの生産レートの内訳 (基本 x 隣接 x 装飾品 x ブースト)。掛かっている倍率だけ並べる。</summary>
        private static string RateBreakdown(GameState s, int cell, PlacedFacility f, double adjacencyBonus)
        {
            double baseRate = FactorySim.OutputRate(s, f.Recipe.Value, f.Level);
            double orn = Ornaments.Multiplier(s, cell);
            double boost = PlayBoost.Multiplier(s, cell);
            // 惑星の補正は基本レートに入っているので、取り出して見せる (以前は補正がどこにも出ていなかった)
            double planet = PlanetSetup.PlanetModifier(s.PlanetIndex, f.Recipe.Value);
            if (adjacencyBonus <= 0 && orn <= 1.0 && boost <= 1.0 && planet == 1.0) return "";
            var sb = new System.Text.StringBuilder($"\n内訳: 基本 {baseRate / planet:0.##}");
            if (planet != 1.0) sb.Append($" × 惑星 x{planet:0.##}");
            if (adjacencyBonus > 0) sb.Append($" × 隣接 x{1 + adjacencyBonus:0.##}");
            if (orn > 1.0) sb.Append($" × 装飾品 x{orn:0.##}");
            if (boost > 1.0) sb.Append($" × ブースト x{boost:0.#}");
            return sb.ToString();
        }
    }
}

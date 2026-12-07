using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// メイン画面 (横向きワンスクリーン) の実装。
    /// 左 = 資源・売却、中央 = 工場グリッド + 設備パレット、右 = ステータス・出荷・脱出。
    /// UI はコードで組み立てる (シーンに Canvas を置き、このコンポーネントを付けるだけで動く)。
    ///
    /// TODO (Editor 側作業):
    /// - 日本語表示には TMP フォントアセット (Noto Sans JP 等) を fontAsset に割り当てること
    /// - そのフォントアセットに ⚡・⚠・⬆・★ の記号グリフが含まれているか確認すること (無いと豆腐になる)
    /// - 演出 (タップのポップアップ、ラインの流れ) は別コンポーネントで足す
    /// </summary>
    public sealed class GameUI : MonoBehaviour
    {
        [SerializeField] private GameBootstrap bootstrap;
        [SerializeField] private TMP_FontAsset fontAsset;

        private GameState State => bootstrap != null ? bootstrap.State : null;

        // マットな配色 (モックアップ準拠)
        private static readonly Color BgColor = new Color(0.10f, 0.14f, 0.19f);
        private static readonly Color PanelColor = new Color(0.16f, 0.23f, 0.30f);
        private static readonly Color CellColor = new Color(0.20f, 0.28f, 0.36f);
        private static readonly Color VeinColor = new Color(0.55f, 0.42f, 0.25f);
        private static readonly Color AccentTeal = new Color(0.25f, 0.65f, 0.63f);
        private static readonly Color AccentOrange = new Color(0.88f, 0.54f, 0.30f);
        // 稼働率の色分け (緑=順調 / 黄=一部不足 / 赤=停止気味)
        private static readonly Color UtilGood = new Color(0.30f, 0.62f, 0.38f);
        private static readonly Color UtilWarn = new Color(0.72f, 0.62f, 0.25f);
        private static readonly Color UtilBad = new Color(0.72f, 0.34f, 0.30f);
        private static readonly Color TextColor = new Color(0.91f, 0.89f, 0.85f);

        private TextMeshProUGUI _creditsText;
        private TextMeshProUGUI _devText;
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
        private TextMeshProUGUI _tutorialText;
        private GameObject _tutorialBubble;
        private Button _tutorialAckButton;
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
        private readonly Dictionary<int, TextMeshProUGUI> _cellLabels = new Dictionary<int, TextMeshProUGUI>();
        private readonly Dictionary<ResourceId, TextMeshProUGUI> _resourceLabels = new Dictionary<ResourceId, TextMeshProUGUI>();

        private void Start()
        {
            BuildUI();
        }

        private void Update()
        {
            var s = State;
            if (s == null) return;

            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0)
            {
                _refreshTimer = 0.25f;
                RefreshHud();
                RefreshResources();
                RefreshTutorial();
                ShowPendingReport();
                if (_gridDirty) RebuildGrid();
                else RefreshCellLabels();
                CheckRecovery();
                if (Time.time < _bannerUntil) _infoText.text = _bannerText;
                else UpdateInfoText();
                if (_upgradePanel.activeSelf) RefreshUpgradePanel();
            }

            _saveTimer -= Time.deltaTime;
            if (_saveTimer <= 0)
            {
                _saveTimer = 15f;
                SaveSystem.Save(s);
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && State != null) SaveSystem.Save(State);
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

        private Button MakeButton(Transform parent, string label, Color color, UnityEngine.Events.UnityAction onClick, float fontSize = 20)
        {
            var go = new GameObject("Button");
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            var tmp = MakeText(go.transform, label, fontSize, TextAlignmentOptions.Center);
            tmp.raycastTarget = false;
            var rt = (RectTransform)go.transform;
            rt.sizeDelta = new Vector2(0, 56);
            btn.onClick.AddListener(onClick);
            return btn;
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

        private void BuildUI()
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
            var root = canvas.transform;

            var bg = MakePanel(root, BgColor);
            SetAnchors((RectTransform)bg.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);

            // 左カラム: 資源
            var left = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)left.transform, new Vector2(0, 0), new Vector2(0.24f, 1), new Vector2(8, 8), new Vector2(-4, -8));
            MakeText(left.transform, "資源 & 生産レーン", 26);
            var leftLayout = left.AddComponent<VerticalLayoutGroup>();
            leftLayout.padding = new RectOffset(12, 12, 12, 12);
            leftLayout.spacing = 4;
            leftLayout.childForceExpandHeight = false;
            _resourceList = left.transform;
            // 自動売却の残量 (全資源共通)。タップで 50/100/500/1000 を巡回
            var keepRow = new GameObject("KeepRow");
            keepRow.transform.SetParent(left.transform, false);
            var keepLayout = keepRow.AddComponent<HorizontalLayoutGroup>();
            keepLayout.spacing = 6; keepLayout.childForceExpandHeight = false;
            _keepLabel = MakeText(keepRow.transform, "", 16);
            MakeButton(keepRow.transform, "残量変更", CellColor, CycleAutoSellKeep, 16);

            // 中央カラム: グリッド
            var center = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)center.transform, new Vector2(0.25f, 0), new Vector2(0.74f, 1), new Vector2(4, 8), new Vector2(-4, -8));
            var gridGo = new GameObject("Grid");
            gridGo.transform.SetParent(center.transform, false);
            var gridLayout = gridGo.AddComponent<GridLayoutGroup>();
            gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            gridLayout.spacing = new Vector2(6, 6);
            gridLayout.padding = new RectOffset(12, 12, 12, 12);
            _gridRoot = gridGo.transform;
            SetAnchors((RectTransform)gridGo.transform, new Vector2(0, 0.30f), new Vector2(1, 1), Vector2.zero, Vector2.zero);

            // パレット (設備の選択)
            var palette = new GameObject("Palette");
            palette.transform.SetParent(center.transform, false);
            var palLayout = palette.AddComponent<HorizontalLayoutGroup>();
            palLayout.spacing = 6; palLayout.padding = new RectOffset(12, 12, 6, 6);
            SetAnchors((RectTransform)palette.transform, new Vector2(0, 0.22f), new Vector2(1, 0.30f), Vector2.zero, Vector2.zero);
            MakeButton(palette.transform, "建設モード", AccentOrange, () => { _buildMode = !_buildMode; }, 18);
            AddPaletteButton(palette.transform, "採掘機", FacilityKind.Miner);
            AddPaletteButton(palette.transform, "精錬炉", FacilityKind.Smelter);
            AddPaletteButton(palette.transform, "加工機", FacilityKind.Processor);
            AddPaletteButton(palette.transform, "組立機", FacilityKind.Assembler);
            AddPaletteButton(palette.transform, "ポート", FacilityKind.Port);
            AddPaletteButton(palette.transform, "ベルト", FacilityKind.Belt);

            // 選択中セルの情報 + レシピ切替
            _infoText = MakeText(center.transform, "", 20);
            SetAnchors((RectTransform)_infoText.transform, new Vector2(0, 0.14f), new Vector2(1, 0.22f), new Vector2(12, 0), new Vector2(-12, 0));
            var chips = new GameObject("RecipeChips");
            chips.transform.SetParent(center.transform, false);
            var chipLayout = chips.AddComponent<HorizontalLayoutGroup>();
            chipLayout.spacing = 6; chipLayout.padding = new RectOffset(12, 12, 6, 6);
            _recipeChips = chips.transform;
            SetAnchors((RectTransform)chips.transform, new Vector2(0, 0.05f), new Vector2(1, 0.14f), Vector2.zero, Vector2.zero);

            // 右カラム: ステータス
            var right = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)right.transform, new Vector2(0.75f, 0), new Vector2(1, 1), new Vector2(4, 8), new Vector2(-8, -8));
            var rightLayout = right.AddComponent<VerticalLayoutGroup>();
            rightLayout.padding = new RectOffset(12, 12, 12, 12);
            rightLayout.spacing = 8;
            rightLayout.childForceExpandHeight = false;
            _planetText = MakeText(right.transform, "", 24);
            _creditsText = MakeText(right.transform, "", 30);
            _devText = MakeText(right.transform, "", 20);
            MakeButton(right.transform, "⬆ アップグレード", AccentTeal, () => { _upgradePanel.SetActive(true); RefreshUpgradePanel(); });
            _escapeButton = MakeButton(right.transform, "脱出する", AccentOrange, OnEscape);
            _escapeLabel = _escapeButton.GetComponentInChildren<TextMeshProUGUI>();
            // 一括整備 (組立機の解放後に表示される後半の手間対策)
            _maintainAllButton = MakeButton(right.transform, "一括整備", CellColor, () =>
            {
                if (State == null) return;
                int n = FactorySim.MaintainAll(State);
                _bannerText = n > 0 ? $"{n} 基を整備した (上限まで満タン)" : "全部整備済みだよ";
                _bannerUntil = Time.time + 2f;
            });

            // アップグレードパネル (オーバーレイ)
            _upgradePanel = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)_upgradePanel.transform, new Vector2(0.2f, 0.1f), new Vector2(0.8f, 0.9f), Vector2.zero, Vector2.zero);
            var upLayout = _upgradePanel.AddComponent<VerticalLayoutGroup>();
            upLayout.padding = new RectOffset(16, 16, 16, 16);
            upLayout.spacing = 6;
            upLayout.childForceExpandHeight = false;
            _upgradeList = _upgradePanel.transform;
            MakeText(_upgradeList, "アップグレード", 30);
            MakeButton(_upgradeList, "閉じる", CellColor, () => _upgradePanel.SetActive(false));
            _upgradePanel.SetActive(false);

            // チュートリアルの吹き出し (下部)
            _tutorialBubble = MakePanel(root, new Color(0.98f, 0.85f, 0.55f));
            SetAnchors((RectTransform)_tutorialBubble.transform, new Vector2(0.25f, 0), new Vector2(0.74f, 0.10f), new Vector2(4, 8), new Vector2(-4, -4));
            _tutorialText = MakeText(_tutorialBubble.transform, "", 20);
            _tutorialText.color = new Color(0.15f, 0.12f, 0.08f);
            SetAnchors((RectTransform)_tutorialText.transform, Vector2.zero, Vector2.one, new Vector2(16, 8), new Vector2(-140, -8));
            _tutorialAckButton = MakeButton(_tutorialBubble.transform, "わかった", AccentTeal, () =>
            {
                if (State != null) State.TutorialAcknowledged = true;
            }, 18);
            SetAnchors((RectTransform)_tutorialAckButton.transform, new Vector2(0.82f, 0.15f), new Vector2(0.98f, 0.85f), Vector2.zero, Vector2.zero);

            // 不在中レポート (オーバーレイ)
            _reportPanel = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)_reportPanel.transform, new Vector2(0.25f, 0.15f), new Vector2(0.75f, 0.85f), Vector2.zero, Vector2.zero);
            var repLayout = _reportPanel.AddComponent<VerticalLayoutGroup>();
            repLayout.padding = new RectOffset(16, 16, 16, 16);
            repLayout.spacing = 8;
            repLayout.childForceExpandHeight = false;
            _reportText = MakeText(_reportPanel.transform, "", 22);
            MakeButton(_reportPanel.transform, "閉じる", AccentTeal, () => _reportPanel.SetActive(false));
            _reportPanel.SetActive(false);

            RebuildGrid();
            RefreshResources(force: true);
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
            int hours = (int)(r.SecondsApplied / 3600);
            int mins = (int)(r.SecondsApplied % 3600 / 60);
            sb.AppendLine($"おかえり！ {(hours > 0 ? hours + "時間" : "")}{mins}分の間に");
            sb.AppendLine($"クレジット +{NumFormat.Jp(r.CreditsEarned)} Cr");
            if (r.RocketShipped > 0 || r.HullShipped > 0)
                sb.AppendLine($"出荷: ロケット部品 +{NumFormat.Jp(r.RocketShipped)} / 船体パネル +{NumFormat.Jp(r.HullShipped)}");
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
            _reportText.text = sb.ToString();
            _reportPanel.SetActive(true);
        }

        private void AddPaletteButton(Transform parent, string label, FacilityKind kind)
        {
            MakeButton(parent, label, CellColor, () =>
            {
                _paletteKind = kind;
                _buildMode = true; // パレットを選んだら建設モードに入る
                _selectedCell = -1;
                RefreshInfo();
            }, 18);
        }

        // ---------------- グリッド ----------------

        private void RebuildGrid()
        {
            var s = State;
            if (s == null || _gridRoot == null) return;
            _gridDirty = false;
            foreach (Transform child in _gridRoot) Destroy(child.gameObject);
            _cellLabels.Clear();

            var layout = _gridRoot.GetComponent<GridLayoutGroup>();
            layout.constraintCount = s.GridSize;
            float cellSize = Mathf.Min(880f / s.GridSize, 120f);
            layout.cellSize = new Vector2(cellSize, cellSize);

            var connected = FactorySim.ConnectedCells(s);
            for (int y = 0; y < s.GridSize; y++)
            {
                for (int x = 0; x < s.GridSize; x++)
                {
                    int cell = s.CellIndex(x, y);
                    bool hasFacility = s.Facilities.TryGetValue(cell, out var fac);
                    bool hasVein = s.Veins.TryGetValue(cell, out var veinRes);
                    Color color = CellColor;
                    string label = "";
                    if (hasVein && !hasFacility) { color = VeinColor; label = ResourceCatalog.All[veinRes].Name + "\n鉱脈"; }
                    else if (hasFacility)
                    {
                        color = CellTint(s, cell, fac, connected.Contains(cell));
                        label = FacilityLabel(s, cell, fac);
                    }
                    int captured = cell;
                    var btn = MakeButton(_gridRoot, label, color, () => OnCellTapped(captured), 16);
                    _cellLabels[cell] = btn.GetComponentInChildren<TextMeshProUGUI>();
                }
            }
        }

        private string FacilityLabel(GameState s, int cell, PlacedFacility f)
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
            string state = "";
            if (f.HelpSecondsLeft > 0) state = "\n⚡手伝い中";
            else if (f.Stall == StallReason.InputShortage && f.MissingInput.HasValue)
                state = $"\n⚠{ResourceCatalog.All[f.MissingInput.Value].Name}不足";
            else if (f.Stall == StallReason.NotConnected) state = "\n⚠未接続";
            else if (f.Stall == StallReason.WrongVein) state = "\n⚠鉱脈違い";
            else if (f.MaintainedSecondsLeft > 0) state = $"\n整備 {FormatDuration(f.MaintainedSecondsLeft)}";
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
            foreach (var kv in _cellLabels)
            {
                int cell = kv.Key;
                bool hasFacility = s.Facilities.TryGetValue(cell, out var fac);
                bool hasVein = s.Veins.TryGetValue(cell, out var veinRes);
                string label = "";
                if (hasVein && !hasFacility) label = ResourceCatalog.All[veinRes].Name + "\n鉱脈";
                else if (hasFacility) label = FacilityLabel(s, cell, fac);
                if (kv.Value.text != label) kv.Value.text = label;
                var img = kv.Value.transform.parent.GetComponent<Image>();
                if (img != null)
                {
                    if (hasFacility)
                    {
                        var tint = CellTint(s, cell, fac, connected.Contains(cell));
                        if (bottleneckCells.Contains(cell)) tint = Color.Lerp(tint, AccentOrange, pulse);
                        img.color = tint;
                    }
                    else if (hasVein && bottleneck.Contains(veinRes)) img.color = Color.Lerp(VeinColor, AccentOrange, pulse);
                    else if (hasVein) img.color = VeinColor;
                    else img.color = CellColor;
                }
            }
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
                        _bannerText = "ライン復旧！";
                        _bannerUntil = Time.time + 1.5f;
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

            // 鉱脈 (設備なし) はタップ採掘
            if (!s.Facilities.ContainsKey(cell) && s.Veins.TryGetValue(cell, out var veinRes))
            {
                TapSystem.TapMine(s, veinRes);
                RefreshCellLabels();
                return;
            }

            // 設備があるセルは選択 + 生産設備なら「手伝い」と「整備」も発動する (コンボにも数える)
            if (s.Facilities.TryGetValue(cell, out var fac))
            {
                _selectedCell = cell;
                if (fac.Recipe.HasValue)
                {
                    if (FactorySim.HelpFacility(s, cell)) TapSystem.RegisterTapCombo(s);
                    FactorySim.MaintainFacility(s, cell);
                }
                RefreshInfo();
                return;
            }

            // 空きセルへの設置は建設モード中だけ (鉱脈の連打で指がずれて誤購入しないように)
            if (_buildMode) TryPlace(cell);
        }

        private void TryPlace(int cell)
        {
            var s = State;
            var kind = _paletteKind;
            bool isVein = s.Veins.TryGetValue(cell, out var veinRes);
            if (kind == FacilityKind.Miner && !isVein) return;         // 採掘機は鉱脈の上だけ
            if (kind != FacilityKind.Miner && isVein) return;          // 鉱脈マスは採掘機専用
            if (kind == FacilityKind.Assembler && !FactorySim.CanPlace(s, kind)) return; // 解放条件

            ResourceId? recipe = null;
            if (kind == FacilityKind.Miner) recipe = veinRes;
            else if (kind == FacilityKind.Smelter) recipe = ResourceId.Iron;
            else if (kind == FacilityKind.Processor) recipe = ResourceId.IronPlate;
            else if (kind == FacilityKind.Assembler) recipe = ResourceId.IndustrialMachine;

            double cost = FactorySim.FacilityCost(kind, recipe, FactorySim.CountOwned(s, kind, recipe));
            // 設計図の持ち越し: 生産設備は無料枠から置ける (ベルト・ポートは対象外)
            bool useFree = s.FreePlacements > 0 && kind != FacilityKind.Belt && kind != FacilityKind.Port;
            if (useFree) cost = 0;
            if (s.Credits < cost) return;
            s.Credits -= cost;
            if (useFree) s.FreePlacements--;
            s.Facilities[cell] = new PlacedFacility
            {
                Kind = kind,
                Recipe = recipe,
                Level = FrontierTree.StartLevelFor(s, kind), // 開拓ツリー「熟練工」
                PaidAmount = cost
            };
            _selectedCell = cell;
            _gridDirty = true;
            RefreshInfo();
        }

        /// <summary>選択中設備の情報テキスト (名前・強化費・稼働状態) だけを更新する軽い版。</summary>
        private void UpdateInfoText()
        {
            var s = State;
            if (s == null || _selectedCell < 0 || !s.Facilities.TryGetValue(_selectedCell, out var fac))
            {
                _infoText.text = "設備を選ぶか、空きマスに設備を置こう (止まった設備のタップで「手伝い」ブースト)";
                return;
            }
            string name = FacilityLabel(s, _selectedCell, fac).Replace("\n", " ");
            double upCost = FactorySim.FacilityLevelUpCost(fac, s);
            string status;
            if (fac.HelpSecondsLeft > 0) status = $"⚡手伝い中 あと{Mathf.Ceil(fac.HelpSecondsLeft)}秒";
            else if (fac.Recipe == null) status = "";
            else if (fac.Stall == StallReason.NotConnected) status = "⚠ ポートに繋がっていない";
            else if (fac.Stall == StallReason.WrongVein) status = "⚠ 鉱脈の上にない";
            else if (fac.Stall == StallReason.InputShortage && fac.MissingInput.HasValue)
                status = $"⚠ {ResourceCatalog.All[fac.MissingInput.Value].Name}不足 (稼働率 {fac.Utilization * 100:F0}%)";
            else status = $"稼働率 {fac.Utilization * 100:F0}%";
            if (fac.Recipe.HasValue)
                status += fac.MaintainedSecondsLeft > 0
                    ? $"  /  整備あと {FormatDuration(fac.MaintainedSecondsLeft)} (オフラインでも高効率)"
                    : "  /  タップで整備 (上限まで満タン)";
            _infoText.text = $"{name}  /  強化: {NumFormat.Jp(upCost)} Cr  {status}";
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
            MakeButton(_recipeChips, "強化", AccentTeal, () => { if (FactorySim.TryLevelUp(s, cell)) { _gridDirty = true; RefreshInfo(); } }, 16);
            MakeButton(_recipeChips, "撤去", AccentOrange, () =>
            {
                // 返金は「実際に払った額」の50% (レシピ切替で返金が増える抜け道を塞ぐ)
                s.Credits += fac.PaidAmount / 2;
                s.Facilities.Remove(cell);
                _selectedCell = -1;
                _gridDirty = true;
                RefreshInfo();
            }, 16);

            // レシピ切替チップ (生産設備のみ)
            if (fac.Recipe.HasValue)
            {
                var pool = PlanetSetup.VeinPool(s.PlanetIndex, s.GridSize);
                foreach (var def in ResourceCatalog.All.Values)
                {
                    if (def.MadeBy != fac.Kind) continue;
                    if (fac.Kind == FacilityKind.Miner && (!s.Veins.TryGetValue(cell, out var vr) || vr != def.Id)) continue;
                    var captured = def.Id;
                    var chip = MakeButton(_recipeChips, def.Name, def.Id == fac.Recipe.Value ? AccentTeal : CellColor,
                        () =>
                        {
                            if (captured == fac.Recipe) return;
                            // レシピ切替は有料: 新レシピの現在価格と支払済み額の差額を払う
                            // (安い既定レシピで置いてから切り替える価格すり抜けを防ぐ)
                            double newPrice = FactorySim.FacilityCost(fac.Kind, captured, FactorySim.CountOwned(s, fac.Kind, captured));
                            double charge = Math.Max(0, newPrice - fac.PaidAmount);
                            if (s.Credits < charge) return;
                            s.Credits -= charge;
                            fac.PaidAmount += charge;
                            fac.Recipe = captured;
                            _gridDirty = true;
                            RefreshInfo();
                        }, 16);
                    // その惑星で手に入らない原料を使うレシピはグレーアウト
                    foreach (var input in def.Recipe)
                    {
                        var idef = ResourceCatalog.All[input.Key];
                        if (idef.Tier == ResourceTier.Raw && System.Array.IndexOf(pool, input.Key) < 0)
                            chip.interactable = false;
                    }
                }
            }
        }

        // ---------------- HUD / 資源 ----------------

        private void RefreshHud()
        {
            var s = State;
            if (s == null) return;
            _planetText.text = $"惑星工場長 — {PlanetSetup.PlanetNames[Mathf.Min(s.PlanetIndex, PlanetSetup.PlanetNames.Length - 1)]}";
            _creditsText.text = $"{NumFormat.Jp(s.Credits)} Cr   ★{NumFormat.Jp(s.StarFragments)}   開拓データ {NumFormat.Jp(s.FrontierData)}";
            double need = FactorySim.ShipRequirement(s);
            _devText.text = $"船の完成度 {FactorySim.DevelopmentRate(s) * 100:F0}%  (ロケット部品 {NumFormat.Jp(s.ShippedRocketParts)}/{NumFormat.Jp(need)} ・ 船体パネル {NumFormat.Jp(s.ShippedHullPanels)}/{NumFormat.Jp(need)})";
            bool can = FactorySim.CanEscape(s);
            // 一括整備は組立機の解放 (部品500個生産) 後にだけ出す
            if (_maintainAllButton != null)
                _maintainAllButton.gameObject.SetActive(s.TotalPartsProduced >= FactorySim.AssemblerUnlockParts);
            _escapeButton.interactable = can;
            if (Time.time > _escapeArmUntil) // 確認メッセージ表示中は上書きしない
                _escapeLabel.text = can ? $"脱出する (開拓データ +{NumFormat.Jp(FactorySim.EscapeGainPreview(s))})" : "脱出する (船の完成で解放)";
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
                for (int i = 2; i < _resourceList.childCount; i++) toRemove.Add(_resourceList.GetChild(i).gameObject);
                foreach (var go in toRemove) Destroy(go);
                _resourceLabels.Clear();
                _autoSellButtons.Clear();
                _catalogOrder.Clear();

                int orderIdx = 0;
                foreach (var def in ResourceCatalog.All.Values)
                {
                    _catalogOrder[def.Id] = orderIdx++;
                    var row = new GameObject("Row");
                    row.transform.SetParent(_resourceList, false);
                    var hl = row.AddComponent<HorizontalLayoutGroup>();
                    hl.spacing = 6; hl.childForceExpandHeight = false;
                    var label = MakeText(row.transform, "", 18);
                    _resourceLabels[def.Id] = label;
                    // 製品は売却できない (開拓率に直結するため自動出荷専用)
                    if (def.Tier != ResourceTier.Product)
                    {
                        var captured = def.Id;
                        MakeButton(row.transform, "x10", CellColor, () => { Economy.SellResource(s, captured, 10); }, 15);
                        MakeButton(row.transform, "全部", CellColor, () =>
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
                            Economy.SellResource(s, captured, s.Get(captured));
                        }, 15);
                        var autoBtn = MakeButton(row.transform, "自動", CellColor, () =>
                        {
                            if (s.AutoSellKeep.ContainsKey(captured)) s.AutoSellKeep.Remove(captured);
                            else s.AutoSellKeep[captured] = s.AutoSellKeepDefault;
                        }, 15);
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
            int sibling = 2;
            foreach (var def in ordered)
            {
                double amount = s.Get(def.Id);
                double rate = s.NetRates.TryGetValue(def.Id, out var rv) ? rv : 0;
                var label = _resourceLabels[def.Id];
                string rateText = Math.Abs(rate) >= 0.05 ? $" ({rate:+0.0;-0.0}/s)" : "";
                label.text = $"{def.Name}  {NumFormat.Jp(amount)}{rateText}";
                label.color = rate < -0.01 ? UtilBad : TextColor;
                var rowGo = label.transform.parent.gameObject;
                if (doSort) rowGo.transform.SetSiblingIndex(sibling++);
                rowGo.SetActive(amount > 0 || def.Tier == ResourceTier.Raw);
                if (_autoSellButtons.TryGetValue(def.Id, out var ab))
                {
                    bool on = s.AutoSellKeep.ContainsKey(def.Id);
                    ab.GetComponent<Image>().color = on ? AccentTeal : CellColor;
                    ab.GetComponentInChildren<TextMeshProUGUI>().text = on ? "自動ON" : "自動";
                }
            }
        }

        // ---------------- アップグレード ----------------

        private void RefreshUpgradePanel()
        {
            var s = State;
            if (s == null) return;
            // 見出しと閉じるボタン以外を再構築
            var toRemove = new List<GameObject>();
            for (int i = 2; i < _upgradeList.childCount; i++) toRemove.Add(_upgradeList.GetChild(i).gameObject);
            foreach (var go in toRemove) Destroy(go);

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

            AddStarRow("star_rate", "星のかけら率アップ", 3);
            AddStarRow("star_crit", "クリティカル強化", 5);
            AddStarRow("star_production", "全体生産アップ", 8);

            MakeText(_upgradeList, "開拓ツリー", 24);
            foreach (var node in FrontierTree.Nodes) AddTreeRow(node);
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

        private void AddStarRow(string key, string name, double baseCost)
        {
            var s = State;
            int lv = s.StarUpgrades.TryGetValue(key, out var v) ? v : 0;
            double cost = baseCost * Mathf.Pow(2, lv);
            AddUpgradeRow($"{name} Lv{lv}", $"★{NumFormat.Jp(cost)}",
                s.StarFragments >= cost,
                () => { if (s.StarFragments >= cost) { s.StarFragments -= cost; s.StarUpgrades[key] = lv + 1; } });
        }

        private void AddUpgradeRow(string label, string costLabel, bool affordable, UnityEngine.Events.UnityAction onBuy)
        {
            var row = new GameObject("UpgradeRow");
            row.transform.SetParent(_upgradeList, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8; hl.childForceExpandHeight = false;
            MakeText(row.transform, label, 20);
            var btn = MakeButton(row.transform, costLabel, affordable ? AccentTeal : CellColor,
                () => { onBuy(); RefreshUpgradePanel(); }, 18);
            btn.interactable = affordable;
        }

        // ---------------- その他 ----------------

        private void RefreshTutorial()
        {
            var s = State;
            if (s == null) return;
            TutorialDirector.AdvanceIfComplete(s);
            var step = s.TutorialStep;
            if (step == TutorialStep.Done)
            {
                _tutorialBubble.SetActive(false);
                return;
            }
            _tutorialBubble.SetActive(true);
            _tutorialText.text = TutorialDirector.Lines[step];
            _tutorialAckButton.gameObject.SetActive(step == TutorialStep.Welcome);
        }

        private void OnEscape()
        {
            var s = State;
            if (s == null) return;
            // 脱出はやり直しがきかないので2段階確認にする
            if (Time.time > _escapeArmUntil)
            {
                _escapeArmUntil = Time.time + 3f;
                _escapeLabel.text = "本当に脱出？ (工場・在庫・クレジットはリセット。開拓データと恒久強化は残る) もう一度タップで確定";
                return;
            }
            _escapeArmUntil = -1;
            if (FactorySim.Escape(s) > 0)
            {
                _selectedCell = -1;
                _gridDirty = true;
                SaveSystem.Save(s);
            }
        }
    }
}

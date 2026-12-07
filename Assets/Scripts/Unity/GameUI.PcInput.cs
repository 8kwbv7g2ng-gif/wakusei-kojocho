using System;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// PC (Steam) 向けのキー・マウス操作。GameUI の続き (partial)。
    ///
    /// 入力方式: プロジェクトは Input System パッケージを入れていない (Packages/manifest.json) ので、
    /// 既存の UI と同じ旧 Input Manager を使う。キーは UnityEngine.Input、マスの上のマウスは EventSystem の
    /// ポインタイベントで受ける。旧 Input Manager が無効な設定 (Input System のみ) ではキー操作だけ無効になり、
    /// コンパイルは通る (#if ENABLE_LEGACY_INPUT_MANAGER)。
    ///
    /// キー割り当て:
    ///   1〜6 (テンキー可)      パレットの設備を選ぶ (採掘機 / 精錬炉 / 加工機 / 組立機 / ポート / ベルト)
    ///   Esc                    開いているパネルを閉じる → 配置モードを解除 → カーソルを消す (この順で1つ)
    ///   右クリック             配置モード中: 配置モードを解除 / それ以外: 設備マスを撤去 (返金 50%)
    ///   矢印キー / WASD        グリッドのカーソルを動かす (最初の1回はカーソルを出すだけ。押しっぱなしで連続移動)
    ///   Enter (テンキー可)     カーソルのマスをタップしたのと同じ (配置 / 選択・整備・手伝い / タップ採掘)
    ///   マウスホバー           設備マスの情報 (名前・レシピ・生産レート・稼働率・止まっている理由) を小さく出す
    /// アップグレード画面・不在中レポートが開いている間は Esc (閉じる) 以外のキーと右クリックを受け付けない。
    /// </summary>
    public sealed partial class GameUI
    {
        // 数字キー 1〜6 の順 (パレットの並びと同じ)
        private static readonly FacilityKind[] PaletteOrder =
        {
            FacilityKind.Miner, FacilityKind.Smelter, FacilityKind.Processor,
            FacilityKind.Assembler, FacilityKind.Port, FacilityKind.Belt
        };

        private const string CursorFrameName = "CursorFrame";
        // カーソルの枠: 選択の枠 (クリーム色・外側) と重なっても見えるよう、水色で少し内側に出す
        private static readonly Color CursorFrameColor = new Color(0.45f, 0.82f, 1f, 1f);
        private const float CursorRepeatDelay = 0.35f;
        private const float CursorRepeatInterval = 0.09f;

        private bool _cursorVisible;
        private int _cursorX, _cursorY;
#if ENABLE_LEGACY_INPUT_MANAGER
        private int _repeatDx, _repeatDy; // 押しっぱなしの方向
        private float _repeatAt;
#endif

        private Canvas _canvas;
        private RectTransform _tooltip;
        private TextMeshProUGUI _tooltipText;
        private int _hoverCell = -1; // マウスが乗っているマス (-1 = なし)

        private bool IsModalOpen() =>
            (_upgradePanel != null && _upgradePanel.activeSelf) || (_reportPanel != null && _reportPanel.activeSelf);

        // ---------------- キー・マウス ----------------

        private void HandlePcInput(GameState s)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape)) OnEscapeKey();

            // モーダル (アップグレード画面・不在中レポート) の間はほかの操作を受け付けない
            if (IsModalOpen())
            {
                _repeatDx = _repeatDy = 0;
                return;
            }

            // 右クリック: 配置モード中なら解除、そうでなければマウスの下の設備を撤去
            if (Input.GetMouseButtonDown(1))
            {
                if (_buildMode) CancelBuildMode();
                else if (_hoverCell >= 0 && s.Facilities.ContainsKey(_hoverCell)) RemoveByRightClick(_hoverCell);
            }

            // 数字キー: パレット
            for (int i = 0; i < PaletteOrder.Length; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                {
                    SelectPalette(PaletteOrder[i]);
                    break;
                }
            }

            // カーソル移動 (押した瞬間に1マス、押しっぱなしで連続)
            int dx = 0, dy = 0;
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) dx = -1;
            else if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) dx = 1;
            else if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) dy = -1;   // 上の行へ
            else if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) dy = 1;
            if (dx != 0 || dy != 0)
            {
                MoveCursor(s, dx, dy);
                _repeatDx = dx; _repeatDy = dy;
                _repeatAt = Time.unscaledTime + CursorRepeatDelay;
            }
            else if ((_repeatDx != 0 || _repeatDy != 0) && IsDirectionHeld(_repeatDx, _repeatDy))
            {
                if (Time.unscaledTime >= _repeatAt)
                {
                    MoveCursor(s, _repeatDx, _repeatDy);
                    _repeatAt = Time.unscaledTime + CursorRepeatInterval;
                }
            }
            else _repeatDx = _repeatDy = 0;

            // Enter: カーソルのマスをタップしたのと同じ
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                if (!_cursorVisible) MoveCursor(s, 0, 0); // まだカーソルが無ければ出すだけ
                else OnCellTapped(s.CellIndex(_cursorX, _cursorY));
            }
#endif
        }

#if ENABLE_LEGACY_INPUT_MANAGER
        private static bool IsDirectionHeld(int dx, int dy)
        {
            if (dx < 0) return Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.A);
            if (dx > 0) return Input.GetKey(KeyCode.RightArrow) || Input.GetKey(KeyCode.D);
            if (dy < 0) return Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.W);
            if (dy > 0) return Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.S);
            return false;
        }
#endif

        /// <summary>Esc: 開いているパネルを閉じる → 配置モードを解除 → カーソルを消す (上から1つだけ)。</summary>
        private void OnEscapeKey()
        {
            if (_reportPanel != null && _reportPanel.activeSelf) _reportPanel.SetActive(false);
            else if (_upgradePanel != null && _upgradePanel.activeSelf) _upgradePanel.SetActive(false);
            else if (_buildMode) CancelBuildMode();
            else if (_cursorVisible)
            {
                _cursorVisible = false;
                RefreshSelectionVisuals();
            }
        }

        /// <summary>配置モードを解除する (パレットは未選択の表示に戻る)。</summary>
        private void CancelBuildMode()
        {
            if (!_buildMode) return;
            _buildMode = false;
            RefreshSelectionVisuals();
            _bannerText = "配置モードを解除した";
            _bannerUntil = Time.time + 1.5f;
        }

        /// <summary>右クリックの撤去。返金は撤去ボタンと同じ (払った額の50%)。確認は挟まない。</summary>
        private void RemoveByRightClick(int cell)
        {
            var s = State;
            if (s == null || !s.Facilities.TryGetValue(cell, out var fac)) return;
            string name = KindName(fac.Kind) + (fac.Recipe.HasValue ? $" ({ResourceCatalog.All[fac.Recipe.Value].Name})" : "");
            double refund = RemoveFacility(cell);
            if (refund < 0) return;
            HideTooltip();
            _bannerText = $"撤去: {name}  +{NumFormat.Jp(refund)} Cr (払った額の50%)";
            _bannerUntil = Time.time + 2f;
        }

        // ---------------- グリッドのカーソル ----------------

        private void MoveCursor(GameState s, int dx, int dy)
        {
            if (!_cursorVisible)
            {
                // 最初の1回はカーソルを出すだけ: 選択中のマスがあればそこ、無ければ中央
                _cursorVisible = true;
                if (_selectedCell >= 0)
                {
                    var (sx, sy) = GameState.CellXY(_selectedCell);
                    _cursorX = sx; _cursorY = sy;
                }
                else
                {
                    _cursorX = s.GridSize / 2;
                    _cursorY = s.GridSize / 2;
                }
            }
            else
            {
                _cursorX += dx;
                _cursorY += dy;
            }
            ClampCursor(s);
            RefreshSelectionVisuals();
        }

        private void ClampCursor(GameState s)
        {
            _cursorX = Mathf.Clamp(_cursorX, 0, s.GridSize - 1);
            _cursorY = Mathf.Clamp(_cursorY, 0, s.GridSize - 1);
        }

        /// <summary>カーソルの枠を付け直す (RefreshSelectionVisuals から呼ぶ)。</summary>
        private void RefreshCursorVisual()
        {
            var s = State;
            if (s == null) return;
            if (_cursorVisible) ClampCursor(s); // グリッド拡張・脱出で大きさが変わっても外に出ない
            int cursorCell = _cursorVisible ? s.CellIndex(_cursorX, _cursorY) : -1;
            foreach (var kv in _cells)
                UiSkin.SetFrame(kv.Value.Button, CursorFrameName, CursorFrameColor, kv.Key == cursorCell, 10, 3, inset: 4f);
        }

        // ---------------- パレットのキー表示 ----------------

        /// <summary>パレットのボタンの右上に数字キーを小さく出す (PC のみ。スマホでは出さない)。</summary>
        private void AttachKeyHint(Button btn, FacilityKind kind)
        {
            if (Application.isMobilePlatform) return;
            int index = Array.IndexOf(PaletteOrder, kind);
            if (index < 0) return;
            var hint = MakeText(btn.transform, (index + 1).ToString(), 13, TextAlignmentOptions.TopRight);
            hint.raycastTarget = false;
            hint.color = new Color(TextColor.r, TextColor.g, TextColor.b, 0.55f);
            hint.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var rt = (RectTransform)hint.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(4, 2);
            rt.offsetMax = new Vector2(-6, -3);
        }

        // ---------------- ホバーのツールチップ ----------------

        /// <summary>マスにマウスの出入りの検出を付ける (タッチの出入りは無視する)。</summary>
        private void AttachCellPointer(Button btn, int cell)
        {
            var relay = btn.gameObject.AddComponent<CellPointerRelay>();
            relay.Cell = cell;
            relay.Entered = OnCellPointerEnter;
            relay.Exited = OnCellPointerExit;
        }

        private void OnCellPointerEnter(int cell, PointerEventData e)
        {
            // マウスのポインタ ID は負 (タッチは 0 以上)。タッチでツールチップは出さない
            if (e.pointerId >= 0) return;
            _hoverCell = cell;
            RefreshTooltip();
        }

        private void OnCellPointerExit(int cell, PointerEventData e)
        {
            if (_hoverCell != cell) return;
            _hoverCell = -1;
            HideTooltip(); // 離れたら即消す
        }

        private void BuildTooltip(Canvas canvas)
        {
            _canvas = canvas;
            var go = new GameObject("Tooltip");
            go.transform.SetParent(canvas.transform, false);
            go.AddComponent<Image>();
            UiSkin.StylePanel(go, new Color(0.07f, 0.10f, 0.14f), 0.96f, 8);
            go.GetComponent<Image>().raycastTarget = false; // マウスの当たり判定を奪わない (奪うと出入りがチラつく)
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(10, 10, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fit = go.AddComponent<ContentSizeFitter>();
            fit.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fit.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _tooltip = (RectTransform)go.transform;
            _tooltip.anchorMin = _tooltip.anchorMax = new Vector2(0.5f, 0.5f);
            _tooltip.pivot = new Vector2(0f, 1f);
            _tooltip.sizeDelta = new Vector2(300f, 0f); // 幅は固定 (小さめ)。高さは中身に合わせる
            _tooltipText = MakeText(go.transform, "", 15);
            _tooltipText.raycastTarget = false;
            go.SetActive(false);
        }

        private void HideTooltip()
        {
            if (_tooltip != null && _tooltip.gameObject.activeSelf) _tooltip.gameObject.SetActive(false);
        }

        /// <summary>ツールチップの中身を更新する (ホバー開始時と 0.25 秒ごと)。設備マス以外・モーダル中は消す。</summary>
        private void RefreshTooltip()
        {
            if (_tooltip == null) return;
            var s = State;
            if (s == null || _hoverCell < 0 || IsModalOpen() || !s.Facilities.TryGetValue(_hoverCell, out var fac))
            {
                HideTooltip();
                return;
            }
            string text = TooltipText(s, _hoverCell, fac);
            if (_tooltipText.text != text) _tooltipText.text = text;
            if (!_tooltip.gameObject.activeSelf)
            {
                _tooltip.gameObject.SetActive(true);
                _tooltip.SetAsLastSibling();
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate(_tooltip); // 位置の計算 (はみ出し判定) に高さが要る
            UpdateTooltipPosition();
        }

        /// <summary>マウスの右下に出す。画面の端からはみ出すときは左・上へ回す。</summary>
        private void UpdateTooltipPosition()
        {
            if (_tooltip == null || !_tooltip.gameObject.activeSelf) return;
#if ENABLE_LEGACY_INPUT_MANAGER
            var canvasRect = (RectTransform)_canvas.transform;
            var cam = _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, Input.mousePosition, cam, out var local))
                return;
            const float offset = 18f;
            var half = canvasRect.rect.size * 0.5f;
            var size = _tooltip.rect.size;
            bool flipX = local.x + offset + size.x > half.x;
            bool flipY = local.y - offset - size.y < -half.y;
            _tooltip.pivot = new Vector2(flipX ? 1f : 0f, flipY ? 0f : 1f);
            _tooltip.anchoredPosition = local + new Vector2(flipX ? -offset : offset, flipY ? offset : -offset);
#endif
        }

        /// <summary>
        /// ツールチップの文面: 名前 / レシピ / 生産レート / 稼働率 (止まっていれば理由と原因) / 手伝い・整備・隣接ボーナス。
        /// 稼働率・停止理由・不足資源は Tick が設備に記録した値、原因は TraceBottleneck を使う。
        /// </summary>
        private string TooltipText(GameState s, int cell, PlacedFacility f)
        {
            var connected = FactorySim.ConnectedCells(s);
            bool isConnected = connected.Contains(cell);
            var sb = new StringBuilder();
            string lv = f.Kind != FacilityKind.Belt && f.Kind != FacilityKind.Port ? $" Lv{f.Level}" : "";
            sb.Append("<b>").Append(KindName(f.Kind)).Append(lv).Append("</b>");

            if (!f.Recipe.HasValue)
            {
                if (f.Kind == FacilityKind.Port) sb.Append("\n製品を自動で出荷する");
                else
                {
                    sb.Append("\n設備とポートをつなぐ");
                    sb.Append(isConnected ? "\nポートに接続中" : "\n<color=#E8A090>ポートに繋がっていない</color>");
                }
                return sb.ToString();
            }

            var def = ResourceCatalog.All[f.Recipe.Value];
            sb.Append("\nレシピ: ").Append(def.Name);
            if (Math.Abs(def.OutputCount - 1) > 1e-9) sb.Append($" x{def.OutputCount:0.##}");
            if (def.Recipe.Count > 0)
            {
                sb.Append(" ← ");
                bool first = true;
                foreach (var input in def.Recipe)
                {
                    if (!first) sb.Append(", ");
                    sb.Append(ResourceCatalog.All[input.Key].Name).Append($" x{input.Value:0.##}");
                    first = false;
                }
            }

            double full = NominalOutputRate(s, cell, f, def, connected);
            bool running = f.Stall != StallReason.NotConnected && f.Stall != StallReason.WrongVein;
            double now = running ? full * f.Utilization : 0;
            sb.Append($"\n生産: 約 {now:0.##} 個/秒  (フル稼働 {full:0.##})");

            sb.Append($"\n稼働率 {f.Utilization * 100:F0}%");
            switch (f.Stall)
            {
                case StallReason.NotConnected:
                    sb.Append("  <color=#E8A090>停止: ポートに繋がっていない</color>");
                    break;
                case StallReason.WrongVein:
                    sb.Append("  <color=#E8A090>停止: 鉱脈の上にない</color>");
                    break;
                case StallReason.InputShortage:
                    if (f.MissingInput.HasValue)
                    {
                        sb.Append($"  <color=#E8C070>{ResourceCatalog.All[f.MissingInput.Value].Name}が不足</color>");
                        var trace = FactorySim.TraceBottleneck(s, cell);
                        if (trace.RawResource.HasValue)
                            sb.Append($"\n原因: {ResourceCatalog.All[trace.RawResource.Value].Name}の採掘が足りない");
                        else if (trace.FacilityCell >= 0 && trace.FacilityCell != cell
                                 && s.Facilities.TryGetValue(trace.FacilityCell, out var culprit))
                        {
                            var (cx, cy) = GameState.CellXY(trace.FacilityCell);
                            string what = culprit.Recipe.HasValue ? $" ({ResourceCatalog.All[culprit.Recipe.Value].Name})" : "";
                            sb.Append($"\n原因: {KindName(culprit.Kind)}{what} の能力不足 [{cx + 1},{cy + 1}]");
                        }
                    }
                    break;
            }
            if (f.HelpSecondsLeft > 0)
                sb.Append($"\n⚡手伝い中 x{FactorySim.HelpMultiplier(s, f):0.#}  あと{Mathf.Ceil((float)f.HelpSecondsLeft)}秒");
            if (f.MaintainedSecondsLeft > 0)
                sb.Append($"\n整備 あと {FormatDuration(f.MaintainedSecondsLeft)}");
            double bonus = FactorySim.AdjacencyBonus(s, cell, connected);
            if (bonus > 0) sb.Append($"\n隣接ボーナス +{bonus * 100:F0}%");
            return sb.ToString();
        }

        /// <summary>
        /// フル稼働 (材料が足りている・オンライン) のときの生産量 (個/秒)。手伝いは含めない。
        /// Core に設備ごとのレートを返す API が無いので、FactorySim.Tick の希望サイクル数と同じ公開の部品で組み立てる
        /// (Tick 側の式が変わったらここも合わせること)。
        /// </summary>
        private static double NominalOutputRate(GameState s, int cell, PlacedFacility f, ResourceDef def,
            System.Collections.Generic.HashSet<int> connected)
        {
            return def.OutputCount * def.BaseRate * f.Level * FactorySim.GlobalBoost(s)
                * (1.0 + FactorySim.AdjacencyBonus(s, cell, connected))
                * PlanetSetup.PlanetModifier(s.PlanetIndex, def.Id)
                * (def.Tier == ResourceTier.Product ? FrontierTree.ProductRateMultiplier(s) : 1.0);
        }
    }

    /// <summary>マスのポインタの出入りを GameUI へ渡すだけの部品 (マスのボタンに付ける)。</summary>
    internal sealed class CellPointerRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public int Cell;
        public Action<int, PointerEventData> Entered;
        public Action<int, PointerEventData> Exited;

        public void OnPointerEnter(PointerEventData eventData) => Entered?.Invoke(Cell, eventData);
        public void OnPointerExit(PointerEventData eventData) => Exited?.Invoke(Cell, eventData);
    }
}

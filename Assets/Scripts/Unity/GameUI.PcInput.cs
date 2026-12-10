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
    ///   1〜4 (テンキー可)      パレットの設備を選ぶ (採掘機 / 精錬炉 / 加工機 / 組立機)。そのステージに切り替わる
    ///   Q / E                  ステージのタブを左右に切り替える (採掘 / 精錬 / 加工 / 組立)
    ///   Space                  ピッケルで掘る (押しっぱなしで連続。選んだ鉱脈、無ければ中央に近い鉱脈)
    ///   マウスホイール         フィールドのズーム (カーソルの位置を中心に)。ドラッグでパン
    ///   Esc                    開いているパネルを閉じる → 配置モード・確認待ち・カーソルを解除 → 終了の確認 (この順で1つ)
    ///                          Android の戻るボタンも Esc として届き、同じ階層に従う (GameUI.Guidance.cs)
    ///   右クリック             配置モード中: 配置モードを解除 / それ以外: 設備マスを撤去 (返金 50%)
    ///                          組立機など高額な設備は1回目で確認待ちになり、3秒以内の2回目で撤去
    ///   矢印キー / WASD        グリッドのカーソルを動かす (最初の1回はカーソルを出すだけ。押しっぱなしで連続移動)
    ///   Enter (テンキー可)     カーソルのマスをタップしたのと同じ (配置 / 選択・整備・手伝い / タップ採掘)
    ///   マウスホバー           設備マスの情報 (名前・レシピ・生産レート・稼働率・止まっている理由) を小さく出す
    /// アップグレード画面・不在中レポート・終了の確認が開いている間は Esc (閉じる) 以外のキーと右クリックを受け付けない。
    /// </summary>
    public sealed partial class GameUI
    {
        // 数字キー 1〜4 の順 (パレットの並びと同じ。フェーズ2でポートとベルトは外した)
        private static readonly FacilityKind[] PaletteOrder =
        {
            FacilityKind.Miner, FacilityKind.Smelter, FacilityKind.Processor, FacilityKind.Assembler,
            FacilityKind.Belt // 5 キー: ベルト輸送の解放後だけ (SelectPalette が解放前は何もしない)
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
            _portraitLocked // 縦画面の「横画面専用」表示 (GameUI.Portrait.cs)
            || (_upgradePanel != null && _upgradePanel.activeSelf) || (_reportPanel != null && _reportPanel.activeSelf)
            || IsQuitDialogOpen() || IsOrnamentPanelOpen() || IsQuestPanelOpen() || IsSharedPanelOpen() || IsNamePanelOpen();

        // ---------------- キー・マウス ----------------

        private void HandlePcInput(GameState s)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!_portraitLocked && Input.GetKeyDown(KeyCode.Escape)) OnEscapeKey();

            // モーダル (アップグレード画面・不在中レポート) の間はほかの操作を受け付けない
            if (IsModalOpen())
            {
                _repeatDx = _repeatDy = 0;
                return;
            }

            // 右クリック: 配置モード・装飾品の装着モード中なら解除、そうでなければマウスの下の設備を撤去
            if (Input.GetMouseButtonDown(1))
            {
                if (_buildMode) CancelBuildMode();
                else if (IsAttachMode) CancelAttach();
                else if (_hoverCell >= 0 && s.Facilities.ContainsKey(_hoverCell)) RequestRemove(_hoverCell, "もう一度右クリック");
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

            // Q / E: ステージの切り替え
            if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.E))
            {
                int i = Array.IndexOf(StageOrder, _stage) + (Input.GetKeyDown(KeyCode.E) ? 1 : -1);
                SwitchStage(StageOrder[(i + StageOrder.Length) % StageOrder.Length], true);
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
                else OnCellTapped(Board.Cell(_stage, _cursorX, _cursorY));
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

        /// <summary>配置モードを解除する (パレットは未選択の表示に戻る)。</summary>
        private void CancelBuildMode()
        {
            if (!_buildMode) return;
            _buildMode = false;
            RefreshSelectionVisuals();
            _bannerText = "建設モードを解除した"; // ボタンの名前 (「建設モード」) に揃える
            _bannerUntil = Time.time + 1.5f;
        }

        // ---------------- グリッドのカーソル ----------------

        private void MoveCursor(GameState s, int dx, int dy)
        {
            if (!_cursorVisible)
            {
                // 最初の1回はカーソルを出すだけ: 選択中のマスがあればそこ、無ければ中央
                _cursorVisible = true;
                var (x0, y0, size) = Board.Bounds(s, _stage);
                if (_selectedCell >= 0 && Board.StageOf(_selectedCell) == _stage)
                {
                    var (sx, sy) = Board.XY(_selectedCell);
                    _cursorX = sx; _cursorY = sy;
                }
                else
                {
                    _cursorX = x0 + size / 2;
                    _cursorY = y0 + size / 2;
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
            var (x0, y0, size) = Board.Bounds(s, _stage);
            _cursorX = Mathf.Clamp(_cursorX, x0, x0 + size - 1);
            _cursorY = Mathf.Clamp(_cursorY, y0, y0 + size - 1);
        }

        /// <summary>カーソルの枠を付け直す (RefreshSelectionVisuals から呼ぶ)。</summary>
        private void RefreshCursorVisual()
        {
            var s = State;
            if (s == null) return;
            if (_cursorVisible) ClampCursor(s); // 鉱石の解放・脱出で大きさが変わっても外に出ない
            int cursorCell = _cursorVisible ? Board.Cell(_stage, _cursorX, _cursorY) : -1;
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
            var sb = new StringBuilder();
            string lv = f.Kind != FacilityKind.Belt && f.Kind != FacilityKind.Port ? $" Lv{f.Level}" : "";
            sb.Append("<b>").Append(KindName(f.Kind)).Append(lv).Append("</b>");

            if (!f.Recipe.HasValue)
            {
                sb.Append("\n(旧セーブの残り。撤去できる)");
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

            // Tick と同じ式 (Core に一本化): 装飾品・プレイ時間ブーストを含む (フェーズ2で隣接ボーナスは廃止)
            double full = FactorySim.OutputRate(s, def.Id, f.Level, FactorySim.CellMultiplier(s, cell));
            bool running = f.Stall != StallReason.WrongVein;
            double now = running ? full * f.Utilization : 0;
            sb.Append($"\n生産: 約 {now:0.##} 個/秒  (フル稼働 {full:0.##})");
            sb.Append(RateBreakdown(s, cell, f));

            sb.Append($"\n稼働率 {f.Utilization * 100:F0}%");
            switch (f.Stall)
            {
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
                sb.Append($"\n{Glyph.Help}手伝い中 x{FactorySim.HelpMultiplier(s, f):0.#}  あと{Mathf.Ceil((float)f.HelpSecondsLeft)}秒");
            if (f.MaintainedSecondsLeft > 0)
                sb.Append($"\n整備 あと {FormatDuration(f.MaintainedSecondsLeft)}");
            var orn = Ornaments.AttachedAt(s, cell);
            if (orn.HasValue)
            {
                double ob = Ornaments.Bonus(s, cell);
                sb.Append($"\n◆{orn.Value.Name}").Append(ob > 0 ? "" : "  <color=#E8A090>(この設備には効かない)</color>");
            }
            if (PlayBoost.IsActive(s) && s.BoostCell == cell)
                sb.Append($"\n<color=#FFCC4D>★ごほうびブースト x2  あと {FormatMmSs(s.BoostSecondsLeft)}</color>");
            var suggest = SwitchSuggestion(f);
            if (suggest.HasValue)
                sb.Append($"\n<color=#8FD6CF>必要数に到達。「{ResourceCatalog.All[suggest.Value].Name}」への切替がおすすめ</color>");
            return sb.ToString();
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

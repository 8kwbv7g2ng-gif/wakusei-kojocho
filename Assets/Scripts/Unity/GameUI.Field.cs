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
    /// フェーズ2の中央カラム: ステージのタブ・フィールドのズーム/パン・ピッケルのボタン・鉱石の解放の演出。GameUI の続き (partial)。
    ///
    /// 操作 (スマホ・PC 共通):
    /// - ドラッグでパン。動かした量が EventSystem のドラッグのしきい値 (端末の dpi から決める) を超えたらドラッグになり、
    ///   そのマスのタップ (クリック) は EventSystem が取り消すので、タップ・選択と二重には動かない
    /// - 2本指のピンチ、またはマウスホイールでズーム (指・カーソルの位置を中心に)
    /// - ステージは上のタブで切り替える。ステージごとにズームと位置を覚えておく
    /// - ピッケルのボタン: 押した瞬間に1回振り、押しっぱなしで毎秒「振る速さ」回 (Core の PickaxeSwing)。PC は Space でも
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>マスの基準の一辺 (ズーム 1 のとき)。</summary>
        private const float FieldCellSize = 80f;
        /// <summary>採掘場を開いたときに横 (または縦) に見えるマスの数 (この数が見える倍率に FieldDefaultZoomBoost を掛ける)。</summary>
        private const int FieldDefaultCells = 11;
        /// <summary>
        /// 採掘場を開いたときの倍率の上乗せ (UI 修正 第2弾: スマホでマスが小さいとの声で、初期のマスを 1.25 倍に。
        /// 見える窓に 11 マス → 約 8.8 マス)。ズームの範囲 (全体が入る倍率 〜 4 マスの倍率) は変えない。
        /// </summary>
        private const float FieldDefaultZoomBoost = 1.25f;
        /// <summary>一番寄ったときに見えるマスの数。</summary>
        private const int FieldMinCells = 4;
        private const float WheelZoomStep = 1.12f;

        private static readonly Stage[] StageOrder = { Stage.Mining, Stage.Smelting, Stage.Processing, Stage.Assembly };

        private Stage _stage = Stage.Mining;
        private RectTransform _viewport;
        // フィールドの「見える窓」(中央カラムのタブと下の操作パネルの間)。フィールド自体は画面全体に敷き、左右カラムの下にも続く。
        // ズームの範囲・初期の倍率・パンの範囲・初期位置 (ポートを窓の真ん中に) はこの枠で決める
        private RectTransform _fieldFocus;
        private float _zoom = 1f;
        private Vector2 _pan;
        private bool _viewInitialized;
        private readonly Dictionary<Stage, (float zoom, Vector2 pan)> _stageViews = new Dictionary<Stage, (float, Vector2)>();
        private readonly Dictionary<Stage, Button> _stageTabs = new Dictionary<Stage, Button>();
        private readonly Dictionary<Stage, TextMeshProUGUI> _stageTabLabels = new Dictionary<Stage, TextMeshProUGUI>();
        private Vector2 _dragLast;
        private bool _dragging;
        private float _pinchLast = -1f;
        // ピンチ (2本指) の操作中か。始まったら指が全部離れるまで (+少し) マスのタップを受けない
        // (UI 修正 第3弾: 動かさなかった方の指を離したとき、その下のマスがタップされて設置・選択が起きていた)
        private bool _pinchGesture;
        private float _pinchBlockUntil;
        private const float PinchTapBlockSeconds = 0.15f;

        /// <summary>いまはマスのタップを受けないか (ピンチの最中と直後)。</summary>
        private bool CellTapBlockedByPinch()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount >= 2) return true;
#endif
            return _pinchGesture || Time.unscaledTime < _pinchBlockUntil;
        }

        private Button _pickaxeButton;
        private Image _pickaxeIcon;
        private TextMeshProUGUI _pickaxeLabel;
        private readonly TapSystem.PickaxeSwing _swing = new TapSystem.PickaxeSwing();
        private bool _pickaxeHeld;

        // 解放の演出: 前回見た解放数と惑星 (増えたら新しいリングを光らせる)
        private int _oresSeen = -1;
        private int _planetSeen = -1;
        private readonly List<int> _pendingRingGlow = new List<int>();

        // ---------------- 作る ----------------

        /// <summary>中央カラムの上端: ステージのタブ (採掘 / 精錬 / 加工 / 組立)。</summary>
        private void BuildStageTabs(Transform center)
        {
            var row = new GameObject("StageTabs");
            row.transform.SetParent(center, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 8;
            hl.childForceExpandHeight = false;
            hl.childForceExpandWidth = true;
            hl.childAlignment = TextAnchor.MiddleLeft;
            SetAnchors((RectTransform)row.transform, new Vector2(0, 1), new Vector2(1, 1),
                new Vector2(PanelPad, -(PanelPad + 52)), new Vector2(-(PanelPad + 96), -PanelPad));
            foreach (var st in StageOrder)
            {
                var captured = st;
                var btn = MakeButton(row.transform, Board.StageName(st), CellColor, () => SwitchStage(captured, true), 21, 52);
                AttachIcon(btn, IconLibrary.Facility(Board.KindFor(st)), 28);
                _stageTabs[st] = btn;
                _stageTabLabels[st] = btn.GetComponentInChildren<TextMeshProUGUI>();
            }
        }

        /// <summary>
        /// フィールドの窓 (はみ出しを切る) と、その中で動かす中身 (マスの GridLayoutGroup)。中身の大きさは固定のマスの大きさで決め、
        /// 拡大・位置は localScale と anchoredPosition だけで動かす (レイアウトの再計算をしない)。
        /// </summary>
        private RectTransform BuildFieldViewport(Transform center, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var vpGo = new GameObject("FieldViewport", typeof(RectTransform));
            vpGo.transform.SetParent(center, false);
            _viewport = (RectTransform)vpGo.transform;
            SetAnchors(_viewport, anchorMin, anchorMax, offsetMin, offsetMax);
            // 空いたところのドラッグ・ホイールも受けるための透明な面
            var hit = vpGo.AddComponent<Image>();
            hit.color = new Color(0f, 0f, 0f, 0f);
            vpGo.AddComponent<RectMask2D>();
            var input = vpGo.AddComponent<FieldViewportInput>();
            input.Began = OnFieldDragBegin;
            input.Moved = OnFieldDrag;
            input.Ended = OnFieldDragEnd;
            input.Scrolled = OnFieldScroll;

            var gridGo = new GameObject("Grid", typeof(RectTransform));
            gridGo.transform.SetParent(_viewport, false);
            var rt = (RectTransform)gridGo.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            var layout = gridGo.AddComponent<GridLayoutGroup>();
            layout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            layout.spacing = new Vector2(GridSpacing, GridSpacing);
            layout.padding = new RectOffset(GridPad, GridPad, GridPad, GridPad);
            layout.cellSize = new Vector2(FieldCellSize, FieldCellSize);
            layout.childAlignment = TextAnchor.UpperLeft;
            _gridRoot = gridGo.transform;

            // ドラッグとタップの切り分け: 指の太さを考えて、しきい値を dpi から決める (既定の 10px は高 dpi の端末で小さすぎる)
            var es = EventSystem.current;
            if (es != null)
            {
                float dpi = Screen.dpi > 1f ? Screen.dpi : 96f;
                es.pixelDragThreshold = Mathf.Max(10, Mathf.RoundToInt(dpi * 0.07f));
            }
            return _viewport;
        }

        /// <summary>フィールドの見える窓 (Graphic を持たない枠。タップは下のマスに届く)。</summary>
        private void BuildFieldFocus(Transform center, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = new GameObject("FieldFocus", typeof(RectTransform));
            go.transform.SetParent(center, false);
            _fieldFocus = (RectTransform)go.transform;
            SetAnchors(_fieldFocus, anchorMin, anchorMax, offsetMin, offsetMax);
        }

        /// <summary>ピッケルのボタン (見える窓の右下に重ねる)。押した瞬間と押しっぱなしで振る。</summary>
        private void BuildPickaxeButton(Transform center)
        {
            _pickaxeButton = MakeButton(center, "", AccentTeal, () => { }, 15, 112);
            _pickaxeButton.onClick.RemoveAllListeners(); // 振るのは押した瞬間 (離したときのクリック音も鳴らさない)
            var rt = (RectTransform)_pickaxeButton.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(_fieldFocus.anchorMax.x, _fieldFocus.anchorMin.y);
            rt.pivot = new Vector2(1f, 0f);
            rt.sizeDelta = new Vector2(140f, 128f); // 第3弾: 下の2行 (名前・1振りの個数と速さ) をスマホでも読める大きさに
            rt.anchoredPosition = new Vector2(_fieldFocus.offsetMax.x - 10f, _fieldFocus.offsetMin.y + 10f);
            _pickaxeButton.GetComponent<LayoutElement>().ignoreLayout = true;
            _pickaxeIcon = MakeImage(_pickaxeButton.transform, "PickaxeIcon", UiIcons.Pickaxe(), Color.white,
                new Vector2(0.22f, 0.40f), new Vector2(0.78f, 0.95f));
            _pickaxeLabel = _pickaxeButton.GetComponentInChildren<TextMeshProUGUI>();
            var lrt = (RectTransform)_pickaxeLabel.transform;
            lrt.anchorMin = new Vector2(0f, 0f);
            lrt.anchorMax = new Vector2(1f, 0.40f);
            lrt.offsetMin = new Vector2(4f, 2f);
            lrt.offsetMax = new Vector2(-4f, 0f);
            _pickaxeLabel.enableAutoSizing = true;
            _pickaxeLabel.fontSizeMin = 13;
            _pickaxeLabel.fontSizeMax = 18;
            var hold = _pickaxeButton.gameObject.AddComponent<HoldRelay>();
            hold.Down = () => PressPickaxe(fromKey: false);
            hold.Up = ReleasePickaxe;
        }

        // ---------------- ステージ ----------------

        /// <summary>表示するステージを切り替える。fromTab なら案内も出す。</summary>
        private void SwitchStage(Stage stage, bool fromTab)
        {
            if (_stage == stage && _viewInitialized) return;
            ProbeNoteStage(stage, fromTab); // 確かめ用 (URL に touchprobe=1 のときだけ。GameUI.Probe.cs)
            SaveStageView();
            _stage = stage;
            _selectedCell = Board.StageOf(_selectedCell) == stage ? _selectedCell : -1;
            _cursorVisible = false;
            bool keepBelt = _paletteKind == FacilityKind.Belt && Belts.AllowedOn(stage); // ベルトは採掘場以外ならどのステージでも置ける
            if (_buildMode && !keepBelt && Board.StageFor(_paletteKind) != stage)
            {
                // 別のステージの設備を選んだままなら、そのステージの設備に持ち替える
                _paletteKind = Board.KindFor(stage);
            }
            _gridDirty = true;
            RebuildGrid();
            if (fromTab && State != null) ShowBanner(StageHint(State, stage), 2.5f);
            RefreshInfo();
        }

        private static string StageHint(GameState s, Stage stage)
        {
            int n = Board.CountOn(s, stage);
            switch (stage)
            {
                case Stage.Mining:
                    return $"採掘場: 鉱脈を選んでピッケルで掘る / 採掘機を鉱脈に置く (中央は出荷ポート)";
                case Stage.Smelting:
                    return $"精錬: 掘った資源から素材を作る ({n}/{Board.StageSize * Board.StageSize} マス使用)。資源は在庫から自動で流れる";
                case Stage.Processing:
                    return $"加工: 素材から部品を作る ({n}/{Board.StageSize * Board.StageSize} マス使用)";
                default:
                    return $"組立: 部品から製品・船の部品を作る ({n}/{Board.StageSize * Board.StageSize} マス使用)";
            }
        }

        /// <summary>タブの見た目: 選んでいるステージ、止まっている設備のあるステージに印 (チュートリアルの強調は GameUI.TutorialFocus.cs)。</summary>
        private void RefreshStageTabs(GameState s)
        {
            KeepViewportFitted();
            foreach (var st in StageOrder)
            {
                if (!_stageTabs.TryGetValue(st, out var btn)) continue;
                bool sel = st == _stage;
                Tint(btn, sel ? AccentTeal : CellColor);
                UiSkin.SetSelected(btn, sel);
                int stalled = 0, total = 0;
                foreach (var kv in s.Facilities)
                {
                    if (Board.StageOf(kv.Key) != st || !kv.Value.Recipe.HasValue) continue;
                    total++;
                    if (kv.Value.Stall != StallReason.None) stalled++;
                }
                string label = Board.StageName(st) + (total > 0 ? $" {total}" : "") + (stalled > 0 ? $" {Glyph.Warn}" : "");
                SetTextIfChanged(_stageTabLabels[st], label);
            }
        }

        // ---------------- ズームとパン ----------------

        /// <summary>今のステージの中身の大きさ (ズーム 1)。</summary>
        private Vector2 FieldContentSize(int size)
        {
            float side = GridPad * 2 + size * FieldCellSize + (size - 1) * GridSpacing;
            return new Vector2(side, side);
        }

        private readonly Vector3[] _focusCorners = new Vector3[4];

        /// <summary>
        /// 見える窓の範囲を、フィールドの窓 (画面全体) の中心を原点とする座標で。
        /// 起動直後でまだ大きさが決まっていないときは、基準解像度 (1920x1080) での変更前の窓の大きさ・中心はずれなし。
        /// </summary>
        private Rect FocusRect()
        {
            if (_viewport != null && _fieldFocus != null && _viewport.rect.size.x >= 1f && _fieldFocus.rect.size.x >= 1f)
            {
                _fieldFocus.GetWorldCorners(_focusCorners);
                Vector2 a = _viewport.InverseTransformPoint(_focusCorners[0]);
                Vector2 b = _viewport.InverseTransformPoint(_focusCorners[2]);
                var c = _viewport.rect.center;
                return Rect.MinMaxRect(a.x - c.x, a.y - c.y, b.x - c.x, b.y - c.y);
            }
            var fallback = new Vector2(0.49f * 1920f - 2f * ColumnGap, 0.66f * (1080f - ColumnTop - EdgeGap));
            return new Rect(-fallback.x * 0.5f, -fallback.y * 0.5f, fallback.x, fallback.y);
        }

        /// <summary>見える窓の大きさ (ズームの範囲・初期の倍率に使う)。</summary>
        private Vector2 ViewportSize() => FocusRect().size;

        /// <summary>ズームの範囲: 全体が入る倍率 〜 FieldMinCells マスが見える倍率。</summary>
        private (float min, float max) ZoomRange(int size)
        {
            var vp = ViewportSize();
            var content = FieldContentSize(size);
            float fit = Mathf.Min(vp.x / content.x, vp.y / content.y);
            float close = Mathf.Min(vp.x, vp.y) / (FieldMinCells * (FieldCellSize + GridSpacing));
            float min = Mathf.Min(fit, 1f);
            return (min, Mathf.Max(min, close));
        }

        private float DefaultZoom(Stage stage, int size)
        {
            var (min, max) = ZoomRange(size);
            if (stage != Stage.Mining) return min; // 8×8 のステージは全体が見える大きさで開く
            var vp = ViewportSize();
            // 吹き出しで本体を下げている間も、マスの大きさは吹き出しが無いときと同じにする (窓が低くなった分は上下が見切れるだけ)
            if (_bodyInsetApplied) vp.y += TutorialBubbleHeight + EdgeGap;
            int cells = Mathf.Min(size, FieldDefaultCells);
            float z = Mathf.Min(vp.x, vp.y) / (cells * (FieldCellSize + GridSpacing) + GridPad * 2) * FieldDefaultZoomBoost;
            return Mathf.Clamp(z, min, max);
        }

        private void SaveStageView() => _stageViews[_stage] = (_zoom, _pan);

        private Vector2 _laidOutViewport;
        private Vector2 _laidOutFocusCenter;
        private readonly HashSet<Stage> _touchedStages = new HashSet<Stage>();

        /// <summary>
        /// 窓の大きさが変わったとき (起動直後に大きさが決まった・画面の回転・カラムの折りたたみ): まだ動かしていないステージは
        /// 既定のズームを取り直し、動かしたステージは範囲に収め直す。
        /// </summary>
        private void KeepViewportFitted()
        {
            if (_viewport == null || !_viewInitialized) return;
            if (_viewport.rect.size.x < 1f) return;
            // 見える窓の大きさ・位置 (カラムの折りたたみ・吹き出しの出し入れで動く) が変わったときだけ
            var focus = FocusRect();
            if (Mathf.Approximately(focus.width, _laidOutViewport.x) && Mathf.Approximately(focus.height, _laidOutViewport.y)
                && Vector2.Distance(focus.center, _laidOutFocusCenter) < 0.5f) return;
            _laidOutViewport = focus.size;
            _laidOutFocusCenter = focus.center;
            int side = CurrentFieldSize();
            if (!_touchedStages.Contains(_stage))
            {
                _zoom = DefaultZoom(_stage, side);
                _pan = Vector2.zero;
            }
            ApplyFieldTransform(side);
            SaveStageView();
        }

        /// <summary>遊ぶデータが変わったとき: 採掘場から、既定のズームで開き直す。</summary>
        private void ResetFieldView()
        {
            ReleasePickaxe();
            _stageViews.Clear();
            _touchedStages.Clear();
            _stage = Stage.Mining;
            _viewInitialized = false;
            _oresSeen = -1;
            _pendingRingGlow.Clear();
            _gridDirty = true;
        }

        /// <summary>RebuildGrid から: 中身の大きさを決め、覚えておいたズームと位置を戻す (無ければ既定)。</summary>
        private void LayoutFieldContent(GameState s, int size)
        {
            var rt = (RectTransform)_gridRoot;
            rt.sizeDelta = FieldContentSize(size);
            // 同じステージの作り直し (設置・撤去など) はいまのズームと位置のまま。ステージを替えたら覚えておいた値に戻す
            if (!_viewInitialized || _laidOutStage != _stage)
            {
                if (_stageViews.TryGetValue(_stage, out var v)) { _zoom = v.zoom; _pan = v.pan; }
                else { _zoom = DefaultZoom(_stage, size); _pan = Vector2.zero; }
            }
            _laidOutStage = _stage;
            _viewInitialized = true;
            ApplyFieldTransform(size);
        }

        private Stage _laidOutStage;

        private int CurrentFieldSize()
        {
            var s = State;
            return s == null ? Board.StageSize : Board.Bounds(s, _stage).size;
        }

        private void ApplyFieldTransform(int size)
        {
            if (_gridRoot == null) return;
            var (min, max) = ZoomRange(size);
            _zoom = Mathf.Clamp(_zoom, min, max);
            // パンの範囲: フィールドの端が見える窓の端まで来るところまで (窓より小さいときは窓の真ん中)。
            // _pan は見える窓の中心からのずれ。0 のときポート (フィールドの中心) が窓の真ん中に来る
            var focus = FocusRect();
            var content = FieldContentSize(size) * _zoom;
            float lx = Mathf.Max(0f, (content.x - focus.width) * 0.5f);
            float ly = Mathf.Max(0f, (content.y - focus.height) * 0.5f);
            _pan = new Vector2(Mathf.Clamp(_pan.x, -lx, lx), Mathf.Clamp(_pan.y, -ly, ly));
            var rt = (RectTransform)_gridRoot;
            rt.localScale = new Vector3(_zoom, _zoom, 1f);
            rt.anchoredPosition = focus.center + _pan;
            UpdateCellWindowMask(force: false);
        }

        /// <summary>見える窓の外のマスの濃さ。</summary>
        private const float OutsideWindowAlpha = 0.3f;

        /// <summary>窓の内外を判定するときの内側への余白 (Canvas の単位)。縁ちょうどのマスを外にする。</summary>
        private const float WindowEdgeInset = 1f;

        /// <summary>
        /// UI 修正 第3弾 (タッチのずれ): 見える窓の外 (タブの並び・左右カラム・下の操作パネルの下) に出ているマスは、
        /// 真ん中が窓の外なら薄くして押せなくする。以前は窓の外のマスも同じ濃さで透けて見え、押すと上に重なった
        /// タブ (ステージが切り替わる)・パレット・資源の行が反応して、「触ったマスと違う物が反応する」になっていた。
        /// タブの隙間など上に何も無い所のマスは、薄いまま押しても反応しない (見えている濃いマスだけが押せる)。
        /// マスの位置はレイアウトの計算を待たずに、並べ方 (GridLayoutGroup の設定) から直接求める。
        /// </summary>
        private void UpdateCellWindowMask(bool force)
        {
            var s = State;
            if (s == null || _gridRoot == null || _cells.Count == 0) return;
            var (x0, y0, size) = Board.Bounds(s, _stage);
            // 縁ちょうどのマスは窓の外として扱う: 最大ズームでは窓の短い辺がちょうど FieldMinCells (4) マスぶんになり、
            // 縁がマスの真ん中を通る。縁の上のマスを内とするか外とするかが小数の丸めで変わらないように、少し内側で判定する
            var focus = FocusRect();
            focus = Rect.MinMaxRect(focus.xMin + WindowEdgeInset, focus.yMin + WindowEdgeInset, focus.xMax - WindowEdgeInset, focus.yMax - WindowEdgeInset);
            var origin = ((RectTransform)_gridRoot).anchoredPosition;
            var content = FieldContentSize(size);
            float step = FieldCellSize + GridSpacing;
            foreach (var kv in _cells)
            {
                var v = kv.Value;
                if (v.WindowGroup == null) continue;
                var (x, y) = Board.XY(kv.Key);
                float lx = -content.x * 0.5f + GridPad + (x - x0) * step + FieldCellSize * 0.5f;
                float ly = content.y * 0.5f - GridPad - (y - y0) * step - FieldCellSize * 0.5f;
                bool inside = focus.Contains(origin + new Vector2(lx, ly) * _zoom);
                if (!force && inside == v.InsideWindow) continue;
                v.InsideWindow = inside;
                v.WindowGroup.alpha = inside ? 1f : OutsideWindowAlpha;
                v.WindowGroup.blocksRaycasts = inside; // interactable は触らない (ボタンの無効色に変わらないように)
            }
        }

        /// <summary>窓の中の点 (窓の中心が原点) を中心に、倍率を factor 倍する。</summary>
        private void ZoomAt(Vector2 localPoint, float factor)
        {
            int size = CurrentFieldSize();
            var (min, max) = ZoomRange(size);
            float next = Mathf.Clamp(_zoom * factor, min, max);
            if (Mathf.Approximately(next, _zoom)) return;
            var q = localPoint - FocusRect().center; // _pan は見える窓の中心からのずれ
            _pan = q - (q - _pan) * (next / _zoom);
            _zoom = next;
            ApplyFieldTransform(size);
        }

        private bool ScreenToViewport(Vector2 screen, Camera cam, out Vector2 local)
        {
            local = Vector2.zero;
            if (_viewport == null) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_viewport, screen, cam, out var p)) return false;
            // pivot 基準の座標を、窓の中心が原点の座標にする
            var r = _viewport.rect;
            local = p - r.center;
            return true;
        }

        private void OnFieldDragBegin(PointerEventData e)
        {
            _dragging = ScreenToViewport(e.position, e.pressEventCamera, out _dragLast);
        }

        private void OnFieldDrag(PointerEventData e)
        {
            if (!_dragging || _pinchLast > 0f) return; // ピンチ中はパンしない
            if (!ScreenToViewport(e.position, e.pressEventCamera, out var p)) return;
            _pan += p - _dragLast;
            _dragLast = p;
            _touchedStages.Add(_stage);
            ApplyFieldTransform(CurrentFieldSize());
        }

        private void OnFieldDragEnd(PointerEventData e)
        {
            _dragging = false;
            SaveStageView();
        }

        private void OnFieldScroll(PointerEventData e)
        {
            if (Mathf.Abs(e.scrollDelta.y) < 0.01f) return;
            if (!ScreenToViewport(e.position, e.enterEventCamera, out var p)) p = Vector2.zero;
            ZoomAt(p, Mathf.Pow(WheelZoomStep, Mathf.Clamp(e.scrollDelta.y, -3f, 3f)));
            _touchedStages.Add(_stage);
            SaveStageView();
        }

        /// <summary>毎フレーム: 2本指のピンチ (旧 Input Manager のタッチ)。</summary>
        private void HandlePinch()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.touchCount >= 2) _pinchGesture = true;
            else if (Input.touchCount == 0 && _pinchGesture)
            {
                _pinchGesture = false;
                _pinchBlockUntil = Time.unscaledTime + PinchTapBlockSeconds;
            }
            if (_viewport == null || Input.touchCount < 2 || IsModalOpen())
            {
                if (_pinchLast > 0f) SaveStageView();
                _pinchLast = -1f;
                return;
            }
            var a = Input.GetTouch(0).position;
            var b = Input.GetTouch(1).position;
            float dist = Vector2.Distance(a, b);
            var cam = _canvas != null && _canvas.renderMode != RenderMode.ScreenSpaceOverlay ? _canvas.worldCamera : null;
            if (!ScreenToViewport((a + b) * 0.5f, cam, out var mid)) return;
            if (_pinchLast > 0f && dist > 1f) { ZoomAt(mid, dist / _pinchLast); _touchedStages.Add(_stage); }
            _pinchLast = dist;
            _dragging = false; // ピンチの後に残った1本指でパンが跳ねないように
#endif
        }

        // ---------------- ピッケル ----------------

        /// <summary>ピッケルで掘る対象: 選んでいる鉱脈 (採掘機が載っていてもよい)。</summary>
        private int PickaxeTarget(GameState s)
            => _selectedCell >= 0 && Board.StageOf(_selectedCell) == Stage.Mining && s.Veins.ContainsKey(_selectedCell) ? _selectedCell : -1;

        private void PressPickaxe(bool fromKey)
        {
            var s = State;
            if (s == null || IsModalOpen()) return;
            if (_stage != Stage.Mining) SwitchStage(Stage.Mining, false);
            if (PickaxeTarget(s) < 0)
            {
                // まだ鉱脈を選んでいなければ、空いている鉱脈を自動で選ぶ (最初の1振りで止まらないように)
                int auto = FirstVein(s);
                if (auto < 0)
                {
                    ShowBanner("掘れる鉱脈がない", 2f);
                    Sound(Sfx.Fail);
                    return;
                }
                _selectedCell = auto;
                RefreshInfo();
                RefreshSelectionVisuals();
            }
            _pickaxeHeld = true;
            if (_swing.Press(TapSystem.PickaxeLevel(s))) SwingPickaxe(s);
        }

        private void ReleasePickaxe()
        {
            _pickaxeHeld = false;
            _swing.Release();
        }

        /// <summary>チュートリアルで光らせる鉱脈: 設備の無い鉄鉱石の鉱脈のうち中央に近いもの (文面の「光っている鉱脈」を1つにする)。</summary>
        private static int TutorialVeinCell(GameState s)
        {
            int best = -1, bestRing = int.MaxValue;
            foreach (var kv in s.Veins)
            {
                if (kv.Value != ResourceId.IronOre || s.Facilities.ContainsKey(kv.Key)) continue;
                var (x, y) = Board.XY(kv.Key);
                int ring = Board.Ring(x, y);
                if (ring < bestRing || (ring == bestRing && kv.Key < best)) { best = kv.Key; bestRing = ring; }
            }
            return best;
        }

        /// <summary>空いている鉱脈 (無ければ採掘機の載った鉱脈) のうち、中央に近いもの。</summary>
        private static int FirstVein(GameState s)
        {
            int best = -1, bestKey = int.MaxValue;
            foreach (var kv in s.Veins)
            {
                var (x, y) = Board.XY(kv.Key);
                int key = Board.Ring(x, y) * 4 + (s.Facilities.ContainsKey(kv.Key) ? 1000 : 0);
                if (key < bestKey || (key == bestKey && kv.Key < best)) { best = kv.Key; bestKey = key; }
            }
            return best;
        }

        /// <summary>1回振る: 掘る・数字・粒・音・装飾品の抽選 (フェーズ1の手触りのまま)。</summary>
        private void SwingPickaxe(GameState s)
        {
            int cell = PickaxeTarget(s);
            if (cell < 0) return;
            var tap = TapSystem.TapMine(s, s.Veins[cell]);
            PopTap(cell, tap);
            PlaySwingSound(tap, TapSystem.PickaxeLevel(s)); // 振るたびに掘る音 (ドリルになったらドリルの音)
            NotifyOrnamentFound(tap.FoundOrnament, cell: cell);
            PunchPickaxeButton();
        }

        private float _pickaxePunch;

        private void PunchPickaxeButton() => _pickaxePunch = 1f;

        /// <summary>毎フレーム: 押しっぱなしの連続振り・ボタンの見た目。</summary>
        private void UpdatePickaxe(GameState s)
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!IsModalOpen())
            {
                if (Input.GetKeyDown(KeyCode.Space)) PressPickaxe(fromKey: true);
                if (Input.GetKeyUp(KeyCode.Space)) ReleasePickaxe();
            }
#endif
            int level = TapSystem.PickaxeLevel(s);
            int n = _swing.Tick(level, Time.deltaTime);
            if (_pickaxeHeld && IsModalOpen()) ReleasePickaxe();
            for (int i = 0; i < n; i++) SwingPickaxe(s);

            if (_pickaxeButton == null) return;
            _pickaxePunch = Mathf.Max(0f, _pickaxePunch - Time.deltaTime * 6f);
            float sc = 1f - 0.08f * _pickaxePunch;
            _pickaxeButton.transform.localScale = new Vector3(sc, sc, 1f);
            if (_pickaxeIcon != null)
                _pickaxeIcon.rectTransform.localRotation = Quaternion.Euler(0, 0, 28f * _pickaxePunch);
        }

        /// <summary>0.25 秒ごと: ピッケルの名前・絵・色 (段で変わる)。</summary>
        private void RefreshPickaxeButton(GameState s)
        {
            if (_pickaxeButton == null) return;
            int level = TapSystem.PickaxeLevel(s);
            bool drill = level >= TapSystem.PickaxeMaxLevel;
            var sprite = drill ? UiIcons.Drill() : UiIcons.Pickaxe();
            if (_pickaxeIcon.sprite != sprite) _pickaxeIcon.sprite = sprite;
            _pickaxeIcon.color = PickaxeColor(level);
            SetTextIfChanged(_pickaxeLabel, $"{TapSystem.PickaxeName(level)}\n{NumFormat.Jp(TapSystem.TapPower(s))}個 / {TapSystem.PickaxeSwingsPerSecond(level):0.##}回/秒");
            // チュートリアルの「ピッケルで掘ろう」の強調は GameUI.TutorialFocus.cs
        }

        /// <summary>段ごとの色 (石 → 銅 → 鉄 → 鋼 → チタン → 合金 → ドリル)。</summary>
        internal static Color PickaxeColor(int level) => level switch
        {
            0 => new Color(0.70f, 0.68f, 0.64f),
            1 => new Color(0.92f, 0.58f, 0.36f),
            2 => new Color(0.80f, 0.82f, 0.86f),
            3 => new Color(0.62f, 0.74f, 0.86f),
            4 => new Color(0.78f, 0.90f, 0.98f),
            5 => new Color(1.00f, 0.84f, 0.42f),
            _ => new Color(0.55f, 0.98f, 0.90f)
        };

        // ---------------- 鉱石の解放の演出 ----------------

        /// <summary>
        /// 0.25 秒ごと: 解放数が増えていたら (アップグレードで買った・読み込んだ) 新しいリングの鉱脈を光らせ、
        /// 採掘場を少し引いて広がった外周が見えるようにする。脱出・読み込み直後は演出しない。
        /// </summary>
        private void CheckFieldGrowth(GameState s)
        {
            if (_planetSeen != s.PlanetIndex || _oresSeen < 0 || s.OresUnlocked < _oresSeen)
            {
                _planetSeen = s.PlanetIndex;
                _oresSeen = s.OresUnlocked;
                return;
            }
            if (s.OresUnlocked == _oresSeen) return;
            int from = _oresSeen;
            _oresSeen = s.OresUnlocked;
            _pendingRingGlow.Clear();
            int ring = (Board.FieldSize(s) - 1) / 2;
            foreach (var kv in s.Veins)
            {
                var (x, y) = Board.XY(kv.Key);
                if (Board.Ring(x, y) > (Board.FieldSize(from) - 1) / 2 && Board.Ring(x, y) <= ring) _pendingRingGlow.Add(kv.Key);
            }
            // 広がった分を見せるため、採掘場を少し引く (一番引いた倍率までに収める)
            float shrink = (float)Board.FieldSize(from) / Board.FieldSize(s);
            if (_stage == Stage.Mining)
            {
                _zoom *= shrink;
                SaveStageView();
                _gridDirty = true;
            }
            else
            {
                if (_stageViews.TryGetValue(Stage.Mining, out var v)) _stageViews[Stage.Mining] = (v.zoom * shrink, v.pan);
                SwitchStage(Stage.Mining, false);
            }
        }

        /// <summary>作り直したマスに、解放で出た鉱脈の光を付ける (RebuildGrid の後)。</summary>
        private void FlushRingGlow()
        {
            if (_pendingRingGlow.Count == 0 || _stage != Stage.Mining) return;
            foreach (int cell in _pendingRingGlow) GlowStrong(cell, new Color(1f, 0.92f, 0.55f));
            _pendingRingGlow.Clear();
        }

        // ---------------- アップグレードの行 ----------------

        private void AddFieldUpgradeRows(GameState s)
        {
            int lv = TapSystem.PickaxeLevel(s);
            if (TapSystem.CanUpgradePickaxe(s))
            {
                double cost = TapSystem.TapPowerCost(s.TapPowerLevel);
                AddUpgradeRow($"ピッケル: {TapSystem.PickaxeName(lv)} → {TapSystem.PickaxeName(lv + 1)} — 1振り {NumFormat.Jp(1 + TapSystem.TapPowerPerLevel * lv)} → {NumFormat.Jp(1 + TapSystem.TapPowerPerLevel * (lv + 1))} 個、" +
                              $"毎秒 {TapSystem.PickaxeSwingsPerSecond(lv):0.##} → {TapSystem.PickaxeSwingsPerSecond(lv + 1):0.##} 回",
                    $"{NumFormat.Jp(cost)} Cr", s.Credits >= cost, () => TapSystem.TryUpgradePickaxe(s), TutorialTarget.PickaxeUpgradeRow);
            }
            else AddUpgradeRow($"ピッケル: {TapSystem.PickaxeName(lv)} (最高の段)", "MAX", false, () => { });

            var next = OreUnlock.Next(s);
            if (next.HasValue)
            {
                double cost = OreUnlock.NextCost(s);
                int size = Board.FieldSize(s), nextSize = Board.FieldSize(s.OresUnlocked + 1);
                AddUpgradeRow($"鉱石の解放: {ResourceCatalog.All[next.Value].Name} — 採掘場が {size}×{size} → {nextSize}×{nextSize} に広がり、外周に鉱脈が {OreUnlock.VeinsPerUnlock} つ出る ({s.OresUnlocked}/{OreUnlock.Order.Length} 種)",
                    $"{NumFormat.Jp(cost)} Cr", s.Credits >= cost,
                    () =>
                    {
                        if (!OreUnlock.TryUnlockNext(s)) return;
                        ShowBanner($"{Glyph.Sparkle} {ResourceCatalog.All[next.Value].Name}を解放した！ 採掘場の外周に新しい鉱脈が出た", 3f, important: true);
                        CheckFieldGrowth(s);
                    }, TutorialTarget.UnlockOreRow);
            }
            else AddUpgradeRow($"鉱石の解放: 全 {OreUnlock.Order.Length} 種を解放済み", "MAX", false, () => { });

            double portCost = FactorySim.PortUpgradeCost(s.PortLevel);
            AddUpgradeRow($"出荷ポートの強化 Lv{s.PortLevel} — 出荷 毎秒 {FactorySim.ShipRatePerSecond(s):0.##} → {0.5 * (s.PortLevel + 2):0.##} 個",
                $"{NumFormat.Jp(portCost)} Cr", s.Credits >= portCost, () => FactorySim.TryUpgradePort(s));
        }

        /// <summary>中央のポートを選んだときの一言。</summary>
        private static string PortInfoText(GameState s)
            => $"出荷ポート Lv{s.PortLevel}: 製品・船の部品を毎秒 {FactorySim.ShipRatePerSecond(s):0.##} 個出荷  /  強化 {NumFormat.Jp(FactorySim.PortUpgradeCost(s.PortLevel))} Cr (アップグレードから)";

        /// <summary>鉱脈を選んだときの一言。</summary>
        private string VeinInfoText(GameState s, int cell)
        {
            var ore = s.Veins[cell];
            string name = ResourceCatalog.All[ore].Name;
            int lv = TapSystem.PickaxeLevel(s);
            string pick = $"右下の「{TapSystem.PickaxeName(lv)}」で掘る (押しっぱなしで連続)";
            if (s.Facilities.ContainsKey(cell)) return $"{name}の鉱脈 (採掘機あり): {pick}";
            double cost = Placement.Cost(s, cell, FacilityKind.Miner);
            return $"{name}の鉱脈: {pick}  /  採掘機を置ける ({(cost <= 0 ? "無料" : NumFormat.Jp(cost) + " Cr")})";
        }
    }

    /// <summary>フィールドの窓のドラッグ・ホイールを GameUI へ渡すだけの部品。</summary>
    internal sealed class FieldViewportInput : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        public Action<PointerEventData> Began;
        public Action<PointerEventData> Moved;
        public Action<PointerEventData> Ended;
        public Action<PointerEventData> Scrolled;

        public void OnBeginDrag(PointerEventData eventData) => Began?.Invoke(eventData);
        public void OnDrag(PointerEventData eventData) => Moved?.Invoke(eventData);
        public void OnEndDrag(PointerEventData eventData) => Ended?.Invoke(eventData);
        public void OnScroll(PointerEventData eventData) => Scrolled?.Invoke(eventData);
    }

    /// <summary>押した・離した (指が外へ出た) を GameUI へ渡すだけの部品 (ピッケルのボタン)。</summary>
    internal sealed class HoldRelay : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Action Down;
        public Action Up;
        private bool _down;

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left) return;
            _down = true;
            Down?.Invoke();
        }

        public void OnPointerUp(PointerEventData eventData) => Release();
        public void OnPointerExit(PointerEventData eventData) => Release();
        private void OnDisable() => Release();

        private void Release()
        {
            if (!_down) return;
            _down = false;
            Up?.Invoke();
        }
    }
}

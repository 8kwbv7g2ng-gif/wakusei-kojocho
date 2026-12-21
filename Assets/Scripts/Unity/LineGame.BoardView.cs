using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 盤の絵 (Issue #290)。盤・つながり・隣接ボーナスの判定はすべて Core (LineBoard / LineAdjacency) にあり、ここは描くだけ。
    /// 盤の見た目はデザインのモック (Tools/design-mock-puzzle-board) に合わせる。設備の絵は #343: 機械の絵を形のマスぜんぶに広げる (BuildMachine)。
    ///
    /// - マス: 空き (暗い) / 使えないマス (灰色の斜線とがれき。宇宙ゴミ・一点集中の外周) / 置ける場所 (選んだ設備が置けるマスだけ、ティールの地)
    /// - 設備: ポリオミノの形のまま、マスごとに塗って外周だけ枠線を引く。枠はレベル色 (レアは金・選択中はティール・つながっていないものは赤)。
    ///   その上に機械の絵 (本体 + 部品 + 配管。形ぜんたいが 1 台の機械)、本体のマスに Lv の札、レアは◆。隣接ボーナスは「+10%」の札 (最大 +30% は金)、つながっていない設備は赤い「！」
    /// - つながり: 前の工程と接している辺に、ティールの菱形の印 (仮。ベルトの流れの見せ方は未定 #154)
    /// - ゴースト: 設備を選んでいるあいだ、置く位置に形を重ねる。置ける所はティール、置けない所は赤 (赤＝警告)
    /// 色は ConsoleSkin のものだけ。工程の見分けは絵 (設備のアイコン) で、色は使わない (工程ごとの色は Design の納品を待つ)。
    /// </summary>
    public sealed partial class LineGame
    {
        // 盤の範囲の下の余白 = マージの確認パネル (MergeH) の上端 − 範囲の下端 (確認が盤にかぶらないように)
        private const float BoardReserve = MergeH + SideX - BlockBottom;
        // 設備のマスの外側の余白と、枠線の太さ
        private const float CellInset = 3, EdgeThin = 3, EdgeThick = 5;

        private RectTransform _boardArea, _grid, _cellLayer, _pieceLayer, _linkLayer, _ghostLayer, _pressLayer;
        private float _cell;
        private int _viewCols, _viewRows;
        // 盤の設備の絵を作り直す目印 (盤・つながり・選択が変わったとき)
        private string _boardSig = "";
        private readonly List<Image> _cellImgs = new List<Image>();
        private readonly Dictionary<int, RectTransform> _cellMarks = new Dictionary<int, RectTransform>();
        private readonly List<Image> _ghostCells = new List<Image>();
        // 長押しの途中の印 (押している設備のマス)
        private readonly List<Image> _pressCells = new List<Image>();
        // 押し始めたマスと、そこにあった設備 (0 = 無し)。長押しが決まったときは、押し始めの設備を選ぶ (指が少しずれても取り違えない)
        private int _pressCx = -1, _pressCy = -1, _pressPieceId;
        // つなぎの橋の矢印 (点滅)。流れる点 (機械の絵の配管を、材料が本体へ向かって動く)
        private readonly List<TextMeshProUGUI> _linkArrows = new List<TextMeshProUGUI>();
        private struct FlowDot { public Image Img; public Vector2 From, To; public float Phase; }
        private readonly List<FlowDot> _flowDots = new List<FlowDot>();
        private readonly Dictionary<int, TileView> _pieceViews = new Dictionary<int, TileView>();
        // 選んだ設備が置けるマス (y * 1000 + x)
        private readonly HashSet<int> _validCells = new HashSet<int>();
        private string _validSig = "";
        private float _linkFastUntil;
        private Vector3 _lastMouse;

        // ================= 作る =================

        private void BuildBoard()
        {
            _boardArea = S.Rect(_chain, "BoardArea");
            _boardArea.anchorMin = Vector2.zero;
            _boardArea.anchorMax = Vector2.one;
            _boardArea.offsetMin = new Vector2(0, BoardReserve);
            _boardArea.offsetMax = new Vector2(-(BandW + 20 + ShipW + ShipGap), 0); // 右に出荷パネル (LineGame.BoardExtras.cs)

            // マスの並び (大きさは LayoutBoard で決める)。盤の外へはみ出す絵 (ゴースト) は切る
            _grid = S.Rect(_boardArea, "Grid");
            _grid.anchorMin = _grid.anchorMax = _grid.pivot = new Vector2(0.5f, 0.5f);
            _grid.sizeDelta = new Vector2(100, 100);
            _grid.gameObject.AddComponent<RectMask2D>();
            var hit = _grid.gameObject.AddComponent<Image>(); // タップを受ける (見えない)
            hit.color = new Color(0, 0, 0, 0);
            hit.raycastTarget = true;
            // タップ・長押し・右クリックを分けて受ける (Issue #342。判定は Core の LinePressGesture)
            var relay = _grid.gameObject.AddComponent<PressRelay>();
            relay.Began = OnBoardPressBegan;
            relay.Tapped = p => OnBoardPress(p, LinePressKind.Tap);
            relay.LongPressed = OnBoardLongPressed;
            relay.RightClicked = p => OnBoardPress(p, LinePressKind.RightClick);
            relay.Holding = ShowPressRing;
            relay.HoldEnded = HidePressRing;

            _cellLayer = BoardLayer("Cells");
            _pieceLayer = BoardLayer("Pieces");
            _linkLayer = BoardLayer("Links");
            _ghostLayer = BoardLayer("Ghost");
            for (int i = 0; i < 4; i++) // 設備は最大 4 マス
            {
                var g = S.Image(_ghostLayer, "G" + i, S.Cut(6), S.Teal);
                g.gameObject.SetActive(false);
                _ghostCells.Add(g);
            }
            // 長押しの途中の印 (押している設備のマスがティールに染まっていく。#343 のモックには無いので仮)。ゴーストより手前
            _pressLayer = BoardLayer("Press");
            for (int i = 0; i < 4; i++)
            {
                var g = S.Image(_pressLayer, "P" + i, S.Cut(6), S.Teal);
                g.raycastTarget = false;
                g.gameObject.SetActive(false);
                _pressCells.Add(g);
            }
        }

        private RectTransform BoardLayer(string name)
        {
            var rt = S.Rect(_grid, name);
            S.Stretch(rt);
            return rt;
        }

        // ================= 表示の更新 =================

        /// <summary>盤のマスの大きさを範囲に合わせる。大きさか盤の広さが変わったらマスを作り直す (拡張で 6×7 → 7×7 …。上限 10×11)。</summary>
        private void LayoutBoard()
        {
            var board = _s.Board;
            var area = _boardArea.rect;
            if (area.width < 40 || area.height < 40) return; // 画面がまだ組み上がっていない (次の更新で)
            // 盤は縦横比のまま縮める。マスは 24 を下回らない (指で押せる大きさは、基準の 1920x1080 で 24 ≒ スマホで 10pt なので、上限の 10×11 のときだけ)
            float cell = Mathf.Max(24f, Mathf.Floor(Mathf.Min((area.width - 16) / board.Cols, (area.height - 16) / board.Rows)));
            if (Mathf.Approximately(cell, _cell) && board.Cols == _viewCols && board.Rows == _viewRows) return;
            _cell = cell;
            _viewCols = board.Cols;
            _viewRows = board.Rows;
            _grid.sizeDelta = new Vector2(_viewCols * cell, _viewRows * cell);
            for (int i = _cellLayer.childCount - 1; i >= 0; i--) Destroy(_cellLayer.GetChild(i).gameObject);
            _cellImgs.Clear();
            _cellMarks.Clear();
            for (int y = 0; y < _viewRows; y++)
                for (int x = 0; x < _viewCols; x++)
                {
                    var img = S.Image(_cellLayer, $"C{x}-{y}", S.Cut(6), S.Cell);
                    S.Place(img.rectTransform, x * cell + 2, y * cell + 2, cell - 4, cell - 4);
                    _cellImgs.Add(img);
                }
            _boardSig = "";
            _validSig = "";
        }

        private void RefreshBoard()
        {
            LayoutBoard();
            if (_cell <= 0) return;
            var board = _s.Board;
            if (_pickKind != PickKind.None && !TryPickShape(out _, out _)) ClearSelectionQuiet(); // 盤が変わって、選んでいた設備が無い
            string sig = $"{RuntimeHelpers.GetHashCode(board)}|{board.Version}|{board.Cols}x{board.Rows}|{_cell}|{LineAdjacency.Of(_s).Rebuilds}|{_selStage}|{string.Join(",", _sel)}|{(_pickKind == PickKind.Piece ? _pickId : 0)}";
            if (sig != _boardSig)
            {
                _boardSig = sig;
                RebuildPieces();
            }
            RefreshValidCells();
            RefreshCells();
            RefreshGhost();
        }

        /// <summary>マスの色: 空き / 使えないマス / (設備を選んでいるとき) 置ける場所。</summary>
        private void RefreshCells()
        {
            var board = _s.Board;
            if (_cellImgs.Count != _viewCols * _viewRows) return;
            for (int y = 0; y < _viewRows; y++)
                for (int x = 0; x < _viewCols; x++)
                {
                    int idx = y * _viewCols + x;
                    bool blocked = board.KindAt(x, y) == LineCellKind.Blocked;
                    _cellImgs[idx].color = blocked ? S.WaitFill : _validCells.Contains(y * 1000 + x) ? S.TealFill : S.Cell;
                    if (blocked && !_cellMarks.ContainsKey(idx))
                    {
                        // 使えないマスは灰色の斜線とがれき (LineGame.BoardExtras.cs。モックの「使えないマス」)
                        var mark = BuildRubbleMark(_cellLayer, _cell);
                        S.Place(mark, x * _cell + 2, y * _cell + 2, _cell - 4, _cell - 4);
                        _cellMarks[idx] = mark;
                    }
                    if (_cellMarks.TryGetValue(idx, out var m) && m.gameObject.activeSelf != blocked) m.gameObject.SetActive(blocked);
                }
        }

        /// <summary>選んだ設備を置けるマス (どの向きでも、置ける場所のどれかに含まれるマス)。選ぶ設備か盤が変わったときだけ作り直す。</summary>
        private void RefreshValidCells()
        {
            if (!TryPickShape(out var shape, out _))
            {
                if (_validCells.Count > 0) _validCells.Clear();
                _validSig = "";
                return;
            }
            int ignore = _pickKind == PickKind.Piece ? _pickId : 0;
            string sig = $"{_s.Board.Version}|{shape}|{ignore}";
            if (sig == _validSig) return;
            _validSig = sig;
            _validCells.Clear();
            foreach (var pl in _s.Board.Placements(shape, ignore))
                foreach (var c in LineShapes.Cells(shape, pl.Rotation))
                    _validCells.Add((pl.Y + c.Y) * 1000 + pl.X + c.X);
        }

        /// <summary>置く位置のゴースト。置ける所はティール、置けない所は赤 (形ぜんたいが同じ色。重なる・使えないマス・盤の外のどれか)。</summary>
        private void RefreshGhost()
        {
            bool on = TryPickShape(out var shape, out _);
            if (!on)
            {
                foreach (var g in _ghostCells) if (g.gameObject.activeSelf) g.gameObject.SetActive(false);
                return;
            }
            int ignore = _pickKind == PickKind.Piece ? _pickId : 0;
            bool ok = _s.Board.CanPlace(shape, _ghostX, _ghostY, _pickRot, ignore);
            var tone = ok ? S.Teal : S.SlowRed;
            var cells = LineShapes.Cells(shape, _pickRot);
            for (int i = 0; i < _ghostCells.Count; i++)
            {
                var g = _ghostCells[i];
                bool use = i < cells.Count;
                if (g.gameObject.activeSelf != use) g.gameObject.SetActive(use);
                if (!use) continue;
                g.color = new Color(tone.r, tone.g, tone.b, 0.55f);
                S.Place(g.rectTransform, (_ghostX + cells[i].X) * _cell + 4, (_ghostY + cells[i].Y) * _cell + 4, _cell - 8, _cell - 8);
            }
            _ghostLayer.SetAsLastSibling();
        }

        /// <summary>盤の設備の絵を全部作り直す。工程ごとの Tiles (演出・施設ブーストが位置で指す) もここで揃える。</summary>
        private void RebuildPieces()
        {
            for (int i = _pieceLayer.childCount - 1; i >= 0; i--) Destroy(_pieceLayer.GetChild(i).gameObject);
            for (int i = _linkLayer.childCount - 1; i >= 0; i--) Destroy(_linkLayer.GetChild(i).gameObject);
            _linkArrows.Clear();
            _flowDots.Clear();
            _pieceViews.Clear();
            foreach (var v in _blocks.Values) v.Tiles.Clear();

            var board = _s.Board;
            var map = LineAdjacency.Of(_s);

            // 工程の設備の並びの位置 (施設ブーストの番号)
            var indexOf = new Dictionary<int, int>();
            foreach (var d in _s.Layout.Stages)
            {
                int n = LineShop.Count(_s, d.Id);
                for (int i = 0; i < n; i++)
                {
                    int id = LineFacilityBoost.PieceIdAt(_s, d.Id, i);
                    if (id > 0 && !indexOf.ContainsKey(id)) indexOf[id] = i;
                }
            }

            // 選んでいる設備とマージできる相手 (同じ種類・同じ形・どちらも Lv5 未満)
            LinePiece chosen = _pickKind == PickKind.Piece ? board.Find(_pickId) : _sel.Count == 1 ? board.Find(_sel[0]) : null;

            foreach (var p in board.Pieces)
            {
                var def = StageDefOf(p.Equipment.Kind);
                if (def == null) continue;
                bool selected = _sel.Contains(p.Id) || (_pickKind == PickKind.Piece && p.Id == _pickId);
                bool partner = chosen != null && p.Id != chosen.Id && p.Equipment.Kind == chosen.Equipment.Kind && p.Equipment.Shape == chosen.Equipment.Shape
                               && p.Equipment.Tier < LineDefs.MergeMaxTier && chosen.Equipment.Tier < LineDefs.MergeMaxTier;
                int index = indexOf.TryGetValue(p.Id, out int ix) ? ix : -1;
                var tv = BuildPieceView(p, def, index, LineAdjacency.IsActive(_s, p), LineAdjacency.NeighborCount(_s, p.Id), selected, partner);
                _pieceViews[p.Id] = tv;
            }
            foreach (var d in _s.Layout.Stages)
            {
                int n = LineShop.Count(_s, d.Id);
                for (int i = 0; i < n; i++)
                {
                    int id = LineFacilityBoost.PieceIdAt(_s, d.Id, i);
                    if (id > 0 && _pieceViews.TryGetValue(id, out var tv) && tv.Index == i) _blocks[d.Id].Tiles.Add(tv);
                }
            }

            // つながり: 接している辺に、辺をまたぐ短い配管の橋をかける (両方が稼働している辺だけ)。
            // 工程どうし (前 → 後ろ) は流れの向きの矢印つき、同じ工程どうしは矢印なし (どちらが上流でもない) でフランジを足す
            foreach (var lk in map.Links)
            {
                var a = board.Find(lk.from);
                var b = board.Find(lk.to);
                if (a != null && b != null) BuildBridge(a, b, a.Equipment.Kind, true);
            }
            foreach (var (ia, ib) in LineBoardOps.SameStageLinks(_s))
            {
                var a = board.Find(ia);
                var b = board.Find(ib);
                if (a != null && b != null) BuildBridge(a, b, a.Equipment.Kind, false);
            }
        }

        /// <summary>辺をまたぐ橋 (Issue #343): 短い配管・両端の接続口・(工程どうしだけ) 流れの向きの矢印。a → b が上流 → 下流。</summary>
        private void BuildBridge(LinePiece a, LinePiece b, LineKind kind, bool arrow)
        {
            if (!LineMachineLayout.EdgeBetween(a.Cells(), b.Cells(), out var ca, out var cb)) return;
            int dx = cb.X - ca.X, dy = cb.Y - ca.Y;
            float mx = (ca.X + cb.X + 1) * 0.5f * _cell, my = (ca.Y + cb.Y + 1) * 0.5f * _cell;
            float len = _cell * 0.34f, thick = PipeWidth[(int)kind] * _cell / 100f;
            float w = dx != 0 ? len : thick, h = dx != 0 ? thick : len;
            var ink = S.Image(_linkLayer, "Bridge", null, S.MachineInk, false);
            CenterRect(ink.rectTransform, mx, my, w + 6, h + 6);
            var body = S.Image(_linkLayer, "BridgeBody", null, S.MachineIron, false);
            CenterRect(body.rectTransform, mx, my, w, h);
            AddCollar(_linkLayer, mx, my, dx, dy, 0.17f, kind);
            AddCollar(_linkLayer, mx, my, dx, dy, -0.17f, kind);
            if (!arrow) { AddCollar(_linkLayer, mx, my, dx, dy, 0f, kind); return; } // 同じ工程どうし: フランジを辺の上に
            var t = L(_linkLayer, "Arrow", "→", 24, S.Teal, TextAlignmentOptions.Center, false);
            CenterRect(t.rectTransform, mx, my, 36, 36);
            t.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-dy, dx) * Mathf.Rad2Deg); // 画面の y は下向き
            _linkArrows.Add(t);
        }

        // 配管の太さ (1 マス = 100。採掘・精錬・加工・組立の順。モックと同じ)
        private static readonly float[] PipeWidth = { 18f, 15f, 12f, 18f };
        // 本体の縁までの距離 (1 マス = 100。[横, 上, 下]) と、部品 (端・つなぎ) の縁までの距離。モックの PORT_HERO / PORT_END / PORT_LINK
        private static readonly float[][] PortHero = { new[] { 32f, 40f, 38f }, new[] { 27f, 39f, 35f }, new[] { 33f, 37f, 38f }, new[] { 36f, 24f, 38f } };
        private static readonly float[] PortEnd = { 20f, 17f, 19f, 20f }, PortLink = { 16f, 19f, 15f, 17f };

        /// <summary>中心を指定して置く (S.Place は左上基準)。回しても中心のまま回るように、枢軸も中心にする。</summary>
        private static void CenterRect(RectTransform rt, float cx, float cy, float w, float h)
        {
            S.Place(rt, cx - w / 2f, cy - h / 2f, w, h);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(cx, -cy);
        }

        /// <summary>
        /// 接続口の金具 (Issue #343): 配管が部品・本体に入る縁にまたがる短い金具。鉄の板に工程のアクセント (採掘・精錬＝オレンジ、加工・組立＝ティール) の帯。
        /// 中心 (cx, cy) から向き (dx, dy) へ r マスぶん (負で逆) の位置。部品・本体は金具の上に重ねる。
        /// </summary>
        private void AddCollar(Transform parent, float cx, float cy, int dx, int dy, float r, LineKind kind)
        {
            float th = 9f / 100f * _cell, wd = (PipeWidth[(int)kind] + 9f) / 100f * _cell;
            float px = cx + dx * r * _cell, py = cy + dy * r * _cell;
            float rw = dx != 0 ? th : wd, rh = dx != 0 ? wd : th;
            var ink = S.Image(parent, "Collar", null, S.MachineInk, false);
            CenterRect(ink.rectTransform, px, py, rw + 4, rh + 4);
            var body = S.Image(parent, "CollarBody", null, S.MachineIron, false);
            CenterRect(body.rectTransform, px, py, rw, rh);
            float iw = dx != 0 ? th * 0.34f : wd * 0.7f, ih = dx != 0 ? wd * 0.7f : th * 0.34f;
            var acc = S.Image(parent, "CollarAccent", null, kind == LineKind.Mine || kind == LineKind.Smelt ? S.Orange : S.Teal, false);
            CenterRect(acc.rectTransform, px, py, iw, ih);
        }

        /// <summary>工程の色と、左上の札の字 (モックの「採・精・加・組」)。色が見えなくても字で分かる。</summary>
        private static Color StageColor(LineKind k) => k switch
        {
            LineKind.Mine => S.StageMine,
            LineKind.Smelt => S.StageSmelt,
            LineKind.Process => S.StageProcess,
            _ => S.StageAssemble,
        };

        private static string StageGlyph(LineKind k) => k switch { LineKind.Mine => "採", LineKind.Smelt => "精", LineKind.Process => "加", _ => "組" };

        private LineStageDef StageDefOf(LineKind kind)
        {
            foreach (var d in _s.Layout.Stages) if (d.Kind == kind) return d;
            return null;
        }

        private string StageOfKind(LineKind kind) => StageDefOf(kind)?.Id;

        /// <summary>
        /// 設備1台の絵。マスごとに塗り、形の外周にだけ枠線を引く (中の継ぎ目は線なし)。
        /// 枠の色: 選択中 = ティール / つながっていない = 赤 / レア = 金 / ふつう = Lv の色。
        /// </summary>
        private TileView BuildPieceView(LinePiece p, LineStageDef def, int index, bool active, int neighbors, bool selected, bool partner)
        {
            var eq = p.Equipment;
            var look = S.Level(eq.Tier);
            var cells = new List<LineCell>(p.Cells());
            int minX = int.MaxValue, minY = int.MaxValue, maxX = 0, maxY = 0;
            var has = new HashSet<int>();
            foreach (var c in cells)
            {
                minX = Mathf.Min(minX, c.X); minY = Mathf.Min(minY, c.Y);
                maxX = Mathf.Max(maxX, c.X); maxY = Mathf.Max(maxY, c.Y);
                has.Add(c.Y * 1000 + c.X);
            }
            var root = S.Rect(_pieceLayer, "Piece-" + p.Id);
            S.Place(root, minX * _cell, minY * _cell, (maxX - minX + 1) * _cell, (maxY - minY + 1) * _cell);
            var tv = new TileView { Rect = root, Tier = eq.Tier, Rainbow = look.Rainbow, Index = index };
            tv.Group = root.gameObject.AddComponent<CanvasGroup>();

            // 面は工程の色 (薄く)、Lv は枠と札の色 (Issue #343。モックの役割分け)
            Color fill = Color.Lerp(S.Well, StageColor(def.Kind), 0.26f);
            if (!active) fill = Color.Lerp(fill, S.Bg, 0.55f); // つながっていない設備は暗く (変更前 0.45)
            bool plainFrame = !selected && active && eq.Rarity <= 0;
            Color frame = selected ? S.Teal : !active ? S.SlowRed : eq.Rarity > 0 ? S.Gold : look.Frame;
            float thick = selected ? EdgeThick : EdgeThin;

            foreach (var c in cells)
            {
                float lx = (c.X - minX) * _cell, ly = (c.Y - minY) * _cell;
                bool exL = !has.Contains(c.Y * 1000 + c.X - 1), exR = !has.Contains(c.Y * 1000 + c.X + 1);
                bool exT = !has.Contains((c.Y - 1) * 1000 + c.X), exB = !has.Contains((c.Y + 1) * 1000 + c.X);
                float x0 = lx + (exL ? CellInset : 0), y0 = ly + (exT ? CellInset : 0);
                float x1 = lx + _cell - (exR ? CellInset : 0), y1 = ly + _cell - (exB ? CellInset : 0);
                var f = S.Image(root, "F", null, fill);
                S.Place(f.rectTransform, x0, y0, x1 - x0, y1 - y0);
                float phase = (c.X * 0.13f + c.Y * 0.21f) % 1f;
                if (exT) PieceEdge(root, x0, y0, x1 - x0, thick, frame, look.Rainbow && plainFrame, phase);
                if (exB) PieceEdge(root, x0, y1 - thick, x1 - x0, thick, frame, look.Rainbow && plainFrame, phase);
                if (exL) PieceEdge(root, x0, y0, thick, y1 - y0, frame, look.Rainbow && plainFrame, phase);
                if (exR) PieceEdge(root, x1 - thick, y0, thick, y1 - y0, frame, look.Rainbow && plainFrame, phase);
            }

            // 機械の絵 (Issue #343): 本体を形の中心に近いマスへ、ほかのマスには部品、となり合うマスは配管でつなぐ (配置は Core の LineMachineLayout)。
            // Lv の札・◆は本体のマスへ。ボーナスの札は本体から一番遠いマスへ (重ならないように)
            var layout = LineMachineLayout.Build(cells);
            LineCell lab = layout.Hero;
            LineCell far = cells[0];
            float farD = -1f;
            foreach (var c in cells)
            {
                float d = (c.X - lab.X) * (c.X - lab.X) + (c.Y - lab.Y) * (c.Y - lab.Y);
                if (d > farD) { farD = d; far = c; }
            }
            float bx = (lab.X - minX) * _cell, by = (lab.Y - minY) * _cell;

            if (!BuildMachine(root, layout, def, minX, minY, active, index))
            {
                // 機械の絵が無いとき (取り込み前) は、本体のマスに設備の絵 1 枚 (今までの見た目)
                var icon = MachineIcon(root, def, _cell * 0.6f);
                float isz = _cell * 0.56f;
                S.Place(icon, bx + (_cell - isz) / 2f, by + _cell * 0.05f, isz, isz);
            }

            var badge = S.Image(root, "Badge", S.Cut(4), look.Frame);
            S.Place(badge.rectTransform, bx + 5, by + _cell - 31, 52, 26);
            var badgeText = L(badge.transform, "Lv", "Lv" + eq.Tier, 20, look.BadgeText, TextAlignmentOptions.Center);
            S.Stretch(badgeText.rectTransform);
            S.Fit(badgeText, 12);
            if (look.Rainbow) badge.gameObject.AddComponent<RainbowTint>().Phase = 0.3f;

            // 工程の札 (先頭のマス = 上・左の左上。形を回しても札の位置は変わらない)
            var first = cells[0];
            float sx = (first.X - minX) * _cell + 4, sy = (first.Y - minY) * _cell + 4;
            var plate = S.Image(root, "Stage", S.Cut(4), active ? StageColor(def.Kind) : Color.Lerp(StageColor(def.Kind), S.Bg, 0.45f));
            S.Place(plate.rectTransform, sx, sy, 28, 28);
            var plateText = L(plate.transform, "G", StageGlyph(def.Kind), 24, S.Bg, TextAlignmentOptions.Center);
            S.Stretch(plateText.rectTransform);

            if (eq.Rarity > 0)
            {
                bool sameCell = first.X == lab.X && first.Y == lab.Y; // 札と同じマスなら、◆ を札の右へずらす
                var dia = L(root, "Rare", LineUnit.Diamonds(eq.Rarity), 20, S.Gold, TextAlignmentOptions.Left);
                S.Place(dia.rectTransform, bx + (sameCell ? 36 : 6), by + 2, 72, 26);
            }

            if (neighbors > 0)
            {
                // 隣接ボーナス: 同じ工程の設備に接している数 × 10% (最大 +30%。最大は金の札)
                double bonus = LineAdjacency.Bonus(neighbors);
                bool max = bonus >= 0.3 - 1e-9;
                float fx = (far.X - minX) * _cell, fy = (far.Y - minY) * _cell;
                var tag = S.Image(root, "Bonus", S.Cut(4), max ? S.Gold : S.Teal);
                S.Place(tag.rectTransform, fx + _cell - 66, fy + _cell - 31, 62, 26);
                var tagText = L(tag.transform, "T", "+" + Mathf.RoundToInt((float)bonus * 100f) + "%", 20, S.Bg, TextAlignmentOptions.Center);
                S.Stretch(tagText.rectTransform);
                S.Fit(tagText, 12);
            }

            if (!active) CornerMark(root, bx + _cell - 32, by + 4, "！", S.SlowRed); // つながっていない (警告)
            else if (partner) CornerMark(root, bx + _cell - 32, by + 4, "＋", S.Teal); // マージの相手

            AddBoostBits(tv, def.Id, index, true); // 施設ブースト (LineGame.Boost.cs)
            return tv;
        }

        // 機械の絵の大きさ (1 マス = 1.0)。本体は Lv の札のぶん上に寄せる。部品は本体より小さく (モックは本体 0.92・部品 0.76。札や隣接ボーナスの札が重なるので小さめ)
        private const float HeroScale = 0.70f, HeroTop = 0.03f, PartScale = 0.62f;

        /// <summary>
        /// 設備 1 台の機械の絵 (Issue #343)。下から: 配管 → 部品 (端・つなぎ) → 本体。形ぜんたいがひとつの機械に見える。
        /// 機械は回さない (配管と部品の並びだけが向きで変わる)。つながっていない設備は、枠や地と同じように暗くする。絵が無いときは false。
        /// </summary>
        private bool BuildMachine(RectTransform root, LineMachineLayout layout, LineStageDef def, int minX, int minY, bool active, int index)
        {
            var kind = LineScreen.Machine(def);
            var hero = IconLibrary.Machine("hero", kind);
            if (hero == null) return false;
            Color tint = active ? Color.white : Color.Lerp(Color.white, S.Bg, 0.45f);
            Vector2 Center(LineCell cell) => new Vector2((cell.X - minX + 0.5f) * _cell, (cell.Y - minY + 0.5f) * _cell);

            var pipe = IconLibrary.Machine("pipe", kind);
            if (pipe != null)
                foreach (var cd in layout.Conduits)
                {
                    // 中心から中心までが 1 マス。絵は横向きなので、縦につなぐときは回す (中心を軸に)
                    Vector2 a = Center(cd.From), b = Center(cd.To), mid = (a + b) * 0.5f;
                    var img = S.Image(root, "Pipe", pipe, tint, false);
                    img.preserveAspect = false;
                    CenterRect(img.rectTransform, mid.x, mid.y, _cell, _cell);
                    if (Mathf.Approximately(a.x, b.x))
                    {
                        // 縦: 上下を反転してから時計回りに 90 度 (モックの縦の配管と画素まで一致する。反時計回りに回すだけだと、鉄管の光の筋が逆側に出る)
                        img.rectTransform.localScale = new Vector3(1, -1, 1);
                        img.rectTransform.localRotation = Quaternion.Euler(0, 0, -90);
                    }
                }

            // 接続口の金具: 配管が部品・本体に入る縁ごと (部品・本体はこの上に重ねる)
            int t = (int)def.Kind;
            float heroCy = (HeroTop + HeroScale / 2f) * _cell;
            foreach (var cd in layout.Conduits)
                for (int side = 0; side < 2; side++)
                {
                    var self = side == 0 ? cd.From : cd.To;
                    var other = side == 0 ? cd.To : cd.From;
                    int dx = other.X - self.X, dy = other.Y - self.Y;
                    var ctr = Center(self);
                    float r, cy = ctr.y;
                    if (self.Equals(layout.Hero))
                    {
                        var port = PortHero[t];
                        r = (dx != 0 ? port[0] : dy < 0 ? port[1] : port[2]) / 100f * HeroScale / 0.78f;
                        cy = (self.Y - minY) * _cell + heroCy;
                    }
                    else r = (layout.PartAt(self) == LineMachinePart.Link ? PortLink[t] : PortEnd[t]) / 100f * PartScale / 0.56f;
                    AddCollar(root, ctr.x, cy, dx, dy, r, def.Kind);
                }

            // 流れる点 (稼働中だけ。遠い方 → 近い方 = 本体へ集まる向き)
            if (active)
            {
                Color dotColor = def.Kind == LineKind.Smelt ? Color.Lerp(S.Orange, Color.white, 0.4f) : def.Kind == LineKind.Process ? S.Teal : S.Orange;
                float ds = Mathf.Max(4f, _cell * 0.07f);
                for (int i = 0; i < layout.Conduits.Count; i++)
                {
                    var cd = layout.Conduits[i];
                    var dot = S.Image(root, "Flow", null, dotColor, false);
                    CenterRect(dot.rectTransform, 0, 0, ds, ds);
                    _flowDots.Add(new FlowDot { Img = dot, From = Center(cd.From), To = Center(cd.To), Phase = (i * 0.37f + index * 0.11f) % 1f });
                }
            }

            float ps = _cell * PartScale;
            foreach (var c in layout.Cells)
            {
                var part = layout.PartAt(c);
                if (part == LineMachinePart.Hero) continue;
                var sprite = IconLibrary.Machine(part == LineMachinePart.Link ? "link" : "end", kind);
                if (sprite == null) continue;
                var ctr = Center(c);
                var img = S.Image(root, part == LineMachinePart.Link ? "Link" : "End", sprite, tint, false);
                img.preserveAspect = true;
                S.Place(img.rectTransform, ctr.x - ps / 2f, ctr.y - ps / 2f, ps, ps);
            }

            float hs = _cell * HeroScale;
            float hx = (layout.Hero.X - minX) * _cell + (_cell - hs) / 2f, hy = (layout.Hero.Y - minY) * _cell + _cell * HeroTop;
            var h = S.Image(root, "Hero", hero, tint, false);
            h.preserveAspect = true;
            S.Place(h.rectTransform, hx, hy, hs, hs);
            return true;
        }

        /// <summary>
        /// 確かめ用 (Issue #343): 盤の設備の「機械の絵」が、占めるマスぶん出ているか。
        /// expect = Core の配置から数えた本体・部品・配管の数、found = 実際に作られた絵の数 (絵が取り込まれていないときは found が 0)。
        /// </summary>
        private string MachineProbeJson()
        {
            int eHero = 0, eEnd = 0, eLink = 0, ePipe = 0, fHero = 0, fEnd = 0, fLink = 0, fPipe = 0, fCollar = 0, eBridge = 0, fBridge = 0, fStage = 0;
            if (_s != null)
            {
                foreach (var p in _s.Board.Pieces)
                {
                    var l = LineMachineLayout.Build(p.Cells());
                    if (l == null) continue;
                    eHero++;
                    ePipe += l.Conduits.Count;
                    foreach (var c in l.Cells)
                    {
                        var part = l.PartAt(c);
                        if (part == LineMachinePart.End) eEnd++;
                        else if (part == LineMachinePart.Link) eLink++;
                    }
                }
                eBridge = LineAdjacency.Of(_s).Links.Count + LineBoardOps.SameStageLinks(_s).Count;
            }
            if (_pieceLayer != null)
                foreach (Transform piece in _pieceLayer)
                    foreach (Transform t in piece)
                        switch (t.name)
                        {
                            case "Hero": fHero++; break;
                            case "End": fEnd++; break;
                            case "Link": fLink++; break;
                            case "Pipe": fPipe++; break;
                            case "Collar": fCollar++; break;
                            case "Stage": fStage++; break;
                        }
            if (_linkLayer != null)
                foreach (Transform t in _linkLayer) if (t.name == "Bridge") fBridge++;
            // 接続口の金具 = 配管 1 本につき 2 つ (両端)。橋 = 接している辺ごとに 1 本 (橋の金具は設備の中には数えない)
            return "{\"expect\":{\"hero\":" + eHero + ",\"end\":" + eEnd + ",\"link\":" + eLink + ",\"pipe\":" + ePipe + ",\"collar\":" + (ePipe * 2) + ",\"stage\":" + eHero + ",\"bridge\":" + eBridge
                 + "},\"found\":{\"hero\":" + fHero + ",\"end\":" + fEnd + ",\"link\":" + fLink + ",\"pipe\":" + fPipe + ",\"collar\":" + fCollar + ",\"stage\":" + fStage + ",\"bridge\":" + fBridge + "}}";
        }

        private void PieceEdge(Transform parent, float x, float y, float w, float h, Color color, bool rainbow, float phase)
        {
            var e = S.Image(parent, "E", null, color);
            S.Place(e.rectTransform, x, y, w, h);
            if (rainbow) e.gameObject.AddComponent<RainbowTint>().Phase = phase;
        }

        /// <summary>設備の角の小さな印 (「！」「＋」)。</summary>
        private void CornerMark(Transform parent, float x, float y, string glyph, Color color)
        {
            var plate = S.Image(parent, "Mark", S.Cut(4), color);
            S.Place(plate.rectTransform, x, y, 28, 28);
            var t = L(plate.transform, "G", glyph, 24, S.Bg, TextAlignmentOptions.Center);
            S.Stretch(t.rectTransform);
        }

        // ================= 毎フレーム =================

        /// <summary>つながりの印の点滅と、PC のキー・マウス (回すキー・ホイール・マウスに合わせたゴースト)。</summary>
        private void AnimateBoard()
        {
            if (_s == null || _cell <= 0) return;
            float time = Time.unscaledTime;
            bool fast = time < _linkFastUntil; // マージ・購入・スキルのあと、しばらく速く点滅 (LineGame.Fx.cs)
            float a = MotionPrefs.Reduced ? 0.9f : 0.7f + 0.3f * Mathf.Sin(time * (fast ? 14f : 4f)); // 演出の動き「控えめ」(Issue #60) は点滅しない
            foreach (var d in _linkArrows) d.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, a);
            AnimateFlow(time);
            AnimateShipPanel(time);
            UpdateBoardInput();
        }

        /// <summary>流れる点: 稼働中の設備の配管で、材料が本体へ集まる向き (遠い方 → 本体) に小さな点が動く。動きを減らす設定のときは出さない。</summary>
        private void AnimateFlow(float time)
        {
            bool show = !MotionPrefs.Reduced;
            foreach (var f in _flowDots)
            {
                if (f.Img == null) continue;
                if (f.Img.gameObject.activeSelf != show) f.Img.gameObject.SetActive(show);
                if (!show) continue;
                float k = (time * 0.6f + f.Phase) % 1f;
                var pos = Vector2.Lerp(f.From, f.To, k);
                f.Img.rectTransform.anchoredPosition = new Vector2(pos.x, -pos.y);
            }
        }

        private void UpdateBoardInput()
        {
            if (_pickKind == PickKind.None || ShopOpen || BoostOpen || BoostPickOpen || ProtocolOpen || UfoTradeOpen) return;
            // Esc: 選びをやめる (PC。長押しの途中の Esc は PressRelay が取り消す。決まったあとの Esc がここ)
            if (Input.GetKeyDown(KeyCode.Escape)) { ClearSelection(); return; }
            // 回す: R (Shift で逆回り)・ホイール。右クリックは OnBoardPress
            if (Input.GetKeyDown(KeyCode.R)) RotatePick(Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? -1 : 1);
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.1f) RotatePick(wheel > 0 ? -1 : 1);
            // マウスを動かしたら、ゴーストがついてくる (指のときは、タップで位置を決める)
            if (Input.touchCount == 0 && Input.mousePosition != _lastMouse)
            {
                _lastMouse = Input.mousePosition;
                if (ScreenToCell(_lastMouse, out int cx, out int cy)) MoveGhostToCell(cx, cy);
            }
        }

        // ================= 長押し (Issue #342) =================

        /// <summary>
        /// 盤を押し始めた (画面の座標)。押したマスと設備を覚える。設備の上なら true (長押しの対象。輪が出て、0.4 秒で選ぶ)、
        /// 空きマス・盤の外なら false (長押しにならず、今までどおりのタップだけ)。
        /// </summary>
        private bool OnBoardPressBegan(Vector2 screen)
        {
            _pressCx = _pressCy = -1;
            _pressPieceId = 0;
            if (_s == null || !ScreenToCell(screen, out int cx, out int cy)) return false;
            _pressCx = cx;
            _pressCy = cy;
            var piece = _s.Board.PieceAt(cx, cy);
            _pressPieceId = piece != null ? piece.Id : 0;
            return piece != null;
        }

        /// <summary>長押しが決まった: 押し始めの設備を選ぶ (タップなら起きる「マージ」「置く場所の指定」にはならない)。</summary>
        private void OnBoardLongPressed(Vector2 screen)
        {
            HidePressRing();
            if (_s == null || _pressCx < 0 || _pressPieceId == 0) return;
            // 押しているあいだに設備が動いた・無くなった (自動マージ・イベント) ときは選ばない
            var now = _s.Board.PieceAt(_pressCx, _pressCy);
            if (now == null || now.Id != _pressPieceId) return;
            Haptics.Buzz(); // 設定「振動」
            PressCell(_pressCx, _pressCy, LinePressKind.LongPress);
        }

        /// <summary>押している設備のマスを、長押しが決まるまでにティールへ染める (progress 0〜1。0 以下で消す)。動きを減らす設定のときは一定の濃さ。</summary>
        private void ShowPressRing(float progress)
        {
            var p = progress > 0f && _s != null && _pressPieceId != 0 ? _s.Board.Find(_pressPieceId) : null;
            if (p == null) { HidePressRing(); return; }
            float alpha = MotionPrefs.Reduced ? 0.35f : 0.55f * progress; // 0.55 = ゴーストと同じ濃さ
            int i = 0;
            foreach (var c in p.Cells())
            {
                if (i >= _pressCells.Count) break;
                var g = _pressCells[i++];
                if (!g.gameObject.activeSelf) g.gameObject.SetActive(true);
                g.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, alpha);
                S.Place(g.rectTransform, c.X * _cell + 4, c.Y * _cell + 4, _cell - 8, _cell - 8);
            }
            for (; i < _pressCells.Count; i++) if (_pressCells[i].gameObject.activeSelf) _pressCells[i].gameObject.SetActive(false);
            _pressLayer.SetAsLastSibling();
        }

        private void HidePressRing()
        {
            foreach (var g in _pressCells) if (g.gameObject.activeSelf) g.gameObject.SetActive(false);
        }

        /// <summary>タップとみなす指のぶれの幅 (画面の画素)。ふつうのタップとスクロール・ドラッグの区別 (LineGame.Frontier.cs の地図のタップと同じ幅)。</summary>
        internal static float PressSlop() => FrTapSlop();

        /// <summary>画面の座標がどのマスか。盤の外なら false。</summary>
        private bool ScreenToCell(Vector2 screen, out int cx, out int cy)
        {
            cx = cy = -1;
            if (_grid == null || _cell <= 0) return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_grid, screen, null, out var lp)) return false;
            float w = _viewCols * _cell, h = _viewRows * _cell;
            float x = lp.x + w / 2f, y = h / 2f - lp.y; // 中心が原点 → 左上が原点
            if (x < 0 || y < 0 || x >= w || y >= h) return false;
            cx = (int)(x / _cell);
            cy = (int)(y / _cell);
            return true;
        }
    }

    /// <summary>
    /// 盤・手持ちのカードの押しを、タップ・長押し・取り消しに分けて渡す (Issue #342)。分け方そのものは Core の LinePressGesture (テストあり)。
    /// ここは押した・離した・指が動いた・時間が進んだを渡すだけ。
    /// - 指をずらす・ほかの指が触れる・盤やカードの外へ出る・Esc・指の取りこぼし = 取り消し (タップにも長押しにもならない)。
    ///   スクロールやドラッグは、ずれの幅 (PressSlop) を超えた時点で取り消しになる。ドラッグの処理は奪わない (親の ScrollRect はそのまま動く)
    /// - 左クリック・指 = タップ / 長押し。右クリックはクリックの瞬間に RightClicked (PC。何も選んでいなければ選ぶ・選んでいれば回す)
    /// </summary>
    public sealed class PressRelay : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        /// <summary>押し始め (画面の座標)。長押しの対象 (設備・カードの上) なら true。null は常に true。</summary>
        public Func<Vector2, bool> Began;
        /// <summary>タップ (離した画面の座標)。</summary>
        public Action<Vector2> Tapped;
        /// <summary>長押しが決まった (押し始めの座標)。</summary>
        public Action<Vector2> LongPressed;
        public Action<Vector2> RightClicked;
        /// <summary>押している途中の輪の進み (0〜1。長押しが決まる前だけ。押してすぐは 0 のまま)。</summary>
        public Action<float> Holding;
        /// <summary>押し終わり・取り消し・長押しが決まったとき (輪を消す)。</summary>
        public Action HoldEnded;

        private readonly LinePressGesture _g = new LinePressGesture();
        private int _pointerId;
        private Vector2 _downPos;

        public void OnPointerDown(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left) return;
            if (_g.Active) { Dispatch(_g.Cancel(), e.position); return; } // 2 本目の指 = 最初の押しも取り消す
            _g.Slop = LineGame.PressSlop();
            _pointerId = e.pointerId;
            _downPos = e.position;
            bool longPressable = Began == null || Began(e.position);
            _g.Begin(e.position.x, e.position.y, Time.unscaledTime, longPressable);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.button != PointerEventData.InputButton.Left || e.pointerId != _pointerId || !_g.Active) return;
            var ev = _g.End(e.position.x, e.position.y, Time.unscaledTime);
            HoldEnded?.Invoke();
            Dispatch(ev, e.position);
        }

        /// <summary>押したまま盤・カードの外へ出た = 取り消し (離しても何も起きない)。長押しが決まったあとは選びを変えない。</summary>
        public void OnPointerExit(PointerEventData e)
        {
            if (!_g.Active || e.pointerId != _pointerId) return;
            Dispatch(_g.Cancel(), e.position);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (e.button == PointerEventData.InputButton.Right) RightClicked?.Invoke(e.position);
        }

        private void Update()
        {
            if (!_g.Active) return;
            float now = Time.unscaledTime;
            // 指が離れたのに Up が来なかった・ほかの指が触れた・Esc: 取り消し
            if (!PointerHeld() || Input.touchCount > 1 || (!_g.Fired && Input.GetKeyDown(KeyCode.Escape)))
            {
                Dispatch(_g.Cancel(), _downPos);
                return;
            }
            var pos = CurrentPosition();
            var ev = _g.Move(pos.x, pos.y, now);
            if (ev == LinePressEvent.None) ev = _g.Tick(now);
            if (ev != LinePressEvent.None) { Dispatch(ev, ev == LinePressEvent.LongPress ? _downPos : pos); return; }
            if (!_g.Fired) Holding?.Invoke(_g.Progress(now));
        }

        private void OnDisable()
        {
            // 押している最中に画面が閉じた・切り替わった。破棄の最中なので、輪を消す呼び出しはしない
            if (_g.Active) _g.Cancel();
        }

        private void Dispatch(LinePressEvent ev, Vector2 pos)
        {
            switch (ev)
            {
                case LinePressEvent.Tap: Tapped?.Invoke(pos); break;
                case LinePressEvent.LongPress: LongPressed?.Invoke(pos); break;
                case LinePressEvent.Cancelled: HoldEnded?.Invoke(); break;
            }
        }

        private bool PointerHeld()
        {
            if (_pointerId < 0) return Input.GetMouseButton(0) || Input.GetMouseButtonUp(0); // 離したフレームは Up の処理に任せる
            for (int i = 0; i < Input.touchCount; i++)
                if (Input.GetTouch(i).fingerId == _pointerId) return true;
            return false;
        }

        private Vector2 CurrentPosition()
        {
            if (_pointerId >= 0)
                for (int i = 0; i < Input.touchCount; i++)
                {
                    var t = Input.GetTouch(i);
                    if (t.fingerId == _pointerId) return t.position;
                }
            return Input.mousePosition;
        }
    }
}

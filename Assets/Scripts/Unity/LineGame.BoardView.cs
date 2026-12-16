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
    /// 盤の見た目はデザインのモックがまだ無いので **仮** (#296 で Design に依頼。納品されたら差し替える)。
    ///
    /// - マス: 空き (暗い) / 使えないマス (灰の地に「×」。宇宙ゴミ・一点集中の外周) / 置ける場所 (選んだ設備が置けるマスだけ、ティールの地)
    /// - 設備: ポリオミノの形のまま、マスごとに塗って外周だけ枠線を引く。枠はレベル色 (レアは金・選択中はティール・つながっていないものは赤)。
    ///   形の中心に絵と Lv の札、レアは◆。隣接ボーナスは「+10%」の札 (最大 +30% は金)、つながっていない設備は赤い「！」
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

        private RectTransform _boardArea, _grid, _cellLayer, _pieceLayer, _linkLayer, _ghostLayer;
        private float _cell;
        private int _viewCols, _viewRows;
        // 盤の設備の絵を作り直す目印 (盤・つながり・選択が変わったとき)
        private string _boardSig = "";
        private readonly List<Image> _cellImgs = new List<Image>();
        private readonly Dictionary<int, TextMeshProUGUI> _cellMarks = new Dictionary<int, TextMeshProUGUI>();
        private readonly List<Image> _ghostCells = new List<Image>();
        private readonly List<Image> _linkDots = new List<Image>();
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
            _boardArea.offsetMax = new Vector2(-(BandW + 20), 0);

            // マスの並び (大きさは LayoutBoard で決める)。盤の外へはみ出す絵 (ゴースト) は切る
            _grid = S.Rect(_boardArea, "Grid");
            _grid.anchorMin = _grid.anchorMax = _grid.pivot = new Vector2(0.5f, 0.5f);
            _grid.sizeDelta = new Vector2(100, 100);
            _grid.gameObject.AddComponent<RectMask2D>();
            var hit = _grid.gameObject.AddComponent<Image>(); // タップを受ける (見えない)
            hit.color = new Color(0, 0, 0, 0);
            hit.raycastTarget = true;
            _grid.gameObject.AddComponent<BoardPointer>().Clicked = OnBoardClick;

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
                        float size = Mathf.Max(24f, Mathf.Round(_cell * 0.4f / 12f) * 12f);
                        var mark = L(_cellLayer, "X", "×", size, S.Dim, TextAlignmentOptions.Center, false);
                        S.Place(mark.rectTransform, x * _cell, y * _cell, _cell, _cell);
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
            _linkDots.Clear();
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

            // つながり: 前の工程と後ろの工程が接している辺に印を置く
            foreach (var lk in map.Links)
            {
                var a = board.Find(lk.from);
                var b = board.Find(lk.to);
                if (a == null || b == null || !EdgeMid(a, b, out var mid)) continue;
                var dot = S.Image(_linkLayer, "Link", S.Cut(4), S.Teal);
                S.Place(dot.rectTransform, mid.x - 8, mid.y - 8, 16, 16);
                dot.rectTransform.localRotation = Quaternion.Euler(0, 0, 45); // 菱形 (仮)
                _linkDots.Add(dot);
            }
        }

        private LineStageDef StageDefOf(LineKind kind)
        {
            foreach (var d in _s.Layout.Stages) if (d.Kind == kind) return d;
            return null;
        }

        private string StageOfKind(LineKind kind) => StageDefOf(kind)?.Id;

        /// <summary>2台の接している辺の中点 (盤の絵の座標)。接していなければ false。</summary>
        private bool EdgeMid(LinePiece a, LinePiece b, out Vector2 mid)
        {
            foreach (var ca in a.Cells())
                foreach (var cb in b.Cells())
                    if (Mathf.Abs(ca.X - cb.X) + Mathf.Abs(ca.Y - cb.Y) == 1)
                    {
                        mid = new Vector2((ca.X + cb.X + 1) * 0.5f * _cell, (ca.Y + cb.Y + 1) * 0.5f * _cell);
                        return true;
                    }
            mid = Vector2.zero;
            return false;
        }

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

            Color fill = Color.Lerp(look.FillTop, look.FillBottom, 0.45f);
            if (!active) fill = Color.Lerp(fill, S.Bg, 0.45f); // つながっていない設備は暗く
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

            // 絵・Lv の札・◆は、形の中心に近いマスへ。ボーナスの札は一番遠いマスへ (重ならないように)
            float cx = 0, cy = 0;
            foreach (var c in cells) { cx += c.X; cy += c.Y; }
            cx /= cells.Count; cy /= cells.Count;
            LineCell lab = cells[0];
            float best = float.MaxValue;
            foreach (var c in cells)
            {
                float d = (c.X - cx) * (c.X - cx) + (c.Y - cy) * (c.Y - cy);
                if (d < best - 1e-4f) { best = d; lab = c; }
            }
            LineCell far = cells[0];
            float farD = -1f;
            foreach (var c in cells)
            {
                float d = (c.X - lab.X) * (c.X - lab.X) + (c.Y - lab.Y) * (c.Y - lab.Y);
                if (d > farD) { farD = d; far = c; }
            }
            float bx = (lab.X - minX) * _cell, by = (lab.Y - minY) * _cell;

            var icon = MachineIcon(root, def, _cell * 0.6f);
            float isz = _cell * 0.56f;
            S.Place(icon, bx + (_cell - isz) / 2f, by + _cell * 0.05f, isz, isz);

            var badge = S.Image(root, "Badge", S.Cut(4), look.Frame);
            S.Place(badge.rectTransform, bx + 5, by + _cell - 31, 52, 26);
            var badgeText = L(badge.transform, "Lv", "Lv" + eq.Tier, 20, look.BadgeText, TextAlignmentOptions.Center);
            S.Stretch(badgeText.rectTransform);
            S.Fit(badgeText, 12);
            if (look.Rainbow) badge.gameObject.AddComponent<RainbowTint>().Phase = 0.3f;

            if (eq.Rarity > 0)
            {
                var dia = L(root, "Rare", LineUnit.Diamonds(eq.Rarity), 20, S.Gold, TextAlignmentOptions.Left);
                S.Place(dia.rectTransform, bx + 6, by + 2, 72, 26);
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
            foreach (var d in _linkDots) d.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, a);
            UpdateBoardInput();
        }

        private void UpdateBoardInput()
        {
            if (_pickKind == PickKind.None || ShopOpen || BoostOpen || BoostPickOpen || ProtocolOpen || UfoTradeOpen) return;
            // 回す: R (Shift で逆回り)・ホイール。右クリックは OnBoardClick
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

    /// <summary>盤のタップを受ける。クリックの画面座標とボタン (右クリックは「回す」)。</summary>
    public sealed class BoardPointer : MonoBehaviour, IPointerClickHandler
    {
        public Action<Vector2, PointerEventData.InputButton> Clicked;

        public void OnPointerClick(PointerEventData eventData) => Clicked?.Invoke(eventData.position, eventData.button);
    }
}

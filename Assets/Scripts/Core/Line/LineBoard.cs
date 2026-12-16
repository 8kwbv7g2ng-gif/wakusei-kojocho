using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>盤のマスの中身 (Issue #280)。</summary>
    public enum LineCellKind
    {
        /// <summary>空き。</summary>
        Empty = 0,
        /// <summary>設備が載っている。</summary>
        Facility = 1,
        /// <summary>使えないマス (イベントのゴミ・ブラックホールなど)。何も置けない。</summary>
        Blocked = 2,
    }

    /// <summary>盤への置き方 1 通り: 形の左上 (anchor) のマス + 向き (0〜3。時計回りに 90 度ずつ)。</summary>
    public readonly struct LinePlacement : IEquatable<LinePlacement>
    {
        public readonly int X, Y, Rotation;
        public LinePlacement(int x, int y, int rotation) { X = x; Y = y; Rotation = rotation; }
        public bool Equals(LinePlacement o) => X == o.X && Y == o.Y && Rotation == o.Rotation;
        public override bool Equals(object obj) => obj is LinePlacement p && Equals(p);
        public override int GetHashCode() => (X * 31 + Y) * 31 + Rotation;
        public override string ToString() => $"({X},{Y})r{Rotation}";
    }

    /// <summary>盤に置いてある設備 1 台 (置いた位置と向きつき)。</summary>
    public sealed class LinePiece
    {
        /// <summary>盤の中で一意な番号 (置くたびに増える。外して置き直すと変わる)。</summary>
        public int Id;
        public LineEquipment Equipment;
        /// <summary>形の左上のマス (<see cref="LineShapes.Cells"/> は左上を (0,0) にそろえてある)。</summary>
        public int X, Y;
        /// <summary>向き。同じ形になる向きは一番小さい値にそろえる (<see cref="LineShapes.CanonicalRotation"/>)。</summary>
        public int Rotation;

        public LinePlacement Placement => new LinePlacement(X, Y, Rotation);

        /// <summary>盤の上で占めているマス (y, x の順)。</summary>
        public IEnumerable<LineCell> Cells()
        {
            foreach (var c in LineShapes.Cells(Equipment.Shape, Rotation))
                yield return new LineCell(X + c.X, Y + c.Y);
        }

        public LinePiece Copy() => new LinePiece { Id = Id, Equipment = Equipment, X = X, Y = Y, Rotation = Rotation };
    }

    /// <summary>
    /// 配置の盤 (Issue #280・docs/shared-decisions.md「パズル配置式」)。Cols × Rows (既定 6×7。仮) のマスの集まりで、
    /// 各マスは「空き／設備／使えないマス」。UnityEngine に依存しない。
    /// 操作は 置く (<see cref="Place"/>)・動かす (<see cref="Move"/>)・回す (<see cref="Rotate"/>。90度ずつ。鏡像は無い)・外す (<see cref="Remove"/>)。
    /// 配置の検証は「盤の内・ほかの設備と重ならない・使えないマスでない」の3つだけ。
    /// 「置ける場所」の列挙 (全アンカー × 全向き。<see cref="Placements"/>) はゴースト表示と買えるかの判定が使う。
    /// 盤の大きさは作るときに決め、あとから行・列を足せる (<see cref="Grow"/>。拡張は #291)。減らさない。
    /// 盤は工場の設備の位置だけを持つ。生産の計算は今までどおり LineState.Units (工程ごとの段位の並び) で、
    /// 盤とのつながりは <see cref="LineBoardOps"/> が保つ。
    /// </summary>
    public sealed class LineBoard
    {
        /// <summary>盤の既定の大きさ (試作品。仮。最大サイズと拡張のしかたは #291)。</summary>
        public const int DefaultCols = 6, DefaultRows = 7;

        /// <summary>盤の大きさ。足すだけで減らない (<see cref="Grow"/>。Issue #291)。</summary>
        public int Cols { get; private set; }
        public int Rows { get; private set; }

        // マスごとの置いてある設備の番号 (0 = 空き、-1 = 使えないマス)。
        private int[] _cell;
        // 使えないマスの種類の印 (0 = 印なし。イベントごとに別の値を使い、そのイベントが終わるとき自分の印だけ外す)。
        private int[] _blockTag;
        private readonly List<LinePiece> _pieces = new List<LinePiece>();
        private int _nextId = 1;
        private int _version;

        /// <summary>盤が変わるたびに増える番号 (置く・動かす・回す・外す・中身の差し替え・使えないマス・全消し)。つながりの判定 (LineAdjacency) のキャッシュの見張りに使う。</summary>
        public int Version => _version;

        public LineBoard(int cols = DefaultCols, int rows = DefaultRows)
        {
            Cols = Math.Max(1, cols);
            Rows = Math.Max(1, rows);
            _cell = new int[Cols * Rows];
            _blockTag = new int[Cols * Rows];
        }

        public IReadOnlyList<LinePiece> Pieces => _pieces;
        public int CellTotal => Cols * Rows;
        /// <summary>次に置く設備に付く番号 (Clone で引き継ぐ)。</summary>
        public int NextId => _nextId;

        /// <summary>
        /// 行・列を足して盤を広げる (Issue #291。減らす指定は無視する)。足すのは右と下だけで、置いてある設備・使えないマスの位置は変わらない
        /// (なぜ: 画面の座標が動くと、いま見ている設備の位置が盤の拡張でずれるため)。広がったら true。
        /// </summary>
        public bool Grow(int cols, int rows)
        {
            int nc = Math.Max(Cols, cols), nr = Math.Max(Rows, rows);
            if (nc == Cols && nr == Rows) return false;
            var cell = new int[nc * nr];
            var tag = new int[nc * nr];
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Cols; x++)
                {
                    cell[y * nc + x] = _cell[y * Cols + x];
                    tag[y * nc + x] = _blockTag[y * Cols + x];
                }
            _cell = cell;
            _blockTag = tag;
            Cols = nc;
            Rows = nr;
            _version++;
            return true;
        }

        /// <summary>盤の一番外側のマスか (一点集中の代償で使えなくなるマス。Issue #291)。</summary>
        public bool OnRing(int x, int y) => InBounds(x, y) && (x == 0 || y == 0 || x == Cols - 1 || y == Rows - 1);

        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Cols && y < Rows;

        public LineCellKind KindAt(int x, int y)
        {
            if (!InBounds(x, y)) return LineCellKind.Blocked; // 盤の外は使えない
            int v = _cell[y * Cols + x];
            return v == 0 ? LineCellKind.Empty : v < 0 ? LineCellKind.Blocked : LineCellKind.Facility;
        }

        /// <summary>そのマスに載っている設備 (無ければ null)。</summary>
        public LinePiece PieceAt(int x, int y)
        {
            if (!InBounds(x, y)) return null;
            int v = _cell[y * Cols + x];
            return v > 0 ? Find(v) : null;
        }

        public LinePiece Find(int id)
        {
            foreach (var p in _pieces) if (p.Id == id) return p;
            return null;
        }

        public int EmptyCount()
        {
            int n = 0;
            foreach (int v in _cell) if (v == 0) n++;
            return n;
        }

        public int OccupiedCount()
        {
            int n = 0;
            foreach (int v in _cell) if (v > 0) n++;
            return n;
        }

        // ---- 使えないマス ----

        /// <summary>そのマスを使えなくする (空きのマスだけ。設備が載っている・盤の外・もう使えないなら false)。tag は種類の印 (1 以上)。</summary>
        public bool Block(int x, int y, int tag = 1)
        {
            if (!InBounds(x, y) || _cell[y * Cols + x] != 0) return false;
            _cell[y * Cols + x] = -1;
            _blockTag[y * Cols + x] = Math.Max(1, tag);
            _version++;
            return true;
        }

        public bool Unblock(int x, int y)
        {
            if (!InBounds(x, y) || _cell[y * Cols + x] >= 0) return false;
            _cell[y * Cols + x] = 0;
            _blockTag[y * Cols + x] = 0;
            _version++;
            return true;
        }

        public int BlockedCount(int tag = 0)
        {
            int n = 0;
            for (int i = 0; i < _cell.Length; i++)
                if (_cell[i] < 0 && (tag <= 0 || _blockTag[i] == tag)) n++;
            return n;
        }

        /// <summary>使えないマス (y, x の順)。tag が 0 以下ならすべて。</summary>
        public List<LineCell> BlockedCells(int tag = 0)
        {
            var list = new List<LineCell>();
            for (int i = 0; i < _cell.Length; i++)
                if (_cell[i] < 0 && (tag <= 0 || _blockTag[i] == tag)) list.Add(new LineCell(i % Cols, i / Cols));
            return list;
        }

        // ---- 置ける場所の判定・列挙 ----

        /// <summary>
        /// 形 shape を、左上を (x, y)・向き rotation で置けるか (盤の内・使えないマスでない・ほかの設備と重ならない)。
        /// ignoreId の設備は無いものとして数える (動かす・回すのとき、自分自身とは重なっていい)。
        /// </summary>
        public bool CanPlace(LineShape shape, int x, int y, int rotation, int ignoreId = 0)
        {
            foreach (var c in LineShapes.Cells(shape, rotation))
            {
                int cx = x + c.X, cy = y + c.Y;
                if (!InBounds(cx, cy)) return false;
                int v = _cell[cy * Cols + cx];
                if (v < 0) return false;
                if (v > 0 && v != ignoreId) return false;
            }
            return true;
        }

        /// <summary>
        /// 形 shape を置ける場所の全部 (盤の全アンカー × 全向き)。向きは回して同じ形になるものを 1 つにまとめる
        /// (正方形は 1・直線・S字・Z字は 2・ほかは 4 通り。<see cref="LineShapes.DistinctRotationCount"/>)。
        /// 並びは y → x → 向きの順。ゴースト表示・買えるかの判定に使う。盤は変えない。
        /// </summary>
        public List<LinePlacement> Placements(LineShape shape, int ignoreId = 0)
        {
            var list = new List<LinePlacement>();
            var rots = DistinctRotations(shape);
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Cols; x++)
                    foreach (int r in rots)
                        if (CanPlace(shape, x, y, r, ignoreId)) list.Add(new LinePlacement(x, y, r));
            return list;
        }

        /// <summary>その形が置ける場所が 1 つでもあるか (<see cref="Placements"/> を作らずに調べる)。</summary>
        public bool HasPlacement(LineShape shape, int ignoreId = 0) => FirstPlacement(shape, out _, ignoreId);

        /// <summary>置ける場所のうち一番前 (y → x → 向きの順) のもの。無ければ false。</summary>
        public bool FirstPlacement(LineShape shape, out LinePlacement found, int ignoreId = 0)
        {
            var rots = DistinctRotations(shape);
            for (int y = 0; y < Rows; y++)
                for (int x = 0; x < Cols; x++)
                    foreach (int r in rots)
                        if (CanPlace(shape, x, y, r, ignoreId)) { found = new LinePlacement(x, y, r); return true; }
            found = default;
            return false;
        }

        private static readonly Dictionary<LineShape, int[]> RotCache = new Dictionary<LineShape, int[]>();

        /// <summary>重ならない向き (0〜3 のうち、同じ形になる向きは一番小さいものだけ)。</summary>
        public static int[] DistinctRotations(LineShape shape)
        {
            lock (RotCache)
            {
                if (RotCache.TryGetValue(shape, out var cached)) return cached;
                var list = new List<int>();
                for (int r = 0; r < 4; r++) if (LineShapes.CanonicalRotation(shape, r) == r) list.Add(r);
                var arr = list.ToArray();
                RotCache[shape] = arr;
                return arr;
            }
        }

        // ---- 操作 ----

        /// <summary>設備を置く。置けたらその番号 (1 以上)、置けなければ 0 (盤は変わらない)。</summary>
        public int Place(LineEquipment equipment, int x, int y, int rotation)
        {
            int rot = LineShapes.CanonicalRotation(equipment.Shape, rotation);
            if (!CanPlace(equipment.Shape, x, y, rot)) return 0;
            var piece = new LinePiece { Id = _nextId++, Equipment = equipment, X = x, Y = y, Rotation = rot };
            Occupy(piece, piece.Id);
            _pieces.Add(piece);
            _version++;
            return piece.Id;
        }

        /// <summary>
        /// 設備を、決まった番号で置く (セーブの読み込み用。Issue #289)。番号が 1 未満・すでに使われているときは、ふつうに次の番号を付ける。
        /// 番号の続き (NextId) は、読み込んだ番号より先へ進める (あとで置く設備と重ならないように)。
        /// </summary>
        public int PlaceWithId(LineEquipment equipment, int x, int y, int rotation, int id)
        {
            if (id < 1 || Find(id) != null) return Place(equipment, x, y, rotation);
            int rot = LineShapes.CanonicalRotation(equipment.Shape, rotation);
            if (!CanPlace(equipment.Shape, x, y, rot)) return 0;
            var piece = new LinePiece { Id = id, Equipment = equipment, X = x, Y = y, Rotation = rot };
            Occupy(piece, piece.Id);
            _pieces.Add(piece);
            if (_nextId <= id) _nextId = id + 1;
            _version++;
            return piece.Id;
        }

        /// <summary>番号の続きを、少なくとも next にする (セーブの読み込み用。外した設備の番号を再び使わないため)。</summary>
        public void RaiseNextId(int next) { if (next > _nextId) _nextId = Math.Min(next, 1 << 24); }

        /// <summary>置いてある設備を、左上が (x, y) になるよう動かす (向きは変えない)。動かせなければ false (盤は変わらない)。</summary>
        public bool Move(int id, int x, int y)
        {
            var p = Find(id);
            if (p == null || !CanPlace(p.Equipment.Shape, x, y, p.Rotation, id)) return false;
            Occupy(p, 0);
            p.X = x; p.Y = y;
            Occupy(p, id);
            _version++;
            return true;
        }

        /// <summary>置いてある設備を、左上が (x, y)・向きを rotation にして置き直す (動かす + 回す)。置けなければ false。</summary>
        public bool Reposition(int id, int x, int y, int rotation)
        {
            var p = Find(id);
            if (p == null) return false;
            int rot = LineShapes.CanonicalRotation(p.Equipment.Shape, rotation);
            if (!CanPlace(p.Equipment.Shape, x, y, rot, id)) return false;
            Occupy(p, 0);
            p.X = x; p.Y = y; p.Rotation = rot;
            Occupy(p, id);
            _version++;
            return true;
        }

        /// <summary>
        /// 90 度 (時計回り) ずつ回す。steps = -1 で反時計回り。回すと形の外枠が変わるので、まず今の左上のまま回し、
        /// 置けなければ「近い順 (左上のずれが小さい順。同じなら y → x の順)」に ±2 マスの範囲でずらして置ける所を探す。どこにも置けなければ false。
        /// 回して同じ形になる設備 (正方形など) は何も変わらず true。
        /// 鏡像反転は無い (回転だけ。2026-12-16 決定)。
        /// </summary>
        public bool Rotate(int id, int steps = 1)
        {
            var p = Find(id);
            if (p == null) return false;
            int target = LineShapes.CanonicalRotation(p.Equipment.Shape, p.Rotation + steps);
            if (target == p.Rotation) return true;
            if (CanPlace(p.Equipment.Shape, p.X, p.Y, target, id)) return Reposition(id, p.X, p.Y, target);
            LinePlacement? best = null;
            int bestDist = int.MaxValue;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int dist = Math.Abs(dx) + Math.Abs(dy);
                    int nx = p.X + dx, ny = p.Y + dy;
                    if (dist == 0 || dist > bestDist || !CanPlace(p.Equipment.Shape, nx, ny, target, id)) continue;
                    // 同じ近さなら y → x の小さい順 (ループの順で先に見つけたほうを残す)
                    if (dist < bestDist || ny < best.Value.Y || (ny == best.Value.Y && nx < best.Value.X))
                    {
                        best = new LinePlacement(nx, ny, target);
                        bestDist = dist;
                    }
                }
            return best.HasValue && Reposition(id, best.Value.X, best.Value.Y, best.Value.Rotation);
        }

        /// <summary>設備を盤から外す (外した設備を out で返す。どこへ戻すかは呼ぶ側。ふつうは手持ち)。</summary>
        public bool Remove(int id, out LineEquipment removed)
        {
            var p = Find(id);
            if (p == null) { removed = default; return false; }
            Occupy(p, 0);
            _pieces.Remove(p);
            _version++;
            removed = p.Equipment;
            return true;
        }

        public bool Remove(int id) => Remove(id, out _);

        /// <summary>置いてある設備の中身 (段位・レア度) だけ差し替える (マージ・強化のあと。位置と向きはそのまま)。形は変えられない。</summary>
        public bool Replace(int id, LineEquipment equipment)
        {
            var p = Find(id);
            if (p == null || p.Equipment.Shape != equipment.Shape) return false;
            p.Equipment = equipment;
            _version++;
            return true;
        }

        private void Occupy(LinePiece p, int value)
        {
            foreach (var c in LineShapes.Cells(p.Equipment.Shape, p.Rotation))
                _cell[(p.Y + c.Y) * Cols + p.X + c.X] = value;
        }

        /// <summary>設備も使えないマスも全部消す (番号は続ける)。</summary>
        public void Clear()
        {
            Array.Clear(_cell, 0, _cell.Length);
            Array.Clear(_blockTag, 0, _blockTag.Length);
            _pieces.Clear();
            _version++;
        }

        /// <summary>盤の写し (設備・使えないマス・番号の続き)。元の盤は変わらない。惑星をまたぐ持ち越し (LineCarry) と LineState.Clone が使う。</summary>
        public LineBoard Clone()
        {
            var c = new LineBoard(Cols, Rows) { _nextId = _nextId };
            Array.Copy(_cell, c._cell, _cell.Length);
            Array.Copy(_blockTag, c._blockTag, _blockTag.Length);
            foreach (var p in _pieces) c._pieces.Add(p.Copy());
            return c;
        }

        /// <summary>盤の絵 (試験・デバッグ用。'.' 空き・'#' 使えない・設備は番号の下 1 桁)。</summary>
        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Cols; x++)
                {
                    int v = _cell[y * Cols + x];
                    sb.Append(v == 0 ? '.' : v < 0 ? '#' : (char)('0' + v % 10));
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}

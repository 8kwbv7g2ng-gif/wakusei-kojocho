using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 盤の上の設備のつながりの判定の結果 (Issue #281)。<see cref="LineAdjacency.Of"/> が返す。
    /// 盤・Units・工場の表が変わったときだけ作り直し、同じ状態のあいだは同じものを返す (毎 Tick 計算しない)。
    /// </summary>
    public sealed class LineAdjacencyMap
    {
        internal LineBoard Board;
        internal int BoardVersion;
        internal LineLayout Layout;
        internal int UnitsSignature;
        internal bool AssumedConnected;

        internal readonly HashSet<int> Active = new HashSet<int>();
        // 工程 → 稼働している設備の値の個数 (値 → 台数)
        internal readonly Dictionary<string, Dictionary<int, int>> ActiveByStage = new Dictionary<string, Dictionary<int, int>>();
        internal readonly List<(int a, int b)> LinkList = new List<(int, int)>();
        // 稼働している設備の、接している同じ工程の設備の数 (Issue #282。設備の番号 → 台数)
        internal readonly Dictionary<int, int> NeighborCounts = new Dictionary<int, int>();
        // 工程 → 稼働している設備の (値, 隣接ボーナスの倍率)。盤の並び順 (Issue #282)
        internal readonly Dictionary<string, List<(int unit, double mult)>> EntriesByStage = new Dictionary<string, List<(int, double)>>();
        // EntriesByStage と同じ並びの、設備の Id (盤に置けていない台は 0。施設ブーストが Id で台を指すのに使う。Issue #292)
        internal readonly Dictionary<string, List<int>> EntryIdsByStage = new Dictionary<string, List<int>>();

        /// <summary>作り直した回数 (試験用。変更がないあいだは増えない)。</summary>
        public int Rebuilds;

        /// <summary>稼働している (採掘から組立までつながっている) 設備の番号。</summary>
        public IReadOnlyCollection<int> ActivePieceIds => Active;

        /// <summary>つながっている設備の組 (前の工程の設備の番号, 次の工程の設備の番号)。盤でベルトの流れとして見せる (表示のみ)。</summary>
        public IReadOnlyList<(int from, int to)> Links => LinkList;
    }

    /// <summary>隣接ボーナスを「もし」で見る分析 (Issue #288)。Actual 以外は表示の提案用で、実際の生産には使わない。</summary>
    public enum LineAdjacencyMode
    {
        /// <summary>いまの盤のとおり。</summary>
        Actual,
        /// <summary>稼働している各設備が、同じ工程の設備にもう 1 台ずつ接したら (+10% ずつ。最大まで)。</summary>
        OneMore,
        /// <summary>稼働している各設備が、最大のボーナス (+30%) まで接したら。</summary>
        Max,
    }

    /// <summary>
    /// 工程の隣接判定 (Issue #281・docs/shared-decisions.md「パズル配置式」): つながっていない工程は稼働しない。
    ///
    /// - 隣り合う = 2つの設備のセルが辺で接する (上下左右。斜めは不可)
    /// - 工程の順 (採掘 → 精錬 → 加工 → 組立。工場の表の並び) で、前の工程の設備と接している設備だけが「つながっている」。
    ///   工程を飛ばした接触 (採掘が加工に直接接するなど) は数えない。同じ工程の設備どうしが接していても、それだけでは次の工程につながらない
    /// - 判定の単位は大域: 採掘から組立までを途切れずにたどれる連なりに含まれる設備だけが稼働する
    ///   (前から届く + 後ろへ届く、の両方を満たす設備)。つながっていない設備は生産 0 (材料も使わない)
    /// - 工程内の区別はしない (1 工程 1 ライン。惑星ごとの構造の違いなし)
    ///
    /// 盤が変わるたび (置く・動かす・回す・外す・マージ・イベントで消える) に作り直し、そうでなければ前の結果を返す
    /// (<see cref="LineAdjacencyMap"/>)。盤の変化は <see cref="LineBoard.Version"/>、Units の変化は中身の署名で見る
    /// (Units を直接書き換える処理があるため、盤の版だけでは足りない)。セーブの形は変えない (結果は保存しない)。
    /// </summary>
    public static class LineAdjacency
    {
        /// <summary>2台のセルが辺で接しているか (上下左右。斜めは接していない)。</summary>
        public static bool Touches(LinePiece a, LinePiece b)
        {
            if (a == null || b == null || a == b) return false;
            foreach (var ca in a.Cells())
                foreach (var cb in b.Cells())
                    if (Math.Abs(ca.X - cb.X) + Math.Abs(ca.Y - cb.Y) == 1) return true;
            return false;
        }

        /// <summary>工程の順での位置 (工場の表の並び。設備の種類が表に無ければ -1)。</summary>
        public static int StageIndex(LineLayout layout, LineKind kind)
        {
            if (layout == null) return -1;
            for (int i = 0; i < layout.Stages.Count; i++)
                if (layout.Stages[i].Kind == kind) return i;
            return -1;
        }

        /// <summary>
        /// 盤と工場の表だけから、稼働する設備の番号を求める (純粋な計算。キャッシュも盤の補正もしない)。
        /// 前から届く (採掘が起点) 設備と、後ろへ届く (組立が終点) 設備の、両方に入っているもの。
        /// </summary>
        public static HashSet<int> Compute(LineLayout layout, LineBoard board, List<(int a, int b)> links = null, HashSet<int> reachedFromStart = null)
        {
            var active = new HashSet<int>();
            if (layout == null || board == null) return active;
            int n = layout.Stages.Count;
            var byStage = new List<LinePiece>[n];
            for (int i = 0; i < n; i++) byStage[i] = new List<LinePiece>();
            foreach (var p in board.Pieces)
            {
                int i = StageIndex(layout, p.Equipment.Kind);
                if (i >= 0) byStage[i].Add(p);
            }
            // 隣り合う工程どうしの接触だけを拾う (工程を飛ばした接触・同じ工程どうしの接触は見ない)
            var fwd = new HashSet<int>();
            var bwd = new HashSet<int>();
            var down = new Dictionary<int, List<LinePiece>>(); // p → 次の工程の接している設備
            var up = new Dictionary<int, List<LinePiece>>();   // p → 前の工程の接している設備
            for (int i = 0; i + 1 < n; i++)
                foreach (var a in byStage[i])
                    foreach (var b in byStage[i + 1])
                    {
                        if (!Touches(a, b)) continue;
                        if (!down.TryGetValue(a.Id, out var d)) down[a.Id] = d = new List<LinePiece>();
                        d.Add(b);
                        if (!up.TryGetValue(b.Id, out var u)) up[b.Id] = u = new List<LinePiece>();
                        u.Add(a);
                    }
            if (n > 0)
            {
                foreach (var p in byStage[0]) fwd.Add(p.Id);
                for (int i = 1; i < n; i++)
                    foreach (var p in byStage[i])
                        if (up.TryGetValue(p.Id, out var ups) && ups.Exists(x => fwd.Contains(x.Id))) fwd.Add(p.Id);
                foreach (var p in byStage[n - 1]) bwd.Add(p.Id);
                for (int i = n - 2; i >= 0; i--)
                    foreach (var p in byStage[i])
                        if (down.TryGetValue(p.Id, out var downs) && downs.Exists(x => bwd.Contains(x.Id))) bwd.Add(p.Id);
            }
            foreach (int id in fwd) if (bwd.Contains(id)) active.Add(id);
            reachedFromStart?.UnionWith(fwd);
            if (links != null)
                foreach (var kv in down)
                    foreach (var b in kv.Value)
                        if (active.Contains(kv.Key) && active.Contains(b.Id)) links.Add((kv.Key, b.Id));
            return active;
        }

        // ---- 状態から引く (キャッシュつき) ----

        /// <summary>
        /// 今の盤のつながり。盤・Units・工場の表が前と同じなら作り直さない。
        /// Units が盤より先に書き換わっていたら (マージ・イベント・試験が Units を直接変えたとき)、盤を Units に合わせてから判定する。
        /// </summary>
        public static LineAdjacencyMap Of(LineState s)
        {
            if (s == null) return new LineAdjacencyMap();
            s.EnsureShape();
            int sig = UnitsSignature(s);
            var c = s.AdjacencyCache;
            if (c != null && ReferenceEquals(c.Board, s.Board) && c.BoardVersion == s.Board.Version
                && ReferenceEquals(c.Layout, s.Layout) && c.UnitsSignature == sig && c.AssumedConnected == s.AssumeConnected)
                return c;
            LineBoardOps.Reconcile(s);
            var m = new LineAdjacencyMap
            {
                Board = s.Board, BoardVersion = s.Board.Version, Layout = s.Layout, UnitsSignature = sig, AssumedConnected = s.AssumeConnected,
                Rebuilds = (c?.Rebuilds ?? 0) + 1,
            };
            foreach (var def in s.Layout.Stages) { m.ActiveByStage[def.Id] = new Dictionary<int, int>(); m.EntriesByStage[def.Id] = new List<(int, double)>(); m.EntryIdsByStage[def.Id] = new List<int>(); }
            if (s.AssumeConnected)
            {
                // 位置を見ない: Units にあるものを全部数える
                foreach (var p in s.Board.Pieces) m.Active.Add(p.Id);
                foreach (var def in s.Layout.Stages)
                {
                    var used = new HashSet<int>();
                    foreach (int u in s.Units[def.Id])
                    {
                        var counts = m.ActiveByStage[def.Id];
                        counts[u] = (counts.TryGetValue(u, out var k) ? k : 0) + 1;
                        m.EntriesByStage[def.Id].Add((u, 1.0)); // 位置を見ないので隣接ボーナスは付けない
                        int id = 0; // 同じ値の盤の設備を前から順に当てる (なければ 0)
                        foreach (var p in s.Board.Pieces)
                            if (p.Equipment.Kind == def.Kind && p.Equipment.Unit == u && used.Add(p.Id)) { id = p.Id; break; }
                        m.EntryIdsByStage[def.Id].Add(id);
                    }
                }
            }
            else
            {
                m.Active.UnionWith(Compute(s.Layout, s.Board, m.LinkList));
                foreach (var p in s.Board.Pieces)
                {
                    if (!m.Active.Contains(p.Id)) continue;
                    int i = StageIndex(s.Layout, p.Equipment.Kind);
                    var counts = m.ActiveByStage[s.Layout.Stages[i].Id];
                    counts[p.Equipment.Unit] = (counts.TryGetValue(p.Equipment.Unit, out var k) ? k : 0) + 1;
                    int n = CountSameKindNeighbors(p, s.Board, m.Active);
                    m.NeighborCounts[p.Id] = n;
                    m.EntriesByStage[s.Layout.Stages[i].Id].Add((p.Equipment.Unit, BonusMultiplier(n)));
                    m.EntryIdsByStage[s.Layout.Stages[i].Id].Add(p.Id);
                }
            }
            s.AdjacencyCache = m;
            return m;
        }

        private static int UnitsSignature(LineState s)
        {
            unchecked
            {
                int h = 17;
                foreach (var def in s.Layout.Stages)
                {
                    h = h * 31 + 7;
                    if (!s.Units.TryGetValue(def.Id, out var list)) continue;
                    h = h * 31 + list.Count;
                    foreach (int u in list) h = h * 31 + u;
                }
                return h;
            }
        }

        /// <summary>この設備は稼働しているか (採掘から組立まで途切れずにつながっているか)。</summary>
        public static bool IsActive(LineState s, int pieceId) => s != null && Of(s).Active.Contains(pieceId);

        public static bool IsActive(LineState s, LinePiece piece) => piece != null && IsActive(s, piece.Id);

        /// <summary>
        /// 工程の設備 (LineState.Units の並び) のうち稼働しているものの印 (Units と同じ並び)。
        /// 値が同じ設備が複数あって一部だけつながっているときは、前から順に稼働している数だけ true (見分けがつかないため)。
        /// 盤に置けていない台 (盤が満杯など) は false。
        /// </summary>
        public static List<bool> ActiveFlags(LineState s, string stage)
            => ActiveFlags(s, stage, s != null && stage != null && s.Units.TryGetValue(stage, out var u) ? u : null);

        /// <summary>values (その工程の設備の値。並びは自由。画面は高い順に並べ替えて使う) と同じ並びの、稼働している印。</summary>
        public static List<bool> ActiveFlags(LineState s, string stage, IList<int> values)
        {
            var flags = new List<bool>();
            if (s == null || stage == null || values == null) return flags;
            var units = values;
            var m = Of(s);
            var left = m.ActiveByStage.TryGetValue(stage, out var counts) ? new Dictionary<int, int>(counts) : new Dictionary<int, int>();
            foreach (int u in units)
            {
                if (left.TryGetValue(u, out int k) && k > 0) { left[u] = k - 1; flags.Add(true); }
                else flags.Add(false);
            }
            return flags;
        }

        /// <summary>工程の稼働している設備の値 (Units の並びのまま)。生産の速さ (LineSim) が足すのはこれだけ。</summary>
        public static List<int> ActiveUnits(LineState s, string stage)
        {
            var list = new List<int>();
            if (s == null || stage == null || !s.Units.TryGetValue(stage, out var units)) return list;
            var flags = ActiveFlags(s, stage);
            for (int i = 0; i < units.Count; i++) if (flags[i]) list.Add(units[i]);
            return list;
        }

        /// <summary>
        /// つながっていない工程か: 設備は置いてあるのに 1 台も稼働しない、しかも全部の工程に設備がある (= 速さ 0 の原因が配置にある)。
        /// 設備が 0 台の工程がどこかにあるときは、足りないのは設備 (「買う」で直す) なので「つながっていない」とは言わない。Issue #288。
        /// </summary>
        public static bool IsDisconnected(LineState s, string stage)
        {
            if (s == null || stage == null || !s.Units.TryGetValue(stage, out var u) || u.Count == 0 || ActiveCount(s, stage) > 0) return false;
            foreach (var def in s.Layout.Stages)
                if (!s.Units.TryGetValue(def.Id, out var l) || l.Count == 0) return false;
            return true;
        }

        /// <summary>
        /// 鎖が切れている所: 採掘からたどって最初に届かない工程 (その工程が前の工程につながっていない)。
        /// つながっていない工程がなければ null。盤の置き直しの手がかり用 (Issue #288)。
        /// </summary>
        public static string FirstBreak(LineState s)
        {
            if (s == null || s.AssumeConnected) return null;
            s.EnsureShape();
            var reached = new HashSet<int>();
            Compute(s.Layout, s.Board, null, reached);
            foreach (var def in s.Layout.Stages)
            {
                bool any = false, hit = false;
                foreach (var p in s.Board.Pieces)
                    if (p.Equipment.Kind == def.Kind) { any = true; if (reached.Contains(p.Id)) hit = true; }
                if (!hit) return any ? def.Id : null;
            }
            return null;
        }

        /// <summary>工程の置いてあるのにつながっていない台数 (盤に置けていない台も含む)。</summary>
        public static int InactiveCount(LineState s, string stage)
            => s != null && stage != null && s.Units.TryGetValue(stage, out var u) ? Math.Max(0, u.Count - ActiveCount(s, stage)) : 0;

        /// <summary>工程の稼働している台数。</summary>
        public static int ActiveCount(LineState s, string stage)
        {
            if (s == null || stage == null) return 0;
            var m = Of(s);
            int n = 0;
            if (m.ActiveByStage.TryGetValue(stage, out var counts)) foreach (var v in counts.Values) n += v;
            return Math.Min(n, s.Units.TryGetValue(stage, out var u) ? u.Count : 0);
        }

        /// <summary>その値の設備が、工程で稼働しているものとして数えられるか (1 台でも稼働していれば true)。</summary>
        public static bool HasActiveUnit(LineState s, string stage, int unit)
        {
            if (s == null || stage == null) return false;
            return Of(s).ActiveByStage.TryGetValue(stage, out var counts) && counts.TryGetValue(unit, out var k) && k > 0;
        }

        /// <summary>
        /// 1台あたりの表示 (LineScreen.UnitPerMin / CycleSeconds) が、速さを出してよいか。
        /// 持っている設備の値なのに稼働している台が無ければ false (つながっていない)。持っていない値 (これから買う・置く設備の見込み) は true。
        /// </summary>
        public static bool UnitRuns(LineState s, string stage, int unit)
        {
            if (s == null || stage == null || !s.Units.TryGetValue(stage, out var units) || !units.Contains(unit)) return true;
            return HasActiveUnit(s, stage, unit);
        }

        // ---- 隣接ボーナス (Issue #282) ----

        /// <summary>隣接ボーナスの割合: min(接している台数 × 10%, 30%)。</summary>
        public static double Bonus(int neighbors)
            => Math.Min(Math.Max(neighbors, 0) * LineDefs.AdjacencyBonusPerNeighbor, LineDefs.AdjacencyBonusMax);

        /// <summary>設備の速さに掛ける倍率 (1 + ボーナス)。他の倍率とは乗算で合成する (加算にするかは #295)。</summary>
        public static double BonusMultiplier(int neighbors) => 1.0 + Bonus(neighbors);

        /// <summary>いまの倍率 mult (1 + ボーナス) の設備が、もう 1 台接したら / 最大まで接したらの倍率 (Issue #288)。</summary>
        public static double WhatIfMultiplier(double mult, LineAdjacencyMode mode)
        {
            switch (mode)
            {
                case LineAdjacencyMode.OneMore: return 1.0 + Math.Min(Math.Max(mult - 1.0, 0) + LineDefs.AdjacencyBonusPerNeighbor, LineDefs.AdjacencyBonusMax);
                case LineAdjacencyMode.Max: return 1.0 + LineDefs.AdjacencyBonusMax;
                default: return mult;
            }
        }

        /// <summary>工程の稼働している設備の隣接ボーナスの平均 (0.15 = +15%)。稼働している台がなければ 0。</summary>
        public static double MeanBonus(LineState s, string stage)
        {
            var e = ActiveEntries(s, stage);
            if (e.Count == 0) return 0;
            double sum = 0;
            foreach (var (_, mult) in e) sum += mult - 1.0;
            return sum / e.Count;
        }

        /// <summary>
        /// 辺で接している「同じ工程の別の設備」の数。別々の設備の数で数える (長い設備が相手と 3 辺で接しても 1 台。辺の数だと大きい形が有利すぎるため)。
        /// 相手は稼働している設備だけ (つながっていない設備はボーナスを受けず、与えもしない)。Lv・レア度は問わない。
        /// </summary>
        private static int CountSameKindNeighbors(LinePiece p, LineBoard board, HashSet<int> active)
        {
            int n = 0;
            foreach (var q in board.Pieces)
                if (q != p && q.Equipment.Kind == p.Equipment.Kind && active.Contains(q.Id) && Touches(p, q)) n++;
            return n;
        }

        /// <summary>この設備が受けている隣接ボーナスの台数 (稼働していなければ 0)。</summary>
        public static int NeighborCount(LineState s, int pieceId)
            => s != null && Of(s).NeighborCounts.TryGetValue(pieceId, out var n) ? n : 0;

        /// <summary>
        /// 工程の稼働している設備の (値, 隣接ボーナスの倍率)。生産の速さ (LineSim) が足すのはこれ。
        /// ボーナスは設備ごとの速さに掛け、工程全体の合計には掛けない。
        /// </summary>
        public static IReadOnlyList<(int unit, double mult)> ActiveEntries(LineState s, string stage)
            => s != null && stage != null && Of(s).EntriesByStage.TryGetValue(stage, out var l) ? l : (IReadOnlyList<(int, double)>)Array.Empty<(int, double)>();

        /// <summary><see cref="ActiveEntries"/> と同じ並びの設備の Id (盤に置けていない台は 0)。</summary>
        public static IReadOnlyList<int> ActiveEntryIds(LineState s, string stage)
            => s != null && stage != null && Of(s).EntryIdsByStage.TryGetValue(stage, out var l) ? l : (IReadOnlyList<int>)Array.Empty<int>();

        /// <summary>
        /// 値 unit の設備 1 台の隣接ボーナスの倍率 (1 台あたりの表示用)。稼働している同じ値の設備のうち盤の並びで最初の台のもの
        /// (ActiveFlags が「前から順」に稼働を割り当てるのと同じ扱い)。見つからなければ 1。
        /// </summary>
        public static double BonusMultiplierOf(LineState s, string stage, int unit)
        {
            foreach (var e in ActiveEntries(s, stage)) if (e.unit == unit) return e.mult;
            return 1.0;
        }

        /// <summary>values (ActiveFlags と同じ並び) の各設備の隣接ボーナスの倍率。稼働していない台は 1。</summary>
        public static List<double> ActiveBonusMultipliers(LineState s, string stage, IList<int> values)
        {
            var res = new List<double>();
            if (s == null || stage == null || values == null) return res;
            var left = new List<(int unit, double mult)>(ActiveEntries(s, stage));
            foreach (int u in values)
            {
                int i = left.FindIndex(e => e.unit == u);
                if (i >= 0) { res.Add(left[i].mult); left.RemoveAt(i); }
                else res.Add(1.0);
            }
            return res;
        }

        // ---- 置く場所 (つながる場所を先に選ぶ) ----

        /// <summary>
        /// 設備を置く場所の第一候補: 前と後ろの工程の両方の設備に接する場所 → 前の工程に接する場所 → 後ろの工程に接する場所 → 置ける一番前の場所、の順。
        /// 自動で置く処理 (盤の補正・もらった設備・手持ちの自動配置) が、置いたらすぐ動くようにするため。置けなければ false。
        /// </summary>
        public static bool FirstPlacementFor(LineState s, LineShape shape, LineKind kind, out LinePlacement at)
        {
            var board = s.Board;
            int idx = StageIndex(s.Layout, kind);
            if (idx >= 0)
            {
                int n = s.Layout.Stages.Count;
                bool hasPrev = idx > 0, hasNext = idx + 1 < n;
                var prev = hasPrev ? s.Layout.Stages[idx - 1].Kind : kind;
                var next = hasNext ? s.Layout.Stages[idx + 1].Kind : kind;
                var all = board.Placements(shape);
                // 優先順: 両側 → 前 → 後ろ (端の工程は片側だけなので、両側 = 隣の工程)
                for (int pass = 0; pass < 3; pass++)
                {
                    if (pass == 0 && !(hasPrev && hasNext)) continue;
                    if (pass == 1 && !hasPrev) continue;
                    if (pass == 2 && !hasNext) continue;
                    foreach (var pl in all)
                    {
                        bool ok = pass == 0 ? TouchesKind(board, shape, pl, prev) && TouchesKind(board, shape, pl, next)
                                : pass == 1 ? TouchesKind(board, shape, pl, prev)
                                : TouchesKind(board, shape, pl, next);
                        if (ok) { at = pl; return true; }
                    }
                }
            }
            return board.FirstPlacement(shape, out at);
        }

        private static bool TouchesKind(LineBoard board, LineShape shape, LinePlacement pl, LineKind kind)
        {
            foreach (var c in LineShapes.Cells(shape, pl.Rotation))
            {
                int x = pl.X + c.X, y = pl.Y + c.Y;
                for (int d = 0; d < 4; d++)
                {
                    int nx = x + (d == 0 ? 1 : d == 1 ? -1 : 0), ny = y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    var q = board.PieceAt(nx, ny);
                    if (q != null && q.Equipment.Kind == kind) return true;
                }
            }
            return false;
        }
    }
}

using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>新核の実績の分類 (一覧の見出し)。</summary>
    public enum LineAchievementGroup { Journey, Merge, Rare, Speed, Escape, Frontier, Board }

    /// <summary>新核の実績1つ。達成すると開拓データ (◈) がもらえる。</summary>
    public sealed class LineAchievementDef
    {
        public string Id;
        public string Name;
        public LineAchievementGroup Group;
        /// <summary>何をすれば達成か (一覧に出す1行)。</summary>
        public string Condition;
        /// <summary>もらえる開拓データ (1〜25。難しいほど多い)。</summary>
        public double Reward;
        /// <summary>脱出の瞬間に判定する実績 (残りの酸素など。LineEscape.Escape が見る)。false はいつでも判定 (<see cref="LineAchievements.Check"/>)。</summary>
        public bool OnEscape;
        /// <summary>達成したか (いまの状態で)。脱出の実績は、脱出する直前の状態で見る。</summary>
        public Func<LineState, bool> Done;
        /// <summary>途中の数 (「3 / 5」。無ければ null)。</summary>
        public Func<LineState, (double now, double goal)> Progress;
    }

    /// <summary>
    /// 新核の実績 (旧核の Achievements とは別。セーブの枠ごとに持つ)。達成すると開拓データ (◈1〜25。Issue #121 のモックの「実績 ◈1〜25」) がもらえる。
    /// 中身は Claude の案 (実績の Issue はまだ無いので PR の相談事項)。
    /// - いつでも判定する実績は、画面が <see cref="Check"/> を呼んで、達成した分の開拓データを足す
    /// - 脱出の仕方の実績 (余裕・ぎりぎり・稼ぎすぎ。「もう一度」は Issue #225 で無くした) は、脱出のとき (LineEscape.Escape) に判定して次の惑星の状態に足す
    /// 開拓ツリーが開く前 (初めての脱出・酸素切れの前) に達成した分も、開拓データとして貯まる。
    /// </summary>
    public static class LineAchievements
    {
        public static readonly IReadOnlyList<LineAchievementDef> All = new[]
        {
            // ---- 旅 ----
            Def("ach_escape1", "はじめての脱出", LineAchievementGroup.Journey, "船を完成させて脱出する", 2, s => s.Escapes >= 1, s => (s.Escapes, 1)),
            Def("ach_planet3", "4つ目の惑星", LineAchievementGroup.Journey, "惑星3 に着く", 3, s => s.Planet >= 3, s => (s.Planet, 3)),
            Def("ach_lap1", "ひと回り", LineAchievementGroup.Journey, "惑星4 に着く (4つの惑星を1周)", 5, s => s.Planet >= 4, s => (s.Planet, 4)),
            Def("ach_planet6", "遠い惑星", LineAchievementGroup.Journey, "惑星6 に着く", 8, s => s.Planet >= 6, s => (s.Planet, 6)),
            Def("ach_lap2", "ふた回り", LineAchievementGroup.Journey, "惑星8 に着く (2周)", 12, s => s.Planet >= 8, s => (s.Planet, 8)),
            Def("ach_planet12", "果ての開拓者", LineAchievementGroup.Journey, "惑星12 に着く (3周)", 25, s => s.Planet >= 12, s => (s.Planet, 12)),
            // ---- マージ ----
            // 説明文: 変更前「同じ Lv の設備を2台マージする」(#293。マージは同じ形・同じ種類の台どうしだけ)
            Def("ach_merge1", "はじめてのマージ", LineAchievementGroup.Merge, "同じ形・同じ種類の設備を2台マージする", 1, s => TotalMerges(s) >= 1, s => (TotalMerges(s), 1)),
            // Lv5〜10 は「全工程で」に厳しくした (変更前: 設備のどれか1台が届けばよかった。#293)。報酬 ◈2/5/10 は変えない。
            // マージで届くのは Lv5 まで (LineDefs.MergeMaxTier)。それより上は強化 (TryUpgrade) で、素材の台が要る
            Def("ach_tier5", "Lv5 の設備", LineAchievementGroup.Merge, "全工程で Lv5 の設備を作る", 2, s => StagesAtTier(s, 5) >= StageCount(s), s => (StagesAtTier(s, 5), StageCount(s))),
            Def("ach_tier8", "Lv8 の設備", LineAchievementGroup.Merge, "全工程で Lv8 の設備を作る", 5, s => StagesAtTier(s, 8) >= StageCount(s), s => (StagesAtTier(s, 8), StageCount(s))),
            Def("ach_tier10", "Lv10 の設備", LineAchievementGroup.Merge, "全工程で Lv10 の設備を作る", 10, s => StagesAtTier(s, 10) >= StageCount(s), s => (StagesAtTier(s, 10), StageCount(s))),
            Def("ach_merges200", "マージの職人", LineAchievementGroup.Merge, "通算 200回マージする", 5, s => TotalMerges(s) >= 200, s => (TotalMerges(s), 200)),
            // ---- レア ----
            Def("ach_rare", "はじめてのレア", LineAchievementGroup.Rare, "レア設備を手に入れる", 1, s => BestRarity(s) >= 1, null),
            Def("ach_epic", "エピックの輝き", LineAchievementGroup.Rare, "エピックの設備を手に入れる", 3, s => BestRarity(s) >= 2, null),
            Def("ach_legend", "伝説の設備", LineAchievementGroup.Rare, "伝説の設備を手に入れる", 8, s => BestRarity(s) >= 3, null),
            // 総数は LineCodex.Total (4種×3＝12。変更前 15。#286・#293)。達成済みは Achievements に残るので取り消さない
            Def("ach_codex", "図鑑の完成", LineAchievementGroup.Rare, "レア設備の図鑑を全部うめる", 15, s => LineCodex.Count(s) >= LineCodex.Total, s => (LineCodex.Count(s), LineCodex.Total)),
            // ---- 速さ ----
            Def("ach_fullline", "フルライン", LineAchievementGroup.Speed, "全工程が材料待ちなしで回る (フルライン)", 1, s => s.FullCount >= 1, null),
            Def("ach_rank_light", "光速の工場", LineAchievementGroup.Speed, "1つの惑星で速さの段位「光速」に届く", 3, s => s.RankBest >= RankIndex("光速"), null),
            Def("ach_rank_warp3", "ワープ III", LineAchievementGroup.Speed, "1つの惑星で速さの段位「ワープ III」に届く", 10, s => s.RankBest >= RankIndex("ワープ III"), null),
            // ---- 盤面 (Issue #293 の続き。◈は難しいほど多い: つながった 2 < 隣接の達人 6 < ぴったり 8 < 形コンプ 12。数と条件は Claude の提案) ----
            // 開始直後から4工程はつながっているので、「全工程が稼働」だけでは何もしなくても取れてしまう。各工程の台数を増やしても切れないことを条件にした
            Def("ach_connected", "つながった", LineAchievementGroup.Board, $"全工程で {ConnectedPerStage}台ずつ稼働させ、つながっていない台を無くす", 2, s => Connected(s), s => (Math.Min(MinActive(s), ConnectedPerStage), ConnectedPerStage)),
            Def("ach_adjacent", "隣接の達人", LineAchievementGroup.Board, $"隣接ボーナス +{LineDefs.AdjacencyBonusMax * 100:0}% の設備を {AdjacentMasters}台 同時に持つ", 6, s => MaxBonusCount(s) >= AdjacentMasters, s => (MaxBonusCount(s), AdjacentMasters)),
            Def("ach_fill", "ぴったり", LineAchievementGroup.Board, "盤の空きマスを全部設備で埋める", 8, s => BoardFilled(s), s => { var (f, t) = BoardCells(s); return (f, t); }),
            Def("ach_shapes", "形コンプ", LineAchievementGroup.Board, "すべての形 (" + LineShapes.All.Length + "種類) の設備を盤に置く", 12, s => ShapesOnBoard(s) >= LineShapes.All.Length, s => (ShapesOnBoard(s), LineShapes.All.Length)),
            // ---- 脱出の仕方 (脱出のときに判定) ----
            Def("ach_spare", "余裕の脱出", LineAchievementGroup.Escape, "酸素を 5:00 以上残して脱出する", 3, s => s.OxygenLeft >= 300 - 1e-9, null, true),
            // 完成したときの酸素で見る (Issue #185: 完成のあとも酸素が減るので、完成してから待つだけでは取れない。変更前は脱出のときの残り酸素)。
            // 記録が無いとき (古いセーブ・確かめ用) は脱出のときの残りで見る
            Def("ach_close", "ぎりぎりの脱出", LineAchievementGroup.Escape, "酸素の残り 0:10 以下で船を完成させて脱出する", 3, s => (s.CompleteOxygen >= 0 ? s.CompleteOxygen : s.OxygenLeft) <= 10 + 1e-9, null, true),
            Def("ach_over4", "稼ぎすぎ", LineAchievementGroup.Escape, "船の目標の4倍を稼いでから脱出する", 5, s => s.Earned >= 4 * s.ShipNeed - 1e-9, null, true),
            // ---- 開拓 ----
            Def("ach_protocol5", "プロトコル収集", LineAchievementGroup.Frontier, "着陸プロトコルを5種類持つ", 3, s => s.Protocols.Count >= 5, s => (s.Protocols.Count, 5)),
            Def("ach_frontier20", "開拓の一歩", LineAchievementGroup.Frontier, "開拓ツリーを合わせて 20段買う", 3, s => LineFrontier.LevelsBought(s) >= 20, s => (LineFrontier.LevelsBought(s), 20)),
            Def("ach_frontier100", "大開拓", LineAchievementGroup.Frontier, "開拓ツリーを合わせて 100段買う", 10, s => LineFrontier.LevelsBought(s) >= 100, s => (LineFrontier.LevelsBought(s), 100)),
        };

        private static LineAchievementDef Def(string id, string name, LineAchievementGroup g, string cond, double reward,
                                              Func<LineState, bool> done, Func<LineState, (double, double)> progress, bool onEscape = false)
            => new LineAchievementDef { Id = id, Name = name, Group = g, Condition = cond, Reward = reward, Done = done, Progress = progress, OnEscape = onEscape };

        public static LineAchievementDef Find(string id)
        {
            foreach (var a in All) if (a.Id == id) return a;
            return null;
        }

        public static string GroupName(LineAchievementGroup g) => g switch
        {
            LineAchievementGroup.Journey => "旅",
            LineAchievementGroup.Merge => "マージ",
            LineAchievementGroup.Rare => "レア",
            LineAchievementGroup.Speed => "速さ",
            LineAchievementGroup.Escape => "脱出の仕方",
            LineAchievementGroup.Board => "盤面",
            _ => "開拓",
        };

        public static bool Has(LineState s, string id) => s != null && id != null && s.Achievements.Contains(id);

        /// <summary>達成した数と全部の数。</summary>
        public static (int done, int total) Count(LineState s)
        {
            int d = 0;
            foreach (var a in All) if (Has(s, a.Id)) d++;
            return (d, All.Count);
        }

        /// <summary>達成した実績でもらった開拓データの合計。</summary>
        public static double Earned(LineState s)
        {
            double t = 0;
            foreach (var a in All) if (Has(s, a.Id)) t += a.Reward;
            return t;
        }

        /// <summary>
        /// いつでも判定する実績を見て、新しく達成した分を記録し、開拓データを足す。新しく達成した実績を返す (無ければ空)。
        /// 画面が数フレームごと (買い物・マージ・脱出のあとなど) に呼ぶ。
        /// </summary>
        public static List<LineAchievementDef> Check(LineState s)
        {
            var got = new List<LineAchievementDef>();
            if (s == null) return got;
            foreach (var a in All)
            {
                if (a.OnEscape || Has(s, a.Id) || !a.Done(s)) continue;
                Grant(s, a);
                got.Add(a);
            }
            return got;
        }

        /// <summary>脱出する直前の状態 s で、脱出の仕方の実績のうち新しく達成したもの (記録はしない。LineEscape.Escape が次の状態に足す)。</summary>
        public static List<LineAchievementDef> EscapeUnlocks(LineState s)
        {
            var got = new List<LineAchievementDef>();
            if (s == null) return got;
            foreach (var a in All)
                if (a.OnEscape && !Has(s, a.Id) && a.Done(s)) got.Add(a);
            return got;
        }

        /// <summary>実績を達成にして開拓データを足す (もらった合計の記録にも足す)。</summary>
        public static void Grant(LineState s, LineAchievementDef a)
        {
            if (s == null || a == null || !s.Achievements.Add(a.Id)) return;
            s.Frontier += a.Reward;
            s.FrontierEarned += a.Reward;
        }

        // ---- 判定に使う数 ----

        /// <summary>通算のマージ回数 (前の惑星まで + この惑星)。強化 (Lv6 以上の TryUpgrade) も 1 回に数える (現行のまま。2026-12-18 ユーザー決定。#293)。</summary>
        public static int TotalMerges(LineState s) => s == null ? 0 : s.PastMerges + s.Merges;

        /// <summary>いま持っている設備と、この惑星で作った中で一番高い段位。</summary>
        public static int TopTier(LineState s)
        {
            if (s == null) return 0;
            int t = s.BestTier;
            foreach (var kv in s.Units)
                foreach (int u in kv.Value) t = Math.Max(t, LineUnit.Tier(u));
            return t;
        }

        /// <summary>図鑑と持っている設備の中で、一番高いレア度 (0 ならレアなし)。</summary>
        public static int BestRarity(LineState s)
        {
            if (s == null) return 0;
            int r = 0;
            foreach (var kv in s.Units)
                foreach (int u in kv.Value) r = Math.Max(r, LineUnit.Rarity(u));
            foreach (var key in s.Codex)
            {
                int i = key.LastIndexOf(':');
                if (i >= 0 && int.TryParse(key.Substring(i + 1), out int x)) r = Math.Max(r, x);
            }
            return r;
        }

        // ---- 盤面・段位の判定に使う数 (Issue #293) ----

        /// <summary>つながった: 工程ごとに稼働させる台数。</summary>
        public const int ConnectedPerStage = 3;

        /// <summary>隣接の達人: 隣接ボーナスが頭打ち (+30%) の設備の台数。</summary>
        public const int AdjacentMasters = 5;

        /// <summary>隣接ボーナスが頭打ちになる、接している台数 (10% × 3 = 30%)。</summary>
        private static int NeighborsForMax => (int)Math.Round(LineDefs.AdjacencyBonusMax / LineDefs.AdjacencyBonusPerNeighbor);

        private static int StageCount(LineState s) => s?.Layout == null ? 0 : s.Layout.Stages.Count;

        /// <summary>段位 tier 以上の設備を持っている工程の数 (工程ごとの一番高い段位で見る。BestTier は工程を分けないので使わない)。</summary>
        public static int StagesAtTier(LineState s, int tier)
        {
            if (s?.Layout == null) return 0;
            int n = 0;
            foreach (var def in s.Layout.Stages)
            {
                if (!s.Units.TryGetValue(def.Id, out var units)) continue;
                foreach (int u in units)
                    if (LineUnit.Tier(u) >= tier) { n++; break; }
            }
            return n;
        }

        /// <summary>盤を Units に合わせてから盤を返す (Check は画面が呼ぶので、そのとき盤が古いと見間違える)。</summary>
        private static LineBoard SyncedBoard(LineState s)
        {
            LineAdjacency.Of(s);
            return s.Board;
        }

        /// <summary>工程ごとに稼働している台数の一番少ない値。</summary>
        public static int MinActive(LineState s)
        {
            if (s?.Layout == null) return 0;
            LineAdjacency.Of(s);
            int min = int.MaxValue;
            foreach (var def in s.Layout.Stages) min = Math.Min(min, LineAdjacency.ActiveCount(s, def.Id));
            return min == int.MaxValue ? 0 : min;
        }

        /// <summary>全工程が <see cref="ConnectedPerStage"/> 台以上稼働し、つながっていない台が1台も無いか。</summary>
        public static bool Connected(LineState s)
        {
            if (MinActive(s) < ConnectedPerStage) return false;
            foreach (var def in s.Layout.Stages)
                if (LineAdjacency.InactiveCount(s, def.Id) > 0) return false;
            return true;
        }

        /// <summary>稼働していて、隣接ボーナスが頭打ち (+30%) の設備の台数。</summary>
        public static int MaxBonusCount(LineState s)
        {
            if (s == null) return 0;
            var board = SyncedBoard(s);
            int n = 0;
            foreach (var p in board.Pieces)
                if (LineAdjacency.IsActive(s, p) && LineAdjacency.NeighborCount(s, p.Id) >= NeighborsForMax) n++;
            return n;
        }

        /// <summary>盤の (設備が載っているマス, 使える (空き + 設備の) マス)。使えないマス (ゴミ・ブラックホール・一点集中の外周) は数えない。</summary>
        public static (int filled, int total) BoardCells(LineState s)
        {
            if (s == null) return (0, 0);
            var board = SyncedBoard(s);
            int filled = 0, empty = 0;
            for (int y = 0; y < board.Rows; y++)
                for (int x = 0; x < board.Cols; x++)
                {
                    var k = board.KindAt(x, y);
                    if (k == LineCellKind.Facility) filled++;
                    else if (k == LineCellKind.Empty) empty++;
                }
            return (filled, filled + empty);
        }

        /// <summary>盤に空きマスが無く、設備が1台以上載っているか (使えないマスは問わない。イベントで一時的に塞がっても、空きが無ければ達成)。</summary>
        public static bool BoardFilled(LineState s)
        {
            var (filled, total) = BoardCells(s);
            return filled > 0 && filled == total;
        }

        /// <summary>盤に置いてある設備の形の種類の数 (手持ちは数えない)。</summary>
        public static int ShapesOnBoard(LineState s)
        {
            if (s == null) return 0;
            var seen = new HashSet<LineShape>();
            foreach (var p in SyncedBoard(s).Pieces) seen.Add(p.Equipment.Shape);
            return seen.Count;
        }

        private static int RankIndex(string name)
        {
            for (int i = 0; i < LineRank.Ranks.Count; i++) if (LineRank.Ranks[i].Name == name) return i;
            return LineRank.Ranks.Count;
        }
    }
}

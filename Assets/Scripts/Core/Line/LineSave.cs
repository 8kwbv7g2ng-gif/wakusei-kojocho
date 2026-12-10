using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    [Serializable]
    public sealed class LineStageEntry
    {
        public string stage;
        public int[] tiers = Array.Empty<int>();
        public int bought;
    }

    [Serializable]
    public sealed class LineAmountEntry
    {
        public string id;
        public double amount;
    }

    [Serializable]
    public sealed class LineTreeEntry
    {
        public string id;
        public int level;
    }

    /// <summary>
    /// 新核のセーブ (JsonUtility で書く形)。旧核のセーブ (SaveData・save_slotN.json) とは別のファイル (core2_slot1.json) に書くので、
    /// 古いビルドがこのファイルを読むことはない。版は旧核と別に数える。
    /// </summary>
    [Serializable]
    public sealed class LineSaveData
    {
        public int version = LineSave.CurrentVersion;
        public int planet;
        public double credits;
        public double shipped;
        public double earned;
        public double playSeconds;
        public int merges;
        public List<LineStageEntry> stages = new List<LineStageEntry>();
        public List<LineAmountEntry> buffer = new List<LineAmountEntry>();
        public List<LineTreeEntry> tree = new List<LineTreeEntry>();
    }

    public static class LineSave
    {
        public const int CurrentVersion = 1;
        /// <summary>1工程に読み込む台数・段位の上限 (壊れたファイルで巨大な値を読まないため)。</summary>
        public const int MaxUnitsPerStage = 32;
        public const int MaxTier = 32;

        public static LineSaveData ToData(LineState s)
        {
            var d = new LineSaveData
            {
                planet = s.Planet, credits = s.Credits, shipped = s.Shipped, earned = s.Earned,
                playSeconds = s.PlaySeconds, merges = s.Merges
            };
            foreach (var def in LineDefs.Stages)
            {
                var units = s.Units.TryGetValue(def.Id, out var u) ? u : new List<int>();
                d.stages.Add(new LineStageEntry
                {
                    stage = def.Id.ToString(), tiers = units.ToArray(),
                    bought = s.Bought.TryGetValue(def.Id, out var b) ? b : 0
                });
            }
            foreach (var r in LineDefs.BufferItems) d.buffer.Add(new LineAmountEntry { id = r.ToString(), amount = s.Stock(r) });
            foreach (var kv in s.Tree) if (kv.Value > 0) d.tree.Add(new LineTreeEntry { id = kv.Key, level = kv.Value });
            return d;
        }

        /// <summary>
        /// 読み込んだデータから状態を作る。知らない工程・物・ノードは読み捨て、数は有限で 0 以上に、段位・台数は上限で切る。
        /// d が null なら null。
        /// </summary>
        public static LineState FromData(LineSaveData d)
        {
            if (d == null) return null;
            var s = new LineState
            {
                Planet = Math.Max(0, d.planet),
                Credits = Finite(d.credits), Shipped = Finite(d.shipped), Earned = Finite(d.earned),
                PlaySeconds = Finite(d.playSeconds), Merges = Math.Max(0, d.merges)
            };
            s.EnsureShape();
            if (d.stages != null)
                foreach (var e in d.stages)
                {
                    if (e == null || !Enum.TryParse<LineStageId>(e.stage, out var id) || !Enum.IsDefined(typeof(LineStageId), id)) continue;
                    var list = s.Units[id];
                    list.Clear();
                    if (e.tiers != null)
                        foreach (int t in e.tiers)
                            if (t >= 1 && list.Count < MaxUnitsPerStage) list.Add(Math.Min(t, MaxTier));
                    list.Sort((a, b) => b.CompareTo(a));
                    s.Bought[id] = Math.Max(0, e.bought);
                }
            if (d.buffer != null)
                foreach (var e in d.buffer)
                    if (e != null && Enum.TryParse<ResourceId>(e.id, out var r) && s.Buffer.ContainsKey(r))
                        s.Buffer[r] = Finite(e.amount);
            if (d.tree != null)
                foreach (var e in d.tree)
                {
                    var n = e == null ? null : LineTree.Find(e.id);
                    if (n != null && e.level > 0) s.Tree[n.Id] = Math.Min(e.level, n.MaxLevel);
                }
            return s;
        }

        private static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) || v < 0 ? 0 : v;
    }

    /// <summary>確かめ用の途中の状態 (URL に core2demo=1。プローブの撮影に使う。保存はしない)。</summary>
    public static class LineDemo
    {
        public static LineState MidGame()
        {
            var s = LineState.NewGame();
            s.Units[LineStageId.Mine] = new List<int> { 1, 1 };
            s.Units[LineStageId.Smelt] = new List<int> { 2, 1 };
            s.Units[LineStageId.Plate] = new List<int> { 2, 1, 1 };
            s.Units[LineStageId.Pipe] = new List<int> { 2 };
            s.Units[LineStageId.Assemble] = new List<int> { 1, 1 };
            s.Units[LineStageId.Ship] = new List<int> { 2 };
            s.Bought[LineStageId.Mine] = 1; s.Bought[LineStageId.Smelt] = 2; s.Bought[LineStageId.Plate] = 3;
            s.Bought[LineStageId.Pipe] = 1; s.Bought[LineStageId.Assemble] = 1; s.Bought[LineStageId.Ship] = 1;
            s.Credits = 420;
            s.Shipped = 96;
            s.Tree[LineTree.SpeedSmelt] = 1;
            for (int i = 0; i < 240; i++) LineSim.Tick(s, 0.5);
            return s;
        }
    }
}

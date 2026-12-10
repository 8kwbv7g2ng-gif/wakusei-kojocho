using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>工程1つの実行時の様子 (Tick が更新する。セーブしない)。表示とボトルネックの判定に使う。</summary>
    public sealed class LineStageStatus
    {
        /// <summary>実際に回った速さ (サイクル/秒、平滑化)。</summary>
        public double Flow;
        /// <summary>材料が足りずに待っていた割合 0..1 (平滑化)。</summary>
        public double Starved;
        /// <summary>置き場が満杯で止まっていた割合 0..1 (平滑化)。</summary>
        public double Blocked;
    }

    /// <summary>
    /// 新核 (縦切り) のゲーム全体の状態。UnityEngine に依存しない。保存は LineSave (旧核のセーブとは別のファイル)。
    /// </summary>
    public sealed class LineState
    {
        /// <summary>惑星番号 (縦切りは 0 だけ)。1工程の台数の上限が惑星ごとに増える。</summary>
        public int Planet;
        /// <summary>工程ごとの設備 (段位のリスト。段位1が買ったまま、マージで1つ上がる)。</summary>
        public Dictionary<LineStageId, List<int>> Units = new Dictionary<LineStageId, List<int>>();
        /// <summary>工程ごとに買った台数 (値段の伸びに使う。マージで減らない)。</summary>
        public Dictionary<LineStageId, int> Bought = new Dictionary<LineStageId, int>();
        /// <summary>工程の間の置き場 (物 → 個数)。</summary>
        public Dictionary<ResourceId, double> Buffer = new Dictionary<ResourceId, double>();
        public double Credits;
        /// <summary>出荷した燃料タンクの数 (船の完成度の分子)。</summary>
        public double Shipped;
        /// <summary>出荷で得たクレジットの合計。</summary>
        public double Earned;
        /// <summary>スキルツリー (ノードの Id → 段)。</summary>
        public Dictionary<string, int> Tree = new Dictionary<string, int>();
        /// <summary>遊んだ秒数 (Tick で進めた秒数)。</summary>
        public double PlaySeconds;
        /// <summary>マージした回数 (表示と確かめ用)。</summary>
        public int Merges;

        [NonSerialized] public Dictionary<LineStageId, LineStageStatus> Status = new Dictionary<LineStageId, LineStageStatus>();

        /// <summary>新しいゲーム: 各工程に段位1の設備を1台ずつ (無料)。所持金 0。</summary>
        public static LineState NewGame(int planet = 0)
        {
            var s = new LineState { Planet = Math.Max(0, planet) };
            s.EnsureShape();
            foreach (var def in LineDefs.Stages) s.Units[def.Id].Add(1);
            return s;
        }

        /// <summary>辞書に全工程・全置き場の入れ物があるようにする (読み込み直後にも呼ぶ)。</summary>
        public void EnsureShape()
        {
            foreach (var def in LineDefs.Stages)
            {
                if (!Units.ContainsKey(def.Id)) Units[def.Id] = new List<int>();
                if (!Bought.ContainsKey(def.Id)) Bought[def.Id] = 0;
                if (!Status.ContainsKey(def.Id)) Status[def.Id] = new LineStageStatus();
            }
            foreach (var r in LineDefs.BufferItems)
                if (!Buffer.ContainsKey(r)) Buffer[r] = 0;
        }

        public double Stock(ResourceId r) => Buffer.TryGetValue(r, out var v) ? v : 0;
        public int TreeLevel(string id) => Tree.TryGetValue(id, out var v) ? v : 0;

        /// <summary>船の完成度 0..1。</summary>
        public double Completion => Math.Min(1.0, Shipped / LineDefs.ShipRequirement);
        public bool ShipComplete => Shipped >= LineDefs.ShipRequirement - 1e-9;

        public LineState Clone()
        {
            var c = new LineState
            {
                Planet = Planet, Credits = Credits, Shipped = Shipped, Earned = Earned,
                PlaySeconds = PlaySeconds, Merges = Merges
            };
            foreach (var kv in Units) c.Units[kv.Key] = new List<int>(kv.Value);
            foreach (var kv in Bought) c.Bought[kv.Key] = kv.Value;
            foreach (var kv in Buffer) c.Buffer[kv.Key] = kv.Value;
            foreach (var kv in Tree) c.Tree[kv.Key] = kv.Value;
            foreach (var kv in Status)
                c.Status[kv.Key] = new LineStageStatus { Flow = kv.Value.Flow, Starved = kv.Value.Starved, Blocked = kv.Value.Blocked };
            c.EnsureShape();
            return c;
        }
    }
}

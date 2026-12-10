using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>スキルツリーの路線 (画面で色分けする単位)。</summary>
    public enum LineTreeGroup { Speed, Logistics, Workshop }

    /// <summary>新核のスキルツリーのノード1つ (何段まで上げられるか・段ごとの値段・前提)。</summary>
    public sealed class LineTreeNode
    {
        public string Id;
        public string Name;
        public LineTreeGroup Group;
        public int MaxLevel = 1;
        /// <summary>段ごとの値段 (Cr)。Costs[0] が1段目。</summary>
        public double[] Costs;
        /// <summary>前提 (ノードの Id, 要る段)。全部満たすと買える。</summary>
        public (string id, int level)[] Requires = Array.Empty<(string, int)>();
        /// <summary>画面の並び (列・行)。仮の画面と、デザイン用の一覧に使う。</summary>
        public int Col, Row;
        /// <summary>段 lv から lv+1 に上げたときの効き目の説明。</summary>
        public Func<int, string> EffectText;
    }

    public enum LineTreeNodeState { Locked, Available, Maxed }

    /// <summary>
    /// 新核のスキルツリー (縦切りで効くノード)。クレジットで買い、惑星ごと (脱出で空になる想定。縦切りに脱出は無い)。
    /// 旧核のスキルツリー (UpgradeTree) とは別。効き目は LineSim と LineShop が参照する。
    /// 値を変えたら Tools/line_sim.py も合わせる。
    /// </summary>
    public static class LineTree
    {
        public const double SpeedPerLevel = 0.25;     // 工程の増速: 1段ごとに +25%
        public const double BufferPerLevel = 30;      // 置き場の拡張: 1段ごとに +30個
        public const double DiscountPerLevel = 0.10;  // 調達の交渉: 1段ごとに設備の値段 −10%
        public const double SalePerLevel = 0.20;      // 出荷の値上げ: 1段ごとに売値 +20%
        public const double MergeTechBonus = 0.25;    // 合成の技術: マージの倍率 +0.25 (2.5 → 2.75)
        public const int ExtraSlots = 1;              // 増設: 1工程の台数の上限 +1

        public const string SpeedMine = "speed_mine";
        public const string SpeedSmelt = "speed_smelt";
        public const string SpeedProcess = "speed_process";
        public const string SpeedAssemble = "speed_assemble";
        public const string SpeedShip = "speed_ship";
        public const string BufferNode = "buffer";
        public const string DiscountNode = "discount";
        public const string SaleNode = "sale";
        public const string MergeTechNode = "merge_tech";
        public const string ExtraSlotNode = "extra_slot";

        private static readonly double[] SpeedCosts = { 200, 700, 2000 };

        public static readonly IReadOnlyList<LineTreeNode> Nodes = Build();

        private static IReadOnlyList<LineTreeNode> Build()
        {
            var list = new List<LineTreeNode>
            {
                Speed(SpeedMine, "採掘の増速", 0),
                Speed(SpeedSmelt, "精錬の増速", 1),
                Speed(SpeedProcess, "加工の増速", 2, "鉄板とパイプの工程"),
                Speed(SpeedAssemble, "組立の増速", 3),
                Speed(SpeedShip, "出荷の増速", 4),
                new LineTreeNode
                {
                    Id = BufferNode, Name = "置き場の拡張", Group = LineTreeGroup.Logistics, MaxLevel = 2,
                    Costs = new[] { 300.0, 1200.0 }, Col = 5, Row = 0,
                    EffectText = lv => $"工程の間の置き場 {LineDefs.BufferCap + BufferPerLevel * lv:0}個 → {LineDefs.BufferCap + BufferPerLevel * (lv + 1):0}個"
                },
                new LineTreeNode
                {
                    Id = SaleNode, Name = "出荷の値上げ", Group = LineTreeGroup.Logistics, MaxLevel = 2,
                    Costs = new[] { 500.0, 2000.0 }, Col = 5, Row = 1,
                    EffectText = lv => $"燃料タンクの売値 +{SalePerLevel * lv * 100:0}% → +{SalePerLevel * (lv + 1) * 100:0}%"
                },
                new LineTreeNode
                {
                    Id = DiscountNode, Name = "調達の交渉", Group = LineTreeGroup.Workshop, MaxLevel = 2,
                    Costs = new[] { 400.0, 1600.0 }, Col = 6, Row = 0,
                    EffectText = lv => $"設備の値段 −{DiscountPerLevel * lv * 100:0}% → −{DiscountPerLevel * (lv + 1) * 100:0}%"
                },
                new LineTreeNode
                {
                    Id = MergeTechNode, Name = "合成の技術", Group = LineTreeGroup.Workshop, MaxLevel = 1,
                    Costs = new[] { 3000.0 }, Col = 6, Row = 1, Requires = new[] { (DiscountNode, 1) },
                    EffectText = lv => $"マージで1段上がるごとの速さ x{LineDefs.MergeMultiplier:0.##} → x{LineDefs.MergeMultiplier + MergeTechBonus:0.##}"
                },
                new LineTreeNode
                {
                    Id = ExtraSlotNode, Name = "増設", Group = LineTreeGroup.Workshop, MaxLevel = 1,
                    Costs = new[] { 6000.0 }, Col = 6, Row = 2, Requires = new[] { (MergeTechNode, 1) },
                    EffectText = lv => $"1工程に置ける台数 +{ExtraSlots} (マージで届く段位も +{ExtraSlots})"
                },
            };
            return list;
        }

        private static LineTreeNode Speed(string id, string name, int col, string what = null)
            => new LineTreeNode
            {
                Id = id, Name = name, Group = LineTreeGroup.Speed, MaxLevel = SpeedCosts.Length,
                Costs = SpeedCosts, Col = col, Row = 0,
                EffectText = lv => $"{what ?? name.Replace("の増速", "の工程")}の速さ +{SpeedPerLevel * lv * 100:0}% → +{SpeedPerLevel * (lv + 1) * 100:0}%"
            };

        public static LineTreeNode Find(string id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }

        public static int Level(LineState s, string id) => s == null ? 0 : Math.Max(0, s.TreeLevel(id));

        public static bool PrerequisitesMet(LineState s, LineTreeNode n)
        {
            foreach (var (id, level) in n.Requires)
                if (Level(s, id) < level) return false;
            return true;
        }

        public static LineTreeNodeState StateOf(LineState s, LineTreeNode n)
        {
            if (Level(s, n.Id) >= n.MaxLevel) return LineTreeNodeState.Maxed;
            return PrerequisitesMet(s, n) ? LineTreeNodeState.Available : LineTreeNodeState.Locked;
        }

        /// <summary>次の段の値段。上げきっていれば -1。</summary>
        public static double NextCost(LineState s, LineTreeNode n)
        {
            int lv = Level(s, n.Id);
            return lv >= n.MaxLevel ? -1 : n.Costs[Math.Min(lv, n.Costs.Length - 1)];
        }

        public static bool CanBuy(LineState s, string id)
        {
            var n = Find(id);
            if (s == null || n == null || StateOf(s, n) != LineTreeNodeState.Available) return false;
            return s.Credits >= NextCost(s, n) - 1e-9;
        }

        public static bool TryBuy(LineState s, string id)
        {
            if (!CanBuy(s, id)) return false;
            var n = Find(id);
            s.Credits -= NextCost(s, n);
            s.Tree[id] = Level(s, id) + 1;
            return true;
        }

        public static string MissingRequirementsText(LineState s, LineTreeNode n)
        {
            var parts = new List<string>();
            foreach (var (id, level) in n.Requires)
                if (Level(s, id) < level)
                {
                    var p = Find(id);
                    parts.Add(p == null ? id : (p.MaxLevel > 1 ? $"{p.Name} {level}段" : p.Name));
                }
            return parts.Count == 0 ? "" : "前提: " + string.Join("・", parts);
        }

        // ---- 効き目 (LineSim・LineShop が使う) ----

        public static string SpeedNodeOf(LineStageId stage) => stage switch
        {
            LineStageId.Mine => SpeedMine,
            LineStageId.Smelt => SpeedSmelt,
            LineStageId.Plate => SpeedProcess,
            LineStageId.Pipe => SpeedProcess,
            LineStageId.Assemble => SpeedAssemble,
            _ => SpeedShip
        };

        public static double StageSpeedMultiplier(LineState s, LineStageId stage)
            => 1.0 + SpeedPerLevel * Level(s, SpeedNodeOf(stage));

        public static double BufferCap(LineState s) => LineDefs.BufferCap + BufferPerLevel * Level(s, BufferNode);
        public static double PriceMultiplier(LineState s) => Math.Max(0.1, 1.0 - DiscountPerLevel * Level(s, DiscountNode));
        public static double SaleMultiplier(LineState s) => 1.0 + SalePerLevel * Level(s, SaleNode);
        public static double MergeMultiplier(LineState s) => LineDefs.MergeMultiplier + (Level(s, MergeTechNode) > 0 ? MergeTechBonus : 0);
        public static int SlotBonus(LineState s) => Level(s, ExtraSlotNode) > 0 ? ExtraSlots : 0;

        public static string GroupName(LineTreeGroup g) => g switch
        {
            LineTreeGroup.Speed => "工程の増速",
            LineTreeGroup.Logistics => "物流と出荷",
            _ => "工房"
        };
    }
}

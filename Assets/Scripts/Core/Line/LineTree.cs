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
    /// 新核のスキルツリー。スキルショップのスキルのカードでクレジットを払って上げる (Issue #84。いつでも上げられる強化は無くした)。脱出で次の惑星へ持っていく。
    /// 工程の増速のノードは惑星の工場の表 (LineLayout.SpeedGroups) から作り、ほかのノードはどの工場でも同じ。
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
        public const int ExtraSlots = 1;              // 増設: 盤の行か列 +1 (Issue #291。変更前: 1工程の台数の上限 +1)

        public const string SpeedMine = "speed_mine";
        public const string SpeedSmelt = "speed_smelt";
        public const string SpeedProcess = "speed_process";
        public const string SpeedAssemble = "speed_assemble";
        public const string BufferNode = "buffer";
        public const string DiscountNode = "discount";
        public const string SaleNode = "sale";
        public const string MergeTechNode = "merge_tech";
        public const string ExtraSlotNode = "extra_slot";

        private static readonly double[] SpeedCosts = { 200, 700, 2000 };

        /// <summary>
        /// 工場の表からノードを並べる (LineLayout.TreeNodes が1回だけ呼ぶ)。工程の増速は表の SpeedGroups の数だけ左の列から、
        /// その右に「物流と出荷」「工房」の列。
        /// </summary>
        internal static IReadOnlyList<LineTreeNode> BuildNodes(LineLayout layout)
        {
            var list = new List<LineTreeNode>();
            for (int i = 0; i < layout.SpeedGroups.Count; i++)
            {
                var g = layout.SpeedGroups[i];
                list.Add(new LineTreeNode
                {
                    Id = g.NodeId, Name = g.Name, Group = LineTreeGroup.Speed, MaxLevel = SpeedCosts.Length,
                    Costs = SpeedCosts, Col = i, Row = 0,
                    EffectText = lv => $"{g.What}の速さ +{SpeedPerLevel * lv * 100:0}% → +{SpeedPerLevel * (lv + 1) * 100:0}%"
                });
            }
            int c = layout.SpeedGroups.Count;
            string product = layout.ItemName(layout.Product);
            list.Add(new LineTreeNode
            {
                Id = BufferNode, Name = "置き場の拡張", Group = LineTreeGroup.Logistics, MaxLevel = 2,
                Costs = new[] { 300.0, 1200.0 }, Col = c, Row = 0,
                EffectText = lv => $"工程の間の置き場 {LineDefs.BufferCap + BufferPerLevel * lv:0}個 → {LineDefs.BufferCap + BufferPerLevel * (lv + 1):0}個"
            });
            list.Add(new LineTreeNode
            {
                Id = SaleNode, Name = "出荷の値上げ", Group = LineTreeGroup.Logistics, MaxLevel = 2,
                Costs = new[] { 500.0, 2000.0 }, Col = c, Row = 1,
                EffectText = lv => $"{product}の売値 +{SalePerLevel * lv * 100:0}% → +{SalePerLevel * (lv + 1) * 100:0}%"
            });
            list.Add(new LineTreeNode
            {
                Id = DiscountNode, Name = "調達の交渉", Group = LineTreeGroup.Workshop, MaxLevel = 2,
                Costs = new[] { 400.0, 1600.0 }, Col = c + 1, Row = 0,
                EffectText = lv => $"設備の値段 −{DiscountPerLevel * lv * 100:0}% → −{DiscountPerLevel * (lv + 1) * 100:0}%"
            });
            list.Add(new LineTreeNode
            {
                Id = MergeTechNode, Name = "合成の技術", Group = LineTreeGroup.Workshop, MaxLevel = 1,
                Costs = new[] { 3000.0 }, Col = c + 1, Row = 1, Requires = new[] { (DiscountNode, 1) },
                EffectText = lv => $"マージで1段上がるごとの速さ (Lv5 まで) x{LineDefs.MergeMultiplier:0.##} → x{LineDefs.MergeMultiplier + MergeTechBonus:0.##}"
            });
            list.Add(new LineTreeNode
            {
                Id = ExtraSlotNode, Name = "増設", Group = LineTreeGroup.Workshop, MaxLevel = 1,
                Costs = new[] { 6000.0 }, Col = c + 1, Row = 2, Requires = new[] { (MergeTechNode, 1) },
                EffectText = lv => $"盤の行か列を +{ExtraSlots} (6×7 → 7×7)" // (変更前: 1工程に置ける台数 +1 とマージで届く段位 +1。台数の上限は無い)
            });
            return list;
        }

        /// <summary>この状態の工場のノード一覧。</summary>
        public static IReadOnlyList<LineTreeNode> Nodes(LineState s) => s.Layout.TreeNodes;

        /// <summary>工場の表 layout のノードを Id で引く。無ければ null。</summary>
        public static LineTreeNode Find(LineLayout layout, string id)
        {
            if (layout == null || id == null) return null;
            foreach (var n in layout.TreeNodes) if (n.Id == id) return n;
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
            var n = s == null ? null : Find(s.Layout, id);
            if (s == null || n == null || StateOf(s, n) != LineTreeNodeState.Available) return false;
            return s.Credits >= NextCost(s, n) - 1e-9;
        }

        public static bool TryBuy(LineState s, string id)
        {
            if (!CanBuy(s, id)) return false;
            var n = Find(s.Layout, id);
            s.Credits -= NextCost(s, n);
            s.Tree[id] = Level(s, id) + 1;
            LineBoardOps.SyncSize(s); // 「増設」は盤を広げる (Issue #291)
            return true;
        }

        public static string MissingRequirementsText(LineState s, LineTreeNode n)
        {
            var parts = new List<string>();
            foreach (var (id, level) in n.Requires)
                if (Level(s, id) < level)
                {
                    var p = Find(s.Layout, id);
                    parts.Add(p == null ? id : (p.MaxLevel > 1 ? $"{p.Name} {level}段" : p.Name));
                }
            return parts.Count == 0 ? "" : "前提: " + string.Join("・", parts);
        }

        // ---- 効き目 (LineSim・LineShop が使う) ----

        /// <summary>この工程を速くするスキルの Id (工場の表に書いてある)。</summary>
        public static string SpeedNodeOf(LineState s, string stage) => s.Layout.Get(stage)?.SpeedNode;

        public static double StageSpeedMultiplier(LineState s, string stage)
        {
            string node = SpeedNodeOf(s, stage);
            double tree = node == null ? 1.0 : 1.0 + SpeedPerLevel * Level(s, node);
            return tree * LineFrontier.StageSpeedMultiplier(s, stage); // 開拓ツリー「ライン高速化」(全工程) と「採掘の増速」など (工程の種類ごと)
        }

        /// <summary>置き場の上限 (直結コンベア (プロトコル) では上限なし = <see cref="NoBufferCap"/>)。</summary>
        public static double BufferCap(LineState s)
            => LineProtocols.UnlimitedBuffer(s) ? NoBufferCap
                : (LineDefs.BufferCap + BufferPerLevel * Level(s, BufferNode)) * LineFrontier.BufferMultiplier(s); // 開拓ツリー「置き場の拡張」
        /// <summary>上限なしの置き場の上限 (表示は「上限なし」)。</summary>
        public const double NoBufferCap = 1e12;
        public static double PriceMultiplier(LineState s) => Math.Max(0.1, 1.0 - DiscountPerLevel * Level(s, DiscountNode)) * LineFrontier.PriceMultiplier(s)
                                                         * LineProtocols.PriceMultiplier(s); // 設備の値引き (着陸プロトコル。Issue #132 / #180)
        public static double SaleMultiplier(LineState s) => (1.0 + SalePerLevel * Level(s, SaleNode)) * LineFrontier.SaleMultiplier(s);
        public static double MergeMultiplier(LineState s) => LineDefs.MergeMultiplier + (Level(s, MergeTechNode) > 0 ? MergeTechBonus : 0);
        /// <summary>盤に足す行・列の数 (増設。Issue #291)。</summary>
        public static int BoardExpansion(LineState s) => Level(s, ExtraSlotNode) > 0 ? ExtraSlots : 0;

        public static string GroupName(LineTreeGroup g) => g switch
        {
            LineTreeGroup.Speed => "工程の増速",
            LineTreeGroup.Logistics => "物流と出荷",
            _ => "工房"
        };
    }
}

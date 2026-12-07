using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 開拓ツリー (転生通貨「開拓データ」で買う恒久強化)。
    /// ノード定義と効果の集約点。効果の参照はここを通すこと。
    /// </summary>
    public static class FrontierTree
    {
        public sealed class Node
        {
            public string Id;
            public string Name;
            public string Description;
            public int MaxLevel;
            public double[] Costs; // レベルごとの価格 (Costs[lv] = lv -> lv+1 の価格)
        }

        public static readonly Node[] Nodes =
        {
            new Node { Id = "start_credits", Name = "着陸資金", Description = "脱出後の開始クレジット +500", MaxLevel = 1, Costs = new[] { 20.0 } },
            new Node { Id = "assembler_discount", Name = "組立機の値引き", Description = "組立機の価格 -20%", MaxLevel = 1, Costs = new[] { 40.0 } },
            new Node { Id = "offline_efficiency", Name = "自律制御", Description = "オフライン効率 +10% (最大+30%)", MaxLevel = 3, Costs = new[] { 20.0, 40.0, 80.0 } },
            new Node { Id = "offline_cap", Name = "大容量バッテリー", Description = "オフライン上限 +2時間 (最大12時間)", MaxLevel = 2, Costs = new[] { 40.0, 80.0 } },
            new Node { Id = "maintenance_duration", Name = "整備マニュアル", Description = "整備1回の持続時間 +50% (最大+100%)", MaxLevel = 2, Costs = new[] { 20.0, 40.0 } },
            new Node { Id = "product_rate", Name = "製品ライン高速化", Description = "製品の生産レート +25% (最大+50%)", MaxLevel = 2, Costs = new[] { 40.0, 80.0 } },
        };

        public static Node Find(string id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }

        public static int LevelOf(GameState s, string id)
            => s.FrontierUpgrades.TryGetValue(id, out var lv) ? lv : 0;

        /// <summary>次のレベルの価格。最大レベルなら -1。</summary>
        public static double NextCost(GameState s, Node node)
        {
            int lv = LevelOf(s, node.Id);
            return lv >= node.MaxLevel ? -1 : node.Costs[lv];
        }

        public static bool TryBuy(GameState s, string id)
        {
            var node = Find(id);
            if (node == null) return false;
            double cost = NextCost(s, node);
            if (cost < 0 || s.FrontierData < cost) return false;
            s.FrontierData -= cost;
            s.FrontierUpgrades[id] = LevelOf(s, id) + 1;
            return true;
        }

        // ---- 効果 ----

        /// <summary>オフライン時の基本効率 (整備なし)。</summary>
        public static double OfflineBaseEfficiency(GameState s) => 0.5 + 0.1 * LevelOf(s, "offline_efficiency");
        /// <summary>整備済み設備のオフライン効率 (基本 +25%)。</summary>
        public static double MaintainedEfficiency(GameState s) => OfflineBaseEfficiency(s) + 0.25;
        /// <summary>オフライン進行の上限 (秒)。</summary>
        public static double OfflineCapSeconds(GameState s) => (8 + 2 * LevelOf(s, "offline_cap")) * 3600.0;
        /// <summary>整備1回で付く持続時間 (秒)。</summary>
        public static double MaintenanceDuration(GameState s) => 1800.0 * (1.0 + 0.5 * LevelOf(s, "maintenance_duration"));
        /// <summary>整備の蓄積上限 (秒)。</summary>
        public const double MaintenanceCapSeconds = 8 * 3600.0;
        /// <summary>製品レートの倍率。</summary>
        public static double ProductRateMultiplier(GameState s) => 1.0 + 0.25 * LevelOf(s, "product_rate");
        /// <summary>組立機の価格倍率。</summary>
        public static double AssemblerPriceMultiplier(GameState s) => LevelOf(s, "assembler_discount") > 0 ? 0.8 : 1.0;
        /// <summary>脱出直後の開始クレジット。</summary>
        public static double StartCredits(GameState s) => LevelOf(s, "start_credits") > 0 ? 500 : 0;
    }
}

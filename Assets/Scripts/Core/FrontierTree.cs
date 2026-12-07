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
            new Node { Id = "start_credits", Name = "着陸資金", Description = "脱出後の開始クレジット 20,000 Cr", MaxLevel = 1, Costs = new[] { 20.0 } },
            new Node { Id = "blueprint_carryover", Name = "設計図の持ち越し", Description = "開始グリッドが 6x6 になる", MaxLevel = 1, Costs = new[] { 40.0 } },
            new Node { Id = "offline_efficiency", Name = "自律制御", Description = "オフライン効率 +10% (最大+30%)", MaxLevel = 3, Costs = new[] { 20.0, 40.0, 80.0 } },
            new Node { Id = "offline_cap", Name = "大容量バッテリー", Description = "オフライン上限 +2時間 (最大12時間)", MaxLevel = 2, Costs = new[] { 40.0, 80.0 } },
            new Node { Id = "maintenance_duration", Name = "整備タンク拡張", Description = "整備の上限 +2時間 (最大+4時間)", MaxLevel = 2, Costs = new[] { 20.0, 40.0 } },
            new Node { Id = "product_rate", Name = "製品ライン高速化", Description = "製品の生産レート +25% (最大+50%)", MaxLevel = 2, Costs = new[] { 40.0, 80.0 } },
            new Node { Id = "skilled_workers", Name = "熟練工", Description = "採掘機・精錬炉が Lv2 で建つ", MaxLevel = 1, Costs = new[] { 80.0 } },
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
        /// <summary>整備済み設備のオフライン効率 (基本 +25%、ただしオンラインの 1.0 を超えない)。</summary>
        public static double MaintainedEfficiency(GameState s) => Math.Min(1.0, OfflineBaseEfficiency(s) + 0.25);
        /// <summary>オフライン進行の上限 (秒)。</summary>
        public static double OfflineCapSeconds(GameState s) => (8 + 2 * LevelOf(s, "offline_cap")) * 3600.0;
        /// <summary>整備の上限 (秒)。整備は1タップでここまで満タンになる。</summary>
        public static double MaintenanceCap(GameState s) => (8 + 2 * LevelOf(s, "maintenance_duration")) * 3600.0;
        /// <summary>製品レートの倍率。</summary>
        public static double ProductRateMultiplier(GameState s) => 1.0 + 0.25 * LevelOf(s, "product_rate");
        /// <summary>脱出直後の開始クレジット。</summary>
        public static double StartCredits(GameState s) => LevelOf(s, "start_credits") > 0 ? 20000 : 0;
        /// <summary>脱出直後の開始グリッドサイズ (設計図の持ち越し)。</summary>
        public static int StartGridSize(GameState s) => LevelOf(s, "blueprint_carryover") > 0 ? 6 : 5;
        /// <summary>新しく建てる設備の初期レベル (熟練工)。</summary>
        public static int StartLevelFor(GameState s, FacilityKind kind)
            => (kind == FacilityKind.Miner || kind == FacilityKind.Smelter) && LevelOf(s, "skilled_workers") > 0 ? 2 : 1;
    }
}

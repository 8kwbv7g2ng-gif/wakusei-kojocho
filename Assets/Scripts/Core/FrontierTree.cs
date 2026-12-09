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

        // 価格は 2026-12-07 に一律 x3 (船の必要数 16,000 化で開拓データ収入が約3倍になったのに合わせる)。
        // 目安: 惑星0の脱出直後 (約430) で買えるのは非反復ノードの合計 1,440 の3割程度、非反復の買い切りは惑星4前後。
        // 効果量・解放条件・構成は変えていない。balance_sim.py の TREE_COSTS と同じ値にしておくこと
        public static readonly Node[] Nodes =
        {
            new Node { Id = "start_credits", Name = "着陸資金", Description = "脱出後の開始クレジット 20,000 Cr", MaxLevel = 1, Costs = new[] { 60.0 } },
            new Node { Id = "blueprint_carryover", Name = "設計図の持ち越し", Description = "次の惑星で設備12基まで無料で置き直せる", MaxLevel = 1, Costs = new[] { 120.0 } },
            new Node { Id = "offline_efficiency", Name = "自律制御", Description = "オフライン効率 +10% (最大+30%)", MaxLevel = 3, Costs = new[] { 60.0, 120.0, 240.0 } },
            new Node { Id = "offline_cap", Name = "留守番", Description = "オフラインと整備の上限 +2時間 (最大+4時間)", MaxLevel = 2, Costs = new[] { 120.0, 240.0 } },
            new Node { Id = "product_rate", Name = "製品ライン高速化", Description = "製品の生産レート +25% (最大+50%)", MaxLevel = 2, Costs = new[] { 120.0, 240.0 } },
            new Node { Id = "skilled_workers", Name = "熟練工", Description = "採掘機・精錬炉が Lv2 で建つ", MaxLevel = 1, Costs = new[] { 120.0 } },
            new Node { Id = "ship_optimization", Name = "船体設計の最適化", Description = "船の必要数 -4% (何度でも購入可・最大10回)", MaxLevel = 10, Costs = new[] { 300.0, 480.0, 768.0, 1230.0, 1965.0, 3147.0, 5034.0, 8052.0, 12885.0, 20616.0 } },
        };

        public static Node Find(string id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }

        public static int LevelOf(GameState s, string id)
            => s.FrontierUpgrades.TryGetValue(id, out var lv) ? lv : 0;

        /// <summary>全項目を最大まで買ったときの段の合計 (実績「開拓ツリーを買い切る」)。</summary>
        public static int TotalLevels
        {
            get
            {
                int n = 0;
                foreach (var node in Nodes) n += node.MaxLevel;
                return n;
            }
        }

        /// <summary>買った段の合計 (各項目は最大で頭打ち)。s が null なら 0。</summary>
        public static int LevelsBought(GameState s)
        {
            if (s == null) return 0;
            int n = 0;
            foreach (var node in Nodes) n += Math.Min(node.MaxLevel, Math.Max(0, LevelOf(s, node.Id)));
            return n;
        }

        /// <summary>
        /// ツリーに使った開拓データの合計 (買った段の価格をいまの価格表で足す)。s が null なら 0。
        /// 価格を改める前に買った段も、いまの価格で数える (表示用の目安)。
        /// </summary>
        public static double DataSpent(GameState s)
        {
            if (s == null) return 0;
            double sum = 0;
            foreach (var node in Nodes)
            {
                int lv = Math.Min(node.MaxLevel, Math.Max(0, LevelOf(s, node.Id)));
                for (int i = 0; i < lv && i < node.Costs.Length; i++) sum += node.Costs[i];
            }
            return sum;
        }

        /// <summary>
        /// そのデータでこれまでに得た開拓データ (手持ち + ツリーに使った分)。開拓データは脱出でだけ増え、ツリーでだけ減るので、
        /// 足せば累計になる (タイトル画面のスロット一覧)。s が null なら 0。
        /// </summary>
        public static double DataEarned(GameState s) => s == null ? 0 : Math.Max(0, s.FrontierData) + DataSpent(s);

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
        /// <summary>オフライン進行の上限 (秒)。基本11時間 (標準プレイの夜をカバーする)。</summary>
        public static double OfflineCapSeconds(GameState s) => (11 + 2 * LevelOf(s, "offline_cap")) * 3600.0;
        /// <summary>整備の上限 (秒)。「留守番」ノードでオフライン上限と一緒に伸びる。</summary>
        public static double MaintenanceCap(GameState s) => OfflineCapSeconds(s);
        /// <summary>製品レートの倍率。</summary>
        public static double ProductRateMultiplier(GameState s) => 1.0 + 0.25 * LevelOf(s, "product_rate");
        /// <summary>脱出直後の開始クレジット。</summary>
        public static double StartCredits(GameState s) => LevelOf(s, "start_credits") > 0 ? 20000 : 0;
        /// <summary>設計図の持ち越しで無料で置き直せる設備数。</summary>
        public static int FreePlacements(GameState s) => LevelOf(s, "blueprint_carryover") > 0 ? 12 : 0;
        /// <summary>船体設計の最適化による必要数の倍率 (-4%/回)。</summary>
        public static double ShipRequirementMultiplier(GameState s) => Math.Pow(0.96, LevelOf(s, "ship_optimization"));
        /// <summary>新しく建てる設備の初期レベル (熟練工)。</summary>
        public static int StartLevelFor(GameState s, FacilityKind kind)
            => (kind == FacilityKind.Miner || kind == FacilityKind.Smelter) && LevelOf(s, "skilled_workers") > 0 ? 2 : 1;
    }
}

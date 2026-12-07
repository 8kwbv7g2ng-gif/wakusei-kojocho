using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 工場グリッドのシミュレーション。
    /// 出荷ポートに「繋がっている」ライン (設備・ベルトの隣接連結) だけが流れる。
    /// 生産は下流 (製品側) から順に処理し、入力不足の設備は稼働率が下がる。
    /// </summary>
    public static class FactorySim
    {
        public const double FacilityCostBase = 60.0;
        public const double FacilityCostGrowth = 1.9;

        public static double FacilityCost(FacilityKind kind, int alreadyOwned)
        {
            double baseCost = kind switch
            {
                FacilityKind.Miner => 60,
                FacilityKind.Smelter => 180,
                FacilityKind.Processor => 550,
                FacilityKind.Assembler => 1600,
                FacilityKind.Port => 300,
                FacilityKind.Belt => 15,
                _ => 100
            };
            return Math.Floor(baseCost * Math.Pow(FacilityCostGrowth, alreadyOwned));
        }

        public static double GridExpandCost(int currentSize)
        {
            // 5->6, 6->7, 7->8 ... と急カーブ
            int step = currentSize - 5;
            return Math.Floor(2500 * Math.Pow(4.0, step));
        }

        /// <summary>ポートに接続しているセル集合を返す (BFS)。</summary>
        public static HashSet<int> ConnectedCells(GameState s)
        {
            var connected = new HashSet<int>();
            var queue = new Queue<int>();
            foreach (var kv in s.Facilities)
            {
                if (kv.Value.Kind == FacilityKind.Port)
                {
                    connected.Add(kv.Key);
                    queue.Enqueue(kv.Key);
                }
            }
            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                int cx = cur % s.GridSize, cy = cur / s.GridSize;
                for (int i = 0; i < 4; i++)
                {
                    int nx = cx + dx[i], ny = cy + dy[i];
                    if (!s.InBounds(nx, ny)) continue;
                    int ni = s.CellIndex(nx, ny);
                    if (connected.Contains(ni)) continue;
                    if (!s.Facilities.ContainsKey(ni)) continue; // 設備かベルトがあるセルだけ通れる
                    connected.Add(ni);
                    queue.Enqueue(ni);
                }
            }
            return connected;
        }

        /// <summary>全体ブースト倍率 (恒久アップグレード等)。</summary>
        public static double GlobalBoost(GameState s)
        {
            double boost = 1.0;
            if (s.FrontierUpgrades.TryGetValue("overclock", out var lv)) boost += 0.06 * lv;
            if (s.StarUpgrades.TryGetValue("star_production", out var slv)) boost += 0.06 * slv;
            return boost;
        }

        /// <summary>
        /// dt 秒ぶん生産を進める。戻り値はこの tick で出荷された製品のクレジット収入。
        /// 開拓率に効く出荷 (ロケット部品・船体パネル) は state.ShippedRocketParts に加算される。
        /// </summary>
        public static double Tick(GameState s, double dt)
        {
            if (dt <= 0) return 0;
            var connected = ConnectedCells(s);
            double boost = GlobalBoost(s);
            double earned = 0;

            // 下流 (高Tier) から処理して、上流の在庫を同tick内で使い回さない (1tickの遅延を許容)
            var producers = new List<KeyValuePair<int, PlacedFacility>>();
            foreach (var kv in s.Facilities)
            {
                if (!connected.Contains(kv.Key)) continue;
                var f = kv.Value;
                if (f.Recipe == null) continue;
                if (f.Kind == FacilityKind.Miner && !s.Veins.Contains(kv.Key)) continue; // 鉱脈の上でのみ採掘
                producers.Add(kv);
            }
            producers.Sort((a, b) =>
                ResourceCatalog.All[b.Value.Recipe.Value].Tier.CompareTo(ResourceCatalog.All[a.Value.Recipe.Value].Tier));

            foreach (var kv in producers)
            {
                var f = kv.Value;
                var def = ResourceCatalog.All[f.Recipe.Value];
                double wantCycles = def.BaseRate * f.Level * boost
                    * PlanetSetup.PlanetModifier(s.PlanetIndex, def.Id) * dt; // 生産サイクル数
                if (wantCycles <= 0) continue;

                // 入力不足なら可能な分だけ (稼働率低下)
                double cycles = wantCycles;
                foreach (var input in def.Recipe)
                {
                    double have = s.Get(input.Key);
                    double per = input.Value;
                    if (per > 0) cycles = Math.Min(cycles, have / per);
                }
                if (cycles <= 0) continue;
                foreach (var input in def.Recipe) s.Add(input.Key, -input.Value * cycles);
                s.Add(def.Id, def.OutputCount * cycles);
            }

            // 出荷: ポートに接続した「製品」は在庫から自動で出荷される簡易モデルではなく、
            // Unity側の明示操作/自動出荷設定に委ねる。ここでは自動出荷する:
            earned += ShipProducts(s, dt);
            return earned;
        }

        /// <summary>製品を出荷してクレジット化する。ロケット部品・船体パネルは開拓率にも加算。</summary>
        public static double ShipProducts(GameState s, double dt)
        {
            // 出荷レートはポート数に比例 (1ポート = 0.5個/秒まで)
            int ports = 0;
            foreach (var kv in s.Facilities) if (kv.Value.Kind == FacilityKind.Port) ports++;
            if (ports == 0) return 0;
            double budget = ports * 0.5 * dt;
            double earned = 0;
            foreach (var def in ResourceCatalog.All.Values)
            {
                if (def.Tier != ResourceTier.Product) continue;
                double have = s.Get(def.Id);
                if (have <= 0) continue;
                double ship = Math.Min(have, budget);
                if (ship <= 0) continue;
                s.Add(def.Id, -ship);
                earned += ship * def.SellPrice;
                s.TotalShippedProducts += ship;
                if (def.Id == ResourceId.RocketPart || def.Id == ResourceId.HullPanel)
                    s.ShippedRocketParts += ship;
                budget -= ship;
                if (budget <= 0) break;
            }
            s.Credits += earned;
            return earned;
        }

        /// <summary>開拓率 0..1。船の完成に必要な最終製品の出荷数で決まる。</summary>
        public static double DevelopmentRate(GameState s)
        {
            double need = ShipRequirement(s.PlanetIndex);
            return Math.Min(1.0, s.ShippedRocketParts / need);
        }

        public static double ShipRequirement(int planetIndex) => 40.0 * Math.Pow(3.0, planetIndex);

        public static bool CanEscape(GameState s) => DevelopmentRate(s) >= 1.0;

        /// <summary>脱出 (転生)。開拓データを得て次の惑星へ。在庫・グリッド・クレジットはリセット。</summary>
        public static double Escape(GameState s)
        {
            if (!CanEscape(s)) return 0;
            double gain = 10 + s.PlanetIndex * 5 + Math.Floor(s.TotalShippedProducts / 50.0);
            s.FrontierData += gain;
            s.PlanetIndex++;
            s.Inventory.Clear();
            s.Facilities.Clear();
            s.Credits = 0;
            s.ShippedRocketParts = 0;
            s.GridSize = 5;
            PlanetSetup.SeedVeins(s);
            return gain;
        }
    }

    /// <summary>惑星ごとの初期配置 (鉱脈) と補正。</summary>
    public static class PlanetSetup
    {
        public static readonly string[] PlanetNames = { "プロメテウス", "グレイシア", "ヴォルカン", "テンペスト" };

        /// <summary>惑星ごとの生産補正 (資源Tier別倍率)。</summary>
        public static double PlanetModifier(int planetIndex, ResourceId id)
        {
            // 氷の惑星グレイシア: 採掘が速く精錬が遅い、など
            return (planetIndex, ResourceCatalog.All[id].MadeBy) switch
            {
                (1, FacilityKind.Miner) => 1.5,
                (1, FacilityKind.Smelter) => 0.6,
                (2, FacilityKind.Smelter) => 1.5,
                (2, FacilityKind.Miner) => 0.7,
                _ => 1.0
            };
        }

        public static void SeedVeins(GameState s)
        {
            s.Veins.Clear();
            // 決定的な配置: 最初の惑星は鉄・石炭・銅の鉱脈を数セル
            var rng = new Random(1234 + s.PlanetIndex * 777);
            int veinCount = 5 + s.PlanetIndex;
            while (s.Veins.Count < veinCount)
            {
                int x = rng.Next(s.GridSize), y = rng.Next(s.GridSize);
                s.Veins.Add(s.CellIndex(x, y));
            }
        }
    }
}

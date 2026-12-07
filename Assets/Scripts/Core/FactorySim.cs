using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 工場グリッドのシミュレーション。
    /// 出荷ポートに「繋がっている」ライン (設備・ベルトの隣接連結) だけが流れる。
    /// 入力の取り合いは需要比例配分: 同じ資源を欲しがる設備同士で供給を分け合う
    /// (先に処理された設備が全部持っていく事故を防ぐ)。
    /// </summary>
    public static class FactorySim
    {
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
            return Math.Floor(baseCost * Math.Pow(1.9, alreadyOwned));
        }

        public static double GridExpandCost(int currentSize)
        {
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
                var (cx, cy) = GameState.CellXY(cur);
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
        /// </summary>
        public static double Tick(GameState s, double dt)
        {
            if (dt <= 0) return 0;
            var connected = ConnectedCells(s);
            double boost = GlobalBoost(s);

            // 稼働可能な設備を集める (決定的な順序: Tier降順 -> セル番号昇順)
            var producers = new List<KeyValuePair<int, PlacedFacility>>();
            foreach (var kv in s.Facilities)
            {
                if (!connected.Contains(kv.Key)) continue;
                var f = kv.Value;
                if (f.Recipe == null) continue;
                if (f.Kind == FacilityKind.Miner)
                {
                    // 採掘機は鉱脈の上でのみ、鉱脈の種類だけを掘る
                    if (!s.Veins.TryGetValue(kv.Key, out var veinRes) || veinRes != f.Recipe.Value) continue;
                }
                producers.Add(kv);
            }
            producers.Sort((a, b) =>
            {
                int byTier = ResourceCatalog.All[b.Value.Recipe.Value].Tier
                    .CompareTo(ResourceCatalog.All[a.Value.Recipe.Value].Tier);
                return byTier != 0 ? byTier : a.Key.CompareTo(b.Key);
            });

            // 1パス目: 希望サイクル数と、資源ごとの総需要を出す
            var wants = new Dictionary<int, double>();
            var demand = new Dictionary<ResourceId, double>();
            foreach (var kv in producers)
            {
                var f = kv.Value;
                var def = ResourceCatalog.All[f.Recipe.Value];
                double want = def.BaseRate * f.Level * boost
                    * PlanetSetup.PlanetModifier(s.PlanetIndex, def.Id) * dt;
                wants[kv.Key] = want;
                foreach (var input in def.Recipe)
                {
                    demand.TryGetValue(input.Key, out var d);
                    demand[input.Key] = d + input.Value * want;
                }
            }
            // 資源ごとの配分率 (供給が足りなければ全員が等しく絞られる)
            var supplyRatio = new Dictionary<ResourceId, double>();
            foreach (var kv in demand)
            {
                double have = s.Get(kv.Key);
                supplyRatio[kv.Key] = kv.Value > 0 ? Math.Min(1.0, have / kv.Value) : 1.0;
            }

            // 2パス目: 配分率を適用して実際に生産する
            foreach (var kv in producers)
            {
                var f = kv.Value;
                var def = ResourceCatalog.All[f.Recipe.Value];
                double cycles = wants[kv.Key];
                foreach (var input in def.Recipe)
                    cycles = Math.Min(cycles, wants[kv.Key] * supplyRatio[input.Key]);
                if (cycles <= 0) continue;
                foreach (var input in def.Recipe) s.Add(input.Key, -input.Value * cycles);
                s.Add(def.Id, def.OutputCount * cycles);
            }

            return ShipProducts(s, dt);
        }

        /// <summary>製品を自動出荷してクレジット化する。ロケット部品・船体パネルは開拓率にも加算。</summary>
        public static double ShipProducts(GameState s, double dt)
        {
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

        /// <summary>開拓率 0..1。</summary>
        public static double DevelopmentRate(GameState s)
        {
            double need = ShipRequirement(s.PlanetIndex);
            return Math.Min(1.0, s.ShippedRocketParts / need);
        }

        public static double ShipRequirement(int planetIndex) => 40.0 * Math.Pow(3.0, planetIndex);

        public static bool CanEscape(GameState s) => DevelopmentRate(s) >= 1.0;

        /// <summary>脱出で得られる開拓データ (UIのプレビュー表示用)。</summary>
        public static double EscapeGainPreview(GameState s)
            => 10 + s.PlanetIndex * 5 + Math.Floor(s.TotalShippedProducts / 50.0);

        /// <summary>脱出 (転生)。開拓データを得て次の惑星へ。在庫・グリッド・クレジットはリセット。</summary>
        public static double Escape(GameState s)
        {
            if (!CanEscape(s)) return 0;
            double gain = EscapeGainPreview(s);
            s.FrontierData += gain;
            s.PlanetIndex++;
            s.Inventory.Clear();
            s.Facilities.Clear();
            s.Credits = 0;
            s.ShippedRocketParts = 0;
            s.TotalShippedProducts = 0;
            s.GridSize = 5;
            PlanetSetup.InitNewGame(s);
            return gain;
        }
    }

    /// <summary>資源の売却など、経済まわりの操作。</summary>
    public static class Economy
    {
        /// <summary>
        /// 任意の資源を SellPrice で売却する (序盤の収入源)。
        /// 製品は自動出荷が主だが、手動売却も同じ価格で可能。
        /// 戻り値は得たクレジット。
        /// </summary>
        public static double SellResource(GameState s, ResourceId id, double amount)
        {
            double sell = Math.Min(Math.Max(amount, 0), s.Get(id));
            if (sell <= 0) return 0;
            s.Add(id, -sell);
            double earned = sell * ResourceCatalog.All[id].SellPrice;
            s.Credits += earned;
            return earned;
        }
    }

    /// <summary>惑星ごとの初期配置 (鉱脈) と補正。</summary>
    public static class PlanetSetup
    {
        public static readonly string[] PlanetNames = { "プロメテウス", "グレイシア", "ヴォルカン", "テンペスト" };

        /// <summary>惑星ごとの生産補正。</summary>
        public static double PlanetModifier(int planetIndex, ResourceId id)
        {
            return (planetIndex, ResourceCatalog.All[id].MadeBy) switch
            {
                (1, FacilityKind.Miner) => 1.5,
                (1, FacilityKind.Smelter) => 0.6,
                (2, FacilityKind.Smelter) => 1.5,
                (2, FacilityKind.Miner) => 0.7,
                _ => 1.0
            };
        }

        /// <summary>新規ゲーム / 転生直後の初期配置: 鉱脈を蒔き、出荷ポートを1基無料で置く。</summary>
        public static void InitNewGame(GameState s)
        {
            // ポートは右下の角に置く (鉱脈と重ならないように先に確保)
            int portCell = s.CellIndex(s.GridSize - 1, s.GridSize - 1);
            s.Facilities[portCell] = new PlacedFacility { Kind = FacilityKind.Port };
            SeedVeins(s, excludeCell: portCell);
        }

        public static void SeedVeins(GameState s, int excludeCell = -1)
        {
            s.Veins.Clear();
            // 惑星ごとに増える鉱脈の種類。最初の惑星は基本の4種だけ
            ResourceId[] pool = s.PlanetIndex switch
            {
                0 => new[] { ResourceId.IronOre, ResourceId.CopperOre, ResourceId.Coal, ResourceId.Quartz },
                1 => new[] { ResourceId.IronOre, ResourceId.CopperOre, ResourceId.Coal, ResourceId.Quartz, ResourceId.IceWater, ResourceId.Bauxite },
                _ => new[] { ResourceId.IronOre, ResourceId.CopperOre, ResourceId.Coal, ResourceId.Quartz, ResourceId.IceWater, ResourceId.Bauxite, ResourceId.CrudeOil, ResourceId.TitaniumOre, ResourceId.UraniumOre }
            };
            var rng = new Random(1234 + s.PlanetIndex * 777);
            int veinCount = 5 + s.PlanetIndex;
            int placed = 0;
            int guard = 0;
            while (placed < veinCount && guard++ < 1000)
            {
                int x = rng.Next(s.GridSize), y = rng.Next(s.GridSize);
                int cell = s.CellIndex(x, y);
                if (cell == excludeCell || s.Veins.ContainsKey(cell)) continue;
                // 最初の pool.Length 本は各種類を最低1つ保証する
                var res = placed < pool.Length ? pool[placed] : pool[rng.Next(pool.Length)];
                s.Veins[cell] = res;
                placed++;
            }
        }
    }
}

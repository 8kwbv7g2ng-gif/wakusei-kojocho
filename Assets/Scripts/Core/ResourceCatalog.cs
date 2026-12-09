using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    public enum ResourceTier { Raw, Material, Part, Product }

    // Port と Belt は版8までのセーブの読み込み用 (フェーズ2で配置は廃止。ポートはフィールドの中央に固定)
    public enum FacilityKind { Miner, Smelter, Processor, Assembler, Port, Belt }

    public enum ResourceId
    {
        // 原料 (9)
        IronOre, CopperOre, Coal, Quartz, CrudeOil, TitaniumOre, UraniumOre, IceWater, Bauxite,
        // 素材 (9)
        Iron, Copper, Glass, Plastic, Steel, Aluminum, Silicon, Titanium, Fuel,
        // 部品 (16)
        IronPlate, Screw, Bolt, Spring, Pipe, Gear, Bearing, Wire, Coil, Motor,
        CircuitBoard, Chip, Sensor, Battery, SolarPanel, FuelTank,
        // 製品 (6)
        IndustrialMachine, MiningDrone, RobotArm, Generator, RocketPart, HullPanel,
        // 惑星専用の船部品 (2)。セーブは資源を int で持つので、既存の値を動かさないよう末尾に足す
        ColdHullPanel, HeatRocketPart
    }

    public sealed class ResourceDef
    {
        public ResourceId Id;
        public string Name;
        public ResourceTier Tier;
        /// <summary>この資源を作る設備。原料は Miner。</summary>
        public FacilityKind MadeBy;
        /// <summary>レシピ: 入力資源 -> 個数。原料は空。</summary>
        public IReadOnlyDictionary<ResourceId, double> Recipe;
        /// <summary>1回の生産で得られる個数。</summary>
        public double OutputCount = 1;
        /// <summary>売却単価 (Cr)。製品は出荷で得る。</summary>
        public double SellPrice;
        /// <summary>生産レート (個/秒) の基準値。設備Lvで倍率がかかる。</summary>
        public double BaseRate = 1.0;

        public ResourceDef(ResourceId id, string name, ResourceTier tier, FacilityKind madeBy,
            double sellPrice, Dictionary<ResourceId, double> recipe = null, double outputCount = 1, double baseRate = 1.0)
        {
            Id = id; Name = name; Tier = tier; MadeBy = madeBy; SellPrice = sellPrice;
            Recipe = recipe ?? new Dictionary<ResourceId, double>();
            OutputCount = outputCount; BaseRate = baseRate;
        }
    }

    public static class ResourceCatalog
    {
        public static readonly IReadOnlyDictionary<ResourceId, ResourceDef> All = Build();

        private static Dictionary<ResourceId, double> R(params (ResourceId, double)[] inputs)
        {
            var d = new Dictionary<ResourceId, double>();
            foreach (var (id, n) in inputs) d[id] = n;
            return d;
        }

        private static Dictionary<ResourceId, ResourceDef> Build()
        {
            var list = new List<ResourceDef>
            {
                // ---- 原料 ----
                new ResourceDef(ResourceId.IronOre,     "鉄鉱石",     ResourceTier.Raw, FacilityKind.Miner, 1),
                new ResourceDef(ResourceId.CopperOre,   "銅鉱石",     ResourceTier.Raw, FacilityKind.Miner, 1),
                new ResourceDef(ResourceId.Coal,        "石炭",       ResourceTier.Raw, FacilityKind.Miner, 1),
                new ResourceDef(ResourceId.Quartz,      "石英",       ResourceTier.Raw, FacilityKind.Miner, 2),
                new ResourceDef(ResourceId.CrudeOil,    "原油",       ResourceTier.Raw, FacilityKind.Miner, 2),
                new ResourceDef(ResourceId.TitaniumOre, "チタン鉱石", ResourceTier.Raw, FacilityKind.Miner, 4),
                new ResourceDef(ResourceId.UraniumOre,  "ウラン鉱石", ResourceTier.Raw, FacilityKind.Miner, 6),
                new ResourceDef(ResourceId.IceWater,    "氷結水",     ResourceTier.Raw, FacilityKind.Miner, 1),
                new ResourceDef(ResourceId.Bauxite,     "ボーキサイト", ResourceTier.Raw, FacilityKind.Miner, 2),
                // ---- 素材 ----
                new ResourceDef(ResourceId.Iron,     "鉄",         ResourceTier.Material, FacilityKind.Smelter, 4,  R((ResourceId.IronOre, 1))),
                new ResourceDef(ResourceId.Copper,   "銅",         ResourceTier.Material, FacilityKind.Smelter, 4,  R((ResourceId.CopperOre, 1))),
                new ResourceDef(ResourceId.Glass,    "ガラス",     ResourceTier.Material, FacilityKind.Smelter, 7,  R((ResourceId.Quartz, 2))),
                new ResourceDef(ResourceId.Plastic,  "プラスチック", ResourceTier.Material, FacilityKind.Smelter, 7, R((ResourceId.CrudeOil, 2))),
                new ResourceDef(ResourceId.Steel,    "鋼鉄",       ResourceTier.Material, FacilityKind.Smelter, 12, R((ResourceId.Iron, 2), (ResourceId.Coal, 1))),
                new ResourceDef(ResourceId.Aluminum, "アルミニウム", ResourceTier.Material, FacilityKind.Smelter, 9, R((ResourceId.Bauxite, 2))),
                new ResourceDef(ResourceId.Silicon,  "シリコン",   ResourceTier.Material, FacilityKind.Smelter, 9,  R((ResourceId.Quartz, 1))),
                new ResourceDef(ResourceId.Titanium, "チタン",     ResourceTier.Material, FacilityKind.Smelter, 16, R((ResourceId.TitaniumOre, 2))),
                new ResourceDef(ResourceId.Fuel,     "燃料",       ResourceTier.Material, FacilityKind.Smelter, 8,  R((ResourceId.CrudeOil, 1), (ResourceId.Coal, 1))),
                // ---- 部品 ----
                new ResourceDef(ResourceId.IronPlate, "鉄板",       ResourceTier.Part, FacilityKind.Processor, 9,  R((ResourceId.Iron, 1))),
                new ResourceDef(ResourceId.Screw,     "ネジ",       ResourceTier.Part, FacilityKind.Processor, 5,  R((ResourceId.Iron, 1)), outputCount: 2),
                new ResourceDef(ResourceId.Bolt,      "ボルト",     ResourceTier.Part, FacilityKind.Processor, 5,  R((ResourceId.Iron, 1)), outputCount: 2),
                new ResourceDef(ResourceId.Spring,    "バネ",       ResourceTier.Part, FacilityKind.Processor, 14, R((ResourceId.Steel, 1))),
                new ResourceDef(ResourceId.Pipe,      "パイプ",     ResourceTier.Part, FacilityKind.Processor, 16, R((ResourceId.Iron, 2))),
                new ResourceDef(ResourceId.Gear,      "歯車",       ResourceTier.Part, FacilityKind.Processor, 17, R((ResourceId.Iron, 2))),
                new ResourceDef(ResourceId.Bearing,   "ベアリング", ResourceTier.Part, FacilityKind.Processor, 24, R((ResourceId.Steel, 1), (ResourceId.Iron, 1), (ResourceId.Spring, 1))),
                new ResourceDef(ResourceId.Wire,      "導線",       ResourceTier.Part, FacilityKind.Processor, 5,  R((ResourceId.Copper, 1)), outputCount: 3),
                new ResourceDef(ResourceId.Coil,      "コイル",     ResourceTier.Part, FacilityKind.Processor, 22, R((ResourceId.Wire, 2), (ResourceId.Iron, 1))),
                new ResourceDef(ResourceId.Motor,     "モーター",   ResourceTier.Part, FacilityKind.Processor, 55, R((ResourceId.Coil, 1), (ResourceId.Gear, 1), (ResourceId.Iron, 1))),
                new ResourceDef(ResourceId.CircuitBoard, "電子基板", ResourceTier.Part, FacilityKind.Processor, 45, R((ResourceId.Silicon, 1), (ResourceId.Wire, 2), (ResourceId.Plastic, 1))),
                new ResourceDef(ResourceId.Chip,      "半導体チップ", ResourceTier.Part, FacilityKind.Processor, 48, R((ResourceId.Silicon, 2), (ResourceId.Copper, 1), (ResourceId.IceWater, 1))),
                new ResourceDef(ResourceId.Sensor,    "センサー",   ResourceTier.Part, FacilityKind.Processor, 85, R((ResourceId.Chip, 1), (ResourceId.Glass, 1), (ResourceId.Wire, 1))),
                new ResourceDef(ResourceId.Battery,   "バッテリー", ResourceTier.Part, FacilityKind.Processor, 30, R((ResourceId.Copper, 2), (ResourceId.Plastic, 1))),
                new ResourceDef(ResourceId.SolarPanel,"ソーラーパネル", ResourceTier.Part, FacilityKind.Processor, 70, R((ResourceId.Glass, 2), (ResourceId.Silicon, 1), (ResourceId.Wire, 1))),
                new ResourceDef(ResourceId.FuelTank,  "燃料タンク", ResourceTier.Part, FacilityKind.Processor, 35, R((ResourceId.IronPlate, 2), (ResourceId.Pipe, 1))),
                // ---- 製品 ----
                new ResourceDef(ResourceId.IndustrialMachine, "産業機械", ResourceTier.Product, FacilityKind.Assembler, 220, R((ResourceId.Motor, 1), (ResourceId.Gear, 2), (ResourceId.IronPlate, 2), (ResourceId.Screw, 4))),
                new ResourceDef(ResourceId.MiningDrone, "採掘ドローン", ResourceTier.Product, FacilityKind.Assembler, 300, R((ResourceId.Motor, 1), (ResourceId.Sensor, 1), (ResourceId.Battery, 1), (ResourceId.Aluminum, 1), (ResourceId.SolarPanel, 1))),
                new ResourceDef(ResourceId.RobotArm,    "ロボットアーム", ResourceTier.Product, FacilityKind.Assembler, 380, R((ResourceId.Motor, 2), (ResourceId.Bearing, 1), (ResourceId.CircuitBoard, 1))),
                new ResourceDef(ResourceId.Generator,   "発電機",     ResourceTier.Product, FacilityKind.Assembler, 420, R((ResourceId.Coil, 2), (ResourceId.FuelTank, 1), (ResourceId.UraniumOre, 1))),
                new ResourceDef(ResourceId.RocketPart,  "ロケット部品", ResourceTier.Product, FacilityKind.Assembler, 600, R((ResourceId.Steel, 2), (ResourceId.FuelTank, 1), (ResourceId.Chip, 1), (ResourceId.Fuel, 2))),
                new ResourceDef(ResourceId.HullPanel,   "船体パネル", ResourceTier.Product, FacilityKind.Assembler, 650, R((ResourceId.Titanium, 1), (ResourceId.Aluminum, 1), (ResourceId.IronPlate, 1), (ResourceId.Bolt, 4))),
                // ---- 惑星専用の船部品 (PlanetSetup.ExclusiveHullPart / ExclusiveRocketPart の惑星でだけ作れる) ----
                // 耐寒船体パネル: 船体パネルのチタン1 (= チタン鉱石2) を氷結水2 に、ボルト4 のうち2 (= 鉄1) を鉄板1 (= 鉄1) にしたもの。
                // 原料の個数 (7) と加工機の工程数 (3) は船体パネルと同じで、チタンの精錬1工程が氷結水の採掘に移る
                // (グレイシアは採掘 x1.5 / 精錬 x0.8)。鉄板を2枚使うのは、取り合いになりやすい鉄板の負荷を船体パネル並みに保つため
                new ResourceDef(ResourceId.ColdHullPanel, "耐寒船体パネル", ResourceTier.Product, FacilityKind.Assembler, 650, R((ResourceId.IceWater, 2), (ResourceId.Aluminum, 1), (ResourceId.IronPlate, 2), (ResourceId.Bolt, 2))),
                // 耐熱ロケット部品: ロケット部品の鋼鉄2 のうち1 をチタン1 にしたもの (耐熱合金)。
                // 原料は 18 -> 17 個、精錬は 2工程減る (鋼鉄の二段精錬1回ぶん -> チタン1回)。ほぼ同じ重さ
                new ResourceDef(ResourceId.HeatRocketPart, "耐熱ロケット部品", ResourceTier.Product, FacilityKind.Assembler, 600, R((ResourceId.Titanium, 1), (ResourceId.Steel, 1), (ResourceId.FuelTank, 1), (ResourceId.Chip, 1), (ResourceId.Fuel, 2))),
            };
            var map = new Dictionary<ResourceId, ResourceDef>();
            foreach (var d in list)
            {
                // 生産レートは Tier ごとの基準値 (Claudeレビュー数値案, 2026-12-07採用)
                d.BaseRate = d.Tier switch
                {
                    // フェーズ1: 原料は自動化を主力にするため 0.5 → 1.0 (balance_sim.py --phase1)。
                    // フェーズ2: 隣接ボーナスを廃止し、その平均 (+25%) を素材・部品・製品に織り込んだ (0.2/0.1/0.05 の x1.25)
                    ResourceTier.Raw => 1.0,
                    ResourceTier.Material => 0.25,
                    ResourceTier.Part => 0.125,
                    ResourceTier.Product => 0.0625,
                    _ => 1.0
                };
                map[d.Id] = d;
            }
            if (map.Count != Enum.GetValues(typeof(ResourceId)).Length)
                throw new InvalidOperationException("ResourceCatalog does not cover every ResourceId.");
            return map;
        }
    }
}

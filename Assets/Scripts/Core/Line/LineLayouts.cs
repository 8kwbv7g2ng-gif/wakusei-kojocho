using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 惑星ごとの工場の表。惑星0〜4 に1つずつ (2周目からは同じ5つを同じ順でくり返す。1周 = 5惑星)。
    /// 工程は全惑星共通の4つ (採掘→精錬→加工→組立。出荷は盤面外の常設で、組立の出力がそのまま売れる。Issue #278)。
    /// 惑星のひねり (合流・取り合い・充電) は廃止し、1工程1ライン。惑星の違いは物の名前・値段・船の目標 (Cr) などの数値だけ。
    /// 船の目標 (Cr) は #133・#144・#179 の値のまま (4工程化で流れの速さが変わったので、#295 で試算し直す)。
    /// 組立の値段は Issue #186 で 150 → 90 Cr に下げた値のまま。
    /// 値を変えたら Tools/line_sim.py の同じ表も合わせる (照合テストが落ちる)。
    /// </summary>
    public static class LineLayouts
    {
        /// <summary>惑星0 プロメテウス: 鉄鉱石 → 鉄 → 鉄板 → 燃料タンク (鉄板2)。</summary>
        public static readonly LineLayout Iron = LineLayout.Create(
            "iron", "鉄ライン", "FuelTank", 35, 4000,
            new[]
            {
                Stage(LineKind.Mine,     "IronOre",   1.0,    15),
                Stage(LineKind.Smelt,    "Iron",      0.25,   30,  ("IronOre", 1)),
                Stage(LineKind.Process,  "IronPlate", 0.125,  60,  ("Iron", 1)),
                Stage(LineKind.Assemble, "FuelTank",  0.0625, 90,  ("IronPlate", 2)),
            }).WithLap2(370000);

        /// <summary>惑星1 グレイシア (冷却): 氷結水 → 冷却材 → 冷却パイプ → 冷却ユニット (冷却パイプ2)。</summary>
        public static readonly LineLayout Glacia = LineLayout.Create(
            "glacia", "冷却ライン", "CoolingUnit", 35, 21000,
            new[]
            {
                Stage(LineKind.Mine,     "IceWater",    1.0,    15),
                Stage(LineKind.Smelt,    "Coolant",     0.25,   30,  ("IceWater", 1)),
                Stage(LineKind.Process,  "CoolantPipe", 0.125,  60,  ("Coolant", 2)),
                Stage(LineKind.Assemble, "CoolingUnit", 0.0625, 90,  ("CoolantPipe", 1)),
            },
            new Dictionary<string, string> { ["Coolant"] = "冷却材", ["CoolantPipe"] = "冷却パイプ", ["CoolingUnit"] = "冷却ユニット" }).WithLap2(480000);

        /// <summary>惑星2 ヴォルカン (合金): 鉄鉱石 → 鉄 → 鋼板 → 合金フレーム (鋼板2)。</summary>
        public static readonly LineLayout Volcan = LineLayout.Create(
            "volcan", "合金ライン", "AlloyFrame", 45, 32000,
            new[]
            {
                Stage(LineKind.Mine,     "IronOre",    1.0,  15),
                Stage(LineKind.Smelt,    "Iron",       0.25, 30,  ("IronOre", 1)),
                Stage(LineKind.Process,  "SteelPlate", 0.1,  60,  ("Iron", 2)),
                Stage(LineKind.Assemble, "AlloyFrame", 0.05, 90,  ("SteelPlate", 2)),
            },
            new Dictionary<string, string> { ["SteelPlate"] = "鋼板", ["AlloyFrame"] = "合金フレーム" }).WithLap2(500000);

        /// <summary>惑星3 テンペスト (電池): 銅鉱石 → 銅 → 導線 (1回で2本) → 充電済みバッテリー (導線2)。充電の工程は廃止。</summary>
        public static readonly LineLayout Tempest = LineLayout.Create(
            "tempest", "電池ライン", "ChargedBattery", 50, 115000,
            new[]
            {
                Stage(LineKind.Mine,     "CopperOre",      1.0,    15),
                Stage(LineKind.Smelt,    "Copper",         0.25,   30,  ("CopperOre", 1)),
                Output(2, Stage(LineKind.Process, "Wire",  0.125,  50,  ("Copper", 1))),
                Stage(LineKind.Assemble, "ChargedBattery", 0.0625, 90,  ("Wire", 2)),
            },
            new Dictionary<string, string> { ["ChargedBattery"] = "充電済みバッテリー" }).WithLap2(1000000);

        /// <summary>惑星4 エリュシオン (ソーラー): 石英 → シリコン → ガラス → ソーラーパネル (ガラス2)。</summary>
        public static readonly LineLayout Elysion = LineLayout.Create(
            "elysion", "ソーラーライン", "SolarPanel", 55, 330000,
            new[]
            {
                Stage(LineKind.Mine,     "Quartz",     1.0,    15),
                Stage(LineKind.Smelt,    "Silicon",    0.25,   30,  ("Quartz", 1)),
                Stage(LineKind.Process,  "Glass",      0.125,  40,  ("Silicon", 1)),
                Stage(LineKind.Assemble, "SolarPanel", 0.0625, 90,  ("Glass", 2)),
            }).WithLap2(1100000);

        /// <summary>見本 (ゲームでは使わない。試算ツールと照合テスト用): 鉄鉱石 → 鉄 → ボルト (1回で2本) → ベアリング (ボルト2)。</summary>
        public static readonly LineLayout Sample = LineLayout.Create(
            "sample", "見本", "Bearing", 60, 2500,
            new[]
            {
                Stage(LineKind.Mine,     "IronOre", 1.0,  15),
                Stage(LineKind.Smelt,    "Iron",    0.25, 30,  ("IronOre", 1)),
                Output(2, Stage(LineKind.Process, "Bolt", 0.1, 50, ("Iron", 1))),
                Stage(LineKind.Assemble, "Bearing", 0.05, 150, ("Bolt", 2)),
            });

        /// <summary>Id で引く表の一覧 (セーブには惑星番号しか残さない。試算ツール・照合テストは Id で選ぶ)。</summary>
        public static readonly IReadOnlyList<LineLayout> All = new[] { Iron, Glacia, Volcan, Tempest, Elysion, Sample };

        /// <summary>惑星の順の工場 (惑星0〜4。1周 = 5惑星。2026-12-13 にエリュシオンを足した)。</summary>
        public static readonly IReadOnlyList<LineLayout> PlanetOrder = new[] { Iron, Glacia, Volcan, Tempest, Elysion };

        public static LineLayout Find(string id)
        {
            foreach (var l in All) if (l.Id == id) return l;
            return null;
        }

        /// <summary>惑星番号の工場。5つを同じ順でくり返す (惑星5 = 2周目のプロメテウス)。負の番号は惑星0。</summary>
        public static LineLayout ForPlanet(int planet) => PlanetOrder[PlanetIndex(planet)];

        /// <summary>
        /// 惑星番号 → 1周の中の番号 (0〜4)。工場・名前・背景・色はみんなこれで引く (惑星5以降も名前と工場がずれない)。
        /// 負の番号は惑星0。
        /// </summary>
        public static int PlanetIndex(int planet) => Math.Max(0, planet) % PlanetOrder.Count;

        /// <summary>惑星の名前 (工場と同じ番号で引く。惑星5 = 2周目のプロメテウス)。名前が足りなければ最後の名前。</summary>
        public static string PlanetName(int planet)
            => PlanetSetup.PlanetNames[Math.Min(PlanetIndex(planet), PlanetSetup.PlanetNames.Length - 1)];

        /// <summary>工程1つ。Id・名前・増速スキルは種類から決まる (LineKinds)。</summary>
        private static LineStageDef Stage(LineKind kind, string output, double rate, double price, params (string item, double count)[] inputs)
            => new LineStageDef
            {
                Id = kind.ToString(), Name = LineKinds.StageName(kind), Kind = kind, Output = output, Inputs = inputs,
                BaseRate = rate, BasePrice = price
            };

        private static LineStageDef Output(double count, LineStageDef d) { d.OutputCount = count; return d; }
    }
}

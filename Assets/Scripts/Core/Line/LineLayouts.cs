using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 惑星ごとの工場の表。惑星0〜4 に1つずつ (2周目からは同じ5つを同じ順でくり返す。1周 = 5惑星)。
    /// 惑星ごとに「新しいひねり」を1つだけ足す: 合流 (グレイシア)・取り合い (ヴォルカン)・充電 (テンペスト)・
    /// 3本の合流と取り合いのまとめ (エリュシオン)。
    /// 船の目標 (Cr) は、試算 (Tools/line_sim.py --run。工場は脱出で次の惑星へ持っていき、着陸プロトコルも選ぶ) で、
    /// 惑星0 から続けて遊んだとき、平均 8.5〜9.5 分 (後の惑星ほど厳しく。2〜4割は酸素切れ) に合わせた (Issue #179)。
    /// 変更前 (#133・#144) は 2,500 / 7,200 / 5,600 / 11,500 / 16,000 Cr・2周目は ×8 で、着陸プロトコル込みだと
    /// エリュシオンが平均 1.4 分で終わるほど易しかった。2周目の目標は工場ごとの表 (<see cref="LineLayout.ShipRequirementLap2"/>)。
    /// 組立・出荷・充電の値段は Issue #186 で 150 / 120 / 200 → 90 / 80 / 110 Cr に下げた (ほかの工程の数十倍になっていた)。
    /// 値を変えたら Tools/line_sim.py の同じ表も合わせる (照合テストが落ちる)。
    /// </summary>
    public static class LineLayouts
    {
        /// <summary>
        /// 惑星0 プロメテウス: 採掘 (鉄鉱石) → 精錬 (鉄) → 鉄板 と パイプ → 組立 (燃料タンク) → 出荷。
        /// レシピは資源カタログ (旧核と共通) と同じ。数字は縦切り (PR #51) のまま。
        /// </summary>
        public static readonly LineLayout Iron = LineLayout.Create(
            "iron", "鉄ライン", "FuelTank", 35, 4000,
            new[]
            {
                Stage("Mine",     "採掘",   "IronOre",   1.0,    15,  "speed_mine"),
                Stage("Smelt",    "精錬",   "Iron",      0.25,   30,  "speed_smelt",    ("IronOre", 1)),
                Stage("Plate",    "鉄板",   "IronPlate", 0.125,  60,  "speed_process",  ("Iron", 1)),
                Stage("Pipe",     "パイプ", "Pipe",      0.125,  60,  "speed_process",  ("Iron", 2)),
                Stage("Assemble", "組立",   "FuelTank",  0.0625, 90, "speed_assemble", ("IronPlate", 2), ("Pipe", 1)),
                Stage("Ship",     "出荷",   null,        0.08,   80,  "speed_ship",     ("FuelTank", 1)),
            },
            new[]
            {
                Speed("speed_mine", "採掘の増速"),
                Speed("speed_smelt", "精錬の増速"),
                Speed("speed_process", "加工の増速", "鉄板とパイプの工程"),
                Speed("speed_assemble", "組立の増速"),
                Speed("speed_ship", "出荷の増速"),
            }).WithLap2(370000);

        /// <summary>
        /// 惑星1 グレイシア (冷却): 2本の流れの合流。鉄鉱石 → 鉄 → パイプ ／ 氷結水 → 冷却材 → 組立 (冷却ユニット = パイプ1＋冷却材2) → 出荷。
        /// 組立の前で、パイプと冷却材のどちらが足りないかを見る。
        /// </summary>
        public static readonly LineLayout Glacia = LineLayout.Create(
            "glacia", "冷却ライン", "CoolingUnit", 35, 21000,
            new[]
            {
                Stage("Mine",     "採掘 (鉄鉱石)", "IronOre",     1.0,    15,  "speed_mine"),
                Stage("MineIce",  "採掘 (氷結水)", "IceWater",    0.5,    20,  "speed_mine"),
                Stage("Smelt",    "精錬",          "Iron",        0.25,   30,  "speed_smelt",    ("IronOre", 1)),
                Stage("Cool",     "冷却",          "Coolant",     0.125,  40,  "speed_cool",     ("IceWater", 1)),
                Stage("Pipe",     "パイプ",        "Pipe",        0.125,  60,  "speed_process",  ("Iron", 2)),
                Stage("Assemble", "組立",          "CoolingUnit", 0.0625, 90, "speed_assemble", ("Pipe", 1), ("Coolant", 2)),
                Stage("Ship",     "出荷",          null,          0.08,   80,  "speed_ship",     ("CoolingUnit", 1)),
            },
            new[]
            {
                Speed("speed_mine", "採掘の増速", "鉄鉱石と氷結水を掘る工程"),
                Speed("speed_smelt", "精錬の増速"),
                Speed("speed_cool", "冷却の増速"),
                Speed("speed_process", "加工の増速", "パイプの工程"),
                Speed("speed_assemble", "組立の増速"),
                Speed("speed_ship", "出荷の増速"),
            },
            new Dictionary<string, string> { ["Coolant"] = "冷却材", ["CoolingUnit"] = "冷却ユニット" }).WithLap2(480000);

        /// <summary>
        /// 惑星2 ヴォルカン (合金): 1つの素材の取り合い。鉄を合金炉 (鋼鉄 = 鉄2＋石炭1) とボルト (1回で2本) が取り合う。
        /// 鉄鉱石・石炭 → 鉄 → 鋼鉄 → 鋼板 ／ 鉄 → ボルト → 組立 (合金フレーム = 鋼板2＋ボルト4) → 出荷。
        /// </summary>
        public static readonly LineLayout Volcan = LineLayout.Create(
            "volcan", "合金ライン", "AlloyFrame", 45, 32000,
            new[]
            {
                Stage("Mine",       "採掘 (鉄鉱石)", "IronOre",    1.0,  15,  "speed_mine"),
                Stage("MineCoal",   "採掘 (石炭)",   "Coal",       0.5,  20,  "speed_mine"),
                Stage("Smelt",      "精錬",          "Iron",       0.25, 30,  "speed_smelt",    ("IronOre", 1)),
                Stage("Alloy",      "合金炉",        "Steel",      0.1,  60,  "speed_alloy",    ("Iron", 2), ("Coal", 1)),
                OutputTwo(Stage("Bolt", "ボルト",    "Bolt",       0.1,  50,  "speed_process",  ("Iron", 1))),
                Stage("SteelPlate", "鋼板",          "SteelPlate", 0.1,  60,  "speed_process",  ("Steel", 1)),
                Stage("Assemble",   "組立",          "AlloyFrame", 0.05, 90, "speed_assemble", ("SteelPlate", 2), ("Bolt", 4)),
                Stage("Ship",       "出荷",          null,         0.06, 80,  "speed_ship",     ("AlloyFrame", 1)),
            },
            new[]
            {
                Speed("speed_mine", "採掘の増速", "鉄鉱石と石炭を掘る工程"),
                Speed("speed_smelt", "精錬の増速"),
                Speed("speed_alloy", "合金炉の増速"),
                Speed("speed_process", "加工の増速", "ボルトと鋼板の工程"),
                Speed("speed_assemble", "組立の増速"),
                Speed("speed_ship", "出荷の増速"),
            },
            new Dictionary<string, string> { ["SteelPlate"] = "鋼板", ["AlloyFrame"] = "合金フレーム" }).WithLap2(500000);

        /// <summary>
        /// 惑星3 テンペスト (充電): 時間のかかる工程。組み立てたバッテリーを、1回60秒かけて4個まとめて充電する。
        /// 銅鉱石 → 銅 → 導線 (1回で2本) ／ 原油 → プラスチック → 組立 (バッテリー = 導線2＋プラスチック1) → 充電 → 出荷。
        /// </summary>
        public static readonly LineLayout Tempest = LineLayout.Create(
            "tempest", "充電ライン", "ChargedBattery", 50, 115000,
            new[]
            {
                Stage("Mine",     "採掘 (銅鉱石)", "CopperOre",      1.0,        15,  "speed_mine"),
                Stage("MineOil",  "採掘 (原油)",   "CrudeOil",       0.5,        20,  "speed_mine"),
                Stage("Smelt",    "精錬",          "Copper",         0.25,       30,  "speed_smelt",    ("CopperOre", 1)),
                Stage("Plastic",  "プラスチック",  "Plastic",        0.125,      40,  "speed_smelt",    ("CrudeOil", 2)),
                OutputTwo(Stage("Wire", "導線",    "Wire",           0.125,      50,  "speed_process",  ("Copper", 1))),
                Stage("Assemble", "組立",          "Battery",        0.0625,     90,  "speed_assemble", ("Wire", 2), ("Plastic", 1)),
                Output(4, Stage("Charge", "充電",  "ChargedBattery", 1.0 / 60.0, 110, "speed_charge",   ("Battery", 4))),
                Stage("Ship",     "出荷",          null,             0.06,       80,  "speed_ship",     ("ChargedBattery", 1)),
            },
            new[]
            {
                Speed("speed_mine", "採掘の増速", "銅鉱石と原油を掘る工程"),
                Speed("speed_smelt", "精錬の増速", "銅とプラスチックの工程"),
                Speed("speed_process", "加工の増速", "導線の工程"),
                Speed("speed_assemble", "組立の増速"),
                Speed("speed_charge", "充電の増速"),
                Speed("speed_ship", "出荷の増速"),
            },
            new Dictionary<string, string> { ["ChargedBattery"] = "充電済みバッテリー" }).WithLap2(1000000);

        /// <summary>
        /// 惑星4 エリュシオン (ソーラー): 1周の締めくくり。3本の流れの合流と、1つの素材の取り合いを一緒に。
        /// 石英 → ガラス (石英2) ／ 石英 → シリコン ／ 銅鉱石 → 銅 → 導線 (1回で2本) → 組立 (ソーラーパネル = ガラス2＋シリコン1＋導線1) → 出荷。
        /// 石英はガラスとシリコンが取り合い、組立の前でガラス・シリコン・導線のどれが足りないかを見る。
        /// </summary>
        public static readonly LineLayout Elysion = LineLayout.Create(
            "elysion", "ソーラーライン", "SolarPanel", 55, 330000,
            new[]
            {
                Stage("Mine",     "採掘 (石英)",   "Quartz",     1.0,    15,  "speed_mine"),
                Stage("MineCu",   "採掘 (銅鉱石)", "CopperOre",  0.5,    20,  "speed_mine"),
                Stage("Glass",    "ガラス",        "Glass",      0.125,  40,  "speed_smelt",    ("Quartz", 2)),
                Stage("Silicon",  "シリコン",      "Silicon",    0.125,  40,  "speed_smelt",    ("Quartz", 1)),
                Stage("Smelt",    "精錬 (銅)",     "Copper",     0.25,   30,  "speed_smelt",    ("CopperOre", 1)),
                OutputTwo(Stage("Wire", "導線",    "Wire",       0.125,  50,  "speed_process",  ("Copper", 1))),
                Stage("Assemble", "組立",          "SolarPanel", 0.0625, 90, "speed_assemble", ("Glass", 2), ("Silicon", 1), ("Wire", 1)),
                Stage("Ship",     "出荷",          null,         0.06,   80,  "speed_ship",     ("SolarPanel", 1)),
            },
            new[]
            {
                Speed("speed_mine", "採掘の増速", "石英と銅鉱石を掘る工程"),
                Speed("speed_smelt", "精錬の増速", "ガラス・シリコン・銅の工程"),
                Speed("speed_process", "加工の増速", "導線の工程"),
                Speed("speed_assemble", "組立の増速"),
                Speed("speed_ship", "出荷の増速"),
            }).WithLap2(1100000);

        /// <summary>
        /// 見本 (ゲームでは使わない。試算ツールと照合テスト用): 2本の流れの合流と、1つの素材の取り合い、1回で2個できる工程。
        /// 鉄鉱石と石炭を掘る → 鉄 → 鋼鉄 (鉄2＋石炭1) → バネ ／ 鉄 → ボルト (1回で2本) → 組立 (ベアリング = 鋼鉄1＋バネ1＋ボルト2) → 出荷。
        /// 鉄は鋼鉄とボルトが、鋼鉄はバネと組立が取り合う。
        /// </summary>
        public static readonly LineLayout Sample = LineLayout.Create(
            "sample", "見本: 合流と取り合い", "Bearing", 60, 2500,
            new[]
            {
                Stage("Mine",     "採掘 (鉄鉱石)", "IronOre", 1.0,  15,  "speed_mine"),
                Stage("MineCoal", "採掘 (石炭)",   "Coal",    0.5,  20,  "speed_mine"),
                Stage("Smelt",    "精錬",          "Iron",    0.25, 30,  "speed_smelt",   ("IronOre", 1)),
                Stage("Alloy",    "合金炉",        "Steel",   0.1,  60,  "speed_smelt",   ("Iron", 2), ("Coal", 1)),
                Stage("Spring",   "バネ",          "Spring",  0.1,  60,  "speed_process", ("Steel", 1)),
                OutputTwo(Stage("Bolt", "ボルト",  "Bolt",    0.1,  50,  "speed_process", ("Iron", 1))),
                Stage("Assemble", "組立",          "Bearing", 0.05, 150, "speed_assemble", ("Steel", 1), ("Spring", 1), ("Bolt", 2)),
                Stage("Ship",     "出荷",          null,      0.06, 120, "speed_ship",    ("Bearing", 1)),
            },
            new[]
            {
                Speed("speed_mine", "採掘の増速"),
                Speed("speed_smelt", "精錬の増速", "精錬と合金炉の工程"),
                Speed("speed_process", "加工の増速", "バネとボルトの工程"),
                Speed("speed_assemble", "組立の増速"),
                Speed("speed_ship", "出荷の増速"),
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

        private static LineStageDef Stage(string id, string name, string output, double rate, double price, string speedNode,
            params (string item, double count)[] inputs)
            => new LineStageDef
            {
                Id = id, Name = name, Output = output, Inputs = inputs,
                BaseRate = rate, BasePrice = price, SpeedNode = speedNode
            };

        private static LineStageDef OutputTwo(LineStageDef d) => Output(2, d);
        private static LineStageDef Output(double count, LineStageDef d) { d.OutputCount = count; return d; }

        private static LineSpeedGroup Speed(string id, string name, string what = null)
            => new LineSpeedGroup { NodeId = id, Name = name, What = what ?? name.Replace("の増速", "の工程") };
    }
}

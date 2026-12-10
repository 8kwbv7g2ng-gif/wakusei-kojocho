using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 惑星ごとの工場の表。いまは惑星0 (プロメテウス) の鉄ラインだけを使う (惑星1〜3 の工場は次の段で足す)。
    /// 値を変えたら Tools/line_sim.py の同じ表も合わせる (照合テストが落ちる)。
    /// </summary>
    public static class LineLayouts
    {
        /// <summary>
        /// 惑星0 プロメテウス: 採掘 (鉄鉱石) → 精錬 (鉄) → 鉄板 と パイプ → 組立 (燃料タンク) → 出荷。
        /// レシピは資源カタログ (旧核と共通) と同じ。数字は縦切り (PR #51) のまま。
        /// </summary>
        public static readonly LineLayout Iron = LineLayout.Create(
            "iron", "鉄ライン", "FuelTank", 35, 300,
            new[]
            {
                Stage("Mine",     "採掘",   "IronOre",   1.0,    15,  "speed_mine"),
                Stage("Smelt",    "精錬",   "Iron",      0.25,   30,  "speed_smelt",    ("IronOre", 1)),
                Stage("Plate",    "鉄板",   "IronPlate", 0.125,  60,  "speed_process",  ("Iron", 1)),
                Stage("Pipe",     "パイプ", "Pipe",      0.125,  60,  "speed_process",  ("Iron", 2)),
                Stage("Assemble", "組立",   "FuelTank",  0.0625, 150, "speed_assemble", ("IronPlate", 2), ("Pipe", 1)),
                Stage("Ship",     "出荷",   null,        0.08,   120, "speed_ship",     ("FuelTank", 1)),
            },
            new[]
            {
                Speed("speed_mine", "採掘の増速"),
                Speed("speed_smelt", "精錬の増速"),
                Speed("speed_process", "加工の増速", "鉄板とパイプの工程"),
                Speed("speed_assemble", "組立の増速"),
                Speed("speed_ship", "出荷の増速"),
            });

        /// <summary>
        /// 見本 (ゲームでは使わない。試算ツールと照合テスト用): 2本の流れの合流と、1つの素材の取り合い、1回で2個できる工程。
        /// 鉄鉱石と石炭を掘る → 鉄 → 鋼鉄 (鉄2＋石炭1) → バネ ／ 鉄 → ボルト (1回で2本) → 組立 (ベアリング = 鋼鉄1＋バネ1＋ボルト2) → 出荷。
        /// 鉄は鋼鉄とボルトが、鋼鉄はバネと組立が取り合う。
        /// </summary>
        public static readonly LineLayout Sample = LineLayout.Create(
            "sample", "見本: 合流と取り合い", "Bearing", 60, 200,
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
        public static readonly IReadOnlyList<LineLayout> All = new[] { Iron, Sample };

        public static LineLayout Find(string id)
        {
            foreach (var l in All) if (l.Id == id) return l;
            return null;
        }

        /// <summary>惑星番号の工場。いまはどの惑星も鉄ライン (惑星1〜3 の工場は次の段で足す)。</summary>
        public static LineLayout ForPlanet(int planet) => Iron;

        private static LineStageDef Stage(string id, string name, string output, double rate, double price, string speedNode,
            params (string item, double count)[] inputs)
            => new LineStageDef
            {
                Id = id, Name = name, Output = output, Inputs = inputs,
                BaseRate = rate, BasePrice = price, SpeedNode = speedNode
            };

        private static LineStageDef OutputTwo(LineStageDef d) { d.OutputCount = 2; return d; }

        private static LineSpeedGroup Speed(string id, string name, string what = null)
            => new LineSpeedGroup { NodeId = id, Name = name, What = what ?? name.Replace("の増速", "の工程") };
    }
}

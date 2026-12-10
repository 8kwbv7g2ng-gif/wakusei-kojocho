#!/usr/bin/env python3
"""
C# Core と Tools/balance_sim.py のパリティ (一致) 確認用シナリオ生成器。

balance_sim.py の produce / ship を、決まった設備構成・決まった tick 数で回し、
結果を JSON で標準出力に書く。C# 側のテスト (Tests/.../ParityTests.cs) は
同じ設備構成を各工程のステージに並べて
FactorySim.Tick を同じ回数回し、在庫・出荷数・クレジットを比べる。

- フェーズ2で隣接ボーナス・ポートの配置は廃止された。ポートは中央に固定で、港の強化 0 (0.5個/秒) で比べる。
- 第3弾の収取場所: "belts": True のシナリオは、精錬・加工・組立の設備がすべてベルトでつながった状態 (成果物は在庫に直接入る)。
  C# 側は TestWorld.Comb(connect: true) で設備の行の間にベルトの行を敷く。
  "belts": False のシナリオは、成果物がマスの収取場所に貯まり、上限で止まる状態 (受け取らない)。
- 第4弾のツリー: "tree" のあるシナリオは、新しいノード (路線名 -> 段) を買った状態。
  C# 側は GameState.PlanetTree に "<路線名>_<段>" を 1 段目から入れる (採掘機の増速・収取場所の拡張の効果を比べる)。
- 使い方: python3 Tools/parity_scenario.py > Tests/WakuseiKojocho.Core.Tests/Fixtures/parity_expected.json
  CI はテストの前にこのスクリプトで fixture を作り直すので、balance_sim.py と C# がずれると落ちる。
"""
import importlib.util
import json
import os
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("balance_sim", os.path.join(HERE, "balance_sim.py"))
bs = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bs)

# 隣接ボーナスは廃止済み (balance_sim も 1.0)。念のため固定する
bs.ADJ_FACTOR = 1.0

# 船体パネルのライン + 鉄を取り合う鋼鉄ライン (需要比例配分を通す) + ロケット側の一部
LINE = [
    ("Miner", "IronOre", 3),
    ("Miner", "Coal", 1),
    ("Miner", "Bauxite", 1),
    ("Miner", "TitaniumOre", 2),
    ("Miner", "CopperOre", 1),
    ("Smelter", "Iron", 2),
    ("Smelter", "Steel", 1),
    ("Smelter", "Aluminum", 1),
    ("Smelter", "Titanium", 1),
    ("Smelter", "Copper", 1),
    ("Processor", "IronPlate", 1),
    ("Processor", "Bolt", 2),
    ("Processor", "Pipe", 1),
    ("Processor", "Wire", 1),
    ("Processor", "Spring", 1),
    ("Assembler", "HullPanel", 2),
]

# ロケット部品のライン。上流を高レベルにして組立機 (Lv1) が律速になるようにする
# (製品レートのずれを検出するため。船体パネルのラインは材料律速なので製品レートが効かない)
ROCKET_LINE = [
    ("Miner", "IronOre", 8),
    ("Miner", "Coal", 6),
    ("Miner", "Quartz", 6),
    ("Miner", "CopperOre", 4),
    ("Miner", "IceWater", 4),
    ("Miner", "CrudeOil", 4),
    ("Smelter", "Iron", 10),
    ("Smelter", "Steel", 6),
    ("Smelter", "Silicon", 6),
    ("Smelter", "Copper", 4),
    ("Smelter", "Fuel", 6),
    ("Processor", "IronPlate", 6),
    ("Processor", "Pipe", 6),
    ("Processor", "FuelTank", 4),
    ("Processor", "Chip", 4),
    ("Assembler", "RocketPart", 1),
]

# 惑星専用部品のライン (テンペスト: 耐寒船体パネルと耐熱ロケット部品の両方が必要)。24 基。
# 生産がポートの出荷能力 (0.5個/秒) を上回るようにして、内訳に沿った動的な出荷優先を通す:
# 遅れている部品から出す / 専用部品が必要数 (674) に届いたら後回しになる / 届いた部品同士はカタログ順
EXCLUSIVE_LINE = [
    ("Miner", "IronOre", 24),
    ("Miner", "Coal", 12),
    ("Miner", "Bauxite", 8),
    ("Miner", "TitaniumOre", 12),
    ("Miner", "CopperOre", 8),
    ("Miner", "Quartz", 12),
    ("Miner", "IceWater", 12),
    ("Miner", "CrudeOil", 12),
    ("Smelter", "Iron", 24),
    ("Smelter", "Steel", 8),
    ("Smelter", "Aluminum", 8),
    ("Smelter", "Titanium", 8),
    ("Smelter", "Copper", 8),
    ("Smelter", "Silicon", 12),
    ("Smelter", "Fuel", 12),
    ("Processor", "IronPlate", 16),
    ("Processor", "Bolt", 8),
    ("Processor", "Pipe", 8),
    ("Processor", "FuelTank", 8),
    ("Processor", "Chip", 8),
    ("Assembler", "HullPanel", 8),
    ("Assembler", "ColdHullPanel", 8),
    ("Assembler", "RocketPart", 8),
    ("Assembler", "HeatRocketPart", 8),
]

SCENARIOS = [
    {"name": "planet0_hull_line", "planet": 0, "dt": 1.0, "steps": 3600, "facilities": LINE, "belts": True},
    {"name": "planet1_modifiers", "planet": 1, "dt": 1.0, "steps": 3600, "facilities": LINE, "belts": True},
    {"name": "planet0_coarse_steps", "planet": 0, "dt": 60.0, "steps": 60, "facilities": LINE, "belts": True},
    {"name": "planet0_rocket_assembler_bound", "planet": 0, "dt": 1.0, "steps": 7200, "facilities": ROCKET_LINE, "belts": True},
    {"name": "planet3_exclusive_parts", "planet": 3, "dt": 1.0, "steps": 7200, "facilities": EXCLUSIVE_LINE, "belts": True},
    # 収取場所に貯まり、上限で止まる (受け取らない)。精錬炉は 30 分で満杯になり、下流は在庫の分だけ動く
    {"name": "planet0_stock_fills_and_stops", "planet": 0, "dt": 1.0, "steps": 3600, "facilities": LINE, "belts": False},
    {"name": "planet0_stock_coarse_steps", "planet": 0, "dt": 600.0, "steps": 6, "facilities": LINE, "belts": False},
    # 第4弾のツリー: 採掘機の増速 II (+20%) と収取場所の拡張 I (上限 45分ぶん)。精錬炉が満杯になる前後を通す
    {"name": "planet0_tree_miner_and_stock", "planet": 0, "dt": 1.0, "steps": 3600, "facilities": LINE, "belts": False,
     "tree": {"auto_miner": 2, "logi_stock": 1}},
]


def stock_by_recipe(s):
    out = {}
    for f in s.facilities:
        if f.get("stock", 0.0) > 0:
            out[f["recipe"]] = out.get(f["recipe"], 0.0) + f["stock"]
    return out


def run(sc):
    s = bs.State()
    s.planet = sc["planet"]
    s.belts = sc["belts"]
    s.ptree = dict(sc.get("tree", {}))
    for kind, recipe, level in sc["facilities"]:
        s.facilities.append({"kind": kind, "recipe": recipe, "level": level})
    for _ in range(sc["steps"]):
        bs.produce(s, sc["dt"])
        bs.ship(s, sc["dt"])
    return {
        "name": sc["name"],
        "planet": sc["planet"],
        "dt": sc["dt"],
        "steps": sc["steps"],
        "belts": sc["belts"],
        "tree": dict(sc.get("tree", {})),
        "facilities": [{"kind": k, "recipe": r, "level": lv} for k, r, lv in sc["facilities"]],
        "expected": {
            "inventory": {k: v for k, v in s.inv.items() if abs(v) > 0},
            "credits": s.credits,
            "shipped_rocket": s.shipped["RocketPart"],
            "shipped_hull": s.shipped["HullPanel"],
            "shipped_cold_hull": s.shipped["ColdHullPanel"],
            "shipped_heat_rocket": s.shipped["HeatRocketPart"],
            "shipped_total": s.shipped_total,
            "parts_produced": s.parts_produced,
            "stock": stock_by_recipe(s),
        },
    }


if __name__ == "__main__":
    out = {
        "generator": "Tools/parity_scenario.py",
        "note": "balance_sim.py の produce/ship を港の強化 0 で回した結果。手で編集しない。",
        "scenarios": [run(sc) for sc in SCENARIOS],
    }
    json.dump(out, sys.stdout, ensure_ascii=False, indent=2, sort_keys=False)
    sys.stdout.write("\n")

#!/usr/bin/env python3
"""
惑星工場長 バランスシミュレーション (ヘッドレス検証用)

Assets/Scripts/Core の数値・ロジックを Python に写したミラー。
「プレイヤーモデル」を入れて最初の脱出までの時間を測る。
C# 側が正で、ここの定数は C# と一致させること。

プレイヤーモデル (標準プレイヤー):
- 1日3回 x 20分 のアクティブセッション (計1時間/日)
- セッション中は 2タップ/秒 で鉄鉱脈を手掘りし、買い物をする
- セッション外はオフライン効率 50% で生産だけ進む
- 買い物は固定の優先順位ポリシー (下の bot_buy)
"""
import math

# ---- 資源定義 (ResourceCatalog.cs のミラー) ----
# id: (tier, sell_price, recipe{input: n}, output_count)
R = {
    "IronOre": ("Raw", 1, {}, 1), "CopperOre": ("Raw", 1, {}, 1), "Coal": ("Raw", 1, {}, 1),
    "Quartz": ("Raw", 2, {}, 1), "CrudeOil": ("Raw", 2, {}, 1), "TitaniumOre": ("Raw", 4, {}, 1),
    "UraniumOre": ("Raw", 6, {}, 1), "IceWater": ("Raw", 1, {}, 1), "Bauxite": ("Raw", 2, {}, 1),
    "Iron": ("Material", 4, {"IronOre": 1}, 1), "Copper": ("Material", 4, {"CopperOre": 1}, 1),
    "Glass": ("Material", 7, {"Quartz": 2}, 1), "Plastic": ("Material", 7, {"CrudeOil": 2}, 1),
    "Steel": ("Material", 12, {"Iron": 2, "Coal": 1}, 1), "Aluminum": ("Material", 9, {"Bauxite": 2}, 1),
    "Silicon": ("Material", 9, {"Quartz": 1}, 1), "Titanium": ("Material", 16, {"TitaniumOre": 2}, 1),
    "Fuel": ("Material", 8, {"CrudeOil": 1, "Coal": 1}, 1),
    "IronPlate": ("Part", 9, {"Iron": 1}, 1), "Screw": ("Part", 5, {"Iron": 1}, 2),
    "Bolt": ("Part", 5, {"Iron": 1}, 2), "Spring": ("Part", 14, {"Steel": 1}, 1),
    "Pipe": ("Part", 16, {"Iron": 2}, 1), "Gear": ("Part", 17, {"Iron": 2}, 1),
    "Bearing": ("Part", 24, {"Steel": 1, "Iron": 1, "Spring": 1}, 1), "Wire": ("Part", 5, {"Copper": 1}, 3),
    "Coil": ("Part", 22, {"Wire": 2, "Iron": 1}, 1),
    "Motor": ("Part", 55, {"Coil": 1, "Gear": 1, "Iron": 1}, 1),
    "CircuitBoard": ("Part", 45, {"Silicon": 1, "Wire": 2, "Plastic": 1}, 1),
    "Chip": ("Part", 48, {"Silicon": 2, "Copper": 1, "IceWater": 1}, 1),
    "Sensor": ("Part", 85, {"Chip": 1, "Glass": 1, "Wire": 1}, 1),
    "Battery": ("Part", 30, {"Copper": 2, "Plastic": 1}, 1),
    "SolarPanel": ("Part", 70, {"Glass": 2, "Silicon": 1, "Wire": 1}, 1),
    "FuelTank": ("Part", 35, {"IronPlate": 2, "Pipe": 1}, 1),
    "IndustrialMachine": ("Product", 220, {"Motor": 1, "Gear": 2, "IronPlate": 2, "Screw": 4}, 1),
    "MiningDrone": ("Product", 300, {"Motor": 1, "Sensor": 1, "Battery": 1, "Aluminum": 1, "SolarPanel": 1}, 1),
    "RobotArm": ("Product", 380, {"Motor": 2, "Bearing": 1, "CircuitBoard": 1}, 1),
    "Generator": ("Product", 420, {"Coil": 2, "FuelTank": 1, "UraniumOre": 1}, 1),
    "RocketPart": ("Product", 600, {"Steel": 2, "FuelTank": 1, "Chip": 1, "Fuel": 2}, 1),
    "HullPanel": ("Product", 650, {"Titanium": 1, "Aluminum": 1, "IronPlate": 1, "Bolt": 4}, 1),
}
RATE = {"Raw": 0.5, "Material": 0.2, "Part": 0.1, "Product": 0.05}
MADE_BY = {}
for rid, (tier, *_rest) in R.items():
    MADE_BY[rid] = {"Raw": "Miner", "Material": "Smelter", "Part": "Processor", "Product": "Assembler"}[tier]
# 出荷は船の部品が最優先 (C# の ShipPriority と一致)
PRODUCT_ORDER = ["RocketPart", "HullPanel"] + [r for r, v in R.items() if v[0] == "Product" and r not in ("RocketPart", "HullPanel")]

BASE_COST = {"Miner": 60, "Smelter": 180, "Processor": 550, "Assembler": 8000, "Port": 300, "Belt": 15}
MANUAL_SELL_FACTOR = 0.25  # 手動売却はスクラップ買取 (C# の Economy.ManualSellFactor)
SHIP_NEED = 1500         # ロケット部品・船体パネル それぞれ (整備モデル込みで再調整)
ASSEMBLER_UNLOCK_PARTS = 500

UNLOCK_ORDER = ["Bauxite", "TitaniumOre", "IceWater", "CrudeOil", "UraniumOre"]

def vein_pool(planet, size):
    pool = ["IronOre", "CopperOre", "Coal", "Quartz"]
    pre = {0: 0, 1: 2}.get(planet, len(UNLOCK_ORDER))
    by_size = {5: 0, 6: 2, 7: 4}.get(size, len(UNLOCK_ORDER))
    for i in range(max(pre, by_size)):
        pool.append(UNLOCK_ORDER[i])
    return pool

class State:
    def __init__(self):
        self.inv = {k: 0.0 for k in R}
        self.credits = 0.0
        self.facilities = []  # {kind, recipe, level}
        self.grid = 5
        self.veins = ["IronOre", "CopperOre", "Coal", "Quartz", "IronOre"]  # 惑星0の初期鉱脈
        self.mined_veins = set()
        self.ports = 1  # 初期ポート (無料配置)
        self.tap_lv = 0
        self.multi_lv = 0
        self.total_taps = 0
        self.parts_produced = 0.0
        self.shipped = {"RocketPart": 0.0, "HullPanel": 0.0}
        self.shipped_total = 0.0

    def count(self, kind, recipe=None):
        return sum(1 for f in self.facilities if f["kind"] == kind and (recipe is None or f["recipe"] == recipe))

    def fac_cost(self, kind, recipe=None):
        # 価格上昇は「同じ設備・同じレシピ」の所有数で数える (C#側と一致)
        n = self.count(kind) if recipe is None else self.count(kind, recipe)
        return math.floor(BASE_COST[kind] * 1.9 ** n)

def grid_expand_cost(size):
    return math.floor(20000 * 3 ** (size - 5))

def tap_power_cost(lv):
    return math.floor(30 * 3 ** lv)

ADJ_FACTOR = 1.25  # 隣接ボーナスの平均見積もり (プレイヤーが平均1辺ぶん確保する想定)

def produce(s, dt):
    """FactorySim.Tick の生産部分 (需要比例配分)。dt は効率適用済みの秒数。"""
    producers = [f for f in s.facilities if f["recipe"]]
    producers.sort(key=lambda f: (-list(RATE).index(R[f["recipe"]][0]) if False else 0, ))
    # Tier降順 (Product > Part > Material > Raw)
    tier_rank = {"Product": 3, "Part": 2, "Material": 1, "Raw": 0}
    producers.sort(key=lambda f: -tier_rank[R[f["recipe"]][0]])
    wants, demand = {}, {}
    for i, f in enumerate(producers):
        tier, _p, recipe, _o = R[f["recipe"]]
        want = RATE[tier] * f["level"] * ADJ_FACTOR * dt
        wants[i] = want
        for inp, n in recipe.items():
            demand[inp] = demand.get(inp, 0.0) + n * want
    ratio = {k: min(1.0, s.inv[k] / v) if v > 0 else 1.0 for k, v in demand.items()}
    for i, f in enumerate(producers):
        tier, _p, recipe, out = R[f["recipe"]]
        cycles = wants[i]
        for inp in recipe:
            cycles = min(cycles, wants[i] * ratio.get(inp, 1.0))
        if cycles <= 0:
            continue
        for inp, n in recipe.items():
            s.inv[inp] -= n * cycles
        made = out * cycles
        s.inv[f["recipe"]] += made
        if tier == "Part":
            s.parts_produced += made

def ship(s, dt):
    budget = s.ports * 0.5 * dt
    for rid in PRODUCT_ORDER:
        have = s.inv[rid]
        if have <= 0 or budget <= 0:
            continue
        amt = min(have, budget)
        s.inv[rid] -= amt
        s.credits += amt * R[rid][1]
        s.shipped_total += amt
        if rid in s.shipped:
            s.shipped[rid] += amt
        budget -= amt

# ---- プレイヤーポリシー ----
# 生産チェーンの目標設備数 (スケール段階で増える)
CHAIN = ["Iron", "Copper", "Glass", "Silicon", "Steel", "Aluminum", "Titanium", "Fuel", "Plastic",
         "IronPlate", "Screw", "Bolt", "Spring", "Pipe", "Gear", "Wire", "Coil", "Motor",
         "CircuitBoard", "Chip", "Sensor", "Battery", "SolarPanel", "FuelTank", "Bearing",
         "IndustrialMachine", "RocketPart", "HullPanel"]

def raw_available(s, rid):
    """その資源 (の原料) が現在の鉱脈プールで手に入るか"""
    pool = vein_pool(0, s.grid)
    seen, stack = set(), [rid]
    while stack:
        cur = stack.pop()
        if cur in seen:
            continue
        seen.add(cur)
        if R[cur][0] == "Raw" and cur not in pool:
            return False
        stack.extend(R[cur][2].keys())
    return True

def bot_buy(s, scale):
    """1回の買い物判定。買えたら True。"""
    # 1) 鉱脈に採掘機
    for vi, vres in enumerate(s.veins):
        if vi not in s.mined_veins and s.credits >= s.fac_cost("Miner", vres):
            s.credits -= s.fac_cost("Miner", vres)
            s.facilities.append({"kind": "Miner", "recipe": vres, "level": 1})
            s.mined_veins.add(vi)
            return True
    # 2) タップ強化 (序盤のみ)
    if s.tap_lv < 6 and s.credits >= tap_power_cost(s.tap_lv):
        s.credits -= tap_power_cost(s.tap_lv)
        s.tap_lv += 1
        return True
    # 3) グリッド拡張 (次の原料が必要で、買えるなら)
    if s.grid < 8:
        need_expand = any(not raw_available(s, r) for r in ("Chip", "Fuel", "Titanium"))
        if need_expand and s.credits >= grid_expand_cost(s.grid):
            s.credits -= grid_expand_cost(s.grid)
            s.grid += 1
            pool = vein_pool(0, s.grid)
            for res in pool:
                if res not in s.veins:
                    s.veins.append(res)  # 拡張で新規鉱脈が1つずつ出る想定
            return True
    # 4) チェーン設備 (目標数まで)
    for rid in CHAIN:
        if not raw_available(s, rid):
            continue
        kind = MADE_BY[rid]
        if kind == "Miner":
            continue
        if kind == "Assembler" and s.parts_produced < ASSEMBLER_UNLOCK_PARTS:
            continue
        want = scale if R[rid][0] in ("Material", "Part") else max(1, scale - 1)
        if rid in ("RocketPart", "HullPanel"):
            want = max(1, scale - 1)
        cost = s.fac_cost(kind, rid)
        if s.count(kind, rid) < want and s.credits >= cost:
            s.credits -= cost
            s.facilities.append({"kind": kind, "recipe": rid, "level": 1})
            return True
    # 5) 設備レベル強化 (安い順: 採掘機 -> 組立機)
    for kind in ("Miner", "Assembler", "Processor", "Smelter"):
        for f in s.facilities:
            if f["kind"] != kind:
                continue
            cost = math.floor(BASE_COST[kind] * 2 ** f["level"])
            if s.credits >= cost * 3:  # 手元に余裕があるときだけ
                s.credits -= cost
                f["level"] += 1
                return True
    # 6) ポート追加 (出荷が詰まっているとき)
    if s.inv["RocketPart"] + s.inv["HullPanel"] > 20 and s.credits >= s.fac_cost("Port"):
        s.credits -= s.fac_cost("Port")
        s.ports += 1
        return True
    return False

def sell_surplus(s, buffer=100):
    """余剰の原料・素材をスクラップ買取 (売値x0.25) で資金にする。"""
    for rid, (tier, price, _r, _o) in R.items():
        if tier in ("Raw", "Material") and s.inv[rid] > buffer:
            sell = s.inv[rid] - buffer
            s.inv[rid] -= sell
            s.credits += sell * price * MANUAL_SELL_FACTOR

def run(days=5.0, sessions_per_day=3, session_minutes=20, verbose=True):
    s = State()
    dt = 10.0
    day_len = 86400.0
    session_len = session_minutes * 60
    gap = day_len / sessions_per_day
    t = 0.0
    end = days * day_len
    scale = 1
    escape_t = None
    milestones = {}
    maintained = 0.0  # 整備の残り時間 (ボットはセッション中に全設備を整備する想定)
    while t < end:
        in_session = (t % gap) < session_len
        if in_session:
            eff = 1.0
            maintained = 8 * 3600.0  # セッション中に上限まで整備する
        elif maintained > 0:
            eff = 0.75  # 整備済み設備のオフライン効率
            maintained -= dt
        else:
            eff = 0.5
        produce(s, dt * eff)
        ship(s, dt * eff)
        if in_session:
            # タップ: 2回/秒、期待値 (コンボ平均x1.5, クリティカル期待値x1.45)
            taps = 2.0 * dt
            s.total_taps += taps
            power = (1 + s.tap_lv) * (1 + s.multi_lv)
            s.inv["IronOre"] += taps * power * 1.5 * 1.45
            # マルチタップ解放
            for lv, req in [(1, 500), (2, 2500), (3, 10000), (4, 40000)]:
                if s.total_taps >= req and s.multi_lv < lv:
                    cost = math.floor(250 * 6 ** (lv - 1))
                    if s.credits >= cost:
                        s.credits -= cost
                        s.multi_lv = lv
            # 余剰を売ってから買い物を数回試す
            sell_surplus(s)
            for _ in range(5):
                if not bot_buy(s, scale):
                    break
            # スケール段階: 両製品の組立機が揃ったらチェーンを太くする
            if s.count("Assembler", "RocketPart") >= scale and s.count("Assembler", "HullPanel") >= scale:
                scale += 1
        if "assembler_unlock" not in milestones and s.parts_produced >= ASSEMBLER_UNLOCK_PARTS:
            milestones["assembler_unlock"] = t
        if "grid6" not in milestones and s.grid >= 6:
            milestones["grid6"] = t
        if "grid7" not in milestones and s.grid >= 7:
            milestones["grid7"] = t
        if "grid8" not in milestones and s.grid >= 8:
            milestones["grid8"] = t
        if s.shipped["RocketPart"] >= SHIP_NEED and s.shipped["HullPanel"] >= SHIP_NEED:
            escape_t = t
            break
        t += dt
    if verbose:
        def h(sec):
            return f"{sec/3600:.1f}h"
        print(f"--- 結果 (セッション {sessions_per_day}回/日 x {session_minutes}分) ---")
        for k, v in milestones.items():
            print(f"  {k}: {h(v)}")
        print(f"  出荷: ロケット部品 {s.shipped['RocketPart']:.0f}/{SHIP_NEED}, 船体パネル {s.shipped['HullPanel']:.0f}/{SHIP_NEED}")
        print(f"  クレジット残高: {s.credits:,.0f}, 設備数: {len(s.facilities)}, グリッド: {s.grid}x{s.grid}")
        print(f"  脱出: {h(escape_t) if escape_t else '未達 (' + h(end) + ' 時点)'}")
    return escape_t

if __name__ == "__main__":
    run()
    run(sessions_per_day=6, session_minutes=20)  # ヘビープレイヤー (2時間/日)

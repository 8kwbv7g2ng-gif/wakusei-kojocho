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
    # 惑星専用の船部品 (C# の ResourceId 末尾と同じ順)
    "ColdHullPanel": ("Product", 650, {"IceWater": 2, "Aluminum": 1, "IronPlate": 2, "Bolt": 2}, 1),
    "HeatRocketPart": ("Product", 600, {"Titanium": 1, "Steel": 1, "FuelTank": 1, "Chip": 1, "Fuel": 2}, 1),
}
RATE = {"Raw": 0.5, "Material": 0.2, "Part": 0.1, "Product": 0.05}
MADE_BY = {}
for rid, (tier, *_rest) in R.items():
    MADE_BY[rid] = {"Raw": "Miner", "Material": "Smelter", "Part": "Processor", "Product": "Assembler"}[tier]
# カタログ順 (= C# の ResourceId の値の順)。出荷の同順位はこの順で決める
CATALOG_INDEX = {rid: i for i, rid in enumerate(R)}
PRODUCTS = [r for r, v in R.items() if v[0] == "Product"]
SHIP_PARTS = ("RocketPart", "HullPanel", "ColdHullPanel", "HeatRocketPart")
EXCLUSIVE_SHARE = 0.3  # 惑星専用部品が受け持つ割合 (C# の FactorySim.ExclusivePartShare)
# False にすると惑星専用部品なし (分割前の仕様) で回す。--compare の比較用
EXCLUSIVE_PARTS = True

BASE_COST = {"Miner": 60, "Smelter": 180, "Processor": 550, "Assembler": 8000, "Port": 300, "Belt": 15}
MANUAL_SELL_FACTOR = 0.25  # 手動売却はスクラップ買取 (C# の Economy.ManualSellFactor)
SHIP_NEED = 1300         # ロケット側・船体側 それぞれの総数 (現実的な時刻モデルで再調整)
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
        self.shipped = {p: 0.0 for p in SHIP_PARTS}
        self.shipped_total = 0.0
        self.planet = 0
        self.tree = {}  # 開拓ツリー: node id -> level
        self.free_left = 0

    def count(self, kind, recipe=None):
        return sum(1 for f in self.facilities if f["kind"] == kind and (recipe is None or f["recipe"] == recipe))

    def fac_cost(self, kind, recipe=None):
        # 価格上昇は「同じ設備・同じレシピ」の所有数で数える (C#側と一致)
        n = self.count(kind) if recipe is None else self.count(kind, recipe)
        return math.floor(BASE_COST[kind] * 1.9 ** n)

PLANET_MOD = {1: {"Miner": 1.5, "Smelter": 0.8}, 2: {"Smelter": 1.5, "Miner": 0.7}}

def ship_need(planet, tree=None):
    mult = 0.96 ** (tree or {}).get("ship_optimization", 0)
    return SHIP_NEED * 1.2 ** planet * mult

def exclusive_hull_part(planet):
    """C# の PlanetSetup.ExclusiveHullPart: 1 グレイシアと 3 テンペスト以降。"""
    if not EXCLUSIVE_PARTS:
        return None
    return "ColdHullPanel" if planet == 1 or planet >= 3 else None

def exclusive_rocket_part(planet):
    """C# の PlanetSetup.ExclusiveRocketPart: 2 ヴォルカン以降。"""
    if not EXCLUSIVE_PARTS:
        return None
    return "HeatRocketPart" if planet >= 2 else None

def recipe_available(planet, rid):
    """C# の PlanetSetup.IsRecipeAvailable: 惑星専用部品はそれを必要とする惑星でだけ作れる。"""
    if rid == "ColdHullPanel":
        return exclusive_hull_part(planet) == rid
    if rid == "HeatRocketPart":
        return exclusive_rocket_part(planet) == rid
    return True

def ship_breakdown(s):
    """C# の FactorySim.ShipRequirementBreakdown: [(部品, 必要数), ...]。総数は ship_need のまま分ける。"""
    need = ship_need(s.planet, s.tree)
    out = []
    for standard, exclusive in (("RocketPart", exclusive_rocket_part(s.planet)),
                                ("HullPanel", exclusive_hull_part(s.planet))):
        if exclusive is None:
            out.append((standard, need))
        else:
            ex = math.floor(need * EXCLUSIVE_SHARE + 0.5)  # 専用部品は整数に丸め、残りを従来の部品へ
            out.append((standard, need - ex))
            out.append((exclusive, ex))
    return out

def can_escape(s):
    return all(s.shipped[p] >= n for p, n in ship_breakdown(s))

def start_level(s, kind):
    """開拓ツリー「熟練工」: 採掘機・精錬炉が Lv2 で建つ。"""
    return 2 if kind in ("Miner", "Smelter") and s.tree.get("skilled_workers") else 1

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
        mod = PLANET_MOD.get(s.planet, {}).get(f["kind"], 1.0)
        pr = (1 + 0.25 * s.tree.get("product_rate", 0)) if tier == "Product" else 1.0
        want = RATE[tier] * f["level"] * ADJ_FACTOR * mod * pr * dt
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

def ship_order(s):
    """C# の ShipProducts の並び: 未完成の船の部品 (進捗率の低い順) -> それ以外 (カタログ順)。"""
    pending = {p: s.shipped[p] / n for p, n in ship_breakdown(s) if s.shipped[p] < n}
    return sorted(PRODUCTS, key=lambda r: (0, pending[r], CATALOG_INDEX[r]) if r in pending else (1, 0, CATALOG_INDEX[r]))

def ship(s, dt):
    budget = s.ports * 0.5 * dt
    for rid in ship_order(s):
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
         "IndustrialMachine", "RocketPart", "HullPanel", "HeatRocketPart", "ColdHullPanel"]

def raw_available(s, rid):
    """その資源 (の原料) が現在の鉱脈プールで手に入るか"""
    pool = vein_pool(s.planet, s.grid)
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
        cost = 0 if s.free_left > 0 else s.fac_cost("Miner", vres)
        if vi not in s.mined_veins and s.credits >= cost:
            s.credits -= cost
            if cost == 0 and s.free_left > 0:
                s.free_left -= 1
            s.facilities.append({"kind": "Miner", "recipe": vres, "level": start_level(s, "Miner")})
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
            pool = vein_pool(s.planet, s.grid)
            for res in pool:
                if res not in s.veins:
                    s.veins.append(res)  # 拡張で新規鉱脈が1つずつ出る想定
            return True
    # 4) チェーン設備 (目標数まで)
    for rid in CHAIN:
        if not recipe_available(s.planet, rid) or not raw_available(s, rid):
            continue
        kind = MADE_BY[rid]
        if kind == "Miner":
            continue
        if kind == "Assembler" and s.parts_produced < ASSEMBLER_UNLOCK_PARTS:
            continue
        want = scale if R[rid][0] in ("Material", "Part") else max(1, scale - 1)
        if rid in SHIP_PARTS:
            want = max(1, scale - 1)
        cost = 0 if s.free_left > 0 else s.fac_cost(kind, rid)
        if s.count(kind, rid) < want and s.credits >= cost:
            s.credits -= cost
            if cost == 0 and s.free_left > 0:
                s.free_left -= 1
            s.facilities.append({"kind": kind, "recipe": rid, "level": start_level(s, kind)})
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
    if sum(s.inv[p] for p in SHIP_PARTS) > 20 and s.credits >= s.fac_cost("Port"):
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

TREE_COSTS = {
    "start_credits": [20], "blueprint_carryover": [40],
    "offline_efficiency": [20, 40, 80], "offline_cap": [40, 80],
    "product_rate": [40, 80], "skilled_workers": [40],
    "ship_optimization": [100, 160, 256, 410, 655, 1049, 1678, 2684, 4295, 6872],
}
# ツリーの自動購入方針 (製品レートと自律制御を優先する買い方)
BUY_ORDER = ["product_rate", "offline_efficiency", "product_rate",
             "skilled_workers", "offline_efficiency", "offline_efficiency",
             "blueprint_carryover", "start_credits", "offline_cap", "offline_cap",
             "ship_optimization", "ship_optimization", "ship_optimization",
             "ship_optimization", "ship_optimization", "ship_optimization",
             "ship_optimization", "ship_optimization", "ship_optimization",
             "ship_optimization"]

def buy_tree(s, frontier):
    """開拓データを BUY_ORDER の順に使ってツリーを買う。使った額を引いた残りを返す。"""
    for node in BUY_ORDER:
        lv = s.tree.get(node, 0)
        costs = TREE_COSTS[node]
        if lv < len(costs) and frontier >= costs[lv]:
            frontier -= costs[lv]
            s.tree[node] = lv + 1
    return frontier

def reset_for_planet(s, planet):
    """脱出後のリセット (C# の Escape と一致: タップ強化・ツリーは持ち越し)。"""
    s.planet = planet
    s.inv = {k: 0.0 for k in R}
    s.facilities = []
    s.mined_veins = set()
    s.ports = 1
    s.shipped = {p: 0.0 for p in SHIP_PARTS}
    s.shipped_total = 0.0
    s.credits = 20000.0 if s.tree.get("start_credits") else 0.0
    s.grid = 5
    s.free_left = 12 if s.tree.get("blueprint_carryover") else 0
    pool = vein_pool(planet, s.grid)
    count = max(5 + planet, len(pool))
    s.veins = list(pool) + [pool[i % len(pool)] for i in range(count - len(pool))]

# 現実的なセッション時刻 (分: 0時起点)。標準は朝・昼・夜、ヘビーは6回
SCHEDULES = {
    "standard": [8 * 60, 12 * 60 + 30, 21 * 60],
    "heavy": [7 * 60, 9 * 60 + 30, 12 * 60 + 30, 15 * 60, 18 * 60 + 30, 21 * 60 + 30],
}

def run_planet(s, schedule, session_minutes=20, max_days=6.0):
    """1惑星ぶんを回し、脱出までの秒数を返す (未達は None)。"""
    dt = 10.0
    day_len = 86400.0
    session_len = session_minutes * 60
    t = 0.0
    end = max_days * day_len
    scale = 1
    maintained = 0.0
    offline_elapsed = 0.0
    base_eff = 0.5 + 0.1 * s.tree.get("offline_efficiency", 0)
    maint_eff = min(1.0, base_eff + 0.25)
    maint_cap = (11 + 2 * s.tree.get("offline_cap", 0)) * 3600.0
    offline_cap = (11 + 2 * s.tree.get("offline_cap", 0)) * 3600.0
    while t < end:
        tod = t % day_len
        in_session = any(st * 60 <= tod < st * 60 + session_len for st in schedule)
        if in_session:
            offline_elapsed = 0.0
            maintained = maint_cap  # セッション中に全設備を整備 (1タップ満タン前提)
            eff = 1.0
        else:
            offline_elapsed += dt
            if offline_elapsed > offline_cap:
                eff = 0.0  # オフライン上限を超えた分は進まない
            elif maintained > 0:
                eff = maint_eff
                maintained -= dt
            else:
                eff = base_eff
        if eff > 0:
            produce(s, dt * eff)
            ship(s, dt * eff)
        if in_session:
            taps = 2.0 * dt
            s.total_taps += taps
            power = (1 + s.tap_lv) * (1 + s.multi_lv)
            s.inv["IronOre"] += taps * power * 1.5 * 1.45
            for lv, req in [(1, 500), (2, 2500), (3, 10000), (4, 40000)]:
                if s.total_taps >= req and s.multi_lv < lv:
                    cost = math.floor(250 * 6 ** (lv - 1))
                    if s.credits >= cost:
                        s.credits -= cost
                        s.multi_lv = lv
            sell_surplus(s)
            for _ in range(5):
                if not bot_buy(s, scale):
                    break
            if s.count("Assembler", "RocketPart") >= scale and s.count("Assembler", "HullPanel") >= scale:
                scale += 1
        if can_escape(s):
            return t
        t += dt
    return None

def run_campaign(kind="standard", planets=4, quiet=False):
    """複数惑星の連続実行。ツリーは惑星の合間に自動で買う。惑星ごとの脱出時間 (時間) のリストを返す。"""
    s = State()
    frontier = 0.0
    total = 0.0
    hours = []
    if not quiet:
        print(f"=== キャンペーン ({kind}: 現実的な時刻, 整備あり) ===")
    for p in range(planets):
        if p > 0:
            reset_for_planet(s, p)
        t = run_planet(s, SCHEDULES[kind])
        if t is None:
            if not quiet:
                print(f"  惑星{p}: 未達")
            hours.append(None)
            break
        gain = math.floor(math.sqrt(s.shipped_total) * 2)
        frontier += gain
        frontier = buy_tree(s, frontier)
        total += t
        hours.append(t / 3600)
        if not quiet:
            print(f"  惑星{p}: 脱出 {t/3600:.1f}h (累計 {total/3600:.1f}h), 開拓データ +{gain:.0f} (残 {frontier:.0f}), ツリー {s.tree}")
    return hours

def compare(planets=4):
    """惑星専用部品の有無で脱出時間を比べる (必要数の分割の影響確認用)。"""
    global EXCLUSIVE_PARTS
    print("=== 惑星専用部品 なし(分割前) / あり(分割後) の脱出時間 ===")
    for kind in SCHEDULES:
        EXCLUSIVE_PARTS = False
        before = run_campaign(kind, planets, quiet=True)
        EXCLUSIVE_PARTS = True
        after = run_campaign(kind, planets, quiet=True)
        for p, (b, a) in enumerate(zip(before, after)):
            if b is None or a is None:
                print(f"  {kind:8s} 惑星{p}: 分割前 {b} / 分割後 {a} (未達あり)")
                continue
            print(f"  {kind:8s} 惑星{p}: 分割前 {b:5.1f}h  分割後 {a:5.1f}h  ({(a / b - 1) * 100:+.0f}%)")

if __name__ == "__main__":
    import sys
    if "--compare" in sys.argv:
        compare()
    else:
        run_campaign("standard")
        run_campaign("heavy")

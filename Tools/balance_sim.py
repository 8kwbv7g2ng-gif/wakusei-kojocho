#!/usr/bin/env python3
"""
惑星工場長 バランスシミュレーション (ヘッドレス検証用)

Assets/Scripts/Core の数値・ロジックを Python に写したミラー。
「プレイヤーモデル」を入れて最初の脱出までの時間を測る。
C# 側が正で、ここの定数は C# と一致させること。

プレイヤーモデル (標準プレイヤー):
- 1日3回 x 20分 のアクティブセッション (計1時間/日)。ヘビーは6回
- セッション中は 2タップ/秒 で鉄鉱脈を手掘りし、買い物をする
- セッション外はオフライン効率 50% で生産だけ進む
- 買い物は「稼働率とボトルネックを見る中級プレイヤー」(下の bot_buy / chase)
- 設備はグリッドのマスに収まる分だけ置ける (足りなければグリッドを広げる)
- 脱出はボタン操作なのでセッション中にだけ起き、次の惑星はそのセッションの続きから始まる

使い方:
  python3 balance_sim.py            キャンペーン (標準/ヘビー, 4惑星) のログ
  python3 balance_sim.py --report   惑星0〜5 の脱出時間・組立機の数と稼働率・ツリーの表
  python3 balance_sim.py --options  判断材料 A/B/C (必要数の伸び・開拓データ・最適化) の試算表
  python3 balance_sim.py --compare  惑星専用部品の有無の比較
  python3 balance_sim.py --stock    収取場所 (第3弾) の有無・上限・ベルトの価格の比較
  python3 balance_sim.py --tree     アップグレードのツリー化 (第4弾): 前提条件と新しいノードの買い方の比較
  python3 balance_sim.py --quests   依頼とチャレンジ (第5弾) の有無で脱出時間を比べる
"""
import math
import random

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
# Raw はフェーズ1で 0.5 → 1.0。フェーズ2で隣接ボーナスを廃止し、その平均 (+25%) を素材・部品・製品の基礎レートに織り込んだ
RATE = {"Raw": 1.0, "Material": 0.25, "Part": 0.125, "Product": 0.0625}

# ---- タップと自動採取のつまみ (既定値 = C# の現行値。--phase1 で変更前後を比べる) ----
TAP_COMBO_AVG = 1.0   # 連打中のコンボ倍率の平均 (フェーズ1でコンボ廃止 = 1.0。廃止前は 1.5)
TAP_POWER_STEP = 0.5  # タップ強化 1Lv あたりのタップ量 (TapSystem.TapPowerPerLevel。フェーズ1で 1.0 → 0.5)
TAPS_PER_SEC = 2.0    # 標準プレイヤーの採掘の速さ (ピッケル Lv0。ピッケルの段階で pickaxe_speed まで上がる)
PICKAXE_MAX = 6       # ピッケルの最終段階 (ドリル)
PICKAXE_SPEED_STEP = 0.25  # ピッケル 1段ごとの振る速さ (回/秒)。TapSystem.PickaxeSwingsPerSecond

def pickaxe_speed(lv):
    return TAPS_PER_SEC + PICKAXE_SPEED_STEP * min(lv, PICKAXE_MAX)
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

BASE_COST = {"Miner": 60, "Smelter": 180, "Processor": 550, "Assembler": 8000}
MANUAL_SELL_FACTOR = 0.25  # 手動売却はスクラップ買取 (C# の Economy.ManualSellFactor)
SHIP_NEED = 16000        # ロケット側・船体側 それぞれの総数 (惑星0の脱出 2〜3日。PR #7 の新ボットで探索)
ASSEMBLER_UNLOCK_PARTS = 500

# ---- 鉱石の解放 (C# の OreUnlock のミラー。フェーズ2) ----
# 最初は鉄鉱石だけ。解放の順番は原料カタログの並び (ウラン鉱石は船に使わないので最後へ回す)
ORE_ORDER = ["IronOre", "CopperOre", "Coal", "Quartz", "CrudeOil", "TitaniumOre", "IceWater", "Bauxite", "UraniumOre"]
UNLOCK_COST = [100, 400, 1500, 6000, 20000, 50000, 100000, 200000]  # ORE_ORDER[i+1] を解放する価格
FIRST_VEINS = 3        # 最初のフィールドの鉄鉱脈の数
VEINS_PER_UNLOCK = 2   # 解放でフィールドに出る新しい鉱石の鉱脈の数
STAGE_SLOTS = 64       # 精錬・加工・組立のステージのマス数 (8x8)

def pre_unlocked(planet):
    """惑星の開始時点で解放済みの鉱石の数 (惑星1は6種、惑星2以降はウラン以外の8種)。"""
    return {0: 1, 1: 6}.get(planet, 8)

def vein_pool(planet, unlocked):
    return ORE_ORDER[:unlocked]

def unlock_cost(unlocked):
    """次の鉱石の解放価格 (unlocked = いま解放済みの種類数)。全部解放済みなら None。"""
    return UNLOCK_COST[unlocked - 1] if unlocked < len(ORE_ORDER) else None

def port_cost(lv):
    return math.floor(300 * 1.9 ** lv)

class State:
    def __init__(self):
        self.inv = {k: 0.0 for k in R}
        self.credits = 0.0
        self.facilities = []  # {kind, recipe, level}
        self.unlocked = 1  # 解放済みの鉱石の数 (ORE_ORDER の先頭から)
        self.veins = ["IronOre"] * FIRST_VEINS  # 惑星0の初期鉱脈
        self.mined_veins = set()
        self.port_lv = 0  # 出荷ポート強化 (ポートは中央に1つ固定)
        self.belts = False  # ベルト輸送を解放したか (惑星ごと)
        self.belts_at = None  # 解放した時刻 (秒。集計用)
        self.tap_lv = 0
        self.multi_lv = 0
        self.total_taps = 0
        self.parts_produced = 0.0
        self.shipped = {p: 0.0 for p in SHIP_PARTS}
        self.shipped_total = 0.0
        self.planet = 0
        self.tree = {}  # 開拓ツリー: node id -> level
        self.free_left = 0
        self.util_acc = {}  # recipe -> [実生産サイクル, 目標サイクル] (惑星ごとの稼働率集計)
        self.bought = {}    # kind -> その惑星で置いた基数
        self.auto_raw = 0.0  # 採掘機が掘った原料の累計 (序盤の収入比較用)
        self.tap_raw = 0.0   # 手掘りの累計
        self.active_t = 0.0  # セッション中の累計秒
        self.early = None    # 最初のアクティブ30分の (自動, 手掘り)
        self.ptree = {}      # 第4弾のノード: 路線名 -> 段 (惑星ごと)
        self.tree_log = []   # (時刻, 路線名, 段) 集計用
        self.buy_log = []    # (時刻, 何を) 序盤の動線の集計用
        # 第5弾: 依頼とチャレンジ (Quests.cs)
        self.quests = []        # [{kind, target, amount, progress, reward}] (惑星ごと)
        self.quest_cd = 0.0     # 「見送る」のクールタイムの残り秒
        self.quest_serial = 0
        self.quests_done = 0    # 達成した依頼の通算
        self.quest_credits = 0.0  # 依頼の報酬の合計 (集計用。惑星ごと)
        self.collects = 0       # 収取場所から受け取った回数の通算
        self.belt_delivered = False
        self.shipped_all = 0.0  # 製品の出荷の通算 (脱出しても減らない)
        self.ch_reached = set()
        self.ch_claimed = set()
        self.ch_credits = 0.0   # チャレンジの報酬の合計 (集計用。通算)
        self.frontier_bonus = 0.0  # チャレンジの開拓データ (脱出のときに足す)

    def count(self, kind, recipe=None):
        return sum(1 for f in self.facilities if f["kind"] == kind and (recipe is None or f["recipe"] == recipe))

    def fac_cost(self, kind, recipe=None):
        # 価格上昇は「同じ設備・同じレシピ」の所有数で数える (C#側と一致)
        n = self.count(kind) if recipe is None else self.count(kind, recipe)
        return math.floor(BASE_COST[kind] * 1.9 ** n)

PLANET_MOD = {1: {"Miner": 1.5, "Smelter": 0.8}, 2: {"Smelter": 1.5, "Miner": 0.7}}

# ---- 判断用のつまみ (既定値 = C# の現行値。--options で A/B/C の影響を試算する) ----
LATE_GROWTH = 1.2        # 惑星4以降の必要数の伸び (案A: 1.1)
FRONTIER_PLANET_BONUS = 0.0  # 開拓データ獲得に掛ける (1 + この値 x 惑星番号) (案B: 0.25 など)
SHIP_OPT_RATE = 0.96     # 船体設計の最適化 1Lv あたりの必要数倍率 (案C: 0.94)

def ship_need(planet, tree=None):
    mult = SHIP_OPT_RATE ** (tree or {}).get("ship_optimization", 0)
    growth = 1.2 ** min(planet, 3) * LATE_GROWTH ** max(0, planet - 3)
    return SHIP_NEED * growth * mult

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

def tap_power_cost(lv):
    return math.floor(30 * 3 ** lv)

ADJ_FACTOR = 1.0  # フェーズ2で隣接ボーナスは廃止 (平均の +25% は RATE に織り込み済み)

# ---- 収取場所 (第3弾: Collection.cs / Belts.cs のミラー) ----
# 精錬・加工・組立の設備は、作った物をマスの収取場所 (f["stock"]) に貯める。上限 (stock_cap) で止まる。
# ベルト輸送を解放してベルトでつないだ設備は、従来どおり在庫に直接入る (シムでは解放後は全部つないだとみなす)。
STOCK_ON = True             # False で第3弾より前 (全部が在庫に直接入る) と比べる
STOCK_CAP_SECONDS = 1800.0  # 上限 = Lv1 の素の生産レート x この秒数 x Lv (Collection.CapSeconds)
STOCK_MIN_CAP = 10.0        # 上限の最小値 (Collection.MinCap)
BELT_UNLOCK_COST = 20000.0  # ベルト輸送の解放 (Belts.UnlockCost)
BELT_REQUIRES_PARTS = 500.0  # 解放の条件: 部品の累計生産数 (Belts.RequiredParts。組立機の解放と同じ)
BELT_COST = 30.0            # ベルト1マス (Belts.BeltCost)。シムでは設備1基につき1マス置くとみなす
COLLECT_EVERY = 60.0        # セッション中に受け取る間隔 (秒)。プレイヤーが画面を見てタップする頻度
STOCK_KINDS = ("Smelter", "Processor", "Assembler")

def stock_cap(f, s=None):
    tier, _p, _r, out = R[f["recipe"]]
    sec = STOCK_CAP_SECONDS + (TREE_NEW["logi_stock"][2] * tree_lv(s, "logi_stock") if s is not None else 0.0)
    return max(STOCK_MIN_CAP, math.ceil(out * RATE[tier] * f["level"] * sec))

# ---- アップグレードのツリー化 (第4弾: UpgradeTree.cs のミラー) ----
# 以前からあるアップグレードは価格も効果も同じ。ツリーで足された前提条件のうち、買う順番に効くもの:
#   マルチタップ x2 はピッケル1段目の後 / ベルト輸送は出荷ポートの強化 Lv1 の後
# (鉱石の解放は以前から順番どおり。★の強化はシムで扱わない)
TREE_PREREQS = True
# 第4弾で足したノード (惑星ごと。脱出で消える): 路線名 -> ([段ごとの価格], 前提 (路線名, 段) or None, 1段の効果量)
TREE_NEW = {
    "auto_miner":     ([2000, 12000], None, 0.10),             # 採掘機 (原料) の生産 +10%/段
    "bonus_gauge":    ([1500, 9000], None, 0.25),              # ごほうびゲージのたまる速さ +25%/段 (シムはブーストを扱わない)
    "bonus_maintain": ([4000, 20000], ("bonus_gauge", 1), 0.05),  # 整備した設備の留守中の効率 +5%/段
    "bonus_offline":  ([15000], ("bonus_maintain", 1), 0.05),     # 留守中の基本効率 +5%
    "logi_stock":     ([2500, 10000], ("port", 1), 900.0),       # 収取場所の上限 +15分ぶん/段
}
# 新しいノードの買い方: "none" (買わない) / "rich" (価格の2倍の資金があるときだけ) / "asap" (買えたらすぐ)
TREE_NEW_POLICY = "rich"
# 買う順番 (「rich」「asap」で上から見て、前提を満たして買えるものを1つ買う)
TREE_NEW_ORDER = ["auto_miner", "bonus_gauge", "bonus_maintain", "logi_stock", "auto_miner",
                  "bonus_maintain", "bonus_offline", "bonus_gauge", "logi_stock"]

def tree_lv(s, line):
    return s.ptree.get(line, 0) if s is not None else 0

def tree_prereq_met(s, line):
    req = TREE_NEW[line][1]
    if req is None:
        return True
    name, lv = req
    if name == "port":
        return s.port_lv >= lv
    return tree_lv(s, name) >= lv

def buy_new_tree_node(s):
    """第4弾のノードを TREE_NEW_ORDER の順に1つ買う。買えたら True。"""
    if TREE_NEW_POLICY == "none":
        return False
    seen = {}
    for line in TREE_NEW_ORDER:
        seen[line] = seen.get(line, 0) + 1
        lv = tree_lv(s, line)
        costs = TREE_NEW[line][0]
        if lv >= seen[line] or lv >= len(costs):
            continue  # この段は買ってある
        if not tree_prereq_met(s, line):
            continue
        cost = costs[lv]
        need = cost * (2.0 if TREE_NEW_POLICY == "rich" else 1.0)
        if s.credits >= need:
            s.credits -= cost
            s.ptree[line] = lv + 1
            s.tree_log.append((getattr(s, "clock_t", 0.0), line, lv + 1))
            return True
        return False  # 順番待ち (先のノードのために貯める)
    return False

def uses_stock(s, f):
    return STOCK_ON and f["kind"] in STOCK_KINDS and not s.belts

def collect_all(s):
    """全部の収取場所を受け取る (セッション中にプレイヤーがマスをタップする)。"""
    for f in s.facilities:
        st = f.get("stock", 0.0)
        if st > 0:
            s.inv[f["recipe"]] += st
            f["stock"] = 0.0
            s.collects += 1  # マス1つのタップ = 受け取り1回 (チャレンジ用)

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
        miner = (1 + TREE_NEW["auto_miner"][2] * tree_lv(s, "auto_miner")) if tier == "Raw" else 1.0  # ツリー「採掘機の増速」
        want = RATE[tier] * f["level"] * ADJ_FACTOR * mod * pr * miner * dt
        if uses_stock(s, f):
            # 収取場所の空きの分しか作らない (満杯なら止まる。材料も取らない)
            want = min(want, max(0.0, stock_cap(f, s) - f.get("stock", 0.0)) / R[f["recipe"]][3])
        wants[i] = want
        for inp, n in recipe.items():
            demand[inp] = demand.get(inp, 0.0) + n * want
    ratio = {k: min(1.0, s.inv[k] / v) if v > 0 else 1.0 for k, v in demand.items()}
    for i, f in enumerate(producers):
        tier, _p, recipe, out = R[f["recipe"]]
        cycles = wants[i]
        for inp in recipe:
            cycles = min(cycles, wants[i] * ratio.get(inp, 1.0))
        track_utilization(s, f, recipe, ratio, wants[i], cycles)
        if cycles <= 0:
            continue
        for inp, n in recipe.items():
            s.inv[inp] -= n * cycles
        made = out * cycles
        if QUESTS:
            quest_on_produced(s, f["recipe"], made)
        if uses_stock(s, f):
            f["stock"] = f.get("stock", 0.0) + made
        else:
            s.inv[f["recipe"]] += made
        if tier == "Raw":
            s.auto_raw += made
        if tier == "Part":
            s.parts_produced += made

UTIL_EMA = 0.05  # 稼働率の移動平均 (10秒 tick で約3〜4分の窓。プレイヤーが画面で見る「最近の稼働」)

def track_utilization(s, f, recipe, ratio, want, cycles):
    """設備の稼働率と律速入力を記録する (ボットの判断と集計用)。在庫の計算には触れない。
    ゲーム内の停止理由表示・ボトルネック追跡 (FactorySim.TraceBottleneck) をプレイヤーが見ている想定。"""
    if want <= 0:
        return
    u = cycles / want
    f["util"] = f.get("util", u) * (1 - UTIL_EMA) + u * UTIL_EMA
    f["age"] = f.get("age", 0) + 1
    f["bind"] = min(recipe, key=lambda k: ratio.get(k, 1.0)) if recipe and u < 0.999 else None
    acc = getattr(s, "util_acc", None)
    if acc is not None:
        a = acc.setdefault(f["recipe"], [0.0, 0.0])
        a[0] += cycles
        a[1] += want

def ship_order(s):
    """C# の ShipProducts の並び: 未完成の船の部品 (進捗率の低い順) -> それ以外 (カタログ順)。"""
    pending = {p: s.shipped[p] / n for p, n in ship_breakdown(s) if s.shipped[p] < n}
    return sorted(PRODUCTS, key=lambda r: (0, pending[r], CATALOG_INDEX[r]) if r in pending else (1, 0, CATALOG_INDEX[r]))

def ship(s, dt):
    budget = (1 + s.port_lv) * 0.5 * dt
    for rid in ship_order(s):
        have = s.inv[rid]
        if have <= 0 or budget <= 0:
            continue
        amt = min(have, budget)
        s.inv[rid] -= amt
        s.credits += amt * R[rid][1]
        s.shipped_total += amt
        s.shipped_all += amt
        if rid in s.shipped:
            s.shipped[rid] += amt
        budget -= amt


# ---- 依頼とチャレンジ (第5弾、Quests.cs のミラー) ----
# シムで写すのはクレジットと開拓データの報酬だけ (装飾品・ごほうびゲージはシムに無いので入れない)
QUESTS = True
QUEST_BOARD = 3
QUEST_BASE = 120.0
QUEST_GROWTH = 1.45
QUEST_MAX_LV = 12
QUEST_REWARD = (1.5, 2.5)
QUEST_REROLL_CD = 600.0
QUEST_CHECK_EVERY = 60.0  # セッション中に依頼ボードを見る間隔 (秒。受け取りと同じ頻度)
# 在庫が必要数のこの倍あれば納品する (1.0 = 足りたらすぐ)。納品の対象は原料・素材だけなので、すぐ渡しても
# 船のラインの部品は減らない (部品も対象だった最初の案では、ヘビーが合計 +6% 遅くなった。PR #48)
QUEST_DELIVER_SPARE = 1.0
# (id, 値の関数, 目標, クレジット, 開拓データ)。Challenges.All と同じ並び
CHALLENGES = [
    ("collect_10", lambda s: s.collects, 10, 500, 0),
    ("taps_1k", lambda s: s.total_taps, 1000, 1000, 0),
    ("products_100", lambda s: s.shipped_all, 100, 1500, 0),
    ("quests_10", lambda s: s.quests_done, 10, 3000, 0),
    ("ornaments_3", lambda s: 0, 3, 2000, 0),     # 装飾品はシムに無い
    ("belt_first", lambda s: 1 if s.belt_delivered else 0, 1, 3000, 0),
    ("collect_100", lambda s: s.collects, 100, 3000, 0),
    ("products_1k", lambda s: s.shipped_all, 1000, 5000, 0),
    ("taps_10k", lambda s: s.total_taps, 10000, 5000, 0),
    ("ship_25", lambda s: dev_rate(s) * 100, 25, 3000, 0),
    ("ship_50", lambda s: dev_rate(s) * 100, 50, 8000, 0),
    ("ship_75", lambda s: dev_rate(s) * 100, 75, 20000, 5),
    ("ornaments_10", lambda s: 0, 10, 0, 0),
    ("quests_50", lambda s: s.quests_done, 50, 15000, 0),
    ("products_10k", lambda s: s.shipped_all, 10000, 30000, 5),
]

def dev_rate(s):
    """C# の FactorySim.DevelopmentRate: 内訳の全項目の合算 (各項目は必要数で頭打ち)。"""
    done = total = 0.0
    for part, need in ship_breakdown(s):
        done += min(s.shipped[part], need)
        total += need
    return done / total if total > 0 else 0.0

def obtainable(s, rid):
    """C# の ResourceAvailability.IsObtainable。"""
    tier = R[rid][0]
    if tier == "Raw":
        return rid in ORE_ORDER[:s.unlocked]
    if not recipe_available(s.planet, rid):
        return False
    if MADE_BY[rid] == "Assembler" and s.parts_produced < ASSEMBLER_UNLOCK_PARTS:
        return False
    return all(obtainable(s, i) for i in R[rid][2])

def quest_level(s):
    l = s.planet + max(0, s.unlocked - 1) + (2 if s.parts_produced >= ASSEMBLER_UNLOCK_PARTS else 0) + (1 if s.belts else 0)
    return max(0, min(QUEST_MAX_LV, l))

def nice_amount(raw, mn):
    v = max(mn, raw)
    step = 1 if v <= 10 else 5 if v <= 50 else 10 if v <= 200 else 50
    return max(mn, round(v / step) * step)

def quest_allows(kind, tier):
    return tier in ("Raw", "Material") if kind == "deliver" else tier != "Raw"

def quest_candidates(s, kind):
    return [r for r in R if quest_allows(kind, R[r][0]) and obtainable(s, r)
            and not any(q["kind"] == kind and q["target"] == r for q in s.quests)]

def gen_quest(s):
    rng = random.Random(s.quest_serial * 7919 + s.planet * 104729 + 17)
    s.quest_serial += 1
    kind = "deliver" if rng.random() < 0.5 else "produce"
    cands = quest_candidates(s, kind)
    if not cands:
        kind = "produce" if kind == "deliver" else "deliver"
        cands = quest_candidates(s, kind)
    if not cands:
        return None
    target = cands[min(len(cands) - 1, int(rng.random() * len(cands)))]
    price = R[target][1]
    amount = nice_amount(QUEST_BASE * QUEST_GROWTH ** quest_level(s) / price, 1 if R[target][0] == "Product" else 5)
    factor = QUEST_REWARD[0] + (QUEST_REWARD[1] - QUEST_REWARD[0]) * rng.random()
    return {"kind": kind, "target": target, "amount": amount, "progress": 0.0,
            "reward": max(10, round(price * amount * factor / 10) * 10)}

def quest_on_produced(s, rid, made):
    for q in s.quests:
        if q["kind"] == "produce" and q["target"] == rid and q["progress"] < q["amount"]:
            q["progress"] = min(q["amount"], q["progress"] + made)

def quest_fill(s):
    while len(s.quests) < QUEST_BOARD:
        q = gen_quest(s)
        if q is None:
            break
        s.quests.append(q)

def quest_stuck(s, q):
    """標準プレイヤーが見送る依頼: いま作っていない物 (納品なら在庫も足りない)。"""
    if q["kind"] == "deliver" and s.inv[q["target"]] >= q["amount"] * QUEST_DELIVER_SPARE:
        return False
    if R[q["target"]][0] == "Raw":
        return q["target"] not in s.veins
    return s.count(MADE_BY[q["target"]], q["target"]) == 0

def quest_session(s):
    """セッション中に依頼ボードを見る: 生産の依頼は完了したら受け取り、納品は在庫があれば渡し、
    作っていない物の依頼はクールタイムが明けていれば見送る。チャレンジは達成したらすぐ受け取る。"""
    if not any(f["kind"] == "Smelter" for f in s.facilities) and s.planet == 0 and not s.quests:
        return  # チュートリアル (精錬まで) が終わるまで依頼ボードは開かない
    quest_fill(s)
    for i in range(len(s.quests)):
        q = s.quests[i]
        done = (q["kind"] == "produce" and q["progress"] >= q["amount"] - 1e-9) or \
               (q["kind"] == "deliver" and s.inv[q["target"]] >= q["amount"] * QUEST_DELIVER_SPARE - 1e-9)
        if done:
            if q["kind"] == "deliver":
                s.inv[q["target"]] -= q["amount"]
            s.credits += q["reward"]
            s.quest_credits += q["reward"]
            s.quests_done += 1
            nq = gen_quest(s)
            s.quests[i] = nq if nq is not None else q
        elif s.quest_cd <= 0 and quest_stuck(s, q):
            nq = gen_quest(s)
            if nq is not None:
                s.quests[i] = nq
                s.quest_cd = QUEST_REROLL_CD
    if STOCK_ON and s.belts and any(f["kind"] in STOCK_KINDS for f in s.facilities):
        s.belt_delivered = True
    for cid, val, target, cr, fd in CHALLENGES:
        if cid in s.ch_reached or val(s) < target - 1e-9:
            continue
        s.ch_reached.add(cid)
        s.ch_claimed.add(cid)
        s.credits += cr
        s.ch_credits += cr
        s.frontier_bonus += fd

# ---- プレイヤーポリシー (現実的な中級プレイヤー) ----
# 考え方:
# - ゲーム内で見える情報 (設備の稼働率・停止理由・ボトルネック追跡) だけで判断する。
# - 目標は「脱出に必要な船部品」。遅れている部品から順に、その組立機が
#     * ほぼフル稼働 (稼働率 >= BUSY_UTIL) なら、組立機そのものを増設 or レベル強化 (安い方)
#     * 入力不足で止まりがちなら、律速している入力の設備へ降りて同じ判断をくり返す
#   = 「組立機は材料ラインの供給が追いつく範囲で増やし、材料が詰まれば材料側を増やす」。
# - 変えたばかりの設備は稼働率が落ち着くまで (SETTLE_TICKS) 次の判断を待つ。
# - 欲しいものが買えないときは貯金する (無関係な買い物で浪費しない)。
# - フレーム単位の最適化はしない: 判断はセッション中の買い物タイミングだけ、
#   隣接ボーナスや配置の最適化もしない (ADJ_FACTOR の平均値のまま)。
BUSY_UTIL = 0.85      # これ以上なら「能力不足」と見て設備側を増やす
SETTLE_TICKS = 30     # 変更後に様子を見る tick 数 (10秒 tick で約5分)
INCOME_PRODUCT = "IndustrialMachine"  # 船部品がまだ作れない時期の稼ぎ頭
CHASE_DEPTH = 12      # TraceBottleneck と同じ深さ上限

def raw_available(s, rid):
    """その資源 (の原料) が現在の鉱脈プールで手に入るか"""
    pool = vein_pool(s.planet, s.unlocked)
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

def closure(rid):
    """rid を作るのに要る中間品 (原料を除く) を Tier の低い順で返す。"""
    seen, stack = set(), [rid]
    while stack:
        cur = stack.pop()
        if cur in seen or R[cur][0] == "Raw":
            continue
        seen.add(cur)
        stack.extend(R[cur][2].keys())
    order = {"Material": 0, "Part": 1, "Product": 2}
    return sorted(seen, key=lambda r: (order[R[r][0]], CATALOG_INDEX[r]))

def targets(s):
    """今追いかける製品: 未完了の船部品 (遅れている順)。まだ1つも作れない時期は稼ぎ用の製品。"""
    pending = []
    for part, need in ship_breakdown(s):
        if s.shipped[part] + s.inv[part] < need and raw_available(s, part):
            pending.append((s.shipped[part] / need, CATALOG_INDEX[part], part))
    out = [p for _r, _c, p in sorted(pending)]
    if not out and raw_available(s, INCOME_PRODUCT):
        out = [INCOME_PRODUCT]
    return out

def can_build(s, rid):
    kind = MADE_BY[rid]
    if kind == "Miner" or not recipe_available(s.planet, rid) or not raw_available(s, rid):
        return False
    return not (kind == "Assembler" and s.parts_produced < ASSEMBLER_UNLOCK_PARTS)

def add_cost(s, rid):
    """1基置くのに要る額。そのステージのマスが埋まっていれば置けない (None)。"""
    kind = MADE_BY[rid]
    if s.count(kind) >= STAGE_SLOTS:
        return None
    return 0 if s.free_left > 0 else s.fac_cost(kind, rid)

def unlock_next(s):
    """次の鉱石を解放する (フィールドが広がり、新しい鉱石の鉱脈が出る)。"""
    cost = unlock_cost(s.unlocked)
    s.credits -= cost
    s.veins += [ORE_ORDER[s.unlocked]] * VEINS_PER_UNLOCK
    s.unlocked += 1

def add_facility(s, rid):
    """設備を1基置く。買えたら True。"""
    kind = MADE_BY[rid]
    total = add_cost(s, rid)
    if total is None or s.credits < total:
        return False
    cost = 0 if s.free_left > 0 else s.fac_cost(kind, rid)
    s.credits -= cost
    if cost == 0:
        s.free_left -= 1
    if STOCK_ON and s.belts and kind in STOCK_KINDS:
        s.credits -= BELT_COST  # 解放後に置く設備にはベルトを1マス足す
    s.facilities.append({"kind": kind, "recipe": rid, "level": start_level(s, kind)})
    s.bought[kind] = s.bought.get(kind, 0) + 1
    return True

def level_cost(f):
    return math.floor(BASE_COST[f["kind"]] * 2 ** f["level"])

def level_up(s, f):
    cost = level_cost(f)
    if s.credits < cost:
        return False
    s.credits -= cost
    f["level"] += 1
    f["age"] = 0  # 変えた設備は様子見からやり直し
    return True

def chase(s, target):
    """target から律速をたどり、手を打つ。
    戻り値: "bought" (買った) / "save" (手は決まったが資金不足) / "wait" (様子見) / None (打つ手なし)"""
    node = target
    for _ in range(CHASE_DEPTH):
        facs = [f for f in s.facilities if f["recipe"] == node]
        if R[node][0] == "Raw":
            # 原料不足: 採掘機の強化 (鉱脈の数は増やせないので Lv を上げる)
            if not facs:
                return None
            f = min(facs, key=lambda f: f["level"])
            return "bought" if level_up(s, f) else "save"
        if not facs:
            if not can_build(s, node):
                return None
            return "bought" if add_facility(s, node) else "save"
        if any(f.get("age", 0) < SETTLE_TICKS for f in facs):
            return "wait"
        util = sum(f.get("util", 0.0) for f in facs) / len(facs)
        if util >= BUSY_UTIL:
            # 能力不足: 増設とレベル強化の安い方 (どちらも +1 レベルぶんの能力)
            low = min(facs, key=lambda f: f["level"])
            add = add_cost(s, node) if can_build(s, node) else None
            if add is not None and add <= level_cost(low):
                return "bought" if add_facility(s, node) else "save"
            return "bought" if level_up(s, low) else "save"
        # 入力不足: いちばん多くの設備を止めている入力へ降りる
        binds = {}
        for f in facs:
            if f.get("bind"):
                binds[f["bind"]] = binds.get(f["bind"], 0) + 1
        if not binds:
            return None
        node = max(binds, key=lambda k: (binds[k], -CATALOG_INDEX[k]))
    return None

def ores_of(rid):
    seen, stack, ores = set(), [rid], set()
    while stack:
        cur = stack.pop()
        if cur in seen:
            continue
        seen.add(cur)
        if R[cur][0] == "Raw":
            ores.add(cur)
        stack.extend(R[cur][2].keys())
    return ores

def needed_ores(s):
    """この惑星の船の部品と稼ぎ用の製品に要る原料。"""
    out = ores_of(INCOME_PRODUCT)
    for part, _n in ship_breakdown(s):
        out |= ores_of(part)
    return out

def bot_buy(s):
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
    # 2) ピッケル強化 (最終段階のドリルまで)
    if s.tap_lv < PICKAXE_MAX and s.credits >= tap_power_cost(s.tap_lv):
        s.credits -= tap_power_cost(s.tap_lv)
        s.tap_lv += 1
        s.buy_log.append((getattr(s, "clock_t", 0.0), f"ピッケル{s.tap_lv}"))
        return True
    # 3) 鉱石の解放 (次の鉱石が、この惑星の船の部品か稼ぎ用の製品に要るとき)
    if s.unlocked < len(ORE_ORDER) and ORE_ORDER[s.unlocked] in needed_ores(s):
        if s.credits >= unlock_cost(s.unlocked):
            unlock_next(s)
            s.buy_log.append((getattr(s, "clock_t", 0.0), f"鉱石{s.unlocked}"))
            return True
    # 3.5) ベルト輸送の解放 (買えるようになったらすぐ。今ある設備の分のベルトも置く)
    if STOCK_ON and not s.belts and s.parts_produced >= BELT_REQUIRES_PARTS:
        if TREE_PREREQS and s.port_lv < 1:
            # ツリー: ベルト輸送はポートの強化 Lv1 の後。先にポートを買う
            if s.credits >= port_cost(s.port_lv):
                s.credits -= port_cost(s.port_lv)
                s.port_lv += 1
                s.buy_log.append((getattr(s, "clock_t", 0.0), "ポート1 (ベルトの前提)"))
                return True
            return False
        n = sum(1 for f in s.facilities if f["kind"] in STOCK_KINDS)
        need = BELT_UNLOCK_COST + BELT_COST * n
        if n > 0 and s.credits >= need:
            s.credits -= need
            s.belts = True
            s.belts_at = getattr(s, "clock_t", None)
            collect_all(s)
            return True
    # 4) ポート強化 (出荷が詰まっているとき)
    if sum(s.inv[p] for p in SHIP_PARTS) > 20 and s.credits >= port_cost(s.port_lv):
        s.credits -= port_cost(s.port_lv)
        s.port_lv += 1
        s.buy_log.append((getattr(s, "clock_t", 0.0), f"ポート{s.port_lv}"))
        return True
    # 4.5) 第4弾のノード (採掘機の増速・ボーナス・収取場所の拡張)
    if buy_new_tree_node(s):
        return True
    tg = targets(s)
    # 5) 立ち上げ: 追いかける製品のラインに欠けている工程を1基ずつ (Tier の低い順)
    for t in tg:
        for rid in closure(t):
            if s.count(MADE_BY[rid], rid) == 0 and can_build(s, rid):
                return add_facility(s, rid)
    # 6) ボトルネック追跡: 遅れている船部品から順に、律速をたどって増設・強化
    for t in tg:
        res = chase(s, t)
        if res == "bought":
            return True
        if res == "save":
            return False
    return False

def sell_surplus(s, buffer=100):
    """余剰の原料・素材をスクラップ買取 (売値x0.25) で資金にする。"""
    # 納品の依頼の対象は、渡す分 (必要数 x QUEST_DELIVER_SPARE) まで売らずに貯める (第5弾)
    hold = {q["target"]: q["amount"] * QUEST_DELIVER_SPARE for q in s.quests if q["kind"] == "deliver"} if QUESTS else {}
    for rid, (tier, price, _r, _o) in R.items():
        keep = max(buffer, hold.get(rid, 0.0))
        if tier in ("Raw", "Material") and s.inv[rid] > keep:
            sell = s.inv[rid] - keep
            s.inv[rid] -= sell
            s.credits += sell * price * MANUAL_SELL_FACTOR

# 価格は 2026-12-07 に一律 x3 (開拓データ収入の増加に合わせる。C# の FrontierTree.Nodes と同じ値)
TREE_COSTS = {
    "start_credits": [60], "blueprint_carryover": [120],
    "offline_efficiency": [60, 120, 240], "offline_cap": [120, 240],
    "product_rate": [120, 240], "skilled_workers": [120],
    "ship_optimization": [300, 480, 768, 1230, 1965, 3147, 5034, 8052, 12885, 20616],
}
# ツリーの自動購入方針: 製品ライン高速化の直後に船体設計の最適化を置き、以後も交互に伸ばす。
# 上から順に見て、買えるものはその場で買う (開拓データを寝かせない)。
BUY_ORDER = ["product_rate", "offline_efficiency", "product_rate",
             "ship_optimization", "skilled_workers", "offline_efficiency",
             "ship_optimization", "offline_efficiency", "blueprint_carryover",
             "ship_optimization", "start_credits", "offline_cap",
             "ship_optimization", "offline_cap",
             "ship_optimization", "ship_optimization", "ship_optimization",
             "ship_optimization", "ship_optimization", "ship_optimization"]

def buy_tree(s, frontier):
    """開拓データを BUY_ORDER の順に使ってツリーを買う。使った額を引いた残りを返す。"""
    seen = {}
    for node in BUY_ORDER:
        seen[node] = seen.get(node, 0) + 1
        lv = s.tree.get(node, 0)
        if lv >= seen[node]:
            continue  # この段はもう買ってある
        cost = TREE_COSTS[node][lv]
        if frontier >= cost:
            frontier -= cost
            s.tree[node] = lv + 1
    return frontier

def reset_for_planet(s, planet):
    """脱出後のリセット (C# の Escape と一致: タップ強化・ツリーは持ち越し)。"""
    s.planet = planet
    s.inv = {k: 0.0 for k in R}
    s.facilities = []
    s.mined_veins = set()
    s.port_lv = 0
    s.belts = False
    s.belts_at = None
    s.ptree = {}  # 第4弾のノードは惑星ごと
    s.tree_log = []
    s.buy_log = []
    s.shipped = {p: 0.0 for p in SHIP_PARTS}
    s.shipped_total = 0.0
    s.credits = 20000.0 if s.tree.get("start_credits") else 0.0
    s.unlocked = pre_unlocked(planet)
    s.free_left = 12 if s.tree.get("blueprint_carryover") else 0
    s.util_acc = {}
    s.bought = {}
    s.veins = ["IronOre"] * FIRST_VEINS
    for ore in ORE_ORDER[1:s.unlocked]:
        s.veins += [ore] * VEINS_PER_UNLOCK
    s.quests = []  # 依頼は惑星ごと (Quests.ResetForNewPlanet)。チャレンジは残る
    s.quest_cd = 0.0
    s.quest_credits = 0.0

# 現実的なセッション時刻 (分: 0時起点)。標準は朝・昼・夜、ヘビーは6回
SCHEDULES = {
    "standard": [8 * 60, 12 * 60 + 30, 21 * 60],
    "heavy": [7 * 60, 9 * 60 + 30, 12 * 60 + 30, 15 * 60, 18 * 60 + 30, 21 * 60 + 30],
}

def run_planet(s, schedule, session_minutes=20, max_days=6.0, start_clock=None):
    """1惑星ぶんを回し、脱出までの秒数を返す (未達は None)。
    start_clock はその惑星を始める時刻 (0時からの秒)。既定は最初のセッションの開始時刻
    (ゲームを初めて開いた瞬間)。脱出はボタン操作なので、条件を満たしてもセッション中にしか起きない。
    次の惑星はその同じセッションの続きから始まる (run_campaign が時刻を引き継ぐ)。"""
    dt = 10.0
    day_len = 86400.0
    session_len = session_minutes * 60
    clock0 = schedule[0] * 60.0 if start_clock is None else start_clock
    s.reach_t = None  # 脱出条件を初めて満たした時刻 (セッション待ちを含まない)
    t = 0.0
    end = max_days * day_len
    maintained = 0.0
    offline_elapsed = 0.0
    def effs():
        # ツリー「留守番の工夫」「整備の質」は惑星の途中で買うので、毎 tick 求める (UpgradeTree.OfflineBaseEfficiency / MaintainedEfficiency)
        b = 0.5 + 0.1 * s.tree.get("offline_efficiency", 0) + TREE_NEW["bonus_offline"][2] * tree_lv(s, "bonus_offline")
        return b, min(1.0, b + 0.25 + TREE_NEW["bonus_maintain"][2] * tree_lv(s, "bonus_maintain"))
    maint_cap = (11 + 2 * s.tree.get("offline_cap", 0)) * 3600.0
    offline_cap = (11 + 2 * s.tree.get("offline_cap", 0)) * 3600.0
    while t < end:
        tod = (clock0 + t) % day_len
        in_session = any(st * 60 <= tod < st * 60 + session_len for st in schedule)
        base_eff, maint_eff = effs()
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
        if s.quest_cd > 0:
            s.quest_cd = max(0.0, s.quest_cd - dt)  # クールタイムは留守の間も減る
        s.clock_t = t
        if in_session and STOCK_ON and (t % COLLECT_EVERY) < dt:
            collect_all(s)
        if in_session:
            taps = pickaxe_speed(s.tap_lv) * dt
            s.total_taps += taps
            power = (1 + TAP_POWER_STEP * s.tap_lv) * (1 + s.multi_lv)
            mined = taps * power * TAP_COMBO_AVG * 1.45  # 1.45 = クリティカルの期待値 (5% で x10)
            s.inv["IronOre"] += mined
            s.tap_raw += mined
            s.active_t += dt
            if s.early is None and s.planet == 0 and s.active_t >= 30 * 60:
                s.early = (s.auto_raw, s.tap_raw)
            for lv, req in [(1, 500), (2, 2500), (3, 10000), (4, 40000)]:
                if TREE_PREREQS and s.tap_lv < 1:
                    break  # ツリー: マルチタップはピッケル1段目の後
                if s.total_taps >= req and s.multi_lv < lv:
                    cost = math.floor(250 * 6 ** (lv - 1))
                    if s.credits >= cost:
                        s.credits -= cost
                        s.multi_lv = lv
                        s.buy_log.append((t, f"マルチタップ{lv}"))
            if QUESTS and (t % QUEST_CHECK_EVERY) < dt:
                quest_session(s)  # 売る前に見る (納品できる物を売ってしまわない)
            sell_surplus(s)
            for _ in range(5):
                if not bot_buy(s):
                    break
        if can_escape(s):
            if s.reach_t is None:
                s.reach_t = t
            if in_session:
                return t
        t += dt
    return None

def planet_record(s, planet, t, gain):
    """惑星1つぶんの集計 (表示用)。"""
    asm = {}
    for f in s.facilities:
        if f["kind"] == "Assembler":
            n, lv = asm.get(f["recipe"], (0, 0))
            asm[f["recipe"]] = (n + 1, lv + f["level"])
    util = {r: (a[0] / a[1] if a[1] > 0 else 0.0) for r, a in s.util_acc.items() if r in asm}
    return {"planet": planet, "hours": t / 3600, "reach": s.reach_t / 3600, "assemblers": asm, "util": util,
            "grid": s.unlocked, "facilities": len(s.facilities), "gain": gain,
            "belts_h": (s.belts_at / 3600) if s.belts_at is not None else None,
            "tree_log": list(s.tree_log), "buy_log": list(s.buy_log),
            "quest_credits": s.quest_credits, "quests_done": s.quests_done, "ch_credits": s.ch_credits,
            "challenges": len(s.ch_reached)}

def frontier_gain(s):
    return math.floor(math.sqrt(s.shipped_total) * 2 * (1 + FRONTIER_PLANET_BONUS * s.planet))

def run_campaign(kind="standard", planets=4, quiet=False, records=None, reach=False, start_session=None):
    """複数惑星の連続実行。ツリーは惑星の合間に自動で買う。惑星ごとの脱出時間 (時間) のリストを返す。
    records にリストを渡すと、惑星ごとの集計 (planet_record + 買った後のツリー) を積む。
    reach=True なら、脱出時間の代わりに「条件を満たした時刻」(セッション待ちを除く) を返す。
    start_session を渡すと時刻を引き継がず、全惑星をその番号のセッション開始から始める (比較用)。"""
    s = State()
    frontier = 0.0
    total = 0.0
    hours = []
    clock = SCHEDULES[kind][0] * 60.0  # 初回起動 = 最初のセッション開始
    if not quiet:
        print(f"=== キャンペーン ({kind}: 現実的な時刻, 整備あり) ===")
    for p in range(planets):
        if p > 0:
            reset_for_planet(s, p)
        tree_before = dict(s.tree)
        if start_session is not None:
            clock = SCHEDULES[kind][start_session] * 60.0
        t = run_planet(s, SCHEDULES[kind], start_clock=clock)
        if t is None:
            if not quiet:
                print(f"  惑星{p}: 未達")
            hours.append(None)
            break
        gain = frontier_gain(s)
        frontier += gain + s.frontier_bonus  # チャレンジの開拓データ (節目の少量)
        s.frontier_bonus = 0.0
        rec = planet_record(s, p, t, gain)
        frontier = buy_tree(s, frontier)
        rec["tree_during"] = tree_before
        rec["tree_after"] = dict(s.tree)
        if records is not None:
            records.append(rec)
        total += t
        clock = (clock + t) % 86400.0  # 脱出したセッションの続きから次の惑星を始める
        hours.append((s.reach_t if reach else t) / 3600)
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

SHORT = {"RocketPart": "ロケ", "HullPanel": "船体", "ColdHullPanel": "耐寒", "HeatRocketPart": "耐熱",
         "IndustrialMachine": "工機"}
TREE_SHORT = {"product_rate": "製品", "offline_efficiency": "自律", "skilled_workers": "熟練",
              "ship_optimization": "最適化", "blueprint_carryover": "設計図", "start_credits": "資金",
              "offline_cap": "留守番"}

def tree_text(tree):
    return " ".join(f"{TREE_SHORT[k]}{v}" for k, v in tree.items()) or "なし"

def report(planets=6):
    """惑星ごとの脱出時間・組立機の数と稼働率・ツリーを Markdown の表で出す。"""
    for kind in SCHEDULES:
        recs = []
        run_campaign(kind, planets, quiet=True, records=recs)
        print(f"\n#### {kind}\n")
        print("| 惑星 | 条件達成 | 脱出 (次のセッション) | 累計 | 組立機 (基数/合計Lv) | 組立機の稼働率 | 解放した鉱石/設備数 | 惑星中のツリー | 脱出後に買ったツリー |")
        print("|---|---|---|---|---|---|---|---|---|")
        total = 0.0
        for r in recs:
            total += r["hours"]
            asm = " ".join(f"{SHORT[k]}{n}/{lv}" for k, (n, lv) in r["assemblers"].items())
            util = " ".join(f"{SHORT[k]}{u * 100:.0f}%" for k, u in r["util"].items())
            bought = {k: v - r["tree_during"].get(k, 0) for k, v in r["tree_after"].items()
                      if v > r["tree_during"].get(k, 0)}
            print(f"| {r['planet']} | {r['reach']:.1f}h | {r['hours']:.1f}h | {total:.1f}h | {asm} | {util} | "
                  f"{r['grid']}種 / {r['facilities']} | {tree_text(r['tree_during'])} | "
                  f"+{r['gain']} → {tree_text(bought)} |")

OPTIONS = {
    "現行": {},
    "A: 惑星4以降の伸び x1.1": {"LATE_GROWTH": 1.1},
    "B: 開拓データ x(1+0.25x惑星)": {"FRONTIER_PLANET_BONUS": 0.25},
    "C: 最適化 -6%/Lv": {"SHIP_OPT_RATE": 0.94},
}

def options(planets=6):
    """判断材料: A/B/C を入れたときの「条件達成」までの時間 (Core の値は変えない。ここだけの試算)。
    脱出はセッション単位に丸まって差が見えにくいので、条件を満たした時刻で比べる。
    惑星を始める時刻 (夜の前か朝か) で数時間ぶれるので、全惑星を各セッション開始から
    始めた場合の平均をとる。"""
    g = globals()
    for kind in SCHEDULES:
        print(f"\n#### {kind}\n")
        print("| 案 | " + " | ".join(f"惑星{p}" for p in range(planets)) + " | 合計 |")
        print("|---|" + "---|" * (planets + 1))
        base = None
        for name, knobs in OPTIONS.items():
            saved = {k: g[k] for k in knobs}
            g.update(knobs)
            runs = [run_campaign(kind, planets, quiet=True, reach=True, start_session=k)
                    for k in range(len(SCHEDULES[kind]))]
            g.update(saved)
            hours = [sum(r[p] for r in runs) / len(runs) for p in range(planets)]
            if base is None:
                base = hours
            cells = []
            for h, b0 in zip(hours, base):
                cells.append(f"{h:.1f}h" if h is b0 else f"{h:.1f}h ({(h / b0 - 1) * 100:+.0f}%)")
            tot, btot = sum(hours), sum(base)
            cells.append(f"{tot:.1f}h" if hours is base else f"{tot:.1f}h ({(tot / btot - 1) * 100:+.0f}%)")
            print(f"| {name} | " + " | ".join(cells) + " |")

def phase1_variant(**knobs):
    """つまみを入れたときの (標準, ヘビー) の脱出時間リストと、惑星0の最初のアクティブ30分の (自動, 手掘り)。"""
    g = globals()
    raw = knobs.pop("RAW_RATE", None)
    saved = {k: g[k] for k in knobs}
    saved_rate = dict(RATE)
    g.update(knobs)
    if raw is not None:
        RATE["Raw"] = raw
    out = {}
    for kind in SCHEDULES:
        s = State()
        hours = []
        clock = SCHEDULES[kind][0] * 60.0
        for p in range(4):
            if p > 0:
                reset_for_planet(s, p)
            t = run_planet(s, SCHEDULES[kind], start_clock=clock)
            if p == 0:
                early = s.early
            if t is None:
                hours.append(None)
                break
            buy_tree(s, frontier_gain(s))
            clock = (clock + t) % 86400.0
            hours.append(t / 3600)
        out[kind] = (hours, early)
    g.update(saved)
    RATE.clear(); RATE.update(saved_rate)
    return out

def phase1():
    """フェーズ1 (自動化を主力に / タップを補助に) の変更前後の比較。"""
    variants = {
        "変更前 (コンボあり・採掘 0.5/s)": {"TAP_COMBO_AVG": 1.5, "RAW_RATE": 0.5, "TAP_POWER_STEP": 1.0},
        "コンボ廃止のみ": {"TAP_COMBO_AVG": 1.0, "RAW_RATE": 0.5, "TAP_POWER_STEP": 1.0},
    }
    for raw in (1.0, 1.5, 2.0):
        for step in (1.0, 0.5):
            variants[f"採掘 {raw}/s・タップ強化 +{step}/Lv"] = {"TAP_COMBO_AVG": 1.0, "RAW_RATE": raw, "TAP_POWER_STEP": step}
    print("| 案 | 序盤30分 自動:手掘り | 標準 惑星0 | 標準 0〜3 合計 | ヘビー 惑星0 | ヘビー 0〜3 合計 |")
    print("|---|---|---|---|---|---|")
    for name, knobs in variants.items():
        r = phase1_variant(**dict(knobs))
        (sh, early), (hh, _) = r["standard"], r["heavy"]
        a, m = early
        f = lambda hs: "未達" if None in hs else f"{sum(hs):.1f}h"
        print(f"| {name} | {a:.0f} : {m:.0f} ({a / max(m, 1):.2f}) | {sh[0]:.1f}h | {f(sh)} | {hh[0]:.1f}h | {f(hh)} |")

def stock_compare(planets=4):
    """第3弾の収取場所: なし (従来) / あり (上限・ベルトの価格の候補) で、脱出の条件を満たすまでの時間を比べる
    (脱出はセッション単位に丸まって差が見えにくいので、条件を満たした時刻で比べる)。"""
    global STOCK_ON, STOCK_CAP_SECONDS, BELT_UNLOCK_COST, BELT_REQUIRES_PARTS
    base = (STOCK_ON, STOCK_CAP_SECONDS, BELT_UNLOCK_COST, BELT_REQUIRES_PARTS)
    variants = [("従来 (収取なし)", False, STOCK_CAP_SECONDS, BELT_UNLOCK_COST, BELT_REQUIRES_PARTS)]
    import os
    caps = [float(x) for x in os.environ.get("CAPS", "1800").split(",")]
    belts = [float(x) for x in os.environ.get("BELTS", "3000,10000,20000").split(",")]
    reqs = [float(x) for x in os.environ.get("REQS", "500").split(",")]
    for cap in caps:
        for belt in belts:
            for req in reqs:
                variants.append((f"上限 {cap / 60:.0f}分・ベルト {belt:.0f} Cr・部品 {req:.0f} 個から", True, cap, belt, req))
    print("| 案 (条件達成までの時間) | 標準 惑星0 | 標準 0〜%d 合計 | ベルト解放 (標準 惑星0) | ヘビー 惑星0 | ヘビー 0〜%d 合計 |" % (planets - 1, planets - 1))
    print("|---|---|---|---|---|---|")
    for name, on, cap, belt, req in variants:
        STOCK_ON, STOCK_CAP_SECONDS, BELT_UNLOCK_COST, BELT_REQUIRES_PARTS = on, cap, belt, req
        out = []
        belt_h = None
        for kind in SCHEDULES:
            recs = []
            hs = run_campaign(kind, planets, quiet=True, records=recs, reach=True)
            if kind == "standard" and recs:
                belt_h = recs[0]["belts_h"]
            out.append(hs)
        f = lambda hs: "未達" if None in hs else f"{sum(hs):.1f}h"
        g = lambda hs: "未達" if not hs or hs[0] is None else f"{hs[0]:.1f}h"
        bh = "-" if belt_h is None else f"{belt_h:.1f}h"
        print(f"| {name} | {g(out[0])} | {f(out[0])} | {bh} | {g(out[1])} | {f(out[1])} |")
    STOCK_ON, STOCK_CAP_SECONDS, BELT_UNLOCK_COST, BELT_REQUIRES_PARTS = base

def tree_compare(planets=4):
    """第4弾のツリー化: 前提条件と新しいノードの買い方で、脱出の条件を満たすまでの時間を比べる。
    あわせて惑星0 (標準) の序盤の動線 (最初の買い物の時刻) を出す。"""
    global TREE_PREREQS, TREE_NEW_POLICY
    base = (TREE_PREREQS, TREE_NEW_POLICY)
    variants = [
        ("第3弾まで (前提なし・新ノードなし)", False, "none"),
        ("ツリー: 前提だけ (新ノードは買わない)", True, "none"),
        ("ツリー: 新ノードを資金に余裕があるとき買う (価格の2倍)", True, "rich"),
        ("ツリー: 新ノードを買えたらすぐ買う", True, "asap"),
    ]
    # 条件達成 = 船が完成して脱出できるようになった時刻 (セッション待ちを除く)。脱出 = 実際に脱出した時刻 (次のセッションまで待つ)
    print("| 案 | 標準 惑星0 条件達成 / 脱出 | 標準 0〜%d 合計 条件達成 / 脱出 | ヘビー 惑星0 条件達成 / 脱出 | ヘビー 0〜%d 合計 条件達成 / 脱出 | 新ノードを買った時刻 (標準 惑星0) |" % (planets - 1, planets - 1))
    print("|---|---|---|---|---|---|")
    early = {}
    for name, pre, pol in variants:
        TREE_PREREQS, TREE_NEW_POLICY = pre, pol
        out, logs = [], None
        for kind in SCHEDULES:
            recs = []
            run_campaign(kind, planets, quiet=True, records=recs, reach=True)
            if kind == "standard" and recs:
                logs = recs[0]
            out.append(recs)
        def g(recs):
            if not recs:
                return "未達"
            return f"{recs[0]['reach']:.1f}h / {recs[0]['hours']:.1f}h"
        def f(recs):
            if len(recs) < planets:
                return "未達"
            return f"{sum(r['reach'] for r in recs):.1f}h / {sum(r['hours'] for r in recs):.1f}h"
        tl = "-" if not logs or not logs.get("tree_log") else "、".join(f"{n} {lv} ({tt / 3600:.1f}h)" for tt, n, lv in logs["tree_log"])
        print(f"| {name} | {g(out[0])} | {f(out[0])} | {g(out[1])} | {f(out[1])} | {tl} |")
        early[name] = logs.get("buy_log", []) if logs else []
    print()
    print("惑星0 (標準) の最初の買い物 (時刻はゲームを始めてからの経過):")
    for name, log in early.items():
        firsts = {}
        for tt, what in log:
            key = what.rstrip("0123456789") if not what.startswith("ポート1 (") else what
            if what in ("ピッケル1", "ピッケル2", "鉱石2", "鉱石3", "マルチタップ1") or what.startswith("ポート1"):
                firsts.setdefault(what, tt)
        print(f"- {name}: " + "、".join(f"{k} {v / 60:.0f}分" for k, v in sorted(firsts.items(), key=lambda kv: kv[1])))
    TREE_PREREQS, TREE_NEW_POLICY = base


def quest_compare(planets=4):
    """第5弾の依頼とチャレンジ: なし / あり で脱出時間を比べる (条件達成 = セッション待ちを除く、脱出 = 実際に脱出した時刻)。
    環境変数 SPARE で納品の方針 (在庫が必要数の何倍あれば納品するか) を変えられる。"""
    global QUESTS, QUEST_DELIVER_SPARE
    import os
    base = QUESTS
    QUEST_DELIVER_SPARE = float(os.environ.get("SPARE", QUEST_DELIVER_SPARE))
    rows = {}
    for on in (False, True):
        QUESTS = on
        for kind in SCHEDULES:
            recs = []
            run_campaign(kind, planets, quiet=True, records=recs)
            rows[(on, kind)] = recs
    QUESTS = base
    print("| プレイヤー | 惑星 | 条件達成 なし → あり | 差 | 脱出 なし → あり | 差 | 依頼の達成数 (通算) | 依頼の報酬 | チャレンジ (通算) |")
    print("|---|---|---|---|---|---|---|---|---|")
    for kind in SCHEDULES:
        off, on = rows[(False, kind)], rows[(True, kind)]
        for i in range(min(len(off), len(on))):
            a, b = off[i], on[i]
            print(f"| {kind} | {a['planet']} | {a['reach']:.1f}h → {b['reach']:.1f}h | {(b['reach'] / a['reach'] - 1) * 100:+.1f}% "
                  f"| {a['hours']:.1f}h → {b['hours']:.1f}h | {(b['hours'] / a['hours'] - 1) * 100:+.1f}% "
                  f"| {b['quests_done']} | {b['quest_credits']:,.0f} Cr | {b['challenges']} 件 / {b['ch_credits']:,.0f} Cr |")
        ra, rb = sum(r['reach'] for r in off), sum(r['reach'] for r in on)
        ha, hb = sum(r['hours'] for r in off), sum(r['hours'] for r in on)
        print(f"| {kind} | 0〜{planets - 1} 合計 | {ra:.1f}h → {rb:.1f}h | {(rb / ra - 1) * 100:+.1f}% | {ha:.1f}h → {hb:.1f}h | {(hb / ha - 1) * 100:+.1f}% | | | |")

if __name__ == "__main__":
    import sys
    if "--quests" in sys.argv:
        quest_compare()
    elif "--tree" in sys.argv:
        tree_compare()
    elif "--stock" in sys.argv:
        stock_compare()
    elif "--phase1" in sys.argv:
        phase1()
    elif "--compare" in sys.argv:
        compare()
    elif "--report" in sys.argv:
        report()
    elif "--options" in sys.argv:
        options()
    else:
        run_campaign("standard")
        run_campaign("heavy")

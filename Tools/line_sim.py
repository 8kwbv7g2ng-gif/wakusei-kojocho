#!/usr/bin/env python3
"""新核の試算。Assets/Scripts/Core/Line/ の鏡写し。惑星ごとの工場の表 (LAYOUTS) を選んで回せる。

使い方:
  python3 Tools/line_sim.py                 # ツリーなし / ありで、完成までの時間・詰まりの移り変わり
  python3 Tools/line_sim.py --think 20      # プレイヤーが判断する間隔 (秒)
  python3 Tools/line_sim.py --layout sample # 見本の工場 (合流・取り合い) で回す
  python3 Tools/line_sim.py --all --smart   # 惑星0〜3 の完成時間を目標時間と比べる
  python3 Tools/line_sim.py --parity        # C# との照合用の期待値 (JSON) を出す

C# (LineDefs / LineLayouts / LineTree / LineSim / LineShop) の数字を変えたら、ここも合わせること。
照合テスト (LineParityTests) が CI で落ちて気づける。
"""
import argparse
import json
import math
import random
import sys

# ---- LineDefs (どの工場にも共通) ----
MERGE_MULT = 2.5
# 設備の Lv30 化 (C# の LineDefs。docs/shared-decisions.md の案1): マージは Lv5 まで、その先は同じ工程の設備を素材にして強化
MAX_TIER, MERGE_MAX_TIER, HIGH_MULT, HIGH_UP_TO, TOP_MULT = 30, 5, 1.3, 15, 1.18


def tier_mult(tier, m):
    """段位の速さの倍率 (C# の LineDefs.TierMultiplier): Lv5 まで m/段、Lv6〜15 は ×1.3/段、Lv16〜30 は ×1.18/段。"""
    tier = min(max(1, tier), MAX_TIER)
    return (m ** (min(tier, MERGE_MAX_TIER) - 1) * HIGH_MULT ** max(0, min(tier, HIGH_UP_TO) - MERGE_MAX_TIER)
            * TOP_MULT ** max(0, tier - HIGH_UP_TO))


def upgrade_materials(to_tier):
    """Lv to_tier へ強化するときに消える台数 (C# の LineDefs.UpgradeMaterials): Lv6〜10 は1台、Lv11〜20 は2台、Lv21〜30 は3台。"""
    if to_tier <= MERGE_MAX_TIER or to_tier > MAX_TIER:
        return 0
    return 1 if to_tier <= 10 else 2 if to_tier <= 20 else 3
PRICE_GROWTH = 1.25
START_BOUGHT_PER_PLANET = 1  # Issue #226: 惑星に着いたとき、どの工程も「買った台数」をこの値 × 惑星番号にそろえる (C# の LineDefs.StartBoughtPerPlanet)
BUFFER_CAP = 60.0
# 盤 (Issue #280。C# の LineBoard / LineBoardOps): 工程ごとの台数の上限 (SlotCap) は無くなり、置けるかは盤の空きと形で決まる。
# ここでは形のはまり具合を無視し、盤の広さ ÷ 設備1台の平均マス数 を「盤に置ける台数」とする近似にする
# (C# は形の重み SHAPE_WEIGHTS で選んだ形を実際に置く。照合 --parity の台数では差が出ない)。数値の試算し直し (#295) は別。
# 盤の拡張 (#291。C# の LineBoardOps.ExpansionCount・SizeFor): 増設許可 (P05) + スキル「増設」 + 開拓ツリー「盤の拡張」(ln_slot_*) の回数だけ、
# 奇数回目は列・偶数回目は行を足す (上限 BOARD_MAX_COLS × BOARD_MAX_ROWS)。一点集中 (P27) は外周 1 周が使えなくなる (空きマス = (列-2) × (行-2))。
# (変更前: 1工程に BASE_SLOT_CAP = 3 + 惑星番号 (+増設) 台まで)
BOARD_COLS, BOARD_ROWS = 6, 7
SHAPE_WEIGHTS = [(2, 20), (3, 12), (3, 12), (4, 7), (4, 6), (4, 6), (4, 7), (4, 8), (4, 6), (4, 6)]  # (マス数, 重み)。LineShapes.Weight
AVG_UNIT_CELLS = sum(c * w for c, w in SHAPE_WEIGHTS) / sum(w for _, w in SHAPE_WEIGHTS)
BOARD_MAX_COLS, BOARD_MAX_ROWS = 10, 11  # C# の LineDefs.BoardMaxCols / BoardMaxRows
BOARD_UNIT_CAP = None  # None のとき盤の広さから決める (board_unit_cap)。照合 (parity) は盤の制限を外す
FR_SLOT_NODES = ("ln_slot_mine", "ln_slot_smelt", "ln_slot_process", "ln_slot_assemble")


# ---- LineLayouts (惑星ごとの工場の表。C# の LineLayouts と同じ) ----
# 工程は全惑星共通の4つ (C# の LineKind。Issue #278): 採掘→精錬→加工→組立。出荷は盤面外の常設で、組立の出力がそのまま売れる。
# 惑星のひねり (合流・取り合い・充電) は無く、1工程1ライン。惑星の違いは物の名前・値段・船の目標 (Cr) だけ。
KINDS = [("Mine", "採掘", "speed_mine"), ("Smelt", "精錬", "speed_smelt"), ("Process", "加工", "speed_process"), ("Assemble", "組立", "speed_assemble")]
SPEEDS = [k[2] for k in KINDS]


def stage(kind, out, rate, price, *inputs, out_count=1.0):
    sid, name, speed = KINDS[kind]
    return dict(id=sid, name=name, kind=kind, out=out, out_count=out_count, ins=list(inputs), rate=rate, price=price, speed=speed)


# need は船の目標 (Cr: その惑星で出荷して稼ぐ額。C# の LineLayout.ShipRequirement)
LAYOUTS = {
    # 惑星0 プロメテウス: 鉄鉱石 → 鉄 → 鉄板 → 燃料タンク (鉄板2)
    "iron": dict(product="FuelTank", price=35.0, need=4000.0, need_lap2=370000.0, stages=[
        stage(0, "IronOre", 1.0, 15),
        stage(1, "Iron", 0.25, 30, ("IronOre", 1)),
        stage(2, "IronPlate", 0.125, 60, ("Iron", 1)),
        stage(3, "FuelTank", 0.0625, 90, ("IronPlate", 2)),
    ], speed=SPEEDS),
    # 惑星1 グレイシア (冷却): 氷結水 → 冷却材 → 冷却パイプ → 冷却ユニット (冷却パイプ2)
    "glacia": dict(product="CoolingUnit", price=35.0, need=21000.0, need_lap2=480000.0, stages=[
        stage(0, "IceWater", 1.0, 15),
        stage(1, "Coolant", 0.25, 30, ("IceWater", 1)),
        stage(2, "CoolantPipe", 0.125, 60, ("Coolant", 2)),
        stage(3, "CoolingUnit", 0.0625, 90, ("CoolantPipe", 1)),
    ], speed=SPEEDS),
    # 惑星2 ヴォルカン (合金): 鉄鉱石 → 鉄 → 鋼板 → 合金フレーム (鋼板2)
    "volcan": dict(product="AlloyFrame", price=45.0, need=32000.0, need_lap2=500000.0, stages=[
        stage(0, "IronOre", 1.0, 15),
        stage(1, "Iron", 0.25, 30, ("IronOre", 1)),
        stage(2, "SteelPlate", 0.1, 60, ("Iron", 2)),
        stage(3, "AlloyFrame", 0.05, 90, ("SteelPlate", 2)),
    ], speed=SPEEDS),
    # 惑星3 テンペスト (電池): 銅鉱石 → 銅 → 導線 (1回で2本) → 充電済みバッテリー (導線2)。充電の工程は廃止
    "tempest": dict(product="ChargedBattery", price=50.0, need=115000.0, need_lap2=1000000.0, stages=[
        stage(0, "CopperOre", 1.0, 15),
        stage(1, "Copper", 0.25, 30, ("CopperOre", 1)),
        stage(2, "Wire", 0.125, 50, ("Copper", 1), out_count=2.0),
        stage(3, "ChargedBattery", 0.0625, 90, ("Wire", 2)),
    ], speed=SPEEDS),
    # 惑星4 エリュシオン (ソーラー): 石英 → シリコン → ガラス → ソーラーパネル (ガラス2)
    "elysion": dict(product="SolarPanel", price=55.0, need=330000.0, need_lap2=1100000.0, stages=[
        stage(0, "Quartz", 1.0, 15),
        stage(1, "Silicon", 0.25, 30, ("Quartz", 1)),
        stage(2, "Glass", 0.125, 40, ("Silicon", 1)),
        stage(3, "SolarPanel", 0.0625, 90, ("Glass", 2)),
    ], speed=SPEEDS),
    # 見本 (ゲームでは使わない): 1回で2本できる工程 (ボルト) を含む
    "sample": dict(product="Bearing", price=60.0, need=2500.0, stages=[
        stage(0, "IronOre", 1.0, 15),
        stage(1, "Iron", 0.25, 30, ("IronOre", 1)),
        stage(2, "Bolt", 0.1, 50, ("Iron", 1), out_count=2.0),
        stage(3, "Bearing", 0.05, 150, ("Bolt", 2)),
    ], speed=SPEEDS),
}


def derive(lay):
    """表から自動で決まるもの: 置き場の物・出荷品1個あたりに回る回数 (C# の LineLayout.Derive と同じ)。"""
    stages = lay["stages"]
    items = 1.0  # 出荷品1個
    for st in reversed(stages):
        c = items / st["out_count"]
        st["cycles"] = c
        if st["ins"]:
            items = st["ins"][0][1] * c
    lay["buffer_items"] = [st["out"] for st in stages if st["kind"] != 3]  # 出荷品 (組立の出力) は置き場に置かずそのまま売る
    lay["by_id"] = {st["id"]: st for st in stages}
    return lay


for _lay in LAYOUTS.values():
    derive(_lay)

# ---- LineTree ----
SPEED_PER = 0.25
BUFFER_PER = 30.0
DISCOUNT_PER = 0.10
SALE_PER = 0.20
MERGE_TECH = 0.25
EXTRA_SLOTS = 1
SPEED_COSTS = [200, 700, 2000]
# 工程の増速のノードは工場の表の speed から (tree_node が引く)。ほかはどの工場でも同じ
TREE = {
    "buffer": dict(max=2, costs=[300, 1200], req=[]),
    "sale": dict(max=2, costs=[500, 2000], req=[]),
    "discount": dict(max=2, costs=[400, 1600], req=[]),
    "merge_tech": dict(max=1, costs=[3000], req=[("discount", 1)]),
    "extra_slot": dict(max=1, costs=[6000], req=[("merge_tech", 1)]),
}


def tree_node(s, node):
    if node in s.lay["speed"]:
        return dict(max=3, costs=SPEED_COSTS, req=[])
    return TREE.get(node)


def csround(x):
    """C# の Math.Round (偶数への丸め) と同じ。"""
    return float(round(x))


START_CREDITS = 35.0


class State:
    def __init__(self, planet=0, layout="iron"):
        self.planet = planet
        self.lay = LAYOUTS[layout]
        self.units = {st["id"]: [1] for st in self.lay["stages"]}
        self.bought = {st["id"]: 0 for st in self.lay["stages"]}
        self.shapes_bought = {}  # 買った設備の形ごとの数 (Issue #279。数字は変えない)
        self.buffer = {r: 0.0 for r in self.lay["buffer_items"]}
        self.credits = START_CREDITS  # 始めたときのお金 (C# の LineDefs.StartCredits。Issue #72)
        self.shipped = 0.0
        self.earned = 0.0
        self.play = 0.0
        self.merges = 0
        self.tree = {}
        self.frontier = {}  # 開拓ツリー (C# の LineState.FrontierTree。Issue #77)
        self.protocols = {}  # 着陸プロトコル (C# の LineState.Protocols。Issue #132): id → 段
        self.boosts = {}  # しばらく効く品物 (C# の LineState.Boosts。Issue #187): id → 残り秒
        self.need = 0.0  # 船の目標 (品物の値段の元。play が入れる)

    def carry_from(self, prev):
        """C# の LineCarry: 脱出で、設備・買った台数・惑星のスキルツリー・在庫・クレジットをそのまま次の惑星へ持っていく。
        次の工場に無い工程・物も残しておく (くり返しで同じ工場に戻ったときに使う)。"""
        for k, v in prev.units.items():
            if v:
                self.units[k] = list(v)
        self.bought.update(prev.bought)
        for sid in self.bought:  # 着いたときの値段をどの工程も同じ段にそろえる (Issue #226。変更前: 前の惑星の買った台数をそのまま持ち越した)
            self.bought[sid] = START_BOUGHT_PER_PLANET * self.planet
        self.buffer.update(prev.buffer)
        self.tree = dict(prev.tree)
        self.protocols = dict(prev.protocols)
        self.credits = prev.credits + (self.credits - START_CREDITS)  # クレジットも全部 (着陸資金の分は足す)

    def lv(self, node):
        return self.tree.get(node, 0)

    def fr(self, node):
        return self.frontier.get(node, 0)


# ---- 開拓ツリー (C# の LineFrontier と同じ値。Issue #77 / #121) ----
# 127ノードのうち、試算で見る分だけ (全工程の速さ・売値・設備の値段・船の目標・着陸資金)。前提は順に買う前提で省く
FR_NODES = {  # id: 段ごとの値段 (本部からの距離で決まる)
    "la_credits": [1, 2, 3],
    "la_credits2": [6, 9, 12],
    "sp_sale": [1, 2, 3, 4, 5],
    "sp_sale2": [6, 9, 12, 15, 18],
    "sp_hull": [3, 4, 5, 6, 7, 8, 9, 10, 11, 12],
    "sp_discount": [4, 6, 8, 10, 12],
    "sp_discount2": [6, 9, 12],
    "ln_speed": [1, 2, 3, 4, 5],
    "ln_speed2": [12, 18, 24, 30, 36],
}
FR_CREDITS, FR_CREDITS2, FR_DISCOUNT, FR_SPEED, FR_SALE, FR_HULL = 50.0, 150.0, 0.03, 0.03, 0.03, 0.02
# 周回の目標 (C# の LineFrontier.BaseNeed。Issue #179): 1周目は工場の表の need、2周目は need_lap2、3周目からは1周ごとに LAP_GROWTH 倍
LAP_GROWTH = 2.0


def fr_cost(levels, node):
    c, lv = FR_NODES[node], levels.get(node, 0)
    return None if lv >= len(c) else float(c[lv])


def base_need(lay, planet):
    lap = max(0, planet) // len(PLANETS)
    return lay["need"] if lap == 0 else lay.get("need_lap2", lay["need"]) * LAP_GROWTH ** (lap - 1)


def ship_need(lay, planet, hull_lv):
    return max(1.0, float(round(base_need(lay, planet) * max(0.1, 1.0 - FR_HULL * hull_lv))))


def merge_mult(s):
    return MERGE_MULT + (MERGE_TECH if s.lv("merge_tech") > 0 else 0) + (1 if s.boosts.get("cv_catalyst", 0) > 0 else 0)  # 合成の触媒 (Issue #187)


# ---- 着陸プロトコル (C# の LineProtocols。Issue #132 / #180) ----
# id: (レア度, 段ごとの値)。値は C# の V(s, id, a, b, c) と同じ。試算で効き目を入れているのは
# 速さ・売値・設備の値段・置ける台数・船の目標・始動ブースト・高利貸し・複利の口座。ほかは選ぶときの見積もりだけ (PROTO_GUESS)
PROTOCOLS = {
    "P01": (2, [1.2, 1.35, 1.5]),     # 全開運転: 全工程の速さ
    "P02": (3, [1.3, 1.45, 1.6]),    # 律速の自動補正: いちばん遅い工程の速さ
    "P03": (1, [1.5, 2.0, 2.5]),           # 二重採掘: 採掘の速さ
    "P04": (2, [1]),                 # 直結コンベア
    "P05": (2, [1, 2, 3]),           # 増設許可: 置ける台数 +
    "P06": (1, [120, 180, 240]),     # 始動ブースト: 最初の秒数 (その間 START_BOOST 倍)
    "P07": (1, [1, 2, 3]),           # フルライン同調
    "P08": (1, [30, 45, 60]),        # 段位の追い風: 秒数 (その間 TAILWIND 倍)
    "P09": (1, [1]),                 # マージの手間賃 (変更前 自動マージ。Issue #198)
    "P10": (2, [0.25, 0.40, 0.55]),  # 大当たりマージ
    "P11": (2, [1]),                 # 生まれつき Lv3
    "P14": (2, [1.3, 1.45, 1.6]),     # 高値の専売: 売値
    "P15": (2, [0.7, 0.6, 0.5]),     # 半額の設備: 設備の値段
    "P16": (1, [0.01, 0.015, 0.02]),  # 複利の口座: 10 秒ごとに持っている Cr の割合
    "P17": (1, [4, 5.5, 7]),        # 黄金律: 10 個に 1 個の売値の倍率
    "P18": (1, [1, 2, 3]),           # 品ぞろえの特権
    "P19": (2, [2.0, 2.5, 3.0]),     # 効果の持続
    "P20": (1, [2, 3, 4]),           # 大きな荷台
    "P21": (2, [2, 3, 4]),           # レアの導き
    "P22": (2, [0.2, 0.3, 0.4]),     # 節約呼吸: 酸素の減り −
    "P23": (3, [0.2, 0.3, 0.4]),     # 軽量船体: 船の目標 −
    "P24": (3, [1]),                 # 幸運の星図
    "P25": (2, [1]),                 # イベント増幅
    "P26": (2, [1.5, 1.7, 1.9]),     # 背水の陣: 全工程の速さ (代償: 酸素の減り +30%)
    "P27": (1, [2, 2.5, 3]),           # 一点集中: 採掘の速さ (売値 ×FOCUS_SALE。代償: 盤の外周 1 周が使えない)
    "P28": (1, [5, 7, 9]),           # 高利貸し: 着いたときにもらう売上の分数 (代償: 売値 ×0.8)
    "P29": (3, [1.5, 1.7, 1.9]),     # ガラスの大砲: 全工程の速さ (代償: 故障しやすさ ×3)
    "P30": (2, [1.5, 1.7, 1.9]),     # 黒字の賭け: 売値 (代償: カード −1 枚)
}
START_BOOST, TAILWIND, FOCUS_SALE, LOAN_SALE, LAST_STAND_DRAIN = 2.0, 1.5, 1.2, 0.8, 1.3
PROTO_RARITY = [(1, 0.60), (2, 0.32), (3, 0.08)]


def proto_level(s, pid):
    return s.protocols.get(pid, 0)


def proto_value(s, pid, level=None):
    lv = proto_level(s, pid) if level is None else level
    return PROTOCOLS[pid][1][min(lv, len(PROTOCOLS[pid][1])) - 1] if lv > 0 else 0


def proto_speed(s):
    m = 1.0
    for pid in ("P01", "P26", "P29"):
        if proto_level(s, pid):
            m *= proto_value(s, pid)
    return m


def is_mine(s, stage):
    return not s.lay["by_id"][stage]["ins"]


def proto_stage(s, stage):
    if not is_mine(s, stage):
        return 1.0
    m = 1.0
    for pid in ("P03", "P27"):
        if proto_level(s, pid):
            m *= proto_value(s, pid)
    return m


def proto_momentary(s):
    return START_BOOST if proto_level(s, "P06") and s.play < proto_value(s, "P06") else 1.0


def proto_sale(s):
    if not s.protocols:
        return 1.0
    m = 1.0
    if proto_level(s, "P14"):
        m *= proto_value(s, "P14")
    if proto_level(s, "P17"):
        m *= 0.9 + proto_value(s, "P17") / 10.0
    if proto_level(s, "P27"):
        m *= FOCUS_SALE
    if proto_level(s, "P28"):
        m *= LOAN_SALE
    if proto_level(s, "P30"):
        m *= proto_value(s, "P30")
    return m


def proto_price(s):
    return proto_value(s, "P15") if proto_level(s, "P15") else 1.0


def proto_slots(s):
    """盤に足す行・列の数 (C# の LineProtocols.BoardExpansion。変更前: 全工程に置ける台数 +)。"""
    return int(proto_value(s, "P05")) if proto_level(s, "P05") else 0


def expansion_count(s):
    """盤の拡張の回数 (C# の LineBoardOps.ExpansionCount): 増設許可 + スキル「増設」 + 開拓ツリー「盤の拡張」。"""
    return proto_slots(s) + (EXTRA_SLOTS if s.lv("extra_slot") else 0) + sum(s.fr(n) for n in FR_SLOT_NODES)


def board_size(units):
    """拡張 units 回ぶんの盤の大きさ (C# の LineBoardOps.SizeFor)。"""
    u = max(0, units)
    return min(BOARD_MAX_COLS, BOARD_COLS + (u + 1) // 2), min(BOARD_MAX_ROWS, BOARD_ROWS + u // 2)


def board_unit_cap(s):
    """盤に置ける台数の近似 (盤の広さ ÷ 平均マス数。一点集中なら外周を除く)。"""
    cols, rows = board_size(expansion_count(s))
    cells = (max(0, cols - 2) * max(0, rows - 2)) if proto_level(s, "P27") else cols * rows
    return int(cells / AVG_UNIT_CELLS)


def proto_need(s):
    return 1.0 - proto_value(s, "P23") if proto_level(s, "P23") else 1.0


def proto_drain(s):
    m = 1.0 - (proto_value(s, "P22") if proto_level(s, "P22") else 0.0)
    return m * (LAST_STAND_DRAIN if proto_level(s, "P26") else 1.0)


# 選ぶときの見積もり (稼ぐ速さが何倍になるか。試算で効き目を入れていないものは小さめの仮の値)
PROTO_GUESS = {"P04": 1.05, "P07": 1.05, "P09": 1.05, "P10": 1.08, "P11": 1.15, "P18": 1.05, "P19": 1.03, "P20": 1.03,
               "P21": 1.05, "P24": 1.08, "P25": 1.03}


def proto_score(s, pid):
    """そのプロトコルを1段上げたとき、稼ぐ速さ (酸素1秒あたり) が何倍になるかの見積もり。"""
    lv = proto_level(s, pid)
    if lv >= len(PROTOCOLS[pid][1]):
        return 0.0
    if pid in PROTO_GUESS:
        return PROTO_GUESS[pid]
    trial = State(s.planet, next(k for k, v in LAYOUTS.items() if v is s.lay))
    trial.protocols = dict(s.protocols)

    def worth(t):
        speed = proto_speed(t) * (0.8 + 0.2 * proto_value(t, "P02") if proto_level(t, "P02") else 1.0)
        speed *= 1.0 + 0.1 * (max(proto_stage(t, s.lay["stages"][0]["id"]), 1.0) - 1.0) ** 0.5  # 採掘だけは律速でないことが多い
        speed *= 1.0 + (START_BOOST - 1.0) * proto_value(t, "P06") / OXYGEN_FULL if proto_level(t, "P06") else 1.0
        speed *= 1.0 + (TAILWIND - 1.0) * 3 * proto_value(t, "P08") / OXYGEN_FULL if proto_level(t, "P08") else 1.0
        money = proto_sale(t) * proto_price(t) ** -0.5 * (1.0 + 0.12 * proto_slots(t)) / proto_need(t)
        money *= 1.0 + 0.6 * proto_value(t, "P28") / 10.0 if proto_level(t, "P28") else 1.0
        money *= 1.0 + 4.0 * proto_value(t, "P16") if proto_level(t, "P16") else 1.0
        if proto_level(t, "P27"):
            money *= 0.85
        if proto_level(t, "P29"):
            money *= 0.85
        if proto_level(t, "P30"):
            money *= 0.92
        return speed * money / proto_drain(t)

    before = worth(trial)
    trial.protocols[pid] = lv + 1
    return worth(trial) / before


def proto_pick(s, rng):
    """着いたときの3枚 (C# の LineProtocols.Deal と同じ割合。乱数は別) から、見積もりがいちばん高いものを選ぶ。"""
    pool = [pid for pid in PROTOCOLS if proto_level(s, pid) < len(PROTOCOLS[pid][1])]
    offer = []
    for _ in range(3):
        if not pool:
            break
        r, rarity = rng.random(), 1
        for rr, w in PROTO_RARITY:
            if r < w:
                rarity = rr
                break
            r -= w
        same = [p for p in pool if PROTOCOLS[p][0] == rarity] or pool
        pick = rng.choice(same)
        pool.remove(pick)
        offer.append(pick)
    if not offer:
        return None
    best = max(offer, key=lambda pid: proto_score(s, pid))
    s.protocols[best] = proto_level(s, best) + 1
    return best


# ---- レア設備 (C# の LineUnit。Issue #88): 1台の値 = 段位 + 100 × レア度 (0 ふつう / 1 レア / 2 エピック / 3 伝説) ----
RARE_STEP = 100
RARE_MULT = {0: 1.0, 1: 1.5, 2: 2.0, 3: 3.0}


def u_tier(u):
    return u % RARE_STEP


def u_rare(u):
    return u // RARE_STEP


def sort_units(lst):
    lst.sort(key=lambda u: (u_tier(u), u_rare(u)), reverse=True)


# ---- 工程の隣接判定 (Issue #281。C# の LineAdjacency) ----
# つながっていない設備は稼働しない (生産 0)。隣り合う = セルが辺で接する (上下左右。斜めは不可)。工程の順 (採掘→精錬→加工→組立) で
# 前の工程の設備に接していて、かつ後ろの工程の設備にも接している (採掘から組立まで途切れずにたどれる) 設備だけが稼働する。
# 工程を飛ばした接触・同じ工程どうしの接触は数えない。
# 試算 (play / parity_scenarios) の遊び手は「最適に置く」前提で台数だけを数えるので、盤の位置は持たない (s.pieces = None → 全部稼働。
# C# の LineState.AssumeConnected)。位置を持たせた状態 (s.pieces = 設備の並び) では、下の active_ids で絞る (adjacency_cases の照合)。


def domino_cells(x, y, rot):
    """ドミノのセル (C# の LineShapes.Cells。向き 0 = 横、1 = 縦)。"""
    return [(x, y), (x + 1, y)] if rot % 2 == 0 else [(x, y), (x, y + 1)]


def touches(ca, cb):
    return any(abs(ax - bx) + abs(ay - by) == 1 for (ax, ay) in ca for (bx, by) in cb)


def active_ids(pieces, n_stages):
    """pieces = [dict(id, stage (工程の位置 0..), cells)]。稼働している設備の id の集合 (C# の LineAdjacency.Compute)。"""
    fwd = {p["id"] for p in pieces if p["stage"] == 0}
    for i in range(1, n_stages):
        for p in pieces:
            if p["stage"] == i and any(touches(q["cells"], p["cells"]) and q["id"] in fwd for q in pieces if q["stage"] == i - 1):
                fwd.add(p["id"])
    bwd = {p["id"] for p in pieces if p["stage"] == n_stages - 1}
    for i in range(n_stages - 2, -1, -1):
        for p in pieces:
            if p["stage"] == i and any(touches(q["cells"], p["cells"]) and q["id"] in bwd for q in pieces if q["stage"] == i + 1):
                bwd.add(p["id"])
    return fwd & bwd


ADJ_PER_NEIGHBOR, ADJ_MAX = 0.10, 0.30  # C# の LineDefs.AdjacencyBonusPerNeighbor / AdjacencyBonusMax (Issue #282)


def adj_multiplier(neighbors):
    """隣接ボーナスの倍率 1 + min(接している台数 × 10%, 30%) (C# の LineAdjacency.BonusMultiplier)。"""
    return 1.0 + min(max(neighbors, 0) * ADJ_PER_NEIGHBOR, ADJ_MAX)


def active_entries(s, stage):
    """稼働している設備の (値, 隣接ボーナスの倍率)。位置を持たない状態 (s.pieces = None) はボーナスなし (C# の AssumeConnected)。
    隣接ボーナスは辺で接している「同じ工程の別の設備」の数 (別々の設備で数える。つながっていない設備は数えない)。"""
    pieces = getattr(s, "pieces", None)
    if pieces is None:
        return [(u, 1.0) for u in s.units[stage]]
    idx = [st["id"] for st in s.lay["stages"]].index(stage)
    act = active_ids(pieces, len(s.lay["stages"]))
    out = []
    for p in pieces:
        if p["stage"] != idx or p["id"] not in act:
            continue
        n = sum(1 for q in pieces if q is not p and q["stage"] == idx and q["id"] in act and touches(p["cells"], q["cells"]))
        out.append((p["unit"], adj_multiplier(n)))
    return out


def is_disconnected(s, stage):
    """設備はあるのに 1 台も稼働しない (配置が原因で速さ 0)。どこかの工程が 0 台なら含めない (C# の LineAdjacency.IsDisconnected。Issue #288)。"""
    if len(s.units[stage]) == 0 or len(active_entries(s, stage)) > 0:
        return False
    return all(len(s.units[st["id"]]) > 0 for st in s.lay["stages"])  # どこかの工程が空なら足りないのは設備 (配置の問題ではない)


def base_capacity(s, stage):
    st = s.lay["by_id"][stage]
    m = merge_mult(s)
    total = 0.0
    for u, adj in active_entries(s, stage):
        total += tier_mult(u_tier(u), m) * RARE_MULT[u_rare(u)] * adj
    c = st["rate"] * total * (1.0 + SPEED_PER * s.lv(st["speed"])) * (1.0 + FR_SPEED * (s.fr("ln_speed") + s.fr("ln_speed2")))
    if s.protocols:
        c *= proto_speed(s) * proto_stage(s, stage) * proto_momentary(s)
    return c


# ---- キャラクターの能力のうち、速さに効くもの (Issue #350。C# の LineAbilities.SpeedMultiplier の鏡写し。数字は全部仮) ----
# 6 故障 / 7 手持ちの空き / 8 盤の空きマス / 9 盤の埋まり具合 / 10 同じ形の設備 / 11 ミニゲーム成功の連続
ABILITY_FAULT_STEP, ABILITY_FAULT_MAX = 0.04, 10
ABILITY_STOCK_STEP = 0.06
ABILITY_EMPTY_STEP, ABILITY_EMPTY_MAX = 0.01, 0.5
ABILITY_FULL_MAX = 0.6
ABILITY_SAME_STEP, ABILITY_SAME_MAX = 0.05, 0.5
ABILITY_STREAK_STEP, ABILITY_STREAK_MAX = 0.05, 0.5


def ability_speed(s):
    """s.ability (6〜11 の番号。無ければ能力なし = 1.0) と s.ability_ctx (数える元の数) から、全工程に掛かる倍率。
    ctx のキー: faults / hand_free / empty_cells / cell_total / same_shape / streak。試算の遊び手は盤を持たないので、照合 (parity) は能力なしで回す。"""
    a = getattr(s, "ability", None)
    if not a:
        return 1.0
    c = getattr(s, "ability_ctx", {})
    if a == 6:
        return 1.0 + ABILITY_FAULT_STEP * min(ABILITY_FAULT_MAX, max(0, c.get("faults", 0)))
    if a == 7:
        return 1.0 + ABILITY_STOCK_STEP * max(0, c.get("hand_free", 0))
    if a == 8:
        return 1.0 + min(ABILITY_EMPTY_MAX, ABILITY_EMPTY_STEP * c.get("empty_cells", 0))
    if a == 9:
        total = c.get("cell_total", 0)
        return 1.0 if total <= 0 else 1.0 + ABILITY_FULL_MAX * (1.0 - c.get("empty_cells", 0) / total)
    if a == 10:
        return 1.0 + min(ABILITY_SAME_MAX, ABILITY_SAME_STEP * c.get("same_shape", 0))
    if a == 11:
        return 1.0 + min(ABILITY_STREAK_MAX, ABILITY_STREAK_STEP * max(0, c.get("streak", 0)))
    return 1.0


def capacity(s, stage):
    """C# の LineSim.Capacity: 律速の自動補正 (着陸プロトコル) は、補正前にいちばん遅い工程にだけ掛かる。"""
    c = base_capacity(s, stage)
    if proto_level(s, "P02") > 0 and stage == slowest_base(s):
        c *= proto_value(s, "P02")
    return c * item_speed(s) * ability_speed(s)


def slowest_base(s):
    best, mn = None, float("inf")
    for st in s.lay["stages"]:
        if is_disconnected(s, st["id"]):
            continue  # つながっていない工程は補正の対象にしない (C# の SlowestBase。Issue #288)
        v = base_capacity(s, st["id"]) / st["cycles"]
        if v < mn - 1e-12:
            mn, best = v, st["id"]
    return best


def products_per_sec(s, stage):
    return capacity(s, stage) / s.lay["by_id"][stage]["cycles"]


def buffer_cap(s):
    return BUFFER_CAP + BUFFER_PER * s.lv("buffer")


def sale_price(s):
    return s.lay["price"] * (1.0 + SALE_PER * s.lv("sale")) * (1.0 + FR_SALE * (s.fr("sp_sale") + s.fr("sp_sale2"))) * proto_sale(s) * item_sale(s)


def has_room(s):
    """盤に置ける場所があるか (C# の LineBoardOps.CanStore の近似。買ったらすぐ置くプレイヤーなので手持ちは使わない)。"""
    cap = BOARD_UNIT_CAP if BOARD_UNIT_CAP is not None else board_unit_cap(s)
    return sum(len(v) for v in s.units.values()) < cap


def price(s, stage):
    st = s.lay["by_id"][stage]
    return csround(st["price"] * PRICE_GROWTH ** s.bought[stage] * max(0.1, 1.0 - DISCOUNT_PER * s.lv("discount")) * max(0.1, 1.0 - FR_DISCOUNT * (s.fr("sp_discount") + s.fr("sp_discount2")))
                   * proto_price(s))


def tick(s, dt):
    cap = buffer_cap(s)
    stages = s.lay["stages"]
    want, full, demand = [], [], {}
    for st in stages:
        w = capacity(s, st["id"]) * dt
        full.append(w)
        if st["kind"] != 3:
            w = min(w, max(0.0, cap - s.buffer[st["out"]]) / st["out_count"])
        want.append(w)
        for item, n in st["ins"]:
            demand[item] = demand.get(item, 0.0) + n * w
    ratio = {}
    for item, d in demand.items():
        ratio[item] = min(1.0, s.buffer[item] / d) if d > 1e-12 else 1.0
    cycles = []
    for i, st in enumerate(stages):
        r = 1.0
        for item, _ in st["ins"]:
            r = min(r, ratio[item])
        cycles.append(want[i] * r)
    for i, st in enumerate(stages):
        for item, n in st["ins"]:
            s.buffer[item] = max(0.0, s.buffer[item] - n * cycles[i])
    earned = 0.0
    p = sale_price(s)
    for i, st in enumerate(stages):
        if st["kind"] != 3:
            s.buffer[st["out"]] = s.buffer[st["out"]] + cycles[i] * st["out_count"]
        else:
            made = cycles[i] * st["out_count"]  # 組立が作った出荷品はそのまま売れる (出荷は盤面外の常設)
            s.shipped += made
            earned += made * p
    s.credits += earned
    s.earned += earned
    s.play += dt
    for k in list(s.boosts):  # 効いている品物は遊んだ秒数で減る (C# の LineItems.Tick)
        s.boosts[k] -= dt
        if s.boosts[k] <= 1e-9:
            del s.boosts[k]
    return earned


def bottleneck(s):
    best, mn = s.lay["stages"][0]["id"], float("inf")
    for st in s.lay["stages"]:
        if len(s.units[st["id"]]) == 0:
            return st["id"]  # 設備が 0 台の工程があればそこが律速 (C# の LineAnalysis.Bottleneck。Issue #288)
    for st in s.lay["stages"]:
        if is_disconnected(s, st["id"]):
            continue  # つながっていない工程は「遅い」律速ではなく配置の問題 (C# の LineAnalysis.Bottleneck。Issue #288)
        v = products_per_sec(s, st["id"])
        if v < mn - 1e-12:
            mn, best = v, st["id"]
    return best


def try_buy(s, stage):
    if not has_room(s):
        return False
    p = price(s, stage)
    if s.credits < p - 1e-9:
        return False
    s.credits -= p
    s.bought[stage] += 1
    s.units[stage].append(1)
    return True


def lowest_pair(s, stage):
    counts = {}
    for u in s.units[stage]:
        t = u_tier(u)
        counts[t] = counts.get(t, 0) + 1
    for t in sorted(counts):
        if counts[t] >= 2 and t < MERGE_MAX_TIER:  # マージは Lv5 まで
            return t
    return 0


def merge_result_tier(a, b):
    """マージ後の段位 (C# の LineShop.MergeResultTier。案C): 差が1以内なら高いほう+1、差が2以上なら高いほうのまま。Lv5 でクランプ。
    このシミュレーションは形を持たず、同じ段位の2台だけを組む (差0 → +1) ので、結果は変わらない。"""
    hi, lo = max(a, b), min(a, b)
    return min(MERGE_MAX_TIER, hi + 1 if hi - lo <= 1 else hi)


def try_merge(s, stage, tier=0):
    if tier <= 0:
        tier = lowest_pair(s, stage)
    same = sorted((u for u in s.units[stage] if u_tier(u) == tier), key=u_rare)
    if tier <= 0 or tier >= MERGE_MAX_TIER or len(same) < 2:
        return 0
    # レアは一番レアな1台と一番ふつうの1台を合わせ、レアが残る (C# の LineShop.TryMerge)
    hi, lo = same[-1], same[0]
    s.units[stage].remove(hi)
    s.units[stage].remove(lo)
    s.units[stage].append(merge_result_tier(tier, tier) + RARE_STEP * u_rare(hi))
    sort_units(s.units[stage])
    s.merges += 1
    return tier + 1


TIER_CAP_NODES = ["mg_cap1", "mg_cap2", "mg_cap3", "mg_cap4", "mg_cap5"]


def tier_cap(s):
    """設備の最高 Lv (C# の LineFrontier.TierCap): Lv5 + 職人の上限 I〜V の段の合計 (最高 Lv30)。"""
    return min(MAX_TIER, MERGE_MAX_TIER + sum(s.fr(n) for n in TIER_CAP_NODES))


def try_upgrade(s, stage, tier):
    """Lv5 以上の1台を、同じ工程の Lv の低い設備を素材にして1段上げる (C# の LineShop.TryUpgrade)。
    職人の上限より上へは上げない。レア設備はレア設備の強化 (rr_upgrade) を取るまで強化しない。"""
    cost = upgrade_materials(tier + 1) if tier >= MERGE_MAX_TIER else 0
    units = s.units[stage]
    rare_ok = s.fr("rr_upgrade") > 0
    same = sorted((u for u in units if u_tier(u) == tier and (rare_ok or u_rare(u) == 0)), key=u_rare)
    if tier + 1 > tier_cap(s) or cost <= 0 or not same or len(units) - 1 < cost:
        return 0
    target = same[-1]
    units.remove(target)
    for m in sorted(units, key=lambda u: (u_tier(u), u_rare(u)))[:cost]:
        units.remove(m)
    units.append(tier + 1 + RARE_STEP * u_rare(target))
    sort_units(units)
    s.merges += 1
    return tier + 1


def best_upgrade(s, stage):
    """強化して、その工程が速くなる一番よい段位 (無ければ 0)。素材に高い Lv が混じって遅くなるなら選ばない。"""
    import copy
    before, best, gain = capacity(s, stage), 0, 1e-9
    for t in sorted({u_tier(u) for u in s.units[stage] if MERGE_MAX_TIER <= u_tier(u) < tier_cap(s)}):
        trial = copy.copy(s)
        trial.units = {k: list(v) for k, v in s.units.items()}
        if try_upgrade(trial, stage, t) and capacity(trial, stage) - before > gain:
            best, gain = t, capacity(trial, stage) - before
    return best


def tree_cost(s, node):
    n = tree_node(s, node)
    lv = s.lv(node)
    return -1 if lv >= n["max"] else n["costs"][min(lv, len(n["costs"]) - 1)]


def tree_available(s, node):
    n = tree_node(s, node)
    return n is not None and s.lv(node) < n["max"] and all(s.lv(r) >= l for r, l in n["req"])


def try_tree(s, node):
    if not tree_available(s, node):
        return False
    c = tree_cost(s, node)
    if s.credits < c - 1e-9:
        return False
    s.credits -= c
    s.tree[node] = s.lv(node) + 1
    return True


# ---- プレイヤーの真似 (貪欲) ----
TREE_ORDER = ["sale", "buffer", "discount", "merge_tech"]  # 増設 (extra_slot) は盤の拡張 (#291) だが、買わない手順のまま (試算は #295)


def player_step(s, use_tree):
    """いちばん遅い工程に手を入れる。返り値: 何をしたか (ログ用)。"""
    bn = bottleneck(s)
    if has_room(s):
        if try_buy(s, bn):
            return "buy", bn
        return "wait_money", bn
    if try_merge(s, bn):
        return "merge", bn
    if use_tree:
        node = s.lay["by_id"][bn]["speed"]
        if tree_available(s, node):
            return ("tree", node) if try_tree(s, node) else ("wait_money", node)
        for node in TREE_ORDER:
            if tree_available(s, node):
                return ("tree", node) if try_tree(s, node) else ("wait_money", node)
    return "stuck", bn


def player_step_smart(s, use_tree):
    """いちばん遅い工程に、値段の割に一番速くなる手を打つ (設備を買う か その工程の増速スキル)。
    枠が埋まったらマージ。どちらも無ければ、ほかのスキル。"""
    bn = bottleneck(s)
    st = s.lay["by_id"][bn]
    cap = capacity(s, bn)
    options = []
    if has_room(s):
        gain = st["rate"] * (1.0 + SPEED_PER * s.lv(st["speed"]))
        options.append((price(s, bn) / gain, "buy"))
    elif lowest_pair(s, bn) > 0:
        try_merge(s, bn)
        return "merge", bn
    if use_tree and tree_available(s, st["speed"]):
        gain = cap * SPEED_PER / (1.0 + SPEED_PER * s.lv(st["speed"]))
        options.append((tree_cost(s, st["speed"]) / gain, "tree"))
    if options:
        _, kind = min(options)
        if kind == "buy":
            return ("buy", bn) if try_buy(s, bn) else ("wait_money", bn)
        return ("tree", st["speed"]) if try_tree(s, st["speed"]) else ("wait_money", st["speed"])
    if use_tree:
        for node in TREE_ORDER:
            if tree_available(s, node):
                return ("tree", node) if try_tree(s, node) else ("wait_money", node)
    return "stuck", bn


# ---- ショップ (C# の LineStore。Issue #84 / #89): 設備はショップでだけ買える ----
# 酸素 (10分) の1分ごとが1ラウンド。ラウンドの終わり (残り 9:00, 8:00 … 1:00) にショップが開く
OXYGEN_FULL, ROUND_SECONDS, SHOP_CARDS = 600.0, 60.0, 6
SHOP_SKILL_CARDS = 2  # スキルのカード (Issue #84) は1回のショップで2枚まで。残りは設備
# 設備のカードがレア設備になる割合 (レア度, 割合。Issue #88)。残りはふつう
RARE_WEIGHTS = [(1, 0.06), (2, 0.02), (3, 0.005)]
# レア度ごとの出やすさ (Lv1 ふつう / Lv2 レア / Lv3 超レア。高いほど出にくい)
SHOP_TIER_WEIGHTS = [(1, 0.78), (2, 0.18), (3, 0.04)]


# 設備の形の出現テーブル (C# の LineDefs.ShapeWeights / LineShapes.Pick。Issue #279)。形の Id は LineShape の整数 (仮の採番)。
# 重みは仮置き (PR #299 の値のまま。#295 で試算し直す): ドミノ20／直線3・L字3 各12／直線4・T字 各7／L字・J字・S字・Z字 各6／正方形8、合計90。
# 形はレア度・段位・工程と無関係に引く。値段は形の係数 (shape_price_factor。Issue #287) で変わる。形ごとの速さはまだ試算に効かない。
SHAPE_WEIGHTS = [(1, 20), (2, 12), (3, 12), (4, 7), (5, 6), (6, 6), (7, 7), (8, 8), (9, 6), (10, 6)]
SHAPE_TOTAL = sum(w for _, w in SHAPE_WEIGHTS)
SHAPE_CELLS = {1: 2, 2: 3, 3: 3, 4: 4, 5: 4, 6: 4, 7: 4, 8: 4, 9: 4, 10: 4}  # 形の Id → マス数 (C# の LineShapes.CellCount)
# レア度ごとの重みの掛け率 [レア度][マス数-2] (C# の LineDefs.RareShapeFactors。Issue #286・仮置き: レアは小さい形に偏り、伝説は4マスだけ)
RARE_SHAPE_FACTORS = [[1, 1, 1], [2, 2, 1], [1, 1, 1], [0, 0, 1]]


# 形ごとの値段の係数 (C# の LineDefs.ShapePriceFactor。Issue #287・仮置き): マス数÷2 = ドミノ ×1.0／3マス ×1.5／4マス ×2.0。
# 形ごとの基礎の速さ (C# の LineShapes.SpeedMultiplier) と同じ比。値を変えたら C# も合わせる。
def shape_price_factor(sid):
    return SHAPE_CELLS[sid] / 2.0


def shape_weight(sid, w, rarity):
    return w * RARE_SHAPE_FACTORS[max(0, min(3, rarity))][SHAPE_CELLS[sid] - 2]


def shape_pick(u, rarity=0):
    """0〜1 未満の乱数 u から形の Id を選ぶ (重みつき。C# の LineShapes.Pick。rarity は Issue #286 のレア度の偏り)。"""
    ws = [(sid, shape_weight(sid, w, rarity)) for sid, w in SHAPE_WEIGHTS]
    t = min(max(u, 0.0), 0.999999999) * sum(w for _, w in ws)
    acc = 0
    for sid, w in ws:
        acc += w
        if t < acc:
            return sid
    return [sid for sid, w in ws if w > 0][-1]


def shop_shape(visit, index, stage, rarity=0):
    """カード1枚の形。ショップの乱数 (rng) とは別の種で引くので、設備・スキルの引きの並びは変わらない。
    C# の LineGen と同じ決め方 (種から決まる・工程ごとに独立) だが、乱数そのものは C# と別 (傾向だけ見る)。"""
    return shape_pick(random.Random(f"{visit}:{index}:{stage}").random(), rarity)


def shop_tier(rng):
    r = rng.random()
    for tier, w in SHOP_TIER_WEIGHTS:
        if r < w:
            return tier
        r -= w
    return SHOP_TIER_WEIGHTS[-1][0]


def shop_units(tier):
    return 1 << (tier - 1)


# 段位1の直接購入 (C# の LineShop.DirectPremium / DirectPrice): ショップの段位1のカードの値段 × この倍率。
# 試算 (惑星0〜9 を工場を持って続けて遊ぶ・12シード): 直接購入なし 平均8.6分・10分超 19/120 → 8.2分・17/120。
# ×1.5・1台分だと 6.9分まで速くなりすぎた。
DIRECT_PREMIUM = 3.0
DIRECT_UNITS = 2  # 直接1台買うと、次の値段はショップで2台買った分 (Lv2 のカードと同じ) 上がる


FIXED_SHAPE = None  # 照合 (--parity) のあいだはドミノに固定する (C# の LineParityTests も ShapeOverride = Domino で比べる)


def direct_shape(s, stage):
    """直接購入で届く形 (C# の LineBoardOps.NextBuyShape: 工程ごとに買った台数で決まる。乱数そのものは C# と別)。"""
    if FIXED_SHAPE is not None:
        return FIXED_SHAPE
    return shape_pick(random.Random(f"direct:{s.bought[stage]}:{stage}").random())


def direct_price(s, stage):
    """C# の LineShop.DirectPrice: ショップの Lv1 のカード × 形の係数 (#287) × DIRECT_PREMIUM。"""
    return csround(price(s, stage) * shape_price_factor(direct_shape(s, stage)) * DIRECT_PREMIUM)


def try_buy_direct(s, stage):
    if not has_room(s):
        return False
    p = direct_price(s, stage)
    if s.credits < p - 1e-9:
        return False
    s.credits -= p
    s.bought[stage] += DIRECT_UNITS
    s.units[stage].append(1)
    sort_units(s.units[stage])
    return True


def shop_price(s, stage, tier):
    """C# の LineStore.PriceOf: その工程を直接 n 台続けて買う値段の合計 (Lv1 = 1台、Lv2 = 2台、Lv3 = 4台)。"""
    return shop_price_n(s, stage, shop_units(tier))


def shop_price_n(s, stage, n):
    b0 = s.bought[stage]
    total = 0
    for k in range(n):
        s.bought[stage] = b0 + k
        total += price(s, stage)
    s.bought[stage] = b0
    return total


def shop_rare(rng):
    r = rng.random()
    for rare, w in RARE_WEIGHTS:
        if r < w:
            return rare
        r -= w
    return 0


# ---- 品物のカード (C# の LineStore.DealItem / ItemPrice。Issue #187) ----
# 毎回のショップに別枠で1枚。消費アイテム (交易UFOの4品) か効果アイテム (商船団の4品) を半々。値段は店の定価 × 1.25。
# 試算で効き目を入れているのは、速さ・売値・マージ倍率・律速の工程 +1 Lv。酸素 +1 分と障害よけは、試算が酸素と障害を持たないので入れない (買わない)。
ITEM_MARKUP, ITEM_EFFECT_CHANCE = 1.25, 0.5
ITEM_SECONDS = {"line_boost": 60.0, "sale_boost": 60.0, "cv_boost": 60.0, "cv_sale": 60.0, "cv_catalyst": 45.0}
ITEM_RATE = {"line_boost": 0.08, "sale_boost": 0.08, "oxygen": 0.10, "bottleneck_up": 0.12,
             "cv_boost": 0.05, "cv_sale": 0.06, "cv_catalyst": 0.065, "cv_guard": 0.04}
ITEM_CONSUMABLE = ["line_boost", "sale_boost", "oxygen", "bottleneck_up"]
ITEM_EFFECT = ["cv_boost", "cv_sale", "cv_catalyst", "cv_guard"]
ITEM_USELESS = ("oxygen", "cv_guard")


def item_speed(s):
    m = 2.0 if s.boosts.get("line_boost", 0) > 0 else 1.0
    return m * (1.3 if s.boosts.get("cv_boost", 0) > 0 else 1.0)


def item_sale(s):
    m = 2.0 if s.boosts.get("sale_boost", 0) > 0 else 1.0
    return m * (1.5 if s.boosts.get("cv_sale", 0) > 0 else 1.0)


def item_price(s, item):
    return max(10.0, csround(max(10.0, csround(s.need * ITEM_RATE[item] / 10) * 10) * ITEM_MARKUP / 10) * 10)


def use_item(s, item):
    """買った品物を、その場で使う (効果が試算に入るもの)。"""
    if item in ITEM_SECONDS:
        s.boosts[item] = s.boosts.get(item, 0.0) + ITEM_SECONDS[item]
    elif item == "bottleneck_up":
        bn = bottleneck(s)
        units = s.units[bn]
        # 上げられる台 (職人の上限の内。R41 なしのレアは Lv5 まで) のうち一番低いもの。同じ Lv ならふつうのほう (C# LineItems.LowestUnitIndex。Issue #285)
        rare_ok = s.fr("rr_upgrade") > 0
        ok = [k for k in range(len(units))
              if u_tier(units[k]) < tier_cap(s)
              and (rare_ok or u_rare(units[k]) == 0 or u_tier(units[k]) < MERGE_MAX_TIER)]
        if ok:
            i = min(ok, key=lambda k: (u_tier(units[k]), u_rare(units[k])))
            units[i] = u_tier(units[i]) + 1 + RARE_STEP * u_rare(units[i])
            sort_units(units)


def deal_item(rng):
    if rng.random() < ITEM_EFFECT_CHANCE:
        return rng.choice(ITEM_EFFECT)
    return rng.choice(ITEM_CONSUMABLE)


def skill_nodes(s):
    return list(s.lay["speed"]) + list(TREE)


def shop_visit(s, rng, visit, skills=True, items=True):
    """カードを配り、詰まりの工程 (とそれに近い工程) のカードを買えるだけ買い、スキルのカードも買える分だけ買う。
    乱数は C# と別 (傾向だけ見る)。"""
    stages = [st["id"] for st in s.lay["stages"]]
    cards = []
    if visit == 1:
        first = min(s.lay["stages"], key=lambda st: st["price"])["id"]
        cards.append([first, 1])
    avail = [n for n in skill_nodes(s) if tree_available(s, n)] if skills else []
    rng.shuffle(avail)
    picks = avail[:SHOP_SKILL_CARDS] if visit > 1 else []
    while len(cards) < SHOP_CARDS - len(picks):
        free = [x for x in stages if x not in [c[0] for c in cards]] or stages
        stg, tier = rng.choice(free), shop_tier(rng)
        rare = shop_rare(rng)
        cards.append([stg, tier + RARE_STEP * rare])
    for i, c in enumerate(cards):
        shape = shop_shape(visit, i, c[0], u_rare(c[1]))  # 形 (c[3]。Issue #279。レア度で偏る #286)
        # 値段 = Lv1 の何台分か × レアの倍率 × 形の係数 (Issue #287。C# の LineStore.PriceOf。Cr 単位で丸め)
        c.append(csround(shop_price(s, c[0], u_tier(c[1])) * RARE_MULT[u_rare(c[1])] * shape_price_factor(shape)))
        c.append(shape)
    item = deal_item(rng) if items else None  # 品物のカード (最初のショップにも出る。Issue #187)
    bought = 0
    while True:
        bn = bottleneck(s)
        flow_bn = products_per_sec(s, bn)
        opts = [c for c in cards if c[2] is not None and has_room(s) and s.credits >= c[2] - 1e-9
                and (c[0] == bn or products_per_sec(s, c[0]) < 1.5 * flow_bn)]
        if not opts:
            buy_skills(s, picks)
            if item is not None and item not in ITEM_USELESS and s.credits >= item_price(s, item) - 1e-9:
                s.credits -= item_price(s, item)  # 設備・スキルを買ったあとで買える分だけ。買ったらその場で使う
                use_item(s, item)
            return bought
        c = min(opts, key=lambda c: (c[0] != bn, products_per_sec(s, c[0])))
        s.credits -= c[2]
        s.units[c[0]].append(c[1])
        sort_units(s.units[c[0]])
        s.bought[c[0]] += shop_units(u_tier(c[1]))
        s.shapes_bought[c[3]] = s.shapes_bought.get(c[3], 0) + 1  # 買った設備の形の数 (盤面 #280 ができるまでは数えるだけ)
        c[2] = None
        bought += 1
        buy_skills(s, picks)


def buy_skills(s, picks):
    """並んだスキルのカードを、詰まりの工程の増速 → TREE_ORDER の順に、買える分だけ買う。"""
    bn = bottleneck(s)
    order = [s.lay["by_id"][bn]["speed"]] + list(s.lay["speed"]) + TREE_ORDER
    for node in order:
        if node in picks and try_tree(s, node):
            picks.remove(node)


def player_step_shop(s, use_tree, skills_in_shop=True, direct=False):
    """ショップの間はマージだけ (スキルもショップで買う。Issue #84)。direct なら段位1を詰まりの工程に直接買う。"""
    bn = bottleneck(s)
    if try_merge(s, bn):
        return "merge", bn
    up = best_upgrade(s, bn)
    if up and try_upgrade(s, bn, up):
        return "merge", bn  # 強化 (Lv5 から先)
    if direct and try_buy_direct(s, bn):
        return "buy", bn
    if use_tree and not skills_in_shop:
        node = s.lay["by_id"][bn]["speed"]
        if tree_available(s, node):
            return ("tree", node) if try_tree(s, node) else ("wait_money", node)
        for node in TREE_ORDER:
            if tree_available(s, node):
                return ("tree", node) if try_tree(s, node) else ("wait_money", node)
    return "wait_shop", bn


def play(use_tree=True, think=10.0, dt=1.0, need=None, tmax=3 * 3600, layout="iron", planet=0, smart=False, frontier=None, shop=False, seed=1,
         carry=None, direct=False, protocols=None):
    import random
    rng = random.Random(seed * 1000 + planet)
    visits = 0
    s = State(planet, layout)
    if frontier:
        s.frontier = dict(frontier)
        s.credits = START_CREDITS + FR_CREDITS * s.fr("la_credits") + FR_CREDITS2 * s.fr("la_credits2")
    if carry is not None:
        s.carry_from(carry)
    if protocols is not None:
        s.protocols = dict(protocols)
        if proto_level(s, "P28"):  # 高利貸し: 着いたとき、今の工場の速さで N 分ぶんの売上 (C# の LineProtocols.LoanCredits)
            line = min(products_per_sec(s, st["id"]) for st in s.lay["stages"])
            s.credits += csround(line * sale_price(s) * proto_value(s, "P28") * 60)
    need = ship_need(s.lay, planet, s.fr("sp_hull")) if need is None else need
    s.need = need
    if s.protocols and proto_need(s) < 1.0:
        need = max(1.0, csround(need * proto_need(s)))
    t, nxt = 0.0, 0.0
    hist, last_bn = [], None
    counts = {"buy": 0, "merge": 0, "tree": 0}
    stuck = poor = 0.0
    ceiling_at = None
    while s.earned < need and t < tmax:  # 船の目標は Cr (その惑星で出荷して稼いだ額。C# の LineState.ShipComplete)
        tick(s, dt)
        t += dt
        if proto_level(s, "P16") and int(t / 10 + 1e-9) > int((t - dt) / 10 + 1e-9):  # 複利の口座 (10 秒ごと)
            s.credits += max(0.0, s.credits) * proto_value(s, "P16")
        if shop and visits < min(int(t / ROUND_SECONDS + 1e-9), int(OXYGEN_FULL / ROUND_SECONDS) - 1):
            visits += 1
            counts["buy"] += shop_visit(s, rng, visits)
        if t >= nxt:
            nxt = t + think
            act, what = (player_step_shop(s, use_tree, direct=direct) if shop
                         else (player_step_smart if smart else player_step)(s, use_tree))
            if act in counts:
                counts[act] += 1
            elif act == "wait_money":
                poor += think
            elif act == "stuck":
                stuck += think
                if ceiling_at is None:
                    ceiling_at = t
            bn = bottleneck(s)
            if bn != last_bn:
                hist.append((t, bn))
                last_bn = bn
    gaps = [b[0] - a[0] for a, b in zip(hist, hist[1:])]
    return dict(t=t, s=s, counts=counts, stuck=stuck, poor=poor, ceiling=ceiling_at, hist=hist,
                gap_max=max(gaps) if gaps else 0)


def report(use_tree, think, layout="iron", planet=0, smart=False):
    r = play(use_tree, think, layout=layout, planet=planet, smart=smart)
    s = r["s"]
    print(f"ツリー{'あり' if use_tree else 'なし'} (判断 {think:.0f}秒ごと): 完成 {r['t'] / 60:.1f}分  "
          f"買う {r['counts']['buy']} / マージ {r['counts']['merge']} / ツリー {r['counts']['tree']}  "
          f"お金待ち {r['poor'] / 60:.1f}分  手が無い {r['stuck'] / 60:.1f}分  "
          f"詰まりの移動 {len(r['hist'])}回 (最長 {r['gap_max'] / 60:.1f}分)")
    print("   最終の設備:", "  ".join(f"{s.lay['by_id'][k]['name']}{sorted(v, reverse=True)}" for k, v in s.units.items() if k in s.lay['by_id']))
    if use_tree:
        print("   ツリー:", ", ".join(f"{k}{v}" for k, v in s.tree.items()) or "なし")
    return r


# 惑星の順の工場と目標時間 (分)。2周目からは同じ4つを同じ順でくり返す (C# の LineLayouts.ForPlanet)
PLANETS = [("iron", 9.0), ("glacia", 9.0), ("volcan", 9.0), ("tempest", 9.0), ("elysion", 9.0)]  # 酸素10分の中で平均9分ほど (ショップ込み)


# ---- C# との照合 ----
def parity_scenarios():
    """決まった手順で進めた結果。LineParityTests が同じ手順を C# で再生して比べる。
    盤の広さの制限 (#280) は外して比べる: ここは「台数の近似」で、C# の実際の置き方は形のはまり具合で決まるため。
    形がはまるかは Tests の LineBoardTests が確かめる (C# 側の照合は盤を大きくして再生する)。"""
    global BOARD_UNIT_CAP
    BOARD_UNIT_CAP = 10 ** 6
    out = []

    def run(name, credits, actions, dt, steps, layout="iron", planet=0):
        s = State(planet, layout)
        s.credits = credits
        log = []
        for i in range(steps):
            for (at, kind, arg) in actions:
                if at == i:
                    if kind == "buy":
                        ok = try_buy(s, arg)
                    elif kind == "direct":
                        ok = try_buy_direct(s, arg)
                    elif kind == "merge":
                        ok = try_merge(s, arg) > 0
                    else:
                        ok = try_tree(s, arg)
                    log.append(bool(ok))
            tick(s, dt)
        out.append(dict(
            name=name, layout=layout, planet=planet, credits=credits, dt=dt, steps=steps,
            actions=[dict(at=a, kind=k, arg=g) for (a, k, g) in actions],
            expected=dict(credits=s.credits, shipped=s.shipped, earned=s.earned,
                          buffer=s.buffer, units={k: sorted(v, reverse=True) for k, v in s.units.items()},
                          ok=log, bottleneck=bottleneck(s))))

    run("start", 0.0, [], 0.5, 1200)
    run("rich", 5000.0, [
        (0, "buy", "Smelt"), (0, "buy", "Smelt"), (10, "merge", "Smelt"),
        (20, "buy", "Process"), (20, "buy", "Process"), (30, "tree", "speed_assemble"),
        (40, "buy", "Assemble"), (60, "merge", "Process"), (80, "tree", "buffer"),
        (100, "tree", "discount"), (120, "buy", "Mine"), (140, "tree", "sale"),
        (150, "merge", "Mine"), (160, "buy", "Assemble"), (170, "merge", "Assemble"),
        (200, "tree", "merge_tech"), (210, "buy", "Process"), (220, "merge", "Process"),
    ], 1.0, 900)
    # 段位1の直接購入 (惑星0は3台まで: 2台目の直接購入のあとの buy は満杯で失敗する)
    run("direct", 3000.0, [(0, "direct", "Smelt"), (0, "direct", "Smelt"), (5, "buy", "Smelt"), (10, "merge", "Smelt"),
                           (20, "direct", "Process"), (30, "direct", "Smelt"), (40, "buy", "Smelt")], 1.0, 300)
    run("frame", 200.0, [(0, "buy", "Smelt"), (600, "buy", "Smelt"), (601, "merge", "Smelt")], 1.0 / 60.0, 3600)
    # 見本の工場 (合流・取り合い・1回で2本)。表から作る仕組みそのものを照合する
    run("sample_start", 0.0, [], 0.5, 1600, layout="sample")
    run("sample_rich", 8000.0, [
        (0, "buy", "Process"), (0, "buy", "Process"), (5, "merge", "Process"), (10, "buy", "Smelt"),
        (20, "buy", "Assemble"), (30, "tree", "speed_smelt"), (40, "buy", "Mine"), (60, "buy", "Assemble"),
        (80, "tree", "buffer"), (100, "buy", "Smelt"), (120, "merge", "Assemble"), (140, "tree", "speed_process"),
    ], 1.0, 1200, layout="sample")
    # 惑星1〜3 の工場 (台数の上限 = 3 + 惑星番号 も一緒に照合する)
    run("glacia_rich", 6000.0, [
        (0, "buy", "Process"), (0, "buy", "Process"), (5, "merge", "Process"), (10, "buy", "Assemble"),
        (20, "tree", "speed_process"), (40, "buy", "Smelt"), (60, "buy", "Mine"), (80, "buy", "Assemble"),
    ], 1.0, 900, layout="glacia", planet=1)
    run("volcan_rich", 8000.0, [
        (0, "buy", "Process"), (0, "buy", "Process"), (10, "buy", "Smelt"), (10, "buy", "Smelt"),
        (20, "tree", "speed_process"), (40, "buy", "Assemble"), (60, "buy", "Assemble"), (80, "merge", "Smelt"),
    ], 1.0, 900, layout="volcan", planet=2)
    run("tempest_rich", 12000.0, [
        (0, "buy", "Assemble"), (0, "buy", "Assemble"), (0, "buy", "Assemble"), (0, "buy", "Assemble"),
        (0, "buy", "Process"), (0, "buy", "Process"), (10, "merge", "Assemble"), (20, "tree", "speed_assemble"),
        (40, "buy", "Process"), (60, "buy", "Smelt"), (80, "buy", "Mine"), (100, "buy", "Smelt"),
    ], 1.0, 1200, layout="tempest", planet=3)
    run("elysion_rich", 14000.0, [
        (0, "buy", "Process"), (0, "buy", "Process"), (5, "merge", "Process"), (10, "buy", "Smelt"),
        (20, "tree", "speed_smelt"), (40, "buy", "Process"), (60, "buy", "Assemble"), (80, "buy", "Mine"),
        (100, "merge", "Mine"), (120, "buy", "Assemble"),
    ], 1.0, 1200, layout="elysion", planet=4)
    # 形の出現テーブルと、u から形を選ぶ結果 (LineParityTests.ShapeTableMatchesLineSim)
    picks = [dict(u=u, shape=shape_pick(u), rare=[shape_pick(u, r) for r in (1, 2, 3)]) for u in [i / 90.0 + 0.001 for i in range(90)] + [0.0, 0.5, 0.9999999]]
    return dict(scenarios=out, adjacency=adjacency_cases(), shapes=dict(weights=[dict(shape=a, weight=b) for a, b in SHAPE_WEIGHTS], picks=picks))


def adjacency_cases():
    """盤の置き方ごとの、稼働する設備と工程の速さ (LineAdjacencyTests.CoreMatchesLineSim が C# で同じ盤を作って比べる)。
    設備は (工程の名前, 値, x, y, 向き) のドミノ。工場は鉄 (採掘・精錬・加工・組立の順)。"""
    stages = ["Mine", "Smelt", "Process", "Assemble"]
    cases = [
        ("line", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0)]),
        ("ell", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 3, 1, 0), ("Assemble", 1, 3, 2, 1)]),
        ("apart", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 8, 4, 0)]),
        ("diagonal", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 1, 0), ("Process", 1, 4, 1, 0), ("Assemble", 1, 6, 1, 0)]),
        ("isolated", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0),
                      ("Smelt", 2, 0, 4, 0)]),
        ("skip", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 4, 4, 0), ("Process", 1, 2, 0, 0), ("Assemble", 1, 2, 1, 0)]),
        ("same_stage_only", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0),
                             ("Mine", 3, 0, 5, 0), ("Mine", 2, 2, 5, 0)]),
        ("fan", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Smelt", 2, 0, 1, 0), ("Process", 1, 2, 1, 0), ("Assemble", 1, 4, 1, 0)]),
        # 隣接ボーナス (Issue #282): 縦の精錬が 2 台の採掘に接する → 採掘どうしが接して +10% ずつ
        ("adj_pair", [("Mine", 1, 0, 0, 0), ("Mine", 1, 0, 1, 0), ("Smelt", 1, 2, 0, 1), ("Process", 1, 3, 0, 0), ("Assemble", 1, 5, 0, 0)]),
        # つながっていない採掘 (下の台) は、ボーナスを受けも与えもしない
        ("adj_inactive_neighbor", [("Mine", 1, 0, 0, 0), ("Mine", 2, 0, 1, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0)]),
        # 加工 (Process) だけが離れている → 加工が「つながっていない」(Issue #288)。上流は動くが速さは出荷されない
        ("bn_disconnected_mid", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 8, 4, 0), ("Assemble", 1, 6, 0, 0)]),
        # 採掘 2 台が接して +10% ずつ。ボーナスなしなら採掘 (1台) より遅い精錬が、ボーナス込みで順位が入れ替わるかは数で見る
        ("bn_bonus_rank", [("Mine", 1, 0, 0, 0), ("Mine", 1, 0, 1, 0), ("Smelt", 1, 2, 0, 1), ("Process", 1, 3, 0, 0), ("Assemble", 1, 5, 0, 0)]),
        ("broken_chain", [("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 6, 0, 0), ("Assemble", 1, 8, 0, 0)]),
    ]
    out = []
    for name, items in cases:
        s = State(0, "iron")
        s.pieces = []
        for i, (st, unit, x, y, rot) in enumerate(items):
            s.pieces.append(dict(id=i + 1, stage=stages.index(st), unit=unit, cells=domino_cells(x, y, rot)))
        s.units = {k: [p["unit"] for p in s.pieces if stages[p["stage"]] == k] for k in stages}
        act = sorted(active_ids(s.pieces, len(stages)))
        out.append(dict(name=name, pieces=[dict(stage=st, unit=u, x=x, y=y, rot=r) for (st, u, x, y, r) in items],
                        expected=dict(active=act, capacity={k: base_capacity(s, k) for k in stages},
                                      bottleneck=bottleneck(s), disconnected=[k for k in stages if is_disconnected(s, k)])))
    return out


# ---- 脱出の開拓データ (C# の LineEscape.ClearPoints と同じ式。Issue #121 のモックの案) ----
# 惑星クリア 2 + floor(惑星番号÷3) (惑星0〜2 で 2、3〜5 で 3、6〜8 で 4)。稼いだ額では増えない。実績の分は入れない
ESC_CLEAR_BASE, ESC_CLEAR_PLANETS = 2.0, 3


def frontier_reward(need, earned, planet):
    return float(ESC_CLEAR_BASE + max(0, planet) // ESC_CLEAR_PLANETS)


def escape_report(think=10.0, extras=(0, 5, 10, 20)):
    """惑星0〜3 を賢いプレイヤーで完成させ、そのまま extras 分遊び続けたときの出荷数と開拓データ。"""
    print("惑星  完成まで  " + "  ".join(f"+{e}分(出荷・開拓データ)" for e in extras))
    for planet, (lay, _) in enumerate(PLANETS):
        r = play(True, think, layout=lay, planet=planet, smart=True)
        s, t, nxt = r["s"], r["t"], r["t"]
        need, cells = s.lay["need"], []
        for e in extras:
            while t < r["t"] + e * 60:
                tick(s, 1.0)
                t += 1.0
                if t >= nxt:
                    nxt = t + think
                    player_step_smart(s, True)
            cells.append(f"{s.earned:7.0f}Cr {frontier_reward(need, s.earned, planet):4.0f}")
        print(f"{planet}     {r['t'] / 60:5.1f}分  " + "      ".join(cells))


# ---- 開拓ツリー: 周回の試算 (Issue #77) ----
# 買い方: 遊ぶ速さに効くものを先に (高速化 → 船体 → 値上げ → 着陸資金 → 割引)
FR_ORDER = ["ln_speed", "sp_hull", "sp_sale", "la_credits", "sp_discount", "sp_sale2", "sp_discount2", "la_credits2", "ln_speed2"]


def frontier_shop(levels, data):
    """持っているデータで、FR_ORDER の順に一番安い手を買えるだけ買う。"""
    while True:
        opts = [(fr_cost(levels, n), i, n) for i, n in enumerate(FR_ORDER) if fr_cost(levels, n) is not None]
        opts = [o for o in opts if o[0] <= data]
        if not opts:
            return data
        cost, _, node = min(opts)
        data -= cost
        levels[node] = levels.get(node, 0) + 1


def frontier_report(laps=3, think=10.0):
    """惑星0 から laps 周、100% で脱出し続けたときの完成時間 (開拓ツリーを買う / 買わない)。"""
    print("惑星  工場      必要数(買わない/買う)  完成(買わない)  完成(買う)  もらうデータ  持ち越し  買った段")
    levels, data = {}, 0.0
    for planet in range(len(PLANETS) * laps):
        lay, _ = PLANETS[planet % len(PLANETS)]
        base = play(True, think, layout=lay, planet=planet, smart=True)
        r = play(True, think, layout=lay, planet=planet, smart=True, frontier=levels)
        need0 = ship_need(LAYOUTS[lay], planet, 0)
        need1 = ship_need(LAYOUTS[lay], planet, levels.get("sp_hull", 0))
        reward = frontier_reward(need1, need1, planet)
        data += reward
        data = frontier_shop(levels, data)
        bought = " ".join(f"{k[3:]}{v}" for k, v in levels.items())
        print(f"{planet:<5} {lay:8s}  {need0:6.0f} / {need1:6.0f}       {base['t'] / 60:6.1f}分       {r['t'] / 60:6.1f}分   "
              f"{reward:6.0f}      {data:5.0f}    {bought}")


# ---- 続けて遊ぶ (Issue #179 / #180 / #186) ----
def campaign(seed, planets=10, think=10.0, protocols=True, frontier=None):
    """惑星0 から planets 個、工場を持って続けて遊ぶ (ショップ・Lv1 の直接購入・着陸プロトコル)。
    返り値: 惑星ごとの (酸素の分数, 選んだプロトコル)。酸素の分数 = 工場が動いた時間 × 酸素の減り (節約呼吸・背水の陣)。
    10 分を超えた惑星も、そのまま船ができるまで続ける (やり直しは数えない)。"""
    import random
    rng = random.Random(seed * 7919 + 13)
    prev, held, out = None, {}, []
    for planet in range(planets):
        lay, _ = PLANETS[planet % len(PLANETS)]
        pick = None
        if protocols:
            tmp = State(planet, lay)
            if prev is not None:
                tmp.carry_from(prev)
            tmp.protocols = dict(held)
            pick = proto_pick(tmp, rng)
            held = dict(tmp.protocols)
        r = play(True, think, layout=lay, planet=planet, shop=True, seed=seed, carry=prev, direct=True,
                 protocols=held, frontier=frontier, tmax=3600)
        out.append((r["t"] * proto_drain(r["s"]) / 60.0, pick))
        prev = r["s"]
    return out


def campaign_report(seeds=12, planets=10, think=10.0, protocols=True):
    rows = [campaign(k, planets, think, protocols) for k in range(1, seeds + 1)]
    print(f"惑星0 から {planets} 個続けて ({seeds} 回・プロトコル{'あり' if protocols else 'なし'})。酸素の分 = 平均 (最短〜最長)・10分超えの回数")
    print("惑星  工場      目標(Cr)   酸素の分")
    for planet in range(planets):
        ts = [row[planet][0] for row in rows]
        lay = PLANETS[planet % len(PLANETS)][0]
        over = sum(1 for t in ts if t > OXYGEN_FULL / 60)
        print(f"{planet:<5} {lay:8s} {ship_need(LAYOUTS[lay], planet, 0):9.0f}   {sum(ts) / len(ts):5.1f} ({min(ts):4.1f}〜{max(ts):5.1f})  {over:2d}/{len(ts)}")
    if protocols:
        from collections import Counter
        c = Counter(p for row in rows for _, p in row if p)
        print("よく選ばれたプロトコル:", "  ".join(f"{k}×{v}" for k, v in c.most_common(10)))


def main():
    global FIXED_SHAPE
    ap = argparse.ArgumentParser()
    ap.add_argument("--think", type=float, default=10.0)
    ap.add_argument("--parity", action="store_true")
    ap.add_argument("-v", action="store_true", help="詰まりの移り変わりを表示")
    ap.add_argument("--layout", default="iron", choices=sorted(LAYOUTS), help="工場の表 (iron / glacia / volcan / tempest / elysion = 惑星0〜4、sample = 見本)")
    ap.add_argument("--planet", type=int, default=None, help="惑星番号 (台数の上限 = 3 + 惑星番号)。省くと工場の表の惑星")
    ap.add_argument("--smart", action="store_true", help="値段の割に一番速くなる手を選ぶプレイヤー (目標時間はこちらで合わせた)")
    ap.add_argument("--escape", action="store_true", help="脱出の開拓データ: 惑星0〜3 を完成させ、そのまま遊び続けたときの量 (Issue #76)")
    ap.add_argument("--frontier", type=int, default=0, metavar="LAPS", help="開拓ツリー: 惑星0 から LAPS 周、買う/買わないの完成時間 (Issue #77)")
    ap.add_argument("--all", action="store_true", help="惑星0〜3 をまとめて試算 (目標時間との比較)")
    ap.add_argument("--run", type=int, default=0, metavar="SEEDS", help="惑星0〜9 を工場を持って続けて遊ぶ (ショップ・直接購入・着陸プロトコル) を SEEDS 回")
    ap.add_argument("--planets", type=int, default=10, help="--run で続けて遊ぶ惑星の数 (15 で3周目まで)")
    ap.add_argument("--no-protocols", action="store_true", help="--run で着陸プロトコルを選ばない")
    ap.add_argument("--shop", action="store_true", help="設備は1分ごとのショップでだけ買う (Issue #89): 惑星0〜3 を直接購入と比べる")
    a = ap.parse_args()
    if a.parity:
        FIXED_SHAPE = 1  # ドミノ
        json.dump(parity_scenarios(), sys.stdout, ensure_ascii=False, indent=1)
        print()
        return
    if a.frontier:
        frontier_report(a.frontier, a.think)
        return
    if a.run:
        campaign_report(a.run, a.planets, a.think, not a.no_protocols)
        return
    if a.escape:
        escape_report(a.think)
        return
    if a.shop:
        print("惑星  工場       目標   直接購入(賢い)  ショップ(5回の平均・最短〜最長)")
        for planet, (lay, target) in enumerate(PLANETS):
            base = play(True, a.think, layout=lay, planet=planet, smart=True)
            ts = [play(True, a.think, layout=lay, planet=planet, shop=True, seed=k)["t"] / 60 for k in range(1, 6)]
            print(f"{planet}     {lay:8s} {target:5.1f}分  {base['t'] / 60:8.1f}分       {sum(ts) / len(ts):6.1f}分 ({min(ts):.1f}〜{max(ts):.1f})")
        return
    if a.all:
        print("惑星  工場       目標   ツリーあり(賢い)  ツリーなし(賢い)  ツリーあり(貪欲)")
        for planet, (lay, target) in enumerate(PLANETS):
            rs = [play(True, a.think, layout=lay, planet=planet, smart=True),
                  play(False, a.think, layout=lay, planet=planet, smart=True),
                  play(True, a.think, layout=lay, planet=planet)]
            print(f"{planet}     {lay:8s} {target:5.1f}分  " + "  ".join(f"{r['t'] / 60:8.1f}分     " for r in rs))
        return
    planet = a.planet if a.planet is not None else next((i for i, (l, _) in enumerate(PLANETS) if l == a.layout), 0)
    for use_tree in (False, True):
        r = report(use_tree, a.think, a.layout, planet, a.smart)
        if a.v:
            for t, bn in r["hist"][:40]:
                print(f"     {t / 60:5.1f}分 {LAYOUTS[a.layout]['by_id'][bn]['name']}")


if __name__ == "__main__":
    main()

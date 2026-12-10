#!/usr/bin/env python3
"""新核 (縦切り: 鉄ライン・燃料タンク) の試算。Assets/Scripts/Core/Line/ の鏡写し。

使い方:
  python3 Tools/line_sim.py                 # ツリーなし / ありで、完成までの時間・詰まりの移り変わり
  python3 Tools/line_sim.py --think 20      # プレイヤーが判断する間隔 (秒)
  python3 Tools/line_sim.py --parity        # C# との照合用の期待値 (JSON) を出す

C# (LineDefs / LineTree / LineSim / LineShop) の数字を変えたら、ここも合わせること。
照合テスト (LineParityTests) が CI で落ちて気づける。
"""
import argparse
import json
import math
import sys

# ---- LineDefs ----
MERGE_MULT = 2.5
PRICE_GROWTH = 1.35
BUFFER_CAP = 60.0
SHIP_REQ = 300.0
BASE_SLOT_CAP = 3
TANK_PRICE = 35.0  # ResourceCatalog の燃料タンクの売値

# name, output, inputs (sorted by ResourceId order), base rate, base price, cycles per tank
STAGES = [
    ("Mine", "IronOre", [], 1.0, 15, 4),
    ("Smelt", "Iron", [("IronOre", 1)], 0.25, 30, 4),
    ("Plate", "IronPlate", [("Iron", 1)], 0.125, 60, 2),
    ("Pipe", "Pipe", [("Iron", 2)], 0.125, 60, 1),
    ("Assemble", "FuelTank", [("IronPlate", 2), ("Pipe", 1)], 0.0625, 150, 1),
    ("Ship", None, [("FuelTank", 1)], 0.08, 120, 1),
]
NAMES = {"Mine": "採掘", "Smelt": "精錬", "Plate": "鉄板", "Pipe": "パイプ", "Assemble": "組立", "Ship": "出荷"}
BUFFER_ITEMS = ["IronOre", "Iron", "IronPlate", "Pipe", "FuelTank"]

# ---- LineTree ----
SPEED_PER = 0.25
BUFFER_PER = 30.0
DISCOUNT_PER = 0.10
SALE_PER = 0.20
MERGE_TECH = 0.25
EXTRA_SLOTS = 1
SPEED_COSTS = [200, 700, 2000]
TREE = {
    "speed_mine": dict(max=3, costs=SPEED_COSTS, req=[]),
    "speed_smelt": dict(max=3, costs=SPEED_COSTS, req=[]),
    "speed_process": dict(max=3, costs=SPEED_COSTS, req=[]),
    "speed_assemble": dict(max=3, costs=SPEED_COSTS, req=[]),
    "speed_ship": dict(max=3, costs=SPEED_COSTS, req=[]),
    "buffer": dict(max=2, costs=[300, 1200], req=[]),
    "sale": dict(max=2, costs=[500, 2000], req=[]),
    "discount": dict(max=2, costs=[400, 1600], req=[]),
    "merge_tech": dict(max=1, costs=[3000], req=[("discount", 1)]),
    "extra_slot": dict(max=1, costs=[6000], req=[("merge_tech", 1)]),
}
SPEED_NODE = {"Mine": "speed_mine", "Smelt": "speed_smelt", "Plate": "speed_process", "Pipe": "speed_process",
              "Assemble": "speed_assemble", "Ship": "speed_ship"}


def csround(x):
    """C# の Math.Round (偶数への丸め) と同じ。"""
    return float(round(x))


class State:
    def __init__(self, planet=0):
        self.planet = planet
        self.units = {st[0]: [1] for st in STAGES}
        self.bought = {st[0]: 0 for st in STAGES}
        self.buffer = {r: 0.0 for r in BUFFER_ITEMS}
        self.credits = 0.0
        self.shipped = 0.0
        self.earned = 0.0
        self.play = 0.0
        self.merges = 0
        self.tree = {}

    def lv(self, node):
        return self.tree.get(node, 0)


def merge_mult(s):
    return MERGE_MULT + (MERGE_TECH if s.lv("merge_tech") > 0 else 0)


def capacity(s, stage):
    st = next(x for x in STAGES if x[0] == stage)
    m = merge_mult(s)
    total = 0.0
    for t in s.units[stage]:
        total += m ** max(0, t - 1)
    return st[3] * total * (1.0 + SPEED_PER * s.lv(SPEED_NODE[stage]))


def tanks_per_sec(s, stage):
    st = next(x for x in STAGES if x[0] == stage)
    return capacity(s, stage) / st[5]


def buffer_cap(s):
    return BUFFER_CAP + BUFFER_PER * s.lv("buffer")


def sale_price(s):
    return TANK_PRICE * (1.0 + SALE_PER * s.lv("sale"))


def slot_cap(s):
    return BASE_SLOT_CAP + max(0, s.planet) + (EXTRA_SLOTS if s.lv("extra_slot") > 0 else 0)


def price(s, stage):
    st = next(x for x in STAGES if x[0] == stage)
    return csround(st[4] * PRICE_GROWTH ** s.bought[stage] * max(0.1, 1.0 - DISCOUNT_PER * s.lv("discount")))


def tick(s, dt):
    cap = buffer_cap(s)
    want, demand = [], {}
    for name, out, ins, *_ in STAGES:
        w = capacity(s, name) * dt
        if out is not None:
            w = min(w, max(0.0, cap - s.buffer[out]))
        want.append(w)
        for item, n in ins:
            demand[item] = demand.get(item, 0.0) + n * w
    ratio = {}
    for item, d in demand.items():
        ratio[item] = min(1.0, s.buffer[item] / d) if d > 1e-12 else 1.0
    cycles = []
    for i, (name, out, ins, *_) in enumerate(STAGES):
        r = 1.0
        for item, _ in ins:
            r = min(r, ratio[item])
        cycles.append(want[i] * r)
    for i, (name, out, ins, *_) in enumerate(STAGES):
        for item, n in ins:
            s.buffer[item] = max(0.0, s.buffer[item] - n * cycles[i])
    earned = 0.0
    p = sale_price(s)
    for i, (name, out, ins, *_) in enumerate(STAGES):
        if out is not None:
            s.buffer[out] = s.buffer[out] + cycles[i]
        else:
            s.shipped += cycles[i]
            earned += cycles[i] * p
    s.credits += earned
    s.earned += earned
    s.play += dt
    return earned


def bottleneck(s):
    best, mn = STAGES[0][0], float("inf")
    for st in STAGES:
        v = tanks_per_sec(s, st[0])
        if v < mn - 1e-12:
            mn, best = v, st[0]
    return best


def try_buy(s, stage):
    if len(s.units[stage]) >= slot_cap(s):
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
    for t in s.units[stage]:
        counts[t] = counts.get(t, 0) + 1
    for t in sorted(counts):
        if counts[t] >= 2:
            return t
    return 0


def try_merge(s, stage, tier=0):
    if tier <= 0:
        tier = lowest_pair(s, stage)
    if tier <= 0 or s.units[stage].count(tier) < 2:
        return 0
    s.units[stage].remove(tier)
    s.units[stage].remove(tier)
    s.units[stage].append(tier + 1)
    s.units[stage].sort(reverse=True)
    s.merges += 1
    return tier + 1


def tree_cost(s, node):
    n = TREE[node]
    lv = s.lv(node)
    return -1 if lv >= n["max"] else n["costs"][min(lv, len(n["costs"]) - 1)]


def tree_available(s, node):
    n = TREE[node]
    return s.lv(node) < n["max"] and all(s.lv(r) >= l for r, l in n["req"])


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
TREE_ORDER = ["sale", "buffer", "discount", "merge_tech", "extra_slot"]


def player_step(s, use_tree):
    """いちばん遅い工程に手を入れる。返り値: 何をしたか (ログ用)。"""
    bn = bottleneck(s)
    if len(s.units[bn]) < slot_cap(s):
        if try_buy(s, bn):
            return "buy", bn
        return "wait_money", bn
    if try_merge(s, bn):
        return "merge", bn
    if use_tree:
        node = SPEED_NODE[bn]
        if tree_available(s, node):
            return ("tree", node) if try_tree(s, node) else ("wait_money", node)
        for node in TREE_ORDER:
            if tree_available(s, node):
                return ("tree", node) if try_tree(s, node) else ("wait_money", node)
    return "stuck", bn


def play(use_tree=True, think=10.0, dt=1.0, need=SHIP_REQ, tmax=3 * 3600):
    s = State()
    t, nxt = 0.0, 0.0
    hist, last_bn = [], None
    counts = {"buy": 0, "merge": 0, "tree": 0}
    stuck = poor = 0.0
    ceiling_at = None
    while s.shipped < need and t < tmax:
        tick(s, dt)
        t += dt
        if t >= nxt:
            nxt = t + think
            act, what = player_step(s, use_tree)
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


def report(use_tree, think):
    r = play(use_tree, think)
    s = r["s"]
    print(f"ツリー{'あり' if use_tree else 'なし'} (判断 {think:.0f}秒ごと): 完成 {r['t'] / 60:.1f}分  "
          f"買う {r['counts']['buy']} / マージ {r['counts']['merge']} / ツリー {r['counts']['tree']}  "
          f"お金待ち {r['poor'] / 60:.1f}分  手が無い {r['stuck'] / 60:.1f}分  "
          f"詰まりの移動 {len(r['hist'])}回 (最長 {r['gap_max'] / 60:.1f}分)")
    print("   最終の設備:", "  ".join(f"{NAMES[k]}{sorted(v, reverse=True)}" for k, v in s.units.items()))
    if use_tree:
        print("   ツリー:", ", ".join(f"{k}{v}" for k, v in s.tree.items()) or "なし")
    return r


# ---- C# との照合 ----
def parity_scenarios():
    """決まった手順で進めた結果。LineParityTests が同じ手順を C# で再生して比べる。"""
    out = []

    def run(name, credits, actions, dt, steps):
        s = State()
        s.credits = credits
        log = []
        for i in range(steps):
            for (at, kind, arg) in actions:
                if at == i:
                    if kind == "buy":
                        ok = try_buy(s, arg)
                    elif kind == "merge":
                        ok = try_merge(s, arg) > 0
                    else:
                        ok = try_tree(s, arg)
                    log.append(bool(ok))
            tick(s, dt)
        out.append(dict(
            name=name, credits=credits, dt=dt, steps=steps,
            actions=[dict(at=a, kind=k, arg=g) for (a, k, g) in actions],
            expected=dict(credits=s.credits, shipped=s.shipped, earned=s.earned,
                          buffer=s.buffer, units={k: sorted(v, reverse=True) for k, v in s.units.items()},
                          ok=log, bottleneck=bottleneck(s))))

    run("start", 0.0, [], 0.5, 1200)
    run("rich", 5000.0, [
        (0, "buy", "Smelt"), (0, "buy", "Smelt"), (10, "merge", "Smelt"),
        (20, "buy", "Plate"), (20, "buy", "Pipe"), (30, "tree", "speed_assemble"),
        (40, "buy", "Assemble"), (60, "buy", "Ship"), (80, "tree", "buffer"),
        (100, "tree", "discount"), (120, "buy", "Mine"), (140, "tree", "sale"),
        (150, "merge", "Mine"), (160, "buy", "Assemble"), (170, "merge", "Assemble"),
        (200, "tree", "merge_tech"), (210, "buy", "Ship"), (220, "merge", "Ship"),
    ], 1.0, 900)
    run("frame", 200.0, [(0, "buy", "Smelt"), (600, "buy", "Smelt"), (601, "merge", "Smelt")], 1.0 / 60.0, 3600)
    return dict(scenarios=out)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--think", type=float, default=10.0)
    ap.add_argument("--parity", action="store_true")
    ap.add_argument("-v", action="store_true", help="詰まりの移り変わりを表示")
    a = ap.parse_args()
    if a.parity:
        json.dump(parity_scenarios(), sys.stdout, ensure_ascii=False, indent=1)
        print()
        return
    for use_tree in (False, True):
        r = report(use_tree, a.think)
        if a.v:
            for t, bn in r["hist"][:40]:
                print(f"     {t / 60:5.1f}分 {NAMES[bn]}")


if __name__ == "__main__":
    main()

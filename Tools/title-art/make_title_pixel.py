"""タイトル画面の絵 (ドット絵版。不時着した惑星の発射場) を作る。

前の版 (Tools/design-mock-title の SVG を export.cjs で書き出したもの) の置き換え。
1 ドット = 4px で 480x270 ドットに描き、4 倍 (最近傍) に広げて 1920x1080 にする。

出力:
  Assets/Resources/Backgrounds/title_back.png   空・星・大きな惑星・小さな月・山並み (不透明。横に伸ばす)
  Assets/Resources/Backgrounds/title_right.png  発射塔・作りかけの帰還船・発射台 (透過。右端からの距離を保つ)
  Assets/Resources/Backgrounds/title_front.png  地面・墜落した船・居住ドーム・精錬所・ベルト・暗がり (透過。横に伸ばす)
  Assets/Resources/Title/title_fx.json          動く部品の一覧 (座標は 1920x1080)

決まりごと:
  - 帰還船の輪郭は Tools/make_escape_art.py の BODY と同じ (脱出の演出がここから切り出す)。絵を描き変えたら、続けて
    python3 Tools/make_escape_art.py を流して Resources/Escape を作り直す。
  - 右の層の動く部品 (発射塔の灯り・溶接の火花・発射台の灯り・蒸気) は前の版と同じ位置。発射塔と発射台はそこに合わせて描く。
  - ロゴ・ボタンの下 (x 360-1560, y 868-980) は暗く平らにして、建物を置かない。
使い方: python3 Tools/title-art/make_title_pixel.py
"""
import json
import math
import os
import random

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
BG = os.path.join(ROOT, "Assets/Resources/Backgrounds")
FX = os.path.join(ROOT, "Assets/Resources/Title/title_fx.json")

P = 4                 # 1 ドットの大きさ (px)
W, H = 480, 270       # ドットの数

BAYER = np.array([[0, 8, 2, 10], [12, 4, 14, 6], [3, 11, 1, 9], [15, 7, 13, 5]]) / 16.0 + 1 / 32.0

INK = (8, 18, 24)


def hexc(c):
    return "#%02X%02X%02X" % c[:3]


def new(transparent):
    a = np.zeros((H, W, 4), np.uint8)
    if not transparent:
        a[..., 3] = 255
    return a


def put(a, x, y, c, alpha=255):
    x, y = int(x), int(y)
    if 0 <= x < W and 0 <= y < H:
        a[y, x, :3] = c[:3]
        a[y, x, 3] = alpha


def rect(a, x0, y0, x1, y1, c):
    """x0..x1-1, y0..y1-1 を塗る。"""
    x0, y0, x1, y1 = max(0, int(x0)), max(0, int(y0)), min(W, int(x1)), min(H, int(y1))
    if x1 > x0 and y1 > y0:
        a[y0:y1, x0:x1, :3] = c[:3]
        a[y0:y1, x0:x1, 3] = 255


def dith(x, y, t):
    """t (0..1) の割合で True になる市松の網点。"""
    return t > BAYER[y % 4, x % 4]


def mix(c0, c1, t):
    return tuple(int(round(int(c0[i]) + (int(c1[i]) - int(c0[i])) * t)) for i in range(3))


def ramp(cols, t, x, y):
    """色の段 cols の上を t (0..1) で進む。段の間は網点で混ぜる (ドット絵のグラデーション)。"""
    t = min(max(t, 0.0), 0.9999) * (len(cols) - 1)
    i = int(t)
    f = t - i
    return cols[i + 1] if dith(x, y, f) else cols[i]


def inside(poly, x, y):
    n, c = len(poly), False
    j = n - 1
    for i in range(n):
        xi, yi = poly[i]
        xj, yj = poly[j]
        if (yi > y) != (yj > y) and x < (xj - xi) * (y - yi) / (yj - yi) + xi:
            c = not c
        j = i
    return c


def fill_poly(a, poly, color_at):
    xs = [p[0] for p in poly]
    ys = [p[1] for p in poly]
    for y in range(max(0, int(min(ys))), min(H, int(max(ys)) + 1)):
        for x in range(max(0, int(min(xs))), min(W, int(max(xs)) + 1)):
            if inside(poly, x + 0.5, y + 0.5):
                c = color_at(x, y)
                if c is not None:
                    put(a, x, y, c)


def outline(a, mask, c):
    """mask の内側で、外と接しているドットを c にする。"""
    h, w = mask.shape
    for y in range(h):
        for x in range(w):
            if not mask[y, x]:
                continue
            for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
                nx, ny = x + dx, y + dy
                if not (0 <= nx < w and 0 <= ny < h) or not mask[ny, nx]:
                    put(a, x, y, c)
                    break


def line(a, x0, y0, x1, y1, c):
    n = int(max(abs(x1 - x0), abs(y1 - y0))) + 1
    for i in range(n + 1):
        t = i / max(1, n)
        put(a, round(x0 + (x1 - x0) * t), round(y0 + (y1 - y0) * t), c)


def noise1(x, seed, octaves=3):
    v, amp, freq = 0.0, 1.0, 1.0
    for o in range(octaves):
        v += amp * math.sin(x * 0.031 * freq + seed * 1.7 + o * 2.3) * 0.6 + amp * math.sin(x * 0.053 * freq + seed + o) * 0.4
        amp *= 0.5
        freq *= 2.1
    return v


def upscale(a):
    return Image.fromarray(a, "RGBA").resize((W * P, H * P), Image.NEAREST)


# ============================================================ 奥: 空・星・惑星・山並み

SKY = [(3, 7, 13), (5, 13, 22), (8, 21, 32), (12, 32, 44), (18, 46, 56), (30, 66, 70)]
HORIZON_Y = 176


def build_back(rng, fx):
    a = new(False)
    # 空 (上は暗く、地平線に向かってティールのもや)
    for y in range(H):
        for x in range(W):
            t = (y / HORIZON_Y) ** 1.6
            put(a, x, y, ramp(SKY, t, x, y))
    # 星雲の帯 (左下から右上へ。うすい網点)
    for y in range(0, 160):
        for x in range(W):
            d = abs((y - 150) + (x * 0.32)) - 26 + 10 * noise1(x * 2 + y, 4)
            if d < 0 and dith(x, y, min(0.55, -d / 40)):
                base = tuple(a[y, x, :3])
                put(a, x, y, mix(base, (36, 70, 92), 0.45))
    # 星 (動かないもの)。大きな惑星とロゴの真ん中は控えめ
    for _ in range(260):
        x, y = rng.randrange(W), rng.randrange(0, 168)
        lv = rng.random()
        c = (232, 251, 248) if lv > 0.8 else (150, 190, 196) if lv > 0.4 else (70, 110, 120)
        put(a, x, y, c)
    for _ in range(9):  # 十字の星
        x, y = rng.randrange(150, W - 20), rng.randrange(6, 150)
        put(a, x, y, (255, 255, 255))
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            put(a, x + dx, y + dy, (120, 170, 176))

    # 大きな惑星 (左。夕日の色の縞。右上から光)
    cx, cy, r = 18, 118, 50
    bands = [(206, 120, 64), (172, 88, 52), (222, 150, 86), (150, 74, 46), (196, 110, 60), (230, 168, 104)]
    lx, ly, lz = 0.75, -0.45, 0.5
    ln = math.sqrt(lx * lx + ly * ly + lz * lz)
    for y in range(cy - r - 2, cy + r + 3):
        for x in range(max(0, cx - r - 2), cx + r + 3):
            dx, dy = (x + 0.5 - cx) / r, (y + 0.5 - cy) / r
            d2 = dx * dx + dy * dy
            if d2 > 1:
                if d2 < 1.09 and dith(x, y, 0.5):  # 大気のふち
                    put(a, x, y, mix(tuple(a[y, x, :3]), (120, 200, 190), 0.35))
                continue
            nz = math.sqrt(1 - d2)
            lit = (dx * lx + dy * ly + nz * lz) / ln
            bi = int(dy * 6.5 + 0.22 * math.sin(dx * 5.0) + 20) % len(bands)
            c = bands[bi]
            shade = (30, 16, 22)
            t = min(1, max(0, (0.35 - lit) / 0.55))
            c = shade if dith(x, y, t) else (mix(c, (255, 222, 176), 0.22) if dith(x, y, min(1, max(0, (lit - 0.62) / 0.3))) else c)
            put(a, x, y, c)
    # 小さな月 (右上)
    mx, my, mr = 452, 44, 6
    for y in range(my - mr, my + mr + 1):
        for x in range(mx - mr, mx + mr + 1):
            dx, dy = x + 0.5 - mx, y + 0.5 - my
            if dx * dx + dy * dy <= mr * mr:
                lit = (dx * 0.7 - dy * 0.5) / mr
                c = (200, 220, 216) if lit > 0.2 else (140, 166, 168) if lit > -0.3 else (60, 82, 90)
                put(a, x, y, c)
    for x, y in ((450, 42), (454, 47), (449, 47)):
        put(a, x, y, (100, 124, 130))

    # 地平線のもや (うすい明るい帯)
    for y in range(HORIZON_Y - 22, HORIZON_Y + 4):
        for x in range(W):
            t = 1 - abs(y - (HORIZON_Y - 6)) / 16
            if t > 0 and dith(x, y, t * 0.45):
                put(a, x, y, mix(tuple(a[y, x, :3]), (70, 120, 116), 0.35))

    # 山並み: 遠い台地 → 近い岩山 (平らな頂上と尖った岩)
    far = [(16, 38, 46), (20, 46, 54)]
    near = [(9, 22, 28), (12, 28, 34)]
    for x in range(W):
        h1 = HORIZON_Y - 10 + 9 * noise1(x, 1)
        h1 = round(h1 / 3) * 3 if (x // 37) % 2 == 0 else h1  # 台地 (ところどころ平ら)
        for y in range(int(h1), H):
            put(a, x, y, far[1] if dith(x, y, 0.3 + (y - h1) / 60) else far[0])
        put(a, x, int(h1), (40, 78, 82))  # 頂上の縁の光
    for x in range(W):
        h2 = HORIZON_Y + 6 + 7 * noise1(x * 1.4, 7)
        if 60 < x < 110 or 250 < x < 300:
            h2 -= max(0, 14 - abs((x % 50) - 25)) * 0.9  # 尖った岩
        for y in range(int(h2), H):
            put(a, x, y, near[1] if dith(x, y, 0.25) else near[0])
        put(a, x, int(h2), (26, 52, 58))
    # 下は地面の色 (前の層が覆う)
    for y in range(214, H):
        for x in range(W):
            put(a, x, y, (9, 22, 28))

    # 動く部品: またたく星 (1 ドット)・流れ星
    for _ in range(80):
        x, y = rng.randrange(60, W), rng.randrange(0, 160)
        if (x - cx) ** 2 + (y - cy) ** 2 < (r + 4) ** 2:
            continue
        o = round(0.3 + 0.65 * rng.random(), 2)
        fx.append(dict(k="tw", layer="back", circle=False, x=x * P, y=y * P, w=P, h=P, color="#E8FBF8", o=o, L=0,
                       dur=round(2.4 + 3 * rng.random(), 1), delay=round(-5 * rng.random(), 1)))
    fx.append(dict(k="meteor", layer="back", circle=False, x=0, y=0, w=240, h=4, color="#E8FBF8", o=1, L=0, dur=12, delay=-8))
    return a


# ============================================================ 右: 発射塔・帰還船・発射台

# 帰還船の輪郭 (px。Tools/make_escape_art.py の BODY と同じ)
BODY = [(1324, 326), (1342, 344), (1362, 376), (1376, 410), (1380, 444),
        (1380, 680), (1424, 758), (1424, 802), (1380, 780), (1380, 800),
        (1362, 802), (1362, 822), (1288, 822), (1288, 802), (1268, 800),
        (1268, 780), (1222, 802), (1222, 758), (1268, 680),
        (1268, 444), (1272, 410), (1286, 376), (1306, 344)]

TOWER_DARK = (14, 30, 38)
TOWER_MID = (28, 52, 60)
TOWER_LIT = (255, 184, 106)


def build_right(fx_old, fx):
    a = new(True)
    # ---- 発射塔 (x 1404-1480, y 284-872) ----
    L0, L1, R0, R1 = 351, 353, 368, 370
    top, bot = 71, 218
    rect(a, L0, top, L1, bot, TOWER_MID)
    rect(a, R0, top, R1, bot, TOWER_MID)
    rect(a, L0, top, L0 + 1, bot, (60, 80, 84))           # 左の柱の光
    for y in range(top + 4, bot - 2, 10):                    # 筋交い
        line(a, L1, y, R0 - 1, y + 9, TOWER_DARK)
        line(a, R0 - 1, y, L1, y + 9, TOWER_DARK)
        rect(a, L1, y, R0, y + 1, (20, 40, 48))
    for y in (107, 150, 190):                                # 横の板 (灯りはここの右端)
        rect(a, 349, y, 372, y + 3, (24, 44, 52))
        rect(a, 349, y, 372, y + 1, (48, 74, 80))
    # 上の台とクレーンの腕 (先の灯りは x 1281, y 290)
    rect(a, 350, top, 371, top + 4, (24, 44, 52))
    for x in range(320, 351):
        th = 2 if x < 330 else 3
        rect(a, x, 72, x + 1, 72 + th, (24, 44, 52))
    line(a, 324, 72, 351, 66, (40, 62, 68))
    rect(a, 323, 75, 324, 85, (40, 62, 68))                   # 吊りワイヤ
    rect(a, 322, 85, 325, 86, (90, 110, 116))
    # 帰還船へ伸びる給電の腕
    for y in (117, 162):
        rect(a, 344, y, 351, y + 3, (24, 44, 52))
        rect(a, 344, y, 351, y + 1, (60, 84, 90))

    # ---- 帰還船 (作りかけ。右の外板が一部はがれていて、そこを溶接している) ----
    body = [(x / P, y / P) for x, y in BODY]
    mask = np.zeros((H, W), bool)

    def ship(x, y):
        mask[y, x] = True
        if y < 103:  # 先端の円すい
            return (255, 190, 120) if x < 328 else (255, 138, 61) if x < 336 else (196, 90, 40)
        if y >= 200:  # 噴射口
            return (60, 74, 82) if x < 334 else (40, 52, 58)
        if x < 317 or x > 344:  # 翼
            return (240, 122, 44) if x < 317 else (180, 80, 32)
        rel = (x - 317) / 28
        c = (242, 246, 242) if rel < 0.12 else (214, 222, 222) if rel < 0.72 else (150, 166, 172)
        if rel > 0.6 and dith(x, y, (rel - 0.6) * 2):
            c = (150, 166, 172)
        return c

    fill_poly(a, body, ship)
    # 外板の継ぎ目
    for y in (120, 145, 176):
        for x in range(317, 345):
            if mask[y, x]:
                put(a, x, y, (170, 184, 188) if x < 338 else (118, 134, 140))
    # 窓
    wx, wy = 331, 130
    for y in range(wy - 5, wy + 6):
        for x in range(wx - 5, wx + 6):
            d = math.hypot(x + 0.5 - wx, y + 0.5 - wy)
            if d <= 5:
                put(a, x, y, INK if d > 4.2 else (200, 210, 210) if d > 3.3 else (70, 214, 200))
    put(a, wx - 2, wy - 2, (232, 255, 250))
    put(a, wx - 1, wy - 2, (160, 240, 230))
    # 黄色と黒の帯
    for y in range(160, 165):
        for x in range(317, 345):
            if mask[y, x]:
                put(a, x, y, (255, 138, 61) if (x + y) % 6 < 3 else INK)
    # はがれた外板 (中の骨組み)。溶接の火花は x 1374, y 636
    for y in range(148, 160):
        for x in range(337, 345):
            if mask[y, x]:
                put(a, x, y, (90, 104, 110) if (y % 4 == 0 or x == 340) else (26, 38, 46))
    # 扉と灯り
    rect(a, 326, 168, 333, 175, INK)
    rect(a, 327, 169, 332, 174, (30, 44, 52))
    rect(a, 328, 170, 331, 171, (255, 180, 100))
    # ティールの線
    for x in range(317, 345):
        if mask[184, x]:
            put(a, x, 184, (70, 214, 200))
            put(a, x, 185, (40, 150, 140))
    outline(a, mask, INK)

    # ---- 発射台 (y 836-876。灯りは y 856 に並ぶ) ----
    rect(a, 296, 209, 363, 211, (52, 74, 80))
    rect(a, 296, 211, 363, 219, (14, 28, 34))
    rect(a, 294, 211, 296, 219, (8, 18, 24))
    rect(a, 363, 211, 365, 219, (8, 18, 24))
    for x in range(298, 362, 6):
        rect(a, x, 212, x + 1, 219, (20, 38, 44))
    rect(a, 322, 205, 341, 209, (24, 40, 46))                 # 噴射口の受け
    for x in (300, 314, 346, 358):
        rect(a, x, 219, x + 2, 222, (10, 22, 28))

    # 動く部品: 右の層は前の版と同じ (発射塔の灯り・溶接・発射台の灯り・蒸気)
    for d in fx_old:
        if d.get("layer") == "right":
            fx.append(d)
    return a


# ============================================================ 手前: 地面・墜落した船・居住ドーム・精錬所・ベルト

GROUND_Y = 219


def win(fx, rng, x, y, color=None):
    c = color or rng.choice(["#FFC274", "#FFB35C", "#FFD08A", "#9FF0E6"])
    fx.append(dict(k="win", layer="front", circle=False, x=x * P, y=y * P, w=P, h=P, color=c, o=1, L=0,
                   dur=round(3 + 6 * rng.random(), 1), delay=round(-9 * rng.random(), 1)))


def blink(fx, x, y, delay=0.0):
    fx.append(dict(k="blink", layer="front", circle=False, x=x * P, y=y * P, w=P + 2, h=P + 2, color="#FF8A3D", o=1, L=0,
                   dur=2, delay=delay))


def build_front(rng, fx):
    a = new(True)
    # ---- 地面 ----
    gtop = []
    for x in range(W):
        g = GROUND_Y + (0 if 280 < x < 380 else round(1.2 * noise1(x * 3, 11)))
        gtop.append(g)
        for y in range(g, H):
            t = (y - g) / 40
            put(a, x, y, ramp([(30, 48, 52), (16, 30, 34), (10, 20, 24), (6, 12, 16)], t, x, y))
        put(a, x, g, (52, 78, 80))
    for _ in range(70):  # 小石
        x = rng.randrange(W)
        y = rng.randrange(GROUND_Y + 3, H - 4)
        put(a, x, y, (40, 60, 62))
        put(a, x + 1, y, (22, 36, 40))

    # ---- 墜落した船 (左。斜めに地面へ刺さっている) ----
    hull = [(2, 190), (8, 184), (70, 196), (96, 206), (104, 214), (100, GROUND_Y + 1), (4, GROUND_Y + 1), (0, 205)]
    hm = np.zeros((H, W), bool)

    def hullc(x, y):
        hm[y, x] = True
        u = (y - (184 + (x - 8) * 0.19)) / 26
        c = (176, 190, 194) if u < 0.12 else (138, 154, 160) if u < 0.5 else (96, 110, 118) if u < 0.8 else (58, 70, 78)
        if x % 14 == 0 and u > 0.1:  # 外板の継ぎ目
            c = (70, 84, 92)
        if (x - 36) ** 2 / 90 + (y - 205) ** 2 / 14 < 1 and dith(x, y, 0.7):  # こげ跡
            c = (40, 42, 46)
        return c

    fill_poly(a, hull, hullc)
    for x in range(10, 96):  # オレンジの帯
        y = int(194 + (x - 8) * 0.19)
        if hm[y, x]:
            put(a, x, y, (240, 122, 44))
            put(a, x, y + 1, (180, 80, 32))
    for x0 in (20, 34, 48):  # 割れた窓
        y0 = int(190 + (x0 - 8) * 0.19)
        rect(a, x0, y0, x0 + 4, y0 + 3, (20, 50, 56))
        put(a, x0 + 1, y0, (70, 140, 136))
    wing = [(40, 194), (52, 166), (58, 168), (56, 197)]        # 折れて立った翼
    fill_poly(a, wing, lambda x, y: (240, 122, 44) if x < 53 else (180, 80, 32))
    line(a, 52, 166, 58, 168, INK)
    rect(a, 0, 186, 4, 205, (40, 40, 44))                      # ちぎれた後ろ
    for y in range(186, 205, 3):
        put(a, 4, y, (255, 170, 90))                           # 火の粉
    outline(a, hm, INK)
    # 墜落した船の煙 (ゆっくり)
    for i in range(4):
        fx.append(dict(k="puff", layer="front", circle=True, x=4 * P, y=184 * P, w=24, h=24, color="#7E9396", o=1, L=0,
                       dur=11.0, delay=round(-i * 2.7, 1)))

    # ---- 居住ドーム ----
    dx0, dr = 126, 18
    for y in range(GROUND_Y - dr, GROUND_Y + 1):
        for x in range(dx0 - dr, dx0 + dr + 1):
            d = math.hypot(x + 0.5 - dx0, y + 0.5 - GROUND_Y)
            if d <= dr:
                lit = (dx0 - x) / dr
                c = (16, 40, 46) if d > dr - 1 else ramp([(28, 62, 66), (46, 94, 98), (72, 134, 132)], (lit + 1) / 2, x, y)
                put(a, x, y, c)
    for x in range(dx0 - dr + 2, dx0 + dr - 1):
        put(a, x, GROUND_Y - 6, (16, 40, 46))
    rect(a, dx0 - 3, GROUND_Y - 7, dx0 + 3, GROUND_Y, (10, 24, 28))  # 扉
    rect(a, dx0 - 1, GROUND_Y - 5, dx0 + 1, GROUND_Y - 4, (255, 194, 116))
    for x in range(dx0 - 13, dx0 + 14, 4):
        if abs(x - dx0) > 4:
            rect(a, x, GROUND_Y - 11, x + 2, GROUND_Y - 9, (10, 24, 28))
            win(fx, rng, x, GROUND_Y - 11)
    # アンテナ
    ax = 150
    rect(a, ax, 176, ax + 1, GROUND_Y, (40, 62, 68))
    line(a, ax - 4, GROUND_Y, ax, 196, (30, 50, 56))
    line(a, ax + 5, GROUND_Y, ax + 1, 196, (30, 50, 56))
    for y, w in ((180, 7), (181, 6), (182, 4)):
        rect(a, ax - w + 1, y, ax + 1, y + 1, (120, 150, 150))
    blink(fx, ax, 174, delay=-0.6)
    # 太陽電池
    for i in range(4):
        x = 160 + i * 9
        rect(a, x, GROUND_Y - 6, x + 8, GROUND_Y - 4, (30, 70, 96))
        rect(a, x, GROUND_Y - 6, x + 8, GROUND_Y - 5, (70, 130, 160))
        rect(a, x + 3, GROUND_Y - 4, x + 4, GROUND_Y, (30, 50, 56))

    # ---- 左のベルト (墜落した船から集めた部品を運ぶ) ----
    belt(a, fx, 14, 82, 225, +1)

    # ---- 精錬所 (右) ----
    sx0, sx1, stop = 388, 428, 188
    rect(a, sx0, stop, sx1, GROUND_Y, (20, 40, 46))
    rect(a, sx0, stop, sx1, stop + 2, (46, 76, 80))
    rect(a, sx0, stop, sx0 + 1, GROUND_Y, (52, 84, 88))
    for x in range(sx0 + 4, sx1 - 3, 6):
        rect(a, x, stop + 8, x + 3, stop + 11, (10, 22, 26))
        win(fx, rng, x + 1, stop + 9)
    rect(a, sx0 + 4, GROUND_Y - 10, sx0 + 12, GROUND_Y, (10, 22, 26))  # 搬入口
    rect(a, sx0 + 5, GROUND_Y - 9, sx0 + 11, GROUND_Y - 8, (255, 138, 61))
    cx0, cx1, ctop = 404, 409, 160                                   # 煙突
    rect(a, cx0, ctop, cx1, stop, (30, 52, 58))
    rect(a, cx0, ctop, cx0 + 1, stop, (60, 92, 96))
    rect(a, cx0 - 1, ctop, cx1 + 1, ctop + 2, (46, 76, 80))
    for y in range(ctop + 6, stop, 8):
        rect(a, cx0, y, cx1, y + 1, (255, 138, 61))
    for i in range(5):
        fx.append(dict(k="puff", layer="front", circle=True, x=(cx0 + 1) * P, y=(ctop - 4) * P, w=24, h=24, color="#9DB6B8",
                       o=1, L=0, dur=9.0, delay=round(-i * 1.8, 1)))
    blink(fx, cx1 + 1, ctop + 3)
    # 帰還船へ送る管
    rect(a, 372, 204, sx0, 206, (40, 62, 68))
    rect(a, 372, 204, sx0, 205, (80, 110, 112))
    for x in range(374, sx0, 5):
        put(a, x, 206, (24, 40, 46))
    # タンク
    for tx in (432, 449):
        for y in range(196, GROUND_Y):
            for x in range(tx, tx + 14):
                rel = (x - tx) / 13
                put(a, x, y, ramp([(80, 120, 120), (46, 84, 88), (24, 48, 54)], rel, x, y))
        for x in range(tx + 2, tx + 12):
            put(a, x, 195, (46, 84, 88))
        rect(a, tx, 205, tx + 14, 206, (255, 138, 61))
        rect(a, tx - 1, 196, tx, GROUND_Y, INK)
        rect(a, tx + 14, 196, tx + 15, GROUND_Y, INK)
    blink(fx, 456, 192, delay=-1.0)
    # 右のベルト (精錬所から発射台へ)
    belt(a, fx, 384, 470, 225, -1)

    # ---- 暗がり (四隅と、ボタンの背後) ----
    for y in range(H):
        for x in range(W):
            nx, ny = (x - W / 2) / (W / 2), (y - H / 2) / (H / 2)
            v = max(0.0, (nx * nx * 0.55 + ny * ny * 0.75) - 0.42)
            bottom = max(0.0, (y - 228) / 42) * 0.55
            k = min(0.85, v * 0.9 + bottom)
            k = round(k * 6) / 6  # 段にする (ドット絵らしく)
            if k <= 0:
                continue
            al = a[y, x, 3] / 255
            src = a[y, x, :3].astype(float)
            out_a = al + k * (1 - al)
            col = (src * al * (1 - k)) / max(out_a, 1e-6)
            a[y, x, :3] = col.astype(np.uint8)
            a[y, x, 3] = int(round(out_a * 255))
    return a


def belt(a, fx, x0, x1, y, direction):
    rect(a, x0, y, x1, y + 2, (40, 60, 64))
    rect(a, x0, y + 2, x1, y + 3, (14, 26, 30))
    for x in range(x0, x1, 3):
        put(a, x, y + 1, (24, 40, 44))
    for x in range(x0 + 2, x1, 10):
        rect(a, x, y + 3, x + 1, y + 6, (20, 34, 38))
    step = 12  # 荷物の間隔 (ドット)。L ずつ進んで戻るのを繰り返すと、流れて見える
    for i, x in enumerate(range(x0 + 1, x1 - step, step)):
        for k, col in enumerate(("#FFB35C", "#9FF0E6")):
            fx.append(dict(k="cargo", layer="front", circle=False, x=(x + k * step // 2) * P, y=(y - 2) * P, w=8, h=8,
                           color=col, o=1, L=step * P * direction, dur=3, delay=round(-((i + k * 0.5) % 1) * 3, 2)))


def main():
    rng = random.Random(57)
    with open(FX, encoding="utf-8") as f:
        old = json.load(f)["items"]
    fx = []
    back = build_back(rng, fx)
    right = build_right(old, fx)
    front = build_front(rng, fx)
    upscale(back).convert("RGB").save(os.path.join(BG, "title_back.png"))
    upscale(right).save(os.path.join(BG, "title_right.png"))
    upscale(front).save(os.path.join(BG, "title_front.png"))
    data = {"note": "Tools/title-art/make_title_pixel.py で作ったタイトルの動く部品 (座標は 1920x1080。ドット絵版)", "items": fx}
    with open(FX, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
    print("fx", len(fx))


if __name__ == "__main__":
    main()

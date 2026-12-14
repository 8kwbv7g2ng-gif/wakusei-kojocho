"""タイトル画面の絵 (ドット絵。不時着した惑星の発射場) と、ボタンの鉄板 (Issue #163) を作る。

1 ドット = 4px の設計 (480x270 ドット = 1920x1080 の画面) で描き、1 ドット = 1px のまま書き出す。
ゲームは Point (最近傍) で広げて出す。Resources/Title はドット絵の取り込み設定 (圧縮しない・Point・2の累乗に伸ばさない)。

出力 (Assets/Resources/Title/):
  title_back.png   空・オーロラ・昇る大きな月・山並み・左の崖 (不透明。横に伸ばす)
  title_right.png  投光器・塔型クレーン・発射塔・足場と作業員・作りかけの帰還船・発射台 (透過。右端からの距離を保つ)
  title_front.png  地面・墜落した船・居住ドーム・精錬所・ベルト・手前の配管・暗がり (透過。横に伸ばす)
  title_fx.json    動く部品の一覧 (座標は 1920x1080)
  btn_primary.png / btn_steel.png / btn_danger.png / btn_small.png / btn_tape.png  ボタンの鉄板と立入禁止のテープ

決まりごと:
  - 帰還船の輪郭は Tools/make_escape_art.py の BODY と同じ (脱出の演出がここから切り出す)。絵を描き変えたら
    python3 Tools/make_escape_art.py を流して Resources/Escape を作り直す。
  - 右の層の動く部品 (発射塔の灯り・溶接・発射台の灯り・蒸気) は前の版と同じ位置。発射塔と発射台はそこに合わせて描く。
  - 左 (x 0-700, y 340-880) はメニューの後ろ。暗くして建物を置かない。
使い方: python3 Tools/title-art/make_title_pixel.py
"""
import json
import math
import os
import random

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
TITLE = os.path.join(ROOT, "Assets/Resources/Title")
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


# ============================================================ 奥: 空・オーロラ・昇る大きな月・山並み

SKY = [(2, 5, 10), (4, 10, 18), (7, 18, 28), (11, 28, 38), (18, 44, 52)]
HORIZON_Y = 176
MOON = (392, 336, 214)  # 中心 x, y と半径 (ドット)。帰還船の後ろに上の縁だけ見える


def in_moon(x, y, grow=0):
    cx, cy, r = MOON
    return (x + 0.5 - cx) ** 2 + (y + 0.5 - cy) ** 2 <= (r + grow) ** 2


def build_back(rng, fx):
    a = new(False)
    for y in range(H):
        for x in range(W):
            put(a, x, y, ramp(SKY, (y / HORIZON_Y) ** 1.5, x, y))
    # オーロラ (右上。縦の筋のカーテン。ロゴの上には掛けない)
    for x in range(228, W):
        yc = 34 + 14 * math.sin(x * 0.034) + 8 * math.sin(x * 0.013 + 1.2)
        streak = 0.55 + 0.45 * math.sin(x * 1.31 + 3 * math.sin(x * 0.07))
        fade_in = min(1.0, (x - 228) / 40)
        for y in range(int(yc) - 3, int(yc) + 34):
            dy = y - yc
            v = (1 - dy / 34) ** 1.6 if dy >= 0 else max(0.0, 1 + dy / 3)
            k = v * streak * fade_in * 0.6
            if k <= 0.05:
                continue
            base = tuple(a[y, x, :3])
            top = (110, 255, 200) if dy < 3 else (40, 200, 160) if dy < 18 else (30, 120, 140)
            if dith(x, y, k):
                put(a, x, y, mix(base, top, 0.22 + 0.25 * k))
    # 星
    for _ in range(320):
        x, y = rng.randrange(W), rng.randrange(0, 170)
        if in_moon(x, y, 1):
            continue
        lv = rng.random()
        put(a, x, y, (220, 245, 242) if lv > 0.85 else (120, 160, 170) if lv > 0.45 else (54, 84, 96))
    for _ in range(6):
        x, y = rng.randrange(240, W - 10), rng.randrange(8, 110)
        put(a, x, y, (255, 255, 255))
        for dx, dy in ((1, 0), (-1, 0), (0, 1), (0, -1)):
            put(a, x + dx, y + dy, (110, 160, 170))
    # 昇る大きな月 (暗い円盤・左上の縁だけ光る)
    cx, cy, r = MOON
    for y in range(cy - r - 2, HORIZON_Y + 30):
        for x in range(max(0, cx - r - 2), W):
            d = math.hypot(x + 0.5 - cx, y + 0.5 - cy)
            if d > r + 1.5:
                continue
            ang = math.atan2(y + 0.5 - cy, x + 0.5 - cx)  # 上 = -pi/2
            lit = max(0.0, math.cos(ang - (-math.pi * 0.62)))  # 左上ほど明るい
            if d > r:
                if dith(x, y, lit * 0.6):
                    put(a, x, y, mix(tuple(a[y, x, :3]), (60, 150, 150), 0.5))
                continue
            c = (14, 30, 40)
            n = math.sin(x * 0.21 + math.sin(y * 0.17) * 2) + math.sin(y * 0.29 + x * 0.05)
            if n > 1.1 and dith(x, y, 0.5):
                c = (18, 38, 48)
            if d > r - 1:
                c = mix((70, 170, 165), (190, 250, 240), lit) if lit > 0.25 else (40, 90, 96)
            elif d > r - 5 and dith(x, y, lit * (1 - (r - d) / 5) * 0.8):
                c = (36, 84, 90)
            put(a, x, y, c)
    # 地平線のもや
    for y in range(HORIZON_Y - 20, HORIZON_Y + 4):
        for x in range(W):
            t = 1 - abs(y - (HORIZON_Y - 6)) / 14
            if t > 0 and dith(x, y, t * 0.4):
                put(a, x, y, mix(tuple(a[y, x, :3]), (50, 104, 104), 0.35))
    # 山並み: 遠い台地 → 近い岩山。左はメニューの後ろを暗くする崖
    for x in range(W):
        h1 = HORIZON_Y - 9 + 8 * noise1(x, 1)
        if (x // 41) % 2 == 0:
            h1 = round(h1 / 3) * 3
        for y in range(int(h1), H):
            put(a, x, y, (16, 36, 44) if dith(x, y, 0.35 + (y - h1) / 50) else (13, 30, 38))
        put(a, x, int(h1), (32, 66, 72))
    for x in range(W):
        h2 = HORIZON_Y + 8 + 6 * noise1(x * 1.4, 7)
        if x < 96:  # 左の崖
            h2 = min(h2, 112 + x * 0.55 + 6 * noise1(x * 3, 3) + (6 if x % 13 < 4 else 0))
        for y in range(int(h2), H):
            put(a, x, y, (8, 19, 25) if dith(x, y, 0.3) else (6, 15, 20))
        put(a, x, int(h2), (22, 44, 50))
    for y in range(214, H):
        for x in range(W):
            put(a, x, y, (7, 17, 22))

    for _ in range(70):
        x, y = rng.randrange(200, W), rng.randrange(0, 150)
        if in_moon(x, y, 3):
            continue
        fx.append(dict(k="tw", layer="back", circle=False, x=x * P, y=y * P, w=P, h=P, color="#E8FBF8",
                       o=round(0.3 + 0.65 * rng.random(), 2), L=0, dur=round(2.4 + 3 * rng.random(), 1),
                       delay=round(-5 * rng.random(), 1)))
    fx.append(dict(k="meteor", layer="back", circle=False, x=0, y=0, w=240, h=4, color="#E8FBF8", o=1, L=0, dur=12, delay=-8))
    return a


# ============================================================ 右: 投光器・塔型クレーン・発射塔・足場と作業員・帰還船・発射台

BODY = [(1324, 316), (1334, 330), (1346, 356), (1356, 390), (1362, 424), (1364, 450),
        (1364, 690), (1408, 760), (1412, 806), (1364, 786), (1364, 800),
        (1350, 802), (1354, 822), (1294, 822), (1298, 802), (1284, 800),
        (1284, 786), (1236, 806), (1240, 760), (1284, 690),
        (1284, 450), (1286, 424), (1292, 390), (1302, 356), (1314, 330)]

STEEL_D = (14, 30, 38)
STEEL_M = (28, 52, 60)
STEEL_L = (60, 84, 90)
HELMET = (255, 176, 40)
SUIT = (52, 104, 150)

# 前の版から位置を変えない動く部品 (発射塔の灯り・溶接・発射台の灯り・蒸気)
RIGHT_FX = json.loads('[{"k":"blink","layer":"right","circle":false,"x":1476,"y":422,"w":7,"h":7,"color":"#FF8A3D","o":1,"L":0,"dur":2,"delay":-1.0},{"k":"blink","layer":"right","circle":false,"x":1476,"y":592,"w":7,"h":7,"color":"#FF8A3D","o":1,"L":0,"dur":2,"delay":0.0},{"k":"blink","layer":"right","circle":false,"x":1476,"y":752,"w":7,"h":7,"color":"#FF8A3D","o":1,"L":0,"dur":2,"delay":-1.0},{"k":"blink","layer":"right","circle":false,"x":1281,"y":290,"w":7,"h":7,"color":"#FF8A3D","o":1,"L":0,"dur":2,"delay":0},{"k":"weld","layer":"right","circle":false,"x":1354,"y":616,"w":8,"h":8,"color":"#FFE07A","o":1,"L":0,"dur":0.9,"delay":0},{"k":"padl","layer":"right","circle":false,"x":1206,"y":856,"w":10,"h":5,"color":"#FF8A3D","o":1,"L":0,"dur":1.6,"delay":0.0},{"k":"padl","layer":"right","circle":false,"x":1230,"y":856,"w":10,"h":5,"color":"#46D6C8","o":1,"L":0,"dur":1.6,"delay":-0.2},{"k":"padl","layer":"right","circle":false,"x":1254,"y":856,"w":10,"h":5,"color":"#46D6C8","o":1,"L":0,"dur":1.6,"delay":-0.4},{"k":"padl","layer":"right","circle":false,"x":1278,"y":856,"w":10,"h":5,"color":"#FF8A3D","o":1,"L":0,"dur":1.6,"delay":-0.6},{"k":"padl","layer":"right","circle":false,"x":1302,"y":856,"w":10,"h":5,"color":"#46D6C8","o":1,"L":0,"dur":1.6,"delay":-0.8},{"k":"padl","layer":"right","circle":false,"x":1326,"y":856,"w":10,"h":5,"color":"#46D6C8","o":1,"L":0,"dur":1.6,"delay":-1.0},{"k":"padl","layer":"right","circle":false,"x":1350,"y":856,"w":10,"h":5,"color":"#FF8A3D","o":1,"L":0,"dur":1.6,"delay":-1.2},{"k":"padl","layer":"right","circle":false,"x":1374,"y":856,"w":10,"h":5,"color":"#46D6C8","o":1,"L":0,"dur":1.6,"delay":-1.4},{"k":"padl","layer":"right","circle":false,"x":1398,"y":856,"w":10,"h":5,"color":"#46D6C8","o":1,"L":0,"dur":1.6,"delay":-1.6},{"k":"padl","layer":"right","circle":false,"x":1422,"y":856,"w":10,"h":5,"color":"#FF8A3D","o":1,"L":0,"dur":1.6,"delay":-1.8},{"k":"vapor","layer":"right","circle":true,"x":1268,"y":804,"w":44,"h":44,"color":"#C9DCDD","o":1,"L":0,"dur":5.5,"delay":0.0},{"k":"vapor","layer":"right","circle":true,"x":1286,"y":804,"w":44,"h":44,"color":"#C9DCDD","o":1,"L":0,"dur":5.5,"delay":-1.1},{"k":"vapor","layer":"right","circle":true,"x":1304,"y":804,"w":44,"h":44,"color":"#C9DCDD","o":1,"L":0,"dur":5.5,"delay":-2.2},{"k":"vapor","layer":"right","circle":true,"x":1322,"y":804,"w":44,"h":44,"color":"#C9DCDD","o":1,"L":0,"dur":5.5,"delay":-3.3},{"k":"vapor","layer":"right","circle":true,"x":1340,"y":804,"w":44,"h":44,"color":"#C9DCDD","o":1,"L":0,"dur":5.5,"delay":-4.4}]')


def worker(a, x, y, facing=1, arm=None):
    """作業員 (ヘルメット・作業着。足元が (x, y))。3 ドット幅 × 6 ドット。"""
    put(a, x, y - 6, HELMET)
    put(a, x + facing, y - 6, HELMET)
    put(a, x - facing, y - 6, (200, 130, 20))
    put(a, x, y - 5, (232, 196, 160))
    put(a, x + facing, y - 5, (232, 196, 160))
    rect(a, x - 1, y - 4, x + 2, y - 2, SUIT)
    put(a, x, y - 3, (230, 230, 120))  # 反射材
    put(a, x - 1, y - 1, (24, 36, 48))
    put(a, x + 1, y - 1, (24, 36, 48))
    if arm:
        line(a, x + facing, y - 4, x + facing * arm[0], y - 4 + arm[1], SUIT)


def beam(a, x0, y0, x1a, x1b, y1, alpha0):
    """投光器の光の筋 (半透明。根元 (x0, y0) から上の幅 x1a..x1b へ広がる)。"""
    for y in range(int(y1), int(y0)):
        t = (y0 - y) / (y0 - y1)
        xa = x0 + (x1a - x0) * t
        xb = x0 + (x1b - x0) * t
        al = alpha0 * (1 - t) ** 1.3
        for x in range(int(xa), int(xb) + 1):
            if 0 <= x < W and 0 <= y < H and a[y, x, 3] == 0:
                edge = min(x - xa, xb - x) / max(1.0, (xb - xa) / 2)
                k = al * min(1.0, edge * 3 + 0.3)
                a[y, x, :3] = (255, 236, 190)
                a[y, x, 3] = int(max(0, min(255, k * 255)))


def build_right(fx):
    a = new(True)
    # ---- 投光器の光 (地面から帰還船へ) ----
    beam(a, 286, 218, 300, 330, 70, 0.13)
    beam(a, 378, 218, 330, 352, 76, 0.10)

    # ---- 塔型クレーン (右の奥。帰還船の外板を吊っている) ----
    mx0, mx1 = 446, 452
    rect(a, mx0, 56, mx0 + 1, 219, STEEL_M)
    rect(a, mx1, 56, mx1 + 1, 219, STEEL_M)
    for y in range(58, 217, 6):
        line(a, mx0 + 1, y, mx1 - 1, y + 5, STEEL_D)
        line(a, mx1 - 1, y, mx0 + 1, y + 5, STEEL_D)
    rect(a, 384, 52, W, 54, STEEL_M)                       # 腕
    rect(a, 384, 52, W, 53, STEEL_L)
    for x in range(386, W, 4):
        line(a, x, 54, x + 2, 56, STEEL_D)
    rect(a, 384, 56, W, 57, STEEL_D)
    rect(a, 444, 42, 455, 52, STEEL_M)                     # 運転席と頂上
    rect(a, 446, 45, 450, 48, (255, 194, 116))
    line(a, 449, 32, 400, 52, STEEL_D)                     # 吊りワイヤ
    line(a, 449, 32, 476, 52, STEEL_D)
    rect(a, 448, 30, 451, 42, STEEL_M)
    rect(a, 468, 54, 478, 62, (34, 46, 52))                # おもり
    rect(a, 398, 57, 399, 92, (50, 70, 76))                 # 吊り荷のワイヤ
    rect(a, 395, 92, 402, 94, STEEL_L)
    rect(a, 390, 94, 408, 108, (240, 122, 44))             # 吊っている外板
    rect(a, 390, 94, 408, 96, (255, 170, 100))
    rect(a, 404, 96, 408, 108, (180, 80, 32))
    for x in (392, 406):
        for y in (98, 105):
            put(a, x, y, (120, 52, 20))
    fx.append(dict(k="blink", layer="right", circle=False, x=449 * P, y=28 * P, w=7, h=7, color="#FF4A3D", o=1, L=0, dur=2, delay=-0.5))
    fx.append(dict(k="blink", layer="right", circle=False, x=384 * P, y=51 * P, w=7, h=7, color="#FF8A3D", o=1, L=0, dur=2, delay=-1.5))

    # ---- 発射塔 ----
    L0, L1, R0, R1 = 351, 353, 368, 370
    top, bot = 71, 218
    rect(a, L0, top, L1, bot, STEEL_M)
    rect(a, R0, top, R1, bot, STEEL_M)
    rect(a, L0, top, L0 + 1, bot, STEEL_L)
    for y in range(top + 4, bot - 2, 10):
        line(a, L1, y, R0 - 1, y + 9, STEEL_D)
        line(a, R0 - 1, y, L1, y + 9, STEEL_D)
        rect(a, L1, y, R0, y + 1, (20, 40, 48))
    for y in (107, 150, 190):
        rect(a, 349, y, 372, y + 3, (24, 44, 52))
        rect(a, 349, y, 372, y + 1, (48, 74, 80))
    rect(a, 350, top, 371, top + 4, (24, 44, 52))
    for x in range(320, 351):
        rect(a, x, 72, x + 1, 72 + (2 if x < 330 else 3), (24, 44, 52))
    line(a, 324, 72, 351, 66, (40, 62, 68))
    rect(a, 323, 75, 324, 85, (40, 62, 68))
    rect(a, 322, 85, 325, 86, (90, 110, 116))
    for y in (117, 162):
        rect(a, 341, y, 351, y + 3, (24, 44, 52))
        rect(a, 341, y, 351, y + 1, (60, 84, 90))
    worker(a, 359, 150, facing=-1)                          # 発射塔の上の作業員
    worker(a, 357, 107, facing=-1, arm=(3, -2))

    # ---- 足場 (帰還船の左。作業員が乗っている) ----
    for x in (295, 302):
        rect(a, x, 112, x + 1, 210, (48, 70, 76))
    for y in range(116, 206, 8):
        line(a, 296, y, 301, y + 7, (30, 48, 54))
    for y in (140, 166):
        rect(a, 292, y, 321, y + 2, (90, 70, 40))           # 板
        rect(a, 292, y, 321, y + 1, (150, 116, 60))
        rect(a, 292, y - 5, 293, y, (200, 170, 40))          # 手すり (黄色)
        rect(a, 292, y - 5, 305, y - 4, (200, 170, 40))
    worker(a, 314, 140, facing=1, arm=(4, 0))
    worker(a, 299, 166, facing=1)
    rect(a, 312, 164, 315, 166, (90, 104, 110))             # 工具箱
    put(a, 313, 163, (255, 138, 61))

    # ---- 帰還船 ----
    body = [(x / P, y / P) for x, y in BODY]
    mask = np.zeros((H, W), bool)

    def ship(x, y):
        mask[y, x] = True
        if y < 109:  # 長い先端 (ノーズコーン)
            if y < 84:
                return (255, 236, 200)  # 先の白い針
            return (255, 196, 130) if x < 327 else (255, 138, 61) if x < 335 else (196, 90, 40)
        if y >= 200:
            return (60, 74, 82) if x < 334 else (40, 52, 58)
        if x < 321 or x > 340:  # 後退した細い翼
            return (240, 122, 44) if x < 321 else (180, 80, 32)
        rel = (x - 321) / 19
        c = (244, 247, 242) if rel < 0.12 else (214, 222, 222) if rel < 0.72 else (150, 166, 172)
        if rel > 0.6 and dith(x, y, (rel - 0.6) * 2):
            c = (150, 166, 172)
        return c

    fill_poly(a, body, ship)
    for y in range(109, 112):  # 先端と胴の継ぎ目 (暗い帯)
        for x in range(321, 341):
            if mask[y, x]:
                put(a, x, y, (60, 74, 82) if y == 110 else (118, 134, 140))
    for y in (138, 152, 178):
        for x in range(321, 341):
            if mask[y, x]:
                put(a, x, y, (170, 184, 188) if x < 335 else (118, 134, 140))
    for y in range(116, 198, 6):  # リベット
        for x in (323, 338):
            if mask[y, x]:
                put(a, x, y, (160, 172, 176))
    wx, wy = 331, 124
    for y in range(wy - 4, wy + 5):
        for x in range(wx - 4, wx + 5):
            d = math.hypot(x + 0.5 - wx, y + 0.5 - wy)
            if d <= 4:
                put(a, x, y, INK if d > 3.3 else (200, 210, 210) if d > 2.5 else (70, 214, 200))
    put(a, wx - 1, wy - 2, (232, 255, 250))
    rect(a, 324, 130, 338, 131, (90, 104, 110))           # 窓の下の小窓の列
    for x in range(325, 338, 3):
        put(a, x, 130, (70, 214, 200))
    for y in range(162, 166):
        for x in range(321, 341):
            if mask[y, x]:
                put(a, x, y, (255, 176, 40) if (x + y) % 6 < 3 else INK)
    for y in range(146, 158):
        for x in range(335, 341):
            if mask[y, x]:
                put(a, x, y, (90, 104, 110) if (y % 4 == 0 or x == 340) else (26, 38, 46))
    rect(a, 327, 168, 335, 175, INK)
    rect(a, 328, 169, 334, 174, (30, 44, 52))
    rect(a, 329, 170, 333, 171, (255, 180, 100))
    put(a, 331, 72, (255, 90, 60))                          # 先の灯り
    for x in range(321, 341):
        if mask[184, x]:
            put(a, x, 184, (70, 214, 200))
            put(a, x, 185, (40, 150, 140))
    outline(a, mask, INK)

    # ---- 発射台 ----
    rect(a, 290, 209, 369, 211, (52, 74, 80))
    rect(a, 290, 211, 369, 219, (14, 28, 34))
    for x in range(290, 369):  # 縁の黄色と黒
        if (x // 3) % 2 == 0:
            put(a, x, 209, (255, 176, 40))
    for x in range(292, 368, 6):
        rect(a, x, 212, x + 1, 219, (20, 38, 44))
    rect(a, 323, 205, 339, 209, (24, 40, 46))
    for x in (294, 310, 348, 364):
        rect(a, x, 219, x + 2, 222, (10, 22, 28))

    fx.extend(RIGHT_FX)
    return a


# ============================================================ 手前: 地面・墜落した船・居住ドーム・精錬所・ベルト・暗がり

GROUND_Y = 219


def win(fx, rng, x, y, color=None):
    c = color or rng.choice(["#FFC274", "#FFB35C", "#FFD08A", "#9FF0E6"])
    fx.append(dict(k="win", layer="front", circle=False, x=x * P, y=y * P, w=P, h=P, color=c, o=1, L=0,
                   dur=round(3 + 6 * rng.random(), 1), delay=round(-9 * rng.random(), 1)))


def blink(fx, x, y, delay=0.0, color="#FF8A3D"):
    fx.append(dict(k="blink", layer="front", circle=False, x=x * P, y=y * P, w=P + 2, h=P + 2, color=color, o=1, L=0,
                   dur=2, delay=delay))


def glow_pool(a, cx, cy, rx, ry, color, strength):
    """地面の上の灯りのたまり (網点で明るくする)。"""
    for y in range(int(cy - ry), int(cy + ry) + 1):
        for x in range(int(cx - rx), int(cx + rx) + 1):
            if not (0 <= x < W and 0 <= y < H) or a[y, x, 3] == 0:
                continue
            d = ((x - cx) / rx) ** 2 + ((y - cy) / ry) ** 2
            if d < 1 and dith(x, y, (1 - d) * strength):
                put(a, x, y, mix(tuple(a[y, x, :3]), color, 0.35), a[y, x, 3])


def build_front(rng, fx):
    a = new(True)
    # ---- 地面 ----
    for x in range(W):
        g = GROUND_Y + (0 if 280 < x < 380 else round(1.2 * noise1(x * 3, 11)))
        for y in range(g, H):
            put(a, x, y, ramp([(30, 48, 52), (16, 30, 34), (10, 20, 24), (6, 12, 16)], (y - g) / 40, x, y))
        put(a, x, g, (52, 78, 80))
    for _ in range(90):
        x, y = rng.randrange(W), rng.randrange(GROUND_Y + 3, H - 4)
        put(a, x, y, (40, 60, 62))
        put(a, x + 1, y, (22, 36, 40))
    # 地面の電線
    for x in range(180, 292):
        put(a, x, GROUND_Y + 4 + round(math.sin(x * 0.12)), (24, 36, 40))

    # ---- 墜落した船 (真ん中の奥。斜めに地面へ刺さっている) ----
    ox = 196
    hull = [(ox + 0, 192), (ox + 8, 186), (ox + 62, 194), (ox + 86, 203), (ox + 94, 212), (ox + 90, GROUND_Y + 1),
            (ox + 2, GROUND_Y + 1), (ox - 2, 206)]
    hm = np.zeros((H, W), bool)

    def hullc(x, y):
        hm[y, x] = True
        u = (y - (186 + (x - ox - 8) * 0.17)) / 26
        c = (168, 182, 186) if u < 0.12 else (128, 144, 150) if u < 0.5 else (88, 102, 110) if u < 0.8 else (52, 64, 72)
        if (x - ox) % 13 == 0 and u > 0.1:
            c = (66, 80, 88)
        if (x - ox - 30) ** 2 / 60 + (y - 207) ** 2 / 10 < 1:
            c = (46, 48, 52) if (x + y) % 5 else (70, 60, 56)
        return c

    fill_poly(a, hull, hullc)
    for x in range(ox + 10, ox + 88):
        y = int(195 + (x - ox - 8) * 0.17)
        if hm[y, x]:
            put(a, x, y, (240, 122, 44))
            put(a, x, y + 1, (180, 80, 32))
    for x0 in (ox + 16, ox + 28, ox + 40):
        y0 = int(190 + (x0 - ox - 8) * 0.17)
        rect(a, x0, y0, x0 + 4, y0 + 3, (20, 50, 56))
        put(a, x0 + 1, y0, (70, 140, 136))
    fill_poly(a, [(ox + 34, 196), (ox + 46, 168), (ox + 52, 170), (ox + 50, 198)],
              lambda x, y: (240, 122, 44) if x < ox + 47 else (180, 80, 32))
    rect(a, ox - 4, 189, ox + 1, 208, (40, 40, 44))
    for y in range(189, 208, 3):
        put(a, ox + 1, y, (255, 170, 90))
    outline(a, hm, INK)
    # 外板を切り出している作業員 (火花)
    worker(a, ox + 68, GROUND_Y, facing=-1, arm=(-3, -1))
    fx.append(dict(k="weld", layer="front", circle=False, x=(ox + 64) * P, y=(GROUND_Y - 6) * P, w=8, h=8, color="#FFE07A",
                   o=1, L=0, dur=0.7, delay=-0.3))
    for i in range(4):
        fx.append(dict(k="puff", layer="front", circle=True, x=(ox - 2) * P, y=186 * P, w=24, h=24, color="#7E9396", o=1,
                       L=0, dur=11.0, delay=round(-i * 2.7, 1)))
    # 切り出した外板の山とベルト (発射台へ運ぶ)
    for i, (x, y) in enumerate(((ox + 96, GROUND_Y - 3), (ox + 99, GROUND_Y - 6))):
        rect(a, x, y, x + 8, y + 3, (150, 164, 170) if i == 0 else (240, 122, 44))
        rect(a, x, y + 2, x + 8, y + 3, (60, 72, 80))
    belt(a, fx, 214, 290, 225, +1)

    # ---- 居住ドームとアンテナ (墜落した船の左) ----
    dx0, dr = 176, 14
    for y in range(GROUND_Y - dr, GROUND_Y + 1):
        for x in range(dx0 - dr, dx0 + dr + 1):
            d = math.hypot(x + 0.5 - dx0, y + 0.5 - GROUND_Y)
            if d <= dr:
                lit = (dx0 - x) / dr
                put(a, x, y, (16, 40, 46) if d > dr - 1 else ramp([(26, 58, 62), (42, 88, 92), (66, 126, 124)], (lit + 1) / 2, x, y))
    for x in range(dx0 - dr + 2, dx0 + dr - 1):
        put(a, x, GROUND_Y - 5, (16, 40, 46))
    rect(a, dx0 - 2, GROUND_Y - 6, dx0 + 3, GROUND_Y, (10, 24, 28))
    rect(a, dx0, GROUND_Y - 4, dx0 + 1, GROUND_Y - 3, (255, 194, 116))
    for x in (dx0 - 10, dx0 - 6, dx0 + 6, dx0 + 10):
        rect(a, x, GROUND_Y - 9, x + 2, GROUND_Y - 7, (10, 24, 28))
        win(fx, rng, x, GROUND_Y - 9)
    ax = 158
    rect(a, ax, 178, ax + 1, GROUND_Y, (40, 62, 68))
    line(a, ax - 4, GROUND_Y, ax, 198, (30, 50, 56))
    line(a, ax + 5, GROUND_Y, ax + 1, 198, (30, 50, 56))
    for y, w in ((182, 7), (183, 6), (184, 4)):
        rect(a, ax - w + 1, y, ax + 1, y + 1, (120, 150, 150))
    blink(fx, ax, 176, delay=-0.6)

    # ---- 精錬所・煙突・タンク (右) ----
    sx0, sx1, stop = 388, 428, 188
    rect(a, sx0, stop, sx1, GROUND_Y, (20, 40, 46))
    rect(a, sx0, stop, sx1, stop + 2, (46, 76, 80))
    rect(a, sx0, stop, sx0 + 1, GROUND_Y, (52, 84, 88))
    for x in range(sx0, sx1):  # 屋根の縁の黄色と黒
        if (x // 3) % 2 == 0:
            put(a, x, stop, (255, 176, 40))
    for x in range(sx0 + 4, sx1 - 3, 6):
        rect(a, x, stop + 8, x + 3, stop + 11, (10, 22, 26))
        win(fx, rng, x + 1, stop + 9)
    rect(a, sx0 + 4, GROUND_Y - 10, sx0 + 12, GROUND_Y, (10, 22, 26))
    rect(a, sx0 + 5, GROUND_Y - 9, sx0 + 11, GROUND_Y - 8, (255, 138, 61))
    cx0, cx1, ctop = 404, 409, 160
    rect(a, cx0, ctop, cx1, stop, (30, 52, 58))
    rect(a, cx0, ctop, cx0 + 1, stop, (60, 92, 96))
    rect(a, cx0 - 1, ctop, cx1 + 1, ctop + 2, (46, 76, 80))
    for y in range(ctop + 6, stop, 8):
        rect(a, cx0, y, cx1, y + 1, (255, 138, 61))
    for i in range(5):
        fx.append(dict(k="puff", layer="front", circle=True, x=(cx0 + 1) * P, y=(ctop - 4) * P, w=24, h=24, color="#9DB6B8",
                       o=1, L=0, dur=9.0, delay=round(-i * 1.8, 1)))
    blink(fx, cx1 + 1, ctop + 3)
    rect(a, 372, 204, sx0, 206, (40, 62, 68))
    rect(a, 372, 204, sx0, 205, (80, 110, 112))
    for tx in (432, 460):
        for y in range(196, GROUND_Y):
            for x in range(tx, tx + 14):
                put(a, x, y, ramp([(80, 120, 120), (46, 84, 88), (24, 48, 54)], (x - tx) / 13, x, y))
        for x in range(tx + 2, tx + 12):
            put(a, x, 195, (46, 84, 88))
        rect(a, tx, 205, tx + 14, 206, (255, 138, 61))
        rect(a, tx - 1, 196, tx, GROUND_Y, INK)
        rect(a, tx + 14, 196, tx + 15, GROUND_Y, INK)
    blink(fx, 467, 192, delay=-1.0)
    worker(a, 380, GROUND_Y, facing=-1)
    belt(a, fx, 384, 470, 225, -1)
    # 工事のバリケード
    for bx in (148, 300, 372):
        rect(a, bx, GROUND_Y - 4, bx + 7, GROUND_Y - 2, (255, 176, 40))
        for x in range(bx, bx + 7):
            if x % 3 == 0:
                put(a, x, GROUND_Y - 4, INK)
                put(a, x + 1, GROUND_Y - 3, INK)
        rect(a, bx, GROUND_Y - 2, bx + 1, GROUND_Y, (60, 70, 74))
        rect(a, bx + 6, GROUND_Y - 2, bx + 7, GROUND_Y, (60, 70, 74))

    # ---- 手前の太い配管と岩 (下の余白に奥行き) ----
    py = 246
    for x in range(250, W):
        for y in range(py, py + 9):
            t = (y - py) / 8
            put(a, x, y, (70, 92, 96) if t < 0.15 else (38, 56, 62) if t < 0.6 else (20, 32, 36))
    for fxp in range(262, W, 34):  # フランジとボルト
        rect(a, fxp, py - 1, fxp + 3, py + 10, (52, 74, 78))
        put(a, fxp + 1, py, (110, 130, 130))
        put(a, fxp + 1, py + 8, (110, 130, 130))
    vx = 330  # バルブ
    rect(a, vx, py - 6, vx + 2, py, (40, 60, 64))
    rect(a, vx - 4, py - 8, vx + 6, py - 6, (200, 60, 40))
    for x in range(250, W):
        if (x // 4) % 2 == 0:
            put(a, x, py + 4, (255, 176, 40))
    for x in range(0, 150):  # 左下の岩
        top = 236 + 10 * (x / 150) ** 1.5 + 2 * noise1(x * 4, 21)
        for y in range(int(top), H):
            put(a, x, y, (14, 24, 28) if dith(x, y, 0.4) else (10, 18, 22))
        put(a, x, int(top), (30, 46, 50))

    # 灯りのたまり
    glow_pool(a, 330, 222, 56, 6, (255, 220, 160), 0.55)
    glow_pool(a, 404, 222, 30, 4, (255, 170, 100), 0.45)
    glow_pool(a, 266, 221, 18, 3, (255, 224, 140), 0.5)

    # ---- 暗がり (左のメニューの後ろ・四隅・下) ----
    for y in range(H):
        for x in range(W):
            nx, ny = (x - W / 2) / (W / 2), (y - H / 2) / (H / 2)
            v = max(0.0, (nx * nx * 0.45 + ny * ny * 0.7) - 0.45)
            left = max(0.0, (190 - x) / 190) ** 1.4 * 0.7
            bottom = max(0.0, (y - 232) / 38) * 0.5
            k = min(0.86, v * 0.9 + left + bottom)
            k = round(k * 6) / 6
            if k <= 0:
                continue
            al = a[y, x, 3] / 255
            src = a[y, x, :3].astype(float)
            out_a = al + k * (1 - al)
            a[y, x, :3] = ((src * al * (1 - k)) / max(out_a, 1e-6)).astype(np.uint8)
            a[y, x, 3] = int(round(out_a * 255))
    return a


def belt(a, fx, x0, x1, y, direction):
    rect(a, x0, y, x1, y + 2, (40, 60, 64))
    rect(a, x0, y + 2, x1, y + 3, (14, 26, 30))
    for x in range(x0, x1, 3):
        put(a, x, y + 1, (24, 40, 44))
    for x in range(x0 + 2, x1, 10):
        rect(a, x, y + 3, x + 1, y + 6, (20, 34, 38))
    step = 12
    for i, x in enumerate(range(x0 + 1, x1 - step, step)):
        for k, col in enumerate(("#FFB35C", "#9FF0E6")):
            fx.append(dict(k="cargo", layer="front", circle=False, x=(x + k * step // 2) * P, y=(y - 2) * P, w=8, h=8,
                           color=col, o=1, L=step * P * direction, dur=3, delay=round(-((i + k * 0.5) % 1) * 3, 2)))


# ============================================================ ボタンの板 (Issue #163: 工事現場の鉄板・注意の帯・テープ)

def plate(w, h, kind):
    """鉄板のボタン。w, h はドット。kind = primary (安全色の黄橙) / steel (鉄) / danger (鉄に赤の縁)。"""
    a = np.zeros((h, w, 4), np.uint8)

    def p(x, y, c):
        if 0 <= x < w and 0 <= y < h:
            a[y, x, :3] = c
            a[y, x, 3] = 255

    if kind == "primary":
        face, lite, dark, edge = (255, 150, 50), (255, 196, 110), (206, 98, 30), (40, 18, 6)
    else:
        face, lite, dark, edge = (22, 40, 46), (48, 76, 82), (12, 24, 28), (4, 10, 12)
    for y in range(h):
        for x in range(w):
            c = face
            if kind != "primary" and dith(x, y, 0.12) and (x * 3 + y * 7) % 5 == 0:
                c = (26, 46, 52)  # 鉄の地の細かな模様
            p(x, y, c)
    # 角を1ドット落とした縁・上の光・下の影
    for x in range(w):
        p(x, 1, lite)
        p(x, h - 2, dark)
        p(x, 0, edge)
        p(x, h - 1, edge)
    for y in range(h):
        p(0, y, edge)
        p(w - 1, y, edge)
        p(1, y, lite)
        p(w - 2, y, dark)
    for x, y in ((0, 0), (w - 1, 0), (0, h - 1), (w - 1, h - 1)):
        a[y, x, 3] = 0
    # 注意の帯
    if kind == "primary":
        for x in range(2, w - 2):  # 上下に黄と黒の帯
            for y in list(range(2, 5)) + list(range(h - 5, h - 2)):
                p(x, y, (255, 214, 60) if ((x + y) // 3) % 2 == 0 else (30, 20, 10))
    else:
        stripe = (255, 196, 40) if kind == "steel" else (255, 110, 96)
        for y in range(2, h - 2):  # 左に縦の帯
            for x in range(2, 6):
                p(x, y, stripe if ((x + y) // 3) % 2 == 0 else (16, 12, 8))
        for x in range(6, w - 2):
            p(x, 2, (36, 66, 72))
    # リベット (四隅)
    rv = (6 if kind == "primary" else 8, w - 5)
    for x in rv:
        for y in ((6 if kind == "primary" else 4), h - (7 if kind == "primary" else 5)):
            p(x, y, lite if kind != "primary" else (255, 226, 170))
            p(x + 1, y + 1, dark if kind != "primary" else (150, 70, 20))
            p(x + 1, y, face if kind == "primary" else (90, 120, 124))
            p(x, y + 1, dark)
    return a


def tape(w, h):
    """立入禁止のテープ (鍵付きのボタンの下の縁に、少し斜めに張る。透過)。"""
    a = np.zeros((h, w, 4), np.uint8)
    for x in range(w):
        yc = h - 2 - x * 0.025  # 下の縁に沿って少し斜め (文字に掛からない)
        for y in range(h):
            if abs(y - yc) <= 2.5:
                on = ((x - y) // 3) % 2 == 0
                a[y, x, :3] = (255, 196, 40) if on else (20, 16, 10)
                a[y, x, 3] = 235
            elif abs(y - yc) <= 3.5:
                a[y, x, :3] = (12, 10, 6)
                a[y, x, 3] = 150
    return a


def save_png(arr, path):
    Image.fromarray(arr, "RGBA").save(path)  # 1 ドット = 1px (ゲームが Point で広げる)


def main():
    rng = random.Random(57)
    fx = []
    back = build_back(rng, fx)
    right = build_right(fx)
    front = build_front(rng, fx)
    # 絵は 1 ドット = 1px のまま書き出す (ゲームが Point で 4 倍に広げる。Resources/Title はドット絵の取り込み設定)
    Image.fromarray(back, "RGBA").convert("RGB").save(os.path.join(TITLE, "title_back.png"))
    Image.fromarray(right, "RGBA").save(os.path.join(TITLE, "title_right.png"))
    Image.fromarray(front, "RGBA").save(os.path.join(TITLE, "title_front.png"))
    data = {"note": "Tools/title-art/make_title_pixel.py で作ったタイトルの動く部品 (座標は 1920x1080。ドット絵版)", "items": fx}
    with open(FX, "w", encoding="utf-8") as f:
        json.dump(data, f, ensure_ascii=False, separators=(",", ":"))
    # ボタンの板 (GameUI.TitleArt.cs の大きさと同じ: 主 560x128 / ほか 560x88 / 設定・実績 560x72)
    t = TITLE
    save_png(plate(140, 32, "primary"), os.path.join(t, "btn_primary.png"))
    save_png(plate(140, 22, "steel"), os.path.join(t, "btn_steel.png"))
    save_png(plate(140, 22, "danger"), os.path.join(t, "btn_danger.png"))
    save_png(tape(140, 22), os.path.join(t, "btn_tape.png"))
    save_png(plate(140, 18, "steel"), os.path.join(t, "btn_small.png"))
    print("fx", len(fx))


if __name__ == "__main__":
    main()

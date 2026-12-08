"""
惑星工場長のアイコン / 背景を SVG で生成する (外部素材は使わない。すべてこのスクリプトで描く)。

  python3 Tools/icons/make_icons.py          # SVG を Tools/icons/build/ に書き出す
  node Tools/icons/render.js                 # SVG -> 透過 PNG (Chromium でラスタライズ)
  python3 Tools/icons/postprocess.py         # 縁の色にじみ対策をして Assets/Resources/ へ配置

画風 (第2弾, 2026-12): 濃紺の細い輪郭線 + 素材ごとの2〜3階調の陰影とハイライト + 足元の落ち影。
配色はティール x オレンジを基調にする (色は第1弾から変えていない)。
各関数はこれまでどおりフラットな色で形を描き、svg() の仕上げ (finish) が塗りを素材ごとの
グラデーションに置き換える。素材は次の順で決まる:
  - 形に付けた class (mr = 鉱石・岩 / mg = 宝石・ガラス・液体・樹脂のつや / mm = 金属)
  - 金属の色 (METAL_COLORS) か、彩度の低い明るめの色 → 金属
  - それ以外 → マット (樹脂・塗装・有機物)
解像度は 256 の座標系のまま 512px で書き出す (表示サイズへ縮小して使う。にじみ対策)。
"""
import colorsys
import math
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
BUILD = os.path.join(HERE, "build")

# ---- 基本色 ----
OUT = "#1d2b33"      # 輪郭線
SW = 6.5             # 輪郭線の太さ (256 の座標系。第1弾の 9 から細くした)
SCALE = 2            # 書き出しの倍率 (256 の座標系 -> 512px)
TEAL = "#3fa7a0"
TEAL_D = "#2d7f7a"
TEAL_L = "#8fd6cf"
ORANGE = "#e3894a"
ORANGE_D = "#b9662f"
CREAM = "#ece6d8"
STEEL = "#b9c3ca"
STEEL_D = "#8794a0"
STEEL_L = "#dde3e7"
DARK = "#3a4852"
DARK_D = "#2a353d"
YELLOW = "#f4c64e"


def st(fill, sw=SW, stroke=OUT, extra=""):
    if sw == 0:
        return f'fill="{fill}" {extra}'
    return f'fill="{fill}" stroke="{stroke}" stroke-width="{sw}" stroke-linejoin="round" stroke-linecap="round" {extra}'


def P(d, fill, sw=SW, **kw):
    return f'<path d="{d}" {st(fill, sw, **kw)}/>'


def poly(pts, fill, sw=SW, **kw):
    p = " ".join(f"{x:.1f},{y:.1f}" for x, y in pts)
    return f'<polygon points="{p}" {st(fill, sw, **kw)}/>'


def R(x, y, w, h, fill, rx=0, sw=SW, **kw):
    return f'<rect x="{x}" y="{y}" width="{w}" height="{h}" rx="{rx}" {st(fill, sw, **kw)}/>'


def C(cx, cy, r, fill, sw=SW, **kw):
    return f'<circle cx="{cx}" cy="{cy}" r="{r}" {st(fill, sw, **kw)}/>'


def E(cx, cy, rx, ry, fill, sw=SW, **kw):
    return f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" {st(fill, sw, **kw)}/>'


def L(x1, y1, x2, y2, color=OUT, w=6):
    return f'<line x1="{x1}" y1="{y1}" x2="{x2}" y2="{y2}" stroke="{color}" stroke-width="{w}" stroke-linecap="round"/>'


def thick(points, color, w, outline=True):
    """輪郭付きの太い線 (ロボットアームの腕など)。"""
    d = "M" + " L".join(f"{x},{y}" for x, y in points)
    s = ""
    if outline:
        s += f'<path d="{d}" fill="none" stroke="{OUT}" stroke-width="{w + 2 * SW}" stroke-linecap="round" stroke-linejoin="round"/>'
    s += f'<path d="{d}" fill="none" stroke="{color}" stroke-width="{w}" stroke-linecap="round" stroke-linejoin="round"/>'
    return s


def gear_pts(cx, cy, r_out, r_in, teeth, tooth=0.45, rot=0.0):
    pts = []
    step = 2 * math.pi / teeth
    for i in range(teeth):
        a = rot + i * step
        half = step * tooth / 2
        for ang, r in ((a - step / 2 + half * 0.2, r_in), (a - half, r_in), (a - half * 0.75, r_out),
                       (a + half * 0.75, r_out), (a + half, r_in)):
            pts.append((cx + r * math.cos(ang), cy + r * math.sin(ang)))
    return pts


def gear(cx, cy, r_out, r_in, teeth, fill, hub_fill, hub_r, hole_r=None, rot=0.0):
    s = poly(gear_pts(cx, cy, r_out, r_in, teeth, rot=rot), fill)
    s += C(cx, cy, hub_r, hub_fill)
    if hole_r:
        s += C(cx, cy, hole_r, DARK_D)
    return s


def svg(inner, w=256, h=256, scale=1):
    return (f'<svg xmlns="http://www.w3.org/2000/svg" width="{w * scale}" height="{h * scale}" viewBox="0 0 {w} {h}">'
            f"{inner}</svg>")


# =====================================================================
# 仕上げ: 素材ごとの陰影・ハイライト・落ち影 (第2弾)
# =====================================================================

# 色相があっても金属として塗る色 (銅・真鍮の系統)
METAL_COLORS = {"#c8733e", "#e8a06c", "#a45a2e", "#d9783a", "#f2a36d", "#b5602a"}
# つや (宝石・ガラス・氷・液体) として塗る色
GLOSS_COLORS = {"#bfe6ee", "#d8f2f6", "#c4ecf8", "#94d6ee", "#a9def2", "#211b20", "#1a1519", "#24313a"}
# 塗りを変えない色 (ハイライトの白はそのまま白く残す)
KEEP_FLAT = {"#ffffff"}


def _hex(c):
    c = c.lstrip("#")
    return tuple(int(c[i:i + 2], 16) / 255.0 for i in (0, 2, 4))


def _tone(c, dl, ds=0.0):
    """明度を dl、彩度を ds だけ動かした色 (HLS)。"""
    r, g, b = _hex(c)
    h, l, s = colorsys.rgb_to_hls(r, g, b)
    l = min(1.0, max(0.0, l + dl))
    s = min(1.0, max(0.0, s + ds))
    r, g, b = colorsys.hls_to_rgb(h, l, s)
    return "#%02x%02x%02x" % (round(r * 255), round(g * 255), round(b * 255))


def material_of(color, cls):
    if cls in ("mr", "mg", "mm"):
        return cls
    if color in METAL_COLORS:
        return "mm"
    if color in GLOSS_COLORS:
        return "mg"
    r, g, b = _hex(color)
    h, l, s = colorsys.rgb_to_hls(r, g, b)
    if s < 0.22 and 0.42 <= l <= 0.93:
        return "mm"
    return "mt"


def gradient_def(gid, color, mat):
    """光は左上から。金属は鋭い反射の帯、鉱石はざらついた鈍い陰、つやは丸い照り、マットは柔らかい3階調。"""
    if mat == "mm":
        stops = [(0, _tone(color, 0.26)), (0.28, color), (0.44, _tone(color, 0.18)), (0.56, color), (1, _tone(color, -0.24))]
    elif mat == "mr":
        stops = [(0, _tone(color, 0.12)), (0.55, color), (1, _tone(color, -0.20))]
    elif mat == "mg":
        stops = [(0, _tone(color, 0.30, 0.05)), (0.42, color), (1, _tone(color, -0.20))]
        body = "".join(f'<stop offset="{o}" stop-color="{c}"/>' for o, c in stops)
        return f'<radialGradient id="{gid}" cx="0.36" cy="0.30" r="0.85" fx="0.30" fy="0.24">{body}</radialGradient>'
    else:
        stops = [(0, _tone(color, 0.15)), (0.50, color), (1, _tone(color, -0.17))]
    body = "".join(f'<stop offset="{o}" stop-color="{c}"/>' for o, c in stops)
    return f'<linearGradient id="{gid}" x1="0.15" y1="0" x2="0.85" y2="1">{body}</linearGradient>'


_SHAPE = re.compile(r'<(path|polygon|rect|circle|ellipse)\b([^>]*?)/>')


def finish(inner):
    """フラットな塗りを素材ごとのグラデーションに置き換え、全体に落ち影を付ける。"""
    defs = {}

    def sub(m):
        tag, attrs = m.group(1), m.group(2)
        fm = re.search(r'fill="(#[0-9a-fA-F]{6})"', attrs)
        if not fm or fm.group(1).lower() in KEEP_FLAT:
            return m.group(0)
        color = fm.group(1).lower()
        cm = re.search(r'class="(\w+)"', attrs)
        mat = material_of(color, cm.group(1) if cm else None)
        gid = f"g{mat}{color[1:]}"
        if gid not in defs:
            defs[gid] = gradient_def(gid, color, mat)
        new_fill = 'fill="url(#' + gid + ')"'
        return "<" + tag + attrs.replace(fm.group(0), new_fill) + "/>"

    body = _SHAPE.sub(sub, inner)
    shadow = ('<filter id="drop" x="-20%" y="-20%" width="140%" height="150%">'
              '<feDropShadow dx="0" dy="4" stdDeviation="3.2" flood-color="#081218" flood-opacity="0.45"/></filter>')
    return f'<defs>{shadow}{"".join(defs.values())}</defs><g filter="url(#drop)">{body}</g>'


def speckles(poly_pts, seed, colors, n=16, r=(2.2, 4.2)):
    """鉱石・岩の粒 (多角形の中に決定的な擬似乱数で散らす)。"""
    xs = [p[0] for p in poly_pts]
    ys = [p[1] for p in poly_pts]

    def inside(x, y):
        c = False
        for i in range(len(poly_pts)):
            (x1, y1), (x2, y2) = poly_pts[i], poly_pts[i - 1]
            if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1:
                c = not c
        return c

    out, k = "", 0
    while k < n:
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        x = min(xs) + 10 + seed % max(1, int(max(xs) - min(xs) - 20))
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        y = min(ys) + 10 + seed % max(1, int(max(ys) - min(ys) - 20))
        if not inside(x, y):
            continue
        rr = r[0] + (seed % 100) / 100.0 * (r[1] - r[0])
        out += f'<circle cx="{x}" cy="{y}" r="{rr:.1f}" fill="{colors[k % len(colors)]}" opacity="0.55"/>'
        k += 1
    return out


# =====================================================================
# 設備 (6種)
# =====================================================================

def facility_miner():
    s = ""
    # 掘った岩くず
    s += poly([(26, 222), (44, 200), (70, 206), (78, 226)], "#8a6f55")
    s += poly([(178, 226), (190, 204), (216, 200), (232, 222)], "#8a6f55")
    # ドリルの軸と刃
    s += R(110, 128, 36, 30, STEEL_D)
    s += poly([(92, 154), (164, 154), (128, 236)], STEEL)
    s += poly([(128, 154), (164, 154), (128, 236)], STEEL_D, sw=0)
    s += poly([(92, 154), (164, 154), (128, 236)], "none")
    for y0 in (172, 196, 218):
        k = (y0 - 154) / 82.0
        half = 36 * (1 - k)
        s += L(128 - half, y0, 128 + half, y0 - 14, OUT, 6)
    # 本体
    s += R(40, 34, 176, 104, ORANGE, rx=20)
    s += R(40, 108, 176, 30, ORANGE_D, rx=0, sw=0)
    s += R(40, 34, 176, 104, "none", rx=20)
    # 運転席の窓とランプ
    s += R(62, 52, 62, 40, TEAL_L, rx=10)
    s += R(140, 56, 56, 12, DARK, rx=6)
    s += R(140, 78, 40, 12, DARK, rx=6)
    s += C(196, 34, 13, YELLOW)
    return s


def facility_smelter():
    s = ""
    # 煙突と煙
    s += R(166, 20, 38, 84, STEEL_D, rx=6)
    s += R(160, 14, 50, 16, DARK, rx=6)
    # 炉の本体 (レンガのドーム)
    body = "M36,226 L36,118 Q36,62 128,62 Q220,62 220,118 L220,226 Z"
    s += P(body, "#b8563c")
    s += P("M36,180 L220,180 L220,226 L36,226 Z", "#994531", sw=0)
    for y in (100, 140):
        s += L(52 if y == 100 else 40, y, 204 if y == 100 else 216, y, "#8a3f2d", 5)
    for x, y in ((92, 82), (164, 82), (70, 120), (128, 120), (186, 120), (60, 160), (196, 160)):
        s += L(x, y, x, y + 18, "#8a3f2d", 5)
    s += P(body, "none")
    # 焚き口と炎
    s += P("M84,226 L84,170 Q84,128 128,128 Q172,128 172,170 L172,226 Z", "#2b2125")
    s += P("M100,224 Q92,196 112,172 Q114,190 124,192 Q120,160 140,142 Q138,170 156,186 Q166,204 156,224 Z", ORANGE, sw=0)
    s += P("M112,224 Q108,206 120,194 Q124,206 132,206 Q134,190 144,182 Q150,204 146,224 Z", YELLOW, sw=0)
    # 台座
    s += R(20, 216, 216, 22, DARK, rx=8)
    return s


def facility_processor():
    s = ""
    # プレス機のフレーム
    s += R(116, 22, 120, 34, DARK, rx=8)
    s += R(124, 50, 22, 156, STEEL_D, rx=4)
    s += R(206, 50, 22, 156, STEEL_D, rx=4)
    s += R(160, 54, 32, 40, STEEL, rx=4)          # ピストン
    s += R(140, 92, 72, 22, ORANGE, rx=6)          # プレス面
    s += R(140, 148, 72, 14, STEEL_L, rx=3)        # 押される板
    s += R(108, 200, 140, 30, DARK, rx=8)          # 台
    s += P("M168,122 L184,122 L176,138 Z", YELLOW, sw=0)   # 押し込みの矢印
    # 手前の大きな歯車
    s += gear(86, 158, 70, 54, 10, TEAL, TEAL_D, 30, 13, rot=0.12)
    s += C(86, 158, 30, "none")
    return s


def facility_assembler():
    s = ""
    # 作業台と組み立て中の箱
    s += R(132, 196, 108, 30, DARK, rx=8)
    s += R(152, 150, 72, 50, ORANGE, rx=6)
    s += R(152, 150, 72, 16, ORANGE_D, rx=0, sw=0)
    s += R(152, 150, 72, 50, "none", rx=6)
    s += L(188, 150, 188, 200, OUT, 5)
    # ロボットアーム
    s += R(24, 200, 100, 26, DARK, rx=8)
    s += R(44, 168, 60, 38, TEAL_D, rx=10)
    s += thick([(74, 176), (104, 90)], TEAL, 30)
    s += thick([(104, 90), (182, 98)], TEAL, 26)
    s += C(74, 176, 17, CREAM)
    s += C(104, 90, 17, CREAM)
    s += C(182, 98, 13, CREAM)
    # グリッパー
    s += P("M168,104 L160,130 L170,136 L180,112 Z", STEEL)
    s += P("M196,104 L204,130 L194,136 L184,112 Z", STEEL)
    return s


def facility_port():
    s = ""
    # 発射台
    s += P("M30,230 L52,198 L204,198 L226,230 Z", DARK)
    s += R(70, 186, 116, 18, STEEL_D, rx=4)
    # 整備塔
    s += R(40, 62, 30, 136, ORANGE, rx=4)
    for y in (82, 112, 142, 172):
        s += L(44, y, 66, y + 22, ORANGE_D, 5)
    s += R(40, 62, 30, 136, "none", rx=4)
    s += R(64, 96, 40, 10, STEEL_D, rx=3)
    # ロケット
    s += P("M146,18 Q186,52 186,112 L186,172 L106,172 L106,112 Q106,52 146,18 Z", CREAM)
    s += P("M146,18 Q186,52 186,112 L186,172 L146,172 Z", "#d3ccbc", sw=0)
    s += P("M146,18 Q186,52 186,112 L186,172 L106,172 L106,112 Q106,52 146,18 Z", "none")
    s += P("M122,46 Q146,24 170,46 Z", ORANGE, sw=0)
    s += C(146, 98, 16, TEAL)
    s += P("M106,136 L82,176 L82,192 L106,172 Z", ORANGE)
    s += P("M186,136 L210,176 L210,192 L186,172 Z", ORANGE)
    s += R(126, 170, 40, 18, DARK, rx=3)
    return s


def facility_belt():
    s = ""
    # 進行方向の矢印
    s += P("M30,52 L150,52 L150,26 L226,72 L150,118 L150,92 L30,92 Z", TEAL)
    # コンベア本体
    s += R(18, 136, 220, 82, DARK, rx=41)
    s += R(34, 146, 188, 16, "#5c6b75", rx=8, sw=0)
    for x in (60, 128, 196):
        s += C(x, 188, 20, STEEL)
        s += C(x, 188, 6, DARK_D, sw=0)
    s += R(18, 136, 220, 82, "none", rx=41)
    return s


# =====================================================================
# 原料 (9種) — 共通の岩シルエット + 資源色のアクセント
# =====================================================================

ROCK = [(30, 176), (48, 112), (96, 74), (160, 66), (210, 100), (230, 160), (204, 210), (130, 226), (60, 214)]
ROCK_SHADE = [(130, 226), (204, 210), (230, 160), (176, 168), (120, 190)]


def rock(base, shade):
    return (poly(ROCK, base, extra='class="mr"') + poly(ROCK_SHADE, shade, sw=0, extra='class="mr"')
            + speckles(ROCK, sum(map(ord, base)), [_tone(base, 0.12), _tone(base, -0.12)]) + poly(ROCK, "none"))


def gem(pts, fill, light):
    cx = sum(p[0] for p in pts) / len(pts)
    cy = sum(p[1] for p in pts) / len(pts)
    s = poly(pts, fill, sw=5, extra='class="mg"')
    half = pts[: max(2, len(pts) // 2)] + [(cx, cy)]
    s += poly(half, light, sw=0, extra='class="mg"')
    s += poly(pts, "none", sw=5)
    # 照り返しの小さな点
    s += C(cx - (cx - pts[0][0]) * 0.35, cy - (cy - pts[0][1]) * 0.35, 3.2, "#ffffff", sw=0, extra='opacity="0.8"')
    return s


def res_iron_ore():
    s = rock("#8d8079", "#6f645e")
    s += gem([(84, 112), (112, 100), (122, 128), (94, 140)], "#b4553a", "#d9805e")
    s += gem([(140, 128), (174, 118), (186, 150), (150, 160)], "#b4553a", "#d9805e")
    s += gem([(92, 166), (116, 160), (118, 184), (96, 190)], "#c9c2bc", "#ece7e2")
    return s


def res_copper_ore():
    s = rock("#6e6762", "#57504c")
    s += gem([(76, 116), (116, 98), (130, 132), (90, 148)], "#d9783a", "#f2a36d")
    s += gem([(138, 140), (178, 124), (190, 160), (150, 172)], "#d9783a", "#f2a36d")
    s += gem([(104, 172), (126, 164), (130, 190), (108, 196)], "#4fb39a", "#86d8c2")
    return s


def res_coal():
    s = ""
    lumps = [
        ([(28, 184), (44, 138), (88, 120), (122, 150), (116, 204), (62, 218)], (88, 120), (122, 150), (88, 170)),
        ([(118, 150), (140, 96), (188, 82), (226, 120), (220, 176), (168, 196)], (140, 96), (188, 82), (170, 130)),
        ([(96, 214), (112, 180), (158, 170), (196, 196), (176, 230), (118, 236)], (112, 180), (158, 170), (140, 200)),
    ]
    for pts, a, b, c in lumps:
        s += poly(pts, "#2e2f36")
        s += poly([a, b, c], "#4c4e59", sw=0)
        s += poly(pts, "none")
    return s


def res_quartz():
    s = poly([(36, 206), (60, 176), (196, 172), (224, 204), (190, 228), (66, 230)], "#8a8f96")
    for (x, top, w, h) in ((72, 92, 40, 100), (112, 40, 48, 150), (162, 84, 40, 104)):
        cx = x + w / 2
        pts = [(x, top + 30), (cx, top), (x + w, top + 30), (x + w, top + h), (x, top + h)]
        s += poly(pts, "#eef2f6")
        s += poly([(cx, top), (x + w, top + 30), (x + w, top + h), (cx, top + h)], "#c9d6e2", sw=0)
        s += poly(pts, "none")
    return s


def res_crude_oil():
    s = rock("#6b6058", "#53493f")
    s += E(128, 214, 86, 18, "#1a1519")
    s += P("M128,60 Q176,128 176,160 Q176,206 128,206 Q80,206 80,160 Q80,128 128,60 Z", "#211b20")
    s += P("M110,150 Q108,128 124,104 Q118,136 126,154 Z", "#5a4f5c", sw=0)
    return s


def res_titanium_ore():
    s = rock("#767d83", "#5e646a")
    s += gem([(80, 120), (104, 92), (126, 118), (102, 150)], "#a9c3d6", "#d8e6f0")
    s += gem([(138, 124), (168, 100), (192, 132), (162, 162)], "#a9c3d6", "#d8e6f0")
    s += gem([(106, 168), (130, 156), (140, 186), (114, 196)], "#7f9bb2", "#b3c8d8")
    return s


def res_uranium_ore():
    s = rock("#5f665a", "#4b5147")
    s += gem([(78, 128), (98, 88), (120, 124), (100, 156)], "#8fe36a", "#c9f6a8")
    s += gem([(134, 120), (162, 84), (190, 124), (160, 160)], "#8fe36a", "#c9f6a8")
    s += gem([(108, 170), (128, 152), (146, 184), (122, 200)], "#6cc94b", "#a8ea86")
    return s


def res_ice_water():
    pts = [(46, 150), (78, 74), (150, 52), (214, 96), (226, 168), (176, 222), (92, 222)]
    s = poly(pts, "#c4ecf8")
    s += poly([(150, 52), (214, 96), (226, 168), (150, 140)], "#94d6ee", sw=0)
    s += poly([(92, 222), (176, 222), (150, 140)], "#a9def2", sw=0)
    s += poly(pts, "none")
    s += L(150, 52, 150, 140, OUT, 5) + L(150, 140, 92, 222, OUT, 5) + L(150, 140, 226, 168, OUT, 5)
    s += L(84, 110, 104, 100, "#ffffff", 7) + L(76, 132, 88, 128, "#ffffff", 7)
    return s


def res_bauxite():
    s = rock("#ad5f3f", "#8b4b31")
    for (x, y, r) in ((86, 124, 15), (128, 106, 12), (164, 132, 16), (110, 160, 13), (150, 176, 11), (80, 178, 10)):
        s += C(x, y, r, "#d99366", sw=6)
    return s


# =====================================================================
# 素材 (9種) — 形態で区別 (インゴット / 梁 / 板 / 粒 / 液体)
# =====================================================================

def ingot(front, top, side):
    s = poly([(42, 186), (214, 186), (194, 124), (62, 124)], front)
    s += poly([(62, 124), (194, 124), (176, 84), (80, 84)], top)
    s += poly([(194, 124), (214, 186), (226, 164), (206, 108), (176, 84)], side)
    s += L(84, 150, 108, 150, "#ffffff", 7)
    return s


def res_iron():
    return ingot("#9aa3aa", "#c6ced3", "#7a848c")


def res_copper():
    return ingot("#c8733e", "#e8a06c", "#a45a2e")


def res_steel():
    # I形鋼 (梁)
    s = poly([(60, 60), (172, 60), (172, 86), (132, 86), (132, 170), (172, 170), (172, 196), (60, 196),
              (60, 170), (100, 170), (100, 86), (60, 86)], "#6f8494")
    s += poly([(172, 60), (210, 40), (210, 66), (172, 86)], "#8ea2b1")
    s += poly([(132, 86), (170, 66), (170, 150), (132, 170)], "#56697a")
    s += poly([(172, 170), (210, 150), (210, 176), (172, 196)], "#8ea2b1")
    s += poly([(60, 60), (98, 40), (210, 40), (172, 60)], "#a7b8c4")
    return s


def res_aluminum():
    # 巻いた板 (コイル)
    s = R(84, 76, 138, 112, "#d8dfe4", rx=0)
    s += R(84, 76, 138, 22, "#eef2f4", rx=0, sw=0)
    s += R(84, 76, 138, 112, "none", rx=0)
    s += E(84, 132, 46, 56, "#c3cdd4")
    s += E(84, 132, 30, 38, "#dfe5e9", sw=6)
    s += E(84, 132, 15, 19, DARK_D, sw=5)
    s += L(222, 188, 236, 214, OUT, 6) + P("M180,188 L222,188 L240,216 L198,216 Z", "#d8dfe4")
    return s


def res_titanium():
    # 六角棒
    s = poly([(70, 92), (200, 64), (226, 94), (226, 142), (96, 170), (70, 140)], "#8fa2b3")
    s += poly([(70, 92), (200, 64), (226, 94), (96, 122)], "#b6c5d1", sw=0)
    s += poly([(70, 92), (200, 64), (226, 94), (226, 142), (96, 170), (70, 140)], "none")
    s += poly([(30, 118), (50, 82), (90, 82), (110, 118), (90, 154), (50, 154)], "#a9bac7")
    s += poly([(30, 118), (50, 82), (90, 82), (110, 118), (90, 154), (50, 154)], "none")
    s += C(70, 118, 10, "#7d90a0", sw=5)
    s += L(96, 122, 96, 170, OUT, 5)
    return s


def res_glass():
    s = poly([(70, 40), (200, 64), (186, 220), (56, 196)], "#bfe6ee")
    s += poly([(70, 40), (200, 64), (196, 108), (66, 84)], "#d8f2f6", sw=0)
    s += poly([(70, 40), (200, 64), (186, 220), (56, 196)], "none")
    s += L(96, 104, 142, 70, "#ffffff", 10) + L(92, 140, 164, 88, "#ffffff", 8) + L(134, 186, 168, 160, "#ffffff", 7)
    return s


def res_plastic():
    s = ""
    for (x, y, c, l) in ((82, 98, "#f0ede2", "#ffffff"), (150, 86, TEAL, TEAL_L), (184, 150, ORANGE, "#f2b385"),
                         (118, 160, "#f0ede2", "#ffffff"), (64, 176, ORANGE, "#f2b385"), (156, 206, TEAL, TEAL_L)):
        s += E(x, y, 34, 26, c, extra='class="mg"')
        s += E(x - 10, y - 8, 10, 6, l, sw=0)
    return s


def res_silicon():
    s = P("M128,36 A92,92 0 1 1 84,212 L172,212 A92,92 0 0 1 128,36 Z", "#7c7f9c")
    s = P("M84,210 A92,92 0 1 1 172,210 Z", "#7c7f9c")
    for gx in range(-2, 3):
        for gy in range(-2, 2):
            x = 128 + gx * 30 - 11
            y = 118 + gy * 30 - 11
            if (x + 11 - 128) ** 2 + (y + 11 - 126) ** 2 < 70 ** 2:
                s += R(x, y, 22, 22, "#a7abc9", rx=3, sw=0)
    s += L(98, 70, 120, 62, "#c9cce2", 6)
    return s


def res_fuel():
    s = P("M52,70 L150,70 L204,110 L204,220 L52,220 Z", "#c94d3e")
    s += P("M52,180 L204,180 L204,220 L52,220 Z", "#a63c30", sw=0)
    s += P("M52,70 L150,70 L204,110 L204,220 L52,220 Z", "none")
    s += L(78, 118, 178, 196, "#a63c30", 10) + L(178, 118, 78, 196, "#a63c30", 10)
    s += R(68, 40, 70, 24, DARK, rx=8)
    s += R(178, 60, 26, 30, STEEL_D, rx=4)
    return s


# =====================================================================
# 部品 (16種) — 形で区別
# =====================================================================

def res_iron_plate():
    s = poly([(36, 150), (154, 196), (222, 128), (104, 84)], "#7f8a92")
    s += poly([(36, 132), (154, 178), (222, 110), (104, 66)], "#c3cbd0")
    s += poly([(36, 132), (36, 150), (154, 196), (154, 178)], "#9aa3aa", sw=0)
    s += poly([(36, 132), (154, 178), (222, 110), (104, 66), (104, 66)], "none")
    s += P("M36,132 L36,150 L154,196 L222,128 L222,110", "none")
    for (x, y) in ((72, 132), (150, 160), (186, 112), (110, 86)):
        s += E(x, y, 9, 6, DARK, sw=0)
    return s


def res_screw():
    s = ""
    s += P("M110,96 L146,96 L146,190 L128,226 L110,190 Z", "#c6ced3")
    for y in (110, 132, 154, 176):
        s += L(110, y, 146, y + 12, OUT, 6)
    s += P("M70,92 Q70,40 128,40 Q186,40 186,92 Z", "#dfe5e9")
    s += L(104, 66, 152, 66, OUT, 8)
    return s


def res_bolt():
    s = ""
    s += R(98, 98, 44, 112, "#9aa3aa", rx=4)
    for y in (122, 144, 166, 188):
        s += L(98, y, 142, y + 10, OUT, 6)
    s += poly([(64, 60), (82, 40), (158, 40), (176, 60), (176, 100), (64, 100)], "#b4bdc4")
    s += poly([(82, 40), (158, 40), (176, 60), (64, 60)], "#d3d9dd", sw=0)
    s += poly([(64, 60), (82, 40), (158, 40), (176, 60), (176, 100), (64, 100)], "none")
    s += L(104, 60, 104, 100, OUT, 5) + L(136, 60, 136, 100, OUT, 5)
    # ナット
    s += poly([(160, 176), (186, 160), (214, 176), (214, 206), (186, 222), (160, 206)], "#b4bdc4")
    s += C(187, 191, 11, DARK_D, sw=5)
    return s


def res_spring():
    s = R(84, 34, 88, 14, STEEL_D, rx=6)
    for i in range(6):
        y = 60 + i * 26
        s += f'<path d="M84,{y} Q128,{y + 26} 172,{y}" fill="none" stroke="{OUT}" stroke-width="{12 + 2 * 7}" stroke-linecap="round"/>'
        s += f'<path d="M84,{y} Q128,{y + 26} 172,{y}" fill="none" stroke="#c9d1d6" stroke-width="12" stroke-linecap="round"/>'
    s += R(84, 214, 88, 14, STEEL_D, rx=6)
    return s


def res_pipe():
    s = P("M44,92 L150,92 Q204,92 204,146 L204,214 L150,214 L150,146 L44,146 Z", "#8fa0aa")
    s += P("M44,92 L150,92 Q204,92 204,146 L182,146 Q182,114 150,114 L44,114 Z", "#b2c0c8", sw=0)
    s += P("M44,92 L150,92 Q204,92 204,146 L204,214 L150,214 L150,146 L44,146 Z", "none")
    s += R(28, 82, 20, 74, DARK, rx=4)
    s += R(140, 204, 74, 20, DARK, rx=4)
    return s


def res_gear():
    return gear(128, 128, 98, 74, 12, STEEL, STEEL_D, 38, 16, rot=0.1) + C(128, 128, 38, "none") + \
        C(128, 128, 56, "none", sw=5)


def res_bearing():
    s = C(128, 128, 98, STEEL)
    s += C(128, 128, 72, DARK_D)
    for i in range(8):
        a = i * math.pi / 4
        s += C(128 + 60 * math.cos(a), 128 + 60 * math.sin(a), 14, CREAM, sw=6)
    s += C(128, 128, 44, STEEL_D)
    s += C(128, 128, 22, DARK_D, sw=6)
    return s


def res_wire():
    s = E(60, 128, 24, 84, DARK)
    s += R(60, 62, 120, 132, "#d9783a", rx=0)
    for x in range(72, 180, 14):
        s += L(x, 64, x, 192, "#b5602a", 5)
    s += R(60, 62, 120, 132, "none", rx=0)
    s += E(180, 128, 24, 84, DARK)
    s += E(180, 128, 10, 20, DARK_D, sw=5)
    s += f'<path d="M150,192 Q170,232 226,214" fill="none" stroke="{OUT}" stroke-width="20" stroke-linecap="round"/>'
    s += f'<path d="M150,192 Q170,232 226,214" fill="none" stroke="#d9783a" stroke-width="8" stroke-linecap="round"/>'
    return s


def res_coil():
    s = R(22, 110, 212, 36, STEEL_D, rx=8)
    for x in range(56, 204, 18):
        s += R(x, 74, 14, 108, "#d9783a", rx=7, sw=6)
        s += R(x + 3, 80, 4, 40, "#f2a36d", rx=2, sw=0)
    return s


def res_motor():
    s = R(40, 196, 150, 24, DARK, rx=6)
    s += R(186, 118, 50, 20, STEEL, rx=4)                 # 軸
    s += R(44, 70, 140, 132, TEAL, rx=26)
    s += R(44, 70, 140, 30, TEAL_L, rx=0, sw=0)
    s += R(44, 70, 140, 132, "none", rx=26)
    for y in (114, 138, 162):
        s += L(64, y, 164, y, TEAL_D, 7)
    s += R(166, 84, 34, 104, STEEL_D, rx=10)
    return s


def res_circuit_board():
    s = R(30, 44, 196, 168, "#3f8f5c", rx=16)
    s += P("M54,80 L104,80 L120,96 L176,96", "none", sw=7, stroke="#7fcf93")
    s += P("M54,176 L96,176 L112,160 L200,160", "none", sw=7, stroke="#7fcf93")
    s += P("M200,70 L200,128 L176,128", "none", sw=7, stroke="#7fcf93")
    s += R(110, 112, 60, 40, DARK, rx=4)
    for (x, y) in ((54, 80), (176, 96), (54, 176), (200, 160), (200, 70), (176, 128)):
        s += C(x, y, 9, YELLOW, sw=4)
    return s


def res_chip():
    s = ""
    for i in range(5):
        p = 74 + i * 27
        s += R(p - 6, 28, 12, 30, STEEL, rx=3, sw=5) + R(p - 6, 198, 12, 30, STEEL, rx=3, sw=5)
        s += R(28, p - 6, 30, 12, STEEL, rx=3, sw=5) + R(198, p - 6, 30, 12, STEEL, rx=3, sw=5)
    s += R(52, 52, 152, 152, "#2f353b", rx=14)
    s += R(52, 52, 152, 30, "#41484f", rx=0, sw=0)
    s += R(52, 52, 152, 152, "none", rx=14)
    s += C(80, 180, 9, "#596169", sw=0)
    s += R(98, 98, 60, 60, "#41484f", rx=6, sw=0)
    return s


def res_sensor():
    s = R(40, 180, 120, 40, DARK, rx=8)
    s += P("M46,182 Q46,90 100,90 Q154,90 154,182 Z", STEEL)
    s += C(100, 140, 30, "#24313a")
    s += C(100, 140, 16, TEAL, sw=0)
    s += C(92, 132, 6, "#ffffff", sw=0)
    for r in (34, 58, 82):
        s += f'<path d="M{168 + r * 0.2:.0f},{140 - r} Q{168 + r},{140} {168 + r * 0.2:.0f},{140 + r}" fill="none" stroke="{TEAL}" stroke-width="10" stroke-linecap="round"/>'
    return s


def res_battery():
    s = R(104, 26, 48, 24, STEEL_D, rx=6)
    s += R(64, 44, 128, 186, DARK, rx=18)
    s += R(82, 64, 92, 146, "#24313a", rx=8, sw=0)
    for i, y in enumerate((170, 134, 98)):
        s += R(92, y, 72, 28, TEAL if i < 2 else TEAL_D, rx=5, sw=0)
    s += L(118, 112, 138, 112, CREAM, 7) + L(128, 102, 128, 122, CREAM, 7)
    return s


def res_solar_panel():
    s = L(128, 170, 128, 222, OUT, 16) + L(128, 170, 128, 222, STEEL_D, 6)
    s += R(84, 212, 88, 18, DARK, rx=6)
    pts = [(40, 70), (226, 46), (214, 172), (26, 186)]
    s += poly(pts, "#3b5e9a")
    for k in (1, 2, 3):
        t = k / 4
        x1 = 40 + (226 - 40) * t
        y1 = 70 + (46 - 70) * t
        x2 = 26 + (214 - 26) * t
        y2 = 186 + (172 - 186) * t
        s += L(x1, y1, x2, y2, "#7ea2dc", 5)
    for k in (1, 2):
        t = k / 3
        s += L(40 + (26 - 40) * t, 70 + (186 - 70) * t, 226 + (214 - 226) * t, 46 + (172 - 46) * t, "#7ea2dc", 5)
    s += poly(pts, "none")
    return s


def res_fuel_tank():
    s = R(34, 82, 188, 112, CREAM, rx=56)
    s += R(34, 82, 188, 30, "#f7f3ea", rx=0, sw=0)
    s += R(34, 82, 188, 112, "none", rx=56)
    s += R(82, 78, 24, 120, ORANGE, rx=4)
    s += R(150, 78, 24, 120, ORANGE, rx=4)
    s += R(120, 52, 20, 30, STEEL_D, rx=4)
    s += R(108, 42, 44, 14, DARK, rx=5)
    s += R(56, 190, 22, 30, DARK, rx=4) + R(178, 190, 22, 30, DARK, rx=4)
    return s


# =====================================================================
# 製品 (6種)
# =====================================================================

def res_industrial_machine():
    s = R(26, 206, 204, 24, DARK, rx=6)
    s += R(40, 60, 150, 150, "#6f8494", rx=14)
    s += R(40, 60, 150, 34, "#8ea2b1", rx=0, sw=0)
    s += R(40, 60, 150, 150, "none", rx=14)
    s += R(60, 104, 70, 46, "#24313a", rx=6)
    s += P("M68,138 L84,124 L98,132 L120,112", "none", sw=5, stroke=TEAL_L)
    s += C(78, 176, 10, ORANGE, sw=5) + C(108, 176, 10, YELLOW, sw=5)
    s += gear(186, 92, 50, 38, 9, ORANGE, ORANGE_D, 20, 9, rot=0.2)
    return s


def res_mining_drone():
    s = ""
    for (x, y) in ((54, 70), (202, 70)):
        s += L(x, y + 14, 128, 110, OUT, 22) + L(x, y + 14, 128, 110, STEEL_D, 10)
        s += E(x, y, 46, 12, TEAL_L)
        s += R(x - 6, y, 12, 20, DARK, rx=3, sw=5)
    s += poly([(104, 172), (152, 172), (128, 236)], STEEL)
    s += L(114, 190, 142, 182, OUT, 5) + L(118, 210, 138, 204, OUT, 5)
    s += R(76, 96, 104, 76, ORANGE, rx=22)
    s += R(76, 96, 104, 22, "#f0a874", rx=0, sw=0)
    s += R(76, 96, 104, 76, "none", rx=22)
    s += C(128, 134, 18, "#24313a")
    s += C(122, 128, 5, "#ffffff", sw=0)
    return s


def res_robot_arm():
    s = E(84, 210, 64, 20, DARK)
    s += R(54, 166, 60, 46, ORANGE_D, rx=12)
    s += thick([(84, 176), (84, 92)], ORANGE, 30)
    s += thick([(84, 92), (170, 68)], ORANGE, 26)
    s += C(84, 176, 16, CREAM) + C(84, 92, 16, CREAM) + C(170, 68, 13, CREAM)
    s += P("M176,74 L214,64 L222,82 L188,92 Z", STEEL)
    s += P("M176,74 L206,112 L192,120 L170,88 Z", STEEL)
    return s


def res_generator():
    s = R(34, 70, 188, 132, "#5a6b78", rx=16)
    s += R(34, 70, 188, 30, "#71838f", rx=0, sw=0)
    s += R(34, 70, 188, 132, "none", rx=16)
    for y in (116, 136, 156, 176):
        s += L(56, y, 100, y, DARK_D, 6)
    s += P("M152,92 L118,150 L142,150 L126,196 L178,130 L152,130 L168,92 Z", YELLOW)
    s += C(66, 214, 16, DARK) + C(190, 214, 16, DARK)
    s += R(88, 48, 80, 22, STEEL_D, rx=6)
    return s


def res_rocket_part():
    # ロケットエンジン (燃焼室 + ベルノズル)
    s = R(84, 26, 88, 54, "#6f8494", rx=10)
    s += R(62, 40, 26, 28, ORANGE, rx=5) + R(168, 40, 26, 28, ORANGE, rx=5)
    s += R(104, 76, 48, 30, STEEL_D, rx=4)
    s += P("M104,104 L152,104 Q164,170 212,226 L44,226 Q92,170 104,104 Z", STEEL)
    s += P("M128,104 L152,104 Q164,170 212,226 L128,226 Z", STEEL_D, sw=0)
    s += P("M104,104 L152,104 Q164,170 212,226 L44,226 Q92,170 104,104 Z", "none")
    s += P("M80,180 Q128,192 176,180", "none", sw=10, stroke=ORANGE)
    return s


def res_hull_panel():
    s = P("M36,74 Q128,40 220,74 L220,196 Q128,162 36,196 Z", "#7fa3a8")
    s += P("M36,74 Q128,40 220,74 L220,104 Q128,70 36,104 Z", "#a6c5c9", sw=0)
    s += P("M36,74 Q128,40 220,74 L220,196 Q128,162 36,196 Z", "none")
    s += P("M128,52 L128,170", "none", sw=6)
    for (x, y) in ((56, 92), (56, 176), (110, 72), (110, 154), (148, 72), (148, 154), (202, 92), (202, 176)):
        s += C(x, y, 6, DARK, sw=0)
    return s


# ---- 惑星専用の船部品 (従来の部品の形を引き継ぎ、色と印で見分ける) ----

def res_cold_hull_panel():
    # 耐寒船体パネル: 船体パネルの形を氷の色にし、中央に雪の結晶
    s = P("M36,74 Q128,40 220,74 L220,196 Q128,162 36,196 Z", "#8fc7dc")
    s += P("M36,74 Q128,40 220,74 L220,104 Q128,70 36,104 Z", "#cdeef7", sw=0)
    s += P("M36,74 Q128,40 220,74 L220,196 Q128,162 36,196 Z", "none")
    for (x, y) in ((56, 92), (56, 176), (202, 92), (202, 176)):
        s += C(x, y, 6, DARK, sw=0)
    cx, cy, r = 128, 124, 40
    for k in range(3):
        a = math.pi / 3 * k
        dx, dy = r * math.cos(a), r * math.sin(a)
        s += L(cx - dx, cy - dy, cx + dx, cy + dy, "#ffffff", 9)
        for sgn in (-1, 1):  # 枝先の小さな V
            ex, ey = cx + sgn * dx * 0.62, cy + sgn * dy * 0.62
            for b in (-0.6, 0.6):
                bx, by = math.cos(a + b) * 13 * sgn, math.sin(a + b) * 13 * sgn
                s += L(ex, ey, ex + bx, ey + by, "#ffffff", 6)
    return s


def res_heat_rocket_part():
    # 耐熱ロケット部品: ロケット部品の形をチタン色にし、ノズルに耐熱の帯と熱の揺らぎ
    s = R(84, 26, 88, 54, "#5f7482", rx=10)
    s += R(62, 40, 26, 28, "#d9533b", rx=5) + R(168, 40, 26, 28, "#d9533b", rx=5)
    s += R(104, 76, 48, 30, "#7d90a0", rx=4)
    s += P("M104,104 L152,104 Q164,170 212,226 L44,226 Q92,170 104,104 Z", "#a9bac7")
    s += P("M128,104 L152,104 Q164,170 212,226 L128,226 Z", "#8fa2b3", sw=0)
    # ノズルの下半分が赤熱している (小さく表示しても従来のロケット部品と見分けられるように)
    s += P("M74,176 Q128,186 182,176 Q192,204 212,226 L44,226 Q64,204 74,176 Z", "#e0603f", sw=0)
    s += P("M58,206 Q128,218 198,206 Q204,216 212,226 L44,226 Q50,216 58,206 Z", YELLOW, sw=0)
    s += P("M104,104 L152,104 Q164,170 212,226 L44,226 Q92,170 104,104 Z", "none")
    s += P("M92,146 Q128,156 164,146", "none", sw=8, stroke="#d9533b")
    return s


FACILITIES = {
    "facility_miner": facility_miner, "facility_smelter": facility_smelter,
    "facility_processor": facility_processor, "facility_assembler": facility_assembler,
    "facility_port": facility_port, "facility_belt": facility_belt,
}

# ResourceId の列挙名 (PascalCase) をスネークケースにしたもの = res_*.png のファイル名
RESOURCES = {
    # 原料
    "iron_ore": res_iron_ore, "copper_ore": res_copper_ore, "coal": res_coal, "quartz": res_quartz,
    "crude_oil": res_crude_oil, "titanium_ore": res_titanium_ore, "uranium_ore": res_uranium_ore,
    "ice_water": res_ice_water, "bauxite": res_bauxite,
    # 素材
    "iron": res_iron, "copper": res_copper, "glass": res_glass, "plastic": res_plastic, "steel": res_steel,
    "aluminum": res_aluminum, "silicon": res_silicon, "titanium": res_titanium, "fuel": res_fuel,
    # 部品
    "iron_plate": res_iron_plate, "screw": res_screw, "bolt": res_bolt, "spring": res_spring, "pipe": res_pipe,
    "gear": res_gear, "bearing": res_bearing, "wire": res_wire, "coil": res_coil, "motor": res_motor,
    "circuit_board": res_circuit_board, "chip": res_chip, "sensor": res_sensor, "battery": res_battery,
    "solar_panel": res_solar_panel, "fuel_tank": res_fuel_tank,
    # 製品
    "industrial_machine": res_industrial_machine, "mining_drone": res_mining_drone, "robot_arm": res_robot_arm,
    "generator": res_generator, "rocket_part": res_rocket_part, "hull_panel": res_hull_panel,
    # 惑星専用の船部品
    "cold_hull_panel": res_cold_hull_panel, "heat_rocket_part": res_heat_rocket_part,
}


# =====================================================================
# 装飾品 (15種 = レア度3 x 対象5)。カットした宝石のメダルに、対象の設備の印を白抜きで入れる。
# レア度は宝石の色で見分ける (ノーマル=緑 / レア=青 / エピック=金 + きらめき)。
# ファイル名: orn_{normal|rare|epic}_{generic|miner|smelter|processor|assembler}
# =====================================================================

ORN_RARITY = {
    # 名前: (本体, 明るい面, 暗い面)
    "normal": ("#6fbf7f", "#a8e0b0", "#4a8f5a"),
    "rare": ("#4f8fd9", "#94c2f2", "#3567a8"),
    "epic": ("#f0b440", "#fde08a", "#c47f22"),
}


def orn_emblem(target):
    cx, cy = 128, 136
    if target == "generic":  # 星
        pts = []
        for i in range(10):
            a = -math.pi / 2 + i * math.pi / 5
            r = 40 if i % 2 == 0 else 17
            pts.append((cx + r * math.cos(a), cy + r * math.sin(a)))
        return poly(pts, CREAM, sw=7)
    if target == "miner":  # ドリルの刃
        s = R(cx - 16, cy - 40, 32, 18, STEEL_L, rx=4, sw=7)
        s += poly([(cx - 30, cy - 22), (cx + 30, cy - 22), (cx, cy + 44)], CREAM, sw=7)
        s += L(cx - 18, cy - 2, cx + 18, cy - 12, OUT, 6) + L(cx - 9, cy + 18, cx + 10, cy + 10, OUT, 6)
        return s
    if target == "smelter":  # 炎
        s = P(f"M{cx},{cy - 44} Q{cx + 40},{cy - 4} {cx + 30},{cy + 22} Q{cx + 20},{cy + 44} {cx},{cy + 44} "
              f"Q{cx - 20},{cy + 44} {cx - 30},{cy + 22} Q{cx - 38},{cy - 4} {cx - 12},{cy - 22} "
              f"Q{cx - 10},{cy - 2} {cx},{cy + 2} Q{cx + 6},{cy - 20} {cx},{cy - 44} Z", CREAM, sw=7)
        s += P(f"M{cx},{cy + 4} Q{cx + 18},{cy + 20} {cx + 10},{cy + 34} Q{cx},{cy + 42} {cx - 10},{cy + 34} "
               f"Q{cx - 16},{cy + 20} {cx},{cy + 4} Z", ORANGE, sw=0)
        return s
    if target == "processor":  # 歯車
        return gear(cx, cy, 44, 32, 8, CREAM, STEEL_L, 14, hole_r=7)
    # assembler: レンチ
    s = thick([(cx - 26, cy + 30), (cx + 16, cy - 12)], CREAM, 16)
    s += C(cx + 22, cy - 18, 22, CREAM, sw=7)
    s += poly([(cx + 22, cy - 18), (cx + 30, cy - 46), (cx + 50, cy - 26)], DARK, sw=0)
    s += C(cx - 26, cy + 30, 5, OUT, sw=0)
    return s


def ornament(rarity, target):
    body, light, dark = ORN_RARITY[rarity]
    cx, cy = 128, 132
    # 八角形の宝石 (上半分を明るい面、下半分を暗い面にした1段の陰)
    pts = [(cx + 96 * math.cos(math.pi / 8 + k * math.pi / 4), cy + 96 * math.sin(math.pi / 8 + k * math.pi / 4))
           for k in range(8)]
    s = poly(pts, body)
    s += poly([pts[4], pts[5], pts[6], pts[7], (cx + 60, cy - 30), (cx - 60, cy - 30)], light, sw=0)
    s += poly([pts[0], pts[1], pts[2], pts[3], (cx - 70, cy + 40), (cx + 70, cy + 40)], dark, sw=0)
    s += poly(pts, "none")
    # 中央の台座 (印が読めるように暗い円)
    s += C(cx, cy + 4, 58, DARK)
    s += orn_emblem(target)
    if rarity == "epic":  # きらめき
        for (x, y, r) in ((50, 46, 16), (212, 60, 12), (214, 214, 10)):
            s += poly([(x, y - r * 1.6), (x + r * 0.45, y - r * 0.45), (x + r * 1.6, y), (x + r * 0.45, y + r * 0.45),
                       (x, y + r * 1.6), (x - r * 0.45, y + r * 0.45), (x - r * 1.6, y), (x - r * 0.45, y - r * 0.45)],
                      "#ffffff", sw=5)
    elif rarity == "rare":  # 小さな光
        s += poly([(54, 34), (62, 54), (82, 62), (62, 70), (54, 90), (46, 70), (26, 62), (46, 54)], "#ffffff", sw=5)
    return s


ORNAMENTS = {f"orn_{r}_{t}": (lambda r=r, t=t: ornament(r, t))
             for r in ("normal", "rare", "epic")
             for t in ("generic", "miner", "smelter", "processor", "assembler")}


# =====================================================================
# 背景 (2048x1024): 大きな惑星の弧 + 岩肌とクレーターの地面。UI の背面に敷く前提で暗く抑える
# =====================================================================

# 惑星ごとの色調 (0 プロメテウスは従来の青緑。1 氷、2 火山、3 嵐)。
# コードには惑星テーマ色の定義が無いため、惑星の特徴 (氷結水・耐熱部品・耐寒船体) から決めてここにまとめる。
PLANET_THEMES = [
    # sky_top, sky_bottom, planet_lit, planet_dark, band, rim, far_ridge, ground, ground_dark, rock
    dict(sky0="#0a141a", sky1="#13262d", lit="#2f8a8e", mid="#1f5a60", dark="#123a40", band="#24676d",
         band2="#1a5055", rim="#7fd6cf", ridge="#1d2a2f", ground="#2b2622", ground2="#1f1b18", rock="#3a332d"),
    dict(sky0="#0a1220", sky1="#16283c", lit="#9cc8e6", mid="#5f8fb4", dark="#30506e", band="#b8dcf0",
         band2="#4f7fa4", rim="#d6f0ff", ridge="#22303e", ground="#3a4652", ground2="#28323c", rock="#58687a"),
    dict(sky0="#170c0a", sky1="#2c1410", lit="#d8703a", mid="#9a3e24", dark="#561e14", band="#f0a040",
         band2="#7a2e1c", rim="#ffb070", ridge="#2c1c18", ground="#2e221d", ground2="#1e1512", rock="#4a3026"),
    dict(sky0="#100c1c", sky1="#211a34", lit="#8e7fc0", mid="#5a4c8a", dark="#30285a", band="#b0a4dc",
         band2="#463a76", rim="#cfc4ff", ridge="#221e30", ground="#2a2632", ground2="#1c1a24", rock="#423c52"),
]


def background(planet=0):
    t = PLANET_THEMES[planet]
    W, H = 2048, 1024
    defs = (
        f'<linearGradient id="sky" x1="0" y1="0" x2="0" y2="1">'
        f'<stop offset="0" stop-color="{t["sky0"]}"/><stop offset="1" stop-color="{t["sky1"]}"/></linearGradient>'
        # 惑星本体: 左下から光が当たる球の陰影 (中心をずらした放射グラデーション)
        f'<radialGradient id="pl" cx="0.30" cy="0.78" r="0.95">'
        f'<stop offset="0" stop-color="{t["lit"]}"/><stop offset="0.45" stop-color="{t["mid"]}"/>'
        f'<stop offset="1" stop-color="{t["dark"]}"/></radialGradient>'
        # 大気の縁: 惑星の外へ薄く広がる光
        f'<radialGradient id="atm" cx="0.5" cy="0.5" r="0.5">'
        f'<stop offset="0.86" stop-color="{t["rim"]}" stop-opacity="0"/>'
        f'<stop offset="0.905" stop-color="{t["rim"]}" stop-opacity="0.45"/>'
        f'<stop offset="1" stop-color="{t["rim"]}" stop-opacity="0"/></radialGradient>'
        # 地平の霞 (遠景の山の上に薄くかかる)
        f'<linearGradient id="haze" x1="0" y1="0" x2="0" y2="1">'
        f'<stop offset="0" stop-color="{t["rim"]}" stop-opacity="0"/>'
        f'<stop offset="1" stop-color="{t["rim"]}" stop-opacity="0.10"/></linearGradient>'
        f'<linearGradient id="gnd" x1="0" y1="0" x2="0" y2="1">'
        f'<stop offset="0" stop-color="{t["ground"]}"/><stop offset="1" stop-color="{t["ground2"]}"/></linearGradient>'
        f'<radialGradient id="crater" cx="0.5" cy="0.35" r="0.6">'
        f'<stop offset="0" stop-color="#000" stop-opacity="0.42"/><stop offset="1" stop-color="#000" stop-opacity="0.10"/></radialGradient>'
        f'<filter id="soft" x="-50%" y="-50%" width="200%" height="200%"><feGaussianBlur stdDeviation="2.2"/></filter>'
        f'<filter id="term" x="-20%" y="-20%" width="140%" height="140%"><feGaussianBlur stdDeviation="36"/></filter>'
        f'<clipPath id="plc"><circle cx="1820" cy="-120" r="640"/></clipPath>'
    )
    s = f'<defs>{defs}</defs><rect width="{W}" height="{H}" fill="url(#sky)"/>'
    # 星: 3層 (遠い=小さく暗く多い / 中 / 近い=大きく明るく少ない・にじみ付き) で奥行きを出す
    seed = 12345 + planet * 977

    def rnd():
        nonlocal seed
        seed = (seed * 1103515245 + 12345) & 0x7FFFFFFF
        return seed

    for (n, r0, r1, op0, op1, blur) in ((220, 0.7, 1.3, 0.15, 0.35, False),
                                         (110, 1.2, 2.0, 0.30, 0.60, False),
                                         (26, 2.2, 3.2, 0.55, 0.90, True)):
        for _ in range(n):
            x = rnd() % W
            y = rnd() % 720
            r = r0 + (rnd() % 100) / 100.0 * (r1 - r0)
            op = op0 + (rnd() % 100) / 100.0 * (op1 - op0)
            if blur:
                s += f'<circle cx="{x}" cy="{y}" r="{r * 3:.1f}" fill="#d9e6e8" opacity="{op * 0.25:.2f}" filter="url(#soft)"/>'
            s += f'<circle cx="{x}" cy="{y}" r="{r:.1f}" fill="#e6f0f2" opacity="{op:.2f}"/>'
    # 大気の縁 (惑星より少し大きい円)
    s += '<circle cx="1820" cy="-120" r="720" fill="url(#atm)"/>'
    # 惑星本体 + 帯 + クレーター (惑星の円で切り抜く)
    s += '<circle cx="1820" cy="-120" r="640" fill="url(#pl)"/>'
    s += '<g clip-path="url(#plc)">'
    for (cx, cy, rx, ry, c, op) in ((1640, 180, 160, 30, t["band"], 0.35), (1880, 330, 220, 36, t["band"], 0.30),
                                    (1520, 360, 90, 18, t["band2"], 0.55), (2000, 120, 120, 22, t["band2"], 0.55),
                                    (1760, 440, 260, 20, t["band2"], 0.35)):
        s += f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" fill="{c}" opacity="{op}"/>'
    # クレーター: 暗い窪み + 光の当たる側 (左下) の明るい縁
    for (cx, cy, r) in ((1450, 260, 38), (1600, 420, 26), (1960, 470, 44), (1720, 300, 18), (1380, 120, 22)):
        s += f'<ellipse cx="{cx}" cy="{cy}" rx="{r}" ry="{r * 0.8:.0f}" fill="url(#crater)"/>'
        s += (f'<path d="M{cx - r},{cy} A{r},{r * 0.8:.0f} 0 0 0 {cx + r * 0.6:.0f},{cy + r * 0.64:.0f}" '
              f'fill="none" stroke="{t["rim"]}" stroke-width="3" opacity="0.35"/>')
    # 夜側 (右上) の影: 太い影の円をずらして重ねる
    s += f'<circle cx="2060" cy="-360" r="700" fill="{t["dark"]}" opacity="0.6" filter="url(#term)"/>'
    s += '</g>'
    s += f'<circle cx="1820" cy="-120" r="640" fill="none" stroke="{t["rim"]}" stroke-width="3" opacity="0.55"/>'
    # 小さな衛星 (球の陰影つき)
    s += (f'<circle cx="330" cy="170" r="46" fill="{t["ridge"]}"/>'
          f'<circle cx="318" cy="182" r="40" fill="{t["mid"]}" opacity="0.35"/>'
          f'<path d="M296,140 A46,46 0 0 0 330,216 A52,52 0 0 1 296,140 Z" fill="#000" opacity="0.25"/>'
          f'<circle cx="330" cy="170" r="46" fill="none" stroke="{t["rim"]}" stroke-width="1.5" opacity="0.4"/>')
    # 遠景の山並み (2段: 奥を薄く)
    s += ('<path d="M0,730 L160,690 L300,712 L460,660 L600,700 L760,676 L900,700 L1060,650 L1220,690 L1380,664 '
          f'L1540,700 L1700,656 L1860,690 L2048,668 L2048,1024 L0,1024 Z" fill="{t["ridge"]}" opacity="0.55"/>')
    s += ('<path d="M0,760 L120,700 L240,730 L380,650 L520,710 L640,680 L800,720 L940,640 L1100,700 L1240,670 '
          f'L1400,720 L1560,660 L1720,700 L1880,650 L2048,690 L2048,1024 L0,1024 Z" fill="{t["ridge"]}"/>')
    s += f'<rect x="0" y="600" width="{W}" height="240" fill="url(#haze)"/>'
    # 手前の地面 (上から下へ暗く)
    s += ('<path d="M0,840 L160,812 L300,830 L460,800 L640,826 L820,806 L1000,834 L1180,810 L1360,830 '
          'L1540,804 L1720,828 L1900,812 L2048,826 L2048,1024 L0,1024 Z" fill="url(#gnd)"/>')
    # 地面の縁の明かり
    s += ('<path d="M0,840 L160,812 L300,830 L460,800 L640,826 L820,806 L1000,834 L1180,810 L1360,830 '
          f'L1540,804 L1720,828 L1900,812 L2048,826" fill="none" stroke="{t["rock"]}" stroke-width="3" opacity="0.8"/>')
    # クレーター (内側の陰 + 手前の縁の明かり)
    for (cx, cy, rx, ry) in ((240, 930, 120, 26), (760, 900, 80, 18), (1220, 950, 150, 30), (1700, 910, 96, 20),
                             (1960, 980, 70, 16), (480, 990, 60, 12)):
        s += f'<ellipse cx="{cx}" cy="{cy}" rx="{rx}" ry="{ry}" fill="url(#crater)"/>'
        s += f'<path d="M{cx - rx},{cy} A{rx},{ry} 0 0 0 {cx + rx},{cy}" fill="none" stroke="{t["rock"]}" stroke-width="5"/>'
        s += (f'<path d="M{cx - rx * 0.8:.0f},{cy - ry * 0.4:.0f} A{rx},{ry} 0 0 1 {cx + rx * 0.5:.0f},{cy - ry * 0.85:.0f}" '
              f'fill="none" stroke="#000" stroke-width="4" opacity="0.25"/>')
    # 岩 (光の当たる面を明るく)
    for (x, y, w) in ((90, 860, 50), (1010, 870, 40), (1450, 880, 60), (1830, 870, 44), (620, 900, 34)):
        s += f'<path d="M{x},{y} L{x + w * 0.3},{y - w * 0.5} L{x + w * 0.8},{y - w * 0.45} L{x + w},{y} Z" fill="{t["rock"]}"/>'
        s += f'<path d="M{x},{y} L{x + w * 0.3},{y - w * 0.5} L{x + w * 0.45},{y} Z" fill="#fff" opacity="0.10"/>'
        s += f'<ellipse cx="{x + w * 0.5}" cy="{y + 3}" rx="{w * 0.6}" ry="4" fill="#000" opacity="0.3"/>'
    return svg(s, W, H)


def icon_svg(fn):
    return svg(finish(fn()), scale=SCALE)


def main():
    os.makedirs(BUILD, exist_ok=True)
    for name, fn in FACILITIES.items():
        with open(os.path.join(BUILD, f"{name}.svg"), "w", encoding="utf-8") as f:
            f.write(icon_svg(fn))
    for name, fn in RESOURCES.items():
        with open(os.path.join(BUILD, f"res_{name}.svg"), "w", encoding="utf-8") as f:
            f.write(icon_svg(fn))
    for name, fn in ORNAMENTS.items():
        with open(os.path.join(BUILD, f"{name}.svg"), "w", encoding="utf-8") as f:
            f.write(icon_svg(fn))
    # bg_planet.png は 0 プロメテウス (どの惑星でも最後の頼り)。bg_planet_{i}.png は惑星ごとの色違い
    with open(os.path.join(BUILD, "bg_planet.svg"), "w", encoding="utf-8") as f:
        f.write(background(0))
    for i in range(1, len(PLANET_THEMES)):
        with open(os.path.join(BUILD, f"bg_planet_{i}.svg"), "w", encoding="utf-8") as f:
            f.write(background(i))
    print(f"{len(FACILITIES)} facilities, {len(RESOURCES)} resources, {len(ORNAMENTS)} ornaments, "
          f"{len(PLANET_THEMES)} backgrounds -> {BUILD}")


if __name__ == "__main__":
    main()

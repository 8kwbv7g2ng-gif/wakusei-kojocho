"""
アイコンの目視確認用シートを作る (代表的な設備・資源・装飾品を、マスに近い背景色の上に並べる)。

  python3 Tools/icons/preview.py                         # 今のアイコンだけ
  python3 Tools/icons/preview.py --before DIR            # DIR の PNG (変更前) と並べて比べる

出力: Tools/icons/preview_icons.png
各アイコンは 96px (マスの設備アイコンの大きさ) と 40px (左上のレシピの小アイコン) に縮小して並べる。
縮小は LANCZOS (Unity はミップマップ + バイリニアなので、見え方はおおむね近い)。
"""
import argparse
import os

from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
ICONS = os.path.join(ROOT, "Assets", "Resources", "Icons")
OUT = os.path.join(HERE, "preview_icons.png")

SAMPLES = [
    "facility_miner", "facility_smelter", "facility_processor", "facility_assembler", "facility_port", "facility_belt",
    "res_iron_ore", "res_copper_ore", "res_coal", "res_crude_oil", "res_ice_water", "res_uranium_ore",
    "res_iron", "res_copper", "res_steel", "res_glass", "res_plastic", "res_fuel",
    "res_gear", "res_motor", "res_chip", "res_circuit_board", "res_battery", "res_spring",
    "res_rocket_part", "res_hull_panel", "res_mining_drone", "res_robot_arm", "res_cold_hull_panel", "res_heat_rocket_part",
    "orn_normal_generic", "orn_rare_miner", "orn_epic_smelter", "orn_normal_processor", "orn_rare_assembler", "orn_epic_generic",
]
CELL = (51, 71, 92)       # GameUI.CellColor (0.20, 0.28, 0.36)
BACK = (26, 36, 48)       # GameUI.BgColor の系統
COLS = 6


def font(size):
    for f in ("/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf", "DejaVuSans.ttf"):
        try:
            return ImageFont.truetype(f, size)
        except OSError:
            pass
    return ImageFont.load_default()


def tile(path, big=96, small=40):
    """1枚ぶん: マスの色の角丸に 96px と 40px を並べる。"""
    w, h = big + small + 30, big + 16
    t = Image.new("RGBA", (w, h), BACK + (255,))
    d = ImageDraw.Draw(t)
    d.rounded_rectangle([2, 2, big + 12, h - 3], 10, fill=CELL + (255,))
    d.rounded_rectangle([big + 18, h - small - 14, w - 3, h - 3], 8, fill=CELL + (255,))
    if os.path.exists(path):
        img = Image.open(path).convert("RGBA")
        t.alpha_composite(img.resize((big, big), Image.LANCZOS), (8, 8))
        t.alpha_composite(img.resize((small, small), Image.LANCZOS), (big + 22, h - small - 9))
    return t


def sheet(dirs, labels):
    f = font(13)
    tw, th = tile(os.path.join(ICONS, SAMPLES[0] + ".png")).size
    rows = (len(SAMPLES) + COLS - 1) // COLS
    block_w = COLS * (tw + 6) + 6
    head = 26
    W = block_w * len(dirs) + 10 * (len(dirs) - 1)
    H = head + rows * (th + 20) + 6
    out = Image.new("RGBA", (W, H), (16, 24, 32, 255))
    d = ImageDraw.Draw(out)
    for k, (src, label) in enumerate(zip(dirs, labels)):
        x0 = k * (block_w + 10)
        d.text((x0 + 8, 6), label, fill=(236, 230, 216), font=font(16))
        for i, name in enumerate(SAMPLES):
            cx = x0 + 6 + (i % COLS) * (tw + 6)
            cy = head + (i // COLS) * (th + 20)
            out.alpha_composite(tile(os.path.join(src, name + ".png")), (cx, cy))
            d.text((cx + 2, cy + th + 2), name.replace("facility_", "").replace("res_", "").replace("orn_", "orn ")[:20],
                   fill=(160, 178, 190), font=f)
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--before", help="比べる変更前のアイコンのフォルダ")
    a = ap.parse_args()
    if a.before:
        img = sheet([a.before, ICONS], ["before (v1: flat, 256px)", "after (v2: shaded, 512px)"])
    else:
        img = sheet([ICONS], ["icons"])
    img.convert("RGB").save(OUT, optimize=True)
    print(f"wrote {OUT} ({img.size[0]}x{img.size[1]})")


if __name__ == "__main__":
    main()

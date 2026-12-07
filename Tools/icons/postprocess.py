"""
render.js の PNG を Unity 用に整えて Assets/Resources/ へ置く。

- アイコン: 完全透明のピクセルにも近くの不透明色を染み出させる (アルファ0のまま)。
  Unity の既定の取り込み設定 (Alpha Is Transparency なし + バイリニア) でも縁が黒ずまない。
- 背景: 透過不要なので RGB で保存する。
"""
import os
import shutil

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "build", "png")
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
ICONS = os.path.join(ROOT, "Assets", "Resources", "Icons")
BGS = os.path.join(ROOT, "Assets", "Resources", "Backgrounds")


def bleed(img: Image.Image, iterations: int = 12) -> Image.Image:
    a = np.array(img.convert("RGBA")).astype(np.float32)
    rgb, alpha = a[..., :3], a[..., 3]
    known = alpha > 0
    rgb = np.where(known[..., None], rgb, 0)
    for _ in range(iterations):
        acc = np.zeros_like(rgb)
        cnt = np.zeros(alpha.shape, np.float32)
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, 1), (-1, 1), (1, -1)):
            sh_rgb = np.roll(np.roll(rgb, dy, 0), dx, 1)
            sh_k = np.roll(np.roll(known, dy, 0), dx, 1)
            acc += sh_rgb * sh_k[..., None]
            cnt += sh_k
        grow = (~known) & (cnt > 0)
        rgb[grow] = acc[grow] / cnt[grow][:, None]
        known = known | grow
    out = np.dstack([rgb, alpha]).clip(0, 255).astype(np.uint8)
    return Image.fromarray(out, "RGBA")


# 暗い色のアイコンは暗いパネルの上で輪郭が沈むので、明るい縁取りを1段だけ付ける
RIMMED = {"res_coal.png", "res_crude_oil.png", "res_chip.png"}
RIM_COLOR = (122, 140, 150)


def rim(img: Image.Image, px: int = 6) -> Image.Image:
    rgba = img.convert("RGBA")
    a = np.array(rgba)[..., 3] > 8
    grown = a.copy()
    for _ in range(px):
        g = grown.copy()
        for dy, dx in ((-1, 0), (1, 0), (0, -1), (0, 1)):
            g |= np.roll(np.roll(grown, dy, 0), dx, 1)
        grown = g
    base = np.zeros(a.shape + (4,), np.uint8)
    base[grown] = RIM_COLOR + (255,)
    under = Image.fromarray(base, "RGBA")
    under.alpha_composite(rgba)
    return under


def main():
    os.makedirs(ICONS, exist_ok=True)
    os.makedirs(BGS, exist_ok=True)
    n = 0
    for f in sorted(os.listdir(SRC)):
        if not f.endswith(".png"):
            continue
        img = Image.open(os.path.join(SRC, f))
        if f.startswith("bg_"):
            img.convert("RGB").save(os.path.join(BGS, f), optimize=True)
        else:
            assert img.size == (256, 256), (f, img.size)
            if f in RIMMED:
                img = rim(img)
            bleed(img).save(os.path.join(ICONS, f), optimize=True)
        n += 1
    print(f"wrote {n} files")


if __name__ == "__main__":
    main()

"""脱出演出 (Issue #85) 用の絵をタイトル画面の絵から作る。

出力 (Assets/Resources/Escape/):
  escape_rocket.png  タイトル右レイヤーから切り出したロケット本体 (透過)
  escape_patch.png   ロケットのあった所を埋める当て布 (背景＋右レイヤーを合成済み・不透明)。
                     タイトルの背景と右レイヤーの上に、切り出しと同じ位置で重ねる
  escape_booster.png 左のブースター (右は反転して使う)。ほかの部品と同じく 1920x1080 の座標でモックに合わせた
  escape_flame.png / escape_flame_small.png  本体とブースターの炎
  escape_puff.png    煙のひとかたまり (白)
  escape_orbit.png   軌道から見た惑星の弧 (半分の解像度)
使い方: python3 Tools/make_escape_art.py
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "Assets/Resources/Title/title_right.png")  # ドット絵 (1 ドット = 1px。4 倍に広げて使う)
OUT = os.path.join(ROOT, "Assets/Resources/Escape")

# ロケットの輪郭 (1920x1080 の座標)
BODY = [(1324, 316), (1334, 330), (1346, 356), (1356, 390), (1362, 424), (1364, 450),
        (1364, 690), (1408, 760), (1412, 806), (1364, 786), (1364, 800),
        (1350, 802), (1354, 822), (1294, 822), (1298, 802), (1284, 800),
        (1284, 786), (1236, 806), (1240, 760), (1284, 690),
        (1284, 450), (1286, 424), (1292, 390), (1302, 356), (1314, 330)]
CROP = (1212, 316, 1434, 826)  # 切り出し範囲


def mask(size, grow):
    m = Image.new("L", size, 0)
    ImageDraw.Draw(m).polygon(BODY, fill=255)
    if grow > 0:
        m = m.filter(ImageFilter.MaxFilter(grow * 2 + 1))
    return m


def fill_rows(arr, hole):
    """穴を行ごとに左右の端の色でつなぐ (輪や光の筋は横向きなので目立ちにくい)。"""
    h, w = hole.shape
    for y in range(h):
        xs = np.nonzero(hole[y])[0]
        if len(xs) == 0:
            continue
        x0, x1 = xs.min() - 1, xs.max() + 1
        a, b = arr[y, x0].astype(float), arr[y, min(x1, w - 1)].astype(float)
        # 右端が給電アームなど暗い不透明な色なら、左端の色だけで埋める (黒い帯にしない)
        if b[3] > 200 and b[:3].mean() < 70:
            b = a
        for x in range(x0 + 1, x1):
            t = (x - x0) / (x1 - x0)
            arr[y, x] = (a * (1 - t) + b * t).round()


def poly(size, origin, layers, scale=4):
    """モックの SVG の多角形 (1920x1080 の座標) を、origin を左上にした絵に描く (4倍で描いて縮めて縁をなめらかに)。"""
    w, h = size
    im = Image.new("RGBA", (w * scale, h * scale), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    for pts, fill, outline, width in layers:
        q = [((x - origin[0]) * scale, (y - origin[1]) * scale) for x, y in pts]
        d.polygon(q, fill=fill)
        if outline:
            d.line(q + [q[0]], fill=outline, width=width * scale, joint="curve")
    return im.resize((w, h), Image.LANCZOS)


INK = (11, 24, 32, 255)


def booster():
    """左のブースター (モック: x 1240-1264, y 560-808)。絵の左上は (1236, 556)。"""
    o = (1236, 556)
    im = poly((32, 256), o, [
        ([(1252, 560), (1264, 584), (1264, 790), (1240, 790), (1240, 584)], (216, 221, 216, 255), INK, 3),
        ([(1242, 660), (1262, 660), (1262, 672), (1242, 672)], (240, 122, 44, 255), None, 0),
        ([(1242, 600), (1248, 600), (1248, 780), (1242, 780)], (255, 244, 224, 128), None, 0),
        ([(1242, 790), (1262, 790), (1266, 808), (1238, 808)], (42, 58, 66, 255), INK, 2),
    ])
    return im


def flame_main():
    """本体の炎 (モック: x 1284-1364, y 822-1040)。上端の中央を根元にして伸ばす。"""
    o = (1284, 822)
    return poly((80, 218), o, [
        ([(1284, 822), (1364, 822), (1356, 880), (1340, 960), (1324, 1040), (1308, 960), (1292, 880)], (255, 138, 61, 230), None, 0),
        ([(1294, 822), (1354, 822), (1346, 872), (1334, 930), (1324, 990), (1314, 930), (1302, 872)], (255, 194, 116, 255), None, 0),
        ([(1304, 822), (1344, 822), (1338, 858), (1324, 910), (1310, 858)], (255, 244, 208, 255), None, 0),
    ])


def flame_booster():
    o = (1238, 808)
    return poly((28, 92), o, [
        ([(1238, 808), (1266, 808), (1260, 850), (1252, 900), (1244, 850)], (255, 179, 92, 255), None, 0),
        ([(1244, 808), (1260, 808), (1256, 836), (1252, 866), (1248, 836)], (255, 244, 208, 255), None, 0),
    ])


def puff():
    """煙のひとかたまり (白。色はゲーム側で付ける)。"""
    n = 128
    yy, xx = np.mgrid[0:n, 0:n]
    r = np.hypot(xx - n / 2 + 0.5, yy - n / 2 + 0.5) / (n / 2)
    a = np.clip((1 - r) * 6, 0, 1) * 255
    arr = np.zeros((n, n, 4), np.uint8)
    arr[..., :3] = 255
    arr[..., 3] = a.astype(np.uint8)
    return Image.fromarray(arr)


def orbit():
    """軌道から見た惑星の弧 (モック: 中心 (760, 2180)・半径 1500、大気の縁は 1560 まで)。
    1920x1080 の y 640 から下を半分の解像度で描く (ゲームでは 2 倍に広げる)。"""
    w, h, top = 960, 220, 640
    yy, xx = np.mgrid[0:h, 0:w].astype(float)
    X, Y = xx * 2 + 1, yy * 2 + top + 1
    cx, cy, R = 760.0, 2180.0, 1500.0
    d = np.hypot(X - cx, Y - cy)
    arr = np.zeros((h, w, 4), float)
    # 大気の光 (半径 0.94-1.0 の輪)
    rr = d / 1560.0
    glow = np.clip(1 - np.abs(rr - 0.97) / 0.03, 0, 1) * 0.55
    arr[..., 0], arr[..., 1], arr[..., 2], arr[..., 3] = 127, 240, 226, glow * 255
    # 惑星 (左上が明るい放射グラデーション)
    inside = d <= R
    gx, gy = cx - R + 0.35 * 2 * R, cy - R + 0.2 * 2 * R
    t = np.clip(np.hypot(X - gx, Y - gy) / (0.9 * 2 * R), 0, 1)
    c0, c1, c2 = np.array([46, 110, 106]), np.array([20, 58, 64]), np.array([6, 20, 24])
    col = np.where((t < 0.5)[..., None], c0 + (c1 - c0) * (t / 0.5)[..., None], c1 + (c2 - c1) * ((t - 0.5) / 0.5)[..., None])
    # 横縞 (うっすら)
    band = (np.sin(Y / 23.0 + np.sin(X / 160.0) * 1.5) > 0.6) * 0.05
    col = col + band[..., None] * (np.array([159, 232, 223]) - col)
    edge = np.clip((R - d) / 2.0, 0, 1)[..., None]
    rgb = arr[..., :3] * (1 - edge) + col * edge
    alpha = np.maximum(arr[..., 3], edge[..., 0] * 255)
    out = np.dstack([rgb, alpha]).clip(0, 255).astype(np.uint8)
    return Image.fromarray(out)


def dots(im, cell=4):
    """タイトルのドット絵 (1 ドット = 4px) に合わせて、なめらかな絵をドットにする。"""
    w, h = im.size
    small = im.resize((max(1, round(w / cell)), max(1, round(h / cell))), Image.BOX)
    a = np.array(small)
    a[..., 3] = np.where(a[..., 3] >= 128, 255, 0)  # 半透明の縁をなくす
    return Image.fromarray(a).resize((w, h), Image.NEAREST)


def big(path):
    """タイトルのドット絵を 1920x1080 (1 ドット = 4px) に広げて読む。"""
    im = Image.open(path).convert("RGBA")
    return im.resize((im.width * 4, im.height * 4), Image.NEAREST) if im.width < 1920 else im


def main():
    os.makedirs(OUT, exist_ok=True)
    src = big(SRC)
    arr = np.array(src)
    rocket = src.copy()
    rocket.putalpha(Image.fromarray(np.minimum(np.array(src.getchannel("A")), np.array(mask(src.size, 0)))))
    rocket.crop(CROP).save(os.path.join(OUT, "escape_rocket.png"), optimize=True)

    hole = np.array(mask(src.size, 3)) > 0
    hole[:, :CROP[0]] = False
    hole[:, CROP[2]:] = False
    pad = arr.copy()
    fill_rows(pad, hole)
    # 発射塔の左の柱 (x 1398-1430) は上の段 (170px 上) の模様で埋め直す
    for y in range(740, 812):
        for x in range(1398, 1432):
            if hole[y, x]:
                pad[y, x] = arr[y - 170, x]
    # 埋めた所だけ少しぼかして筋を目立たなくする
    # (ドット絵の版では埋めた所をぼかさない。行ごとの補間のまま)
    back = big(os.path.join(ROOT, "Assets/Resources/Title/title_back.png"))
    back.alpha_composite(Image.fromarray(pad))
    patch = np.array(back)
    patch[..., 3] = np.where(hole, 255, 0)
    Image.fromarray(patch).crop(CROP).save(os.path.join(OUT, "escape_patch.png"), optimize=True)
    dots(booster()).save(os.path.join(OUT, "escape_booster.png"), optimize=True)
    dots(flame_main()).save(os.path.join(OUT, "escape_flame.png"), optimize=True)
    dots(flame_booster()).save(os.path.join(OUT, "escape_flame_small.png"), optimize=True)
    puff().save(os.path.join(OUT, "escape_puff.png"), optimize=True)
    orbit().save(os.path.join(OUT, "escape_orbit.png"), optimize=True)
    print("rocket crop", CROP)


if __name__ == "__main__":
    main()

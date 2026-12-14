"""合成と購入のボーナスのモック (index.html) を作る。

template.html に、設備の絵 (Assets/Resources/Icons/facility_*.png を縮めたもの) と字体 (PixelMplus12。見本で使う字だけ) を埋め込む。
字体はタイトルの作り直し (PR #175) で Assets/Resources/Fonts に入る。まだ無いブランチでは --fonts で置き場所を渡す。
使い方: python3 Tools/design-mock-merge-bonus/build.py [--fonts フォルダ]
"""
import base64
import io
import json
import os
import sys

from fontTools import subset
from fontTools.ttLib import TTFont
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))


def font_b64(path, text):
    f = TTFont(path)
    sub = subset.Subsetter(subset.Options())
    sub.populate(text=text)
    sub.subset(f)
    buf = io.BytesIO()
    f.save(buf)
    return base64.b64encode(buf.getvalue()).decode()


def icon_b64(name):
    im = Image.open(os.path.join(ROOT, "Assets/Resources/Icons", name + ".png")).convert("RGBA").resize((220, 220), Image.LANCZOS)
    buf = io.BytesIO()
    im.save(buf, "PNG")
    return base64.b64encode(buf.getvalue()).decode()


def main():
    fonts = os.path.join(ROOT, "Assets/Resources/Fonts")
    if "--fonts" in sys.argv:
        fonts = sys.argv[sys.argv.index("--fonts") + 1]
    html = open(os.path.join(HERE, "template.html"), encoding="utf-8").read()
    chars = "".join(sorted(set(html))) + "0123456789,.%+−×→◆ "
    data = {"icons": {n: icon_b64(n) for n in (
        "facility_miner", "facility_smelter", "facility_processor", "facility_assembler", "facility_port")}}
    html = html.replace("/*FONT_REG*/", font_b64(os.path.join(fonts, "PixelMplus12-Regular.ttf"), chars))
    html = html.replace("/*FONT_BOLD*/", font_b64(os.path.join(fonts, "PixelMplus12-Bold.ttf"), chars))
    html = html.replace("/*DATA*/", json.dumps(data, separators=(",", ":")))
    with open(os.path.join(HERE, "index.html"), "w", encoding="utf-8") as f:
        f.write(html)
    print("index.html", len(html) // 1024, "KB")


if __name__ == "__main__":
    main()

"""動くタイトル画面の見本 (index.html) を作る。

ゲームと同じ絵 (Assets/Resources/Title/*.png)・動く部品 (title_fx.json)・字体 (PixelMplus12) を埋め込み、
GameUI.TitleArt.cs / GameUI.TitleTree.cs の動き (登場の演出・星や煙・ボタンの手ざわり) をブラウザで再現する。
字体は見本で使う字だけに絞って埋め込む。
使い方: python3 Tools/design-mock-title-pixel/build.py
"""
import base64
import io
import json
import os

from fontTools import subset
from fontTools.ttLib import TTFont

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
RES = os.path.join(ROOT, "Assets/Resources")


def b64(path):
    with open(path, "rb") as f:
        return base64.b64encode(f.read()).decode()


def font_subset(path, text):
    f = TTFont(path)
    opts = subset.Options()
    opts.layout_features = ["*"]
    sub = subset.Subsetter(opts)
    sub.populate(text=text)
    sub.subset(f)
    buf = io.BytesIO()
    f.save(buf)
    return base64.b64encode(buf.getvalue()).decode()


def main():
    with open(os.path.join(HERE, "template.html"), encoding="utf-8") as f:
        html = f.read()
    chars = "".join(sorted(set(html))) + "0123456789/%◆ "
    imgs = {n: b64(os.path.join(RES, "Title", n + ".png")) for n in (
        "title_back", "title_right", "title_front", "logo_mergeline",
        "btn_primary", "btn_steel", "btn_danger", "btn_small", "btn_tape")}
    data = {
        "img": imgs,
        "fx": json.load(open(os.path.join(RES, "Title/title_fx.json"), encoding="utf-8"))["items"],
        "letters": json.load(open(os.path.join(RES, "Title/logo_letters.json"), encoding="utf-8")),
    }
    html = html.replace("/*FONT_REG*/", font_subset(os.path.join(RES, "Fonts/PixelMplus12-Regular.ttf"), chars))
    html = html.replace("/*FONT_BOLD*/", font_subset(os.path.join(RES, "Fonts/PixelMplus12-Bold.ttf"), chars))
    html = html.replace("/*DATA*/", json.dumps(data, ensure_ascii=False, separators=(",", ":")))
    with open(os.path.join(HERE, "index.html"), "w", encoding="utf-8") as f:
        f.write(html)
    print("index.html", len(html) // 1024, "KB")


if __name__ == "__main__":
    main()

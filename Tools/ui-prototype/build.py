#!/usr/bin/env python3
"""
UI プロトタイプ (確認用) のビルド。

template.html の "__ASSETS__" を、Assets/Resources のアイコン (縮小 PNG) と惑星ごとの背景 (縮小 JPEG) を
base64 で埋め込んだ JSON に置き換えて、外部依存のない単一ファイル index.html を作る。
本体のアイコンを差し替えたら、これを再実行すれば index.html も追従する。

    python3 Tools/ui-prototype/build.py
"""
import base64
import io
import json
import pathlib

from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[1]
ICON_PX = 80          # マスのアイコンは基準解像度で最大 ~87px なので、それより少し小さくてよい
BG_SIZE = (1024, 512)  # 背景は全面に敷くだけなので粗くてよい (元 2048x1024)


def data_uri(img, fmt, **save_args):
    buf = io.BytesIO()
    img.save(buf, fmt, **save_args)
    mime = "image/png" if fmt == "PNG" else "image/jpeg"
    return f"data:{mime};base64," + base64.b64encode(buf.getvalue()).decode("ascii")


def main():
    assets = {}
    for path in sorted((ROOT / "Assets/Resources/Icons").glob("*.png")):
        img = Image.open(path).convert("RGBA").resize((ICON_PX, ICON_PX), Image.LANCZOS)
        assets[path.stem] = data_uri(img, "PNG", optimize=True)
    # 背景: bg_planet (惑星0・共通) と、あれば惑星ごとの bg_planet_{i} (IconLibrary.Background(i) と同じ名前)
    for path in sorted((ROOT / "Assets/Resources/Backgrounds").glob("bg_planet*.png")):
        bg = Image.open(path).convert("RGB").resize(BG_SIZE, Image.LANCZOS)
        assets[path.stem] = data_uri(bg, "JPEG", quality=78)

    template = (HERE / "template.html").read_text("utf-8")
    marker = '"__ASSETS__"'
    if template.count(marker) != 1:
        raise SystemExit("template.html must contain exactly one " + marker)
    out = template.replace(marker, json.dumps(assets, separators=(",", ":")))
    (HERE / "index.html").write_text(out, "utf-8", newline="\n")
    print(f"index.html: {len(out) // 1024} KiB, {len(assets)} assets")


if __name__ == "__main__":
    main()

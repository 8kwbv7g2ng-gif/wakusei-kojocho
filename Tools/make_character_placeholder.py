"""キャラクターの仮の絵を1体ぶん作る (Issue #330)。

読み込みを確かめるための絵で、見た目は決めていない。Design の絵が届いたら同じ名前で上書きする (このスクリプトも消してよい)。
出力: Assets/Resources/Characters/c01/character_01_{idle,blink,react}.png (128x128、1 ドット = 4px)
置き場と名前の決まり (案) は docs/character-art.md。
使い方: python3 Tools/make_character_placeholder.py
"""
import os
from PIL import Image, ImageDraw

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets/Resources/Characters/c01")
DOTS, SCALE = 32, 4
BODY = "#d5dcde"  # コロの体の色 (Tools/design-mock-characters/spec.md)
LINE, FACE, EYE = "#081624", "#0e2233", "#3fd0c9"

# 目の形 (左目の左上からのドット)。種類の違いが見れば分かればよい
EYES = {
    "idle": [(x, y) for x in range(3) for y in range(4)],
    "blink": [(x, 2) for x in range(3)],
    "react": [(0, 2), (1, 1), (2, 2)],
}


def draw(pose):
    im = Image.new("RGBA", (DOTS, DOTS), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.line((11, 3, 20, 3), fill=BODY)            # プロペラ
    d.line((15, 4, 15, 7), fill=BODY)
    d.rectangle((5, 8, 26, 27), fill=BODY, outline=LINE)
    d.rectangle((8, 12, 23, 21), fill=FACE)      # 顔プレート
    for left in (10, 19):
        for x, y in EYES[pose]:
            im.putpixel((left + x, 14 + y), tuple(bytes.fromhex(EYE[1:])) + (255,))
    return im.resize((DOTS * SCALE,) * 2, Image.NEAREST)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    for pose in EYES:
        draw(pose).save(os.path.join(OUT, f"character_01_{pose}.png"), optimize=True)

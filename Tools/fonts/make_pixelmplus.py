"""ゲームの字体 PixelMplus12 (Regular / Bold) を Resources/Fonts に置く。

元: https://github.com/itouhiro/PixelMplus (M+ FONT LICENSE。改変・再配布してよい。ライセンス文は PixelMplus-LICENSE.txt)。
ゲームの文字のうち PixelMplus12 に無い記号 4 つだけ、形の近い字へ割り当てを足す (字の形は変えない):
  — U+2014 → ― U+2015 / › U+203A → > / − U+2212 → － U+FF0D / 〜 U+301C → ～ U+FF5E
使い方: python3 Tools/fonts/make_pixelmplus.py <PixelMplus を clone したフォルダ>
"""
import os
import sys

from fontTools.ttLib import TTFont

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
OUT = os.path.join(ROOT, "Assets/Resources/Fonts")
ALIAS = {0x2014: 0x2015, 0x203A: 0x3E, 0x2212: 0xFF0D, 0x301C: 0xFF5E}


def main(src):
    for style in ("Regular", "Bold"):
        f = TTFont(os.path.join(src, f"PixelMplus12-{style}.ttf"))
        best = f.getBestCmap()
        for t in f["cmap"].tables:
            if not t.isUnicode():
                continue
            for new, old in ALIAS.items():
                if new not in t.cmap and old in best:
                    t.cmap[new] = best[old]
        f.save(os.path.join(OUT, f"PixelMplus12-{style}.ttf"))
    lic = [open(os.path.join(src, "misc/mplus_bitmap_fonts", n), encoding="utf-8", errors="replace").read()
           for n in ("LICENSE_E", "LICENSE_J")]
    with open(os.path.join(OUT, "PixelMplus-LICENSE.txt"), "w", encoding="utf-8") as o:
        o.write("PixelMplus12 (https://github.com/itouhiro/PixelMplus)\nCopyright (C) 2013 itouhiro\n"
                "Copyright (C) 2002-2013 M+ FONTS PROJECT\n\n" + "\n\n".join(lic))
    print("ok")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "/home/claude/itouhiro/pixelmplus")

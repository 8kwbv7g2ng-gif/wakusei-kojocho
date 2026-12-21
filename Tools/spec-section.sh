#!/usr/bin/env bash
# docs の大きな仕様書から、見出しに一致する1章だけを出す（全文を読まないため）。
# 使い方: Tools/spec-section.sh <ファイル> <見出しに含まれる語>
#   例: Tools/spec-section.sh docs/core2-slice.md 着陸プロトコル
# 一致した見出しから、次の同じ階層以上の見出しの手前までを出す。
f="$1"; key="$2"
[ -f "$f" ] && [ -n "$key" ] || { echo "使い方: $0 <ファイル> <語>" >&2; exit 1; }
awk -v key="$key" '
  /^#+ / {
    match($0, /^#+/); lvl = RLENGTH
    if (on && lvl <= start) on = 0
    if (!on && index($0, key)) { on = 1; start = lvl }
  }
  on { print }
' "$f"

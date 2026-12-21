#!/usr/bin/env python3
"""PreToolUse: CLAUDE.md の最重要ルールを機械的に守らせる。
- Core に using UnityEngine を書かせない（ルール1）
- シーン・プレハブをテキスト編集させない（ルール5）
- 凍結中の旧核（Core 直下の .cs）は確認を出す
"""
import json
import re
import sys

data = json.load(sys.stdin)
tool_input = data.get("tool_input", {})
path = (tool_input.get("file_path") or "").replace("\\", "/")
text = tool_input.get("content") or tool_input.get("new_string") or ""


def deny(reason):
    print(reason, file=sys.stderr)
    sys.exit(2)


if re.search(r"\.(unity|prefab)$", path):
    deny("シーン・プレハブはテキストで編集しない（CLAUDE.md ルール5）。UI はコードで組み立てる。")

if "/Assets/Scripts/Core/" in path and re.search(r"^\s*using\s+UnityEngine", text, re.M):
    deny("Assets/Scripts/Core/ に using UnityEngine は書けない（CLAUDE.md ルール1）。Unity 依存は Unity/ 側へ。")

# 旧核＝Core 直下の .cs（Line/・Bgm/ などの下は新核なので対象外）
if re.search(r"/Assets/Scripts/Core/[^/]+\.cs$", path):
    print(json.dumps({"hookSpecificOutput": {
        "hookEventName": "PreToolUse",
        "permissionDecision": "ask",
        "permissionDecisionReason": "Core 直下は凍結中の旧核。頼まれていない変更なら Core/Line/ に作る（CLAUDE.md）。",
    }}))

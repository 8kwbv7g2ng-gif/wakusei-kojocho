#!/usr/bin/env bash
# Stop: Core / Tests を触った回だけ、終了時に1回ビルドとテストを走らせる。
# 失敗したときだけ末尾を Claude に返す（成功時は何も出さずトークンを使わない）。
cd "$CLAUDE_PROJECT_DIR" || exit 0
input=$(cat)
# 続き実行中の再発火で無限ループしない
[ "$(echo "$input" | jq -r '.stop_hook_active // false')" = "true" ] && exit 0
command -v dotnet >/dev/null || exit 0
[ -n "$(git status --porcelain -- Assets/Scripts/Core Tests Core)" ] || exit 0
out=$(dotnet build Core/WakuseiKojocho.Core.csproj -v q --nologo 2>&1 && \
      dotnet test Tests/WakuseiKojocho.Core.Tests -v q --nologo 2>&1)
if [ $? -ne 0 ]; then
  echo "Core のビルド／テストが失敗:" >&2
  echo "$out" | grep -E "error|Failed|失敗|Assert|Expected|Actual" | head -30 >&2
  exit 2
fi

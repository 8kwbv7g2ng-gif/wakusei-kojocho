---
name: sync-parity
description: 試算スクリプト（line_sim.py / balance_sim.py）から照合データを作り直し、差分を報告する
disable-model-invocation: true
---

数値を変えたあとの照合データ作り直し（CLAUDE.md 最重要ルール3）。

1. 実行する
   ```bash
   python3 Tools/line_sim.py --parity > Tests/WakuseiKojocho.Core.Tests/Fixtures/line_parity_expected.json
   python3 Tools/parity_scenario.py > Tests/WakuseiKojocho.Core.Tests/Fixtures/parity_expected.json
   ```
2. `git diff --stat -- Tests/WakuseiKojocho.Core.Tests/Fixtures` だけを見る。JSON の中身は読まない（大きいので）。
3. 差分が出たら、C# と試算スクリプトのどちらが意図した変更かを確認し、ユーザーに「どの数値が変わったか」を一言で報告する。
4. `dotnet` があれば `dotnet test Tests/WakuseiKojocho.Core.Tests` も通す。無ければ「未確認」と明記する。

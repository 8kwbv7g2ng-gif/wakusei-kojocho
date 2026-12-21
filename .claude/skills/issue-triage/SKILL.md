---
name: issue-triage
description: open な Issue を読み、「決定待ち／Design 待ち／実装可／重複・古い」に分けた一覧を作る。Issue の整理や、次に何を進めるかの相談のときに使う
disable-model-invocation: true
---

読み取り専用。ラベル付け・コメント・クローズは、ユーザーに頼まれるまでしない。

1. 材料を集める（全文は読まない）
   ```bash
   gh api -X GET "repos/8kwbv7g2ng-gif/wakusei-kojocho/issues?state=open&per_page=100" \
     --jq '.[] | select(.pull_request|not) | {n:.number,t:.title,l:[.labels[].name],u:.updated_at,c:.comments}'
   ```
   100 件を超えるときは `&page=2` と続ける。
2. `docs/handoff-board.md` を読み、「Code → Design」欄で返事待ちの Issue 番号を拾う。
3. 次の4つに分ける。迷うものは「要確認」に置く。
   - **決定待ち**：仕様が `docs/shared-decisions.md` に無く、ユーザーの判断が要る
   - **Design 待ち**：モックや文言の納品待ち（連携ボードに載っている）
   - **実装可**：仕様とモックがそろっている。見積もりの大小も一言付ける
   - **重複・古い**：同じ内容の Issue、実装済み（PR で閉じ忘れ）の疑い
4. 出力は表1つ：`#番号 | 題名 | 分類 | 理由（1行）`。本文の引用は付けない。
5. 最後に「次にやるなら」を最大3つ、実装可の中から理由付きで出す。決めるのはユーザー。

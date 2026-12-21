---
name: start-issue
description: Issue 番号を受け取り、必要な所だけ読んでブランチを切り、作業計画を出す。Issue の作業を始めるときに使う
---

引数：Issue 番号。読み込みを最小にするのが目的。全文読みはしない。

1. Issue 本文を読む（これだけは全文）
   ```bash
   gh api repos/8kwbv7g2ng-gif/wakusei-kojocho/issues/<番号> --jq '.title, .body'
   ```
2. `docs/issue-order.md` を `Grep` して、その Issue の行（波・待つもの・注意）だけ見る。**待つものが未完了なら、ここで止めて報告する**（作業を始めない）
3. `docs/handoff-board.md` に、その Issue 番号の記述があれば読む（40行以内の短いファイル）
4. 仕様は章だけ読む
   ```bash
   Tools/spec-section.sh docs/core2-slice.md "<見出しの語>"
   Tools/spec-section.sh docs/shared-decisions.md "<見出しの語>"
   ```
5. Design の納品が要る Issue は、`Tools/design-mock-*/` の対象フォルダだけ読む（無ければ「仮」で作ると明記）
6. **対象の核を確かめる**：Issue に書かれた核（旧／新）を、`docs/core-map.md` と実際のファイルで照らす。食い違い（例：新核と書いてあるが旧核にしか無い）や、既に最小版があるかを、計画の報告に必ず書く。旧核を直す必要があるときは、直してよいかを聞く
7. ブランチを切る：`git switch -c claude/<内容を表す英語>`（`main` に直接コミットしない）
8. 報告は短く：①何を作るか ②触るファイル ③テスト・確認の方法 ④仕様のあいまいな点（あれば質問。勝手に決めない）。**決定事項を勝手に書き足さない**

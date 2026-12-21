---
name: design-request
description: Issue 番号を受け取り、Claude Design への依頼を docs/design-inbox.md の「依頼中」に書く。Design の成果物（モック）が要る Issue で使う
---

引数：Issue 番号。依頼は `docs/design-inbox.md`（Design が読むファイル）に書く。**ユーザーへのコピペは不要**。

1. Issue 本文を読む：`gh api repos/8kwbv7g2ng-gif/wakusei-kojocho/issues/<番号> --jq '.title, .body'`
2. 既にモックがあるかを確かめる（`Tools/design-mock-*` と Issue 本文・`docs/handoff-board.md`）。あれば、依頼ではなく実装の Issue（「【Codeへ】」）を作る流れにする
3. `docs/design-inbox.md` の「依頼中」に、次を1〜数行で書く（長い説明は Issue を指す）
   - `日付 Issue #番号：何の画面・演出か（1行）`
   - 決まっていること（Issue・`docs/shared-decisions.md` から）と、決まっていないこと
   - 守るルール：デザイン言語「航法コンソール」、色は UiSkin の意味どおり（オレンジ＝押すもの、ティール＝情報・選択中、ゴールド＝★・実績・レア、赤＝削除・警告のみ）、フォント PixelMplus12（12 の倍数、読む文字は 24 以上）、記号は JIS X 0208 のみ、16:9・21:9・PC 1280x800 で崩れない
   - 成果物の置き場所：`Tools/design-mock-<名前>/`（`index.html` と `spec.md`）、ブランチは `claude/design-<名前>`
   - Code は記憶を共有しないので、必要な背景は全部ここに書く
4. 既存ゲームの名前・キャラ・ロゴ・音に寄せる指示は書かない（オリジナルで作る）
5. 決定事項を勝手に書き足さない。決まっていない点は「未定」として Design の提案を求める
6. このファイルの変更は PR にする（`finish-issue`）。`docs/` のみの変更で、条件を満たせば `auto-merge` の対象

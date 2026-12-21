---
name: finish-issue
description: 作業の終わりに、点検（pr-check・テスト・UI ルール）と PR 本文づくりをまとめて行う。PR を出す直前に使う
disable-model-invocation: true
---

1. `/pr-check` の項目を差分に対して点検する（NG は直してから次へ）
2. Core を変えたなら
   ```bash
   dotnet build Core/WakuseiKojocho.Core.csproj && dotnet test Tests/WakuseiKojocho.Core.Tests
   ```
   通らなければ PR を出さない。`dotnet` が無いときは「未確認」と明記する
3. `Assets/Scripts/Unity` を変えたなら `ui-rules-reviewer` エージェントで差分を点検する
4. コミットメッセージは日本語1行＋Issue 番号（例：`Lv1の設備を空き枠から直接買えるように (#177)`）
5. push し、PR を作る。**PR を作ってよいのは、ユーザーが頼んだ作業の流れで `/finish-issue` を打たれたとき**
   - タイトルは日本語1行
   - 本文：変えたこと／確認したこと（テスト結果）／**Editor で確かめてほしいこと**（Unity 側を変えたときは必ず）／ユーザーへの質問（あれば）
   - リポジトリに PR テンプレートがあれば見出しをそろえる
6. PR の URL を報告する。マージはしない（`/merge-pr` はユーザーだけが打つ）

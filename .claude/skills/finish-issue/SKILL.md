---
name: finish-issue
description: 作業の終わりに、点検（pr-check・テスト・UI ルール）と PR 本文づくりをまとめて行う。PR を出す直前に使う
---

1. `/pr-check` の項目を差分に対して点検する（NG は直してから次へ）
2. Core を変えたなら
   ```bash
   dotnet build Core/WakuseiKojocho.Core.csproj && dotnet test Tests/WakuseiKojocho.Core.Tests
   ```
   通らなければ PR を出さない。`dotnet` が無いときは「未確認」と明記する
3. `Assets/Scripts/Unity` を変えたなら `ui-rules-reviewer` エージェントで差分を点検する
4. コミットメッセージは日本語1行＋Issue 番号（例：`Lv1の設備を空き枠から直接買えるように (#177)`）
5. push し、PR を作る。**PR を作ってよいのは、ユーザーが頼んだ作業の流れのとき**（ユーザー本人の依頼、またはユーザーの許可を受けた統括セッションの指示。許可が不明なら作らずに聞く）
   - タイトルは日本語1行
   - 本文：変えたこと／確認したこと（テスト結果）／**Editor で確かめてほしいこと**（Unity 側を変えたときは必ず）／ユーザーへの質問（あれば）
   - `.github/pull_request_template.md` の見出しにそろえて埋める。「聞きたいこと」は**提案式**：質問ごとに選択肢（A＝推奨・B…）、推奨の理由1行、返信が無いときの扱い（仮のまま進める／止める）を書き、一言で返せる形にする。決定事項（`docs/shared-decisions.md` に関わること）は、返信が無いまま進めない
6. PR を作ったら `subscribe_pr_activity` で見張るかをユーザーに聞く（見張ると、返信が来たら続きを自動で進められる）
7. PR の URL を報告する。マージはしない（`/merge-pr` はユーザーだけが打つ。このスキルは `merge-pr` を呼ばない）

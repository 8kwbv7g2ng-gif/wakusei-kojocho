---
name: setup-orchestra
description: 統括の定期実行（毎日1回）を、このアカウントに作る・直す・止める。アカウントごとの統括ID（A か B）を引数に取る。定期実行の設定をしたいときに使う
disable-model-invocation: true
---

引数：`<ID> [作る|止める|確認] [回数]`（ID は `A` か `B`。省略時の動作は「確認」。回数は 1日に何回か：`1` か `3`、省略時は `3`）。定期実行は**ユーザーが打ったときだけ**作る・止める。

**前提を読む**：`docs/operations.md`（2アカウントのルール）と `docs/autonomy-policy.md`（許可と上限）。後者が無い、または許可が取り消されているときは作らない。

## 確認（既定）
1. `list_triggers` で、このアカウントの定期実行を一覧する。名前が「統括」で始まるものを探す
2. 結果を1行で報告：ある（ID・時刻・有効か）／無い
3. もう片方のアカウントの定期実行は、ここからは見えない。**両方に置くなら、実行時刻を1時間以上ずらす**よう伝える

## 作る
1. 既に「統括」の定期実行があれば、作らずに報告する（重複させない）
2. 時刻（日本時間）：回数 `3` のとき、`A` は 10:13・14:13・18:13、`B` は 11:43・15:43・19:43。回数 `1` のとき、`A` は 10:13、`B` は 11:43（片方だけに置くのがおすすめ。両方に置くなら、この差を保つ）
3. `create_trigger` で作る
   - `name`：`統括（待ちの無い Issue を子セッションで進める）`
   - `cron_expression`：回数3 は A が `CRON_TZ=Asia/Tokyo 13 10,14,18 * * *`、B が `CRON_TZ=Asia/Tokyo 43 11,15,19 * * *`。回数1 は A が `CRON_TZ=Asia/Tokyo 13 10 * * *`、B が `CRON_TZ=Asia/Tokyo 43 11 * * *`
   - `create_new_session_on_fire`：true
   - `environment_id`：`wakusei-kojocho` の環境（.NET 8 入り。`list_environments` で探す）
   - `notifications`：`{"push": true}`（メールは送らない）、`connectors`：`[]`
   - `initiation`：`human_request`
   - `prompt`（そのまま。`<ID>` だけ置き換える）：
     ```
     orchestrate スキルを使って、リポジトリ 8kwbv7g2ng-gif/wakusei-kojocho の統括を1回行ってください。あなたの統括ID は <ID> です。

     最初に docs/autonomy-policy.md を読み、許可の範囲と上限（同時 3 本・1日 3 件・自動マージ 1日 3 件。2アカウントの合計）に従ってください。文書が無い、または許可が取り消されているときは、何も起こさず、その旨を報告して終わってください。

     やること：docs/issue-order.md から待ちの無い Code 担当の Issue を選び（ラベル `作業中`・`統括:<ID>` で取り合いを防ぐ）、子セッションに start-issue で進めさせる。子の PR のうち、autonomy-policy.md の条件をすべて満たす低リスクなものだけ auto-merge スキルで判定してマージする。それ以外（決定・Unity 画面・旧核・セーブ・名前変更・.claude/・CLAUDE.md・shared-decisions.md・権利）は、マージも決定もせず、ユーザー待ちとして報告する。

     最後に短く報告：起こした子（Issue・セッション）、自動マージした PR、ユーザー待ちの一覧（決定・Editor・マージ）、今日の件数と上限。
     ```
4. 作ったら、ID・時刻・次回の実行日時を報告する

## 間隔を変える
既に「統括」の定期実行があるときは、作り直さず `update_trigger` で `cron_expression` だけを上の表の値に変える。回数を増やしても、上限（同時 3 本・1日 3 件・自動マージ 3 件）は変わらない。上限を変えるのは `docs/autonomy-policy.md`（ユーザーが直す）。

## 止める
1. 該当の「統括」の定期実行を見つけ、`update_trigger` で `enabled: false` にする（消さない。履歴を残す）
2. 止めたことを1行で報告する。許可そのものを取り消すなら `docs/autonomy-policy.md` を直す（ユーザーが行う）

## やらないこと
- 時刻や上限を、許可なく変えない。上限を緩めない
- 別のアカウントの定期実行を、こちらから作ったり止めたりしない（見えないので、ユーザーに頼む）

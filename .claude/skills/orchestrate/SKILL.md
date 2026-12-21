---
name: orchestrate
description: docs/issue-order.md から、待ちの無い Code 担当の Issue を選び、子セッションを起こして進めさせる（統括）。上限は docs/autonomy-policy.md に従う。定期実行や、ユーザーが統括を頼んだときに使う
---

**最初に `docs/autonomy-policy.md` を読む。** 許可の範囲と上限（同時 3 本、1日 3 件、自動マージ 1日 3 件）は、そこが正。文書が無い・許可が取り消されているときは、何もせずに報告して終わる。

1. 状況を集める（全文は読まない）
   - `docs/issue-order.md`：待ちの無い項目、直列の注意
   - open な PR：`gh api "repos/8kwbv7g2ng-gif/wakusei-kojocho/pulls?state=open&per_page=100" --jq '.[]|"#\(.number) \(.head.ref) \(.title)"'`
   - 起動済みの子セッション：`list_sessions`（`children: true`）で同時の数を数える
2. **今日すでに始めた件数と、同時に動いている子の数が上限未満のときだけ**、次を選ぶ
   - Code 担当で、待つもの（前提の Issue・ユーザーの決定・Design の納品）がすべて済んでいる
   - 既に open な PR がある Issue は選ばない
   - 同じファイルを触る Issue は、同時に起こさない（`issue-order.md` の注意）
3. 子セッションを起こす（`create_session`）。プロンプトは「start-issue スキルを、引数 <番号> で使って、Issue #<番号> の作業を始めてください」で始め、次を入れる：担当は1つの Issue だけ／終わったら `finish-issue` で PR／PR を見張る／**自分ではマージしない**／質問は PR の「聞きたいこと」に提案式で／決定事項を勝手に決めない
4. Design の依頼が要る Issue は、`design-request` スキルで依頼を書く
5. 子の PR が出て条件を満たすものは、`auto-merge` スキルで判定する（満たさないものはユーザー待ちとして報告）
6. 決定待ち（#322・#332 など）は、ユーザーに聞く事項として報告に載せる。勝手に決めない
7. 報告は短く：起こした子（Issue・セッション）、自動マージした PR、ユーザー待ちの一覧（決定・Editor・マージ）、今日の件数と上限

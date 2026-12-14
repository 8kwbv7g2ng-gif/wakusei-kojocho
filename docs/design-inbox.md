# デザイン依頼ボックス（Design への指示置き場）

Claude Design への指示と、ユーザーからの決定はここに書く。Code と Design の連携は GitHub 経由で行う。

## 使い方

- 新しい依頼があるときは、マックスが下の「依頼中」に追記する（古いものは「済み」に移す）
- Design への貼り付けは、このファイルの URL だけでよい：`https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/design-inbox.md`
- Design はこのファイルを読んで作業し、成果物（モック・仕様書）は `Tools/design-mock-*/` に置く
- ユーザーの決定もここに書く。決まるまでは `docs/shared-decisions.md` には書かない
- Code はこのファイルと `docs/shared-decisions.md` を読んで実装する

## 依頼中

（なし）

## 済み

- 2026-12-14 脱出演出（Issue #182・第4弾）：タブ「工場と星」で表示、星図演出は案B（ズームアウト）、セリフは案3「工場長」、実装手順・タブ常時表示・残り時間表示・アニメーション7.2秒・スキップ可・音の方針はすべて Design のおすすめ通り。PR を作ること。成果物：`Tools/design-mock-escape-finish/`（ブランチ design-escape-finish）

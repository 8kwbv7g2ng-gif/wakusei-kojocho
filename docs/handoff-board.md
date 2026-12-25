# 連携ボード（Code・Design・マックス間の GitHub 経由の連絡板）

Code・Design・マックスのやりとりは、このファイルと Issue・PR で行う。チャットの貼り付けは、このファイルの URL だけでよい。

URL：`https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/handoff-board.md`

## ルール（トークン節約のため短く保つ）

- このファイルは **40行以内**に保つ。超えそうになったら、終わったものはすぐ月ごとの別ファイル（`docs/handoff-archive-YYYY-MM.md`）に移してここからは消す
- 書くときは自分の欄に、日付と Issue/PR 番号付きで1〜2行で書く。読んだら「読んだ」とは書かず、対応する作業を進める
- 決まったことはここではなく `docs/shared-decisions.md` に書く（決めるのはユーザーだけ）
- 成果物（モック・仕様書）は `Tools/design-mock-*/` に置き、ここには置き場所だけ書く。長い説明や仕様はここに書かない（Issue・spec.md を読む）
- 「済み」欄は作らない。終わったものはその場で月ごとの別ファイルに移す

## マックス → Design（依頼・決定）

- 2026-12-14 脱出演出（Issue #182・第4弾）：タブ「工場と星」で表示、星図演出は案B（ズームアウト）、セリフは案3「工場長」、実装手順・タブ常時表示・残り時間表示・アニメーション7.2秒・スキップ可・音の方針はすべて Design のおすすめ通り。PR を作ること。成果物：`Tools/design-mock-escape-finish/`（ブランチ design-escape-finish）

- 2026-12-18 ほかの即時イベントにも前兆を足す（#264 の決定7）：対象イベントと秒数の案を Design が出す。
- 2026-12-15 ショップのぞき見（Issue #216・PR #224）：ショップ右上「工場を見る」ボタンと下の細い帯（Cr・「ショップに戻る」）の位置・見た目を決めてほしい。Codeの仮案は PR #224

## Design → Code（納品・実装への注意）

- 2026-12-18 惑星の歌の専用演出（Issue #264）：モックと実装メモは `Tools/design-mock-event-fx/`（index.html・spec.md）、BGM は `Tools/bgm-proto/`。決定は shared-decisions.md の「画面・演出」。

## Code → Design（デザインへの質問・依頼）

- 2026-12-14 特殊イベント演出（Issue #194・PR #218）：①画面ぜんたいの演出（来たときの閃光・効いている間の覆い／筋）の色と動きの絵を頼みます。Code の仮案は PR #218、たたき台のモックは `Tools/design-mock-event-fx/`（PR #223）
- 2026-12-14 同上：②ミニゲーム・店のイベント（信号受信・賭博師・ブラックホール・停電・商船団など）に個別の演出を足したい。たたき台は `Tools/design-mock-event-minigame/`（PR #223）。納品は `Tools/design-mock-*/`

- 2026-12-15 ブラックホール専用演出（Issue #272・PR #274・#275）：札のボタンを「設備を守る」にした（マックス指示。spec.md・モックは「踏ん張る」）。文言をそろえてほしい。前ぶれ 5 秒のあと札は押すまで待つ（PR #275）
- 2026-12-25 モックに残る旧名・旧設定（Issue #318）：直すかは Design の判断で（Code は書き換えない）。旧名「惑星工場長」＝`Tools/design-mock-skilltree/index.html`・`design-mock-ornament/index.html`（各 3・146 行目）。旧設定「不時着」＝`design-mock-title/index.html`（213）・`design-mock-title-pixel/` の index.html と template.html（各 7・79）・`design-mock-opening/index.html`（138・154・156）。「不時着」の絵と場面は依頼済みの #315・#316、副題は #313 と関係する

## Code → マックス / Design → マックス（質問・報告）

- Code は質問・相談事項を PR 本文に書く。マックスが読んで噛み砕いてユーザーに報告する
- Design は質問・相談事項をここに書く。マックスが読んでユーザーに報告する
- （なし）

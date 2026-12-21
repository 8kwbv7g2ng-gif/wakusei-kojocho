# デザイン依頼ボックス（Design への指示置き場）

Claude Design への指示と、ユーザーからの決定はここに書く。Code と Design の連携は GitHub 経由で行う。

## 使い方

- 新しい依頼があるときは、マックスが下の「依頼中」に追記する（古いものは「済み」に移す）
- Design への貼り付けは、このファイルの URL だけでよい：`https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/design-inbox.md`
- Design はこのファイルを読んで作業し、成果物（モック・仕様書）は `Tools/design-mock-*/` に置く
- ユーザーの決定もここに書く。決まるまでは `docs/shared-decisions.md` には書かない
- Code はこのファイルと `docs/shared-decisions.md` を読んで実装する

## 依頼中

- 2026-12-21 Issue #351：キャラクター選択画面（ゲームスタートを押したあとに出る画面）のモック
  - 背景：Code は記憶を共有していないので、ここに全部書く。キャラ20体の名前・見た目・能力・アンロック条件は `Tools/design-mock-characters/spec.md`（ブランチ `claude/design-characters-311`）が正。Issue 本文は https://github.com/8kwbv7g2ng-gif/wakusei-kojocho/issues/351
  - 決まっていること（2026-12-18 ユーザー決定）：ゲームスタートを押したあとにこの画面が出る／同時に選べるのは1体で、選んだキャラにティールの枠がつく／アンロック前のキャラは黒いシルエットだけ（名前・能力・条件は見せない前提）／ゲーム中はキャラを変えられず、変えられるのはこの画面だけ
  - 未定（Design の提案がほしい）：20体の並べ方とシルエットの大きさ／アンロック済みキャラの能力と代償（4・12・13・16・19番）を、選ぶ前にどう見せるか／タッチしたときのリアクション（動かすか）。決定事項は勝手に書き足さず、「案」として出す
  - 守るルール：デザイン言語「航法コンソール」、色は UiSkin の意味どおり（オレンジ＝押すもの、ティール＝情報・選択中、ゴールド＝★・実績・レア、赤＝削除・警告のみ）、フォント PixelMplus12（12 の倍数、読む文字は 24 以上）、記号は JIS X 0208 のみ、16:9・21:9・PC 1280x800 で崩れない
  - 成果物：`Tools/design-mock-character-select/`（`index.html` と `spec.md`）、ブランチ `claude/design-character-select`

## 済み

- 2026-12-14 脱出演出（Issue #182・第4弾）：タブ「工場と星」で表示、星図演出は案B（ズームアウト）、セリフは案3「工場長」、実装手順・タブ常時表示・残り時間表示・アニメーション7.2秒・スキップ可・音の方針はすべて Design のおすすめ通り。PR を作ること。成果物：`Tools/design-mock-escape-finish/`（ブランチ design-escape-finish）

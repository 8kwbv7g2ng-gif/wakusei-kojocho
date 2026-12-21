# デザイン依頼ボックス（Design への指示置き場）

Claude Design への指示と、ユーザーからの決定はここに書く。Code と Design の連携は GitHub 経由で行う。

## 使い方

- 新しい依頼があるときは、マックスが下の「依頼中」に追記する（古いものは「済み」に移す）
- Design への貼り付けは、このファイルの URL だけでよい：`https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/design-inbox.md`
- Design はこのファイルを読んで作業し、成果物（モック・仕様書）は `Tools/design-mock-*/` に置く
- ユーザーの決定もここに書く。決まるまでは `docs/shared-decisions.md` には書かない
- Code はこのファイルと `docs/shared-decisions.md` を読んで実装する

## 依頼中

- 2026-12-21 Issue #238・#239・#240・#241：特殊イベント4つの演出の見直し（時空のゆがみ・オーロラ・地震・凍結）。1イベントずつモックを作る
  - 背景：Code は記憶を共有していないので、ここに書く。Issue は https://github.com/8kwbv7g2ng-gif/wakusei-kojocho/issues/238 ・239・240・241。今の実装は `LineGame.SpecialFx.cs`（PR #218）。日食（#234）・重力異常（#236）は納品・実装済みで、`Tools/design-mock-eclipse-fx/`・`Tools/design-mock-gravity/` が手本（前兆・BGM・最新の盤の画面）
  - 各イベントの今の実装（Issue より）：時空のゆがみ（プラス）＝来たとき中心から白い放射線24本・閃光も白、効いている間はなし／オーロラ（プラス）＝来たとき上からティール・緑・紫のリボン3本を0.25秒ずつずらして3.6秒で消える、効いている間はなし／地震（マイナス）＝来たとき1.6秒ゆれる（振れ6pxから減る）、効いている間は上の隅にひび・細かいほこり・0.7pxの小さな震え／凍結（マイナス）＝来たとき赤の入場、効いている間は淡い青の覆い0.16・縁に霜と四隅の氷のひび・0.35秒ごとに氷のきらめき
  - 頼むこと：①来たときと効いている間の見直し案（実機での見え方・まぶしさ・覆いの濃さ・ゆれの強さ・読みにくさの確認も）②**前兆**（来る前の予告。秒数は案を出す。共通の前兆の案は `Tools/design-mock-event-fx/spec.md`〔#235〕にある。これに合わせるか、イベントごとに変えるか提案する）③**題材に合ったBGM**（日食・重力異常と同じ作り方。時空のゆがみ・オーロラ・地震・凍結それぞれ）。「動きを減らす」「光の点滅」の設定での扱いも書く
  - 前提：モックの画面は**今の最新の盤の画面**に差し替える（古い部品は使わない。`Tools/design-mock-event-fx/` と `Tools/design-mock-gravity/` の画面が最新）。`Tools/design-mock-warp`・`design-mock-aurora`・`design-mock-quake`・`design-mock-freeze` は 2026-12-15 の古いモック
  - 未定（Design の案を求める）：前兆の秒数と見た目、BGM の曲調と長さ、共通演出（#235）とのそろえ方。#235 の見直し案の採否はユーザー未決定なので、共通部品は「今の実装」と「見直し案」のどちらでも成り立つように書く。決定事項は勝手に書き足さない（ほかの即時イベントへの前兆は、2026-12-18 のユーザー回答で「対象と秒数は Design が案を出す」。PR #357 で記録待ち）
  - 守るルール：デザイン言語「航法コンソール」、色は UiSkin の意味どおり（オレンジ＝押すもの、ティール＝情報・選択中、ゴールド＝★・実績・レア、赤＝削除・警告のみ）、フォント PixelMplus12（12 の倍数、読む文字は 24 以上）、記号は JIS X 0208 のみ、16:9・21:9・PC 1280x800 で崩れない。色の閃光はプラス＝ティール、マイナス＝SlowRed、時空のゆがみだけ白
  - 成果物：`Tools/design-mock-warp/`・`design-mock-aurora/`・`design-mock-quake/`・`design-mock-freeze/`（それぞれ `index.html` と `spec.md`。BGM を作るなら `Tools/bgm-proto/make_bgm_<名前>.py`）、ブランチは `claude/design-warp-fx`・`claude/design-aurora-fx`・`claude/design-quake-fx`・`claude/design-freeze-fx`
- 2026-12-21 Issue #351：キャラクター選択画面（ゲームスタートを押したあとに出る画面）のモック
  - 背景：Code は記憶を共有していないので、ここに全部書く。キャラ20体の名前・見た目・能力・アンロック条件は `Tools/design-mock-characters/spec.md`（ブランチ `claude/design-characters-311`）が正。Issue 本文は https://github.com/8kwbv7g2ng-gif/wakusei-kojocho/issues/351
  - 決まっていること（2026-12-18 ユーザー決定）：ゲームスタートを押したあとにこの画面が出る／同時に選べるのは1体で、選んだキャラにティールの枠がつく／アンロック前のキャラは黒いシルエットだけ（名前・能力・条件は見せない前提）／ゲーム中はキャラを変えられず、変えられるのはこの画面だけ
  - 未定（Design の提案がほしい）：20体の並べ方とシルエットの大きさ／アンロック済みキャラの能力と代償（4・12・13・16・19番）を、選ぶ前にどう見せるか／タッチしたときのリアクション（動かすか）。決定事項は勝手に書き足さず、「案」として出す
  - 守るルール：デザイン言語「航法コンソール」、色は UiSkin の意味どおり（オレンジ＝押すもの、ティール＝情報・選択中、ゴールド＝★・実績・レア、赤＝削除・警告のみ）、フォント PixelMplus12（12 の倍数、読む文字は 24 以上）、記号は JIS X 0208 のみ、16:9・21:9・PC 1280x800 で崩れない
  - 成果物：`Tools/design-mock-character-select/`（`index.html` と `spec.md`）、ブランチ `claude/design-character-select`

## 済み

- 2026-12-14 脱出演出（Issue #182・第4弾）：タブ「工場と星」で表示、星図演出は案B（ズームアウト）、セリフは案3「工場長」、実装手順・タブ常時表示・残り時間表示・アニメーション7.2秒・スキップ可・音の方針はすべて Design のおすすめ通り。PR を作ること。成果物：`Tools/design-mock-escape-finish/`（ブランチ design-escape-finish）

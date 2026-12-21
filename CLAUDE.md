# MERGELINE: Planet Factory（wakusei-kojocho）— Claude Code 向けルール

作業前にこのファイルを読むこと。

## 仕様の正

- 決まったこと全般：`docs/shared-decisions.md` が最優先。Issue 本文や README と食い違ったらこちらが正
- 新核の仕様：`docs/core2-slice.md`、企画全体：`docs/design.md`、フォルダ構成・ビルド・テスト：`README.md`、画面の見た目：`Tools/design-mock-*`（Claude Design 納品物）
- 決定が変わったら `docs/shared-decisions.md` を先に直す。決めるのはユーザー（マックス）のみ。Claude が勝手に決定として書き足さない
- 役割：実装＝Claude Code、UI デザイン＝Claude Design、仕様・Issue・PR レビュー＝ユーザー。Code と Design は記憶を共有していないので、共有したいことはリポジトリに書く

## 環境

- Unity 6000.0.23f1（Unity 6）。対象は WebGL（GitHub Pages）、iOS / Android、Steam
- `Assets/Scripts/Core/` は .NET SDK 8 でビルド・テストできる（netstandard2.1 / C# 9）。C# 10 以降の書き方（file-scoped namespace、global using など）は使わない
- Unity 側（`Assets/Scripts/Unity/`）の動作確認はユーザーが Unity Editor で行う。Claude からは確認できないので、変更したら「Editor で確かめてほしいこと」を PR に書く

## ゲーム開発プラグイン（優先で使う）

- Claude Code にはゲーム開発プラグイン集「HermeticOrmus/claude-code-game-development」を入れている（2026-12-17）。関係する作業では、該当するプラグインのエージェント・コマンド・スキルを優先で使うこと
- unity-development：Unity 6 のアーキテクチャ（MonoBehaviour / DOTS、URP / HDRP、Addressables、Input System、ScriptableObjects）
- input-systems：タッチ操作・入力バッファ・リバインド（長押し選択など）
- save-systems：セーブの版管理と移行
- ui-game-design：HUD・メニュー・インベントリ
- playtesting：テレメトリ・ファネル・A/B テスト（バランス見直し）
- audio-systems：動的 BGM・空間オーディオ
- procedural-generation：シード付きランダムと解ける配置の確認
- performance-optimization：描画・負荷の最適化
- libre-gamedev-hooks：秘密情報・署名キーに触る前と rm -rf・強制 push の前に確認を出す
- プラグインのマニュアルとこのファイル・`docs/shared-decisions.md` が食い違うときは、このファイルと `docs/shared-decisions.md` を優先すること。Unity 公式プラグインと重なる指示は公式を優先すること

## フォルダ構成

- `Assets/Scripts/Core/`：ゲームのルール。UnityEngine を使わない純粋な C#（`WakuseiKojocho.Core`）。`Line/`＝新核（マージ＋ボトルネック最適化）、`Bgm/`＝BGM の定義
- `Assets/Scripts/Unity/`：MonoBehaviour・画面・音（`WakuseiKojocho.UnitySide`）、`Assets/Resources/`：背景・アイコン・フォント・効果音など（`Resources.Load` で読む）、`Assets/Editor/`：ビルド用スクリプト（BuildWebGL.cs）
- `Core/`：Core ビルド用 csproj（`Assets/Scripts/Core/*.cs` をリンク参照するだけ）、`Tests/`：xUnit テスト、`Tools/`：数値の試算（balance_sim.py・line_sim.py）、UI プローブ、デザインのモック、`docs/`：仕様と決定事項
- **旧核**（Core 直下の `FactorySim`・`Board`・`TapSystem` など、グリッドとベルトの遊び）は凍結中。頼まれない限り直さない。新しい機能は `Core/Line/` と `Unity/LineGame.*.cs` に作る
- 新核は URL に `?core=2` を付けたときだけ動く。旧核のセーブ・実績・プロフィールには触らない

## 最重要ルール

1. **`Assets/Scripts/Core/` に `using UnityEngine` を書かない。** ルールや数値の計算は Core に置き、Unity 側は表示と入力だけにする
2. **Core を変えたら必ずビルドとテストを通す。** 新しいルールを足したらテストも `Tests/WakuseiKojocho.Core.Tests/` に足す
   ```bash
   dotnet build Core/WakuseiKojocho.Core.csproj
   dotnet test Tests/WakuseiKojocho.Core.Tests
   ```
3. **数値は試算スクリプトと C# を一緒に直す。** `Tools/line_sim.py`（新核）と `Tools/balance_sim.py`（旧核）は C# の鏡写し。数値を変えたら両方を直し、照合データを作り直してコミットする
   ```bash
   python3 Tools/line_sim.py --parity > Tests/WakuseiKojocho.Core.Tests/Fixtures/line_parity_expected.json
   python3 Tools/parity_scenario.py > Tests/WakuseiKojocho.Core.Tests/Fixtures/parity_expected.json
   ```
4. **セーブの形を変えるときは古いデータが読めるようにする。** 版の番号を上げ、移行の処理を足し、その版で何が変わったかをコメントに書く（例：旧核の `SaveFormat.CurrentVersion`）。版を上げるのは、ほかの変更とまとめて1回にする
5. **シーンやプレハブはテキストで編集しない。** UI はコードで組み立てる方式（`GameUI`・`LineGame` が実行時に作る）なので、画面の変更もコードで行う

## C# の書き方

- 詳細は skill `csharp-style`（.cs を書く前に読む）。要点：Allman スタイル、private は `_camelCase`、継承しないクラスは `sealed`、コメントは日本語で「なぜ」、調整値は定数か `*Defs` に置く

## 画面と文字

- 詳細は skill `ui-rules`（`Assets/Scripts/Unity/` の画面を触る前に読む）。要点：色は `UiSkin` のみ、フォントは PixelMplus12、文字サイズは 12 の倍数で `ConsoleSkin.PixelSize` を通す、記号は JIS X 0208 のみ、モック（`Tools/design-mock-*`）に合わせる

## 作業の進め方

- `main` に直接コミットせず、`claude/<内容>` のブランチを切って PR を出す
- コミットメッセージと PR のタイトルは日本語で、何が変わったかを1行で書く。関係する Issue があれば番号を付ける（例：`Lv1の設備を空き枠から直接買えるように (#177)`）
- 仕様があいまいなとき、`docs/shared-decisions.md` と食い違うときは、実装する前にユーザーに質問する。既存の設計と違うやり方にしたいときは、勝手に変えず提案する
- 大きな変更は小さく分け、それぞれでテストが通る状態にする

## 連携ボード（Code・Design・マックス間の連絡）

- やりとりは `docs/handoff-board.md` で行う。作業前に読むこと
- Design への質問・依頼は「Code → Design」欄に書く。マックスへの質問・相談事項は今まで通り PR 本文に書く
- Design からの納品・注意は「Design → Code」欄を見る。成果物は `Tools/design-mock-*/` に置かれる
- 決まったことはボードではなく `docs/shared-decisions.md` に書く（決めるのはユーザーだけ）

## 読み方のコツ（トークン節約）

- `docs/core2-slice.md`・`docs/design.md`・`docs/shared-decisions.md` は大きい。全文を読まず、`Grep` で見出しや語を探して該当の章だけ読む
- 60KB を超える .cs（`GameUI.cs`・`LineFrontier.cs` など）も同様に、`Grep` と範囲指定の `Read` を使う
- 照合データ（`Fixtures/*.json`）の中身は読まない。変化は `git diff --stat` で見る
- `Tools/design-mock-*` は画面ごとに65個ある。作る画面のモックだけを名前で指定して読む
- 自動化：`.claude/hooks/`（Core のルール違反を止める・終了時にテスト）、`/sync-parity`、`/pr-check`、`ui-rules-reviewer`、skill `csharp-style`・`ui-rules`

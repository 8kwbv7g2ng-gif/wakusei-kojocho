# MERGELINE: Planet Factory（惑星工場長 / wakusei-kojocho）— Claude Code 向けルール

このリポジトリで作業するときは、最初にこのファイルを読み、以下に従うこと。

## まず読むもの（仕様の正はどれか）

| 何を知りたいか | 読むファイル |
|---|---|
| 決まったこと全般（数値・仕様・役割分担） | `docs/shared-decisions.md` ← **これが最優先**。Issue 本文や README と食い違ったらこちらが正 |
| 新核（いま作っている遊び）の仕様 | `docs/core2-slice.md` |
| 企画の全体像 | `docs/design.md` |
| フォルダ構成・ビルド・テストの方法 | `README.md` |
| 画面の見た目 | `Tools/design-mock-*`（Claude Design の納品物） |

- 決定が変わったら `docs/shared-decisions.md` を先に直す。ただし決めるのはユーザー（マックス）。Claude が勝手に決定として書き足さない
- 役割：実装＝Claude Code、UI デザイン＝Claude Design、仕様・Issue・PR レビュー＝ユーザー。Code と Design は記憶を共有していないので、共有したいことはリポジトリに書く

## 開発環境

- Unity 6000.0.23f1（Unity 6）。対象は WebGL（GitHub Pages）、iOS / Android、Steam
- `Assets/Scripts/Core/` は .NET SDK 8 でビルド・テストできる（netstandard2.1 / C# 9 = Unity 6 と同じ言語バージョン）。C# 10 以降の書き方（file-scoped namespace、global using など）は使わない
- Unity 側（`Assets/Scripts/Unity/`）の動作確認はユーザーが Unity Editor で行う。Claude からは確認できないので、変更したら「Editor で確かめてほしいこと」を PR に書く

## フォルダ構成

```
Assets/
  Scripts/
    Core/          # ゲームのルール。UnityEngine を使わない純粋な C#（namespace WakuseiKojocho.Core）
      Line/        # 新核（マージ＋ボトルネック最適化）。namespace WakuseiKojocho.Core.Line
      Bgm/         # BGM の定義。namespace WakuseiKojocho.Core.Bgm
    Unity/         # MonoBehaviour・画面・音。namespace WakuseiKojocho.UnitySide
  Resources/       # 背景・アイコン・フォント・効果音など（コードから Resources.Load で読む）
  Editor/          # ビルド用スクリプト（BuildWebGL.cs）
Core/              # Core をビルドするための csproj（Assets/Scripts/Core/*.cs をリンク参照するだけ）
Tests/             # xUnit のテスト（WakuseiKojocho.Core.Tests）
Tools/             # 数値の試算（balance_sim.py・line_sim.py）、UI プローブ、デザインのモック
docs/              # 仕様と決定事項
```

- **旧核**（Core 直下の `FactorySim`・`Board`・`TapSystem` など、グリッドとベルトの遊び）は凍結中。頼まれない限り直さない。新しい機能は `Core/Line/` と `Unity/LineGame.*.cs` に作る
- 新核は URL に `?core=2` を付けたときだけ動く。旧核のセーブ・実績・プロフィールには触らない

## いちばん大事なルール

1. **`Assets/Scripts/Core/` に `using UnityEngine` を書かない。** ルールや数値の計算は Core に置き、Unity 側は表示と入力だけにする
2. **Core を変えたら必ずビルドとテストを通す。**
   ```bash
   dotnet build Core/WakuseiKojocho.Core.csproj
   dotnet test Tests/WakuseiKojocho.Core.Tests
   ```
   新しいルールを足したら、テストも `Tests/WakuseiKojocho.Core.Tests/` に足す
3. **数値は試算スクリプトと C# を一緒に直す。** `Tools/line_sim.py`（新核）と `Tools/balance_sim.py`（旧核）は C# の鏡写し。数値を変えたら両方を直し、照合データを作り直してコミットする
   ```bash
   python3 Tools/line_sim.py --parity > Tests/WakuseiKojocho.Core.Tests/Fixtures/line_parity_expected.json
   python3 Tools/parity_scenario.py > Tests/WakuseiKojocho.Core.Tests/Fixtures/parity_expected.json
   ```
4. **セーブの形を変えるときは古いデータが読めるようにする。** 版の番号を上げ、移行の処理を足し、その版で何が変わったかをコメントに書く（例：旧核の `SaveFormat.CurrentVersion`）。版を上げるのは、ほかの変更とまとめて1回にする
5. **シーンやプレハブはテキストで編集しない。** UI はコードで組み立てる方式（`GameUI`・`LineGame` が実行時に作る）なので、画面の変更もコードで行う

## C# の書き方（いまのコードに合わせる）

| 対象 | 書き方 | 例 |
|---|---|---|
| クラス・構造体・enum・public メンバー | PascalCase | `LineSim`、`FacilityCost()` |
| インスペクターに出すフィールド | `[SerializeField] private` + camelCase（`_` なし） | `[SerializeField] private bool useIcons = true;` |
| それ以外の private フィールド | `_camelCase` | `_fxLayer` |
| 定数・`static readonly` | PascalCase | `MaxStackSize`、`AccentTeal` |
| ローカル変数・引数 | camelCase | `itemCount` |

- 中かっこは改行して書く（Allman スタイル）。中身が1行の `if` / `foreach` は `{}` を省いてよい（既存コードと同じ）
- 継承しないクラスは `sealed`、状態を持たないものは `static class` にする
- 大きいクラスは `partial` でファイルを分ける（`GameUI.Title.cs`、`LineGame.Shop.cs` のように「クラス名.機能.cs」）
- `var` は使ってよい
- コメントと `/// <summary>` は日本語で書き、「何をしているか」より「なぜそうしたか」を書く。数値や色を変えたときは `(変更前 0.80)` のように前の値を残す
- 数値の調整値は定数か `*Defs` 系の定義（例：`LineDefs`・`ResourceCatalog`）にまとめ、処理の途中に直接書かない
- コルーチンや async は今は使っていない。時間の進行は `Update` から Core のシミュレーションを進める形に合わせる

## 画面と文字

- デザイン言語は「航法コンソール」。色は `UiSkin` のものを使い、新しい色を直接書かない（オレンジ＝押すもの・ゴール、ティール＝情報・選択中、ゴールド＝★・実績・レア、赤＝削除・警告だけ）
- 文字サイズは決められた6段階だけを使う。ボタンは主要／通常／小の3段階
- フォントは `Resources/Fonts/DotGothic16-Regular.ttf`（ドット絵寄りの見た目）
- UI の記号は JIS X 0208 にある文字だけを使う（`！ ≫ ↑ ★ ◆ ← → ＋` など）。`⚠ ⚡ ✨ ⬆` のような絵文字系は豆腐になるので使わない
- 画面の作りは Claude Design のモック（`Tools/design-mock-*`）に合わせる。モックが無い画面は「仮」と書いて作り、勝手に本番の見た目を決めない
- スマホの縦横比（16:9・21:9）と PC（1280x800）で崩れないこと。CI の UI プローブ（`Tools/ui-probe`）が確かめる

## 作業の進め方

- `main` に直接コミットせず、`claude/<内容>` のブランチを切って PR を出す
- コミットメッセージと PR のタイトルは日本語で、何が変わったかを1行で書く。関係する Issue があれば番号を付ける（例：`Lv1の設備を空き枠から直接買えるように (#177)`）
- 仕様があいまいなとき、`docs/shared-decisions.md` と食い違うときは、実装する前にユーザーに質問する
- 既存の設計と違うやり方にしたいときは、勝手に変えず提案する
- 大きな変更は小さく分け、それぞれでテストが通る状態にする

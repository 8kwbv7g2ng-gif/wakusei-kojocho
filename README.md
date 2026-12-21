# MERGELINE: Planet Factory (wakusei-kojocho)

プラネットフロンティアーズの一員として惑星に計画的に着陸し、生産ラインを回して船を打ち上げ、次の惑星へ向かうゲーム（新核＝マージ＋ボトルネック最適化。現行方針は `docs/shared-decisions.md`）。
携帯アプリ（iOS/Android）と Steam 向けに Unity で開発する。

## 企画

- 企画書：`docs/design.md`
- テスト版の配布：`docs/tester-guide.md`（テスターに渡す遊び方・セーブの注意・報告してほしいこと・配布前のチェック）
- テーマ：惑星まるごと工場（SF開拓）。タップ→ライン化で自動化→放置、と遊び方が成長する段階制
- 転生サイクル：最初の脱出まで2〜3日
- 資源は具体名40種（原料9＋素材9＋部品16＋製品6）、採掘場（中央にポート、鉱石を解放するたびに広がる）と工程ごとのステージに設備を置く

## 開発環境

- Unity 6000.0.23f1（Unity 6）
- このリポジトリには最小構成だけが入っている。初回は Unity Hub から開けば、不足する ProjectSettings 等は Unity が自動生成する

## 構成

- `Assets/Scripts/Core/` — UnityEngine に依存しない純粋な C# ロジック（数値・シミュレーション）
  - `ResourceCatalog.cs` — 資源40種とレシピの定義
  - `GameState.cs` — ゲーム状態
  - `FactorySim.cs` — 工場の生産シミュレーション、出荷とポートの強化、開拓率、脱出（転生）
  - `Board.cs` — 盤面 (採掘場とステージ)、鉱石の解放、設備の設置
  - `TapSystem.cs` — ピッケル (段・振る速さ・長押し)・クリティカル・星のかけら、オフライン進行、数値フォーマット
  - `Achievements.cs` / `Profile.cs` — 実績16件の定義と判定、全スロット共通のプロフィール（生涯統計の差分集計）
- `Assets/Scripts/Unity/` — Unity 側の入口（MonoBehaviour）。画面と演出はここから足す
  - 起動 → タイトル画面（`GameUI.Title.cs`）→ セーブスロット（3つ。`SaveSystem.cs`）→ 本編。実績のプロフィールは `ProfileStore.cs`（`profile.json`）
  - 音（BGM・効果音）は `GameAudio.cs` でコードから合成する（音声ファイルは無い）。鳴らす場面と音量の設定は `GameUI.Sound.cs`

## Core のビルド・テスト（Unity Editor 不要）

`Assets/Scripts/Core/` は UnityEngine に依存しないので、.NET SDK 8 だけでビルド・テストできる。GitHub Actions（`.github/workflows/core-tests.yml`）が push / PR ごとに同じことを実行する。

```bash
dotnet build Core/WakuseiKojocho.Core.csproj          # netstandard2.1 / C# 9（Unity 6 と同じ言語バージョン）
dotnet test Tests/WakuseiKojocho.Core.Tests          # xUnit
```

- `Core/WakuseiKojocho.Core.csproj` は `Assets/Scripts/Core/*.cs` をリンク参照する（ファイルの複製はしない）。Unity のビルドには関与しない
- パリティテスト：`Tools/parity_scenario.py` が `Tools/balance_sim.py` の生産・出荷を回して `Tests/WakuseiKojocho.Core.Tests/Fixtures/parity_expected.json` を作り、C# の `FactorySim.Tick` と比べる。`balance_sim.py` の数値を変えたら `python3 Tools/parity_scenario.py > Tests/WakuseiKojocho.Core.Tests/Fixtures/parity_expected.json` で作り直す（CI はテスト前に自動で作り直す）

## 進め方

- 実装は Muse が直接コードを書き、PR を出す（2026-12-07 決定の方式B）
- ビルド確認は Unity Editor で行う
- オープニングムービー（旧設定の墜落シーン。作り直し予定）は Unity 版の要件に含む。映像ファイルは別途制作し、VideoPlayer で再生する想定

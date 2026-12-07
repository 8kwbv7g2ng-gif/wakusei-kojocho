# 惑星工場長 (wakusei-kojocho)

惑星に不時着したパイロットが、帰る船を作るために工場を築くインクリメンタルゲーム。
携帯アプリ（iOS/Android）と Steam 向けに Unity で開発する。

## 企画

- 企画書：`docs/design.md`
- テーマ：惑星まるごと工場（SF開拓）。タップ→ライン化で自動化→放置、と遊び方が成長する段階制
- 転生サイクル：最初の脱出まで2〜3日
- 資源は具体名40種（原料9＋素材9＋部品16＋製品6）、工場はマス（グリッド）に設備を置いてラインを繋ぐ

## 開発環境

- Unity 6000.0.23f1（Unity 6）
- このリポジトリには最小構成だけが入っている。初回は Unity Hub から開けば、不足する ProjectSettings 等は Unity が自動生成する

## 構成

- `Assets/Scripts/Core/` — UnityEngine に依存しない純粋な C# ロジック（数値・シミュレーション）
  - `ResourceCatalog.cs` — 資源40種とレシピの定義
  - `GameState.cs` — ゲーム状態
  - `FactorySim.cs` — グリッド工場の生産シミュレーション、出荷、開拓率、脱出（転生）
  - `TapSystem.cs` — タップ強化・クリティカル・コンボ・星のかけら、オフライン進行、数値フォーマット
- `Assets/Scripts/Unity/` — Unity 側の入口（MonoBehaviour）。画面と演出はここから足す

## 進め方

- 実装は Muse が直接コードを書き、PR を出す（2026-12-07 決定の方式B）
- ビルド確認は Unity Editor で行う
- オープニングムービー（墜落シーン）は Unity 版の要件に含む。映像ファイルは別途制作し、VideoPlayer で再生する想定

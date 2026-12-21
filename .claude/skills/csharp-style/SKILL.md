---
name: csharp-style
description: このプロジェクトの C# の書き方（命名・Allman・sealed/partial・日本語コメント・定数の置き場）。.cs ファイルを新規作成・編集するときに読む
---

CLAUDE.md から移した規約。内容は変えていない。

- クラス・構造体・enum・public メンバー、定数・`static readonly`：PascalCase（`LineSim`、`FacilityCost()`、`MaxStackSize`、`AccentTeal`）
- インスペクターに出すフィールド：`[SerializeField] private` + camelCase（`_` なし）。例：`[SerializeField] private bool useIcons = true;`
- それ以外の private フィールド：`_camelCase`（`_fxLayer`）。ローカル変数・引数：camelCase（`itemCount`）
- 中かっこは改行して書く（Allman スタイル）。中身が1行の `if` / `foreach` は `{}` を省いてよい
- 継承しないクラスは `sealed`、状態を持たないものは `static class` にする。大きいクラスは `partial` でファイルを分ける（`GameUI.Title.cs`、`LineGame.Shop.cs` のように「クラス名.機能.cs」）。`var` は使ってよい
- コメントと `/// <summary>` は日本語で書き、「何をしているか」より「なぜそうしたか」を書く。数値や色を変えたときは `(変更前 0.80)` のように前の値を残す
- 数値の調整値は定数か `*Defs` 系の定義（例：`LineDefs`・`ResourceCatalog`）にまとめ、処理の途中に直接書かない
- コルーチンや async は今は使っていない。時間の進行は `Update` から Core のシミュレーションを進める形に合わせる


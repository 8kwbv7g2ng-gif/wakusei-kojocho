# 旧核と新核の見分け方（作業メモ）

CLAUDE.md の「旧核は凍結、新機能は新核に作る」を、ファイル単位で見分けやすくしたもの。**決定事項ではなく目安**。判断は 2026-12-21 時点のファイル名と参照関係（grep）から作った。迷ったら、触る前にユーザーへ質問する。

## 見分け方（先にここを見る）

| | 旧核（凍結） | 新核（開発中） |
|---|---|---|
| 遊ぶ URL | `?core=2` なし | `?core=2` 付き |
| 中身 | グリッドとベルト、転生、資源40種 | マージ＋ボトルネック最適化、パズル配置 |
| Core | `Assets/Scripts/Core/` 直下の `.cs`（`FactorySim`・`Board`・`TapSystem` など） | `Assets/Scripts/Core/Line/`（`Line*.cs`） |
| Unity 側 | `Assets/Scripts/Unity/GameUI.*.cs` | `Assets/Scripts/Unity/LineGame.*.cs`・`LineEntry.cs` |
| テスト | `Tests/…/` の `Line` で始まらないもの | `Tests/…/Line*Tests.cs` |
| 試算 | `Tools/balance_sim.py`（`parity_scenario.py`） | `Tools/line_sim.py` |
| セーブ | `SaveFormat`・`SaveData` ほか | `LineSave.cs`（スロット `core2_slot1〜3`） |

## 両方が使うもの（共用）

次は旧核と新核の両方から使われるので、変えるときは両方の画面で確かめる。

- **タイトル画面**：`GameUI.Title.cs`・`GameUI.TitleArt.cs`・`GameUI.TitleSettings.cs`・`GameUI.TitleTree.cs`（`?core=2` で新核のスロットを見る分岐あり）
- **起動**：`GameBootstrap.cs`
- **見た目・部品**：`UiSkin`・`ConsoleSkin`・`UiIcons`・`IconLibrary`・`GameAudio`
- **BGM**：`Assets/Scripts/Core/Bgm/`
- **ゲーム名**：`GameBrand.cs`（旧核の `GameUI` が使っている。新核のヘッダーにはロゴが無い）

## 旧核の名前だが、新核からも参照があるもの（要確認）

`Assets/Scripts/Core/` 直下で、新核の `Line*` からも名前が出てくるもの：`Board`・`Achievements`・`FrontierTree`・`Tutorial`・`FactorySim`・`ResourceCatalog`・`SaveData`・`UpgradeTree`。
**名前が出るだけ**（コメントや同じ語）の可能性もあり、本当に依存しているかは未確認。触る前に `Grep` で参照を確かめる。

## Issue を読むときの注意

- 「新核の〜」と書いてあっても、実際は旧核にしか無いことがある（例：#314 は「新核のヘッダー」と書かれていたが、ロゴは旧核のヘッダーにしか無かった）。**Issue 本文の核の指定をうのみにせず、ファイルで確かめる**
- 「新規作成」と書いてあっても、先に最小版が入っていることがある（例：#323 の `LineCharacters`）
- 食い違いがあれば、PR の「聞きたいこと」に書く（旧核は凍結なので、直してよいかをユーザーに確認する）

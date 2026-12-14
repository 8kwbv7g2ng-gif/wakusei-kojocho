# MERGELINE: Planet Factory — 開発ルール

Claude はこのリポジトリでコードを書くとき、以下のルールに従うこと。
（「TODO」と書いた箇所は自分のプロジェクトに合わせて書き換える）

## プロジェクト概要

- ジャンル：工場・マージ系の2Dゲーム
- 世界観：惑星に不時着した主人公が工場を立ち上げる
- 見た目：ドット絵。フォントは PixelMplus12（12ドット相当）
- エンジン：Unity 6（TODO: 正確なバージョン 例 6000.0.xx）
- レンダーパイプライン：URP 2D（TODO: 違う場合は修正）

## フォルダ構成

```
Assets/
  _Project/            # 自作のものはすべてここに置く
    Scripts/
      Core/            # ゲーム全体の管理、セーブ、イベント
      Factory/         # 工場・ライン・マージのロジック
      UI/
      Utils/
    Prefabs/
    Scenes/
    Art/
      Sprites/
      Fonts/
    Audio/
    Data/              # ScriptableObject のアセット
  Plugins/             # 外部アセット（直接編集しない）
```

- 新しいファイルは上の構成に合わせて置く。迷ったら置き場所を質問する
- `Plugins/` とパッケージ内のファイルは編集しない

## C# コーディング規約

### 命名

| 対象 | 書き方 | 例 |
|---|---|---|
| クラス・構造体・enum | PascalCase | `ConveyorBelt` |
| public メソッド・プロパティ | PascalCase | `MergeItems()` |
| private フィールド | _camelCase | `_speed` |
| ローカル変数・引数 | camelCase | `itemCount` |
| 定数 | PascalCase | `MaxStackSize` |
| インターフェース | I + PascalCase | `IMergeable` |
| bool | is / has / can で始める | `isRunning` |

- 1ファイルに1クラス。ファイル名とクラス名を一致させる
- 名前空間は `Mergeline.<フォルダ名>`（例：`Mergeline.Factory`）

### フィールドとインスペクター

- インスペクターに出す値は `[SerializeField] private` を使い、public フィールドにしない
- 外から読む必要があるときは読み取り専用プロパティを付ける
  ```csharp
  [SerializeField] private float _speed = 1f;
  public float Speed => _speed;
  ```
- 意味がわかりにくい値には `[Tooltip]` を付ける

### 書き方

- 中かっこは改行して書く（Allman スタイル）。if が1行でも `{}` を省略しない
- `var` は右辺で型が明らかなときだけ使う
- マジックナンバーを使わず、定数か ScriptableObject にする
- コメントは日本語でよい。「何をしているか」より「なぜそうしているか」を書く

### Unity 固有

- `Update()` の中で `GetComponent`、`Find`、`new` による割り当てをしない。`Awake()` でキャッシュする
- `GameObject.Find` / `FindObjectOfType` は使わない。参照はインスペクターか初期化時に渡す
- アイテムやレシピなどのデータは ScriptableObject で定義し、コードに直接書かない
- 頻繁に生成・破棄するもの（アイテム、エフェクト）はオブジェクトプールを使う
- コルーチンより async/await（Awaitable）を優先する（TODO: 方針が違えば修正）
- シングルトンは本当に必要なもの（GameManager など）だけにする

## ドット絵の設定

- スプライトの Import 設定：Filter Mode = Point、Compression = None
- Pixels Per Unit はすべて同じ値にそろえる（TODO: 例 16）
- カメラには Pixel Perfect Camera を使う
- 移動や座標の計算でピクセルがにじまないよう、表示位置はピクセル単位に丸める

## 作業の進め方

- 変更前に、影響するファイルと方針を短く説明してから書く
- 既存の書き方と違う設計にしたいときは、勝手に変えず提案する
- シーン（.unity）やプレハブ（.prefab）のファイルは直接テキスト編集しない。必要な操作は手順として書く
- 大きな変更は小さく分けてコミットできる単位にする
- コミットメッセージは日本語で、先頭に種類を付ける（例：`feat: ベルトコンベアの速度調整を追加`、`fix:`、`refactor:`）

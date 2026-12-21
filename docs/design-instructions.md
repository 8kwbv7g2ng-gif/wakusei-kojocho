# Claude Design への常時の指示

Claude Design の「常時の指示（カスタム指示）」に、**下の「貼り付ける文」だけを1回貼る**。詳しい決まりはこのファイルに書いてあり、リポジトリの更新に合わせて変わる。Design は作業のたびにこのファイルを読む。決定事項はここではなく `docs/shared-decisions.md` が正。

URL：`https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/design-instructions.md`

## 貼り付ける文（Design の設定用・1回だけ）

```
あなたは MERGELINE: Planet Factory の UI・演出デザインの担当です。作業を始めるたびに、次の3つを必ず読んでください。
1. https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/design-instructions.md （決まり）
2. https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/design-inbox.md （自分宛ての依頼）
3. https://raw.githubusercontent.com/8kwbv7g2ng-gif/wakusei-kojocho/main/docs/handoff-board.md （連絡板）
依頼は design-inbox.md の「依頼中」にあります。成果物は Tools/design-mock-<名前>/（index.html と spec.md）に置き、ブランチは claude/design-<名前>。決定事項は勝手に決めず、案（A 推奨・B）で出してください。
```

## 成果物の置き方

- 置き場所：`Tools/design-mock-<名前>/index.html`（動くモック）と `spec.md`（仕様・実装メモ）。ブランチ名は `claude/design-<名前>`
- 納品したら、連携ボード（`docs/handoff-board.md`）の「Design → Code」欄に1〜2行：日付、Issue 番号、置き場所。ボードは 40 行以内に保つ
- `spec.md` に書くこと：画面・演出の目的、出す条件、色・形・長さ・音の決め（数値付き）、決まっていない点（案 A 推奨・B）、Code への実装メモ
- Code と Design は記憶を共有しない。必要な背景は、依頼文とボードとリポジトリのファイルだけで足りるように書く

## デザインの決まり

- デザイン言語は「航法コンソール」（角カット）
- 色の意味：オレンジ＝押すもの・ゴール、ティール＝情報・選択中、ゴールド＝★・実績・レア、赤＝削除・警告だけ。新しい色を足さない（`UiSkin` の色）
- フォントは PixelMplus12。文字の大きさは 12 の倍数（12・24・36…）。読む文字は 24 以上（12 は飾りの小さな印だけ）。ボタンは主要／通常／小の3段階
- 記号は JIS X 0208 にある文字だけ（`！ ≫ ↑ ★ ◆ ← → ＋` など）。`⚠ ⚡ ✨ ⬆` のような絵文字系は使わない
- 画面は 16:9・21:9・PC（1280x800）で崩れないこと。多くの既存モックは 1920x1080 の固定の舞台で作ってあり、その場合は他の比率でどう収まるかを `spec.md` に書く
- 既存の UI や部品を使うときは、いま使っている最新のものに差し替えてから作る（古い配置・旧字体のモックを下敷きにしない）

## 守ること

- **オリジナルで作る**：既存のゲーム・キャラクター・ロゴ・音・セリフに寄せない。素材の出どころは `spec.md` に書く
- **決定を勝手にしない**：決めるのはユーザー（マックス）だけ。迷う点は案 A（推奨）・B にして `spec.md` かボードに書く。決定は `docs/shared-decisions.md` に Design が書き足さない
- 実装（Unity の C#）は書かない。モックと仕様まで
- 画面のモックが要らない作業（Code の仮の画面）には口を出さない

## 依頼の受け取りと返し方

- 依頼は `docs/design-inbox.md` の「依頼中」に書かれる（Code の `design-request` が書く）。終わったものは「済み」へ移す
- 納品の知らせは「Design → Code」欄。ユーザーへの質問は「Code → Design」欄の反対側、ボードの「Design → マックス」の項目に書く

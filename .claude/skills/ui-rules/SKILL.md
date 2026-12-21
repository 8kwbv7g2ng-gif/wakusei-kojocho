---
name: ui-rules
description: 画面と文字のルール（航法コンソールの色・PixelMplus12・12の倍数の文字サイズ・JIS X 0208 の記号・モック準拠・画面比）。Assets/Scripts/Unity の画面コード（GameUI・LineGame など）を作る・直すときに読む
---

CLAUDE.md から移した規約。内容は変えていない。

- デザイン言語は「航法コンソール」。色は `UiSkin` のものを使い、新しい色を直接書かない（オレンジ＝押すもの・ゴール、ティール＝情報・選択中、ゴールド＝★・実績・レア、赤＝削除・警告だけ）
- フォントは PixelMplus12（`Resources/Fonts/PixelMplus12-Regular.ttf`・`-Bold.ttf`。DotGothic16 は使わない）。文字の大きさは 12 の倍数（12・24・36…）にそろえ、`ConsoleSkin.PixelSize` を通す。読む文字は 24 以上（18 未満の指定は `ConsoleSkin.Readable` で引き上げる。12 は飾りの小さな印だけ）。ボタンは主要／通常／小の3段階
- UI の記号は JIS X 0208 にある文字だけを使う（`！ ≫ ↑ ★ ◆ ← → ＋` など）。`⚠ ⚡ ✨ ⬆` のような絵文字系は豆腐になるので使わない
- 画面の作りは Claude Design のモック（`Tools/design-mock-*`）に合わせる。モックが無い画面は「仮」と書いて作り、勝手に本番の見た目を決めない
- スマホの縦横比（16:9・21:9）と PC（1280x800）で崩れないこと。CI の UI プローブ（`Tools/ui-probe`）が確かめる


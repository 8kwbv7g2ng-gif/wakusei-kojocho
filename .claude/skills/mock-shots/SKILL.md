---
name: mock-shots
description: Design のモック（Tools/design-mock-*/index.html）を 16:9・21:9・PC の3サイズで撮り、はみ出しとコンソールエラーを報告する。モックの納品確認や、実装との見比べをするときに使う
disable-model-invocation: true
---

引数：モック名（`opening`、`design-mock-opening` のどちらでもよい）。

1. 撮る（Playwright は入っているので再インストールしない）
   ```bash
   node .claude/skills/mock-shots/shots.js <モック名>
   ```
2. 出力された PNG を `Read` で見る（既定の出力先は `/tmp/mock-shots/<モック名>/`）。
3. 多くのモックは 1920x1080 固定の舞台で、他のサイズでは切れて当然。「16x9（基準）が意図どおりか」を主に見て、21:9・PC は「レイアウトが伸縮するモックか」を見分ける材料にする。音の再生ボタン付きのモックは、ボタンが映る前の状態になる。
4. 報告は短く：3サイズそれぞれで「崩れ・はみ出し・文字の欠け」があるか、コンソールエラーがあるか。
5. 見た目の良し悪しや直し方は書かない。デザインは Design の担当なので、気づいた違和感は「Code → Design」欄の案として出すだけにする。
6. 実装と見比べるときは、同じモックに対応する実機の画面（`Tools/screen-real`）の撮影結果と並べる。

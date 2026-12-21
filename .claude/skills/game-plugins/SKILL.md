---
name: game-plugins
description: 入れているゲーム開発プラグイン（unity-development・input-systems・save-systems・ui-game-design・playtesting・audio-systems・procedural-generation・performance-optimization・libre-gamedev-hooks）の使い分け。Unity の設計、入力、セーブ、UI、バランス、音、最適化の作業を始めるときに読む
---

CLAUDE.md から移した内容。文言は変えていない。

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


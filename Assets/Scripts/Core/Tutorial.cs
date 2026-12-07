using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    public enum TutorialStep
    {
        Welcome,       // 導入 (墜落ストーリー)
        TapVein,       // 鉱脈をタップして鉄鉱石を集める
        PlaceMiner,    // 採掘機を買って鉱脈に置く
        ConnectLine,   // ベルトで出荷ポートまで繋ぐ
        FirstSmelt,    // 精錬炉で鉄を作る
        UpgradeIntro,  // アップグレードの説明 (タップ強化を買う)
        Done,          // 通常プレイへ
        EscapeReady    // 転生ができるようになったら表示 (Done の後でも割り込む)
    }

    /// <summary>
    /// チュートリアルの進行管理 (純粋ロジック)。
    /// 各ステップは GameState の実績で完了判定するので、UI 側は
    /// 「現在のステップの文面を表示し、Advance を呼ぶ」だけでよい。
    /// 転生の説明は開拓率100%に到達した瞬間に一度だけ割り込む。
    /// </summary>
    public static class TutorialDirector
    {
        public static readonly IReadOnlyDictionary<TutorialStep, string> Lines =
            new Dictionary<TutorialStep, string>
            {
                { TutorialStep.Welcome,
                  "不時着した惑星から脱出するには、帰る船をここで作るしかない。まずは工場の基礎を覚えよう。" },
                { TutorialStep.TapVein,
                  "光っている鉱脈をタップすると資源が採れる。鉄鉱石を10個集めてみよう。" },
                { TutorialStep.PlaceMiner,
                  "手作業はここまで。設備パレットから採掘機を買って、鉱脈の上に置くと自動で掘ってくれる。" },
                { TutorialStep.ConnectLine,
                  "設備はベルトで出荷ポートまで繋がないと流れない。採掘機からポートまでベルトを引いてみよう。" },
                { TutorialStep.FirstSmelt,
                  "精錬炉を置いてレシピを「鉄」にすると、鉄鉱石が鉄に変わる。素材ができると部品が作れるようになる。" },
                { TutorialStep.UpgradeIntro,
                  "右上の「アップグレード」から強化ができる。まずはタップ強化を買って、1タップの採掘量を増やそう。" },
                { TutorialStep.Done,
                  "基礎は以上。ラインを伸ばして製品を出荷し、開拓率を100%にして船を完成させよう。" },
                { TutorialStep.EscapeReady,
                  "船が完成した！「脱出」すると開拓データを持って次の惑星へ行ける。開拓データは恒久アップグレードに使うと、最初から強く始められる。脱出しても損はしないよ。" },
            };

        /// <summary>現在のステップが完了しているか。</summary>
        public static bool IsStepComplete(GameState s)
        {
            switch (s.TutorialStep)
            {
                case TutorialStep.Welcome:
                    return s.TutorialAcknowledged;
                case TutorialStep.TapVein:
                    return (s.ManualCounts.TryGetValue(ResourceId.IronOre, out var mined) && mined >= 10)
                        || s.TotalTaps >= 10;
                case TutorialStep.PlaceMiner:
                    foreach (var kv in s.Facilities) if (kv.Value.Kind == FacilityKind.Miner) return true;
                    return false;
                case TutorialStep.ConnectLine:
                    var connected = FactorySim.ConnectedCells(s);
                    foreach (var kv in s.Facilities)
                        if (kv.Value.Kind == FacilityKind.Miner && connected.Contains(kv.Key)) return true;
                    return false;
                case TutorialStep.FirstSmelt:
                    return s.Get(ResourceId.Iron) > 0;
                case TutorialStep.UpgradeIntro:
                    return s.TapPowerLevel > 0;
                default:
                    return false;
            }
        }

        /// <summary>完了していたら次のステップへ。戻り値は進んだかどうか。</summary>
        public static bool AdvanceIfComplete(GameState s)
        {
            if (s.TutorialStep == TutorialStep.Done || s.TutorialStep == TutorialStep.EscapeReady) return false;
            if (!IsStepComplete(s)) return false;
            s.TutorialStep = s.TutorialStep switch
            {
                TutorialStep.Welcome => TutorialStep.TapVein,
                TutorialStep.TapVein => TutorialStep.PlaceMiner,
                TutorialStep.PlaceMiner => TutorialStep.ConnectLine,
                TutorialStep.ConnectLine => TutorialStep.FirstSmelt,
                TutorialStep.FirstSmelt => TutorialStep.UpgradeIntro,
                TutorialStep.UpgradeIntro => TutorialStep.Done,
                _ => s.TutorialStep
            };
            return true;
        }

        /// <summary>
        /// 転生が可能になったら一度だけ説明を割り込ませる。
        /// Unity 側は毎フレーム呼んで、true が返ったら EscapeReady の文面を表示する。
        /// </summary>
        public static bool TryTriggerEscapeTutorial(GameState s)
        {
            if (s.EscapeExplained) return false;
            if (!FactorySim.CanEscape(s)) return false;
            s.EscapeExplained = true;
            return true;
        }
    }
}

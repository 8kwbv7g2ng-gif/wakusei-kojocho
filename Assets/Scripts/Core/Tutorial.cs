using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    public enum TutorialStep
    {
        Welcome,       // 導入 (墜落ストーリー)
        TapVein,       // 鉱脈をタップして鉄鉱石を集める
        UpgradeIntro,  // 資源を売ってタップ強化を買う
        PlaceMiner,    // 採掘機を買って鉱脈に置く
        ConnectLine,   // ベルトで出荷ポートまで繋ぐ
        FirstSmelt,    // 精錬炉で鉄を作る
        Done,          // 通常プレイへ
        EscapeReady,   // 転生ができるようになったら表示 (Done の後でも割り込む)
        MaintainIntro  // 整備の説明 (FirstSmelt の次。enum 末尾に追加して旧セーブの値をずらさない)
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
                  "光っている鉱脈をタップすると資源が採れる。鉄鉱石を30個集めてみよう。たまにクリティカルで大きく跳ねるよ。" },
                { TutorialStep.UpgradeIntro,
                  "資源は左のパネルから売ってクレジットにできる。鉄鉱石を売ったら、「アップグレード」からタップ強化を買ってみよう。1タップで採れる量が増える。" },
                { TutorialStep.PlaceMiner,
                  "この鉱脈は機械に任せよう。採掘機を買って鉱脈の上に置くと、自動で掘ってくれる。他の鉱脈は引き続き君の手で掘れるよ。" },
                { TutorialStep.ConnectLine,
                  "設備は出荷ポートまで繋がっているラインだけが流れる。隣り合っていれば繋がるし、離れた設備はベルトで繋ごう。さらに、材料を作る設備とくっつけると生産+25%のボーナスが付くよ。" },
                { TutorialStep.FirstSmelt,
                  "精錬炉を置いてポートまで繋ぎ、レシピを「鉄」にすると鉄鉱石が鉄に変わる。素材ができると部品が作れるようになる。" },
                { TutorialStep.MaintainIntro,
                  "最後に大事なこと。設備をタップすると「整備」が満タンになって、出かける前のひと手間で留守中も効率75%で動き続ける。整備した設備は材料を優先して取るから、工場全体を整えるのがおすすめだよ。" },
                { TutorialStep.Done,
                  "基礎は以上。ラインを伸ばして製品を出荷し、開拓率を100%にして船を完成させよう。" },
                { TutorialStep.EscapeReady,
                  "船が完成した！「脱出」すると開拓データを持って次の惑星へ行ける。工場とクレジットはリセットされるけど、開拓データの恒久アップグレードは残るから、次は最初から強く始められる。得られる開拓データは脱出ボタンに表示されているよ。" },
            };

        /// <summary>現在のステップが完了しているか。</summary>
        public static bool IsStepComplete(GameState s)
        {
            switch (s.TutorialStep)
            {
                case TutorialStep.Welcome:
                    return s.TutorialAcknowledged;
                case TutorialStep.TapVein:
                    // 文面どおり「鉄鉱石を30個」手掘りしたかで判定する
                    return s.ManualCounts.TryGetValue(ResourceId.IronOre, out var mined) && mined >= 30;
                case TutorialStep.UpgradeIntro:
                    return s.TapPowerLevel > 0;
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
                case TutorialStep.MaintainIntro:
                    foreach (var kv in s.Facilities) if (kv.Value.MaintainedSecondsLeft > 0) return true;
                    return false;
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
                TutorialStep.TapVein => TutorialStep.UpgradeIntro,
                TutorialStep.UpgradeIntro => TutorialStep.PlaceMiner,
                TutorialStep.PlaceMiner => TutorialStep.ConnectLine,
                TutorialStep.ConnectLine => TutorialStep.FirstSmelt,
                TutorialStep.FirstSmelt => TutorialStep.MaintainIntro,
                TutorialStep.MaintainIntro => TutorialStep.Done,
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

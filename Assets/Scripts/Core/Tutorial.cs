using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    public enum TutorialStep
    {
        Welcome,       // 導入 (墜落ストーリー)
        TapVein,       // 鉱脈を選んでピッケルで掘る (フェーズ2: 選択モード + ピッケルのボタン)
        UpgradeIntro,  // 資源を売ってピッケル強化を買う
        PlaceMiner,    // 採掘機を買って鉱脈に置く
        ConnectLine,   // (フェーズ2で廃止: ベルトで出荷ポートまで繋ぐ。版8のセーブはここから UnlockOre へ移す)
        FirstSmelt,    // 精錬ステージに切り替えて精錬炉で鉄を作る
        Done,          // 通常プレイへ
        EscapeReady,   // 転生ができるようになったら表示 (Done の後でも割り込む)
        MaintainIntro, // 整備の説明 (FirstSmelt の次。enum 末尾に追加して旧セーブの値をずらさない)
        UnlockOre      // 鉱石の解放 (フェーズ2。PlaceMiner の次。末尾に追加)
    }

    /// <summary>
    /// チュートリアルで強調する「次に操作すべき対象」。UI がボタン・マスに読み替えて、光る枠で示す (UI 修正 第2弾)。
    /// 値は表示にだけ使う (セーブには残さない) ので、並びを変えてもよい。
    /// </summary>
    public enum TutorialTarget
    {
        AckButton,          // 吹き出しの「わかった」
        SellButton,         // 資源リストの鉄鉱石の「全部」(代金が足りないうちは、先に売る場所を示す)
        UpgradeButton,      // 右カラムの「アップグレード」(アップグレード画面を開いていれば済み)
        PickaxeUpgradeRow,  // アップグレード画面の「ピッケル」の購入ボタン
        UnlockOreRow,       // アップグレード画面の「鉱石の解放」の購入ボタン
        PaletteMiner,       // 下のパレットの「採掘機」(選んで建設モードなら済み)
        PaletteSmelter,     // 下のパレットの「精錬炉」(同上)
        StageTabSmelting,   // 上のステージのタブ「精錬」(精錬のステージを見ていれば済み)
        TutorialVein,       // 光らせる鉄鉱石の鉱脈のマス (鉱脈を選んでいれば済み: TapVein の間だけ)
        EmptyCell,          // いまのステージの空きマス (左上から最初の1つ)
        PickaxeButton,      // 見える窓の右下のピッケルのボタン
        AnyFacility,        // いまのステージで整備していない設備のマス (最初の1つ)
        EscapeButton,       // 右カラムの「脱出する」
        StockCell,          // いまのステージで収取場所に物が貯まっている設備のマス (精錬炉を置いた後の「受け取る」。第3弾)
    }

    /// <summary>
    /// チュートリアルの進行管理 (純粋ロジック)。
    /// 各ステップは GameState の実績で完了判定するので、UI 側は
    /// 「現在のステップの文面を表示し、Advance を呼ぶ」だけでよい。
    /// 転生の説明は船の完成度が100%に届いた瞬間に一度だけ割り込む。
    /// フェーズ2の流れ: 導入 → 鉱脈を選んでピッケルで掘る → 売ってピッケル強化 → 採掘機 → 鉱石の解放 (フィールドが広がる)
    /// → 精錬ステージに切り替えて精錬炉 → 整備 → 基礎は以上。
    /// </summary>
    public static class TutorialDirector
    {
        /// <summary>「鉱脈を掘る」のステップで数える手掘りの回数 (鉄鉱石の鉱脈。ピッケル1振りで1回)。</summary>
        public const int TapVeinTaps = 30;
        // 文面に出す価格 (価格の式から作る。式を変えたら文面も追従する)。各ステップの間は所有数 0 なので初めの1基の価格
        private static readonly double UpgradeIntroCost = TapSystem.TapPowerCost(0);
        private static readonly double PlaceMinerCost = FactorySim.FacilityCost(FacilityKind.Miner, ResourceId.IronOre, 0);
        private static readonly double FirstSmeltCost = FactorySim.FacilityCost(FacilityKind.Smelter, ResourceId.Iron, 0);
        private static readonly double FirstUnlockCost = OreUnlock.Costs[0];

        public static readonly IReadOnlyDictionary<TutorialStep, string> Lines =
            new Dictionary<TutorialStep, string>
            {
                { TutorialStep.Welcome,
                  "不時着した惑星から脱出するには、帰る船をここで作るしかない。まずは工場の基礎を覚えよう。" },
                { TutorialStep.TapVein,
                  $"光っている鉄鉱石の鉱脈をタップして選び、右下のピッケルのボタンで掘ろう。押しっぱなしでも掘り続けられる。まずは{TapVeinTaps}回。たまにクリティカルで大きく跳ねるよ (フィールドはドラッグで動かせて、ピンチやホイールで拡大できる)。" },
                { TutorialStep.UpgradeIntro,
                  $"資源は左のパネルの「全部」「x10」(10個) で売るとクレジットになる。{UpgradeIntroCost:0} Cr 貯まったら「アップグレード」のツリーで、光っているピッケルのノードを押して買おう。1回で掘れる量と振る速さが上がる。" },
                { TutorialStep.PlaceMiner,
                  $"鉱脈は機械に任せよう。下の「採掘機」({PlaceMinerCost:0} Cr) を選んで、鉱脈のマスをタップすると置ける。置いた採掘機が自動で掘ってくれる (採掘機の鉱脈もピッケルで掘れる)。" },
                { TutorialStep.ConnectLine,
                  "掘った資源は中央のポートに集まり、どの工程からも使える。" },
                { TutorialStep.UnlockOre,
                  $"最初に掘れるのは鉄鉱石だけ。「アップグレード」のツリーの「銅鉱石の解放」(グリッド拡張路線・{FirstUnlockCost:0} Cr) で銅鉱石を解放すると、フィールドが外側に広がって新しい鉱脈が出る。" },
                { TutorialStep.FirstSmelt,
                  $"次は精錬。上のタブで「精錬」のステージに切り替えて、精錬炉 ({FirstSmeltCost:0} Cr) を空きマスに置くと、鉄鉱石を「鉄」に変える (最初から鉄のレシピ)。できた鉄はマスの「収取場所」に貯まるので、精錬炉のマスをタップして受け取ろう。満杯になると止まるから、ときどき受け取ってね。" },
                { TutorialStep.MaintainIntro,
                  "最後に大事なこと。設備をタップすると「整備」が満タンになって、出かける前のひと手間で留守中も効率75%で動き続ける。整備した設備は材料を優先して取るから、工場全体を整えるのがおすすめだよ。" },
                { TutorialStep.Done,
                  $"基礎は以上。次は「加工機」で鉄から部品 (鉄板) を作ろう。部品を{FactorySim.AssemblerUnlockParts:0}個作ると組立機が解放されて、船の部品が作れる。船の完成度を100%にすれば脱出だ。次にやることは右の「目標」に出るよ。" },
                { TutorialStep.EscapeReady,
                  "船が完成した！「脱出」すると開拓データを持って次の惑星へ行ける。工場とクレジットはリセットされるけど、開拓データの恒久アップグレードは残るから、次は最初から強く始められる。得られる開拓データは脱出ボタンに表示されているよ。" },
            };

        /// <summary>
        /// ステップごとの「次に操作すべき対象」を、操作する順に並べたもの (UI はまだ済んでいない最初の1つを光らせる。
        /// 済んだかどうかは画面の状態で UI が決める: 例えばアップグレード画面を開いていれば UpgradeButton は済み)。
        /// ステップの文面 (Lines) と同じ流れにすること。強調する物を変えるときはここだけを直す。
        /// </summary>
        public static readonly IReadOnlyDictionary<TutorialStep, TutorialTarget[]> Focus =
            new Dictionary<TutorialStep, TutorialTarget[]>
            {
                { TutorialStep.Welcome, new[] { TutorialTarget.AckButton } },
                { TutorialStep.TapVein, new[] { TutorialTarget.TutorialVein, TutorialTarget.PickaxeButton } },
                { TutorialStep.UpgradeIntro, new[] { TutorialTarget.UpgradeButton, TutorialTarget.PickaxeUpgradeRow } },
                { TutorialStep.PlaceMiner, new[] { TutorialTarget.PaletteMiner, TutorialTarget.TutorialVein } },
                { TutorialStep.UnlockOre, new[] { TutorialTarget.UpgradeButton, TutorialTarget.UnlockOreRow } },
                { TutorialStep.FirstSmelt, new[] { TutorialTarget.StageTabSmelting, TutorialTarget.PaletteSmelter, TutorialTarget.EmptyCell } },
                { TutorialStep.MaintainIntro, new[] { TutorialTarget.AnyFacility } },
                { TutorialStep.EscapeReady, new[] { TutorialTarget.EscapeButton, TutorialTarget.AckButton } },
            };

        private static readonly TutorialTarget[] SellFirst = { TutorialTarget.SellButton };
        private static readonly TutorialTarget[] Nothing = new TutorialTarget[0];
        private static readonly TutorialTarget[] CollectStock = { TutorialTarget.StageTabSmelting, TutorialTarget.StockCell };

        /// <summary>
        /// いま強調する対象 (操作する順)。買い物のステップで代金が足りないうちは、先に売る場所 (資源の「全部」) を示す。
        /// 精錬炉を置いた後は、精錬のステージと、鉄が貯まった精錬炉のマス (受け取る) を示す (第3弾)。<paramref name="step"/> は表示中のステップ
        /// (脱出の説明の割り込み中は EscapeReady。セーブ上のステップとは別)。
        /// </summary>
        public static IReadOnlyList<TutorialTarget> Targets(GameState s, TutorialStep step)
        {
            if (step == TutorialStep.FirstSmelt && HasFacility(s, FacilityKind.Smelter)) return CollectStock;
            double cost = step switch
            {
                TutorialStep.UpgradeIntro => UpgradeIntroCost,
                TutorialStep.PlaceMiner => PlaceMinerCost,
                TutorialStep.UnlockOre => s.OresUnlocked >= 2 ? 0 : FirstUnlockCost,
                TutorialStep.FirstSmelt => FirstSmeltCost,
                _ => 0
            };
            if (cost > 0 && s.Credits < cost) return SellFirst;
            return Focus.TryGetValue(step, out var list) ? list : Nothing;
        }

        /// <summary>現在のステップが完了しているか。</summary>
        public static bool IsStepComplete(GameState s)
        {
            switch (s.TutorialStep)
            {
                case TutorialStep.Welcome:
                    return s.TutorialAcknowledged;
                case TutorialStep.TapVein:
                    // 鉄鉱石の鉱脈を30回手掘りしたか (個数ではなく回数。クリティカルやマルチタップで個数は先に30を超える)
                    return TapVeinCount(s) >= TapVeinTaps;
                case TutorialStep.UpgradeIntro:
                    return s.TapPowerLevel > 0;
                case TutorialStep.PlaceMiner:
                    foreach (var kv in s.Facilities) if (kv.Value.Kind == FacilityKind.Miner) return true;
                    return false;
                case TutorialStep.ConnectLine:
                    return true; // 廃止したステップ (古いセーブがここにいたら、すぐ次へ)
                case TutorialStep.UnlockOre:
                    return s.OresUnlocked >= 2;
                case TutorialStep.FirstSmelt:
                    return s.Get(ResourceId.Iron) > 0;
                case TutorialStep.MaintainIntro:
                    foreach (var kv in s.Facilities) if (kv.Value.MaintainedSecondsLeft > 0) return true;
                    return false;
                default:
                    return false;
            }
        }

        private static long TapVeinCount(GameState s)
            => s.ManualCounts.TryGetValue(ResourceId.IronOre, out var mined) ? mined : 0;

        private static bool HasFacility(GameState s, FacilityKind kind)
        {
            foreach (var kv in s.Facilities) if (kv.Value.Kind == kind) return true;
            return false;
        }

        /// <summary>
        /// いまのステップの進み具合 (吹き出しの文面の後ろに付ける。例: 「(12/30回)」「(いま 12/30 Cr)」)。数えるものが無ければ空。
        /// 第9弾レビュー: 「30個集めて」が実は手掘りの回数で、個数が30を超えても進まず止まって見えた。
        /// 買い物のステップは所持金が足りているかが分からず、何をすれば進むのかが見えなかった。
        /// </summary>
        public static string ProgressText(GameState s)
        {
            switch (s.TutorialStep)
            {
                case TutorialStep.TapVein:
                    return $"({Math.Min(TapVeinCount(s), TapVeinTaps)}/{TapVeinTaps}回)";
                case TutorialStep.UpgradeIntro:
                    return CreditGoal(s, UpgradeIntroCost);
                case TutorialStep.PlaceMiner:
                    return CreditGoal(s, PlaceMinerCost);
                case TutorialStep.UnlockOre:
                    return s.OresUnlocked >= 2 ? "" : CreditGoal(s, FirstUnlockCost);
                case TutorialStep.FirstSmelt:
                    // 置いた後は代金ではなく繋ぎ方の問題なので出さない
                    return HasFacility(s, FacilityKind.Smelter) ? "" : CreditGoal(s, FirstSmeltCost);
                default:
                    return "";
            }
        }

        private static string CreditGoal(GameState s, double cost)
        {
            double have = Math.Floor(Math.Max(0, s.Credits));
            return have >= cost ? $"(いま {NumFormat.Jp(have)} Cr: 買える！)" : $"(いま {NumFormat.Jp(have)}/{NumFormat.Jp(cost)} Cr)";
        }

        /// <summary>吹き出しに出す文面 (ステップの文面 + 進み具合)。</summary>
        public static string BubbleText(GameState s)
        {
            if (!Lines.TryGetValue(s.TutorialStep, out var line)) return "";
            string progress = ProgressText(s);
            return progress.Length == 0 ? line : $"{line}  {progress}";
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
                TutorialStep.PlaceMiner => TutorialStep.UnlockOre,
                TutorialStep.ConnectLine => TutorialStep.UnlockOre,
                TutorialStep.UnlockOre => TutorialStep.FirstSmelt,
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

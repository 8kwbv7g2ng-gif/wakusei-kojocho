using System;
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
    /// 転生の説明は船の完成度が100%に届いた瞬間に一度だけ割り込む。
    /// </summary>
    public static class TutorialDirector
    {
        /// <summary>「鉱脈をタップ」のステップで数える手掘りの回数 (鉄鉱石の鉱脈)。</summary>
        public const int TapVeinTaps = 30;
        // 文面に出す価格 (価格の式から作る。式を変えたら文面も追従する)。各ステップの間は所有数 0 なので初めの1基の価格
        private static readonly double UpgradeIntroCost = TapSystem.TapPowerCost(0);
        private static readonly double PlaceMinerCost = FactorySim.FacilityCost(FacilityKind.Miner, ResourceId.IronOre, 0);
        private static readonly double FirstSmeltCost = FactorySim.FacilityCost(FacilityKind.Smelter, ResourceId.Iron, 0);

        public static readonly IReadOnlyDictionary<TutorialStep, string> Lines =
            new Dictionary<TutorialStep, string>
            {
                { TutorialStep.Welcome,
                  "不時着した惑星から脱出するには、帰る船をここで作るしかない。まずは工場の基礎を覚えよう。" },
                { TutorialStep.TapVein,
                  $"光っている鉄鉱石の鉱脈をタップすると資源が採れる。まずは{TapVeinTaps}回タップしてみよう。たまにクリティカルで大きく跳ねるよ。" },
                { TutorialStep.UpgradeIntro,
                  $"資源は左のパネルの「全部」「x10」(10個) で売るとクレジットになる。{UpgradeIntroCost:0} Cr 貯まったら「アップグレード」からタップ強化を買ってみよう。1タップで採れる量が増える。" },
                { TutorialStep.PlaceMiner,
                  $"光っている鉱脈は機械に任せよう。グリッドの下の「採掘機」({PlaceMinerCost:0} Cr) を選んで、鉱脈のマスをタップすると置ける。置いた採掘機が自動で掘ってくれる (ほかの鉱脈は引き続き手で掘れる)。" },
                { TutorialStep.ConnectLine,
                  "設備はポートまで繋がったラインだけが動く。隣り合えば繋がり、離れていればベルトで繋ぐ。鉱脈にベルトは置けないけど、採掘機を置いた鉱脈はラインの一部になる。材料を作る設備と隣り合うと生産+25%。" },
                { TutorialStep.FirstSmelt,
                  $"次は精錬炉 ({FirstSmeltCost:0} Cr)。空きマスに置いてラインに繋ぐと、鉄鉱石を「鉄」に変える (最初から鉄のレシピ)。素材ができると部品が作れるようになる。" },
                { TutorialStep.MaintainIntro,
                  "最後に大事なこと。設備をタップすると「整備」が満タンになって、出かける前のひと手間で留守中も効率75%で動き続ける。整備した設備は材料を優先して取るから、工場全体を整えるのがおすすめだよ。" },
                { TutorialStep.Done,
                  $"基礎は以上。次は「加工機」で鉄から部品 (鉄板) を作ろう。部品を{FactorySim.AssemblerUnlockParts:0}個作ると組立機が解放されて、船の部品が作れる。船の完成度を100%にすれば脱出だ。次にやることは右の「目標」に出るよ。" },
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
                    // 鉄鉱石の鉱脈を30回手掘りしたか (個数ではなく回数。クリティカルやマルチタップで個数は先に30を超える)
                    return TapVeinCount(s) >= TapVeinTaps;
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
                case TutorialStep.ConnectLine:
                    return MinerWalledIn(s) ? WalledInNote : "";
                case TutorialStep.FirstSmelt:
                    // 置いた後は代金ではなく繋ぎ方の問題なので出さない
                    return HasFacility(s, FacilityKind.Smelter) ? "" : CreditGoal(s, FirstSmeltCost);
                default:
                    return "";
            }
        }

        /// <summary>採掘機とポートの間が鉱脈でふさがっているときの一言 (ベルトだけでは繋げない)。</summary>
        public const string WalledInNote = "(ポートとの間が鉱脈でふさがっている: 間の鉱脈にも採掘機を置こう)";

        /// <summary>
        /// 採掘機を置いたのに、どの採掘機もベルトだけではポートまで繋げないか。
        /// 第9弾レビュー: 最初の惑星はポートの周りを鉱脈が囲んでいて、鉄鉱石の採掘機からポートへベルトだけの道が無い。
        /// 鉱脈にベルトは置けないので、間の鉱脈に採掘機を置いて橋渡しするしかないが、その説明がどこにも無かった。
        /// </summary>
        public static bool MinerWalledIn(GameState s)
        {
            bool anyMiner = false;
            foreach (var kv in s.Facilities)
            {
                if (kv.Value.Kind != FacilityKind.Miner) continue;
                anyMiner = true;
                if (CanReachPortByBelts(s, kv.Key)) return false;
            }
            return anyMiner;
        }

        /// <summary>
        /// ポートから、設備のあるマスと空きマス (ベルトを置ける) だけを通って target まで行けるか。
        /// 設備の無い鉱脈はベルトを置けないので通れない。
        /// </summary>
        public static bool CanReachPortByBelts(GameState s, int target)
        {
            var seen = new HashSet<int>();
            var queue = new Queue<int>();
            foreach (var kv in s.Facilities)
                if (kv.Value.Kind == FacilityKind.Port) { seen.Add(kv.Key); queue.Enqueue(kv.Key); }
            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                if (cur == target) return true;
                var (cx, cy) = GameState.CellXY(cur);
                for (int i = 0; i < 4; i++)
                {
                    int nx = cx + dx[i], ny = cy + dy[i];
                    if (!s.InBounds(nx, ny)) continue;
                    int ni = s.CellIndex(nx, ny);
                    if (seen.Contains(ni)) continue;
                    if (!s.Facilities.ContainsKey(ni) && s.Veins.ContainsKey(ni)) continue; // 設備の無い鉱脈は通れない
                    seen.Add(ni);
                    queue.Enqueue(ni);
                }
            }
            return false;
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

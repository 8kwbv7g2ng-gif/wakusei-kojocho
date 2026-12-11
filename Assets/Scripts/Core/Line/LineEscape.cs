using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 脱出 (Issue #76): 船の完成度が 100% になったら、開拓データをもらって次の惑星へ移る。
    /// 100% になっても脱出は強制しない (続けて遊べる)。
    ///
    /// 引き継ぐ: 開拓データ・記録 (脱出回数・合計の遊んだ時間・合計の出荷数)。
    /// 開拓ツリー・実績・装飾品・図鑑・解放済み要素・惑星名・設定は、新核にまだ無いか、セーブの外 (端末の設定) にあるので、
    /// 何もしなくてもそのまま残る。
    /// リセット: 設備・置き場の在庫・クレジット (始めのお金に)・惑星のスキルツリー・出荷数・マージ回数。
    /// </summary>
    public static class LineEscape
    {
        /// <summary>開拓データの基本の量。惑星 n (0 始まり) から脱出すると Base × (n+1)。</summary>
        public const double FrontierBase = 10;

        /// <summary>確認の画面に並べる「引き継ぐもの」。</summary>
        public static readonly IReadOnlyList<string> Kept = new[]
        {
            "開拓データ・開拓ツリー", "実績", "装飾品", "図鑑", "解放済みの要素", "惑星名", "記録", "設定",
        };

        /// <summary>確認の画面に並べる「リセットされるもの」。</summary>
        public static readonly IReadOnlyList<string> Reset = new[]
        {
            "設備", "在庫", $"クレジット (始めの {LineDefs.StartCredits:0} Cr に)", "惑星のスキルツリー", "出荷数",
        };

        /// <summary>脱出できるか (船が完成している)。</summary>
        public static bool CanEscape(LineState s) => s != null && s.ShipComplete;

        /// <summary>いまの惑星から脱出したときにもらえる開拓データ。</summary>
        public static double Reward(LineState s) => s == null ? 0 : FrontierBase * (Math.Max(0, s.Planet) + 1);

        /// <summary>
        /// 脱出した後の状態 (次の惑星の新しいゲーム + 引き継ぐもの)。脱出できないときは null。
        /// 元の状態は変えない。
        /// </summary>
        public static LineState Escape(LineState s)
        {
            if (!CanEscape(s)) return null;
            double reward = Reward(s);
            var n = LineState.NewGame(s.Planet + 1);
            n.Frontier = s.Frontier + reward;
            n.FrontierEarned = s.FrontierEarned + reward;
            n.Escapes = s.Escapes + 1;
            n.PastPlaySeconds = s.PastPlaySeconds + s.PlaySeconds;
            n.PastShipped = s.PastShipped + s.Shipped;
            return n;
        }

        /// <summary>次の惑星の紹介の見出し:「惑星1 グレイシア」。</summary>
        public static string IntroTitle(int planet)
            => $"惑星{Math.Max(0, planet)} {PlanetSetup.PlanetNames[Math.Max(0, planet) % PlanetSetup.PlanetNames.Length]}";

        /// <summary>次の惑星の紹介の本文 (工場・新しいひねり・船の必要数・置ける台数)。</summary>
        public static string IntroBody(int planet)
        {
            var l = LineLayouts.ForPlanet(planet);
            string twist = TwistOf(planet);
            return $"{l.Name}。{twist}\n船の完成に {l.ItemName(l.Product)} が {l.ShipRequirement:0} 個要る。1工程に置ける台数は {LineDefs.BaseSlotCap + Math.Max(0, planet)} 台";
        }

        /// <summary>惑星ごとのひねり (docs/core2-slice.md の表)。</summary>
        public static string TwistOf(int planet)
        {
            switch (Math.Max(0, planet) % LineLayouts.PlanetOrder.Count)
            {
                case 1: return "新しいひねりは「合流」: 組立の前で、パイプと冷却材のどちらが足りないかを見る";
                case 2: return "新しいひねりは「取り合い」: 鉄を合金炉とボルトが分け合う";
                case 3: return "新しいひねりは「充電」: 1回60秒かけて4個まとめて充電する、時間のかかる工程";
                default: return "最初の鉄ラインにもう一度";
            }
        }
    }
}

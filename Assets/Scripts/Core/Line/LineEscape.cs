using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 脱出 (Issue #76): 船の完成度が 100% になったら、開拓データをもらって次の惑星へ移る。
    /// 100% になっても脱出は強制しない (続けて遊べる)。
    ///
    /// 引き継ぐ: 工場 (設備・買った台数・惑星のスキルツリー・在庫・クレジット・消費アイテム。LineCarry)・開拓データ・開拓ツリー・
    /// レア設備の図鑑 (Issue #88)・記録 (脱出回数・合計の遊んだ時間・合計の出荷数)。
    /// 実績・装飾品・解放済み要素・惑星名・設定は、新核にまだ無いか、セーブの外 (端末の設定) にあるので、何もしなくてもそのまま残る。
    /// リセット: 稼いだ額・出荷数・マージ回数・酸素・しばらく効く品の残り時間・交易UFO (惑星ごとに来るかを決め直す)。
    /// 目標の Cr は、工場を持っていく分だけ高くしてある (LineLayouts)。
    /// </summary>
    public static class LineEscape
    {
        // ---- 開拓データの量 (小さな整数。1惑星クリアで開拓ツリーを 1〜2 個買える程度。Issue #80 のコメント) ----
        // 惑星クリア = ClearBase + floor(ClearPerPlanet × 惑星番号) (惑星0・1 で 2、2・3 で 3、4 で 4)。
        // 船の完成度は LineOxygen.ShipPoints (100% で 2)。
        // 100% を超えて稼いだ分: floor(OverPoints × min(OverCap, OverStep × log2(稼いだ額 ÷ 目標))) (4倍で +1)。
        public const double ClearBase = 2;
        public const double ClearPerPlanet = 0.5;
        public const double OverStep = 0.5;
        public const double OverCap = 1;
        public const double OverPoints = 1;

        /// <summary>確認の画面に並べる「引き継ぐもの」。</summary>
        public static readonly IReadOnlyList<string> Kept = new[]
        {
            "設備", "在庫", "クレジット", "アイテム", "惑星のスキルツリー", "開拓データ・開拓ツリー", "図鑑", "実績", "解放済みの要素", "惑星名", "記録", "設定",
        };

        /// <summary>確認の画面に並べる「リセットされるもの」。</summary>
        public static readonly IReadOnlyList<string> Reset = new[]
        {
            "稼いだ額・出荷数", "酸素 (満タンに)",
        };

        /// <summary>脱出できるか (船が完成している)。</summary>
        public static bool CanEscape(LineState s) => s != null && s.ShipComplete;

        /// <summary>「惑星クリア」の開拓データ (惑星番号で決まる。惑星0 で 2)。</summary>
        public static double ClearPoints(LineState s)
            => s == null ? 0 : ClearBase + Math.Floor(ClearPerPlanet * Math.Max(0, s.Planet) + 1e-9);

        /// <summary>100% を超えて稼いだ分の割増し (0..OverCap)。開拓データは <see cref="OverPointsOf"/>。</summary>
        public static double OverBonus(LineState s)
        {
            if (s == null || s.ShipNeed <= 0 || s.Earned <= s.ShipNeed) return 0;
            return Math.Min(OverCap, OverStep * Math.Log(s.Earned / s.ShipNeed, 2));
        }

        /// <summary>「多く稼いだ分」の開拓データ (整数 0..1)。</summary>
        public static double OverPointsOf(LineState s) => Math.Floor(OverPoints * OverBonus(s) + 1e-9);

        /// <summary>100% で脱出したときの開拓データのうち、惑星クリア + 船の完成度 + 多く稼いだ分 (整数)。</summary>
        public static double Reward(LineState s)
            => s == null ? 0 : ClearPoints(s) + LineOxygen.ShipPointsOf(s) + OverPointsOf(s);

        /// <summary>
        /// 脱出でもらう開拓データの合計 (Issue #80): 上の <see cref="Reward"/> (船の完成度 + 多く稼いだ分) に、
        /// 最高のマージと残りの酸素ボーナスを足したもの。内訳は <see cref="LineOxygen.Breakdown"/>。
        /// </summary>
        public static double EscapeTotal(LineState s) => s == null ? 0 : LineOxygen.Total(s, true);

        /// <summary>
        /// 脱出した後の状態 (次の惑星の新しいゲーム + 引き継ぐもの)。脱出できないときは null。
        /// 元の状態は変えない。
        /// </summary>
        public static LineState Escape(LineState s)
        {
            if (!CanEscape(s)) return null;
            double reward = EscapeTotal(s);
            var n = LineState.NewGame(s.Planet + 1);
            // 設備・買った台数・惑星のスキルツリー・在庫・クレジットはそのまま次の惑星へ (目標の Cr はその分高い)
            LineCarry.From(s).ApplyTo(n);
            n.Frontier = s.Frontier + reward;
            n.FrontierEarned = s.FrontierEarned + reward;
            n.Escapes = s.Escapes + 1;
            n.Retries = s.Retries;
            n.PastPlaySeconds = s.PastPlaySeconds + s.PlaySeconds;
            n.PastShipped = s.PastShipped + s.Shipped;
            foreach (var kv in s.FrontierTree) n.FrontierTree[kv.Key] = kv.Value;
            n.Codex.UnionWith(s.Codex);
            n.Credits += LineFrontier.StartCredits(n) - LineDefs.StartCredits; // 開拓ツリー「着陸資金」の分を足す
            n.Landing = LineCarry.From(n); // 着いたときの形 (酸素切れのやり直しで戻す)
            // 着陸プロトコル (Issue #132): 持っているものを引き継ぎ、次の惑星で3枚から1つ選ぶ
            foreach (var kv in s.Protocols) n.Protocols[kv.Key] = kv.Value;
            n.ProtocolOrder.AddRange(s.ProtocolOrder);
            n.RunSeed = s.RunSeed;
            LineProtocols.Deal(n);
            return n;
        }

        /// <summary>次の惑星の紹介の見出し:「惑星1 グレイシア」。</summary>
        public static string IntroTitle(int planet)
            => $"惑星{Math.Max(0, planet)} {PlanetSetup.PlanetNames[Math.Max(0, planet) % PlanetSetup.PlanetNames.Length]}";

        /// <summary>次の惑星の紹介の本文 (工場・新しいひねり・船の目標・置ける台数)。</summary>
        public static string IntroBody(int planet) => IntroBody(planet, 0, 0);

        /// <summary>次の惑星の紹介の本文。開拓ツリーの「船体設計の最適化」と「増設の設計図」の段を入れて数を出す。</summary>
        public static string IntroBody(int planet, int hullLevel, int slotBonus)
        {
            var l = LineLayouts.ForPlanet(planet);
            double need = LineFrontier.ShipNeedAt(l.ShipRequirement, planet, hullLevel);
            string twist = TwistOf(planet);
            return $"{l.Name}。{twist}\n船の目標は {l.ItemName(l.Product)}を出荷して {need:N0} Cr。1工程に置ける台数は {LineDefs.BaseSlotCap + Math.Max(0, planet) + slotBonus} 台";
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

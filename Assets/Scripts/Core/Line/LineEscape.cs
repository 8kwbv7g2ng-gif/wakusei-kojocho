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
    /// 実績 (LineAchievements。脱出の仕方の実績はここで判定する)・通算のマージ回数も引き継ぐ。
    /// 装飾品・解放済み要素・惑星名・設定は、新核にまだ無いか、セーブの外 (端末の設定) にあるので、何もしなくてもそのまま残る。
    /// リセット: 稼いだ額・出荷数・マージ回数・酸素・しばらく効く品の残り時間・交易UFO (惑星ごとに来るかを決め直す)。
    /// 目標の Cr は、工場を持っていく分だけ高くしてある (LineLayouts)。
    /// </summary>
    public static class LineEscape
    {
        // ---- 開拓データの量 (小さな整数。Issue #121 のモックの案: 1惑星の脱出で ◈2 → はじめは開拓ツリーを 1〜2 個買える) ----
        // 惑星クリア = ClearBase + floor(惑星番号 ÷ ClearPlanetsPerStep) (惑星0〜2 で 2、3〜5 で 3、6〜8 で 4 …)。
        // 開拓ツリーの「開拓の記録」「大航海の船」で +1 ずつ。酸素切れは LineOxygen.RetryPoints。実績でも別にもらえる (LineAchievements)。
        public const double ClearBase = 2;
        public const int ClearPlanetsPerStep = 3;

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

        /// <summary>
        /// 強制発射するか (Issue #192): 船が完成したまま酸素が尽きた。酸素切れ (やり直し) ではなく、脱出として次の惑星へ送る
        /// (発射の準備ができても酸素は減り続ける。Issue #185)。
        /// </summary>
        public static bool MustLaunch(LineState s) => CanEscape(s) && LineOxygen.SpentAfterComplete(s);

        /// <summary>「惑星クリア」の開拓データ (惑星番号で決まる。惑星0〜2 で 2、3〜5 で 3、6〜8 で 4)。</summary>
        public static double ClearPoints(LineState s) => s == null ? 0 : ClearPointsAt(s.Planet);

        public static double ClearPointsAt(int planet) => ClearBase + Math.Max(0, planet) / ClearPlanetsPerStep;

        /// <summary>脱出でもらう開拓データの合計 (惑星クリア + 開拓ツリーの上乗せ。実績の分は入れない)。内訳は <see cref="LineOxygen.Breakdown"/>。</summary>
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
            // 実績 (脱出の仕方の分は、ここで判定して次の惑星で足す)
            n.Achievements.UnionWith(s.Achievements);
            n.PastMerges = s.PastMerges + s.Merges;
            // 設備・買った台数・惑星のスキルツリー・在庫・クレジットはそのまま次の惑星へ (目標の Cr はその分高い)
            LineCarry.From(s).ApplyTo(n);
            n.Frontier = s.Frontier + reward;
            n.FrontierEarned = s.FrontierEarned + reward;
            n.Escapes = s.Escapes + 1;
            n.BestPlanet = Math.Max(LineRun.Farthest(s), n.Planet);
            n.Retries = s.Retries;
            n.AutoMergeOn = s.AutoMergeOn; // 自動マージの入／切は惑星をまたいで残す (Issue #198)
            n.Character = s.Character; // キャラクターはランのあいだ変わらない (Issue #350。選び方は #332・#329 で決まる)
            LineBoardOps.SyncSize(n); // 能力 17 などで盤が広いとき
            n.PastPlaySeconds = s.PastPlaySeconds + s.PlaySeconds;
            n.PastShipped = s.PastShipped + s.Shipped;
            foreach (var kv in s.FrontierTree) n.FrontierTree[kv.Key] = kv.Value;
            n.Codex.UnionWith(s.Codex);
            n.Credits += LineFrontier.StartCredits(n) - LineDefs.StartCredits; // 開拓ツリー「着陸資金」の分を足す
            LineFrontier.Land(n); // 熟練工・名工・着陸の手際 (開拓ツリー)
            n.Landing = LineCarry.From(n); // 着いたときの形 (酸素切れのやり直しは Issue #225 で無くした。記録として残す)
            // 着陸プロトコル (Issue #132): 持っているものを引き継ぎ、次の惑星で3枚から1つ選ぶ
            foreach (var kv in s.Protocols) n.Protocols[kv.Key] = kv.Value;
            n.ProtocolOrder.AddRange(s.ProtocolOrder);
            n.RunSeed = s.RunSeed;
            LineSpecial.Carry(s, n, false); // オーロラ・次のショップの増減・惑星の歌 (特殊イベント)
            LineProtocols.Deal(n);
            LineFrontier.Arrive(n); // 船の下準備・出だしの勢い (開拓ツリー)
            LineBoardOps.SyncSize(n); // 引き継いだプロトコル・開拓ツリーの分、盤を広げる (Issue #291。惑星が進むだけでは広げない)
            foreach (var a in LineAchievements.EscapeUnlocks(s)) LineAchievements.Grant(n, a);
            return n;
        }

        /// <summary>次の惑星の紹介の見出し:「惑星1 グレイシア」。</summary>
        public static string IntroTitle(int planet)
            => $"惑星{Math.Max(0, planet)} {LineLayouts.PlanetName(planet)}";

        /// <summary>次の惑星の紹介の本文 (工場・流れ・船の目標・盤の大きさ)。</summary>
        public static string IntroBody(int planet) => IntroBody(planet, 1.0);

        /// <summary>次の惑星の紹介の本文。開拓ツリーの「船体設計の最適化」などの倍率を入れて数を出す。</summary>
        public static string IntroBody(int planet, double hullMultiplier) => IntroBody(planet, hullMultiplier, LineBoard.DefaultCols, LineBoard.DefaultRows);

        /// <summary>次の惑星の紹介の本文。cols×rows は着いたときの盤の大きさ (拡張で広がった分。Issue #291)。</summary>
        public static string IntroBody(int planet, double hullMultiplier, int cols, int rows)
        {
            var l = LineLayouts.ForPlanet(planet);
            double need = LineFrontier.ShipNeedAt(l, planet, hullMultiplier);
            string chain = ChainOf(planet);
            return $"{l.Name}。{chain}\n船の目標は {l.ItemName(l.Product)}を出荷して {need:N0} Cr。設備は {cols}×{rows} マスの盤に置く"; // (変更前: 1工程に置ける台数は 3+惑星番号 台。惑星が進んでも盤は広げない)
        }

        /// <summary>
        /// 次の惑星の紹介に添える、持っていった設備のひとこと (Issue #171)。次の工場に無い工程の設備は捨てずにしまっておく
        /// (LineCarry。くり返しで同じ工場に戻ったときに使う) が、画面から消えるので、どこへ行ったか分かるように書く。
        /// しまう設備が無ければ空。
        /// </summary>
        public static string StoredNote(LineState next)
        {
            if (next?.Layout == null) return "";
            var names = new List<string>();
            foreach (var kv in next.Units)
            {
                if (kv.Value == null || kv.Value.Count == 0 || next.Layout.HasStage(kv.Key)) continue;
                string name = kv.Key;
                foreach (var l in LineLayouts.All)
                {
                    var d = l.Get(kv.Key);
                    if (d != null) { name = d.Name; break; }
                }
                if (!names.Contains(name)) names.Add(name);
            }
            if (names.Count == 0) return "";
            return $"設備は工程ごとにそのまま持っていく。この工場に無い{string.Join("・", names)}の設備は、しまっておいて同じ工場に戻ったときに使う";
        }

        /// <summary>
        /// 惑星の工場の流れ (採掘した物 → … → 出荷品)。惑星のひねり (合流・取り合い・充電) は廃止した (Issue #278): 工程は全惑星共通の4つで、
        /// 惑星の違いは物の名前と数値だけなので、紹介にはその流れを書く。
        /// </summary>
        public static string ChainOf(int planet)
        {
            var l = LineLayouts.ForPlanet(planet);
            var names = new List<string>();
            foreach (var def in l.Stages) names.Add(l.ItemName(def.Output));
            return string.Join(" → ", names);
        }
    }
}

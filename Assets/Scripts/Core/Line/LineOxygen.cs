using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>開拓ポイント (開拓データ) の内訳の1行。</summary>
    public sealed class LineFrontierRow
    {
        public string Label;
        public string Value;
        public double Points;
    }

    /// <summary>
    /// 酸素タイマー (Issue #80): 惑星ごとの制限時間。酸素が尽きるまでに船を完成させる。
    ///
    /// - 酸素は惑星に着くたびに <see cref="Full"/> 秒 (10分)。遊んでいる間だけ減る
    ///   (スキルツリーなどの買い物の画面を開いている間・留守の間・脱出の演出の間は減らない。工場は動き続ける)。
    /// - 船が完成しても止まらない (Issue #185)。発射の準備ができたあとも減り続けるので、ゆっくり構えていられない。
    ///   完成したあとに尽きても「酸素切れ」にはしない。ロケットを強制発射して脱出あつかいにする (Issue #192。<see cref="LineEscape.MustLaunch"/>)。
    ///   (変更前: 船が完成したら止まり、残りは脱出のときの「残りの酸素ボーナス」だった)
    /// - 尽きたら「酸素切れ」: 工場は止まり、集めた分の開拓データだけ持って同じ惑星をやり直す (<see cref="Retry"/>)。
    ///   負けても開拓データは増えるので、挑むほど強くなる。
    ///
    /// 開拓データの内訳 (<see cref="Breakdown"/>。小さな整数。Issue #121 のモックの案):
    ///   脱出 = 惑星クリア <see cref="LineEscape.ClearPoints"/> (惑星0〜2 で 2、3〜5 で 3、6〜8 で 4) + 開拓ツリーの上乗せ (開拓の記録・大航海の船)。
    ///   酸素切れ = <see cref="RetryPoints"/> (1)。
    ///   実績は別にもらう (LineAchievements)。
    /// </summary>
    public static class LineOxygen
    {
        public const double Full = 600;
        /// <summary>ラスト1分: 警告と、BGM を速く。</summary>
        public const double WarnSeconds = 60;
        /// <summary>ラスト10秒: 大きな数字で数える。</summary>
        public const double CountdownSeconds = 10;
        /// <summary>酸素切れの開拓データ。</summary>
        public const double RetryPoints = 1;

        /// <summary>酸素切れ (船が完成しないまま尽きた)。</summary>
        public static bool Out(LineState s) => s != null && !s.ShipComplete && s.OxygenLeft <= 0;

        /// <summary>ラスト1分 (まだ尽きていない)。船が完成していても出す (Issue #185: 完成のあとも減るので、急がせる)。</summary>
        public static bool Warning(LineState s) => s != null && s.OxygenLeft > 0 && s.OxygenLeft <= WarnSeconds;

        /// <summary>船が完成したまま酸素が尽きた (Issue #185)。酸素切れではない。</summary>
        public static bool SpentAfterComplete(LineState s) => s != null && s.ShipComplete && s.OxygenLeft <= 0;

        /// <summary>
        /// 酸素を dt 秒ぶん減らす。paused (買い物の画面を開いている) なら減らさない。この呼び出しで尽きたら true
        /// (船が完成していても減らす。Issue #185。完成したあとに尽きたかは <see cref="SpentAfterComplete"/> で見分ける)。
        /// </summary>
        public static bool Tick(LineState s, double dt, bool paused)
        {
            if (s == null || paused || dt <= 0 || s.OxygenLeft <= 0) return false;
            s.OxygenLeft = Math.Max(0, s.OxygenLeft - dt * LineProtocols.OxygenDrain(s) * LineSpecial.OxygenDrain(s)); // 裏取引・盗品の燃料 (特殊イベント) // 節約呼吸・背水の陣 (Issue #132)
            return s.OxygenLeft <= 0;
        }

        /// <summary>「8:24」の形 (切り上げ。0 になるのは尽きたときだけ)。</summary>
        public static string Text(double seconds)
        {
            int sec = (int)Math.Ceiling(Math.Max(0, seconds) - 1e-9);
            return $"{sec / 60}:{sec % 60:00}";
        }

        /// <summary>目盛り10個のうち、点いている数 (1分ごとに1つ消える。残りがあれば最低1つ)。</summary>
        public static int Ticks(double seconds)
            => seconds <= 0 ? 0 : Math.Min(10, (int)Math.Ceiling(seconds / (Full / 10) - 1e-9));

        /// <summary>開拓データの内訳。escaped = 脱出するとき (船が完成)、false = 酸素切れでやり直すとき。</summary>
        public static List<LineFrontierRow> Breakdown(LineState s, bool escaped)
        {
            var rows = new List<LineFrontierRow>();
            if (s == null) return rows;
            if (!escaped)
            {
                rows.Add(new LineFrontierRow { Label = "酸素切れ", Value = $"船 {Math.Floor(s.Completion * 100):0}%", Points = RetryPoints });
                return rows;
            }
            rows.Add(new LineFrontierRow { Label = "惑星クリア", Value = $"惑星{Math.Max(0, s.Planet)}", Points = LineEscape.ClearPoints(s) });
            foreach (var (label, points) in LineFrontier.EscapeBonuses(s))
                rows.Add(new LineFrontierRow { Label = label, Value = "開拓ツリー", Points = points });
            return rows;
        }

        /// <summary>内訳の合計。</summary>
        public static double Total(LineState s, bool escaped)
        {
            double t = 0;
            foreach (var r in Breakdown(s, escaped)) t += r.Points;
            return t;
        }

        /// <summary>
        /// ゲームオーバー (Issue #225): 酸素切れのランを終わりにする。開拓データ (<see cref="Total"/>) は足すが、残ったクレジットは開拓ポイントにしない。
        /// 終わった印 (RunOver) を付けるので、次に入ると惑星0 の新しいランになる (<see cref="LineRun.Abandon"/>)。
        /// 酸素切れでなければ null。元の状態は変えない。
        /// </summary>
        public static LineState GameOver(LineState s)
        {
            if (!Out(s)) return null;
            double reward = Total(s, false);
            var n = s.Clone();
            n.Frontier = s.Frontier + reward;
            n.FrontierEarned = s.FrontierEarned + reward;
            n.Retries = s.Retries + 1;
            n.Credits = 0; // 酸素切れの報酬は上の開拓データだけ (残りのクレジットは開拓ポイントにしない)
            n.RunOver = true;
            return n;
        }

        /// <summary>
        /// 酸素切れのあと、同じ惑星を最初からやり直した状態 (集めた開拓データと記録は持っていく。工場とクレジットは着いたときに戻す)。
        /// 酸素切れでなければ null。元の状態は変えない。
        /// </summary>
        public static LineState Retry(LineState s)
        {
            if (!Out(s)) return null;
            double reward = Total(s, false);
            var n = LineState.NewGame(s.Planet);
            // 着いたときの工場とクレジットに戻す (前の惑星から持ってきた分は残り、この惑星で買った分は無くなる)
            n.Credits = LineFrontier.StartCredits(n); // 開拓ツリー「着陸資金」
            if (s.Landing != null) { s.Landing.ApplyTo(n); n.Landing = s.Landing; }
            n.Frontier = s.Frontier + reward;
            n.FrontierEarned = s.FrontierEarned + reward;
            n.Escapes = s.Escapes;
            n.Retries = s.Retries + 1;
            n.PlanetRetries = s.PlanetRetries + 1;
            n.BestPlanet = LineRun.Farthest(s);
            n.Achievements.UnionWith(s.Achievements);
            n.PastMerges = s.PastMerges + s.Merges;
            n.PastPlaySeconds = s.PastPlaySeconds + s.PlaySeconds;
            n.PastShipped = s.PastShipped + s.Shipped;
            foreach (var kv in s.FrontierTree) n.FrontierTree[kv.Key] = kv.Value;
            n.Codex.UnionWith(s.Codex);
            LineUfo.Plan(n); // やり直し回数が変わったので、交易UFOが来るかを決め直す
            LineEvents.Plan(n); // 天気と障害の予定も
            if (s.Landing == null) n.Credits = LineFrontier.StartCredits(n); // 惑星0: 開拓ツリー「着陸資金」込みの始めのお金
            // 着陸プロトコル (Issue #132): 持っているものはそのまま (選び直さない)。高利貸しの Cr は着くたびにもらう
            foreach (var kv in s.Protocols) n.Protocols[kv.Key] = kv.Value;
            n.ProtocolOrder.AddRange(s.ProtocolOrder);
            n.RunSeed = s.RunSeed;
            LineSpecial.Carry(s, n, true); // 酸素切れはゲームオーバー: オーロラは消える
            LineProtocols.Land(n);
            LineFrontier.Arrive(n); // 船の下準備・出だしの勢い (開拓ツリー)
            return n;
        }
    }
}

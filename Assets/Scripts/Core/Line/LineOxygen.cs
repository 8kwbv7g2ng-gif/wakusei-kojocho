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
    /// - 船が完成したら止まる (残りは脱出のときの「残りの酸素ボーナス」になる)。
    /// - 尽きたら「酸素切れ」: 工場は止まり、集めた分の開拓データだけ持って同じ惑星をやり直す (<see cref="Retry"/>)。
    ///   負けても開拓データは増えるので、挑むほど強くなる。
    ///
    /// 開拓データの内訳 (<see cref="Breakdown"/>。小さな整数。1惑星クリアで開拓ツリーを 1〜2 個買える程度):
    ///   惑星クリア = <see cref="LineEscape.ClearPoints"/> (惑星0 で 2。脱出のときだけ)。
    ///   船の完成度 = floor(<see cref="ShipPoints"/> × 完成度) (100% で 2、50% で 1)。
    ///   多く稼いだ分 = <see cref="LineEscape.OverPointsOf"/> (0..1。脱出のときだけ)。
    ///   最高のマージ = (この惑星で作った最高の段位 − 1) ÷ <see cref="MergeTiersPerPoint"/> の切り捨て (Lv4 で 1、Lv7 で 2)。
    ///   残りの酸素ボーナス = 残り ÷ <see cref="OxygenSecondsPerPoint"/> 秒の切り捨て (3分ごとに 1。脱出のときだけ)。
    /// 数はたたき台 (PR の相談事項)。
    /// </summary>
    public static class LineOxygen
    {
        public const double Full = 600;
        /// <summary>ラスト1分: 警告と、BGM を速く。</summary>
        public const double WarnSeconds = 60;
        /// <summary>ラスト10秒: 大きな数字で数える。</summary>
        public const double CountdownSeconds = 10;
        /// <summary>船の完成度 100% の開拓データ。</summary>
        public const double ShipPoints = 2;
        /// <summary>最高のマージ: 段位がこれだけ上がるごとに 1。</summary>
        public const double MergeTiersPerPoint = 3;
        /// <summary>残りの酸素ボーナス: この秒数ごとに 1。</summary>
        public const double OxygenSecondsPerPoint = 180;

        /// <summary>酸素切れ (船が完成しないまま尽きた)。</summary>
        public static bool Out(LineState s) => s != null && !s.ShipComplete && s.OxygenLeft <= 0;

        /// <summary>ラスト1分 (まだ尽きていない・完成していない)。</summary>
        public static bool Warning(LineState s) => s != null && !s.ShipComplete && s.OxygenLeft > 0 && s.OxygenLeft <= WarnSeconds;

        /// <summary>酸素を dt 秒ぶん減らす。paused (買い物の画面を開いている) なら減らさない。尽きたら true。</summary>
        public static bool Tick(LineState s, double dt, bool paused)
        {
            if (s == null || paused || dt <= 0 || s.ShipComplete || s.OxygenLeft <= 0) return false;
            s.OxygenLeft = Math.Max(0, s.OxygenLeft - dt * LineProtocols.OxygenDrain(s)); // 節約呼吸・背水の陣 (Issue #132)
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

        /// <summary>
        /// 開拓データの内訳。escaped = 脱出するとき (船が完成)、false = 酸素切れでやり直すとき。
        /// 0 点の行は出さない (船の完成度だけは 0 でも出す)。
        /// </summary>
        public static List<LineFrontierRow> Breakdown(LineState s, bool escaped)
        {
            var rows = new List<LineFrontierRow>();
            if (s == null) return rows;
            if (escaped) rows.Add(new LineFrontierRow { Label = "惑星クリア", Value = $"惑星{Math.Max(0, s.Planet)}", Points = LineEscape.ClearPoints(s) });
            rows.Add(new LineFrontierRow { Label = "船の完成度", Value = $"{Math.Floor(s.Completion * 100):0}%", Points = ShipPointsOf(s) });
            if (escaped)
            {
                double over = LineEscape.OverPointsOf(s);
                if (over > 0) rows.Add(new LineFrontierRow { Label = "多く稼いだ分", Value = $"{Math.Floor(s.Earned):N0} Cr", Points = over });
            }
            double merge = Math.Floor(Math.Max(0, s.BestTier - 1) / MergeTiersPerPoint + 1e-9);
            if (merge > 0) rows.Add(new LineFrontierRow { Label = "最高のマージ", Value = $"Lv{s.BestTier}", Points = merge });
            if (escaped)
            {
                double ox = Math.Floor(Math.Max(0, s.OxygenLeft) / OxygenSecondsPerPoint + 1e-9);
                if (ox > 0) rows.Add(new LineFrontierRow { Label = "残りの酸素ボーナス", Value = Text(s.OxygenLeft), Points = ox });
            }
            return rows;
        }

        /// <summary>「船の完成度」の開拓データ (整数 0..2)。</summary>
        public static double ShipPointsOf(LineState s) => s == null ? 0 : Math.Floor(ShipPoints * s.Completion + 1e-9);

        /// <summary>内訳の合計。</summary>
        public static double Total(LineState s, bool escaped)
        {
            double t = 0;
            foreach (var r in Breakdown(s, escaped)) t += r.Points;
            return t;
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
            LineProtocols.Land(n);
            return n;
        }
    }
}

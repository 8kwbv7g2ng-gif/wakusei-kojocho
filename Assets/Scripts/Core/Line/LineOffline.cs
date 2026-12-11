using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>留守の間の進み具合 (戻ったときの知らせに出す)。</summary>
    public sealed class LineOfflineReport
    {
        /// <summary>留守にしていた秒数 (時計から求めた値そのまま)。</summary>
        public double AwaySeconds;
        /// <summary>そのうち進めた秒数 (上限で切った値)。</summary>
        public double AppliedSeconds;
        /// <summary>留守中の速さ (0..1)。</summary>
        public double Efficiency;
        /// <summary>留守中に進める時間の上限 (秒)。</summary>
        public double CapSeconds;
        public double Earned;
        /// <summary>留守の間に売った出荷品の数 (クレジットになる。船の完成度には数えない)。</summary>
        public double Sold;
        /// <summary>船の完成度 (留守の間は変わらない)。</summary>
        public double Completion;

        /// <summary>上限で切ったか (上限より長く留守にしていた)。</summary>
        public bool Capped => AwaySeconds > AppliedSeconds + 0.5;
    }

    /// <summary>
    /// 新核の留守中の進行 (段3)。閉じていた・裏に回っていた間も、設備は今の組み方のまま、ゆっくり動く。
    /// - 速さは遊んでいるときの半分 (旧核の留守中と同じ)。上限は 11 時間 (旧核の基本の上限と同じ)
    /// - 中身は遊んでいるときと同じ流れの計算 (LineSim.Tick) を、時間を縮めて回すだけ。買う・マージする・スキルは起きない
    /// - 船の完成度は上げない。出荷品は売れてクレジットになり、途中の置き場には在庫が貯まる。
    ///   寝ている間に船ができてしまうと「律速を直して速くする」遊びを飛ばせるので、戻ってから使って進める形にする
    /// - 遊んだ秒数 (PlaySeconds) には足さない
    /// 留守中の速さと上限は、開拓ツリーの「留守のあいだ」で上がる (LineFrontier)。
    /// </summary>
    public static class LineOffline
    {
        /// <summary>留守中の速さの基本 (遊んでいるときに対する割合)。開拓ツリー「自律制御」で上がる。</summary>
        public const double BaseEfficiency = 0.5;
        /// <summary>留守中に進める時間の上限の基本 (秒)。開拓ツリー「留守番」で延びる。</summary>
        public const double BaseCapSeconds = 11 * 3600;

        /// <summary>この状態の留守中の速さ (開拓ツリー込み)。</summary>
        public static double Efficiency(LineState s) => LineFrontier.AwayEfficiency(s);
        /// <summary>この状態の留守中に進める時間の上限 (秒。開拓ツリー込み)。</summary>
        public static double CapSeconds(LineState s) => LineFrontier.AwayCapSeconds(s);
        /// <summary>これより短い留守 (秒) は、知らせを出さずに黙って進める (タブを少し切り替えた程度)。</summary>
        public const double ReportThresholdSeconds = 5 * 60;
        /// <summary>1回の計算で進める時間 (秒)。遊んでいるときのフレームより粗いが、置き場の上限に対して十分細かい。</summary>
        public const double Step = 1.0;

        /// <summary>
        /// 留守の秒数 awaySeconds だけ進め、知らせの中身を返す。awaySeconds が 0 以下・数でないなら何もしない (時計を戻した場合も)。
        /// </summary>
        public static LineOfflineReport Run(LineState s, double awaySeconds)
        {
            var r = new LineOfflineReport { Efficiency = s == null ? BaseEfficiency : Efficiency(s), CapSeconds = s == null ? BaseCapSeconds : CapSeconds(s) };
            if (s == null || double.IsNaN(awaySeconds) || double.IsInfinity(awaySeconds) || awaySeconds <= 0) return r;
            s.EnsureShape();
            r.AwaySeconds = awaySeconds;
            r.AppliedSeconds = Math.Min(awaySeconds, r.CapSeconds);
            r.Completion = s.Completion;
            double shipped0 = s.Shipped, earned0 = s.Earned, play0 = s.PlaySeconds;

            // 速さを半分にする = 時間を半分に縮めて回す (置き場の満杯・材料待ちも遊んでいるときと同じ決まりで効く)
            double sim = r.AppliedSeconds * r.Efficiency;
            while (sim > 1e-9)
            {
                double dt = Math.Min(Step, sim);
                LineSim.Tick(s, dt);
                sim -= dt;
            }
            s.PlaySeconds = play0;

            r.Earned = s.Earned - earned0;
            r.Sold = s.Shipped - shipped0;
            s.Shipped = shipped0; // 売れた分は船の完成度に数えない
            return r;
        }

        /// <summary>留守の秒数: いま - 前に保存した時刻 (どちらも Unix 秒)。保存の時刻が無い・未来なら 0。</summary>
        public static double AwaySeconds(long savedUnix, long nowUnix)
            => savedUnix <= 0 || nowUnix <= savedUnix ? 0 : nowUnix - savedUnix;

        /// <summary>「3時間12分」の形 (1分未満は「1分未満」)。</summary>
        public static string DurationText(double seconds)
        {
            if (double.IsNaN(seconds) || seconds < 60) return "1分未満";
            long m = (long)Math.Floor(seconds / 60);
            long h = m / 60;
            m %= 60;
            if (h == 0) return $"{m}分";
            return m == 0 ? $"{h}時間" : $"{h}時間{m}分";
        }
    }
}

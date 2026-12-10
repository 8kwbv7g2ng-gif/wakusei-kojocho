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
        public double Earned;
        public double Shipped;
        public double CompletionBefore, CompletionAfter;
        /// <summary>留守の間に船が完成したか (留守の前は未完成)。</summary>
        public bool CompletedWhileAway;

        /// <summary>上限で切ったか (上限より長く留守にしていた)。</summary>
        public bool Capped => AwaySeconds > AppliedSeconds + 0.5;
    }

    /// <summary>
    /// 新核の留守中の進行 (段3)。閉じていた・裏に回っていた間も、設備は今の組み方のまま、ゆっくり動く。
    /// - 速さは遊んでいるときの半分 (旧核の留守中と同じ)。上限は 11 時間 (旧核の基本の上限と同じ)
    /// - 中身は遊んでいるときと同じ流れの計算 (LineSim.Tick) を、時間を縮めて回すだけ。買う・マージする・スキルは起きない
    /// - 遊んだ秒数 (PlaySeconds) には足さない
    /// 留守中の速さと上限を上げるスキル (「留守中」の路線) は、仕組みと一緒に後の段で足す。
    /// </summary>
    public static class LineOffline
    {
        /// <summary>留守中の速さ (遊んでいるときに対する割合)。</summary>
        public const double Efficiency = 0.5;
        /// <summary>留守中に進める時間の上限 (秒)。</summary>
        public const double CapSeconds = 11 * 3600;
        /// <summary>これより短い留守 (秒) は、知らせを出さずに黙って進める (タブを少し切り替えた程度)。</summary>
        public const double ReportThresholdSeconds = 5 * 60;
        /// <summary>1回の計算で進める時間 (秒)。遊んでいるときのフレームより粗いが、置き場の上限に対して十分細かい。</summary>
        public const double Step = 1.0;

        /// <summary>
        /// 留守の秒数 awaySeconds だけ進め、知らせの中身を返す。awaySeconds が 0 以下・数でないなら何もしない (時計を戻した場合も)。
        /// </summary>
        public static LineOfflineReport Run(LineState s, double awaySeconds)
        {
            var r = new LineOfflineReport { Efficiency = Efficiency };
            if (s == null || double.IsNaN(awaySeconds) || double.IsInfinity(awaySeconds) || awaySeconds <= 0) return r;
            s.EnsureShape();
            r.AwaySeconds = awaySeconds;
            r.AppliedSeconds = Math.Min(awaySeconds, CapSeconds);
            r.CompletionBefore = s.Completion;
            bool completeBefore = s.ShipComplete;
            double shipped0 = s.Shipped, earned0 = s.Earned, play0 = s.PlaySeconds;

            // 速さを半分にする = 時間を半分に縮めて回す (置き場の満杯・材料待ちも遊んでいるときと同じ決まりで効く)
            double sim = r.AppliedSeconds * Efficiency;
            while (sim > 1e-9)
            {
                double dt = Math.Min(Step, sim);
                LineSim.Tick(s, dt);
                sim -= dt;
            }
            s.PlaySeconds = play0;

            r.Earned = s.Earned - earned0;
            r.Shipped = s.Shipped - shipped0;
            r.CompletionAfter = s.Completion;
            r.CompletedWhileAway = !completeBefore && s.ShipComplete;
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

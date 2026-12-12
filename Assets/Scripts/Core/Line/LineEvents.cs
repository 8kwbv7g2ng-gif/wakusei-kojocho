using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>天気 (Issue #82)。晴れのほかに4種。</summary>
    public enum LineWeather { Clear = 0, Sandstorm = 1, AcidRain = 2, MagStorm = 3, ColdSnap = 4 }

    /// <summary>設備の障害 (Issue #83)。</summary>
    public enum LineFaultKind { None = 0, Jam = 1, Overheat = 2, Short = 3 }

    /// <summary>対処のミニゲームの種類 (障害と悪天候で共用)。</summary>
    public enum LineMiniKind { Mash = 0, Timing = 1, Match = 2 }

    /// <summary>天気と障害が起きたかどうか (LineEvents.Tick の結果)。</summary>
    [Flags]
    public enum LineEventFlags { None = 0, WeatherChanged = 1, FaultStarted = 2, FaultRecovered = 4 }

    /// <summary>
    /// 天気 (Issue #82) と設備の障害 (Issue #83)。Design 納品の要点に合わせる:
    /// - 天気: 晴れ / 砂嵐 (採掘 −40%) / 酸性雨 (精錬・出荷 −30%) / 磁気嵐 (加工・組立 −40%) / 寒波 (全工程 −20%)。
    ///   数分ごとにランダムに変わり、予報は無い。悪天候のあいだは 10 秒のミニゲームで対処でき、成功するとその天気が晴れる。
    /// - 障害: 詰まり / 過熱 / ショート。1つの工程の速さ −50%。ミニゲームで直せば元の速さ。成功のボーナスは無い。
    ///   直さなくても 90 秒で自然に直る。失敗してもすぐにもう一度直せる。
    /// 時刻は酸素の残り (遊んでいる間だけ減る。ショップなどの間は止まる) で決める。いつ・何が起きるかは惑星とやり直し回数で決まる。
    /// </summary>
    public static class LineEvents
    {
        public const double MiniSeconds = 10;
        public const double FaultSlow = 0.5;
        public const double FaultNaturalSeconds = 90;
        /// <summary>酸素の残りがこれより少ないときは障害を起こさない。</summary>
        public const double FaultLatestLeft = 30;
        /// <summary>最初の惑星の1周目は、案内のあいだ (着いてから3分) 晴れのまま・障害なし。</summary>
        public const double TutorialCalm = 180;

        public static readonly IReadOnlyList<LineWeather> BadWeathers = new[]
        {
            LineWeather.Sandstorm, LineWeather.AcidRain, LineWeather.MagStorm, LineWeather.ColdSnap,
        };

        // ================= 天気 =================

        public static string WeatherName(LineWeather w) => w switch
        {
            LineWeather.Sandstorm => "砂嵐",
            LineWeather.AcidRain => "酸性雨",
            LineWeather.MagStorm => "磁気嵐",
            LineWeather.ColdSnap => "寒波",
            _ => "晴れ",
        };

        /// <summary>効き目の短い説明 (「採掘 −40%」など)。</summary>
        public static string WeatherEffect(LineWeather w) => w switch
        {
            LineWeather.Sandstorm => "採掘 −40%",
            LineWeather.AcidRain => "精錬・出荷 −30%",
            LineWeather.MagStorm => "加工・組立 −40%",
            LineWeather.ColdSnap => "全工程 −20%",
            _ => "影響なし",
        };

        /// <summary>天気がこの種類の設備に掛ける速さの倍率。</summary>
        public static double WeatherMultiplier(LineWeather w, FacilityKind kind) => w switch
        {
            LineWeather.Sandstorm => kind == FacilityKind.Miner ? 0.6 : 1.0,
            LineWeather.AcidRain => kind == FacilityKind.Smelter || kind == FacilityKind.Port ? 0.7 : 1.0,
            LineWeather.MagStorm => kind == FacilityKind.Processor || kind == FacilityKind.Assembler ? 0.6 : 1.0,
            LineWeather.ColdSnap => 0.8,
            _ => 1.0,
        };

        public static LineMiniKind MiniOf(LineWeather w) => w switch
        {
            LineWeather.AcidRain => LineMiniKind.Timing,
            LineWeather.MagStorm => LineMiniKind.Match,
            LineWeather.ColdSnap => LineMiniKind.Timing,
            _ => LineMiniKind.Mash,
        };

        /// <summary>天気のミニゲームの言葉 (やること)。</summary>
        public static string WeatherTask(LineWeather w) => w switch
        {
            LineWeather.Sandstorm => "防砂板の砂を払う",
            LineWeather.AcidRain => "排水弁を止める",
            LineWeather.MagStorm => "配線をつなぎ直す",
            LineWeather.ColdSnap => "ヒーターの温度を合わせる",
            _ => "",
        };

        /// <summary>天気の予定の1区間 (酸素の残り Start 秒から End 秒まで)。</summary>
        public readonly struct WeatherSpan
        {
            public readonly double Start, End;
            public readonly LineWeather Weather;
            public WeatherSpan(double start, double end, LineWeather w) { Start = start; End = end; Weather = w; }
        }

        /// <summary>この惑星の天気の予定 (惑星とやり直し回数で決まる。保存しない)。晴れと悪天候がかわるがわる来る。</summary>
        public static List<WeatherSpan> Schedule(LineState s)
        {
            var list = new List<WeatherSpan>();
            if (s == null) return list;
            var rng = new Random(Seed(s, 104729, 0));
            double t = LineOxygen.Full;
            double first = Calm(s) ? TutorialCalm : 90 + rng.NextDouble() * 60;
            list.Add(new WeatherSpan(t, t - first, LineWeather.Clear));
            t -= first;
            var prev = LineWeather.Clear;
            while (t > 0)
            {
                LineWeather w;
                do w = BadWeathers[rng.Next(BadWeathers.Count)]; while (w == prev);
                prev = w;
                double bad = 60 + rng.NextDouble() * 30;
                list.Add(new WeatherSpan(t, Math.Max(0, t - bad), w));
                t -= bad;
                if (t <= 0) break;
                double clear = 90 + rng.NextDouble() * 60;
                list.Add(new WeatherSpan(t, Math.Max(0, t - clear), LineWeather.Clear));
                t -= clear;
            }
            return list;
        }

        /// <summary>いまの区間の番号 (酸素の残りから)。</summary>
        public static int SpanIndex(LineState s, List<WeatherSpan> spans = null)
        {
            spans ??= Schedule(s);
            double left = s.OxygenLeft;
            for (int i = 0; i < spans.Count; i++)
                if (left <= spans[i].Start + 1e-9 && left > spans[i].End - 1e-9) return i;
            return spans.Count - 1;
        }

        /// <summary>予定の上の天気 (対処で晴らしたかは見ない)。</summary>
        public static LineWeather ScheduledWeather(LineState s)
        {
            var spans = Schedule(s);
            return spans.Count == 0 ? LineWeather.Clear : spans[SpanIndex(s, spans)].Weather;
        }

        /// <summary>いまの天気 (対処で晴らしたら晴れ)。</summary>
        public static LineWeather Weather(LineState s)
        {
            if (s == null) return LineWeather.Clear;
            var spans = Schedule(s);
            if (spans.Count == 0) return LineWeather.Clear;
            int i = SpanIndex(s, spans);
            return i == s.WeatherCleared ? LineWeather.Clear : spans[i].Weather;
        }

        /// <summary>悪天候を対処で晴らしたあとか (晴れの札に「対処で晴らした」と出す)。</summary>
        public static bool WeatherClearedNow(LineState s)
        {
            if (s == null) return false;
            var spans = Schedule(s);
            int i = SpanIndex(s, spans);
            return i == s.WeatherCleared && spans.Count > 0 && spans[i].Weather != LineWeather.Clear;
        }

        /// <summary>いまの天気が変わるまでの秒数 (酸素の残りで数える)。</summary>
        public static double WeatherSecondsLeft(LineState s)
        {
            if (s == null) return 0;
            var spans = Schedule(s);
            if (spans.Count == 0) return 0;
            return Math.Max(0, s.OxygenLeft - spans[SpanIndex(s, spans)].End);
        }

        /// <summary>天気がこの工程に掛ける速さの倍率。</summary>
        public static double WeatherMultiplier(LineState s, string stage)
        {
            var w = Weather(s);
            if (w == LineWeather.Clear) return 1.0;
            var def = s.Layout?.Get(stage);
            return def == null ? 1.0 : WeatherMultiplier(w, LineScreen.Machine(def));
        }

        /// <summary>天気がこの工程を遅くしているか。</summary>
        public static bool WeatherHits(LineState s, string stage) => WeatherMultiplier(s, stage) < 1.0 - 1e-9;

        /// <summary>悪天候をミニゲームで対処できたとき: いまの区間は晴れにする。</summary>
        public static bool ClearWeather(LineState s)
        {
            if (s == null || Weather(s) == LineWeather.Clear) return false;
            s.WeatherCleared = SpanIndex(s);
            return true;
        }

        // ================= 障害 =================

        public static string FaultName(LineFaultKind k) => k switch
        {
            LineFaultKind.Jam => "詰まり",
            LineFaultKind.Overheat => "過熱",
            LineFaultKind.Short => "ショート",
            _ => "",
        };

        /// <summary>障害のミニゲームの言葉 (やること)。</summary>
        public static string FaultTask(LineFaultKind k) => k switch
        {
            LineFaultKind.Jam => "詰まりを叩いて外す",
            LineFaultKind.Overheat => "冷却弁を止める",
            LineFaultKind.Short => "配線をつなぎ直す",
            _ => "",
        };

        public static LineMiniKind MiniOf(LineFaultKind k) => k switch
        {
            LineFaultKind.Overheat => LineMiniKind.Timing,
            LineFaultKind.Short => LineMiniKind.Match,
            _ => LineMiniKind.Mash,
        };

        public static bool HasFault(LineState s) => s != null && !string.IsNullOrEmpty(s.FaultStage);

        /// <summary>障害がこの工程に掛ける速さの倍率。</summary>
        public static double FaultMultiplier(LineState s, string stage) => HasFault(s) && s.FaultStage == stage ? FaultSlow : 1.0;

        /// <summary>障害で直すこと (成功したら元の速さ)。次の障害の時刻を決め直す。</summary>
        public static bool FixFault(LineState s)
        {
            if (!HasFault(s)) return false;
            EndFault(s);
            return true;
        }

        private static void EndFault(LineState s)
        {
            s.FaultStage = null;
            s.FaultKind = LineFaultKind.None;
            s.FaultLeft = 0;
            var rng = new Random(Seed(s, 7907, s.FaultCount));
            s.FaultNextAt = Math.Round(s.OxygenLeft - (90 + rng.NextDouble() * 60));
        }

        /// <summary>確かめ用: 今すぐ障害を起こす。</summary>
        public static void StartFault(LineState s, string stage, LineFaultKind kind)
        {
            if (s == null || s.Layout?.Get(stage) == null || kind == LineFaultKind.None) return;
            s.FaultStage = stage;
            s.FaultKind = kind;
            s.FaultLeft = FaultNaturalSeconds;
            s.FaultCount++;
        }

        // ================= 予定と進み =================

        /// <summary>着いたとき・やり直したときに、この惑星の天気と障害の予定を決める。</summary>
        public static void Plan(LineState s)
        {
            if (s == null) return;
            s.WeatherCleared = -1;
            s.WeatherSeen = 0;
            s.FaultStage = null;
            s.FaultKind = LineFaultKind.None;
            s.FaultLeft = 0;
            s.FaultCount = 0;
            var rng = new Random(Seed(s, 7907, -1));
            double first = Calm(s) ? TutorialCalm + 60 : 120 + rng.NextDouble() * 80;
            s.FaultNextAt = Math.Round(LineOxygen.Full - first);
        }

        /// <summary>
        /// 遊んでいる間 (酸素が減っている間) に呼ぶ。天気が変わったか・障害が起きたか・自然に直ったかを返す。
        /// 船が完成した後・酸素切れの後は、障害は起きない。
        /// </summary>
        public static LineEventFlags Tick(LineState s, double dt)
        {
            if (s == null) return LineEventFlags.None;
            var r = LineEventFlags.None;
            int i = SpanIndex(s);
            if (i != s.WeatherSeen)
            {
                s.WeatherSeen = i;
                if (s.WeatherCleared >= 0 && s.WeatherCleared != i) s.WeatherCleared = -1;
                r |= LineEventFlags.WeatherChanged;
            }
            if (HasFault(s))
            {
                s.FaultLeft -= dt;
                if (s.FaultLeft <= 0) { EndFault(s); r |= LineEventFlags.FaultRecovered; }
            }
            else if (s.FaultNextAt > 0 && s.OxygenLeft <= s.FaultNextAt && s.OxygenLeft > FaultLatestLeft && !s.ShipComplete)
            {
                var rng = new Random(Seed(s, 7919 * 3, s.FaultCount));
                var stages = new List<string>();
                foreach (var def in s.Layout.Stages)
                    if (s.Units.TryGetValue(def.Id, out var u) && u.Count > 0) stages.Add(def.Id);
                if (stages.Count > 0)
                {
                    var kinds = new[] { LineFaultKind.Jam, LineFaultKind.Overheat, LineFaultKind.Short };
                    StartFault(s, stages[rng.Next(stages.Count)], kinds[rng.Next(kinds.Length)]);
                    r |= LineEventFlags.FaultStarted;
                }
                else s.FaultNextAt = -1;
            }
            return r;
        }

        /// <summary>最初の惑星の1周目か (案内のあいだは穏やかにする)。</summary>
        private static bool Calm(LineState s) => s.Planet == 0 && s.Escapes == 0;

        private static int Seed(LineState s, int salt, int n)
        {
            unchecked
            {
                int h = salt;
                h = h * 31 + s.Planet;
                h = h * 31 + s.Retries;
                h = h * 31 + s.Escapes;
                h = h * 31 + n;
                return h;
            }
        }
    }
}

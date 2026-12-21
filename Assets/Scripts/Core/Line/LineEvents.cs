using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>天気 (Issue #82)。晴れのほかに4種。</summary>
    public enum LineWeather { Clear = 0, Sandstorm = 1, AcidRain = 2, MagStorm = 3, ColdSnap = 4 }

    /// <summary>設備の障害 (Issue #83)。</summary>
    public enum LineFaultKind { None = 0, Jam = 1, Overheat = 2, Short = 3 }

    /// <summary>天気と障害が起きたかどうか (LineEvents.Tick の結果)。</summary>
    [Flags]
    public enum LineEventFlags { None = 0, WeatherChanged = 1, FaultStarted = 2, FaultRecovered = 4 }

    /// <summary>
    /// 天気 (Issue #82) と設備の障害 (Issue #83)。Design 納品の要点に合わせる:
    /// - 天気: 晴れ / 砂嵐 (採掘 −40%) / 酸性雨 (精錬・出荷 −30%) / 磁気嵐 (加工・組立 −40%) / 寒波 (全工程 −20%)。
    ///   数分ごとにランダムに変わり、予報は無い。悪天候は時間がたてば晴れる (対処のミニゲームは入れない。2026-12-12 の指示)。
    /// - 障害: 詰まり / 過熱 / ショート。1つの工程の速さ −50%。時間がたてば自然に直って元の速さ。
    /// 時刻は酸素の残り (遊んでいる間だけ減る。ショップなどの間は止まる) で決める。いつ・何が起きるかは惑星とやり直し回数で決まる。
    /// </summary>
    public static class LineEvents
    {
        public const double FaultSlow = 0.5;
        /// <summary>障害が自然に直るまでの秒数 (遊んでいる間だけ減る)。</summary>
        public const double FaultNaturalSeconds = 45;
        /// <summary>障害が直ってから次の障害までの秒数 (酸素の残りで数える)。仮。</summary>
        public const double FaultGapMin = 120, FaultGapMax = 180;
        /// <summary>悪天候・晴れの長さ (秒)。仮。</summary>
        public const double BadMin = 45, BadMax = 75, ClearMin = 120, ClearMax = 180;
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
            if (LineProtocols.NoBadEvents(s)) { list.Add(new WeatherSpan(LineOxygen.Full, 0, LineWeather.Clear)); return list; } // 幸運の星図 (Issue #132)
            var rng = new Random(Seed(s, 104729, 0));
            double t = LineOxygen.Full;
            double stretch = 1.0 / LineFrontier.WeatherRateMultiplier(s); // 天候の頻度 (開拓ツリー): 晴れが長い
            double first = Calm(s) ? TutorialCalm : (ClearMin + rng.NextDouble() * (ClearMax - ClearMin)) * stretch;
            list.Add(new WeatherSpan(t, t - first, LineWeather.Clear));
            t -= first;
            var prev = LineWeather.Clear;
            while (t > 0)
            {
                LineWeather w;
                do w = BadWeathers[rng.Next(BadWeathers.Count)]; while (w == prev);
                prev = w;
                double bad = BadMin + rng.NextDouble() * (BadMax - BadMin);
                list.Add(new WeatherSpan(t, Math.Max(0, t - bad), w));
                t -= bad;
                if (t <= 0) break;
                double clear = (ClearMin + rng.NextDouble() * (ClearMax - ClearMin)) * stretch;
                list.Add(new WeatherSpan(t, Math.Max(0, t - clear), LineWeather.Clear));
                t -= clear;
            }
            // 鉄壁 (開拓ツリー): 最初の悪い天気が最初の障害より先なら、その悪い天気を晴れにする (障害が先なら障害を防ぐ。Plan)
            if (LineFrontier.HasIronWall(s) && list.Count > 1 && list[1].Weather != LineWeather.Clear && list[1].Start >= FirstFaultLeft(s) - 1e-9)
                list[1] = new WeatherSpan(list[1].Start, list[1].End, LineWeather.Clear);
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

        /// <summary>いまの天気。</summary>
        public static LineWeather Weather(LineState s)
        {
            if (s == null) return LineWeather.Clear;
            if (s.WeatherSample != LineWeather.Clear) return s.WeatherSample;
            var spans = Schedule(s);
            return spans.Count == 0 ? LineWeather.Clear : spans[SpanIndex(s, spans)].Weather;
        }

        /// <summary>いまの天気が変わるまでの秒数 (酸素の残りで数える)。</summary>
        public static double WeatherSecondsLeft(LineState s)
        {
            if (s == null) return 0;
            if (s.WeatherSample != LineWeather.Clear) return LineTutorial.SampleWeatherSeconds;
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
            return def == null ? 1.0 : LineAbilities.WeatherMultiplier(s, WeatherMultiplier(w, LineScreen.Machine(def))); // キャラクターの能力 16: 天候不調がプラスになる
        }

        /// <summary>天気がこの工程を遅くしているか。</summary>
        public static bool WeatherHits(LineState s, string stage) => WeatherMultiplier(s, stage) < 1.0 - 1e-9 && LineAdjacency.ActiveCount(s, stage) > 0; // 止まっている工程は遅くならない (Issue #281)

        // ================= 障害 =================

        public static string FaultName(LineFaultKind k) => k switch
        {
            LineFaultKind.Jam => "詰まり",
            LineFaultKind.Overheat => "過熱",
            LineFaultKind.Short => "ショート",
            _ => "",
        };

        public static bool HasFault(LineState s) => s != null && !string.IsNullOrEmpty(s.FaultStage);

        /// <summary>障害がこの工程に掛ける速さの倍率。</summary>
        public static double FaultMultiplier(LineState s, string stage) => HasFault(s) && s.FaultStage == stage ? FaultSlow : 1.0;

        /// <summary>障害を終える (自然に直ったとき。確かめ用にも)。次の障害の時刻を決め直す。</summary>
        public static bool EndFault(LineState s)
        {
            if (!HasFault(s)) return false;
            EndFaultNow(s);
            return true;
        }

        private static void EndFaultNow(LineState s)
        {
            string was = s.FaultStage;
            s.FaultStage = null;
            s.FaultKind = LineFaultKind.None;
            s.FaultLeft = 0;
            var rng = new Random(Seed(s, 7907, s.FaultCount));
            s.FaultNextAt = LineProtocols.NoBadEvents(s) ? -1 : Math.Round(s.OxygenLeft - FaultGap(s, rng));
            double gap = LineSpecial.FaultGap(s); // 地震・改造触媒・闇市など (特殊イベント) は次の障害が早い
            if (gap > 0 && s.FaultNextAt > 0) s.FaultNextAt = Math.Max(s.FaultNextAt, Math.Round(s.OxygenLeft - gap));
            LineSpecial.OnFaultEnd(s, was);
        }

        /// <summary>障害が直ってから次の障害までの秒数 (ガラスの大砲 (プロトコル) で 1/3、障害の頻度 (開拓ツリー) で長く)。</summary>
        private static double FaultGap(LineState s, Random rng)
            => (FaultGapMin + rng.NextDouble() * (FaultGapMax - FaultGapMin)) / LineProtocols.FaultRate(s) / LineFrontier.FaultRateMultiplier(s) / LineAbilities.FaultRateMultiplier(s); // ガラスの大砲で間が 1/3 (Issue #132)

        /// <summary>この惑星の最初の障害が起きる酸素の残り (Plan と同じ引き。鉄壁がどちらを防ぐかを決める)。</summary>
        public static double FirstFaultLeft(LineState s)
        {
            var rng = new Random(Seed(s, 7907, -1));
            double first = Calm(s) ? TutorialCalm + 60 : (120 + rng.NextDouble() * 80) / LineFrontier.FaultRateMultiplier(s) / LineAbilities.FaultRateMultiplier(s);
            return Math.Round(LineOxygen.Full - first);
        }

        /// <summary>確かめ用: 今すぐ障害を起こす。</summary>
        public static void StartFault(LineState s, string stage, LineFaultKind kind)
        {
            if (s == null || s.Layout?.Get(stage) == null || kind == LineFaultKind.None) return;
            s.FaultStage = stage;
            s.FaultKind = kind;
            s.FaultLeft = LineFrontier.RepairSeconds(s); // 自己修復 (開拓ツリー) で早く直る
            s.FaultCount++;
        }

        // ================= 予定と進み =================

        /// <summary>着いたとき・やり直したときに、この惑星の天気と障害の予定を決める。</summary>
        public static void Plan(LineState s)
        {
            if (s == null) return;
            s.WeatherSeen = 0;
            s.FaultStage = null;
            s.FaultKind = LineFaultKind.None;
            s.FaultLeft = 0;
            s.FaultCount = 0;
            s.FaultNextAt = LineProtocols.NoBadEvents(s) ? -1 : FirstFaultLeft(s); // 幸運の星図なら起きない (Issue #132)
            // 鉄壁 (開拓ツリー): 最初の障害が最初の悪い天気より先なら、その障害を防ぐ (次の障害は1回分あと)
            if (s.FaultNextAt > 0 && LineFrontier.HasIronWall(s) && !FirstBadWeatherFirst(s))
                s.FaultNextAt = Math.Round(s.FaultNextAt - FaultGap(s, new Random(Seed(s, 7907, -2))));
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
                r |= LineEventFlags.WeatherChanged;
            }
            if (HasFault(s))
            {
                s.FaultLeft -= dt;
                if (s.FaultLeft <= 0) { EndFaultNow(s); r |= LineEventFlags.FaultRecovered; }
            }
            else if (s.FaultNextAt > 0 && s.OxygenLeft <= s.FaultNextAt && s.OxygenLeft > FaultLatestLeft && !s.ShipComplete
                     && !LineProtocols.NoBadEvents(s) && !LineSpecial.NoFaults(s)) // 商船団の障害よけ
            {
                var rng = new Random(Seed(s, 7919 * 3, s.FaultCount));
                var stages = new List<string>();
                foreach (var def in s.Layout.Stages)
                    if (LineAdjacency.ActiveCount(s, def.Id) > 0) stages.Add(def.Id); // つながっていない工程は障害の対象にしない (Issue #281)
                if (stages.Count > 0)
                {
                    var kinds = new[] { LineFaultKind.Jam, LineFaultKind.Overheat, LineFaultKind.Short };
                    StartFault(s, stages[rng.Next(stages.Count)], kinds[rng.Next(kinds.Length)]);
                    r |= LineEventFlags.FaultStarted;
                }
                else s.FaultNextAt = Math.Round(s.OxygenLeft - 30); // 設備がまだ無い: 少しあとにもう一度
            }
            return r;
        }

        /// <summary>鉄壁なしの予定で、最初の悪い天気が最初の障害より先に来るか。</summary>
        private static bool FirstBadWeatherFirst(LineState s)
        {
            var rng = new Random(Seed(s, 104729, 0));
            double first = Calm(s) ? TutorialCalm : (ClearMin + rng.NextDouble() * (ClearMax - ClearMin)) / LineFrontier.WeatherRateMultiplier(s);
            return LineOxygen.Full - first >= FirstFaultLeft(s) - 1e-9;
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

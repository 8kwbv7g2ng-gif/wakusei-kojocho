using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>速さの段位1つ (名前・倍率・上がったときの演出の大きさ)。</summary>
    public sealed class LineRankDef
    {
        public string Name;
        public double Multiplier;
        /// <summary>0 演出なし / 1 小 (速度計が光る) / 2 中 (上の知らせ・光がラインを走る) / 3 大 (まん中に大きく・ゆれ・ファンファーレ)。</summary>
        public int Fx;
    }

    /// <summary>LineRank.Tick の結果。</summary>
    [Flags]
    public enum LineRankFlags { None = 0, RankUp = 1, FullStart = 2, FullEnd = 4 }

    /// <summary>
    /// 速さの段位とフルライン (Issue #129。モック Tools/design-mock-speed-rank)。
    ///
    /// 速さの段位 (惑星ごと):
    /// - ラインの速さ (一番遅い工程の、出荷品に換算した速さ) を、その惑星で工場が動き出したときの速さとくらべる
    /// - 天気・障害・効果アイテム・フルラインなど、しばらくだけの増減は入れない (設備・スキル・プロトコルの分だけ)
    /// - 段位は 点火 ×1 から ワープ III ×1,000 まで10段 (<see cref="Ranks"/>)。一度上がった段位は、その惑星では下がらない
    ///
    /// フルライン:
    /// - 全工程が材料待ちなし (<see cref="StarveLimit"/> 未満) のまま <see cref="CalmSeconds"/> 秒続くと、
    ///   <see cref="BonusSeconds"/> 秒のあいだ全工程の速さ +10% (ごほうび)。ごほうびの間は数えない。終わったらまた数える
    /// - 「待ち」は材料待ちだけを見る (置き場が満杯で止まるのは待ちに数えない。両方を見ると、試算でほとんど起きなかった)
    /// 数は仮。
    /// </summary>
    public static class LineRank
    {
        public static readonly IReadOnlyList<LineRankDef> Ranks = new[]
        {
            new LineRankDef { Name = "点火", Multiplier = 1, Fx = 0 },
            new LineRankDef { Name = "推進", Multiplier = 2, Fx = 1 },
            new LineRankDef { Name = "巡航", Multiplier = 5, Fx = 2 },
            new LineRankDef { Name = "高速巡航", Multiplier = 10, Fx = 3 },
            new LineRankDef { Name = "超高速", Multiplier = 25, Fx = 2 },
            new LineRankDef { Name = "亜光速", Multiplier = 50, Fx = 2 },
            new LineRankDef { Name = "光速", Multiplier = 100, Fx = 3 },
            new LineRankDef { Name = "ワープ", Multiplier = 250, Fx = 2 },
            new LineRankDef { Name = "ワープ II", Multiplier = 500, Fx = 2 },
            new LineRankDef { Name = "ワープ III", Multiplier = 1000, Fx = 3 },
        };

        public const double CalmSeconds = 10;
        public const double BonusSeconds = 30;
        public const double Bonus = 0.10;
        public const double StarveLimit = 0.05;

        /// <summary>段位を比べるラインの速さ (しばらくだけの増減を入れない)。</summary>
        public static double Speed(LineState s) => s == null ? 0 : LineSim.LineProductsPerSecond(s, false);

        /// <summary>着いたときの何倍か (着いたときの速さがまだ無ければ 1)。</summary>
        public static double Ratio(LineState s)
            => s == null || s.RankBase <= 1e-12 ? 1.0 : Speed(s) / s.RankBase;

        public static LineRankDef Current(LineState s) => Ranks[Math.Max(0, Math.Min(Ranks.Count - 1, s?.RankBest ?? 0))];
        public static LineRankDef Next(LineState s)
        {
            int i = (s?.RankBest ?? 0) + 1;
            return i < Ranks.Count ? Ranks[i] : null;
        }

        /// <summary>次の段位までの進み 0..1 (倍率を対数で見る。最後の段位なら 1)。</summary>
        public static double Progress(LineState s)
        {
            var next = Next(s);
            if (next == null) return 1;
            double a = Math.Log(Current(s).Multiplier), b = Math.Log(next.Multiplier), r = Math.Log(Math.Max(1e-9, Ratio(s)));
            return Math.Max(0, Math.Min(1, (r - a) / (b - a)));
        }

        /// <summary>倍率からの段位 (届いている一番上)。</summary>
        public static int IndexFor(double ratio)
        {
            int i = 0;
            for (int k = 0; k < Ranks.Count; k++) if (ratio >= Ranks[k].Multiplier - 1e-9) i = k;
            return i;
        }

        // ---------------- フルライン ----------------

        /// <summary>フルラインになるまでの秒数 (フルライン同調で短くなる)。</summary>
        public static double CalmNeed(LineState s)
        {
            int lv = LineProtocols.Level(s, LineProtocols.FullSync);
            return lv >= 3 ? 3 : lv == 2 ? 4 : lv == 1 ? 5 : CalmSeconds;
        }

        /// <summary>フルラインのごほうび (速さに足す割合。フルライン同調で大きくなる)。</summary>
        public static double BonusOf(LineState s)
        {
            int lv = LineProtocols.Level(s, LineProtocols.FullSync);
            return lv >= 3 ? 0.5 : lv == 2 ? 0.4 : lv == 1 ? 0.3 : Bonus;
        }

        public static bool FullActive(LineState s) => s != null && s.FullLeft > 0;

        /// <summary>フルラインのごほうびの倍率 (効いていなければ 1)。</summary>
        public static double FullLineMultiplier(LineState s) => FullActive(s) ? 1.0 + BonusOf(s) : 1.0;

        /// <summary>その工程が材料待ちなしか (表示の「待ちなし」)。</summary>
        public static bool StageCalm(LineState s, string stage)
            => s != null && (!s.Status.TryGetValue(stage ?? "", out var st) || st.Starved < StarveLimit);

        public static bool AllCalm(LineState s)
        {
            if (s?.Layout == null) return false;
            foreach (var def in s.Layout.Stages) if (!StageCalm(s, def.Id)) return false;
            return true;
        }

        /// <summary>フルラインまでの残り秒数 (ごほうびの間は 0)。</summary>
        public static double CalmLeft(LineState s) => s == null || FullActive(s) ? 0 : Math.Max(0, CalmNeed(s) - s.FullCalm);

        /// <summary>
        /// 遊んでいる間 (工場が動いた後) に呼ぶ。着いたときの速さを覚え (まだなら)、段位とフルラインを進める。
        /// 段位が上がったら段位の追い風 (プロトコル) も始める。
        /// </summary>
        public static LineRankFlags Tick(LineState s, double dt)
        {
            if (s == null || dt <= 0) return LineRankFlags.None;
            var r = LineRankFlags.None;
            if (s.RankBase <= 1e-12) s.RankBase = Speed(s);
            int idx = IndexFor(Ratio(s));
            if (idx > s.RankBest)
            {
                s.RankBest = idx;
                r |= LineRankFlags.RankUp;
                double wind = LineProtocols.TailwindSeconds(s);
                if (wind > 0) s.TailwindLeft = Math.Max(s.TailwindLeft, wind);
            }
            if (FullActive(s))
            {
                s.FullLeft = Math.Max(0, s.FullLeft - dt);
                if (s.FullLeft <= 0) { s.FullCalm = 0; r |= LineRankFlags.FullEnd; }
            }
            else if (!s.ShipComplete && AllCalm(s))
            {
                s.FullCalm += dt;
                if (s.FullCalm >= CalmNeed(s) - 1e-9)
                {
                    s.FullLeft = BonusSeconds;
                    s.FullCalm = 0;
                    s.FullCount++;
                    r |= LineRankFlags.FullStart;
                }
            }
            else s.FullCalm = 0;
            return r;
        }
    }
}

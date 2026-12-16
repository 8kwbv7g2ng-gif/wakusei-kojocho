using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>踏ん張りのミニゲームで 1 回の更新に起きたこと (音と画面の合図に使う)。</summary>
    [Flags]
    public enum BlackholeEvent
    {
        None = 0,
        /// <summary>大きな引力の 1 秒前に入った。</summary>
        Warn = 1,
        /// <summary>大きな引力が始まった。</summary>
        Surge = 2,
        /// <summary>のこり 3・2・1 秒の秒が変わった。</summary>
        Pip = 4,
        /// <summary>設備が金の枠 (半径 <see cref="LineBlackholeHold.DangerR"/>) に入った。</summary>
        Danger = 8,
        /// <summary>中心に吸い込まれた (アウト)。</summary>
        Out = 16,
        /// <summary>時間まで守りきった。</summary>
        Win = 32,
    }

    /// <summary>踏ん張りのミニゲームの設備 1 台。座標は中心からの極座標 (半径 R は 0〜<see cref="LineBlackholeHold.Cap"/>)。</summary>
    public sealed class BlackholeUnit
    {
        public string Stage;
        /// <summary>盤の設備の Id (LinePiece.Id)。吸われたとき、この Id の設備をうしなう (Issue #292。変更前は工程と Lv で探した)。</summary>
        public int PieceId;
        public FacilityKind Kind;
        public int Tier;
        public double R, Ang, Phase, Speed;
        public bool Lost, Near;
        /// <summary>噴射の光 (1 → 0。画面用)。</summary>
        public double Flash;
    }

    /// <summary>
    /// 特殊イベント「ブラックホール」のミニゲーム「全員を守れ」(Issue #253。モック Tools/design-mock-blackhole-hold。数値はすべて仮)。
    /// 工場にある設備を全部 (多いときは Lv の上位 <see cref="MaxUnits"/> 台) ブラックホールのまわりに出し、20 秒のあいだ 1 台も中心に
    /// 入れなければ勝ち。設備をタップするとその 1 台を外へ弾く (噴射。ため置き 5 つ・毎秒 3 つ)。
    /// 負けたときに実際にうしなう設備は <see cref="LineSpecial.BlackholeResult"/> が決める (ここでは変えない)。
    /// 変更前は「針バー」(6 秒・長押しで針を戻す)。
    /// </summary>
    public sealed class LineBlackholeHold
    {
        public const double Duration = 20;
        public const int MaxUnits = 12;
        public const double Start0 = 0.30, Start1 = 0.46, Cap = 0.46, LoseR = 0.13, DangerR = 0.24, FarR = 0.30;
        public const double BasePull = 0.018, SpikePull = 0.048;
        public const double SurgeK = 1.7, SurgeLen = 1.2, WarnLead = 1.0;
        public static readonly double[] SurgeAt = { 5, 11, 17 };
        public const double Pulse = 0.10, EnergyMax = 5, EnergyRegen = 3;
        /// <summary>タップの当たり (デザイン単位 px)。</summary>
        public const double HitPx = 76;

        public readonly List<BlackholeUnit> Units = new List<BlackholeUnit>();
        public double T { get; private set; }
        public double Energy { get; private set; }
        /// <summary>引力の倍率 (重力の綱。<see cref="LineSpecial.BlackholePullOf"/>)。</summary>
        public double PullScale { get; }
        public bool Done { get; private set; }
        public bool Won { get; private set; }
        /// <summary>吸い込まれた設備 (無ければ null)。</summary>
        public BlackholeUnit LostUnit { get; private set; }
        /// <summary>画面に出さなかった設備の数 (上位 12 台より多いとき)。</summary>
        public int Hidden { get; }

        private int _lastPip = -1;

        public LineBlackholeHold(LineState s, int seed)
        {
            PullScale = LineSpecial.BlackholePullOf(s);
            Energy = EnergyMax;
            var all = new List<BlackholeUnit>();
            if (s?.Layout != null)
            {
                LineBoardOps.Reconcile(s); // 盤の設備を Units に合わせてから、盤の設備 1 台ごとに出す (Id を持たせるため。Issue #292)
                foreach (var st in s.Layout.Stages)
                {
                    var kind = LineScreen.Machine(st);
                    foreach (var p in s.Board.Pieces)
                        if (p.Equipment.Kind == st.Kind) all.Add(new BlackholeUnit { Stage = st.Id, PieceId = p.Id, Kind = kind, Tier = p.Equipment.Tier });
                }
            }
            // 13 台以上は Lv の上位 12 台 (同じ Lv は工程の並びのまま)
            var order = new List<int>();
            for (int i = 0; i < all.Count; i++) order.Add(i);
            order.Sort((a, b) => all[b].Tier != all[a].Tier ? all[b].Tier.CompareTo(all[a].Tier) : a.CompareTo(b));
            var keep = new HashSet<int>();
            for (int i = 0; i < order.Count && i < MaxUnits; i++) keep.Add(order[i]);
            Hidden = Math.Max(0, all.Count - keep.Count);
            for (int i = 0; i < all.Count; i++) if (keep.Contains(i)) Units.Add(all[i]);
            var rng = new Random(seed);
            int n = Units.Count;
            for (int i = 0; i < n; i++)
            {
                var u = Units[i];
                u.R = Start0 + rng.NextDouble() * (Start1 - Start0);
                u.Ang = (double)i / Math.Max(1, n) * Math.PI * 2 + rng.NextDouble() * 0.5;
                u.Phase = rng.NextDouble() * Math.PI * 2;
                u.Speed = 2.0 + rng.NextDouble() * 1.2;
            }
        }

        public static bool IsSurge(double t)
        {
            foreach (double a in SurgeAt) if (t >= a && t < a + SurgeLen) return true;
            return false;
        }

        public static bool IsWarn(double t)
        {
            foreach (double a in SurgeAt) if (t >= a - WarnLead && t < a) return true;
            return false;
        }

        /// <summary>設備 1 台の引力 (1 秒あたりの半径の減り)。設備ごとに別の波で、大きな引力のあいだは ×1.7。</summary>
        public double PullOf(BlackholeUnit u, double t)
        {
            double w = Math.Pow(Math.Max(0, Math.Sin(t * u.Speed + u.Phase)), 2);
            return (BasePull + SpikePull * w) * (IsSurge(t) ? SurgeK : 1) * PullScale;
        }

        /// <summary>時間を進める。dt が大きいときは 0.05 秒ずつ刻む。</summary>
        public BlackholeEvent Step(double dt)
        {
            var ev = BlackholeEvent.None;
            while (dt > 1e-9 && !Done)
            {
                double h = Math.Min(dt, 0.05);
                ev |= StepOnce(h);
                dt -= h;
            }
            return ev;
        }

        private BlackholeEvent StepOnce(double dt)
        {
            var ev = BlackholeEvent.None;
            double t0 = T;
            T += dt;
            Energy = Math.Min(EnergyMax, Energy + EnergyRegen * dt);
            if (IsWarn(T) && !IsWarn(t0)) ev |= BlackholeEvent.Warn;
            if (IsSurge(T) && !IsSurge(t0)) ev |= BlackholeEvent.Surge;
            if (T >= 17 && T < Duration && (int)Math.Floor(T) > (int)Math.Floor(t0)) ev |= BlackholeEvent.Pip;
            foreach (var u in Units)
            {
                u.R = Math.Min(Cap, u.R - PullOf(u, T) * dt);
                u.Ang += dt * (0.5 + 0.12 / Math.Max(0.1, u.R));
                if (u.Flash > 0) u.Flash = Math.Max(0, u.Flash - dt * 3);
                bool near = u.R < DangerR;
                if (near && !u.Near) ev |= BlackholeEvent.Danger;
                u.Near = near;
                if (u.R < LoseR)
                {
                    u.Lost = true;
                    LostUnit = u;
                    Done = true;
                    return ev | BlackholeEvent.Out;
                }
            }
            if (T >= Duration) { Done = true; Won = true; ev |= BlackholeEvent.Win; }
            return ev;
        }

        /// <summary>中心からの位置 (px) に一番近い設備の番号。<paramref name="scale"/> は半径 1 あたりの px。当たりの外なら -1。</summary>
        public int Nearest(double x, double y, double scale)
        {
            int best = -1;
            double bd = double.MaxValue;
            for (int i = 0; i < Units.Count; i++)
            {
                var u = Units[i];
                double dx = Math.Cos(u.Ang) * u.R * scale - x, dy = Math.Sin(u.Ang) * u.R * scale - y;
                double d = Math.Sqrt(dx * dx + dy * dy);
                if (d < bd) { bd = d; best = i; }
            }
            return bd <= HitPx ? best : -1;
        }

        /// <summary>設備 1 台を外へ弾く。噴射のたまりが無いとき・終わったあとは何も起きない (false)。</summary>
        public bool Thrust(int index)
        {
            if (Done || index < 0 || index >= Units.Count || Energy < 1) return false;
            Energy -= 1;
            var u = Units[index];
            u.R = Math.Min(Cap, u.R + Pulse);
            u.Flash = 1;
            return true;
        }

        /// <summary>一番中心に近い (まだ吸われていない) 設備。無ければ null。</summary>
        public BlackholeUnit Closest()
        {
            BlackholeUnit best = null;
            foreach (var u in Units) if (!u.Lost && (best == null || u.R < best.R)) best = u;
            return best;
        }

        /// <summary>設備の近さ (0〜1)。半径 0.30 で 0、0.13 (アウト) で 1。BGM のゆがみに使う。</summary>
        public double Nearness
        {
            get
            {
                double m = 0;
                foreach (var u in Units)
                    if (!u.Lost) m = Math.Max(m, Math.Max(0, Math.Min(1, (FarR - u.R) / (FarR - LoseR))));
                return m;
            }
        }
    }
}

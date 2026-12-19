using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 停電の発電機のクランク (Issue #237・#250) を指でなぞる 1 回の触り (指を下ろしてから離すまで) の状態。
    /// 角度は「真上が 0・時計回りが正」のラジアン。画面 (Unity 側) は指の位置から角度を求めて渡すだけで、
    /// 向きの決め方・飛んだ動きの無視・回す速さの測り方はここで決める (UnityEngine を使わないのでテストできる)。
    ///
    /// - 触ったときの最初の向きが「正」: <see cref="LineSpecial.BlackoutDecideAngle"/> ぶん動いたところで決まる。決まるまでは数えない
    /// - 向きが決まったあと、同じ触りの中で逆に回すと負の値が返り、電気が減る。その場で行き来しても増えない
    /// - 1 回の動きで <see cref="LineSpecial.BlackoutMaxJump"/> を超えて飛んだ動きは数えない
    /// - 触りなおす (<see cref="Begin"/>) と向きを決めなおす
    /// </summary>
    public sealed class BlackoutCrank
    {
        /// <summary>指が動いてから、回す速さの目安 (<see cref="Speed"/>) を落としはじめるまでの秒数。指が止まっても動きの通知は来ないため。</summary>
        private const double HoldSeconds = 0.18;
        /// <summary>止めたあとに回す速さの目安が落ちていく勢い (1 秒あたり e の −7 乗)。</summary>
        private const double DecayPerSecond = 7;
        /// <summary>回す速さを測る 1 回の動きの最短の時間 (0 割りと、同じ時刻に重なった通知で速さが跳ね上がるのを防ぐ)。</summary>
        private const double MinDt = 0.004;
        /// <summary>回す速さの目安を新しい値へ寄せる割合 (1 回の動きごと。なめらかにするため)。</summary>
        private const double SpeedSmooth = 0.35;

        private double _lastAngle, _acc, _sinceMove;

        /// <summary>指が下りているか。</summary>
        public bool Touching { get; private set; }

        /// <summary>この触りの向き (+1 = 時計回りが正、−1 = 反時計回りが正、0 = まだ決まっていない)。</summary>
        public int Direction { get; private set; }

        /// <summary>回す速さの目安 (ラジアン/秒。なめらかにしてある)。止めると落ちていく。</summary>
        public double Speed { get; private set; }

        /// <summary>電気が逃げる状態か (指が離れている、または回す速さが <see cref="LineSpecial.BlackoutIdleSpeed"/> より遅い)。</summary>
        public bool Idle => !Touching || Speed < LineSpecial.BlackoutIdleSpeed;

        /// <summary>触りはじめ。angle は指の位置の角度。</summary>
        public void Begin(double angle)
        {
            Touching = true;
            _lastAngle = angle;
            Direction = 0;
            _acc = 0;
            _sinceMove = 0;
        }

        /// <summary>
        /// 指が動いた。dt は前の通知からの秒数。数えた角度 (ラジアン) を、触ったときの向きを正にして返す。
        /// 逆に回すと負、向きがまだ決まっていない・飛んだ動きは 0。
        /// </summary>
        public double Move(double angle, double dt)
        {
            if (!Touching) return 0;
            dt = Math.Max(MinDt, dt);
            double d = Wrap(angle - _lastAngle);
            _lastAngle = angle; // 飛んだ動きでも位置は更新する (戻ってきた次の動きを飛びと数えないため)
            _sinceMove = 0;
            if (Math.Abs(d) > LineSpecial.BlackoutMaxJump) return 0;
            Speed += (Math.Abs(d) / dt - Speed) * SpeedSmooth;
            if (Direction == 0)
            {
                _acc += d;
                if (Math.Abs(_acc) <= LineSpecial.BlackoutDecideAngle) return 0;
                Direction = _acc > 0 ? 1 : -1;
                return Math.Abs(_acc); // 向きが決まるまでに動いた分は、決まった向きに回したものとして数える
            }
            return d * Direction;
        }

        /// <summary>指を離した。</summary>
        public void End()
        {
            Touching = false;
        }

        /// <summary>毎フレーム: しばらく動きが来ない・指を離したとき、回す速さの目安を落とす。</summary>
        public void Tick(double dt)
        {
            if (dt <= 0) return;
            _sinceMove += dt;
            if (!Touching || _sinceMove > HoldSeconds) Speed *= Math.Exp(-dt * DecayPerSecond);
        }

        /// <summary>角度の差を −π〜π に収める (真上をまたいでも小さな差になる)。</summary>
        private static double Wrap(double d)
        {
            while (d > Math.PI) d -= 2 * Math.PI;
            while (d < -Math.PI) d += 2 * Math.PI;
            return d;
        }
    }
}

using System;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>停電の前兆と発電機のクランク (Issue #237・#250)。</summary>
    public class BlackoutCrankTests
    {
        private const double TwoPi = 2 * Math.PI;

        private static LineState Active(int powerLevel = 0)
        {
            var s = LineDemo.MidGame(1);
            if (powerLevel > 0) s.FrontierTree["gd_power"] = powerLevel;
            LineSpecial.Start(s, "blackout");
            while (s.SpecialPhase == LineSpecialPhase.Notice) LineSpecial.Advance(s, 1);
            Assert.True(LineSpecial.IsActive(s, "blackout"));
            return s;
        }

        /// <summary>atan2 が返すのと同じ −π〜π の角度にする (真上をまたぐ動きも試せるように)。</summary>
        private static double Angle(double a)
        {
            a %= TwoPi;
            if (a > Math.PI) a -= TwoPi;
            if (a <= -Math.PI) a += TwoPi;
            return a;
        }

        /// <summary>from から rad だけ step ずつなぞる (1 コマ 16ms)。Core が数えた角度の合計を返す。</summary>
        private static double Spin(LineState s, BlackoutCrank c, double from, double rad, double step = 0.1)
        {
            double sum = 0, a = from;
            int n = (int)Math.Round(Math.Abs(rad) / step);
            for (int i = 0; i < n; i++)
            {
                a += Math.Sign(rad) * step;
                double counted = c.Move(Angle(a), 0.016);
                sum += counted;
                if (counted != 0) LineSpecial.BlackoutTurn(s, counted);
            }
            return sum;
        }

        // ================= 前兆 =================

        [Fact]
        public void Omen_SixSeconds_FactoryKeepsRunning_ThenBlackoutStartsAndStops()
        {
            var s = LineDemo.MidGame(1);
            string stage = s.Layout.Stages[0].Id;
            double normal = LineSim.Capacity(s, stage);
            LineSpecial.Start(s, "blackout");
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.True(LineSpecial.IsBlackoutOmen(s));
            Assert.Equal(6, s.SpecialLeft, 6);
            Assert.Equal(normal, LineSim.Capacity(s, stage), 6); // 前兆のあいだは止まらない
            LineSpecial.Advance(s, 5.9);
            Assert.True(LineSpecial.IsBlackoutOmen(s));
            LineSpecial.Advance(s, 0.2);
            Assert.False(LineSpecial.IsBlackoutOmen(s));
            Assert.True(LineSpecial.IsActive(s, "blackout"));
            Assert.Equal(20, s.SpecialLeft, 6);
            Assert.Equal(0, LineSim.Capacity(s, stage));
        }

        // ================= 周数の換算 =================

        [Theory]
        [InlineData(0, 8.0)]
        [InlineData(1, 6.4)]
        [InlineData(2, 4.8)]
        public void Laps_FollowTheReserveLevel_AndOneLapIsOneOverLaps(int level, double laps)
        {
            var s = Active(level);
            Assert.Equal(laps, LineSpecial.BlackoutLapsOf(s), 6);
            Assert.False(LineSpecial.BlackoutTurn(s, TwoPi));
            Assert.Equal(1.0 / laps, s.SpecialScore, 6);
            Assert.Equal(1, LineSpecial.BlackoutLapIndex(s));
        }

        [Fact]
        public void Turning_RequiredLaps_FinishesAtOnce_WithTheSavedSeconds()
        {
            var s = Active(0);
            s.SpecialLeft = 14.63;
            Assert.False(LineSpecial.BlackoutTurn(s, TwoPi * 7.9));
            Assert.True(LineSpecial.BlackoutTurn(s, TwoPi * 0.2));
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
            Assert.Equal("電気が戻った（予備電源で 14.6 秒はやく復旧）", s.LastResult);
            LineSpecial.Advance(s, 1.1); // 戻った直後は 0.55 秒止まったまま、そこから速さが戻る
            Assert.True(LineSim.Capacity(s, s.Layout.Stages[0].Id) > 0);
        }

        [Fact]
        public void TwoLevelsOfReserve_NeedFourPointEightLaps()
        {
            var s = Active(2);
            Assert.False(LineSpecial.BlackoutTurn(s, TwoPi * 4.7));
            Assert.True(LineSpecial.BlackoutTurn(s, TwoPi * 0.2));
        }

        // ================= 向き・逆回し・飛び =================

        [Fact]
        public void FirstTouchDecidesTheDirection_CounterClockwiseWorksToo()
        {
            var s = Active();
            var c = new BlackoutCrank();
            c.Begin(0);
            double sum = Spin(s, c, 0, -TwoPi, 0.1); // 反時計回りで 1 周
            Assert.Equal(-1, c.Direction);
            Assert.Equal(TwoPi, sum, 1);             // 向きをそろえて正の値で数える
            Assert.Equal(1 / 8.0, s.SpecialScore, 1);
        }

        [Fact]
        public void Direction_IsNotDecided_UntilItMovesEnough()
        {
            var s = Active();
            var c = new BlackoutCrank();
            c.Begin(0);
            Assert.Equal(0, c.Move(0.2, 0.016));
            Assert.Equal(0, c.Direction);
            Assert.Equal(0, s.SpecialScore);
            double got = c.Move(0.4, 0.016) + c.Move(0.6, 0.016);
            Assert.Equal(1, c.Direction);
            Assert.Equal(0.6, got, 6); // 決まるまでの分もまとめて数える
        }

        [Fact]
        public void ReverseTurn_InTheSameTouch_TakesTheChargeBack_NotBelowZero()
        {
            var s = Active();
            var c = new BlackoutCrank();
            c.Begin(0);
            Spin(s, c, 0, TwoPi * 2, 0.1);
            double afterForward = s.SpecialScore;
            Assert.True(afterForward > 0.2);
            Spin(s, c, TwoPi * 2, -TwoPi, 0.1);
            Assert.Equal(afterForward - 1 / 8.0, s.SpecialScore, 1);
            Spin(s, c, TwoPi, -TwoPi * 5, 0.1);
            Assert.Equal(0, s.SpecialScore, 6);
        }

        [Fact]
        public void GoingBackAndForth_InPlace_DoesNotAddUp()
        {
            var s = Active();
            var c = new BlackoutCrank();
            c.Begin(0);
            Spin(s, c, 0, 1.0, 0.1); // 向きを決める (1 ラジアン進んだ)
            double basis = s.SpecialScore;
            double a = 1.0;
            for (int i = 0; i < 50; i++)
            {
                Spin(s, c, a, -0.6, 0.1); a -= 0.6;
                Spin(s, c, a, 0.6, 0.1); a += 0.6;
            }
            Assert.Equal(basis, s.SpecialScore, 6);
        }

        [Fact]
        public void TouchingAgain_DecidesTheDirectionAgain()
        {
            var s = Active();
            var c = new BlackoutCrank();
            c.Begin(0);
            Spin(s, c, 0, 1.0);
            Assert.Equal(1, c.Direction);
            c.End();
            c.Begin(0);
            Assert.Equal(0, c.Direction);
            Spin(s, c, 0, -1.0);
            Assert.Equal(-1, c.Direction);
        }

        [Fact]
        public void JumpsOverSixtyNineDegrees_AreNotCounted_ButThePositionIsKept()
        {
            var s = Active();
            var c = new BlackoutCrank();
            c.Begin(0);
            Spin(s, c, 0, 1.0);
            double before = s.SpecialScore;
            for (int i = 0; i < 20; i++) // 反対側へ交互に飛ぶ (つつくだけ)
            {
                Assert.Equal(0, c.Move(Math.PI - 0.1, 0.016));
                Assert.Equal(0, c.Move(0.1, 0.016));
            }
            Assert.Equal(before, s.SpecialScore, 6);
            // 69° (1.2 ラジアン) ちょうどまでは数える。位置は飛んだ先に移っている
            c.Move(2.0, 0.016);
            Assert.Equal(1.1, c.Move(3.1, 0.016), 6);
        }

        [Fact]
        public void TurnsAcrossTheTop_AreSmallSteps()
        {
            var c = new BlackoutCrank();
            c.Begin(Math.PI - 0.05);
            double a = c.Move(-Math.PI + 0.05, 0.016); // 真下をまたぐ 0.1 ラジアン
            double b = c.Move(-Math.PI + 0.55, 0.016);
            Assert.Equal(1, c.Direction);
            Assert.Equal(0.6, a + b, 6);
        }

        [Fact]
        public void BlackoutTurn_OutsideTheBlackout_DoesNothing()
        {
            var s = LineDemo.MidGame(1);
            Assert.False(LineSpecial.BlackoutTurn(s, TwoPi * 20));
            Assert.Equal(0, s.SpecialScore);
        }

        // ================= 逃げ =================

        [Fact]
        public void WhenTheHandIsStill_ThreePercentLeaksPerSecond()
        {
            var s = Active();
            s.SpecialScore = 0.5;
            for (int i = 0; i < 10; i++) LineSpecial.BlackoutLeak(s, 0.1, 0);
            Assert.Equal(0.47, s.SpecialScore, 6);
            LineSpecial.BlackoutLeak(s, 1, 0.79);
            Assert.Equal(0.44, s.SpecialScore, 6);
        }

        [Fact]
        public void WhenTurningFastEnough_NothingLeaks()
        {
            var s = Active();
            s.SpecialScore = 0.5;
            LineSpecial.BlackoutLeak(s, 5, 0.8);
            LineSpecial.BlackoutLeak(s, 5, 6);
            Assert.Equal(0.5, s.SpecialScore, 6);
        }

        [Fact]
        public void Leak_StopsAtZero_AndDoesNothingBeforeTheBlackout()
        {
            var s = Active();
            s.SpecialScore = 0.02;
            LineSpecial.BlackoutLeak(s, 10, 0);
            Assert.Equal(0, s.SpecialScore, 6);
            var calm = LineDemo.MidGame(1);
            calm.SpecialScore = 0.5;
            LineSpecial.BlackoutLeak(calm, 10, 0);
            Assert.Equal(0.5, calm.SpecialScore, 6);
        }

        [Fact]
        public void SpeedMeasure_SlowIsIdle_FastIsNot_AndItFallsAfterStopping()
        {
            var c = new BlackoutCrank();
            Assert.True(c.Idle); // 触っていない
            c.Begin(0);
            double a = 0;
            for (int i = 0; i < 40; i++) { a += 0.008; c.Move(a, 0.016); c.Tick(0.016); } // 0.5 ラジアン/秒
            Assert.True(c.Idle);
            for (int i = 0; i < 40; i++) { a += 0.1; c.Move(Angle(a), 0.016); c.Tick(0.016); } // 6.25 ラジアン/秒
            Assert.False(c.Idle);
            Assert.True(c.Speed > 5);
            for (int i = 0; i < 60; i++) c.Tick(0.016); // 触ったまま止める
            Assert.True(c.Idle);
        }

        // ================= 20 秒 =================

        [Fact]
        public void NotFilledIn20Seconds_RestoresByItself_WithoutBonus()
        {
            var s = Active();
            Assert.False(LineSpecial.BlackoutTurn(s, TwoPi * 3));
            double left = s.SpecialLeft;
            Assert.Equal(20, left, 6);
            for (int i = 0; i < 19; i++) LineSpecial.Advance(s, 1);
            Assert.True(LineSpecial.IsActive(s, "blackout"));
            LineSpecial.Advance(s, 1.1);
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
            Assert.Equal("電気が戻った（20 秒たったので自然に復旧）", s.LastResult);
        }

        // ================= 復旧のあとの速さ =================

        [Fact]
        public void AfterTheRestore_FactoryStaysStopped_ThenRampsBackToFullSpeed()
        {
            var s = Active();
            string stage = s.Layout.Stages[0].Id;
            double normal = LineSim.Capacity(LineDemo.MidGame(1), stage);
            Assert.True(LineSpecial.BlackoutTurn(s, TwoPi * 8));
            Assert.Equal(0, LineSim.Capacity(s, stage));            // 0.00 秒: まだ止まったまま
            LineSpecial.Advance(s, 0.5);
            Assert.Equal(0, LineSim.Capacity(s, stage));            // 0.50 秒
            LineSpecial.Advance(s, 0.30);                           // 0.80 秒: (0.80−0.55)/0.5 = 半分
            Assert.Equal(normal * 0.5, LineSim.Capacity(s, stage), 6);
            LineSpecial.Advance(s, 0.30);                           // 1.10 秒: 元の速さ
            Assert.Equal(normal, LineSim.Capacity(s, stage), 6);
        }

        [Fact]
        public void NaturalRestore_RampsTheSameWay_AndAFreshStateHasNoRamp()
        {
            var fresh = LineDemo.MidGame(1);
            Assert.Equal(1.0, LineSpecial.BlackoutRestoreFactor(fresh));
            var s = Active();
            LineSpecial.Advance(s, 20.5);
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
            Assert.Equal(0, LineSpecial.BlackoutRestoreFactor(s));
            LineSpecial.Advance(s, 1.1);
            Assert.Equal(1.0, LineSpecial.BlackoutRestoreFactor(s), 6);
        }
    }
}

using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>倍速 (×1 / ×2 / ×4 / ×8。Issue #191: 最初から使える)。</summary>
    public class LineSpeedTests
    {
        [Fact]
        public void UnlockedFromTheFirstPlay()
        {
            var s = LineState.NewGame();
            Assert.True(LineSpeed.Unlocked(s));
            Assert.Equal(8, LineSpeed.Factor(s, 8));
            Assert.Equal(1, LineSpeed.Factor(null, 8));
        }

        [Fact]
        public void ButtonCyclesThroughOneTwoFourEight()
        {
            Assert.Equal(2, LineSpeed.Next(1));
            Assert.Equal(4, LineSpeed.Next(2));
            Assert.Equal(8, LineSpeed.Next(4));
            Assert.Equal(1, LineSpeed.Next(8));
            Assert.Equal(LineSpeed.Max, LineSpeed.Steps[LineSpeed.Steps.Length - 1]);
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(-5, 1)]
        [InlineData(3, 2)]
        [InlineData(7, 4)]
        [InlineData(99, 8)]
        public void StrangeValuesAreRoundedDown(int want, int got)
        {
            Assert.Equal(got, LineSpeed.Clamp(want));
            Assert.Equal(got, LineSpeed.Factor(LineState.NewGame(), want));
        }

        [Theory]
        [InlineData(2)]
        [InlineData(8)]
        public void FastSpeedRunsTheFactoryAndOxygenTogether(int x)
        {
            // 倍速 = 同じ1秒でゲームの時間を x 秒ぶん進める。工場が作る量と酸素の減りは、ふつうの速さの x 秒と同じ
            var a = LineState.NewGame();
            var b = LineState.NewGame();
            for (int i = 0; i < 50; i++)
            {
                for (int k = 0; k < x; k++) LineSim.Tick(a, 0.1);
                LineOxygen.Tick(a, 0.1 * x, false);
            }
            for (int i = 0; i < 50 * x; i++)
            {
                LineSim.Tick(b, 0.1);
                LineOxygen.Tick(b, 0.1, false);
            }
            Assert.Equal(b.OxygenLeft, a.OxygenLeft, 6);
            Assert.Equal(b.Earned, a.Earned, 6);
            Assert.Equal(b.PlaySeconds, a.PlaySeconds, 6);
        }
    }
}

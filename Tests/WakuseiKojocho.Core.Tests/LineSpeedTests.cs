using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>倍速 (×2): 1回遊び終えたら (脱出・酸素切れでやり直し) 使える。</summary>
    public class LineSpeedTests
    {
        [Fact]
        public void LockedOnTheFirstPlay()
        {
            var s = LineState.NewGame();
            Assert.False(LineSpeed.Unlocked(s));
            Assert.Equal(1, LineSpeed.Factor(s, true));
            Assert.Equal(1, LineSpeed.Factor(null, true));
        }

        [Fact]
        public void UnlockedAfterClearingAPlanet()
        {
            var s = LineState.NewGame();
            s.Earned = s.Layout.ShipRequirement;
            var n = LineEscape.Escape(s);
            Assert.NotNull(n);
            Assert.True(LineSpeed.Unlocked(n));
            Assert.Equal(LineSpeed.Fast, LineSpeed.Factor(n, true));
            Assert.Equal(1, LineSpeed.Factor(n, false));
        }

        [Fact]
        public void UnlockedAfterRunningOutOfOxygen()
        {
            var s = LineState.NewGame();
            s.OxygenLeft = 0;
            Assert.False(LineSpeed.Unlocked(s)); // 尽きただけでは、まだ (やり直したら)
            var n = LineOxygen.Retry(s);
            Assert.NotNull(n);
            Assert.True(LineSpeed.Unlocked(n));
        }

        [Fact]
        public void StaysUnlockedInANewRunAndAfterSaving()
        {
            var s = LineState.NewGame();
            s.Retries = 1;
            var n = LineRun.Abandon(s, 7);
            Assert.True(LineSpeed.Unlocked(n));
            var back = LineSave.FromData(LineSave.ToData(n, 0));
            Assert.True(LineSpeed.Unlocked(back));
        }

        [Fact]
        public void DoubleSpeedRunsTheFactoryAndOxygenTogether()
        {
            // 倍速 = 同じ1秒でゲームの時間を2秒ぶん進める。工場が作る量と酸素の減りは、ふつうの速さの2秒と同じ
            var a = LineState.NewGame();
            var b = LineState.NewGame();
            for (int i = 0; i < 100; i++)
            {
                LineSim.Tick(a, 0.1); LineSim.Tick(a, 0.1);
                LineOxygen.Tick(a, 0.2, false);
            }
            for (int i = 0; i < 200; i++)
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

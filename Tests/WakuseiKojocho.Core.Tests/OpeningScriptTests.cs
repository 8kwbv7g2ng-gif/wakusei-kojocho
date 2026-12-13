using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>オープニングムービーの時刻表と 2 段階のスキップ (モック Tools/design-mock-opening)。</summary>
    public class OpeningScriptTests
    {
        [Fact]
        public void ScenesFollowTheMockTimeline()
        {
            Assert.Equal(8, OpeningScript.SceneCount);
            Assert.Equal(0, OpeningScript.SceneAt(0f));
            Assert.Equal(1, OpeningScript.SceneAt(3f));
            Assert.Equal(4, OpeningScript.SceneAt(18.9f));
            Assert.Equal(5, OpeningScript.SceneAt(19f));
            Assert.Equal(7, OpeningScript.SceneAt(29.99f));
            Assert.Equal(30f, OpeningScript.SceneEnd(7));
            // 重なりの 0.25 秒: 前の場面が消え、次の場面が出る
            Assert.Equal(1f, OpeningScript.SceneAlpha(0, 0f));
            Assert.Equal(0.5f, OpeningScript.SceneAlpha(0, 3.125f), 3);
            Assert.Equal(0.5f, OpeningScript.SceneAlpha(1, 3.125f), 3);
            Assert.Equal(0f, OpeningScript.SceneAlpha(0, 3.3f));
            Assert.Equal(1f, OpeningScript.SceneAlpha(7, 30f));
        }

        [Fact]
        public void NumbersOnScreenMatchTheMock()
        {
            Assert.Equal("5:00", OpeningScript.Clock(OpeningScript.WakeOxygen(8f)));
            Assert.Equal("4:59", OpeningScript.Clock(OpeningScript.WakeOxygen(9.5f)));
            Assert.Equal(0, OpeningScript.ShipPercent(19f));
            Assert.Equal(18, OpeningScript.ShipPercent(20f));
            Assert.Equal(100, OpeningScript.ShipPercent(24.6f));
            Assert.Equal("4:12", OpeningScript.Clock(OpeningScript.RushOxygen(19f)));
            Assert.Equal("0:59", OpeningScript.Clock(OpeningScript.RushOxygen(24.5f)));
            Assert.Equal("0:00", OpeningScript.Clock(-5f));
            Assert.Equal("", OpeningScript.Countdown(24.9f));
            Assert.Equal("3", OpeningScript.Countdown(25f));
            Assert.Equal("2", OpeningScript.Countdown(25.7f));
            Assert.Equal("1", OpeningScript.Countdown(27f));
            Assert.Equal("", OpeningScript.Countdown(27.1f));
            Assert.Equal(25.7f, OpeningScript.CountdownSince(26f));
        }

        [Fact]
        public void SkipNeedsTwoTapsWhileTheHintIsShown()
        {
            var k = new OpeningSkip();
            Assert.False(k.Shown(0f));
            Assert.False(k.Tap(1f));          // 1 回目: 「スキップ」を出すだけ
            Assert.True(k.Shown(2f));
            Assert.True(k.Tap(3.5f));         // 出ている間の 2 回目で飛ばす
        }

        [Fact]
        public void SkipHintExpiresSoASingleStrayTapNeverSkips()
        {
            var k = new OpeningSkip();
            Assert.False(k.Tap(1f));
            Assert.False(k.Shown(1f + OpeningSkip.HintSeconds));
            Assert.False(k.Tap(5f));          // 消えたあとのタップはまた 1 回目
            Assert.True(k.Shown(5.1f));
            Assert.True(k.Tap(6f));
        }
    }
}

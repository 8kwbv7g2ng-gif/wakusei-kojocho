using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>設定の値と数値の表記 (Issue #60)。</summary>
    public class GameSettingsTests
    {
        [Theory]
        [InlineData(0, "0")]
        [InlineData(7.46, "7.5")]
        [InlineData(42.4, "42")]
        [InlineData(949.9, "949")]
        [InlineData(9999, "9,999")]
        [InlineData(12000, "1.2万")]
        [InlineData(12345, "1.23万")]
        [InlineData(123456, "12.3万")]
        [InlineData(1234567, "123万")]
        [InlineData(99999999, "9999万")]
        [InlineData(120000000, "1.2億")]
        [InlineData(-12000, "-1.2万")]
        public void ManStyle(double v, string text) => Assert.Equal(text, LineNumbers.Format(v, NumberStyle.Man));

        [Theory]
        [InlineData(7.46, "7.5")]
        [InlineData(949.9, "949")]
        [InlineData(12000, "12,000")]
        [InlineData(1234567.8, "1,234,567")]
        public void CommaStyle(double v, string text) => Assert.Equal(text, LineNumbers.Format(v, NumberStyle.Comma));

        [Fact]
        public void BrokenNumbersShowZero()
        {
            Assert.Equal("0", LineNumbers.Format(double.NaN, NumberStyle.Man));
            Assert.Equal("0", LineNumbers.Format(double.PositiveInfinity, NumberStyle.Comma));
        }

        [Fact]
        public void SavedValuesAreChecked()
        {
            Assert.Equal(SettingsCategory.Game, GameSettings.Category(-1));
            Assert.Equal(SettingsCategory.Game, GameSettings.Category(9));
            Assert.Equal(SettingsCategory.Screen, GameSettings.Category(1));
            Assert.Equal(SettingsCategory.Data, GameSettings.Category(3));
            Assert.Equal(NumberStyle.Man, GameSettings.Numbers(-1));
            Assert.Equal(NumberStyle.Comma, GameSettings.Numbers(1));
            Assert.Equal("01", GameSettings.Bgm("05"));
        }

        [Fact]
        public void MotionFollowsTheDeviceUntilChosen()
        {
            Assert.Equal(MotionLevel.Reduced, GameSettings.Motion(-1, systemPrefersReduced: true));
            Assert.Equal(MotionLevel.Standard, GameSettings.Motion(-1, systemPrefersReduced: false));
            Assert.Equal(MotionLevel.Standard, GameSettings.Motion(0, systemPrefersReduced: true));
            Assert.Equal(MotionLevel.Reduced, GameSettings.Motion(1, systemPrefersReduced: false));
        }
    
        [Fact]
        public void NewSettingsHaveSafeDefaults()
        {
            Assert.Equal(ShopCountdown.Three, GameSettings.Countdown(-1));
            Assert.Equal(3, GameSettings.CountdownSeconds(GameSettings.Countdown(0)));
            Assert.Equal(1, GameSettings.CountdownSeconds(GameSettings.Countdown(1)));
            Assert.Equal(0, GameSettings.CountdownSeconds(GameSettings.Countdown(2)));
            Assert.Equal(ShakeLevel.Normal, GameSettings.Shake(7));
            Assert.Equal(0f, GameSettings.ShakeScale(ShakeLevel.Normal, reducedMotion: true));
            Assert.Equal(0f, GameSettings.ShakeScale(ShakeLevel.Off, false));
            Assert.True(GameSettings.ShakeScale(ShakeLevel.Weak, false) < 1f);
            Assert.True(GameSettings.FlashScale(FlashLevel.Normal, reducedMotion: true) < 1f);
            Assert.Equal(TextSize.Normal, GameSettings.Text(-1));
            Assert.Equal(60, GameSettings.FrameRate(-1));
            Assert.Equal(30, GameSettings.FrameRate(30));
            Assert.Equal(VibrationLevel.Weak, GameSettings.Vibration(-1));
            Assert.Equal(0, GameSettings.VibrateMs(VibrationLevel.Off, true));
            Assert.True(GameSettings.VibrateMs(VibrationLevel.Strong, false) > GameSettings.VibrateMs(VibrationLevel.Weak, false));
            Assert.True(GameSettings.Flag(-1, true));
            Assert.False(GameSettings.Flag(0, true));
        }
}
}

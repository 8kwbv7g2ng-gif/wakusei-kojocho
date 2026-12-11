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
            Assert.Equal(SettingsCategory.Sound, GameSettings.Category(-1));
            Assert.Equal(SettingsCategory.Sound, GameSettings.Category(9));
            Assert.Equal(SettingsCategory.Video, GameSettings.Category(1));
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
    }
}

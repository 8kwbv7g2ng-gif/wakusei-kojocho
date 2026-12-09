using System.Linq;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>惑星の命名 (フェーズ1): 既定の名前・付けた名前・空で戻す・脱出しても残る・スロット一覧の表示。</summary>
    public class PlanetNameTests
    {
        [Fact]
        public void DefaultName_UntilNamed_ThenCustomName()
        {
            var s = new GameState();
            Assert.Equal("プロメテウス", PlanetSetup.DisplayName(s));
            Assert.Equal("わが家", PlanetSetup.SetCustomName(s, 0, "  わが家 "));
            Assert.Equal("わが家", PlanetSetup.DisplayName(s));
            Assert.Equal("グレイシア", PlanetSetup.DisplayName(s, 1));
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData(null)]
        [InlineData("プロメテウス")]
        public void EmptyOrDefault_RevertsToDefaultName(string input)
        {
            var s = new GameState();
            PlanetSetup.SetCustomName(s, 0, "わが家");
            Assert.Equal("プロメテウス", PlanetSetup.SetCustomName(s, 0, input));
            Assert.False(s.CustomPlanetNames.ContainsKey(0));
        }

        [Fact]
        public void Sanitize_StripsTagsAndControls_AndLimitsLength()
        {
            Assert.Equal("bあいう/b", PlanetSetup.SanitizeName("<b>あい\nう</b>"));
            Assert.Equal(PlanetSetup.MaxCustomNameLength, PlanetSetup.SanitizeName(new string('星', 30)).Length);
            // サロゲートペア (絵文字) の途中では切らない
            string cut = PlanetSetup.SanitizeName(string.Concat(Enumerable.Repeat("🪐", 20)));
            Assert.Equal(PlanetSetup.MaxCustomNameLength * 2, cut.Length);
            Assert.False(char.IsHighSurrogate(cut[cut.Length - 1]));
        }

        [Fact]
        public void Names_SurviveEscape_AndArePerPlanet()
        {
            var s = new GameState();
            PlanetSetup.SetCustomName(s, 0, "はじまり");
            s.PlanetIndex = 1; // 脱出で惑星が進んだのと同じ (名前の辞書は脱出で消さない)
            Assert.Equal("グレイシア", PlanetSetup.DisplayName(s));
            PlanetSetup.SetCustomName(s, 1, "こおり");
            Assert.Equal("こおり", PlanetSetup.DisplayName(s));
            Assert.Equal("はじまり", PlanetSetup.DisplayName(s, 0));
            Assert.Equal("こおり", PlanetSetup.DisplayName(s.Clone()));
        }

        [Fact]
        public void SlotSummary_ShowsCustomName()
        {
            var s = new GameState();
            PlanetSetup.SetCustomName(s, 0, "わが家");
            var sum = SlotSummary.Of(1, s, 0);
            Assert.Contains("惑星0 わが家", sum.Headline());
            Assert.Contains("惑星0 わが家", sum.Brief());
            Assert.Contains("惑星0 プロメテウス", SlotSummary.Of(2, new GameState(), 0).Headline());
        }
    }
}

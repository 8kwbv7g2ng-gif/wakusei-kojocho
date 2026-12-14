using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>脱出演出の差し替えパートの Id (Issue #182)。惑星の定義に Id があり、知らない Id でも壊れないこと。</summary>
    public class LineEscapeThemesTests
    {
        [Fact]
        public void EveryPlanetHasItsOwnKnownTheme()
        {
            var ids = LineLayouts.PlanetOrder.Select(l => l.EscapeThemeId).ToList();
            Assert.All(ids, id => Assert.Contains(id, LineEscapeThemes.All));
            Assert.All(ids, id => Assert.NotEqual(LineEscapeThemes.Default, id));
            Assert.Equal(ids.Count, ids.Distinct().Count());
        }

        [Fact]
        public void PlanetsUseTheProposedThemes()
        {
            Assert.Equal(
                new[] { LineEscapeThemes.Dawn, LineEscapeThemes.Aurora, LineEscapeThemes.Eruption, LineEscapeThemes.Storm, LineEscapeThemes.Blossom },
                Enumerable.Range(0, 5).Select(LineEscapeThemes.ForPlanet));
        }

        [Fact]
        public void SecondLapRepeatsTheSameThemes()
        {
            for (int i = 0; i < 5; i++)
                Assert.Equal(LineEscapeThemes.ForPlanet(i), LineEscapeThemes.ForPlanet(i + 5));
            Assert.Equal(LineEscapeThemes.ForPlanet(0), LineEscapeThemes.ForPlanet(-3));
        }

        [Fact]
        public void UnknownOrEmptyIdFallsBackToDefault()
        {
            Assert.Equal(LineEscapeThemes.Default, LineEscapeThemes.Normalize(null));
            Assert.Equal(LineEscapeThemes.Default, LineEscapeThemes.Normalize(""));
            Assert.Equal(LineEscapeThemes.Default, LineEscapeThemes.Normalize("sandstorm"));
            Assert.Equal(LineEscapeThemes.Storm, LineEscapeThemes.Normalize("storm"));
            // 試験用の工場は差し替えなし
            Assert.Equal(LineEscapeThemes.Default, LineLayouts.Sample.EscapeThemeId);
        }
    }
}

using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>脱出後の星図 (Issue #182)。線・記録・惑星の見え方・★の条件。</summary>
    public class LineStarmapTests
    {
        [Fact]
        public void FirstEscapeDrawsTheFirstEdgeWithNoRecord()
        {
            var m = new LineStarmap(0, 0);
            Assert.Equal(1, m.To);
            Assert.Equal(0, m.Edge);
            Assert.Equal(1, m.Lap);
            Assert.Equal(0, m.Records);
            Assert.False(m.ClosesLoop);
            Assert.False(m.FirstStar);
            Assert.True(m.Reveals);
            Assert.Equal(StarmapPlanetState.Current, m.Planet(0, false));
            Assert.Equal(StarmapPlanetState.Fog, m.Planet(1, false));
            Assert.Equal(StarmapPlanetState.Own, m.Planet(0, true));
            Assert.Equal(StarmapPlanetState.Current, m.Planet(1, true));
            Assert.Equal(StarmapPlanetState.Fog, m.Planet(2, true));
            Assert.Equal(0, m.PreviewEdge(false));
            Assert.Equal(1, m.PreviewEdge(true));
            Assert.Equal("つながった線 1 / 5", m.Caption);
            Assert.Equal("プロメテウス → ？？？", m.Heading(false));
            Assert.Equal("プロメテウス → グレイシア", m.Heading(true));
        }

        [Fact]
        public void FifthEscapeClosesTheLoopAndGivesStarsOnlyTheFirstTime()
        {
            var first = new LineStarmap(4, 4);
            Assert.True(first.ClosesLoop);
            Assert.True(first.FirstStar);
            Assert.False(first.Reveals);
            Assert.Equal(-1, first.PreviewEdge(true));
            Assert.Equal("1周つながった", first.LoopText);
            for (int p = 1; p < 5; p++) Assert.Equal(StarmapPlanetState.Own, first.Planet(p, true));
            Assert.Equal(StarmapPlanetState.Current, first.Planet(0, true));

            // 記録を残したままやり直して、もう一度エリュシオンから脱出: 輪は閉じるが★は出さない
            var again = new LineStarmap(4, 5);
            Assert.True(again.ClosesLoop);
            Assert.False(again.FirstStar);

            // 2 周目の輪が閉じる回も★なし
            var lap2 = new LineStarmap(9, 9);
            Assert.True(lap2.ClosesLoop);
            Assert.False(lap2.FirstStar);
            Assert.Equal("2周つながった", lap2.LoopText);
        }

        [Fact]
        public void SecondLapKeepsTheFirstLoopAsRecord()
        {
            var m = new LineStarmap(5, 5);
            Assert.Equal(2, m.Lap);
            Assert.Equal(0, m.Edge);
            Assert.Equal(5, m.Records);
            Assert.Equal(-1, m.PreviewEdge(false));
            Assert.False(m.Reveals);
            Assert.Equal(StarmapPlanetState.Record, m.Planet(3, true));
            Assert.Equal(StarmapPlanetState.Own, m.Planet(0, true));
            Assert.Equal(StarmapPlanetState.Current, m.Planet(1, true));
            Assert.Equal("2周目　つながった線 1 / 5", m.Caption);
        }

        [Fact]
        public void RestartAfterOxygenOutKeepsTheFarthestAsRecord()
        {
            // 案B: 前のランで惑星 3 まで行ってから、惑星 0 からやり直した最初の脱出
            var m = new LineStarmap(0, 3);
            Assert.Equal(3, m.Records);
            Assert.True(m.EdgeRecord(2));
            Assert.False(m.EdgeRecord(3));
            Assert.Equal(StarmapPlanetState.Record, m.Planet(2, true));
            Assert.Equal(StarmapPlanetState.Record, m.Planet(3, true));
            Assert.Equal(StarmapPlanetState.Fog, m.Planet(4, true));
            Assert.False(m.Reveals); // 惑星 1 は記録で知っている
            Assert.Equal(-1, m.PreviewEdge(false)); // 線 0 は記録にある
            Assert.Equal("プロメテウス → グレイシア", m.Heading(false));

            // 記録の先へ出た回は「？」から出る
            var past = new LineStarmap(3, 3);
            Assert.True(past.Reveals);
            Assert.Equal(3, past.PreviewEdge(false));
        }

        [Fact]
        public void BeforeReadsTheStateBeforeEscaping()
        {
            var s = LineState.NewGame(2);
            s.BestPlanet = 4;
            var m = LineStarmap.Before(s);
            Assert.Equal(2, m.From);
            Assert.Equal(4, m.Records);
        }
    }
}

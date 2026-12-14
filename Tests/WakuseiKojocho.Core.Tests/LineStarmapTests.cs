using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>脱出後の星図 (Issue #182 C1)。線の本数・輪が閉じる回・★を出す回。</summary>
    public class LineStarmapTests
    {
        [Theory]
        [InlineData(0, 1, false)]
        [InlineData(1, 2, false)]
        [InlineData(2, 3, false)]
        [InlineData(3, 4, false)]
        [InlineData(4, 5, true)]
        public void FirstLapDrawsOneLinePerEscapeAndClosesAtTheFifth(int from, int lines, bool ring)
        {
            var v = LineStarmap.Describe(from, from);
            Assert.Equal(from + 1, v.To);
            Assert.Equal(1, v.Lap);
            Assert.Equal(lines, v.LinesDrawn);
            Assert.Equal(ring, v.RingCloses);
            Assert.Equal(ring, v.FirstRing); // 初めてエリュシオンから脱出した回だけ ★
        }

        [Fact]
        public void SecondLapRepeatsWithoutStar()
        {
            var v = LineStarmap.Describe(5, 5);
            Assert.Equal(2, v.Lap);
            Assert.Equal(1, v.LinesDrawn);
            Assert.Equal(5, v.RecordLines); // 1 周目の輪は記録として残る
            var ring = LineStarmap.Describe(9, 9);
            Assert.True(ring.RingCloses);
            Assert.False(ring.FirstRing); // 2 周目の輪に ★ は出さない
        }

        [Fact]
        public void RestartedRunAfterReachingTheEndIsNotAFirstRing()
        {
            // 前のランでエリュシオンの先 (惑星5) まで行った記録があれば、やり直しの途中の輪に ★ は出さない
            var v = LineStarmap.Describe(4, 5);
            Assert.True(v.RingCloses);
            Assert.False(v.FirstRing);
        }

        [Fact]
        public void RecordFollowsTheFarthestPlanet()
        {
            var v = LineStarmap.Describe(1, 3); // 今は惑星1 だが、前のランで惑星3 まで行った
            Assert.Equal(3, v.RecordLines);
            Assert.Equal(4, v.RecordPlanets);
            Assert.Equal(5, LineStarmap.Describe(0, 12).RecordLines); // 最大 5
            Assert.Equal(5, LineStarmap.Describe(0, 12).RecordPlanets);
        }

        [Fact]
        public void DescribeFromStateUsesPlanetAndBestPlanet()
        {
            var s = LineState.NewGame(4);
            var v = LineStarmap.Describe(s);
            Assert.Equal(4, v.From);
            Assert.True(v.FirstRing);
            s.BestPlanet = 7;
            Assert.False(LineStarmap.Describe(s).FirstRing);
        }
    }
}

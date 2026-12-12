using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>天気 (Issue #82) と設備の障害 (Issue #83)。</summary>
    public class LineWeatherFaultTests
    {
        private static LineState At(int planet, double left)
        {
            var s = LineState.NewGame(planet);
            s.OxygenLeft = left;
            return s;
        }

        [Fact]
        public void ScheduleCoversTheWholeOxygenAndAlternates()
        {
            for (int p = 0; p < 4; p++)
            {
                var spans = LineEvents.Schedule(LineState.NewGame(p));
                Assert.Equal(LineOxygen.Full, spans[0].Start);
                Assert.Equal(LineWeather.Clear, spans[0].Weather);
                Assert.Equal(0, spans[^1].End, 6);
                for (int i = 1; i < spans.Count; i++)
                {
                    Assert.Equal(spans[i - 1].End, spans[i].Start, 6);
                    // 晴れと悪天候がかわるがわる
                    Assert.NotEqual(spans[i - 1].Weather == LineWeather.Clear, spans[i].Weather == LineWeather.Clear);
                }
                Assert.Contains(spans, x => x.Weather != LineWeather.Clear);
            }
        }

        [Fact]
        public void FirstPlanetStartsCalmAndScheduleIsDeterministic()
        {
            var a = LineEvents.Schedule(LineState.NewGame(0));
            Assert.Equal(LineOxygen.Full - LineEvents.TutorialCalm, a[0].End, 6);
            var b = LineEvents.Schedule(LineState.NewGame(0));
            Assert.Equal(a.Select(x => (x.Start, x.Weather)), b.Select(x => (x.Start, x.Weather)));
            var retry = LineState.NewGame(0);
            retry.Retries = 1;
            Assert.NotEqual(a.Select(x => x.Weather), LineEvents.Schedule(retry).Select(x => x.Weather));
        }

        [Fact]
        public void BadWeatherSlowsOnlyItsStages_AndPassesByItself()
        {
            var s = At(0, 600);
            var bad = LineEvents.Schedule(s).First(x => x.Weather == LineWeather.Sandstorm || x.Weather == LineWeather.MagStorm
                                                        || x.Weather == LineWeather.AcidRain || x.Weather == LineWeather.ColdSnap);
            double clearCap = LineSim.Capacity(s, "Mine");
            s.OxygenLeft = bad.Start - 1;
            Assert.Equal(bad.Weather, LineEvents.Weather(s));
            double expectMine = LineEvents.WeatherMultiplier(bad.Weather, FacilityKind.Miner);
            Assert.Equal(clearCap * expectMine, LineSim.Capacity(s, "Mine"), 6);
            Assert.Equal(bad.Start - 1 - bad.End, LineEvents.WeatherSecondsLeft(s), 6);
            Assert.InRange(bad.Start - bad.End, LineEvents.BadMin - 1e-6, LineEvents.BadMax + 1e-6);
            s.OxygenLeft = bad.End - 1; // 時間がたてば晴れる
            Assert.Equal(LineWeather.Clear, LineEvents.Weather(s));
            Assert.Equal(clearCap, LineSim.Capacity(s, "Mine"), 6);
        }

        [Fact]
        public void WeatherEffectsMatchTheDesign()
        {
            Assert.Equal(0.6, LineEvents.WeatherMultiplier(LineWeather.Sandstorm, FacilityKind.Miner));
            Assert.Equal(1.0, LineEvents.WeatherMultiplier(LineWeather.Sandstorm, FacilityKind.Smelter));
            Assert.Equal(0.7, LineEvents.WeatherMultiplier(LineWeather.AcidRain, FacilityKind.Smelter));
            Assert.Equal(0.7, LineEvents.WeatherMultiplier(LineWeather.AcidRain, FacilityKind.Port));
            Assert.Equal(0.6, LineEvents.WeatherMultiplier(LineWeather.MagStorm, FacilityKind.Processor));
            Assert.Equal(0.6, LineEvents.WeatherMultiplier(LineWeather.MagStorm, FacilityKind.Assembler));
            Assert.Equal(0.8, LineEvents.WeatherMultiplier(LineWeather.ColdSnap, FacilityKind.Port));
            Assert.Equal(1.0, LineEvents.WeatherMultiplier(LineWeather.Clear, FacilityKind.Miner));
        }

        [Fact]
        public void TickAnnouncesWeatherChangeOnce()
        {
            var s = At(0, 600);
            var spans = LineEvents.Schedule(s);
            Assert.Equal(LineEventFlags.None, LineEvents.Tick(s, 0.1) & LineEventFlags.WeatherChanged);
            s.OxygenLeft = spans[1].Start - 1;
            Assert.True((LineEvents.Tick(s, 0.1) & LineEventFlags.WeatherChanged) != 0);
            Assert.Equal(LineEventFlags.None, LineEvents.Tick(s, 0.1) & LineEventFlags.WeatherChanged);
            s.OxygenLeft = spans[2].Start - 1; // 晴れに戻ったことも知らせる
            Assert.True((LineEvents.Tick(s, 0.1) & LineEventFlags.WeatherChanged) != 0);
            Assert.Equal(LineWeather.Clear, LineEvents.Weather(s));
        }

        [Fact]
        public void FaultHalvesOneStageUntilItEnds()
        {
            var s = At(0, 600);
            double cap = LineSim.Capacity(s, "Smelt");
            LineEvents.StartFault(s, "Smelt", LineFaultKind.Overheat);
            Assert.True(LineEvents.HasFault(s));
            Assert.Equal(cap * 0.5, LineSim.Capacity(s, "Smelt"), 6);
            Assert.Equal(LineEvents.FaultNaturalSeconds, s.FaultLeft, 6);
            Assert.True(LineEvents.EndFault(s));
            Assert.False(LineEvents.HasFault(s));
            Assert.Equal(cap, LineSim.Capacity(s, "Smelt"), 6);
            Assert.True(s.FaultNextAt < s.OxygenLeft);
        }

        [Fact]
        public void FaultStartsOnScheduleAndRecoversByItself()
        {
            var s = At(1, 600);
            Assert.True(s.FaultNextAt > 0 && s.FaultNextAt < 600);
            s.OxygenLeft = s.FaultNextAt + 1;
            Assert.Equal(LineEventFlags.None, LineEvents.Tick(s, 0.1) & LineEventFlags.FaultStarted);
            s.OxygenLeft = s.FaultNextAt - 1;
            Assert.True((LineEvents.Tick(s, 0.1) & LineEventFlags.FaultStarted) != 0);
            Assert.NotNull(s.Layout.Get(s.FaultStage));
            var r = LineEvents.Tick(s, LineEvents.FaultNaturalSeconds + 1);
            Assert.True((r & LineEventFlags.FaultRecovered) != 0);
            Assert.False(LineEvents.HasFault(s));
        }

        [Fact]
        public void NoFaultNearTheEndOrAfterTheShipIsDone()
        {
            var s = At(1, 20);
            s.FaultNextAt = 100;
            Assert.Equal(LineEventFlags.None, LineEvents.Tick(s, 0.1) & LineEventFlags.FaultStarted);
            var done = At(1, 300);
            done.FaultNextAt = 400;
            done.Earned = done.ShipNeed;
            Assert.Equal(LineEventFlags.None, LineEvents.Tick(done, 0.1) & LineEventFlags.FaultStarted);
        }

        [Fact]
        public void SaveKeepsWeatherAndFault_AndOldSavesPlan()
        {
            var s = At(1, 400);
            string stage = s.Layout.Stages[1].Id;
            LineEvents.StartFault(s, stage, LineFaultKind.Short);
            s.FaultLeft = 33.0 / 90 * LineEvents.FaultNaturalSeconds;
            s.WeatherSeen = 2;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(stage, back.FaultStage);
            Assert.Equal(LineFaultKind.Short, back.FaultKind);
            Assert.Equal(33.0 / 90 * LineEvents.FaultNaturalSeconds, back.FaultLeft, 6);
            Assert.Equal(2, back.WeatherSeen);
            Assert.Equal(s.FaultCount, back.FaultCount);

            var old = LineSave.FromData(new LineSaveData { version = 7, oxygenLeft = 300 });
            Assert.False(LineEvents.HasFault(old));
            Assert.True(old.FaultNextAt <= old.OxygenLeft);
            Assert.Equal(LineEvents.SpanIndex(old), old.WeatherSeen);
        }

        [Fact]
        public void RetryReplansEvents()
        {
            var s = At(1, 0);
            LineEvents.StartFault(s, s.Layout.Stages[1].Id, LineFaultKind.Jam);
            var n = LineOxygen.Retry(s);
            Assert.False(LineEvents.HasFault(n));
            Assert.Equal(0, n.WeatherSeen);
            Assert.True(n.FaultNextAt > 0);
        }
    }
}

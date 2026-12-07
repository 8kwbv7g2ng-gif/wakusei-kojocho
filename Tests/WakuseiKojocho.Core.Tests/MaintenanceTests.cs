using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>整備 (レビュー第4弾: 1タップ満タン、オンラインで減らない、効率は 1.0 まで)。</summary>
    public class MaintenanceTests
    {
        [Fact]
        public void OneTap_FillsToCap()
        {
            var s = TestWorld.Empty();
            int cell = TestWorld.PortAndMiner(s);

            Assert.True(FactorySim.MaintainFacility(s, cell));
            Assert.Equal(FrontierTree.MaintenanceCap(s), s.Facilities[cell].MaintainedSecondsLeft);
            Assert.Equal(8 * 3600.0, FrontierTree.MaintenanceCap(s));
            Assert.False(FactorySim.MaintainFacility(s, cell)); // 満タンなら何もしない
        }

        [Fact]
        public void Cap_GrowsWithTree()
        {
            var s = TestWorld.Empty();
            int cell = TestWorld.PortAndMiner(s);
            s.FrontierUpgrades["maintenance_duration"] = 2;

            FactorySim.MaintainFacility(s, cell);

            Assert.Equal(12 * 3600.0, s.Facilities[cell].MaintainedSecondsLeft);
        }

        [Fact]
        public void BeltsAndPortsCannotBeMaintained()
        {
            var s = TestWorld.Empty();
            int port = TestWorld.Place(s, 0, 0, FacilityKind.Port);
            int belt = TestWorld.Place(s, 1, 0, FacilityKind.Belt);

            Assert.False(FactorySim.MaintainFacility(s, port));
            Assert.False(FactorySim.MaintainFacility(s, belt));
        }

        [Fact]
        public void OnlineTick_DoesNotConsumeMaintenance_OfflineTickDoes()
        {
            var s = TestWorld.Empty();
            int cell = TestWorld.PortAndMiner(s);
            FactorySim.MaintainFacility(s, cell);
            double full = s.Facilities[cell].MaintainedSecondsLeft;

            TestWorld.RunOnline(s, 1.0 / 60, 60 * 60); // オンラインで1分
            Assert.Equal(full, s.Facilities[cell].MaintainedSecondsLeft);

            FactorySim.Tick(s, 600, offlineMode: true);
            Assert.Equal(full - 600, s.Facilities[cell].MaintainedSecondsLeft, 6);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void MaintainedEfficiency_NeverExceedsOnline(int offlineEfficiencyLevel)
        {
            var s = TestWorld.Empty();
            s.FrontierUpgrades["offline_efficiency"] = offlineEfficiencyLevel;
            Assert.True(FrontierTree.MaintainedEfficiency(s) <= 1.0);
            Assert.True(FrontierTree.MaintainedEfficiency(s) >= FrontierTree.OfflineBaseEfficiency(s));
        }

        [Fact]
        public void MaintainedOfflineProduction_DoesNotBeatOnline()
        {
            GameState Build()
            {
                var s = TestWorld.Empty();
                s.FrontierUpgrades["offline_efficiency"] = 3; // 0.8 + 0.25 は 1.0 で頭打ちになるはず
                int c = TestWorld.PortAndMiner(s);
                FactorySim.MaintainFacility(s, c);
                return s;
            }
            var online = Build();
            var offline = Build();

            FactorySim.Tick(online, 600);
            FactorySim.Tick(offline, 600, offlineMode: true);

            Assert.True(offline.Get(ResourceId.IronOre) <= online.Get(ResourceId.IronOre) + 1e-9);
        }
    }
}

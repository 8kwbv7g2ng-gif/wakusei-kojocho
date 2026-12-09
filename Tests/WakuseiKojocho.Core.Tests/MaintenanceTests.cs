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
            Assert.Equal(11 * 3600.0, FrontierTree.MaintenanceCap(s)); // 第5弾: 8h -> 11h (オフライン上限と同じ)
            Assert.False(FactorySim.MaintainFacility(s, cell)); // 満タンなら何もしない
        }

        [Fact]
        public void Cap_GrowsWithTree_TogetherWithOfflineCap()
        {
            // 第5弾: 「整備タンク拡張」は廃止。「留守番」(offline_cap) がオフライン上限と整備の上限を一緒に伸ばす
            var s = TestWorld.Empty();
            int cell = TestWorld.PortAndMiner(s);
            s.FrontierUpgrades["offline_cap"] = 2;

            FactorySim.MaintainFacility(s, cell);

            Assert.Equal(15 * 3600.0, s.Facilities[cell].MaintainedSecondsLeft);
            Assert.Equal(FrontierTree.OfflineCapSeconds(s), FrontierTree.MaintenanceCap(s));
        }

        [Fact]
        public void MaintainAll_FillsEveryProductionFacility_AndSkipsBeltsAndPorts()
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[]
            {
                (FacilityKind.Miner, ResourceId.IronOre, 1),
                (FacilityKind.Smelter, ResourceId.Iron, 1),
                (FacilityKind.Processor, ResourceId.IronPlate, 1),
            });
            FactorySim.MaintainFacility(s, cells[0]); // 1基は整備済み (満タン)

            Assert.Equal(2, FactorySim.MaintainAll(s)); // 満タンでない2基だけ数える
            foreach (var c in cells)
                Assert.Equal(FrontierTree.MaintenanceCap(s), s.Facilities[c].MaintainedSecondsLeft);
            foreach (var kv in s.Facilities)
                if (kv.Value.Recipe == null) Assert.Equal(0, kv.Value.MaintainedSecondsLeft); // ポート・ベルトは対象外
            Assert.Equal(0, FactorySim.MaintainAll(s)); // 2回目は何もしない
        }

        [Fact]
        public void BeltsAndPortsCannotBeMaintained()
        {
            var s = TestWorld.Empty();
            // フェーズ2: ポートは設備ではない。旧セーブの読み込みで残っていても整備はできない
            int port = Board.PortCell;
            int belt = Board.Cell(Stage.Smelting, 1, 0);
            s.Facilities[belt] = new PlacedFacility { Kind = FacilityKind.Belt, Level = 1 };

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

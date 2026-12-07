using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>脱出 (転生) と開拓ツリーの開始条件。</summary>
    public class EscapeTests
    {
        private static GameState ReadyToEscape()
        {
            var s = new GameState();
            PlanetSetup.InitNewGame(s);
            double need = FactorySim.ShipRequirement(s);
            s.ShippedRocketParts = need;
            s.ShippedHullPanels = need;
            s.TotalShippedProducts = 2 * need;
            s.Credits = 123456;
            s.Add(ResourceId.Iron, 999);
            return s;
        }

        [Fact]
        public void CannotEscapeUntilBothPartsReachRequirement()
        {
            var s = new GameState();
            PlanetSetup.InitNewGame(s);
            double need = FactorySim.ShipRequirement(s);
            s.ShippedRocketParts = need * 3;
            s.ShippedHullPanels = need * 0.99;
            Assert.False(FactorySim.CanEscape(s));
            Assert.Equal(0, FactorySim.Escape(s));
            Assert.Equal(0, s.PlanetIndex);
        }

        [Fact]
        public void Escape_ResetsPlanet_AndGrantsPreviewedData()
        {
            var s = ReadyToEscape();
            double preview = FactorySim.EscapeGainPreview(s);

            double gain = FactorySim.Escape(s);

            Assert.Equal(preview, gain);
            Assert.Equal(preview, s.FrontierData);
            Assert.Equal(1, s.PlanetIndex);
            Assert.Equal(0, s.ShippedRocketParts);
            Assert.Equal(0, s.ShippedHullPanels);
            Assert.Equal(0, s.TotalShippedProducts);
            Assert.Equal(0, s.Get(ResourceId.Iron));
            Assert.Single(s.Facilities); // 無料の出荷ポートだけ
        }

        [Fact]
        public void Escape_CarriesOverAutoSellSettings()
        {
            var s = ReadyToEscape();
            s.AutoSellKeep[ResourceId.Iron] = 500;
            s.AutoSellKeep[ResourceId.Coal] = 0;
            s.AutoSellKeepDefault = 1000;

            FactorySim.Escape(s);

            Assert.Equal(500, s.AutoSellKeep[ResourceId.Iron]);
            Assert.Equal(0, s.AutoSellKeep[ResourceId.Coal]);
            Assert.Equal(1000, s.AutoSellKeepDefault);
        }

        [Fact]
        public void Escape_WithoutTree_StartsAt5x5WithNoCreditsAndNoFreePlacements()
        {
            var s = ReadyToEscape();
            FactorySim.Escape(s);
            Assert.Equal(5, s.GridSize);
            Assert.Equal(0, s.Credits);
            Assert.Equal(0, s.FreePlacements);
        }

        [Fact]
        public void Escape_WithTree_GrantsFreePlacementsAndCredits_GridStays5x5()
        {
            // 第5弾: 「設計図の持ち越し」は開始グリッド 6x6 から「次の惑星で設備12基まで無料」に変わった
            var s = ReadyToEscape();
            s.FrontierUpgrades["blueprint_carryover"] = 1;
            s.FrontierUpgrades["start_credits"] = 1;

            FactorySim.Escape(s);

            Assert.Equal(5, s.GridSize);
            Assert.Equal(12, s.FreePlacements);
            Assert.Equal(20000, s.Credits);
            // 無料ポートはグリッドの右下の角に置かれる
            int port = s.CellIndex(4, 4);
            Assert.True(s.Facilities.TryGetValue(port, out var f) && f.Kind == FacilityKind.Port);
        }

        [Fact]
        public void ShipRequirement_GrowsX1_2PerPlanet_AndShipOptimizationCuts4PercentPerLevel()
        {
            var s = new GameState();
            Assert.Equal(16000.0, FactorySim.ShipRequirement(s), 6);
            s.PlanetIndex = 1;
            Assert.Equal(16000.0 * 1.2, FactorySim.ShipRequirement(s), 6);
            s.PlanetIndex = 3;
            Assert.Equal(16000.0 * 1.2 * 1.2 * 1.2, FactorySim.ShipRequirement(s), 6);

            s.FrontierUpgrades["ship_optimization"] = 2;
            Assert.Equal(16000.0 * 1.2 * 1.2 * 1.2 * 0.96 * 0.96, FactorySim.ShipRequirement(s), 6);
        }

        [Fact]
        public void ShipOptimization_RaisesDevelopmentRateForTheSameShipments()
        {
            var s = new GameState();
            s.ShippedRocketParts = 1000;
            s.ShippedHullPanels = 1000;
            double before = FactorySim.DevelopmentRate(s);
            s.FrontierUpgrades["ship_optimization"] = 5;
            Assert.True(FactorySim.DevelopmentRate(s) > before);
        }

        [Fact]
        public void SkilledWorkers_RaisesStartLevelOfMinersAndSmeltersOnly()
        {
            var s = new GameState();
            Assert.Equal(1, FrontierTree.StartLevelFor(s, FacilityKind.Miner));
            s.FrontierUpgrades["skilled_workers"] = 1;
            Assert.Equal(2, FrontierTree.StartLevelFor(s, FacilityKind.Miner));
            Assert.Equal(2, FrontierTree.StartLevelFor(s, FacilityKind.Smelter));
            Assert.Equal(1, FrontierTree.StartLevelFor(s, FacilityKind.Processor));
            Assert.Equal(1, FrontierTree.StartLevelFor(s, FacilityKind.Assembler));
        }

        [Fact]
        public void TreeNodes_CostsMatchMaxLevel_AndTryBuyRespectsBudget()
        {
            foreach (var n in FrontierTree.Nodes) Assert.Equal(n.MaxLevel, n.Costs.Length);

            var s = new GameState { FrontierData = 30 };
            Assert.True(FrontierTree.TryBuy(s, "offline_efficiency"));   // 20
            Assert.False(FrontierTree.TryBuy(s, "offline_efficiency"));  // 次は 40、残り 10
            Assert.Equal(10, s.FrontierData);
            Assert.Equal(1, FrontierTree.LevelOf(s, "offline_efficiency"));
        }
    }
}

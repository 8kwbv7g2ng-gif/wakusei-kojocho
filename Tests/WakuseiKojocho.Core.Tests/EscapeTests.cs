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
            Assert.Empty(s.Facilities); // フェーズ2: ポートは中央に固定で、設備としては置かない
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
        public void Escape_WithoutTree_StartsWithPreUnlockedOresNoCreditsAndNoFreePlacements()
        {
            var s = ReadyToEscape();
            FactorySim.Escape(s);
            Assert.Equal(OreUnlock.PreUnlocked(s.PlanetIndex), s.OresUnlocked);
            Assert.Equal(0, s.PortLevel);
            Assert.Equal(0, s.Credits);
            Assert.Equal(0, s.FreePlacements);
        }

        [Fact]
        public void Escape_WithTree_GrantsFreePlacementsAndCredits_OresStayPreUnlocked()
        {
            // 第5弾: 「設計図の持ち越し」は開始グリッド 6x6 から「次の惑星で設備12基まで無料」に変わった
            var s = ReadyToEscape();
            s.FrontierUpgrades["blueprint_carryover"] = 1;
            s.FrontierUpgrades["start_credits"] = 1;

            FactorySim.Escape(s);

            Assert.Equal(OreUnlock.PreUnlocked(s.PlanetIndex), s.OresUnlocked);
            Assert.Equal(0, s.PortLevel);
            Assert.Equal(12, s.FreePlacements);
            Assert.Equal(20000, s.Credits);
            // フェーズ2: ポートは中央に固定なので、設備としては置かれない
            Assert.DoesNotContain(s.Facilities.Values, f => f.Kind == FacilityKind.Port);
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

            var s = new GameState { FrontierData = 90 };
            Assert.True(FrontierTree.TryBuy(s, "offline_efficiency"));   // 60
            Assert.False(FrontierTree.TryBuy(s, "offline_efficiency"));  // 次は 120、残り 30
            Assert.Equal(30, s.FrontierData);
            Assert.Equal(1, FrontierTree.LevelOf(s, "offline_efficiency"));
        }

        /// <summary>
        /// ツリー価格のペーシング (2026-12-07 に一律 x3)。惑星0の脱出直後の開拓データ (シムで約430) で
        /// 買えるのは非反復ノードの合計の3分の1程度まで、船体設計の最適化は全部つぎ込んでも数回まで。
        /// </summary>
        [Fact]
        public void TreePrices_PaceAgainstFirstEscapeIncome()
        {
            const double firstEscapeData = 430;
            double nonRepeat = 0;
            foreach (var n in FrontierTree.Nodes)
            {
                if (n.Id == "ship_optimization") continue;
                foreach (var c in n.Costs) nonRepeat += c;
                for (int i = 1; i < n.Costs.Length; i++) Assert.True(n.Costs[i] > n.Costs[i - 1]); // 段が上がるほど高い
            }
            Assert.Equal(1440, nonRepeat);
            Assert.True(firstEscapeData / nonRepeat <= 0.34, "惑星0の脱出直後に非反復の 1/3 を超えて買えてしまう");

            var opt = FrontierTree.Find("ship_optimization");
            Assert.Equal(300, opt.Costs[0]);
            int levels = 0;
            double left = firstEscapeData;
            while (levels < opt.MaxLevel && left >= opt.Costs[levels]) left -= opt.Costs[levels++];
            Assert.InRange(levels, 1, 3); // 惑星0の直後に全部つぎ込んでも 1〜3 回
            for (int i = 1; i < opt.Costs.Length; i++)
                Assert.InRange(opt.Costs[i] / opt.Costs[i - 1], 1.59, 1.61); // 300 x 1.6^回 (端数は四捨五入)
        }
    }
}

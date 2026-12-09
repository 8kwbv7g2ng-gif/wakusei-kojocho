using System.Collections.Generic;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 1基あたりの生産レート (FactorySim.OutputRate / BaseCycleRate)。ツールチップはこの値を出すので、
    /// Tick の実際の生産量と一致していなければならない。
    /// </summary>
    public class ProductionRateTests
    {
        private static double ProducedInOneTick(GameState s, ResourceId id, double dt = 1.0)
        {
            var produced = new Dictionary<ResourceId, double>();
            FactorySim.Tick(s, dt, producedSink: produced);
            return produced.TryGetValue(id, out var v) ? v : 0;
        }

        [Fact]
        public void BaseRate_MatchesCatalogAndLevel()
        {
            var s = TestWorld.Empty(planet: 0);
            Assert.Equal(0.2, FactorySim.OutputRate(s, ResourceId.Iron, 1), 12);
            Assert.Equal(0.6, FactorySim.OutputRate(s, ResourceId.Iron, 3), 12);
            Assert.Equal(0.2, FactorySim.OutputRate(s, ResourceId.Screw, 1), 12); // 部品 0.1 回/秒 x 2個
            Assert.Equal(0.1, FactorySim.BaseCycleRate(s, ResourceId.Screw, 1), 12);
        }

        [Fact]
        public void PlanetModifier_And_ProductRate_And_Adjacency_AreApplied()
        {
            var s = TestWorld.Empty(planet: 1);
            Assert.Equal(0.16, FactorySim.OutputRate(s, ResourceId.Iron, 1), 12);  // グレイシア: 精錬 x0.8
            Assert.Equal(1.5, FactorySim.OutputRate(s, ResourceId.IronOre, 1), 12); // 採掘 x1.5 (原料の基礎 1.0/s)
            s.FrontierUpgrades["product_rate"] = 2;
            Assert.Equal(0.05 * 1.5, FactorySim.OutputRate(s, ResourceId.IndustrialMachine, 1), 12);
            Assert.Equal(0.05 * 1.5 * 1.25, FactorySim.OutputRate(s, ResourceId.IndustrialMachine, 1, 0.25), 12);
            Assert.Equal(0.2, FactorySim.OutputRate(s, ResourceId.IronPlate, 2), 12); // 部品には製品ライン高速化が掛からない
        }

        public static IEnumerable<object[]> Lines => new[]
        {
            new object[] { 0, FacilityKind.Smelter, ResourceId.Iron, 1 },
            new object[] { 1, FacilityKind.Smelter, ResourceId.Steel, 3 },
            new object[] { 2, FacilityKind.Processor, ResourceId.Screw, 2 },
            new object[] { 2, FacilityKind.Miner, ResourceId.CopperOre, 4 },
            new object[] { 3, FacilityKind.Assembler, ResourceId.HeatRocketPart, 2 },
            new object[] { 1, FacilityKind.Assembler, ResourceId.IndustrialMachine, 5 },
        };

        /// <summary>隣接ボーナスなし (櫛形) で材料を十分に持たせると、1 tick の生産量 = OutputRate x dt。</summary>
        [Theory]
        [MemberData(nameof(Lines))]
        public void OutputRate_EqualsActualTickProduction(int planet, FacilityKind kind, ResourceId recipe, int level)
        {
            var s = TestWorld.Empty(planet: planet);
            s.FrontierUpgrades["product_rate"] = 1;
            s.FrontierUpgrades["overclock"] = 2;           // 全体ブーストも同じ式で掛かること
            TestWorld.Comb(s, new[] { (kind, recipe, level) });
            foreach (var input in ResourceCatalog.All[recipe].Recipe) s.Add(input.Key, 1e6);
            double produced = ProducedInOneTick(s, recipe, dt: 2.0);
            Assert.True(produced > 0);
            Assert.Equal(FactorySim.OutputRate(s, recipe, level) * 2.0, produced, 9);
        }

        /// <summary>隣接ボーナスが付く配置でも、OutputRate にそのボーナスを渡せば Tick と一致する (ツールチップの値)。</summary>
        [Fact]
        public void OutputRate_WithAdjacency_EqualsActualTickProduction()
        {
            var s = TestWorld.Empty(planet: 0);
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            int asm = TestWorld.Place(s, 1, 0, FacilityKind.Assembler, ResourceId.IndustrialMachine, 2); // ポート隣接 +25%
            TestWorld.Place(s, 2, 0, FacilityKind.Processor, ResourceId.Gear);                           // 上流の隣 +25%
            foreach (var input in ResourceCatalog.All[ResourceId.IndustrialMachine].Recipe) s.Add(input.Key, 1e6);
            s.Add(ResourceId.Iron, 1e6);
            double bonus = FactorySim.AdjacencyBonus(s, asm);
            Assert.Equal(0.5, bonus, 12);
            double produced = ProducedInOneTick(s, ResourceId.IndustrialMachine);
            Assert.Equal(FactorySim.OutputRate(s, ResourceId.IndustrialMachine, 2, bonus), produced, 9);
        }
    }
}

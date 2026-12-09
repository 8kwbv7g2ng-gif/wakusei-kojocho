using System;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// フェーズ1 (バランス調整): 自動化を主力に、タップは序盤の補助に。
    /// 採掘機の基礎採取 1.0/s・タップ強化 +0.5/Lv・コンボ廃止・自動化したマスもタップで掘れる。
    /// </summary>
    public class Phase1BalanceTests
    {
        /// <summary>クリティカル・星のかけら・装飾品を全部外す乱数。</summary>
        private sealed class NoLuck : Random
        {
            public override double NextDouble() => 0.999;
            public override int Next(int maxValue) => 0;
        }

        [Fact]
        public void MinerBaseRate_IsOnePerSecond()
        {
            Assert.Equal(1.0, ResourceCatalog.All[ResourceId.IronOre].BaseRate, 12);
        }

        [Fact]
        public void TapPower_GrowsByHalfPerLevel()
        {
            var s = TestWorld.Empty(gridSize: 5);
            Assert.Equal(1.0, TapSystem.TapPower(s), 12);
            s.TapPowerLevel = 4;
            Assert.Equal(3.0, TapSystem.TapPower(s), 12);
        }

        [Fact]
        public void RapidTapping_NoLongerRampsUp()
        {
            // コンボ廃止: 連打しても1回の量は変わらない (以前は10タップごとに +10%、最大 x2)
            var s = TestWorld.Empty(gridSize: 5);
            double first = TapSystem.TapMine(s, ResourceId.IronOre, new NoLuck()).Amount;
            double last = 0;
            for (int i = 0; i < 200; i++) last = TapSystem.TapMine(s, ResourceId.IronOre, new NoLuck()).Amount;
            Assert.Equal(1.0, first, 12);
            Assert.Equal(first, last, 12);
        }

        [Fact]
        public void HelpMultiplier_IsAlwaysTwo()
        {
            var s = TestWorld.Empty(gridSize: 5);
            int cell = TestWorld.Place(s, 0, 0, FacilityKind.Miner, ResourceId.IronOre);
            Assert.True(FactorySim.HelpFacility(s, cell));
            for (int i = 0; i < 100; i++) TapSystem.TapMine(s, ResourceId.IronOre, new NoLuck());
            Assert.Equal(2.0, FactorySim.HelpMultiplier(s, s.Facilities[cell]), 12);
        }

        [Fact]
        public void MinedVein_ResolvesToSelectPlusHandMining_OtherFacilitiesDoNot()
        {
            var s = TestWorld.Empty(gridSize: 5);
            int miner = TestWorld.Place(s, 0, 0, FacilityKind.Miner, ResourceId.CopperOre);
            int smelter = TestWorld.Place(s, 2, 0, FacilityKind.Smelter, ResourceId.Iron);
            Assert.Equal(CellTapAction.TouchMinedVein, CellTap.Resolve(s, miner, false, buildMode: false, FacilityKind.Miner));
            Assert.Equal(CellTapAction.TouchFacility, CellTap.Resolve(s, smelter, false, buildMode: false, FacilityKind.Miner));
            // 装着モードは従来どおり最優先
            Assert.Equal(CellTapAction.Attach, CellTap.Resolve(s, miner, attachMode: true, buildMode: false, FacilityKind.Miner));
        }

        [Fact]
        public void TappingMinedVein_AddsHandMinedAmountOnTopOfAutomation()
        {
            var s = TestWorld.Empty(gridSize: 5);
            int miner = TestWorld.Place(s, 0, 0, FacilityKind.Miner, ResourceId.CopperOre);
            double before = s.Get(ResourceId.CopperOre);
            var tap = TapSystem.TapMine(s, s.Veins[miner], new NoLuck());
            Assert.Equal(before + tap.Amount, s.Get(ResourceId.CopperOre), 9);
            Assert.True(s.Facilities.ContainsKey(miner)); // 採掘機はそのまま
            Assert.Equal(1, s.ManualCounts[ResourceId.CopperOre]);
        }
    }
}

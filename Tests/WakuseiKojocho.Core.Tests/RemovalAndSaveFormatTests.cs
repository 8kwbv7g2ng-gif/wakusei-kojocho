using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>撤去の確認 (高額な設備だけ2段階) と、セーブの版の方針。</summary>
    public class RemovalAndSaveFormatTests
    {
        private static PlacedFacility F(FacilityKind kind, ResourceId? recipe, double paid, int level = 1)
            => new PlacedFacility { Kind = kind, Recipe = recipe, PaidAmount = paid, Level = level };

        [Fact]
        public void Assembler_AlwaysNeedsConfirm_EvenIfPlacedForFree()
        {
            Assert.True(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Assembler, ResourceId.HullPanel, 8000)));
            Assert.True(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Assembler, ResourceId.HullPanel, 0))); // 設計図の無料枠
        }

        [Fact]
        public void CheapFacilities_AreRemovedImmediately()
        {
            Assert.False(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Belt, null, 15)));
            Assert.False(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Port, null, 300)));
            Assert.False(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Miner, ResourceId.IronOre, 60)));
            Assert.False(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Processor, ResourceId.IronPlate, 550)));
        }

        [Fact]
        public void PriceThreshold_CountsPaidAmountAndLevelUps()
        {
            Assert.True(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Processor, ResourceId.IronPlate, FactorySim.RemovalConfirmThreshold)));
            // 精錬炉 Lv4: 180 + 360 + 720 + 1440 = 2700 / Lv5: + 2880 = 5580
            Assert.Equal(2700, FactorySim.FacilityInvestment(F(FacilityKind.Smelter, ResourceId.Iron, 180, 4)));
            Assert.False(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Smelter, ResourceId.Iron, 180, 4)));
            Assert.True(FactorySim.RemovalNeedsConfirm(F(FacilityKind.Smelter, ResourceId.Iron, 180, 5)));
        }

        [Fact]
        public void SaveFormat_MigrateFromOldVersion_AppliesCurrentSpecAsIs()
        {
            // 惑星専用部品の導入前に惑星1の途中で保存したセーブ (版1) を想定:
            // 出荷数はそのまま、内訳は現行の仕様 (耐寒船体パネル 30%) で数える
            var s = TestWorld.Empty(planet: 1);
            s.ShippedRocketParts = 900;
            s.ShippedHullPanels = 1400;
            var before = FactorySim.ShipRequirementBreakdown(s);
            Assert.Equal(SaveFormat.CurrentVersion, SaveFormat.Migrate(s, 1));
            Assert.Equal(900, s.ShippedRocketParts);
            Assert.Equal(1400, s.ShippedHullPanels);
            Assert.Equal(0, s.ShippedColdHullPanels);
            Assert.Equal(before, FactorySim.ShipRequirementBreakdown(s));
            Assert.Contains(FactorySim.ShipRequirementBreakdown(s), p => p.Part == ResourceId.ColdHullPanel);
        }

        [Fact]
        public void SaveFormat_Versions()
        {
            Assert.True(SaveFormat.CurrentVersion >= 2);
            Assert.Equal(SaveFormat.CurrentVersion, SaveFormat.Migrate(TestWorld.Empty(), SaveFormat.CurrentVersion));
            Assert.False(SaveFormat.IsNewerThanCurrent(1));
            Assert.False(SaveFormat.IsNewerThanCurrent(SaveFormat.CurrentVersion));
            Assert.True(SaveFormat.IsNewerThanCurrent(SaveFormat.CurrentVersion + 1));
        }
    }
}

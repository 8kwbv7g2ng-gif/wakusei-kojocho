using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 惑星限定の船部品 (必要数の「分割」方式)。総必要数は増やさず、惑星1以降で
    /// 船体側 / ロケット側の 30% を惑星専用部品に置き換える。
    /// </summary>
    public class PlanetExclusivePartsTests
    {
        private static Dictionary<ResourceId, double> Needs(GameState s)
            => FactorySim.ShipRequirementBreakdown(s).ToDictionary(p => p.Part, p => p.Need);

        private static Dictionary<ResourceId, double> Ship(GameState s, double dt)
        {
            var shipped = new Dictionary<ResourceId, double>();
            FactorySim.ShipProducts(s, dt, shipped);
            return shipped;
        }

        private static double Of(Dictionary<ResourceId, double> d, ResourceId id) => d.TryGetValue(id, out var v) ? v : 0;

        /// <summary>内訳の全項目をちょうど必要数まで出荷した状態にする。</summary>
        private static void ShipAllNeeds(GameState s)
        {
            foreach (var part in FactorySim.ShipRequirementBreakdown(s)) s.AddShipped(part.Part, part.Need);
        }

        // ---------------- 必要数の内訳 ----------------

        [Fact]
        public void Planet0_HasNoExclusiveParts()
        {
            var s = TestWorld.Empty(planet: 0);
            double need = FactorySim.ShipRequirement(s);
            var parts = FactorySim.ShipRequirementBreakdown(s);
            Assert.Equal(new[] { ResourceId.RocketPart, ResourceId.HullPanel }, parts.Select(p => p.Part));
            Assert.All(parts, p => Assert.Equal(need, p.Need));
        }

        [Theory]
        // 惑星: 期待する内訳 (ロケット側 -> 船体側の順)
        [InlineData(1, new[] { ResourceId.RocketPart, ResourceId.HullPanel, ResourceId.ColdHullPanel })]
        [InlineData(2, new[] { ResourceId.RocketPart, ResourceId.HeatRocketPart, ResourceId.HullPanel })]
        [InlineData(3, new[] { ResourceId.RocketPart, ResourceId.HeatRocketPart, ResourceId.HullPanel, ResourceId.ColdHullPanel })]
        [InlineData(4, new[] { ResourceId.RocketPart, ResourceId.HeatRocketPart, ResourceId.HullPanel, ResourceId.ColdHullPanel })]
        [InlineData(9, new[] { ResourceId.RocketPart, ResourceId.HeatRocketPart, ResourceId.HullPanel, ResourceId.ColdHullPanel })]
        public void Breakdown_ListsTheExclusivePartsOfEachPlanet(int planet, ResourceId[] expected)
        {
            var s = TestWorld.Empty(planet: planet);
            Assert.Equal(expected, FactorySim.ShipRequirementBreakdown(s).Select(p => p.Part));
        }

        [Theory]
        [InlineData(1, ResourceId.HullPanel, ResourceId.ColdHullPanel)]
        [InlineData(2, ResourceId.RocketPart, ResourceId.HeatRocketPart)]
        [InlineData(3, ResourceId.HullPanel, ResourceId.ColdHullPanel)]
        [InlineData(3, ResourceId.RocketPart, ResourceId.HeatRocketPart)]
        public void ExclusivePart_Takes30PercentOfItsSide(int planet, ResourceId standard, ResourceId exclusive)
        {
            var s = TestWorld.Empty(planet: planet);
            s.FrontierUpgrades["ship_optimization"] = 1; // 端数の出る必要数で確かめる
            double need = FactorySim.ShipRequirement(s);
            var needs = Needs(s);
            // 専用部品は 30% を整数に丸めた数、従来の部品は残り (和は側の総数のまま)
            Assert.Equal(Math.Round(need * 0.3, MidpointRounding.AwayFromZero), needs[exclusive]);
            Assert.True(Math.Abs(needs[exclusive] - need * 0.3) <= 0.5);
            Assert.Equal(need - needs[exclusive], needs[standard], 9);
        }

        [Theory]
        [InlineData(0, 0)]
        [InlineData(1, 0)]
        [InlineData(2, 3)]
        [InlineData(3, 0)]
        [InlineData(3, 10)]
        [InlineData(6, 5)]
        public void TotalRequirement_IsNotIncreased_OnlySplit(int planet, int shipOptimization)
        {
            // レビュー第5弾の方針: 必要数は「増やす」のではなく「分ける」
            var s = TestWorld.Empty(planet: planet);
            s.FrontierUpgrades["ship_optimization"] = shipOptimization;
            double need = FactorySim.ShipRequirement(s);
            Assert.Equal(16000.0 * Math.Pow(1.2, planet) * Math.Pow(0.96, shipOptimization), need, 6);

            var needs = Needs(s);
            double rocketSide = needs[ResourceId.RocketPart] + (needs.TryGetValue(ResourceId.HeatRocketPart, out var h) ? h : 0);
            double hullSide = needs[ResourceId.HullPanel] + (needs.TryGetValue(ResourceId.ColdHullPanel, out var c) ? c : 0);
            Assert.Equal(need, rocketSide, 9);
            Assert.Equal(need, hullSide, 9);
        }

        // ---------------- 脱出判定と完成度 ----------------

        [Fact]
        public void CannotEscape_WithoutTheExclusivePart_EvenIfStandardPartsCoverTheWholeSide()
        {
            // グレイシアで船体パネルを側の総数ぶん出荷しても、耐寒船体パネルの代わりにはならない
            var s = TestWorld.Empty(planet: 1);
            double need = FactorySim.ShipRequirement(s);
            s.ShippedRocketParts = need;
            s.ShippedHullPanels = need * 3;
            Assert.False(FactorySim.CanEscape(s));
            Assert.Equal((need + (need - 5760)) / (2 * need), FactorySim.DevelopmentRate(s), 9);

            s.ShippedColdHullPanels = 5760 - 1; // 19200 x 30%
            Assert.False(FactorySim.CanEscape(s));
            s.ShippedColdHullPanels = 5760;
            Assert.True(FactorySim.CanEscape(s));
            Assert.Equal(1.0, FactorySim.DevelopmentRate(s));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(5)]
        public void CanEscape_ExactlyWhenEveryBreakdownItemIsDone(int planet)
        {
            var s = TestWorld.Empty(planet: planet);
            s.FrontierUpgrades["ship_optimization"] = 3; // 割り切れない必要数でも判定がぶれないこと
            ShipAllNeeds(s);
            Assert.True(FactorySim.CanEscape(s));
            Assert.Equal(1.0, FactorySim.DevelopmentRate(s));

            foreach (var part in FactorySim.ShipRequirementBreakdown(s))
            {
                var t = s.Clone();
                t.AddShipped(part.Part, -0.01);
                Assert.False(FactorySim.CanEscape(t), $"planet {planet}: {part.Part} short but can escape");
                Assert.True(FactorySim.DevelopmentRate(t) < 1.0);
            }
        }

        [Fact]
        public void DevelopmentRate_IsTheCappedTotal_SoOneItemAloneMovesTheGauge()
        {
            var s = TestWorld.Empty(planet: 3);
            double need = FactorySim.ShipRequirement(s);
            Assert.Equal(0, FactorySim.DevelopmentRate(s));
            s.ShippedColdHullPanels = 1e6; // 届いた項目は必要数で頭打ち
            Assert.Equal(Needs(s)[ResourceId.ColdHullPanel] / (2 * need), FactorySim.DevelopmentRate(s), 9);
        }

        [Theory]
        [InlineData(0.0, 0.0)]
        [InlineData(0.37, 0.81)]
        [InlineData(1.5, 0.2)]
        [InlineData(1.0, 1.0)]
        public void Planet0_DevelopmentRate_MatchesTheFormerAverageOfBothParts(double rocket, double hull)
        {
            var s = TestWorld.Empty(planet: 0);
            double need = FactorySim.ShipRequirement(s);
            s.ShippedRocketParts = need * rocket;
            s.ShippedHullPanels = need * hull;
            double former = (Math.Min(rocket, 1.0) + Math.Min(hull, 1.0)) / 2.0;
            Assert.Equal(former, FactorySim.DevelopmentRate(s), 9);
        }

        [Fact]
        public void ExclusivePartsShippedOnAPlanetThatDoesNotNeedThem_DoNotCount()
        {
            var s = TestWorld.Empty(planet: 2); // ヴォルカンは耐熱ロケット部品だけ
            ShipAllNeeds(s);
            s.ShippedHeatRocketParts = 0;
            s.ShippedColdHullPanels = 1e6;
            Assert.False(FactorySim.CanEscape(s));
        }

        [Fact]
        public void Escape_ResetsExclusivePartCounters()
        {
            var s = new GameState { PlanetIndex = 3 };
            PlanetSetup.InitNewGame(s);
            ShipAllNeeds(s);
            s.TotalShippedProducts = 1000;
            Assert.True(FactorySim.Escape(s) > 0);
            Assert.Equal(4, s.PlanetIndex);
            Assert.Equal(0, s.ShippedColdHullPanels);
            Assert.Equal(0, s.ShippedHeatRocketParts);
        }

        // ---------------- 出荷優先 ----------------

        [Fact]
        public void LaggingExclusivePart_ShipsFirst()
        {
            var s = TestWorld.Empty(planet: 1);
            TestWorld.Place(s, 0, 0, FacilityKind.Port); // 1ポート = 0.5個/秒
            var needs = Needs(s);
            s.ShippedRocketParts = needs[ResourceId.RocketPart] * 0.5;
            s.ShippedHullPanels = needs[ResourceId.HullPanel] * 0.4;
            s.ShippedColdHullPanels = needs[ResourceId.ColdHullPanel] * 0.1; // いちばん遅れている
            foreach (var id in new[] { ResourceId.RocketPart, ResourceId.HullPanel, ResourceId.ColdHullPanel, ResourceId.IndustrialMachine })
                s.Add(id, 100);

            var shipped = Ship(s, 10); // 予算 5 個

            Assert.Equal(5, Of(shipped, ResourceId.ColdHullPanel), 6);
            Assert.Equal(5, s.ShippedColdHullPanels - needs[ResourceId.ColdHullPanel] * 0.1, 6); // 開拓率の分子にも入る
        }

        [Fact]
        public void ProgressIsMeasuredAgainstEachItemsOwnNeed()
        {
            // 耐寒船体パネル 100 個は、船体パネル 100 個より進捗が大きい (必要数が 3/7 しかない)。
            // 個数ではなく「自分の必要数に対する割合」で遅れている側を決める
            var s = TestWorld.Empty(planet: 1);
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            s.ShippedRocketParts = FactorySim.ShipRequirement(s); // ロケット側は完成
            s.ShippedHullPanels = 100;
            s.ShippedColdHullPanels = 100;
            s.Add(ResourceId.HullPanel, 100);
            s.Add(ResourceId.ColdHullPanel, 100);

            var shipped = Ship(s, 10);

            Assert.Equal(5, Of(shipped, ResourceId.HullPanel), 6);
            Assert.Equal(0, Of(shipped, ResourceId.ColdHullPanel), 6);
        }

        [Fact]
        public void FinishedExclusivePart_IsShippedLikeAnOrdinaryProduct()
        {
            var s = TestWorld.Empty(planet: 2);
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            var needs = Needs(s);
            s.ShippedHeatRocketParts = needs[ResourceId.HeatRocketPart]; // 専用部品は完成
            s.ShippedRocketParts = needs[ResourceId.RocketPart] * 0.9;
            s.ShippedHullPanels = needs[ResourceId.HullPanel] * 0.9;
            s.Inventory[ResourceId.RocketPart] = 1;
            s.Inventory[ResourceId.HullPanel] = 1;
            s.Inventory[ResourceId.HeatRocketPart] = 100;
            s.Inventory[ResourceId.IndustrialMachine] = 100;

            var shipped = Ship(s, 10); // 予算 5: 未完成の2個 -> 残り3個は通常製品と同じくカタログ順

            Assert.Equal(1, Of(shipped, ResourceId.RocketPart), 6);
            Assert.Equal(1, Of(shipped, ResourceId.HullPanel), 6);
            Assert.Equal(3, Of(shipped, ResourceId.IndustrialMachine), 6); // カタログ順で産業機械が先
            Assert.Equal(0, Of(shipped, ResourceId.HeatRocketPart), 6);
        }

        [Fact]
        public void AllFourParts_TieBreakInCatalogOrder()
        {
            var s = TestWorld.Empty(planet: 3);
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            foreach (var id in new[] { ResourceId.HeatRocketPart, ResourceId.ColdHullPanel, ResourceId.HullPanel, ResourceId.RocketPart })
                s.Inventory[id] = 1;

            var shipped = Ship(s, 6); // 予算 3: 全部 0% で同率 -> RocketPart, HullPanel, ColdHullPanel の順

            Assert.Equal(1, Of(shipped, ResourceId.RocketPart), 6);
            Assert.Equal(1, Of(shipped, ResourceId.HullPanel), 6);
            Assert.Equal(1, Of(shipped, ResourceId.ColdHullPanel), 6);
            Assert.Equal(0, Of(shipped, ResourceId.HeatRocketPart), 6);
        }

        // ---------------- レシピ・資源 ----------------

        [Theory]
        [InlineData(0, false, false)]
        [InlineData(1, true, false)]
        [InlineData(2, false, true)]
        [InlineData(3, true, true)]
        [InlineData(7, true, true)]
        public void ExclusiveRecipes_AreAvailableOnlyWhereNeeded(int planet, bool cold, bool heat)
        {
            Assert.Equal(cold, PlanetSetup.IsRecipeAvailable(planet, ResourceId.ColdHullPanel));
            Assert.Equal(heat, PlanetSetup.IsRecipeAvailable(planet, ResourceId.HeatRocketPart));
            Assert.True(PlanetSetup.IsRecipeAvailable(planet, ResourceId.HullPanel));
            Assert.True(PlanetSetup.IsRecipeAvailable(planet, ResourceId.RocketPart));
        }

        [Fact]
        public void ExclusiveParts_AreAssembledProducts_InTheSamePriceBandAsTheirStandardParts()
        {
            var cold = ResourceCatalog.All[ResourceId.ColdHullPanel];
            var heat = ResourceCatalog.All[ResourceId.HeatRocketPart];
            Assert.Equal(ResourceTier.Product, cold.Tier);
            Assert.Equal(ResourceTier.Product, heat.Tier);
            Assert.Equal(FacilityKind.Assembler, cold.MadeBy);
            Assert.Equal(FacilityKind.Assembler, heat.MadeBy);
            Assert.Equal(ResourceCatalog.All[ResourceId.HullPanel].SellPrice, cold.SellPrice);
            Assert.Equal(ResourceCatalog.All[ResourceId.RocketPart].SellPrice, heat.SellPrice);
            Assert.True(cold.Recipe.ContainsKey(ResourceId.IceWater) && cold.Recipe.ContainsKey(ResourceId.Aluminum));
            Assert.True(heat.Recipe.ContainsKey(ResourceId.Titanium));
        }

        [Fact]
        public void ExistingResourceIds_KeepTheirValues()
        {
            // セーブは資源を int で持つ。新しい資源は末尾に足し、既存の値は動かさない
            var before = new[]
            {
                "IronOre", "CopperOre", "Coal", "Quartz", "CrudeOil", "TitaniumOre", "UraniumOre", "IceWater", "Bauxite",
                "Iron", "Copper", "Glass", "Plastic", "Steel", "Aluminum", "Silicon", "Titanium", "Fuel",
                "IronPlate", "Screw", "Bolt", "Spring", "Pipe", "Gear", "Bearing", "Wire", "Coil", "Motor",
                "CircuitBoard", "Chip", "Sensor", "Battery", "SolarPanel", "FuelTank",
                "IndustrialMachine", "MiningDrone", "RobotArm", "Generator", "RocketPart", "HullPanel"
            };
            for (int i = 0; i < before.Length; i++)
                Assert.Equal(before[i], ((ResourceId)i).ToString());
            Assert.Equal(40, before.Length);
            Assert.Equal(40, (int)ResourceId.ColdHullPanel);   // 末尾に追加
            Assert.Equal(41, (int)ResourceId.HeatRocketPart);
        }

        [Fact]
        public void OldSaveState_WithoutTheNewResources_ReadsThemAsZero()
        {
            // 古いセーブを読んだ直後の状態: 在庫・出荷数に新資源のキー/値が無い
            var s = TestWorld.Empty(planet: 1);
            s.Inventory[ResourceId.HullPanel] = 5;
            Assert.Equal(0, s.Get(ResourceId.ColdHullPanel));
            Assert.Equal(0, s.Get(ResourceId.HeatRocketPart));
            Assert.Equal(0, s.ShippedOf(ResourceId.ColdHullPanel));
            Assert.False(s.TryConsume(ResourceId.ColdHullPanel, 1));
            // Tick・出荷・内訳が新資源のキー無しでも動く
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            FactorySim.Tick(s, 1.0);
            Assert.Equal(3, FactorySim.ShipRequirementBreakdown(s).Count);
        }

        [Fact]
        public void Clone_CopiesExclusivePartCounters()
        {
            var s = TestWorld.Empty(planet: 3);
            s.ShippedColdHullPanels = 12;
            s.ShippedHeatRocketParts = 34;
            var c = s.Clone();
            Assert.Equal(12, c.ShippedColdHullPanels);
            Assert.Equal(34, c.ShippedHeatRocketParts);
        }

        // ---------------- 不在中レポート ----------------

        [Fact]
        public void OfflineReport_CountsExclusivePartsAsShipParts()
        {
            var s = TestWorld.Empty(planet: 1);
            TestWorld.Comb(s, new[] { (FacilityKind.Assembler, ResourceId.ColdHullPanel, 1) });
            foreach (var input in ResourceCatalog.All[ResourceId.ColdHullPanel].Recipe.Keys) s.Add(input, 1e6);
            foreach (var f in s.Facilities.Values) if (f.Recipe != null) f.MaintainedSecondsLeft = 3600;

            var report = OfflineProgress.Apply(s, 3600);

            Assert.True(report.ColdHullShipped > 0);
            Assert.Equal(s.ShippedColdHullPanels, report.ColdHullShipped, 6);
            Assert.True(report.MaintenanceShipParts > 0); // 整備の寄与に専用部品も入る
        }
    }
}

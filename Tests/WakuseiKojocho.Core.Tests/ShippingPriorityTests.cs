using System.Collections.Generic;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>出荷優先 (レビュー第3〜4弾: 船の部品の固定優先で、片方が出荷枠を食い尽くす問題)。</summary>
    public class ShippingPriorityTests
    {
        private static GameState WithStock(double rocketShipped, double hullShipped)
        {
            var s = TestWorld.Empty();
            TestWorld.Place(s, 0, 0, FacilityKind.Port); // 1ポート = 0.5個/秒
            s.ShippedRocketParts = rocketShipped;
            s.ShippedHullPanels = hullShipped;
            s.Add(ResourceId.RocketPart, 100);
            s.Add(ResourceId.HullPanel, 100);
            s.Add(ResourceId.IndustrialMachine, 100);
            return s;
        }

        private static Dictionary<ResourceId, double> Ship(GameState s, double dt)
        {
            var shipped = new Dictionary<ResourceId, double>();
            FactorySim.ShipProducts(s, dt, shipped);
            return shipped;
        }

        private static double Of(Dictionary<ResourceId, double> d, ResourceId id) => d.TryGetValue(id, out var v) ? v : 0;

        [Fact]
        public void UnfinishedShipPart_ShipsBeforeFinishedOne()
        {
            double need = FactorySim.ShipRequirement(0);
            var s = WithStock(rocketShipped: need, hullShipped: 0); // ロケット部品は必要数に到達済み

            var shipped = Ship(s, 10); // 予算 5 個

            Assert.Equal(5, Of(shipped, ResourceId.HullPanel), 6);
            Assert.Equal(0, Of(shipped, ResourceId.RocketPart), 6);
        }

        [Fact]
        public void BothUnfinished_LaggingPartShipsFirst()
        {
            double need = FactorySim.ShipRequirement(0);
            var s = WithStock(rocketShipped: need * 0.5, hullShipped: need * 0.2);

            var shipped = Ship(s, 10);

            Assert.Equal(5, Of(shipped, ResourceId.HullPanel), 6);
            Assert.Equal(0, Of(shipped, ResourceId.RocketPart), 6);
        }

        [Fact]
        public void UnfinishedShipPart_ShipsBeforeOrdinaryProducts()
        {
            var s = WithStock(rocketShipped: 0, hullShipped: 0);
            s.Inventory[ResourceId.RocketPart] = 2;
            s.Inventory[ResourceId.HullPanel] = 2;

            var shipped = Ship(s, 20); // 予算 10 個: 船の部品 4 個が先、残り 6 個が他の製品

            Assert.Equal(2, Of(shipped, ResourceId.RocketPart), 6);
            Assert.Equal(2, Of(shipped, ResourceId.HullPanel), 6);
            Assert.Equal(6, Of(shipped, ResourceId.IndustrialMachine), 6);
        }

        [Fact]
        public void FinishedShipPart_StillShipsForCredits_ButDoesNotBlockTheOther()
        {
            double need = FactorySim.ShipRequirement(0);
            var s = WithStock(rocketShipped: 0, hullShipped: need);
            s.Inventory[ResourceId.RocketPart] = 1;

            var shipped = Ship(s, 10); // 予算 5: 未達のロケット部品 1 個が先、残り 4 は到達済み側や他の製品へ

            Assert.Equal(1, Of(shipped, ResourceId.RocketPart), 6);
            double rest = Of(shipped, ResourceId.HullPanel) + Of(shipped, ResourceId.IndustrialMachine);
            Assert.Equal(4, rest, 6);
            Assert.Equal(need + Of(shipped, ResourceId.HullPanel), s.ShippedHullPanels, 6);
        }
    }
}

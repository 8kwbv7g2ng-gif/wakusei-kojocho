using System.Collections.Generic;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>自動売却 (レビュー第4弾: 残量 N が小さいとオフラインのラインが N/60秒で頭打ちになる問題)。</summary>
    public class AutoSellTests
    {
        [Fact]
        public void AutoSell_KeepsAtLeastThisTicksDemand()
        {
            var s = TestWorld.Empty();
            s.Add(ResourceId.Iron, 500);
            s.AutoSellKeep[ResourceId.Iron] = 0;
            var demand = new Dictionary<ResourceId, double> { [ResourceId.Iron] = 120 };

            Economy.AutoSell(s, null, demand);

            Assert.Equal(120, s.Get(ResourceId.Iron), 6);
        }

        [Fact]
        public void AutoSell_UsesConfiguredKeepWhenItExceedsDemand()
        {
            var s = TestWorld.Empty();
            s.Add(ResourceId.Iron, 500);
            s.AutoSellKeep[ResourceId.Iron] = 200;
            var demand = new Dictionary<ResourceId, double> { [ResourceId.Iron] = 50 };

            double earned = Economy.AutoSell(s, null, demand);

            Assert.Equal(200, s.Get(ResourceId.Iron), 6);
            Assert.Equal(300 * ResourceCatalog.All[ResourceId.Iron].SellPrice * Economy.ManualSellFactor, earned, 6);
        }

        [Fact]
        public void AutoSell_IgnoresResourcesNotEnabled_AndNeverSellsProducts()
        {
            var s = TestWorld.Empty();
            s.Add(ResourceId.Copper, 500);
            s.Add(ResourceId.HullPanel, 10);
            s.AutoSellKeep[ResourceId.HullPanel] = 0; // 製品は手動売却できない (自動出荷専用)

            Economy.AutoSell(s);

            Assert.Equal(500, s.Get(ResourceId.Copper));
            Assert.Equal(10, s.Get(ResourceId.HullPanel));
        }

        /// <summary>
        /// オフライン (60秒刻み) で中間素材を残量 0 で自動売却しても、下流の生産が細らないこと。
        /// 修正前は下流が1ステップで使えるのが「残量 N」までで、N=0 だと完全に止まっていた。
        /// </summary>
        [Theory]
        [InlineData(0)]
        [InlineData(50)]
        public void Offline_AutoSellOnIntermediate_DoesNotThrottleDownstream(double keep)
        {
            GameState Build()
            {
                var s = TestWorld.Empty();
                TestWorld.Comb(s, new[]
                {
                    // オフライン効率 50%・60秒刻みで 鉄鉱石 240/ステップ → 鉄 96/ステップ、
                    // 鉄板の需要 72/ステップ (> 残量 50 なので、修正前の実装だと 50/ステップで頭打ちになる)
                    (FacilityKind.Miner, ResourceId.IronOre, 16),
                    (FacilityKind.Smelter, ResourceId.Iron, 16),
                    (FacilityKind.Processor, ResourceId.IronPlate, 24),
                });
                return s;
            }

            var baseline = Build();
            var withSell = Build();
            withSell.AutoSellKeep[ResourceId.Iron] = keep;

            for (int i = 0; i < 120; i++)
            {
                FactorySim.Tick(baseline, 60, offlineMode: true);
                FactorySim.Tick(withSell, 60, offlineMode: true);
            }

            double plateBase = baseline.Get(ResourceId.IronPlate);
            double plateSell = withSell.Get(ResourceId.IronPlate);
            Assert.True(plateBase > 0);
            Assert.True(plateSell >= plateBase * 0.95,
                $"keep={keep}: iron plate {plateSell:F1} vs {plateBase:F1} without auto-sell");
            Assert.True(withSell.Credits > 0, "surplus iron should have been sold");
        }
    }
}

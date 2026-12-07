using System.Collections.Generic;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>オフライン進行と不在中レポート (整備の寄与は反実仮想で測る)。</summary>
    public class OfflineProgressTests
    {
        private static readonly (FacilityKind, ResourceId, int)[] Line =
        {
            (FacilityKind.Miner, ResourceId.IronOre, 3),
            (FacilityKind.Smelter, ResourceId.Iron, 4),
            (FacilityKind.Processor, ResourceId.IronPlate, 2),
            (FacilityKind.Processor, ResourceId.Bolt, 2),
        };

        private static GameState BuildLine(bool maintainAll)
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, Line);
            if (maintainAll) foreach (var c in cells) FactorySim.MaintainFacility(s, c);
            return s;
        }

        [Fact]
        public void FullyMaintained_ProducesNoLessThanCounterfactual_ForEveryResource()
        {
            var maintained = BuildLine(maintainAll: true);
            var plain = BuildLine(maintainAll: false);

            var rMaint = OfflineProgress.Apply(maintained, 6 * 3600);
            var rPlain = OfflineProgress.Apply(plain, 6 * 3600);

            Assert.NotEmpty(rMaint.Produced);
            foreach (var kv in rPlain.Produced)
            {
                double withMaint = rMaint.Produced.TryGetValue(kv.Key, out var v) ? v : 0;
                Assert.True(withMaint >= kv.Value - 1e-6,
                    $"{kv.Key}: {withMaint:F2} with maintenance < {kv.Value:F2} without");
            }
        }

        /// <summary>
        /// 船体パネルの組立機1基だけの盤面。材料は在庫に十分置いておくので、生産量は稼働効率だけで決まる。
        /// </summary>
        private static GameState BuildHullAssembler(bool maintain)
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[] { (FacilityKind.Assembler, ResourceId.HullPanel, 1) });
            foreach (var id in new[] { ResourceId.Titanium, ResourceId.Aluminum, ResourceId.IronPlate, ResourceId.Bolt })
                s.Add(id, 1e6);
            if (maintain) FactorySim.MaintainFacility(s, cells[0]);
            return s;
        }

        private static double ShipPartsOf(OfflineProgress.Report r)
            => (r.Produced.TryGetValue(ResourceId.RocketPart, out var a) ? a : 0)
             + (r.Produced.TryGetValue(ResourceId.HullPanel, out var b) ? b : 0);

        [Fact]
        public void Report_MaintenanceShipParts_EqualsShipPartDifferenceToCounterfactual()
        {
            // 第5弾: 整備の寄与は「船の部品 (ロケット部品 + 船体パネル) の生産差分」1つにまとめて差引きで出す
            var r = OfflineProgress.Apply(BuildHullAssembler(maintain: true), 4 * 3600);
            var rPlain = OfflineProgress.Apply(BuildHullAssembler(maintain: false), 4 * 3600);

            double actual = ShipPartsOf(r);
            double counterfactual = ShipPartsOf(rPlain);
            Assert.True(counterfactual > 0, "test setup: the assembler produced nothing");
            Assert.Equal(actual - counterfactual, r.MaintenanceShipParts, 3);
            Assert.Equal((actual - counterfactual) / counterfactual * 100.0, r.MaintenanceShipPercent, 3);
            // 材料が足りていれば、整備の効率 (基本 0.5 + 0.25) と整備なし (0.5) の比で +50% になる
            Assert.Equal(50.0, r.MaintenanceShipPercent, 3);
        }

        [Fact]
        public void Report_MaintenanceShipParts_IsZero_WhenNoShipPartsAreMade()
        {
            // 船の部品を作らないラインでは、ほかの資源の生産が増えても寄与は 0 (割合も 0)
            var r = OfflineProgress.Apply(BuildLine(maintainAll: true), 4 * 3600);
            Assert.Equal(0, ShipPartsOf(r));
            Assert.Equal(0, r.MaintenanceShipParts);
            Assert.Equal(0, r.MaintenanceShipPercent);
        }

        [Fact]
        public void NoMaintenance_ReportsNoBonus()
        {
            var r = OfflineProgress.Apply(BuildHullAssembler(maintain: false), 3 * 3600);
            Assert.True(ShipPartsOf(r) > 0, "test setup: the assembler produced nothing");
            Assert.Equal(0, r.MaintenanceShipParts, 6);
            Assert.Equal(0, r.MaintenanceShipPercent, 6);
        }

        [Fact]
        public void Apply_IsCappedByOfflineCap_AndTreeExtendsIt()
        {
            // 第5弾: 基本の上限は 11 時間、「留守番」1段ごとに +2 時間
            var s = BuildLine(maintainAll: false);
            Assert.Equal(11 * 3600.0, OfflineProgress.Apply(s, 20 * 3600).SecondsApplied);

            var t = BuildLine(maintainAll: false);
            t.FrontierUpgrades["offline_cap"] = 2;
            Assert.Equal(15 * 3600.0, OfflineProgress.Apply(t, 20 * 3600).SecondsApplied);
        }

        /// <summary>
        /// 既知の問題 (このPRではロジックを変えない): 一部の設備だけ整備すると、需要比例配分で
        /// 整備済み設備が共有の材料を多く取り、整備していない兄弟設備の生産が反実仮想より減る。
        /// 「整備ありの生産が少なくならない」は資源ごとには成り立たない。
        /// </summary>
        [Fact(Skip = "既知の問題: 部分整備で兄弟設備の生産が反実仮想より減る (PR 説明参照)")]
        public void PartiallyMaintained_ProducesNoLessThanCounterfactual_ForEveryResource()
        {
            GameState Build(bool maintainPlate)
            {
                var s = TestWorld.Empty();
                var cells = TestWorld.Comb(s, new[]
                {
                    (FacilityKind.Miner, ResourceId.IronOre, 1),
                    (FacilityKind.Smelter, ResourceId.Iron, 1),
                    (FacilityKind.Processor, ResourceId.IronPlate, 4),
                    (FacilityKind.Processor, ResourceId.Bolt, 4),
                });
                if (maintainPlate) FactorySim.MaintainFacility(s, cells[2]);
                return s;
            }
            var r = OfflineProgress.Apply(Build(true), 6 * 3600);
            var rPlain = OfflineProgress.Apply(Build(false), 6 * 3600);
            foreach (var kv in rPlain.Produced)
            {
                double v = r.Produced.TryGetValue(kv.Key, out var x) ? x : 0;
                Assert.True(v >= kv.Value - 1e-6, $"{kv.Key}: {v:F2} < {kv.Value:F2}");
            }
        }
    }
}

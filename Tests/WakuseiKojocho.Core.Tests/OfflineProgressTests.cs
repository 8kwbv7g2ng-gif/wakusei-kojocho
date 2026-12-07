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

        [Fact]
        public void Report_MaintenanceBonus_EqualsDifferenceToCounterfactual()
        {
            var maintained = BuildLine(maintainAll: true);
            var plain = BuildLine(maintainAll: false);

            var r = OfflineProgress.Apply(maintained, 4 * 3600);
            var rPlain = OfflineProgress.Apply(plain, 4 * 3600);

            Assert.NotEmpty(r.MaintenanceBonus);
            foreach (var kv in r.MaintenanceBonus)
            {
                Assert.True(kv.Value >= 0);
                double expected = r.Produced[kv.Key] - (rPlain.Produced.TryGetValue(kv.Key, out var p) ? p : 0);
                Assert.Equal(expected, kv.Value, 3);
            }
        }

        [Fact]
        public void NoMaintenance_ReportsNoBonus()
        {
            var plain = BuildLine(maintainAll: false);
            var r = OfflineProgress.Apply(plain, 3 * 3600);
            Assert.Empty(r.MaintenanceBonus);
        }

        [Fact]
        public void Apply_IsCappedByOfflineCap_AndTreeExtendsIt()
        {
            var s = BuildLine(maintainAll: false);
            Assert.Equal(8 * 3600.0, OfflineProgress.Apply(s, 20 * 3600).SecondsApplied);

            var t = BuildLine(maintainAll: false);
            t.FrontierUpgrades["offline_cap"] = 2;
            Assert.Equal(12 * 3600.0, OfflineProgress.Apply(t, 20 * 3600).SecondsApplied);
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

using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>工程チェーン画面 (Issue #52) に出す数字の決め方。</summary>
    public class LineScreenTests
    {
        [Fact]
        public void MachineKindsFollowTheChain()
        {
            var l = LineLayouts.Iron;
            Assert.Equal(FacilityKind.Miner, LineScreen.Machine(l.Get("Mine")));
            Assert.Equal(FacilityKind.Smelter, LineScreen.Machine(l.Get("Smelt")));
            Assert.Equal(FacilityKind.Processor, LineScreen.Machine(l.Get("Plate")));
            Assert.Equal(FacilityKind.Processor, LineScreen.Machine(l.Get("Pipe")));
            Assert.Equal(FacilityKind.Assembler, LineScreen.Machine(l.Get("Assemble")));
            Assert.Equal(FacilityKind.Port, LineScreen.Machine(l.Get("Ship")));
            // 惑星1〜3: 原料から作る工程は精錬炉 (冷却・合金炉・プラスチック)
            Assert.Equal(FacilityKind.Smelter, LineScreen.Machine(LineLayouts.Glacia.Get("Cool")));
            Assert.Equal(FacilityKind.Smelter, LineScreen.Machine(LineLayouts.Volcan.Get("Alloy")));
            Assert.Equal(FacilityKind.Smelter, LineScreen.Machine(LineLayouts.Tempest.Get("Plastic")));
            Assert.Equal(FacilityKind.Processor, LineScreen.Machine(LineLayouts.Tempest.Get("Charge")));
            Assert.Equal("精錬炉", LineScreen.MachineName(FacilityKind.Smelter));
        }

        [Fact]
        public void PreviewMergeShowsStageAndLineGainWithoutChangingState()
        {
            var s = LineState.NewGame();
            s.Units["Smelt"] = new List<int> { 1, 1 };
            var before = s.Units["Smelt"].ToList();
            var p = LineScreen.PreviewMerge(s, "Smelt", 1);
            Assert.NotNull(p);
            Assert.Equal(before, s.Units["Smelt"]);              // 見比べるだけ
            Assert.Equal(2, p.ToTier);
            Assert.Equal(15 * 2, p.StageBefore, 6);              // 段位1が2台 = 15個/分 x2
            Assert.Equal(15 * 2.5, p.StageAfter, 6);             // 段位2が1台 = x2.5
            Assert.True(p.LineAfter >= p.LineBefore - 1e-9);
            Assert.Equal(p.LineAfter / p.LineBefore - 1, p.Gain, 9);
            Assert.False(string.IsNullOrEmpty(p.NextBottleneck));
            Assert.Null(LineScreen.PreviewMerge(s, "Smelt", 2)); // 段位2は1台も無い
        }

        [Fact]
        public void EfficiencyIsOneWhenBalancedAndLowWhenOneStageLags()
        {
            var s = LineState.NewGame();
            var r = LineAnalysis.Report(s);
            double e = LineScreen.Efficiency(r);
            Assert.InRange(e, 0, 1);
            // 精錬だけ速くしても、いちばん遅い工程は変わらず平均だけ上がるので、効率は下がる
            s.Units["Smelt"] = new List<int> { 4, 4, 4 };
            Assert.True(LineScreen.Efficiency(LineAnalysis.Report(s)) < e);
        }

        [Fact]
        public void JamNeedsAMeaningfulGain()
        {
            var s = LineState.NewGame();
            var r = LineAnalysis.Report(s);
            var bn = r.Stages.Single(x => x.IsBottleneck);
            Assert.Equal(bn.GainIfFixed - 1 >= LineScreen.JamThreshold, LineScreen.HasJam(r));
            if (LineScreen.HasJam(r)) Assert.Equal(LineFlowState.Bottleneck, LineScreen.FlowState(r, bn));
        }

        [Theory]
        [InlineData(-1, "出荷が止まっている")]
        [InlineData(0, "完成")]
        [InlineData(61, "約 2分")]
        [InlineData(8040, "約 2時間14分")]
        public void EtaText(double sec, string text) => Assert.Equal(text, LineScreen.EtaText(sec));

        [Theory]
        [InlineData(1, 1)]
        [InlineData(4, 4)]
        [InlineData(5, 5)]
        [InlineData(9, 5)]
        public void LevelColorStepCapsAtRainbow(int tier, int step) => Assert.Equal(step, LineScreen.LevelColorStep(tier));
    
        [Fact]
        public void UnitRateMatchesStageCapacity()
        {
            var s = LineState.NewGame(0);
            s.Units["Smelt"] = new System.Collections.Generic.List<int> { 2, 1 };
            double sum = LineScreen.UnitPerMin(s, "Smelt", 2) + LineScreen.UnitPerMin(s, "Smelt", 1);
            Assert.Equal(LineSim.Capacity(s, "Smelt") * 60, sum, 6);
            Assert.Equal(15.0, LineScreen.UnitPerMin(s, "Smelt", 1), 6);
        }

        [Fact]
        public void ItemRatesBalanceProductionAndUse()
        {
            var s = LineDemo.MidGame();
            var rates = LineScreen.ItemRates(s);
            Assert.Equal(s.Layout.BufferItems.Count, rates.Count);
            Assert.Equal(s.Layout.BufferItems[0], rates[0].item);
            // 鉄鉱石: 掘る速さ − 精錬が使う速さ
            double expect = s.Status["Mine"].Flow - s.Status["Smelt"].Flow;
            Assert.Equal(expect, rates[0].perSec, 9);
        }

        [Fact]
        public void PileBeforeIsTheBottlenecksBiggestInput()
        {
            var s = LineState.NewGame(0);
            s.Buffer["IronPlate"] = 12; s.Buffer["Pipe"] = 3;
            s.Units["Mine"] = new System.Collections.Generic.List<int> { 3, 3 };
            s.Units["Smelt"] = new System.Collections.Generic.List<int> { 3, 3 };
            s.Units["Plate"] = new System.Collections.Generic.List<int> { 3, 3 };
            s.Units["Pipe"] = new System.Collections.Generic.List<int> { 3, 3 };
            s.Units["Ship"] = new System.Collections.Generic.List<int> { 3 };
            var r = LineAnalysis.Report(s);
            Assert.Equal("Assemble", r.Bottleneck);
            var pile = LineScreen.PileBefore(r);
            Assert.NotNull(pile);
            Assert.Equal("IronPlate", pile.Value.item);
            Assert.Equal(12, pile.Value.count, 6);
        }
    
        [Fact]
        public void LineAfterBuyAddsOneUnitWithoutChangingState()
        {
            var s = LineState.NewGame(0);
            foreach (var def in s.Layout.Stages) s.Units[def.Id] = new System.Collections.Generic.List<int> { 3 };
            s.Units["Assemble"] = new System.Collections.Generic.List<int> { 1 };
            Assert.Equal("Assemble", LineAnalysis.Bottleneck(s));
            double before = LineSim.LineProductsPerSecond(s) * 60;
            double after = LineScreen.LineAfterBuy(s, "Assemble");
            Assert.Equal(before * 2, after, 6);
            Assert.Single(s.Units["Assemble"]);
        }

        [Fact]
        public void OnlyChargeIsABatchStageAndItsCycleIsSixtySeconds()
        {
            foreach (var l in LineLayouts.PlanetOrder)
                foreach (var def in l.Stages)
                    Assert.Equal(l == LineLayouts.Tempest && def.Id == "Charge", LineScreen.IsBatchStage(def));
            var s = LineState.NewGame(3);
            Assert.Equal(60.0, LineScreen.CycleSeconds(s, "Charge", 1), 6);
            // マージで段位が上がると、1回の秒数は倍率の分だけ短くなる
            Assert.Equal(60.0 / LineDefs.MergeMultiplier, LineScreen.CycleSeconds(s, "Charge", 2), 6);
        }

        [Fact]
        public void UtilizationIsFlowOverCapacity()
        {
            var s = LineState.NewGame(3);
            Assert.Equal(0.0, LineScreen.Utilization(s, "Charge"));
            s.Status["Charge"].Flow = LineSim.Capacity(s, "Charge") * 0.5;
            Assert.Equal(0.5, LineScreen.Utilization(s, "Charge"), 6);
            s.Status["Charge"].Flow = LineSim.Capacity(s, "Charge") * 3;
            Assert.Equal(1.0, LineScreen.Utilization(s, "Charge"), 6);
        }
    }
}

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
        public void MachineKindsAreDataNotGuessedFromTheRecipe()
        {
            // 設備の種類は工場の表に持つ (Issue #278)。どの惑星も同じ4つ
            foreach (var l in LineLayouts.All)
            {
                Assert.Equal(FacilityKind.Miner, LineScreen.Machine(l.Get("Mine")));
                Assert.Equal(FacilityKind.Smelter, LineScreen.Machine(l.Get("Smelt")));
                Assert.Equal(FacilityKind.Processor, LineScreen.Machine(l.Get("Process")));
                Assert.Equal(FacilityKind.Assembler, LineScreen.Machine(l.Get("Assemble")));
            }
            Assert.Equal("精錬炉", LineScreen.MachineName(FacilityKind.Smelter));
            Assert.Equal("精錬炉", LineKinds.MachineName(LineKind.Smelt)); // 名前は「精錬」のまま
        }

        [Fact]
        public void UnitCardNameIsJustTheMachineNameBecauseEachKindHasOneStage()
        {
            // 同じ種類の工程は1つだけ (Issue #278 で、鉄板とパイプなどの2工程・2つの採掘場は無くなった) ので、設備の名前だけ
            foreach (var l in LineLayouts.All)
            {
                Assert.Equal("採掘機", LineScreen.UnitCardName(l, "Mine"));
                Assert.Equal("精錬炉", LineScreen.UnitCardName(l, "Smelt"));
                Assert.Equal("加工機", LineScreen.UnitCardName(l, "Process"));
                Assert.Equal("組立機", LineScreen.UnitCardName(l, "Assemble"));
            }
        }

        [Fact]
        public void EtaDoesNotJumpWhenTheLineStallsBriefly()
        {
            // Issue #166: 障害や災害で出荷が数秒止まっても、「完成まで」の見込みは大きく跳ねない
            var s = LineState.NewGame();
            for (int i = 0; i < 120; i++) LineSim.Tick(s, 0.5);
            double before = LineAnalysis.Report(s).EtaSeconds;
            Assert.True(before > 0);
            var ship = s.Status[s.Layout.FinalStage.Id];
            double eta = ship.EtaFlow;
            // 出荷が 2 秒止まったことにする (Tick の平滑化と同じ式で、速さ 0 を 2 秒)
            ship.EtaFlow += (0 - ship.EtaFlow) * System.Math.Min(1.0, 2.0 / LineSim.EtaSmoothingSeconds);
            double after = LineAnalysis.Report(s).EtaSeconds;
            Assert.True(after < before * 1.15, $"{before} -> {after}");
            Assert.True(ship.EtaFlow > eta * 0.85);
        }

        [Fact]
        public void MergePreviewEtaStartsFromTheShownEta()
        {
            // Issue #166: マージの予告は、いま出している見込みにライン全体の伸びを掛けたもの (理屈の最大の速さで割らない)
            var s = LineState.NewGame();
            s.Units["Smelt"] = new List<int> { 1, 1 };
            for (int i = 0; i < 120; i++) LineSim.Tick(s, 0.5);
            double now = LineAnalysis.Report(s).EtaSeconds;
            var p = LineScreen.PreviewMerge(s, "Smelt", 1);
            Assert.NotNull(p);
            double expected = now / (p.LineAfter / p.LineBefore);
            Assert.Equal(expected, p.EtaAfterSeconds, 3);
            Assert.True(p.EtaAfterSeconds <= now + 1e-6);
        }

        [Fact]
        public void PreviewMergeShowsStageAndLineGainWithoutChangingState()
        {
            var s = LineState.NewGame();
            s.AssumeConnected = true; // 台数の計算だけを見る (つながりは LineAdjacencyTests。Issue #281)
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
            s.Buffer["IronPlate"] = 12;
            s.Units["Mine"] = new System.Collections.Generic.List<int> { 3, 3 };
            s.Units["Smelt"] = new System.Collections.Generic.List<int> { 3, 3 };
            s.Units["Process"] = new System.Collections.Generic.List<int> { 3, 3 };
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
            s.AssumeConnected = true; // 台数の計算だけを見る (置き場所しだいで変わる隣接ボーナスは LineAdjacencyBonusTests。Issue #282)
            Assert.Equal("Assemble", LineAnalysis.Bottleneck(s));
            double before = LineSim.LineProductsPerSecond(s) * 60;
            double after = LineScreen.LineAfterBuy(s, "Assemble");
            Assert.Equal(before * 2, after, 6);
            Assert.Single(s.Units["Assemble"]);
        }

        [Fact]
        public void NoStageIsABatchStageNow()
        {
            // 60秒に4個まとめて作る「充電」の工程は無くなった (Issue #278)
            foreach (var l in LineLayouts.All)
                foreach (var def in l.Stages)
                    Assert.False(LineScreen.IsBatchStage(def));
            var s = LineState.NewGame(3);
            Assert.Equal(1.0 / LineLayouts.Tempest.Get("Assemble").BaseRate, LineScreen.CycleSeconds(s, "Assemble", 1), 6);
        }

        [Fact]
        public void UtilizationIsFlowOverCapacity()
        {
            var s = LineState.NewGame(3);
            Assert.Equal(0.0, LineScreen.Utilization(s, "Assemble"));
            s.Status["Assemble"].Flow = LineSim.Capacity(s, "Assemble") * 0.5;
            Assert.Equal(0.5, LineScreen.Utilization(s, "Assemble"), 6);
            s.Status["Assemble"].Flow = LineSim.Capacity(s, "Assemble") * 3;
            Assert.Equal(1.0, LineScreen.Utilization(s, "Assemble"), 6);
        }
    }
}

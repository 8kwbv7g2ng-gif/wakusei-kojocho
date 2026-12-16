using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>惑星1〜4 の工場 (グレイシア・ヴォルカン・テンペスト・エリュシオン) と、惑星番号から工場・台数の上限が決まること。</summary>
    public class LinePlanetTests
    {
        [Theory]
        [InlineData(0, "iron")]
        [InlineData(1, "glacia")]
        [InlineData(2, "volcan")]
        [InlineData(3, "tempest")]
        [InlineData(4, "elysion")]
        [InlineData(5, "iron")]     // 2周目は同じ5つを同じ順で
        [InlineData(8, "tempest")]
        [InlineData(9, "elysion")]
        [InlineData(-1, "iron")]
        public void PlanetPicksItsFactory(int planet, string id)
            => Assert.Equal(id, LineLayouts.ForPlanet(planet).Id);

        [Theory]
        [InlineData(0, "プロメテウス", "iron")]
        [InlineData(3, "テンペスト", "tempest")]
        [InlineData(4, "エリュシオン", "elysion")]
        [InlineData(5, "プロメテウス", "iron")]     // 2周目
        [InlineData(8, "テンペスト", "tempest")]
        [InlineData(9, "エリュシオン", "elysion")]
        [InlineData(13, "テンペスト", "tempest")]   // 3周目
        [InlineData(-1, "プロメテウス", "iron")]
        public void NameAndFactoryStayInStep(int planet, string name, string factory)
        {
            Assert.Equal(name, LineLayouts.PlanetName(planet));
            Assert.Equal(factory, LineLayouts.ForPlanet(planet).Id);
            Assert.Equal(LineLayouts.PlanetIndex(planet), LineLayouts.PlanetOrder.ToList().IndexOf(LineLayouts.ForPlanet(planet)));
            if (planet >= 0) Assert.Equal($"惑星{planet} {name}", LineEscape.IntroTitle(planet));
        }

        [Fact]
        public void EveryFactoryHasItsOwnName()
        {
            Assert.Equal(LineLayouts.PlanetOrder.Count, PlanetSetup.PlanetNames.Length);
            for (int p = 0; p < 30; p++)
                Assert.Equal(PlanetSetup.PlanetNames[LineLayouts.PlanetIndex(p)], LineLayouts.PlanetName(p));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void NewPlanetHasTheSameBoardWithOneUnitPerStage(int planet)
        {
            var s = LineState.NewGame(planet);
            // 台数の上限は盤の広さに置き換わった (#280): どの惑星でも同じ盤 (6×7)。各工程の1台は盤に置いてある
            Assert.Equal(LineBoard.DefaultCols, s.Board.Cols);
            Assert.Equal(LineBoard.DefaultRows, s.Board.Rows);
            Assert.Equal(s.Layout.Stages.Count, s.Board.Pieces.Count);
            // 新しい惑星は各工程に段位1が1台ずつ・始めのお金から
            Assert.All(s.Layout.Stages, d => Assert.Equal(new List<int> { 1 }, s.Units[d.Id]));
            Assert.Equal(LineDefs.StartCredits, s.Credits);
        }

        [Fact]
        public void EveryPlanetIsTheSameFourStagesWithItsOwnNumbers()
        {
            // 惑星のひねり (合流・取り合い・充電) は廃止 (2026-12-16 決定)。違いは物の名前・値段・目標だけ
            Assert.Equal(5, LineLayouts.PlanetOrder.Count);
            Assert.Same(LineLayouts.Elysion, LineLayouts.PlanetOrder[4]);
            foreach (var l in LineLayouts.PlanetOrder)
            {
                Assert.Equal(new[] { "Mine", "Smelt", "Process", "Assemble" }, l.Stages.Select(d => d.Id).ToArray());
                Assert.All(l.Stages, d => Assert.True(d.Inputs.Count <= 1));
            }
            Assert.Equal("SolarPanel", LineLayouts.Elysion.Product);
            Assert.Equal("冷却ユニット", LineLayouts.Glacia.ItemName(LineLayouts.Glacia.Product));
            Assert.Equal("合金フレーム", LineLayouts.Volcan.ItemName(LineLayouts.Volcan.Product));
            Assert.Equal("充電済みバッテリー", LineLayouts.Tempest.ItemName(LineLayouts.Tempest.Product));
            Assert.Equal(1, LineFrontier.Lap(5));
            Assert.Equal(0, LineFrontier.Lap(4));
        }

        [Fact]
        public void IntroNamesTheChainInsteadOfATwist()
        {
            Assert.Equal("鉄鉱石 → 鉄 → 鉄板 → 燃料タンク", LineEscape.ChainOf(0));
            Assert.Contains(LineEscape.ChainOf(1), LineEscape.IntroBody(1));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void EveryPlanetTreeHasASpeedSkillForEachStage(int planet)
        {
            var s = LineState.NewGame(planet);
            var ids = LineTree.Nodes(s).Select(n => n.Id).ToHashSet();
            Assert.All(s.Layout.Stages, d => Assert.Contains(d.SpeedNode, ids));
            // 共通のスキル (置き場・売値・割引・マージ技術・枠) はどの惑星にもある
            foreach (var id in new[] { "buffer", "sale", "discount", "merge_tech", "extra_slot" }) Assert.Contains(id, ids);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void PlanetSaveRoundTrips(int planet)
        {
            var s = LineDemo.MidGame(planet);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(planet, back.Planet);
            Assert.Same(s.Layout, back.Layout);
            foreach (var d in s.Layout.Stages) Assert.Equal(s.Units[d.Id], back.Units[d.Id]);
            foreach (var item in s.Layout.BufferItems) Assert.Equal(s.Buffer[item], back.Buffer[item], 9);
        }

        [Fact]
        public void EveryPlanetHasAPositiveGoal()
        {
            // 目標 (Cr) は試算で、どの惑星も酸素10分の中に収まるように合わせた (Tools/line_sim.py --shop)。ここでは正の値かだけを見る
            foreach (var l in LineLayouts.PlanetOrder)
                Assert.True(l.ShipRequirement > 0 && l.ProductPrice > 0);
        }
    }
}

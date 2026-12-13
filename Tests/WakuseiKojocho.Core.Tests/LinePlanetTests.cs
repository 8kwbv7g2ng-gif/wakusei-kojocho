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

        [Fact]
        public void Elysion_ThreeFlowsMerge_AndQuartzIsShared()
        {
            var l = LineLayouts.Elysion;
            Assert.Equal(5, LineLayouts.PlanetOrder.Count);
            Assert.Same(l, LineLayouts.PlanetOrder[4]);
            Assert.Equal("SolarPanel", l.Product);
            Assert.Equal(3, l.Get("Assemble").Inputs.Count); // ガラス・シリコン・導線の3本が合流
            int quartzUsers = l.Stages.Count(d => d.Inputs.Any(x => x.item == "Quartz"));
            Assert.Equal(2, quartzUsers);                    // 石英をガラスとシリコンが取り合う
            Assert.Equal(FacilityKind.Smelter, LineScreen.Machine(l.Get("Glass")));
            Assert.Equal(FacilityKind.Smelter, LineScreen.Machine(l.Get("Silicon")));
            Assert.Equal(FacilityKind.Processor, LineScreen.Machine(l.Get("Wire")));
            Assert.Equal(FacilityKind.Assembler, LineScreen.Machine(l.Get("Assemble")));
            Assert.Contains("締めくくり", LineEscape.TwistOf(4));
            Assert.Equal(1, LineFrontier.Lap(5));
            Assert.Equal(0, LineFrontier.Lap(4));
        }

        [Theory]
        [InlineData(0, 3)]
        [InlineData(1, 4)]
        [InlineData(2, 5)]
        [InlineData(3, 6)]
        public void SlotCapGrowsOnePerPlanet(int planet, int cap)
        {
            var s = LineState.NewGame(planet);
            Assert.Equal(cap, LineShop.SlotCap(s));
            // 新しい惑星は各工程に段位1が1台ずつ・始めのお金から
            Assert.All(s.Layout.Stages, d => Assert.Equal(new List<int> { 1 }, s.Units[d.Id]));
            Assert.Equal(LineDefs.StartCredits, s.Credits);
        }

        [Fact]
        public void GlaciaJoinsTwoFlows()
        {
            var l = LineLayouts.Glacia;
            // 冷却ユニット1個 = パイプ1 (鉄2 = 鉄鉱石2) ＋ 冷却材2 (氷結水2)
            var c = l.Stages.ToDictionary(d => d.Id, d => d.CyclesPerProduct);
            Assert.Equal(new Dictionary<string, double>
            {
                ["Mine"] = 2, ["MineIce"] = 2, ["Smelt"] = 2, ["Cool"] = 2, ["Pipe"] = 1, ["Assemble"] = 1, ["Ship"] = 1,
            }, c);
            Assert.Equal(5, l.Columns);
            Assert.Equal(2, l.Get("Pipe").Column);
            Assert.Equal(1, l.Get("Cool").Column);
            Assert.Equal("冷却ユニット", l.ItemName(l.Product));
            Assert.Equal("冷却材", l.ItemName("Coolant"));
            Assert.Equal("氷結水", l.ItemName("IceWater"));
        }

        [Fact]
        public void VolcanSharesIronBetweenAlloyAndBolts()
        {
            var l = LineLayouts.Volcan;
            var c = l.Stages.ToDictionary(d => d.Id, d => d.CyclesPerProduct);
            // 合金フレーム1個 = 鋼板2 (鋼鉄2 = 鉄4＋石炭2) ＋ ボルト4 (2回 = 鉄2)。鉄は 6
            Assert.Equal(2, c["SteelPlate"]);
            Assert.Equal(2, c["Bolt"]);
            Assert.Equal(2, c["Alloy"]);
            Assert.Equal(6, c["Smelt"]);
            Assert.Equal(2, c["MineCoal"]);
            Assert.Equal(6, l.Columns);
            Assert.Equal("合金フレーム", l.ItemName(l.Product));
            // 鉄は合金炉とボルトの2つが使う
            Assert.Equal(2, l.Stages.Count(d => d.Inputs.Any(i => i.item == "Iron")));
        }

        [Fact]
        public void TempestChargesFourAtOnce()
        {
            var l = LineLayouts.Tempest;
            var charge = l.Get("Charge");
            Assert.Equal(4, charge.OutputCount);
            Assert.Equal(0.25, charge.CyclesPerProduct, 9);   // 1回で4個
            Assert.Equal(60, 1 / charge.BaseRate, 9);          // 1回60秒
            Assert.Equal(6, l.Columns);
            Assert.Equal("充電済みバッテリー", l.ItemName(l.Product));
            Assert.Equal("バッテリー", l.ItemName("Battery"));
            Assert.Contains(LineTree.Nodes(LineState.NewGame(3)), n => n.Id == "speed_charge");
        }

        [Fact]
        public void ChargingFillsTheChargedPileFourPerCycle()
        {
            // 充電の前にバッテリーが十分あれば、段位1の1台で 60秒に 4個 (出荷された分も数える)
            var s = LineState.NewGame(3);
            s.Buffer["Battery"] = 40;
            double before = s.Buffer["ChargedBattery"];
            for (int i = 0; i < 60; i++) LineSim.Tick(s, 1.0);
            Assert.Equal(4.0, s.Buffer["ChargedBattery"] + s.Shipped - before, 6);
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

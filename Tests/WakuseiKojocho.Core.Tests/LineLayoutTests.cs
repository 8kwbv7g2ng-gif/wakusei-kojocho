using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>工場の表 (LineLayout) から自動で決まるもの (回る回数・列・置き場・スキル) と、表の確かめ。工程は全惑星共通の4つ (Issue #278)。</summary>
    public class LineLayoutTests
    {
        private static Dictionary<string, double> Cycles(LineLayout l) => l.Stages.ToDictionary(s => s.Id, s => s.CyclesPerProduct);

        [Fact]
        public void EveryLayoutHasTheFourSharedKindsInOrder()
        {
            foreach (var l in LineLayouts.All)
            {
                Assert.Equal(LineKinds.All, l.Stages.Select(s => s.Kind).ToArray());
                Assert.Equal(new[] { "Mine", "Smelt", "Process", "Assemble" }, l.Stages.Select(s => s.Id).ToArray());
                Assert.Equal(new[] { "採掘", "精錬", "加工", "組立" }, l.Stages.Select(s => s.Name).ToArray()); // 名前は「精錬」のまま
                Assert.Equal(4, l.Columns);
                Assert.Same(l.Stages[3], l.FinalStage);
                Assert.Equal(l.Product, l.FinalStage.Output);
                Assert.All(l.Stages, s => Assert.Equal((s.Column, 0, 1), (Array.IndexOf(LineKinds.All, s.Kind), s.Lane, s.LaneCount)));
            }
        }

        [Fact]
        public void SpeedSkillsAreTheSameFourForEveryPlanet()
        {
            foreach (var l in LineLayouts.All)
                Assert.Equal(new[] { "speed_mine", "speed_smelt", "speed_process", "speed_assemble" }, l.SpeedGroups.Select(g => g.NodeId).ToArray());
            // 出荷・充電・冷却・合金の増速は無い
            foreach (var id in new[] { "speed_ship", "speed_charge", "speed_cool", "speed_alloy" })
                Assert.Null(LineTree.Find(LineLayouts.Iron, id));
        }

        [Fact]
        public void IronLayoutDerivesTheCycles()
        {
            // 燃料タンク1個 = 鉄板2 = 鉄2 = 鉄鉱石2
            Assert.Equal(new Dictionary<string, double> { ["Mine"] = 2, ["Smelt"] = 2, ["Process"] = 2, ["Assemble"] = 1 }, Cycles(LineLayouts.Iron));
            // 出荷品は置き場に置かず、そのまま売る
            Assert.Equal(new[] { "IronOre", "Iron", "IronPlate" }, LineLayouts.Iron.BufferItems);
            Assert.Equal("FuelTank", LineLayouts.Iron.Product);
            Assert.Equal(4000, LineLayouts.Iron.ShipRequirement);
        }

        [Fact]
        public void IronRecipesMatchTheResourceCatalog()
        {
            // 鉄ラインのレシピは旧核と共通の資源カタログと同じ (表に写したときの書き間違いを防ぐ)。組立は鉄板2 (パイプを使わない1本ライン)
            foreach (var def in LineLayouts.Iron.Stages.Where(s => s.Kind != LineKind.Assemble))
            {
                var r = (ResourceId)Enum.Parse(typeof(ResourceId), def.Output);
                var want = ResourceCatalog.All[r].Recipe.Select(kv => (kv.Key.ToString(), kv.Value)).OrderBy(x => x.Item1).ToList();
                var got = def.Inputs.Select(x => (x.item, x.count)).OrderBy(x => x.item).ToList();
                Assert.Equal(want, got);
                Assert.Equal(ResourceCatalog.All[r].OutputCount, def.OutputCount);
            }
            Assert.Equal(ResourceCatalog.All[ResourceId.FuelTank].SellPrice, LineLayouts.Iron.ProductPrice);
        }

        [Fact]
        public void SampleLayoutHandlesOutputCount()
        {
            // 見本: ベアリング1個 = ボルト2本 = ボルトの工程 1回 (1回で2本) = 鉄 1 = 鉄鉱石 1
            var c = Cycles(LineLayouts.Sample);
            Assert.Equal(1, c["Assemble"]);
            Assert.Equal(1, c["Process"]);
            Assert.Equal(1, c["Smelt"]);
            Assert.Equal(1, c["Mine"]);
        }

        [Fact]
        public void OutputCountAddsThatManyToTheBuffer()
        {
            var s = LineState.NewGame(0, LineLayouts.Sample);
            s.AssumeConnected = true; // 1 つの工程だけを見る試験: 位置は関係ない (Issue #281)
            s.Buffer["Iron"] = 10;
            // ボルトだけを見る: 1秒で 0.1回 → 0.2本
            foreach (var def in LineLayouts.Sample.Stages) if (def.Id != "Process") s.Units[def.Id].Clear();
            LineSim.Tick(s, 1.0);
            Assert.Equal(0.2, s.Stock("Bolt"), 9);
            Assert.Equal(10 - 0.1, s.Stock("Iron"), 9);
        }

        [Fact]
        public void FinalStageSellsItsOutputDirectlyWithoutAShippingStage()
        {
            // 出荷は盤面外の常設: 組立が作った出荷品はそのまま売れて、置き場には残らない
            var s = LineState.NewGame(0, LineLayouts.Sample);
            s.AssumeConnected = true; // 1 つの工程だけを見る試験: 位置は関係ない (Issue #281)
            s.Buffer["Bolt"] = 10;
            foreach (var def in LineLayouts.Sample.Stages) if (def.Id != "Assemble") s.Units[def.Id].Clear();
            double earned = LineSim.Tick(s, 1.0); // 組立 0.05回/秒 → 1個 0.05
            Assert.Equal(0.05, s.Shipped, 9);
            Assert.Equal(0.05 * LineLayouts.Sample.ProductPrice, earned, 9);
            Assert.Equal(10 - 0.05 * 2, s.Stock("Bolt"), 9);
            Assert.Equal(0, s.Stock("Bearing"), 9);
            Assert.False(s.Buffer.ContainsKey("Bearing"));
        }

        [Fact]
        public void SpeedSkillCoversItsOwnStage()
        {
            var s = LineState.NewGame(0, LineLayouts.Sample);
            double smelt = LineSim.Capacity(s, "Smelt"), process = LineSim.Capacity(s, "Process");
            s.Tree["speed_smelt"] = 1;
            Assert.Equal(smelt * 1.25, LineSim.Capacity(s, "Smelt"), 9);
            Assert.Equal(process, LineSim.Capacity(s, "Process"), 9);
        }

        [Fact]
        public void TreeNodesComeFromTheLayout()
        {
            foreach (var l in LineLayouts.All)
            {
                var ids = l.TreeNodes.Select(n => n.Id).ToList();
                Assert.Equal(ids.Count, ids.Distinct().Count());
                foreach (var g in l.SpeedGroups) Assert.Contains(g.NodeId, ids);
                foreach (var def in l.Stages) Assert.NotNull(LineTree.Find(l, def.SpeedNode));
                foreach (var n in l.TreeNodes)
                    foreach (var (id, _) in n.Requires) Assert.NotNull(LineTree.Find(l, id));
            }
            // 出荷の値上げの説明は、その工場の出荷品の名前
            Assert.Contains("燃料タンク", LineTree.Find(LineLayouts.Iron, LineTree.SaleNode).EffectText(0));
            Assert.Contains("ベアリング", LineTree.Find(LineLayouts.Sample, LineTree.SaleNode).EffectText(0));
        }

        [Fact]
        public void BottleneckUsesDerivedCycles()
        {
            // 見本の初期: 鉄鉱石 1.0/1、鉄 0.25/1、ボルトの工程 0.1/1、組立 0.05/1 → 組立が一番遅い
            var s = LineState.NewGame(0, LineLayouts.Sample);
            Assert.Equal("Assemble", LineAnalysis.Bottleneck(s));
            s.Units["Assemble"] = new List<int> { 2 };
            Assert.Equal("Process", LineAnalysis.Bottleneck(s));
        }

        [Fact]
        public void ItemNamesFallBackToTheCatalog()
        {
            Assert.Equal("燃料タンク", LineLayouts.Iron.ItemName("FuelTank"));
            Assert.Equal("ベアリング", LineLayouts.Sample.ItemName("Bearing"));
            Assert.Equal("NoSuchThing", LineLayouts.Iron.ItemName("NoSuchThing"));
        }

        // ---- 表の確かめ (おかしな表は作れない) ----

        private static LineStageDef S(LineKind kind, string output, params (string, double)[] inputs)
            => new LineStageDef { Id = kind.ToString(), Name = kind.ToString(), Kind = kind, Output = output, Inputs = inputs, BaseRate = 1, BasePrice = 10 };

        private static LineStageDef[] Valid() => new[]
        {
            S(LineKind.Mine, "Ore"), S(LineKind.Smelt, "Bar", ("Ore", 1)), S(LineKind.Process, "Part", ("Bar", 2)), S(LineKind.Assemble, "P", ("Part", 1)),
        };

        private static string Fails(params LineStageDef[] stages)
            => Assert.Throws<ArgumentException>(() => LineLayout.Create("x", "テスト", "P", 10, 100, stages)).Message;

        [Fact]
        public void ValidLayoutIsAccepted()
        {
            var l = LineLayout.Create("x", "テスト", "P", 10, 100, Valid());
            Assert.Equal(2, l.Get("Smelt").CyclesPerProduct);
            Assert.Equal("Assemble", l.FinalStage.Id);
        }

        [Fact]
        public void ShipStageIsNotAllowed()
        {
            var v = Valid().ToList();
            v.Add(new LineStageDef { Id = "Ship", Name = "出荷", Kind = LineKind.Assemble, Output = null, Inputs = new[] { ("P", 1.0) }, BaseRate = 1, BasePrice = 10 });
            Assert.Contains("出荷の工程は置かない", Fails(v.ToArray()));
        }

        [Fact]
        public void StageCountMustBeFour()
            => Assert.Contains("工程は 4 つ", Fails(Valid().Take(3).ToArray()));

        [Fact]
        public void KindsMustFollowTheFixedOrder()
        {
            var v = Valid();
            (v[1], v[2]) = (v[2], v[1]);
            Assert.Contains("番目の工程は", Fails(v));
        }

        [Fact]
        public void EachStageMustUseOnlyThePreviousOutput()
        {
            var v = Valid();
            v[2] = S(LineKind.Process, "Part", ("Ore", 1)); // 1つ飛ばした材料 (合流・取り合いの元) は作れない
            Assert.Contains("1工程1ライン", Fails(v));
            v = Valid();
            v[3] = S(LineKind.Assemble, "P", ("Part", 1), ("Bar", 1));
            Assert.Contains("1工程1ライン", Fails(v));
        }

        [Fact]
        public void MineMustNotUseMaterials()
        {
            var v = Valid();
            v[0] = S(LineKind.Mine, "Ore", ("Rock", 1));
            Assert.Contains("採掘は材料を使わない", Fails(v));
        }

        [Fact]
        public void FinalOutputMustBeTheProduct()
        {
            var v = Valid();
            v[3] = S(LineKind.Assemble, "Q", ("Part", 1));
            Assert.Contains("組立の出力は出荷品 P", Fails(v));
        }

        [Fact]
        public void DuplicateOutputIsRejected()
        {
            var v = Valid();
            v[2] = S(LineKind.Process, "Bar", ("Bar", 2));
            Assert.Contains("Bar を作る工程が2つある", Fails(v));
        }
    }
}

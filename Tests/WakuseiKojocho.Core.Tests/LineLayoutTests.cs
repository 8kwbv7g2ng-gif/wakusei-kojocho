using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>工場の表 (LineLayout) から自動で決まるもの (回る回数・列と段・置き場・スキル) と、表の確かめ。</summary>
    public class LineLayoutTests
    {
        private static Dictionary<string, double> Cycles(LineLayout l) => l.Stages.ToDictionary(s => s.Id, s => s.CyclesPerProduct);

        [Fact]
        public void IronLayoutDerivesTheSliceNumbers()
        {
            // 縦切り (PR #51) で手で書いていた「燃料タンク1個あたりに回る回数」と同じになる
            var c = Cycles(LineLayouts.Iron);
            Assert.Equal(new Dictionary<string, double>
            {
                ["Mine"] = 4, ["Smelt"] = 4, ["Plate"] = 2, ["Pipe"] = 1, ["Assemble"] = 1, ["Ship"] = 1
            }, c);
            Assert.Equal(new[] { "IronOre", "Iron", "IronPlate", "Pipe", "FuelTank" }, LineLayouts.Iron.BufferItems);
            Assert.Equal("Ship", LineLayouts.Iron.ShipStage.Id);
            Assert.Equal("FuelTank", LineLayouts.Iron.Product);
            Assert.Equal(4000, LineLayouts.Iron.ShipRequirement); // Issue #179 (変更前 2500)
        }

        [Fact]
        public void IronLayoutPlacesStagesLikeTheSliceScreen()
        {
            // 5列。3列目は鉄板 (上) とパイプ (下) の2段
            var l = LineLayouts.Iron;
            Assert.Equal(5, l.Columns);
            var col = l.Stages.ToDictionary(s => s.Id, s => (s.Column, s.Lane, s.LaneCount));
            Assert.Equal((0, 0, 1), col["Mine"]);
            Assert.Equal((1, 0, 1), col["Smelt"]);
            Assert.Equal((2, 0, 2), col["Plate"]);
            Assert.Equal((2, 1, 2), col["Pipe"]);
            Assert.Equal((3, 0, 1), col["Assemble"]);
            Assert.Equal((4, 0, 1), col["Ship"]);
        }

        [Fact]
        public void IronRecipesMatchTheResourceCatalog()
        {
            // 鉄ラインのレシピは旧核と共通の資源カタログと同じ (表に写したときの書き間違いを防ぐ)
            foreach (var def in LineLayouts.Iron.Stages.Where(s => !s.IsShip))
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
        public void SampleLayoutHandlesJoiningAndSharing()
        {
            // 見本: 鋼鉄は組立1＋バネ1 = 2 (合金炉 2回)、石炭は 2、鉄は 合金炉 2回 x2 ＋ ボルト 1回 = 5、ボルトは1回で2本
            var c = Cycles(LineLayouts.Sample);
            Assert.Equal(1, c["Ship"]);
            Assert.Equal(1, c["Assemble"]);
            Assert.Equal(1, c["Spring"]);
            Assert.Equal(1, c["Bolt"]);
            Assert.Equal(2, c["Alloy"]);
            Assert.Equal(2, c["MineCoal"]);
            Assert.Equal(5, c["Smelt"]);
            Assert.Equal(5, c["Mine"]);
            var col = LineLayouts.Sample.Stages.ToDictionary(s => s.Id, s => s.Column);
            Assert.Equal(0, col["Mine"]);
            Assert.Equal(0, col["MineCoal"]);
            Assert.Equal(1, col["Smelt"]);
            Assert.Equal(2, col["Alloy"]);   // 鉄 (1列目) と石炭 (0列目) の右
            Assert.Equal(2, col["Bolt"]);
            Assert.Equal(3, col["Spring"]);
            Assert.Equal(4, col["Assemble"]);
            Assert.Equal(5, col["Ship"]);
            Assert.Equal(6, LineLayouts.Sample.Columns);
        }

        [Fact]
        public void OutputCountAddsThatManyToTheBuffer()
        {
            var s = LineState.NewGame(0, LineLayouts.Sample);
            s.Buffer["Iron"] = 10;
            // ボルトだけを見る: 1秒で 0.1回 → 0.2本
            foreach (var def in LineLayouts.Sample.Stages) if (def.Id != "Bolt") s.Units[def.Id].Clear();
            LineSim.Tick(s, 1.0);
            Assert.Equal(0.2, s.Stock("Bolt"), 9);
            Assert.Equal(10 - 0.1, s.Stock("Iron"), 9);
        }

        [Fact]
        public void SharedMaterialIsSplitByDemand()
        {
            // 鉄が足りないとき、合金炉 (1回に鉄2) とボルト (1回に鉄1) は使いたい量の比で分け合う (同じ率で絞られる)
            var s = LineState.NewGame(0, LineLayouts.Sample);
            s.Buffer["Iron"] = 0.1;
            s.Buffer["Coal"] = 10;
            foreach (var id in new[] { "Mine", "MineCoal", "Smelt", "Spring", "Assemble", "Ship" }) s.Units[id].Clear();
            LineSim.Tick(s, 1.0);
            // 使いたい鉄: 合金炉 0.1x2 + ボルト 0.1x1 = 0.3。あるのは 0.1 → どちらも 1/3 で回る
            Assert.Equal(0.1 / 3, s.Stock("Steel"), 9);
            Assert.Equal(0.1 / 3 * 2, s.Stock("Bolt"), 9);
            Assert.Equal(0, s.Stock("Iron"), 9);
        }

        [Fact]
        public void SpeedSkillCanCoverSeveralStages()
        {
            var s = LineState.NewGame(0, LineLayouts.Sample);
            double smelt = LineSim.Capacity(s, "Smelt"), alloy = LineSim.Capacity(s, "Alloy"), mine = LineSim.Capacity(s, "Mine");
            s.Tree["speed_smelt"] = 1;
            Assert.Equal(smelt * 1.25, LineSim.Capacity(s, "Smelt"), 9);
            Assert.Equal(alloy * 1.25, LineSim.Capacity(s, "Alloy"), 9);
            Assert.Equal(mine, LineSim.Capacity(s, "Mine"), 9);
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
            Assert.Contains("鉄板とパイプ", LineTree.Find(LineLayouts.Iron, "speed_process").EffectText(0));
        }

        [Fact]
        public void BottleneckUsesDerivedCycles()
        {
            // 見本の初期: 鉄は 0.25/5 = 0.05、合金炉 0.1/2 = 0.05、組立 0.05/1 = 0.05、出荷 0.06 … 並んだら上流 (精錬)
            var s = LineState.NewGame(0, LineLayouts.Sample);
            Assert.Equal("Smelt", LineAnalysis.Bottleneck(s));
            s.Units["Smelt"] = new List<int> { 2 };
            Assert.Equal("Alloy", LineAnalysis.Bottleneck(s));
        }

        [Fact]
        public void ItemNamesFallBackToTheCatalog()
        {
            Assert.Equal("燃料タンク", LineLayouts.Iron.ItemName("FuelTank"));
            Assert.Equal("ベアリング", LineLayouts.Sample.ItemName("Bearing"));
            Assert.Equal("NoSuchThing", LineLayouts.Iron.ItemName("NoSuchThing"));
        }

        // ---- 表の確かめ (おかしな表は作れない) ----

        private static LineStageDef S(string id, string output, params (string, double)[] inputs)
            => new LineStageDef { Id = id, Name = id, Output = output, Inputs = inputs, BaseRate = 1, BasePrice = 10, SpeedNode = "sp" };

        private static readonly LineSpeedGroup[] Sp = { new LineSpeedGroup { NodeId = "sp", Name = "増速", What = "工程" } };

        private static string Fails(params LineStageDef[] stages)
        {
            var ex = Assert.Throws<ArgumentException>(() => LineLayout.Create("x", "テスト", "P", 10, 100, stages, Sp));
            return ex.Message;
        }

        [Fact]
        public void ValidLayoutIsAccepted()
        {
            var l = LineLayout.Create("x", "テスト", "P", 10, 100,
                new[] { S("A", "Ore"), S("B", "P", ("Ore", 2)), S("Ship", null, ("P", 1)) }, Sp);
            Assert.Equal(2, l.Get("A").CyclesPerProduct);
        }

        [Fact]
        public void MissingProducerIsRejected()
            => Assert.Contains("Gem を作る工程が無い", Fails(S("A", "Ore"), S("B", "P", ("Ore", 1), ("Gem", 1)), S("Ship", null, ("P", 1))));

        [Fact]
        public void TwoProducersAreRejected()
            => Assert.Contains("Ore を作る工程が2つある", Fails(S("A", "Ore"), S("A2", "Ore"), S("B", "P", ("Ore", 1)), S("Ship", null, ("P", 1))));

        [Fact]
        public void LoopIsRejected()
            => Assert.Contains("輪になっている", Fails(S("A", "X", ("Y", 1)), S("B", "Y", ("X", 1)), S("C", "P", ("X", 1)), S("Ship", null, ("P", 1))));

        [Fact]
        public void ShipStageMustBeSingleAndUseTheProduct()
        {
            Assert.Contains("出荷の工程", Fails(S("A", "Ore"), S("B", "P", ("Ore", 1))));
            Assert.Contains("出荷品 P だけを使う", Fails(S("A", "Ore"), S("B", "P", ("Ore", 1)), S("Ship", null, ("Ore", 1))));
        }

        [Fact]
        public void UnusedStageIsRejected()
            => Assert.Contains("工程 C は出荷品に使われていない", Fails(S("A", "Ore"), S("B", "P", ("Ore", 1)), S("C", "Junk", ("Ore", 1)), S("Ship", null, ("P", 1))));

        [Fact]
        public void UnknownSpeedSkillIsRejected()
        {
            var bad = S("A", "Ore");
            bad.SpeedNode = "nope";
            Assert.Contains("速さのスキル nope", Fails(bad, S("B", "P", ("Ore", 1)), S("Ship", null, ("P", 1))));
        }

        [Fact]
        public void DuplicateStageIdIsRejected()
            => Assert.Contains("工程 A が2つある", Fails(S("A", "Ore"), S("A", "P", ("Ore", 1)), S("Ship", null, ("P", 1))));
    }
}

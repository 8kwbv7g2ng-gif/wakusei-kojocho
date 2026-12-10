using System;
using System.Collections.Generic;
using System.Text.Json;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核 (縦切り: 鉄ライン) の決まりごと。</summary>
    public class LineTests
    {
        private static LineState Run(LineState s, double seconds, double dt = 0.5)
        {
            for (double t = 0; t < seconds - 1e-9; t += dt) LineSim.Tick(s, dt);
            return s;
        }

        [Fact]
        public void NewGame_HasOneTierOneUnitPerStage_AndNoMoney()
        {
            var s = LineState.NewGame();
            foreach (var def in LineDefs.Stages) Assert.Equal(new List<int> { 1 }, s.Units[def.Id]);
            Assert.Equal(0, s.Credits);
            Assert.Equal(0, s.Shipped);
        }

        [Fact]
        public void Recipes_ComeFromTheResourceCatalog_AndUseOnlyIron()
        {
            Assert.Equal(new[] { (ResourceId.IronPlate, 2.0), (ResourceId.Pipe, 1.0) }, LineDefs.Get(LineStageId.Assemble).Inputs);
            Assert.Equal(new[] { (ResourceId.Iron, 2.0) }, LineDefs.Get(LineStageId.Pipe).Inputs);
            Assert.Equal(35, LineDefs.ProductPrice);
            foreach (var def in LineDefs.Stages)
                foreach (var (item, _) in def.Inputs)
                    Assert.Contains(item, LineDefs.BufferItems);
        }

        [Fact]
        public void Line_ShipsFuelTanks_AndEarnsCredits()
        {
            var s = Run(LineState.NewGame(), 600);
            Assert.True(s.Shipped > 5, $"shipped {s.Shipped}");
            Assert.Equal(s.Shipped * 35, s.Credits, 6);
            Assert.Equal(s.Credits, s.Earned, 9);
        }

        [Fact]
        public void SlowStage_PilesUpInFront_AndStarvesTheNext()
        {
            // 精錬だけ遅いまま、採掘を速くする → 鉄鉱石が精錬の前に山積み、後ろは素材待ち
            var s = LineState.NewGame();
            s.Units[LineStageId.Mine] = new List<int> { 3, 3 };
            Run(s, 300);
            Assert.True(s.Stock(ResourceId.IronOre) > LineDefs.BufferCap - 1, $"鉄鉱石 {s.Stock(ResourceId.IronOre)}"); // 満杯近く (この tick に使った分だけ欠ける)
            Assert.True(s.Status[LineStageId.Mine].Blocked > 0.9, "採掘は置き場が満杯で止まる");
            Assert.True(s.Status[LineStageId.Pipe].Starved > 0.3, "パイプは鉄待ち");
            Assert.Equal(LineStageId.Smelt, LineAnalysis.Bottleneck(s));
        }

        [Fact]
        public void Buffers_NeverExceedTheCap_NorGoNegative()
        {
            var s = LineState.NewGame();
            s.Units[LineStageId.Mine] = new List<int> { 5 };
            s.Units[LineStageId.Smelt] = new List<int> { 5 };
            for (int i = 0; i < 2000; i++)
            {
                LineSim.Tick(s, i % 3 == 0 ? 2.0 : 0.05);
                foreach (var r in LineDefs.BufferItems)
                {
                    Assert.True(s.Stock(r) >= 0);
                    Assert.True(s.Stock(r) <= LineTree.BufferCap(s) + 1e-9, $"{r} {s.Stock(r)}");
                }
            }
        }

        [Fact]
        public void Iron_IsSharedBetweenPlateAndPipe_ByDemand()
        {
            var s = LineState.NewGame();
            s.Units[LineStageId.Mine] = new List<int> { 4 };
            Run(s, 600);
            // 鉄が足りない間は、鉄板 (1個に鉄1) とパイプ (1個に鉄2) が同じ割合で絞られる
            Assert.Equal(s.Status[LineStageId.Plate].Starved, s.Status[LineStageId.Pipe].Starved, 3);
        }

        [Fact]
        public void Buy_CostsMoney_GrowsThePrice_AndStopsAtTheSlotCap()
        {
            var s = LineState.NewGame();
            s.Credits = 100000;
            Assert.Equal(30, LineShop.Price(s, LineStageId.Smelt));
            Assert.True(LineShop.TryBuy(s, LineStageId.Smelt));
            Assert.Equal(Math.Round(30 * 1.35), LineShop.Price(s, LineStageId.Smelt));
            Assert.True(LineShop.TryBuy(s, LineStageId.Smelt));
            Assert.Equal(3, LineShop.Count(s, LineStageId.Smelt));
            Assert.False(LineShop.TryBuy(s, LineStageId.Smelt)); // 惑星0は3台まで
            Assert.Equal(100000 - 30 - Math.Round(30 * 1.35), s.Credits);
        }

        [Fact]
        public void Buy_FailsWithoutMoney()
        {
            var s = LineState.NewGame();
            s.Credits = 29;
            Assert.False(LineShop.TryBuy(s, LineStageId.Smelt));
            Assert.Equal(29, s.Credits);
            Assert.Single(s.Units[LineStageId.Smelt]);
        }

        [Fact]
        public void SlotCap_GrowsWithThePlanet()
        {
            Assert.Equal(3, LineShop.SlotCap(LineState.NewGame(0)));
            Assert.Equal(4, LineShop.SlotCap(LineState.NewGame(1)));
            Assert.Equal(6, LineShop.SlotCap(LineState.NewGame(3)));
        }

        [Fact]
        public void Merge_TurnsTwoOfATierIntoOneOfTheNext_FreesASlot_AndIsFaster()
        {
            var s = LineState.NewGame();
            s.Credits = 1000;
            LineShop.TryBuy(s, LineStageId.Smelt);
            double before = LineSim.Capacity(s, LineStageId.Smelt);
            Assert.Equal(2, LineShop.TryMerge(s, LineStageId.Smelt));
            Assert.Equal(new List<int> { 2 }, LineShop.Tiers(s, LineStageId.Smelt));
            Assert.Equal(before * LineDefs.MergeMultiplier / 2, LineSim.Capacity(s, LineStageId.Smelt), 9);
            Assert.True(LineShop.HasFreeSlot(s, LineStageId.Smelt));
            Assert.Equal(1, s.Merges);
        }

        [Fact]
        public void Merge_NeedsAPairOfTheSameTier()
        {
            var s = LineState.NewGame();
            s.Units[LineStageId.Plate] = new List<int> { 3, 2, 1 };
            Assert.False(LineShop.CanMerge(s, LineStageId.Plate));
            Assert.Equal(0, LineShop.TryMerge(s, LineStageId.Plate));
            Assert.False(LineShop.HasFreeSlot(s, LineStageId.Plate)); // 3台で [3,2,1] が天井
        }

        [Fact]
        public void Merge_PicksTheLowestPair_OrTheTierAsked()
        {
            var s = LineState.NewGame();
            s.Units[LineStageId.Plate] = new List<int> { 2, 2, 1, 1 };
            Assert.Equal(2, LineShop.TryMerge(s, LineStageId.Plate));
            Assert.Equal(new List<int> { 2, 2, 2 }, LineShop.Tiers(s, LineStageId.Plate));
            Assert.Equal(3, LineShop.TryMerge(s, LineStageId.Plate, 2));
            Assert.Equal(new List<int> { 3, 2 }, LineShop.Tiers(s, LineStageId.Plate));
        }

        [Fact]
        public void Bottleneck_IsTheSlowestStage_AndTheGainIsTheGapToTheNext()
        {
            var s = LineState.NewGame();
            // 段位1が1台ずつ: 燃料タンク換算は 採掘 0.25・精錬 0.0625・鉄板 0.0625・パイプ 0.125・組立 0.0625・出荷 0.08
            Assert.Equal(LineStageId.Smelt, LineAnalysis.Bottleneck(s)); // 並んだら上流
            Assert.Equal(1.0, LineAnalysis.GainIfFixed(s, LineStageId.Smelt), 9);
            s.Units[LineStageId.Smelt] = new List<int> { 2 };
            s.Units[LineStageId.Plate] = new List<int> { 2 };
            Assert.Equal(LineStageId.Assemble, LineAnalysis.Bottleneck(s));
            Assert.Equal(0.08 / 0.0625, LineAnalysis.GainIfFixed(s, LineStageId.Assemble), 9);
        }

        [Fact]
        public void Report_ListsEveryStage_WithPilesAndOneBottleneck()
        {
            var s = Run(LineState.NewGame(), 120);
            var r = LineAnalysis.Report(s);
            Assert.Equal(LineDefs.Stages.Count, r.Stages.Count);
            Assert.Single(r.Stages.FindAll(x => x.IsBottleneck));
            var asm = r.Stages.Find(x => x.Id == LineStageId.Assemble);
            Assert.Equal(2, asm.InputPiles.Count);
            Assert.Equal(60, r.Stages[0].CapacityPerMin, 9);
            Assert.False(string.IsNullOrEmpty(LineAnalysis.StatusText(asm)));
        }

        [Fact]
        public void Completion_ReachesOneAtTheRequirement()
        {
            var s = LineState.NewGame();
            s.Shipped = LineDefs.ShipRequirement - 1;
            Assert.False(s.ShipComplete);
            s.Shipped = LineDefs.ShipRequirement;
            Assert.True(s.ShipComplete);
            Assert.Equal(1.0, s.Completion);
        }

        // ---- スキルツリー ----

        [Fact]
        public void Tree_NodesHaveUniqueIds_CostsForEveryLevel_AndKnownPrerequisites()
        {
            var ids = new HashSet<string>();
            foreach (var n in LineTree.Nodes)
            {
                Assert.True(ids.Add(n.Id), n.Id);
                Assert.Equal(n.MaxLevel, n.Costs.Length);
                for (int lv = 0; lv < n.MaxLevel; lv++) Assert.False(string.IsNullOrEmpty(n.EffectText(lv)));
            }
            foreach (var n in LineTree.Nodes)
                foreach (var (id, _) in n.Requires) Assert.NotNull(LineTree.Find(id));
            foreach (var def in LineDefs.Stages) Assert.NotNull(LineTree.Find(LineTree.SpeedNodeOf(def.Id)));
        }

        [Fact]
        public void Tree_Speed_RaisesThatStageOnly()
        {
            var s = LineState.NewGame();
            s.Credits = 200;
            double plate = LineSim.Capacity(s, LineStageId.Plate), smelt = LineSim.Capacity(s, LineStageId.Smelt);
            Assert.True(LineTree.TryBuy(s, LineTree.SpeedProcess));
            Assert.Equal(0, s.Credits);
            Assert.Equal(plate * 1.25, LineSim.Capacity(s, LineStageId.Plate), 9);
            Assert.Equal(plate * 1.25, LineSim.Capacity(s, LineStageId.Pipe), 9);
            Assert.Equal(smelt, LineSim.Capacity(s, LineStageId.Smelt), 9);
        }

        [Fact]
        public void Tree_LevelsCostMore_AndStopAtTheMax()
        {
            var s = LineState.NewGame();
            s.Credits = 100000;
            var n = LineTree.Find(LineTree.SpeedMine);
            Assert.Equal(200, LineTree.NextCost(s, n));
            LineTree.TryBuy(s, n.Id);
            Assert.Equal(700, LineTree.NextCost(s, n));
            LineTree.TryBuy(s, n.Id);
            LineTree.TryBuy(s, n.Id);
            Assert.Equal(LineTreeNodeState.Maxed, LineTree.StateOf(s, n));
            Assert.False(LineTree.TryBuy(s, n.Id));
            Assert.Equal(100000 - 200 - 700 - 2000, s.Credits);
        }

        [Fact]
        public void Tree_Prerequisites_GateTheWorkshop()
        {
            var s = LineState.NewGame();
            s.Credits = 100000;
            Assert.False(LineTree.TryBuy(s, LineTree.MergeTechNode));
            Assert.Contains("調達の交渉", LineTree.MissingRequirementsText(s, LineTree.Find(LineTree.MergeTechNode)));
            Assert.True(LineTree.TryBuy(s, LineTree.DiscountNode));
            Assert.True(LineTree.TryBuy(s, LineTree.MergeTechNode));
            Assert.True(LineTree.TryBuy(s, LineTree.ExtraSlotNode));
        }

        [Fact]
        public void Tree_Effects_BufferPriceSaleMergeAndSlots()
        {
            var s = LineState.NewGame();
            s.Tree[LineTree.BufferNode] = 2;
            s.Tree[LineTree.DiscountNode] = 1;
            s.Tree[LineTree.SaleNode] = 1;
            s.Tree[LineTree.MergeTechNode] = 1;
            s.Tree[LineTree.ExtraSlotNode] = 1;
            Assert.Equal(120, LineTree.BufferCap(s));
            Assert.Equal(Math.Round(150 * 0.9), LineShop.Price(s, LineStageId.Assemble));
            Assert.Equal(42, LineSim.SalePrice(s), 9);
            Assert.Equal(2.75, LineTree.MergeMultiplier(s));
            Assert.Equal(4, LineShop.SlotCap(s));
        }

        // ---- 保存 ----

        [Fact]
        public void Save_RoundTripsThroughJson()
        {
            var s = Run(LineState.NewGame(), 200);
            s.Credits = 1234.5;
            s.Units[LineStageId.Plate] = new List<int> { 3, 1 };
            s.Bought[LineStageId.Plate] = 4;
            s.Tree[LineTree.SpeedSmelt] = 2;
            s.Merges = 3;
            var opt = new JsonSerializerOptions { IncludeFields = true };
            string json = JsonSerializer.Serialize(LineSave.ToData(s), opt);
            var back = LineSave.FromData(JsonSerializer.Deserialize<LineSaveData>(json, opt));
            Assert.Equal(s.Credits, back.Credits);
            Assert.Equal(s.Shipped, back.Shipped);
            Assert.Equal(new List<int> { 3, 1 }, back.Units[LineStageId.Plate]);
            Assert.Equal(4, back.Bought[LineStageId.Plate]);
            Assert.Equal(2, back.TreeLevel(LineTree.SpeedSmelt));
            Assert.Equal(3, back.Merges);
            foreach (var r in LineDefs.BufferItems) Assert.Equal(s.Stock(r), back.Stock(r));
        }

        [Fact]
        public void Load_DropsUnknownAndBrokenValues()
        {
            var d = new LineSaveData
            {
                credits = double.NaN, shipped = -5, planet = -2,
                stages = new List<LineStageEntry>
                {
                    new LineStageEntry { stage = "Smelt", tiers = new[] { 2, 0, -1, 999 }, bought = -3 },
                    new LineStageEntry { stage = "Teleporter", tiers = new[] { 1 } },
                    new LineStageEntry { stage = "42", tiers = new[] { 1 } },
                    null
                },
                buffer = new List<LineAmountEntry> { new LineAmountEntry { id = "Iron", amount = double.PositiveInfinity },
                                                     new LineAmountEntry { id = "Gold", amount = 5 } },
                tree = new List<LineTreeEntry> { new LineTreeEntry { id = "speed_mine", level = 99 },
                                                 new LineTreeEntry { id = "teleport", level = 1 } }
            };
            var s = LineSave.FromData(d);
            Assert.Equal(0, s.Credits);
            Assert.Equal(0, s.Shipped);
            Assert.Equal(0, s.Planet);
            Assert.Equal(new List<int> { LineSave.MaxTier, 2 }, s.Units[LineStageId.Smelt]);
            Assert.Equal(0, s.Bought[LineStageId.Smelt]);
            Assert.Empty(s.Units[LineStageId.Mine]); // 書かれていない工程は空 (読み込んだ形のまま)
            Assert.Equal(0, s.Stock(ResourceId.Iron));
            Assert.Equal(3, s.TreeLevel(LineTree.SpeedMine));
            Assert.Equal(0, s.TreeLevel("teleport"));
            LineSim.Tick(s, 1.0); // 壊れた値を読んでも動く
        }

        [Theory]
        [InlineData("https://example.com/game/?core=2", true)]
        [InlineData("https://example.com/game/index.html?touchprobe=1&core=2&core2demo=1", true)]
        [InlineData("https://example.com/game/?core=2#top", true)]
        [InlineData("https://example.com/game/", false)]
        [InlineData("https://example.com/game/?core=20", false)]
        [InlineData("https://example.com/game/?xcore=2", false)]
        [InlineData("https://example.com/game/#?core=2", false)]
        [InlineData("https://example.com/game/?core", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void HiddenEntry_OnlyOpensWithExactlyCore2(string url, bool expected)
            => Assert.Equal(expected, QueryParam.Has(url, "core", "2"));

        [Fact]
        public void Demo_IsAMidGameState()
        {
            var s = LineDemo.MidGame();
            Assert.True(s.Shipped > 96);
            Assert.True(LineShop.CanMerge(s, LineStageId.Plate));
        }
    }
}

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
        public void NewGame_HasOneTierOneUnitPerStage_AndStartCredits()
        {
            var s = LineState.NewGame();
            foreach (var def in LineLayouts.Iron.Stages) Assert.Equal(new List<int> { 1 }, s.Units[def.Id]);
            Assert.Equal(LineDefs.StartCredits, s.Credits);
            Assert.Equal(0, s.Shipped);
        }

        [Fact]
        public void Recipes_ComeFromTheResourceCatalog_AndUseOnlyIron()
        {
            Assert.Equal(new[] { ("IronPlate", 2.0) }, LineLayouts.Iron.Get("Assemble").Inputs);
            Assert.Equal(new[] { ("Iron", 1.0) }, LineLayouts.Iron.Get("Process").Inputs);
            Assert.Equal(35, LineLayouts.Iron.ProductPrice);
            foreach (var def in LineLayouts.Iron.Stages)
                foreach (var (item, _) in def.Inputs)
                    Assert.Contains(item, LineLayouts.Iron.BufferItems);
        }

        [Fact]
        public void Line_ShipsFuelTanks_AndEarnsCredits()
        {
            var s = Run(LineState.NewGame(), 600);
            Assert.True(s.Shipped > 5, $"shipped {s.Shipped}");
            Assert.Equal(LineDefs.StartCredits + s.Shipped * 35, s.Credits, 6);
            Assert.Equal(s.Shipped * 35, s.Earned, 6);
        }

        [Fact]
        public void SlowStage_PilesUpInFront_AndStarvesTheNext()
        {
            // 加工だけ遅いまま、採掘・精錬・組立を速くする → 鉄が加工の前に山積み (前の工程は止まる)、後ろの組立は素材待ち
            var s = LineState.NewGame();
            s.Units["Mine"] = new List<int> { 3, 3 };
            s.Units["Smelt"] = new List<int> { 3, 3 };
            s.Units["Assemble"] = new List<int> { 3, 3 };
            Run(s, 300);
            Assert.True(s.Stock(ResourceId.Iron) > LineDefs.BufferCap - 1, $"鉄 {s.Stock(ResourceId.Iron)}"); // 満杯近く (この tick に使った分だけ欠ける)
            Assert.True(s.Status["Mine"].Blocked > 0.9, "採掘は置き場が満杯で止まる");
            Assert.True(s.Status["Assemble"].Starved > 0.3, "組立は鉄板待ち");
            Assert.Equal("Process", LineAnalysis.Bottleneck(s));
        }

        [Fact]
        public void Buffers_NeverExceedTheCap_NorGoNegative()
        {
            var s = LineState.NewGame();
            s.Units["Mine"] = new List<int> { 5 };
            s.Units["Smelt"] = new List<int> { 5 };
            for (int i = 0; i < 2000; i++)
            {
                LineSim.Tick(s, i % 3 == 0 ? 2.0 : 0.05);
                foreach (var r in LineLayouts.Iron.BufferItems)
                {
                    Assert.True(s.Stock(r) >= 0);
                    Assert.True(s.Stock(r) <= LineTree.BufferCap(s) + 1e-9, $"{r} {s.Stock(r)}");
                }
            }
        }

        [Fact]
        public void DirectBuy_IsLv1Only_CostsThreeShopCards_AndGrowsThePriceLikeALv2Card()
        {
            var s = LineState.NewGame();
            s.Credits = 100000;
            s.ShapeOverride = LineShape.Domino; // 形の係数 ×1.0 (形つきの値段は LineStoreTests の Shape*)
            Assert.Equal(90, LineShop.DirectPrice(s, "Smelt")); // ショップの Lv1 (30 Cr) の3倍
            double lv2Card = LineStore.PriceOf(s, "Smelt", 2);
            Assert.True(LineShop.TryBuyDirect(s, "Smelt"));
            Assert.Equal(100000 - 90, s.Credits);
            LineBoardOps.AutoPlaceHand(s);
            Assert.Equal(new List<int> { 1, 1 }, LineShop.Tiers(s, "Smelt")); // いつも Lv1 (レアにならない)
            // 次の値段は2台分上がる (Lv2 のカードを買ったのと同じ)
            var viaShop = LineState.NewGame();
            viaShop.Bought["Smelt"] = 2;
            Assert.Equal(LineShop.Price(viaShop, "Smelt"), LineShop.Price(s, "Smelt"));
            Assert.True(lv2Card < LineShop.DirectPrice(LineState.NewGame(), "Smelt") * 2);
            Assert.True(LineShop.TryBuyDirect(s, "Smelt"));
            Assert.Single(s.Hand); // 台数の上限は無い (#280)。置き場が無くても手持ちの数までは買える
            var poor = LineState.NewGame();
            poor.Credits = 89;
            Assert.False(LineShop.CanBuyDirect(poor, "Smelt"));
            Assert.False(LineShop.TryBuyDirect(poor, "Smelt"));
            Assert.Equal(89, poor.Credits);
            Assert.False(LineShop.CanBuyDirect(s, "NoSuchStage"));
        }

        [Fact]
        public void Buy_CostsMoney_GrowsThePrice_GoesToTheHand_AndStopsWhenNothingCanHoldIt()
        {
            var s = LineState.NewGame();
            s.Credits = 100000;
            Assert.Equal(30, LineShop.Price(s, "Smelt"));
            Assert.True(LineShop.TryBuy(s, "Smelt"));
            Assert.Equal(Math.Round(30 * 1.25), LineShop.Price(s, "Smelt"));
            Assert.True(LineShop.TryBuy(s, "Smelt"));
            Assert.Equal(1, LineShop.Count(s, "Smelt")); // 買うと手持ちに入る。置くまで動かない (#280)
            Assert.Equal(2, s.Hand.Count);
            Assert.Equal(100000 - 30 - Math.Round(30 * 1.25), s.Credits);
            Assert.Equal(2, LineBoardOps.AutoPlaceHand(s));
            Assert.Equal(3, LineShop.Count(s, "Smelt"));
            Assert.Empty(s.Hand);
            // 盤に置ける場所が無くなっても、手持ちの数までは買える。手持ちが満杯で置ける場所も無ければ買えない
            for (int i = 0; i < s.Board.CellTotal; i++) s.Board.Block(i % s.Board.Cols, i / s.Board.Cols, 9);
            for (int i = 0; i < LineDefs.HandCap; i++) Assert.True(LineShop.TryBuy(s, "Smelt"));
            Assert.False(LineShop.TryBuy(s, "Smelt"));
        }

        [Fact]
        public void Buy_FailsWithoutMoney()
        {
            var s = LineState.NewGame();
            s.Credits = 29;
            Assert.False(LineShop.TryBuy(s, "Smelt"));
            Assert.Equal(29, s.Credits);
            Assert.Single(s.Units["Smelt"]);
        }

        [Fact]
        public void Merge_TurnsTwoOfATierIntoOneOfTheNext_FreesASlot_AndIsFaster()
        {
            var s = LineState.NewGame();
            s.AssumeConnected = true; // 台数と速さの計算だけを見る (つながりは LineAdjacencyTests。Issue #281)
            s.ShapeOverride = LineShape.Domino; // マージは同じ形どうしだけ (#280)
            s.Credits = 1000;
            LineShop.TryBuy(s, "Smelt");
            LineBoardOps.AutoPlaceHand(s);
            double before = LineSim.Capacity(s, "Smelt");
            Assert.Equal(2, LineShop.TryMerge(s, "Smelt"));
            Assert.Equal(new List<int> { 2 }, LineShop.Tiers(s, "Smelt"));
            Assert.Equal(before * LineDefs.MergeMultiplier / 2, LineSim.Capacity(s, "Smelt"), 9);
            Assert.Single(s.Board.Pieces, p => p.Equipment.Kind == LineKind.Smelt); // 盤でも2台が1台になる (空きマスが増える)
            Assert.Equal(1, s.Merges);
        }

        [Fact]
        public void Merge_TierAsked_NeedsAPairOfThatTier_ButWithoutTierAnyLevelPairWorks()
        {
            var s = LineState.NewGame();
            s.Units["Process"] = new List<int> { 3, 2, 1 };
            // 段位を指定するときは、その段位どうしの組だけ (画面の「同じ Lv を2台タップ」)
            for (int t = 1; t <= 3; t++) Assert.False(LineShop.CanMerge(s, "Process", t));
            Assert.Equal(0, LineShop.TryMerge(s, "Process", 2));
            // 段位を省くと、レベルが違う組も組む (Issue #283・#284)。Lv2+Lv1 (差1) → Lv3
            Assert.True(LineShop.CanMerge(s, "Process"));
            Assert.Equal(3, LineShop.TryMerge(s, "Process"));
            Assert.Equal(new List<int> { 3, 3 }, LineShop.Tiers(s, "Process"));
        }

        [Fact]
        public void Merge_PicksTheLowestPair_OrTheTierAsked()
        {
            var s = LineState.NewGame();
            s.Units["Process"] = new List<int> { 2, 2, 1, 1 };
            Assert.Equal(2, LineShop.TryMerge(s, "Process"));
            Assert.Equal(new List<int> { 2, 2, 2 }, LineShop.Tiers(s, "Process"));
            Assert.Equal(3, LineShop.TryMerge(s, "Process", 2));
            Assert.Equal(new List<int> { 3, 2 }, LineShop.Tiers(s, "Process"));
        }

        [Fact]
        public void Bottleneck_IsTheSlowestStage_AndTheGainIsTheGapToTheNext()
        {
            var s = LineState.NewGame();
            // 段位1が1台ずつ: 燃料タンク換算は 採掘 0.5・精錬 0.125・加工 0.0625・組立 0.0625
            Assert.Equal("Process", LineAnalysis.Bottleneck(s)); // 並んだら上流
            Assert.Equal(1.0, LineAnalysis.GainIfFixed(s, "Process"), 9);
            s.Units["Smelt"] = new List<int> { 2 };
            s.Units["Process"] = new List<int> { 2 };
            Assert.Equal("Assemble", LineAnalysis.Bottleneck(s));
            Assert.Equal(0.0625 * 2.5 / 0.0625, LineAnalysis.GainIfFixed(s, "Assemble"), 9); // 次に遅いのは加工 (段位2 = ×2.5)
        }

        [Fact]
        public void Report_ListsEveryStage_WithPilesAndOneBottleneck()
        {
            var s = Run(LineState.NewGame(), 120);
            var r = LineAnalysis.Report(s);
            Assert.Equal(LineLayouts.Iron.Stages.Count, r.Stages.Count);
            Assert.Single(r.Stages.FindAll(x => x.IsBottleneck));
            var asm = r.Stages.Find(x => x.Id == "Assemble");
            Assert.Single(asm.InputPiles); // 1工程1ライン: 材料は前の工程が作った物だけ
            Assert.Equal(60, r.Stages[0].CapacityPerMin, 9);
            Assert.False(string.IsNullOrEmpty(LineAnalysis.StatusText(asm)));
        }

        [Fact]
        public void Completion_ReachesOneAtTheRequirement()
        {
            var s = LineState.NewGame();
            s.Earned = LineLayouts.Iron.ShipRequirement - 1;
            Assert.False(s.ShipComplete);
            s.Earned = LineLayouts.Iron.ShipRequirement;
            Assert.True(s.ShipComplete);
            Assert.Equal(1.0, s.Completion);
        }

        // ---- スキルツリー ----

        [Fact]
        public void Tree_NodesHaveUniqueIds_CostsForEveryLevel_AndKnownPrerequisites()
        {
            var ids = new HashSet<string>();
            foreach (var n in LineLayouts.Iron.TreeNodes)
            {
                Assert.True(ids.Add(n.Id), n.Id);
                Assert.Equal(n.MaxLevel, n.Costs.Length);
                for (int lv = 0; lv < n.MaxLevel; lv++) Assert.False(string.IsNullOrEmpty(n.EffectText(lv)));
            }
            foreach (var n in LineLayouts.Iron.TreeNodes)
                foreach (var (id, _) in n.Requires) Assert.NotNull(LineTree.Find(LineLayouts.Iron, id));
            foreach (var def in LineLayouts.Iron.Stages) Assert.NotNull(LineTree.Find(LineLayouts.Iron, def.SpeedNode));
        }

        [Fact]
        public void Tree_Speed_RaisesThatStageOnly()
        {
            var s = LineState.NewGame();
            s.Credits = 200;
            double plate = LineSim.Capacity(s, "Process"), smelt = LineSim.Capacity(s, "Smelt");
            Assert.True(LineTree.TryBuy(s, LineTree.SpeedProcess));
            Assert.Equal(0, s.Credits);
            Assert.Equal(plate * 1.25, LineSim.Capacity(s, "Process"), 9);
            Assert.Equal(smelt, LineSim.Capacity(s, "Smelt"), 9);
        }

        [Fact]
        public void Tree_LevelsCostMore_AndStopAtTheMax()
        {
            var s = LineState.NewGame();
            s.Credits = 100000;
            var n = LineTree.Find(LineLayouts.Iron, LineTree.SpeedMine);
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
            Assert.Contains("調達の交渉", LineTree.MissingRequirementsText(s, LineTree.Find(LineLayouts.Iron, LineTree.MergeTechNode)));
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
            Assert.Equal(Math.Round(90 * 0.9), LineShop.Price(s, "Assemble"));
            Assert.Equal(42, LineSim.SalePrice(s), 9);
            Assert.Equal(2.75, LineTree.MergeMultiplier(s));
        }

        // ---- 保存 ----

        [Fact]
        public void Save_RoundTripsThroughJson()
        {
            var s = Run(LineState.NewGame(), 200);
            s.Credits = 1234.5;
            s.Units["Process"] = new List<int> { 3, 1 };
            s.Bought["Process"] = 4;
            s.Tree[LineTree.SpeedSmelt] = 2;
            s.Merges = 3;
            var opt = new JsonSerializerOptions { IncludeFields = true };
            string json = JsonSerializer.Serialize(LineSave.ToData(s), opt);
            var back = LineSave.FromData(JsonSerializer.Deserialize<LineSaveData>(json, opt));
            Assert.Equal(s.Credits, back.Credits);
            Assert.Equal(s.Shipped, back.Shipped);
            Assert.Equal(new List<int> { 3, 1 }, back.Units["Process"]);
            Assert.Equal(4, back.Bought["Process"]);
            Assert.Equal(2, back.TreeLevel(LineTree.SpeedSmelt));
            Assert.Equal(3, back.Merges);
            foreach (var r in LineLayouts.Iron.BufferItems) Assert.Equal(s.Stock(r), back.Stock(r));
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
            Assert.Equal(new List<int> { LineSave.MaxTier, 2 }, s.Units["Smelt"]);
            Assert.Equal(0, s.Bought["Smelt"]);
            Assert.Empty(s.Units["Mine"]); // 書かれていない工程は空 (読み込んだ形のまま)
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
            Assert.True(LineShop.CanMerge(s, "Process"));
        }
    }
}

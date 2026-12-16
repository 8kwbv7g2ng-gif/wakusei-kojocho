using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>設備の生成 (Issue #279): 決定的・出現率・形は段位/レア度と独立・全経路が LineGen を通る・置けないときは手持ち。</summary>
    public class LineGenTests
    {
        private static LineState Mid(int planet = 1)
        {
            var s = LineDemo.MidGame(planet);
            s.Credits = 1e9;
            return s;
        }

        [Fact]
        public void WeightTableIsTheProvisionalOne()
        {
            Assert.Equal(90, LineShapes.TotalWeight);
            var w = LineDefs.ShapeWeights.ToDictionary(x => x.Shape, x => x.Weight);
            Assert.Equal(10, w.Count);
            Assert.Equal(20, w[LineShape.Domino]);
            Assert.Equal(12, w[LineShape.I3]); Assert.Equal(12, w[LineShape.L3]);
            Assert.Equal(7, w[LineShape.I4]); Assert.Equal(7, w[LineShape.T4]);
            Assert.Equal(6, w[LineShape.L4]); Assert.Equal(6, w[LineShape.J4]);
            Assert.Equal(6, w[LineShape.S4]); Assert.Equal(6, w[LineShape.Z4]);
            Assert.Equal(8, w[LineShape.O4]);
        }

        [Fact]
        public void SameSeedGivesTheSameShape_DifferentRunSeedsDiffer()
        {
            var a = Mid(); var b = Mid();
            for (int seed = 0; seed < 50; seed++)
                foreach (var k in LineKinds.All)
                    Assert.Equal(LineGen.Roll(a, seed, k).Shape, LineGen.Roll(b, seed, k).Shape);
            b.RunSeed = 12345;
            Assert.Contains(Enumerable.Range(0, 50), seed => LineGen.Roll(a, seed, LineKind.Mine).Shape != LineGen.Roll(b, seed, LineKind.Mine).Shape);
        }

        [Fact]
        public void ShapeIsIndependentOfTierRarityAndKinds()
        {
            var s = Mid();
            for (int seed = 0; seed < 100; seed++)
            {
                var plain = LineGen.Roll(s, seed, LineKind.Smelt);
                var fancy = LineGen.Roll(s, seed, LineKind.Smelt, 3, 3);
                Assert.Equal(plain.Shape, fancy.Shape); // 段位・レア度で形は変わらない
                Assert.Equal(3, fancy.Tier); Assert.Equal(3, fancy.Rarity);
            }
            // 工程ごとに独立に引く (同じ種でも4工程の形がいつも同じ、ということは無い)
            Assert.Contains(Enumerable.Range(0, 100), seed => LineKinds.All.Select(k => LineGen.Roll(s, seed, k).Shape).Distinct().Count() > 1);
        }

        [Fact]
        public void AppearanceRatesFollowTheWeights()
        {
            var s = Mid();
            const int n = 90000;
            var count = LineShapes.All.ToDictionary(x => x, x => 0);
            for (int seed = 0; seed < n; seed++) count[LineGen.Roll(s, seed * 7 + 1, LineKinds.All[seed % 4]).Shape]++;
            foreach (var shape in LineShapes.All)
            {
                double expected = n * LineShapes.Weight(shape) / (double)LineShapes.TotalWeight, sd = System.Math.Sqrt(expected);
                Assert.True(System.Math.Abs(count[shape] - expected) < 6 * sd, $"{shape}: 期待 {expected:0} / 実際 {count[shape]}");
            }
        }

        [Fact]
        public void ShopOffersCarryShapes_SameStateSameShapes_AndShapeDoesNotShiftOtherDraws()
        {
            LineState Opened()
            {
                var s = Mid(); s.RunSeed = 9;
                LineStore.Open(s);
                return s;
            }
            var a = Opened(); var b = Opened();
            var units = a.Offers.Where(o => o.IsUnit).ToList();
            Assert.NotEmpty(units);
            Assert.Equal(units.Select(o => (o.Stage, o.Tier, o.Rarity, o.Shape)), b.Offers.Where(o => o.IsUnit).Select(o => (o.Stage, o.Tier, o.Rarity, o.Shape)));
            // 入れ替えると (入れ替え回数が種に入るので) 形の並びも引き直される。いろいろな回で複数の形が出る
            var seen = new HashSet<LineShape>();
            for (int i = 0; i < 40; i++) { LineStore.Close(a); LineStore.Open(a); foreach (var o in a.Offers.Where(x => x.IsUnit)) seen.Add(o.Shape); }
            Assert.True(seen.Count >= 6);
        }

        [Fact]
        public void BuyingACardRemembersItsShape()
        {
            var s = Mid(); s.RunSeed = 3;
            LineStore.Open(s);
            int i = s.Offers.FindIndex(o => o.IsUnit && LineStore.StateOf(s, o) == LineOfferState.CanBuy);
            Assert.True(i >= 0);
            var shape = s.Offers[i].Shape;
            Assert.True(LineStore.TryBuy(s, i));
            Assert.Equal(shape, LineStore.LastBuyShape);
            Assert.Equal(shape, s.Offers[i].Copy().Shape);
        }

        [Fact]
        public void DirectBuy_RollsARandomFixedShapeThroughLineGen()
        {
            var s = Mid(0);
            string stage = s.Layout.Stages[0].Id;
            s.Units[stage].Clear();
            int bought = s.Bought[stage];
            var want = LineGen.RollFor(s, LineGen.SeedFor(s, LineGen.PathDirect, bought), stage).Shape;
            Assert.True(LineShop.TryBuyDirect(s, stage));
            Assert.Equal(want, LineShop.LastDirectShape);
        }

        [Fact]
        public void Give_PlacesWhenThereIsRoom_AndKeepsInHandWhenFull()
        {
            var s = Mid(0);
            string stage = s.Layout.Stages[1].Id;
            s.Units[stage].Clear();
            var e = new LineEquipment(LineKind.Smelt, LineShape.T4, 2, 1);
            Assert.False(LineGen.Give(s, stage, e));
            Assert.Single(s.Units[stage]);
            while (LineShop.HasFreeSlot(s, stage)) s.Units[stage].Add(1);
            int before = s.Units[stage].Count;
            Assert.True(LineGen.Give(s, stage, e));
            Assert.Equal(before, s.Units[stage].Count);
            Assert.Single(s.Hand);
            Assert.Equal(LineShape.T4, s.Hand[0].Equipment.Shape);
            Assert.Equal(e.Unit, s.Hand[0].Equipment.Unit);
            Assert.False(LineGen.PlaceFromHand(s, 0)); // まだ空きが無い
            s.Units[stage].RemoveAt(0);
            Assert.True(LineGen.PlaceFromHand(s, 0));
            Assert.Empty(s.Hand);
            Assert.Contains(e.Unit, s.Units[stage]);
        }

        [Fact]
        public void Hand_CanBeDiscarded_EvenWhileTheShopIsOpen()
        {
            var s = Mid(0);
            s.Hand.Add(new LineHandItem("Mine", new LineEquipment(LineKind.Mine, LineShape.S4)));
            s.Hand.Add(new LineHandItem("Smelt", new LineEquipment(LineKind.Smelt, LineShape.O4)));
            LineStore.Open(s);
            Assert.True(LineStore.IsOpen(s));
            double credits = s.Credits;
            Assert.False(LineGen.DiscardFromHand(s, 2));
            Assert.False(LineGen.DiscardFromHand(s, -1));
            Assert.True(LineGen.DiscardFromHand(s, 0));
            Assert.Single(s.Hand);
            Assert.Equal(LineShape.O4, s.Hand[0].Equipment.Shape); // 残るのは捨てなかったほう
            Assert.Equal(credits, s.Credits); // 払い戻しは無い
            Assert.True(LineStore.IsOpen(s)); // ショップは開いたまま
        }

        [Fact]
        public void ShopCardOfAFullStage_StaysUnbuyable()
        {
            var s = Mid(0);
            LineStore.Open(s);
            var o = s.Offers.First(x => x.IsUnit);
            s.Units[o.Stage] = new List<int>();
            while (LineShop.HasFreeSlot(s, o.Stage)) s.Units[o.Stage].Add(1);
            Assert.Equal(LineOfferState.Full, LineStore.StateOf(s, o));
            Assert.False(LineStore.TryBuy(s, s.Offers.IndexOf(o)));
            Assert.Empty(s.Hand);
        }

        [Fact]
        public void CloneCopiesTheHand()
        {
            var s = Mid(0);
            s.Hand.Add(new LineHandItem("Mine", new LineEquipment(LineKind.Mine, LineShape.S4)));
            Assert.Single(s.Clone().Hand);
        }

        [Fact]
        public void RareShop_FullStage_StillSellsAndKeepsTheUnitInHand()
        {
            var s = Mid();
            LineSpecial.Start(s, "rareshop");
            Assert.True(LineSpecial.Accept(s));
            foreach (var st in s.Layout.Stages)
            {
                s.Units[st.Id] = new List<int>();
                while (LineShop.HasFreeSlot(s, st.Id)) s.Units[st.Id].Add(1);
            }
            Assert.All(s.RareGoods, g => Assert.Equal(g.Shape, LineGen.RollFor(s, LineGen.SeedFor(s, LineGen.PathRareShop, s.RareGoods.IndexOf(g)), g.Stage).Shape));
            var g0 = s.RareGoods[0];
            int count = s.Units[g0.Stage].Count;
            Assert.True(LineSpecial.Buy(s, g0.Id));
            Assert.Equal(count, s.Units[g0.Stage].Count);
            Assert.Single(s.Hand);
            Assert.Equal(g0.Shape, s.Hand[0].Equipment.Shape);
            Assert.Equal(g0.Rarity, s.Hand[0].Equipment.Rarity);
        }

        [Fact]
        public void Chest_NoRoom_GoesToHand_AndRoomPlacesIt()
        {
            int toHand = 0, placed = 0;
            for (int seed = 1; seed <= 60; seed++)
            {
                var s = Mid();
                s.RunSeed = seed;
                s.FrontierTree["rr_chest"] = 3; // 鍵 (レア設備が入りやすい)
                foreach (var st in s.Layout.Stages) { s.Units[st.Id] = new List<int>(); while (LineShop.HasFreeSlot(s, st.Id)) s.Units[st.Id].Add(1); }
                LineSpecial.Start(s, "pirate");
                LineSpecial.PirateOpen(s);
                toHand += s.Hand.Count;
                var t = Mid();
                t.RunSeed = seed; t.FrontierTree["rr_chest"] = 3;
                foreach (var st in t.Layout.Stages) t.Units[st.Id] = new List<int> { 1 };
                int units = t.Units.Values.Sum(u => u.Count);
                LineSpecial.Start(t, "pirate");
                LineSpecial.PirateOpen(t);
                placed += t.Units.Values.Sum(u => u.Count) - units;
                Assert.Empty(t.Hand);
            }
            Assert.True(toHand > 0);
            Assert.True(placed > 0);
        }

        [Fact]
        public void Landing_FullStage_GoesToHandInsteadOfBeingDropped()
        {
            var s = Mid(0);
            s.FrontierTree["la_vet_mine"] = 1;
            foreach (var st in s.Layout.Stages) { s.Units[st.Id] = new List<int>(); while (LineShop.HasFreeSlot(s, st.Id)) s.Units[st.Id].Add(1); }
            LineFrontier.Land(s);
            Assert.Contains(s.Hand, h => h.Stage == "Mine" && h.Equipment.Tier == 2);
        }
    }
}

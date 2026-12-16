using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>設備の生成 (Issue #279): 決定的・出現率・形は段位/レア度と独立・全経路が LineGen を通る・手持ちを捨てる。</summary>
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
        public void ShapeIsIndependentOfTierAndEpic_KindsAreDrawnSeparately()
        {
            var s = Mid();
            for (int seed = 0; seed < 100; seed++)
            {
                var plain = LineGen.Roll(s, seed, LineKind.Smelt);
                var fancy = LineGen.Roll(s, seed, LineKind.Smelt, 3, 2); // 段位もエピックも形の重みは変えない (レアと伝説だけ #286)
                Assert.Equal(plain.Shape, fancy.Shape);
                Assert.Equal(3, fancy.Tier); Assert.Equal(2, fancy.Rarity);
            }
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
                double expected = n * LineShapes.Weight(shape) / (double)LineShapes.TotalWeight, sd = Math.Sqrt(expected);
                Assert.True(Math.Abs(count[shape] - expected) < 6 * sd, $"{shape}: 期待 {expected:0} / 実際 {count[shape]}");
            }
        }

        [Fact]
        public void RareFavorsSmallShapes_EpicIsUnchanged_LegendIsFourCellsOnly()
        {
            var s = Mid();
            const int n = 60000;
            double SmallShare(int rarity)
            {
                int small = 0;
                for (int seed = 0; seed < n; seed++) if (LineShapes.CellCount(LineGen.Roll(s, seed * 7 + 1, LineKinds.All[seed % 4], 1, rarity).Shape) <= 3) small++;
                return small / (double)n;
            }
            double plain = SmallShare(0), rare = SmallShare(1), epic = SmallShare(2), legend = SmallShare(3);
            Assert.InRange(plain, 0.45, 0.53); // 44/90
            Assert.InRange(rare, 0.62, 0.70); // 88/134
            Assert.Equal(plain, epic);
            Assert.Equal(0, legend);
            for (int seed = 0; seed < 500; seed++) Assert.Equal(4, LineShapes.CellCount(LineGen.Roll(s, seed, LineKind.Mine, 1, 3).Shape));
            Assert.Equal(46, LineShapes.TotalWeightOf(3)); // 4マスの形だけ
            Assert.Equal(LineShapes.TotalWeight, LineShapes.TotalWeightOf(0));
        }

        [Fact]
        public void RarePathsUseTheRarityWeights_OffersGoodsAndChest()
        {
            var s = Mid(); s.RunSeed = 3;
            for (int i = 0; i < 60; i++)
            {
                LineStore.Close(s); LineStore.Open(s);
                foreach (var o in s.Offers.Where(x => x.IsUnit && x.Rarity == 3))
                    Assert.Equal(4, LineShapes.CellCount(LineBoardOps.OfferShape(s, o)));
            }
            // レア設備ショップ: 伝説の品は 4 マスの形、レア・エピックは決定的 (同じ状態なら同じ形)
            LineSpecial.Start(s, "rareshop"); LineSpecial.Accept(s);
            var legend = s.RareGoods.First(g => g.Rarity == 3);
            Assert.Equal(4, LineShapes.CellCount(LineBoardOps.GoodShape(s, legend.Id)));
            foreach (var g in s.RareGoods) Assert.Equal(LineBoardOps.GoodShape(s, g.Id), LineBoardOps.GoodShape(s, g.Id));
            // 宝箱のレア設備: 手に入れた台の形が、レア度つきの重みの形になる (エピックまで)
            Assert.Equal(LineGen.ShapeAt(s, 3, 5, 1), LineBoardOps.ShapeFor(s, 3, 5, 1));
        }

        [Fact]
        public void Codex_FourKindsTimesThree_AndOldPortKeysAreDroppedOnLoad()
        {
            Assert.Equal(12, LineCodex.Total);
            Assert.DoesNotContain(FacilityKind.Port, LineCodex.Kinds);
            Assert.True(LineCodex.IsKnownKey("Miner:1"));
            Assert.False(LineCodex.IsKnownKey("Port:1")); // 旧セーブの出荷ポート枠は埋まらない枠なので捨てる
            var s = Mid();
            s.Codex.Add("Port:2"); s.Codex.Add("Miner:3");
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Contains("Miner:3", back.Codex);
            Assert.DoesNotContain("Port:2", back.Codex);
        }

        [Fact]
        public void EveryPathUsesTheSameEntry()
        {
            var s = Mid(); s.RunSeed = 5;
            // 盤の側の形の決め方 (ショップ・直接購入・店・もらったもの) は LineGen.ShapeAt と同じ値
            Assert.Equal(LineGen.ShapeAt(s, 3, 9), LineBoardOps.ShapeFor(s, 3, 9));
            Assert.Equal(LineGen.ShapeAt(s, s.ShopVisits * 1009 + s.Rerolls * 31 + 7, 2), LineBoardOps.OfferShape(s, 2));
            // 形を固定すると全経路がそれになる (確かめ用)
            s.ShapeOverride = LineShape.T4;
            Assert.Equal(LineShape.T4, LineGen.Roll(s, 1, LineKind.Mine).Shape);
            Assert.Equal(LineShape.T4, LineBoardOps.GoodShape(s, "rs_0"));
        }

        [Fact]
        public void ShopOffers_SameStateSameShapes_ManyShapesAppear()
        {
            LineState Opened() { var s = Mid(); s.RunSeed = 9; LineStore.Open(s); return s; }
            var a = Opened(); var b = Opened();
            Assert.Equal(a.Offers.Select(o => LineBoardOps.OfferShape(a, o)), b.Offers.Select(o => LineBoardOps.OfferShape(b, o)));
            var seen = new HashSet<LineShape>();
            for (int i = 0; i < 40; i++) { LineStore.Close(a); LineStore.Open(a); foreach (var o in a.Offers.Where(x => x.IsUnit)) seen.Add(LineBoardOps.OfferShape(a, o)); }
            Assert.True(seen.Count >= 6);
        }

        [Fact]
        public void Hand_CanBeDiscarded_EvenWhileTheShopIsOpen()
        {
            var s = Mid(0);
            s.Hand.Add(new LineEquipment(LineKind.Mine, LineShape.S4));
            s.Hand.Add(new LineEquipment(LineKind.Smelt, LineShape.O4));
            LineStore.Open(s);
            Assert.True(LineStore.IsOpen(s));
            double credits = s.Credits;
            Assert.False(LineBoardOps.TryDiscardHand(s, 2));
            Assert.False(LineBoardOps.TryDiscardHand(s, -1));
            Assert.True(LineBoardOps.TryDiscardHand(s, 0));
            Assert.Single(s.Hand);
            Assert.Equal(LineShape.O4, s.Hand[0].Shape);
            Assert.Equal(credits, s.Credits); // 払い戻しは無い
            Assert.True(LineStore.IsOpen(s));
        }

        [Fact]
        public void Hand_FullHand_BlocksShopBuying_UntilDiscarded()
        {
            var s = Mid(0);
            s.ShapeOverride = LineShape.I4;
            LineStore.Open(s);
            int i = s.Offers.FindIndex(o => o.IsUnit);
            // 手持ちを満杯にして盤も埋める → 買えない。捨てると買える
            while (s.Hand.Count < LineDefs.HandCap) s.Hand.Add(new LineEquipment(LineKind.Mine, LineShape.O4));
            bool boardFull = !LineBoardOps.CanPlaceAnywhere(s, LineShape.I4);
            if (boardFull) Assert.Equal(LineOfferState.NoRoom, LineStore.StateOf(s, s.Offers[i]));
            Assert.True(LineBoardOps.TryDiscardHand(s, 0));
            Assert.True(LineBoardOps.HandHasRoom(s));
            Assert.NotEqual(LineOfferState.NoRoom, LineStore.StateOf(s, s.Offers[i]));
        }
    }
}

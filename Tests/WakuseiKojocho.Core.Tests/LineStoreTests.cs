using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>ラウンド (酸素の1分ごと) のショップ (Issue #89: 設備はショップでだけ手に入る)。</summary>
    public class LineStoreTests
    {
        [Fact]
        public void OpensAtTheEndOfEachOxygenRound()
        {
            var s = LineState.NewGame();
            Assert.Equal(60, LineStore.RoundSeconds);
            Assert.False(LineStore.IsOpen(s));
            Assert.Equal(1, LineStore.Round(s));
            Assert.Equal(60, LineStore.SecondsLeft(s));
            LineOxygen.Tick(s, 59, false);
            Assert.False(LineStore.Advance(s));
            Assert.Equal(1, LineStore.SecondsLeft(s), 6);
            LineOxygen.Tick(s, 1, false);   // 残り 9:00 = ラウンド1 の終わり
            Assert.True(LineStore.Advance(s));
            Assert.True(LineStore.IsOpen(s));
            Assert.Equal(2, LineStore.Round(s));
            Assert.Equal(LineStore.Cards + LineStore.ItemCards, s.Offers.Count);
            Assert.False(LineStore.Advance(s)); // 開いている間は開き直さない
            LineStore.Close(s);
            Assert.False(LineStore.Advance(s)); // 同じ区切りでは1回だけ
            Assert.Equal(60, LineStore.SecondsLeft(s), 6);
            // 区切りをいくつか飛ばしても1回だけ開く
            LineOxygen.Tick(s, 150, false);  // 残り 6:30
            Assert.True(LineStore.Advance(s));
            Assert.Equal(3, s.ShopVisits);
            LineStore.Close(s);
            Assert.False(LineStore.Advance(s));
            // 最後のラウンド (残り 1:00 から) の後はもう来ない
            LineOxygen.Tick(s, 330, false);  // 残り 1:00
            Assert.Equal(LineStore.Rounds, LineStore.Round(s));
            Assert.True(LineStore.Advance(s));
            LineStore.Close(s);
            Assert.Equal(-1, LineStore.SecondsLeft(s));
            LineOxygen.Tick(s, 59, false);
            Assert.False(LineStore.Advance(s));
            Assert.Equal(LineStore.Rounds - 1, s.ShopVisits);
        }

        [Fact]
        public void NoShopAfterTheShipIsComplete()
        {
            var s = LineState.NewGame();
            s.Earned = s.ShipNeed;
            s.OxygenLeft = 480;
            Assert.False(LineStore.Advance(s));
        }

        [Fact]
        public void FirstShopHasTheTutorialStage_AndCardsDoNotRepeatStages()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            Assert.Equal(LineTutorial.TargetStage(s), s.Offers[0].Stage);
            Assert.Equal(1, s.Offers[0].Tier);
            // 工程は4つだけなので、設備のカードが4枚を超えたら同じ工程が重なる (空きの工程が無くなるまでは重ならない)
            var units = s.Offers.Where(o => o.IsUnit).Select(o => o.Stage).ToList();
            Assert.Equal(System.Math.Min(units.Count, LineKinds.All.Length), units.Distinct().Count());
        }

        [Fact]
        public void BuyingPutsTheUnitInAndCostsTheCardPrice()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            var o = s.Offers[0];
            Assert.Equal(LineShop.Price(s, o.Stage), o.Price);
            s.Credits = 1000;
            Assert.True(LineStore.TryBuy(s, 0));
            Assert.Equal(1000 - o.Price, s.Credits);
            Assert.Equal(1, LineShop.Count(s, o.Stage)); // 買うと手持ちへ (#280)
            Assert.Single(s.Hand);
            LineBoardOps.AutoPlaceHand(s);
            Assert.Equal(2, LineShop.Count(s, o.Stage));
            Assert.Equal(1, s.Bought[o.Stage]);
            Assert.Equal(LineOfferState.Sold, LineStore.StateOf(s, o));
            Assert.False(LineStore.TryBuy(s, 0)); // 1枚は1回だけ
        }

        [Fact]
        public void TierTwoCardCountsAsTwoUnits()
        {
            var s = LineState.NewGame();
            s.Offers.Add(new LineOffer { Stage = "Mine", Tier = 2, Price = LineStore.PriceOf(s, "Mine", 2) });
            Assert.Equal(LineShop.Price(s, "Mine") + System.Math.Round(LineShop.Price(s, "Mine") * LineDefs.PriceGrowth), s.Offers[0].Price);
            s.Credits = 1000;
            Assert.True(LineStore.TryBuy(s, 0));
            LineBoardOps.AutoPlaceHand(s);
            Assert.Contains(2, s.Units["Mine"]);
            Assert.Equal(2, s.Bought["Mine"]);
            Assert.Equal(2, s.BestTier);
        }

        [Fact]
        public void TierThreeCardCountsAsFourUnits()
        {
            var s = LineState.NewGame();
            double sum = 0;
            for (int k = 0; k < 4; k++) sum += LineShop.PriceAt(s, "Mine", k);
            Assert.Equal(sum, LineStore.PriceOf(s, "Mine", 3));
            s.Offers.Add(new LineOffer { Stage = "Mine", Tier = 3, Price = LineStore.PriceOf(s, "Mine", 3) });
            s.Credits = 1e6;
            Assert.True(LineStore.TryBuy(s, 0));
            LineBoardOps.AutoPlaceHand(s);
            Assert.Contains(3, s.Units["Mine"]);
            Assert.Equal(4, s.Bought["Mine"]);
            Assert.Equal(3, s.BestTier);
        }

        [Fact]
        public void HigherRarityShowsUpLessOften()
        {
            Assert.Equal(1.0, LineStore.TierWeights.Sum(w => w.Weight), 9);
            Assert.Equal(1, LineStore.TierFor(0.0));
            Assert.Equal(1, LineStore.TierFor(0.779));
            Assert.Equal(2, LineStore.TierFor(0.78));
            Assert.Equal(3, LineStore.TierFor(0.97));
            Assert.Equal(3, LineStore.TierFor(0.999999));
            // 実際に並べたカードでも Lv1 > Lv2 > Lv3 の順に多い
            var count = new int[4];
            for (int planet = 0; planet < 4; planet++)
            {
                var s = LineState.NewGame(planet);
                for (int v = 0; v < 150; v++) { LineStore.Open(s); foreach (var o in s.Offers) if (!o.IsSkill) count[o.Tier]++; LineStore.Close(s); }
            }
            Assert.True(count[1] > count[2] && count[2] > count[3] && count[3] > 0, $"{count[1]} {count[2]} {count[3]}");
        }

        [Fact]
        public void FullStageAndShortMoneyCannotBuy()
        {
            var s = LineState.NewGame();
            s.Offers.Add(new LineOffer { Stage = "Mine", Tier = 1, Price = 50 });
            s.Credits = 10;
            Assert.Equal(LineOfferState.Poor, LineStore.StateOf(s, s.Offers[0]));
            s.Credits = 1000;
            // 盤に置ける場所が無く (使えないマスで埋める)、手持ちも満杯なら Full (#280。変更前: 工程の台数が上限)
            Assert.Equal(LineOfferState.CanBuy, LineStore.StateOf(s, s.Offers[0]));
            for (int i = 0; i < s.Board.CellTotal; i++) s.Board.Block(i % s.Board.Cols, i / s.Board.Cols, 9);
            Assert.Equal(LineOfferState.CanBuy, LineStore.StateOf(s, s.Offers[0])); // 手持ちが空いていれば買える (ストック)
            while (s.Hand.Count < LineDefs.HandCap) s.Hand.Add(new LineEquipment(LineKind.Mine, LineShape.Domino));
            Assert.Equal(LineOfferState.Full, LineStore.StateOf(s, s.Offers[0]));
            Assert.False(LineStore.TryBuy(s, 0));
            Assert.Equal(1000, s.Credits);
        }

        [Fact]
        public void RerollKeepsSoldCards_AndDoublesItsCost()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            s.Credits = 1000;
            Assert.True(LineStore.TryBuy(s, 0));
            var sold = s.Offers[0];
            Assert.Equal(LineStore.RerollBase, LineStore.RerollCost(s));
            Assert.True(LineStore.TryReroll(s));
            Assert.Equal(1000 - sold.Price - LineStore.RerollBase, s.Credits);
            Assert.Same(sold, s.Offers[0]);
            Assert.Equal(LineStore.Cards + LineStore.ItemCards, s.Offers.Count);
            Assert.Equal(LineStore.RerollBase * 2, LineStore.RerollCost(s));
        }

        [Fact]
        public void SameStateDealsTheSameCards()
        {
            var a = LineState.NewGame(2);
            var b = LineState.NewGame(2);
            for (int i = 0; i < 3; i++) { LineStore.Open(a); LineStore.Close(a); LineStore.Open(b); LineStore.Close(b); }
            LineStore.Open(a);
            LineStore.Open(b);
            Assert.Equal(a.Offers.Select(o => o.Stage + o.Tier), b.Offers.Select(o => o.Stage + o.Tier));
        }

        [Fact]
        public void SaveVersion6_KeepsTheShop_AndOlderSavesWaitForTheFirstShop()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            s.Credits = 1000;
            LineStore.TryBuy(s, 1);
            s.Rerolls = 1;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.True(LineStore.IsOpen(back));
            Assert.Equal(s.Offers.Count, back.Offers.Count);
            Assert.True(back.Offers[1].Sold);
            Assert.Equal(s.Offers[2].Price, back.Offers[2].Price);
            Assert.Equal(1, back.ShopVisits);
            Assert.Equal(1, back.Rerolls);

            // 版5 の途中のセーブ (残り 6:30) は、次の区切りを待たずに1回だけ開く
            var old = LineSave.FromData(new LineSaveData { version = 5, oxygenLeft = 390 });
            Assert.False(LineStore.IsOpen(old));
            Assert.True(LineStore.Advance(old));
            LineStore.Close(old);
            Assert.False(LineStore.Advance(old));
        }

        [Fact]
        public void EscapeAndRetryStartWithAFreshShopTimer()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.False(LineStore.IsOpen(n));
            Assert.Equal(60, LineStore.SecondsLeft(n));
            Assert.Equal(0, n.ShopVisits);
        }
    }
}

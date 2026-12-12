using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>1分ごとのショップ (Issue #89: 設備はショップでだけ手に入る)。</summary>
    public class LineStoreTests
    {
        [Fact]
        public void OpensAfterTheFirstWait_ThenEveryMinuteAfterClosing()
        {
            var s = LineState.NewGame();
            Assert.False(LineStore.IsOpen(s));
            Assert.Equal(LineStore.FirstIn, LineStore.SecondsLeft(s));
            Assert.False(LineStore.Advance(s, LineStore.FirstIn - 1));
            Assert.True(LineStore.Advance(s, 1));
            Assert.True(LineStore.IsOpen(s));
            Assert.Equal(LineStore.Cards, s.Offers.Count);
            Assert.False(LineStore.Advance(s, 999)); // 開いている間は数えない
            LineStore.Close(s);
            Assert.False(LineStore.IsOpen(s));
            Assert.Equal(LineStore.Interval, LineStore.SecondsLeft(s));
        }

        [Fact]
        public void FirstShopHasTheTutorialStage_AndCardsDoNotRepeatStages()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            Assert.Equal(LineTutorial.TargetStage(s), s.Offers[0].Stage);
            Assert.Equal(1, s.Offers[0].Tier);
            Assert.Equal(s.Offers.Count, s.Offers.Select(o => o.Stage).Distinct().Count());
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
            Assert.Contains(2, s.Units["Mine"]);
            Assert.Equal(2, s.Bought["Mine"]);
            Assert.Equal(2, s.BestTier);
        }

        [Fact]
        public void FullStageAndShortMoneyCannotBuy()
        {
            var s = LineState.NewGame();
            s.Offers.Add(new LineOffer { Stage = "Mine", Tier = 1, Price = 50 });
            s.Credits = 10;
            Assert.Equal(LineOfferState.Poor, LineStore.StateOf(s, s.Offers[0]));
            s.Credits = 1000;
            while (LineShop.Count(s, "Mine") < LineShop.SlotCap(s)) s.Units["Mine"].Add(1);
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
            Assert.Equal(LineStore.Cards, s.Offers.Count);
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

            var old = LineSave.FromData(new LineSaveData { version = 5, shopIn = 0 });
            Assert.False(LineStore.IsOpen(old));
            Assert.Equal(LineStore.FirstIn, old.ShopIn);
        }

        [Fact]
        public void EscapeAndRetryStartWithAFreshShopTimer()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            s.Shipped = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.False(LineStore.IsOpen(n));
            Assert.Equal(LineStore.FirstIn, n.ShopIn);
            Assert.Equal(0, n.ShopVisits);
        }
    }
}

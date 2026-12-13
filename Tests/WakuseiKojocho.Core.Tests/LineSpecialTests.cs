using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>特殊イベント (Issue #94〜#117)。</summary>
    public class LineSpecialTests
    {
        private static LineState Mid(int planet = 1)
        {
            var s = LineDemo.MidGame(planet);
            s.Credits = 5000;
            return s;
        }

        private static LineState Running(string id, int planet = 1)
        {
            var s = Mid(planet);
            LineSpecial.Start(s, id);
            while (s.SpecialPhase == LineSpecialPhase.Notice && LineSpecial.Current(s).Kind is LineSpecialKind.Timed or LineSpecialKind.Tap)
                LineSpecial.Advance(s, 1);
            return s;
        }

        private static LineState Opened(string id, int planet = 1)
        {
            var s = Mid(planet);
            LineSpecial.Start(s, id);
            Assert.True(LineSpecial.Accept(s));
            Assert.Equal(LineSpecialPhase.Open, s.SpecialPhase);
            return s;
        }

        [Fact]
        public void TwentyFourEvents_FourteenPlusTenMinus_IssuesInOrder()
        {
            Assert.Equal(24, LineSpecial.All.Count);
            Assert.Equal(14, LineSpecial.All.Count(d => d.Plus));
            Assert.Equal(Enumerable.Range(94, 24), LineSpecial.All.Select(d => d.Issue));
            Assert.Equal(24, LineSpecial.All.Select(d => d.Id).Distinct().Count());
        }

        [Fact]
        public void Plan_FirstEventComesAfterTheTutorial_AndIsDeterministic()
        {
            var a = LineState.NewGame(0);
            Assert.True(a.SpecialNextAt <= LineOxygen.Full - LineEvents.TutorialCalm - 20);
            var b = LineState.NewGame(3);
            Assert.InRange(LineOxygen.Full - b.SpecialNextAt, LineSpecial.FirstMin - 1, LineSpecial.FirstMax + 1);
            Assert.Equal(b.SpecialNextAt, LineState.NewGame(3).SpecialNextAt);
        }

        [Fact]
        public void Advance_StartsAtTheTime_SchedulesTheNext_OneAtATime()
        {
            var s = Mid(2);
            s.OxygenLeft = s.SpecialNextAt + 1;
            Assert.False(LineSpecial.Advance(s, 1));
            s.OxygenLeft = s.SpecialNextAt;
            Assert.True(LineSpecial.Advance(s, 1));
            Assert.True(s.SpecialPhase != LineSpecialPhase.None || s.LastResult != null); // すぐ終わるもの (オーロラなど) は結果だけ残る
            Assert.Equal(1, s.SpecialCount);
            Assert.InRange(s.OxygenLeft - s.SpecialNextAt, LineSpecial.GapMin - 1, LineSpecial.GapMax + 1);
        }

        [Fact]
        public void NoEventsLateInTheOxygen_OrAfterTheShipIsDone()
        {
            var s = Mid(2);
            s.SpecialNextAt = 100;
            s.OxygenLeft = LineSpecial.LatestLeft;
            Assert.False(LineSpecial.Advance(s, 1));
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
        }

        [Fact]
        public void Planet0_OnlyPlusEvents_LaterPlanetsMixInMinus()
        {
            bool minusSeen = false;
            for (int k = 0; k < 40; k++)
            {
                var s0 = LineState.NewGame(0);
                s0.SpecialCount = k;
                Assert.True(LineSpecial.Pick(s0).Plus);
                var s3 = Mid(3);
                s3.SpecialCount = k;
                var d = LineSpecial.Pick(s3);
                if (d != null && !d.Plus) minusSeen = true;
            }
            Assert.True(minusSeen);
        }

        [Fact]
        public void Meteor_AddsOneToTheMergeMultiplier_ForThirtySeconds()
        {
            var s = Running("meteor");
            Assert.True(LineSpecial.IsActive(s, "meteor"));
            Assert.Equal(1, LineSpecial.MergeBonus(s));
            for (int i = 0; i < 30; i++) LineSpecial.Advance(s, 1);
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
            Assert.Equal(0, LineSpecial.MergeBonus(s));
        }

        [Fact]
        public void CometAndGravity_ScaleEveryStage()
        {
            var s = Mid();
            double before = LineSim.Capacity(s, s.Layout.Stages[0].Id);
            LineSpecial.Start(s, "comet");
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.Equal(before, LineSim.Capacity(s, s.Layout.Stages[0].Id), 6); // 前ぶれの間は効かない
            for (int i = 0; i < 5; i++) LineSpecial.Advance(s, 1);
            Assert.Equal(before * 1.5, LineSim.Capacity(s, s.Layout.Stages[0].Id), 6);
            var g = Running("gravity");
            Assert.Equal(0.7, LineSpecial.SpeedMultiplier(g, g.Layout.Stages[1].Id), 6);
        }

        [Fact]
        public void Eclipse_RaisesTheSalePrice()
        {
            var s = Mid();
            double p = LineSim.SalePrice(s);
            LineSpecial.Start(s, "eclipse");
            for (int i = 0; i < 5; i++) LineSpecial.Advance(s, 1);
            Assert.Equal(p * 1.5, LineSim.SalePrice(s), 6);
        }

        [Fact]
        public void Freeze_BlocksMerges_AndDebrisFillsFreeSlots()
        {
            var s = Mid();
            string st = s.Layout.Stages[0].Id;
            s.Units[st] = new List<int> { 1, 1 };
            Assert.True(LineShop.CanMerge(s, st));
            LineSpecial.Start(s, "freeze");
            Assert.False(LineShop.CanMerge(s, st));
            Assert.Equal(0, LineShop.TryMerge(s, st));
            LineSpecial.End(s);
            Assert.True(LineShop.CanMerge(s, st));

            var d = Mid();
            int free = LineSpecial.FreeSlots(d);
            LineSpecial.Start(d, "debris");
            Assert.Equal(System.Math.Max(0, free - 5), LineSpecial.FreeSlots(d));
            Assert.Equal(System.Math.Min(5, free), d.Debris.Values.Sum());
            LineSpecial.End(d);
            Assert.Equal(free, LineSpecial.FreeSlots(d));
        }

        [Fact]
        public void Blackout_StopsEverything_ChargingEndsItEarly()
        {
            var s = Running("blackout");
            Assert.Equal(0, LineSim.Capacity(s, s.Layout.Stages[0].Id));
            Assert.False(LineSpecial.BlackoutCharge(s, 0.6));
            Assert.True(LineSpecial.BlackoutCharge(s, 0.6));
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
            Assert.True(LineSim.Capacity(s, s.Layout.Stages[0].Id) > 0);
        }

        [Fact]
        public void Quake_StartsAFault_AndShortensTheGap()
        {
            var s = Running("quake");
            Assert.True(LineEvents.HasFault(s));
            Assert.Equal(LineSpecial.QuakeFaultGap, LineSpecial.FaultGap(s));
            LineEvents.EndFault(s);
            Assert.True(s.OxygenLeft - s.FaultNextAt <= LineSpecial.QuakeFaultGap + 1e-6);
        }

        [Fact]
        public void Whale_EightBubbles_BigIsFiveTimes()
        {
            var s = Running("whale");
            double small = LineSpecial.BubbleCredits(s, false);
            Assert.Equal(small * 5, LineSpecial.BubbleCredits(s, true));
            double cr = s.Credits;
            for (int i = 0; i < 10; i++) LineSpecial.WhaleTap(s, i == 0);
            Assert.Equal(cr + small * 5 + small * 7, s.Credits, 6);
        }

        [Fact]
        public void Aurora_StacksAndCarriesOverEscape_ButNotGameOver()
        {
            var s = Mid();
            LineSpecial.Start(s, "aurora");
            LineSpecial.Start(s, "aurora");
            Assert.Equal(2, s.Aurora);
            Assert.Equal(1.6, LineSpecial.RareMultiplier(s), 6);
            var n = LineState.NewGame(2);
            LineSpecial.Carry(s, n, false);
            Assert.Equal(2, n.Aurora);
            var g = LineState.NewGame(1);
            LineSpecial.Carry(s, g, true);
            Assert.Equal(0, g.Aurora);
        }

        [Fact]
        public void Warp_RunsSixtySecondsOfProduction_WithoutSpendingTime()
        {
            var s = Mid();
            double play = s.PlaySeconds, o2 = s.OxygenLeft, shipped = s.Shipped;
            LineSpecial.Start(s, "warp");
            for (int i = 0; i < 3; i++) LineSpecial.Advance(s, 1);
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
            Assert.Equal(play, s.PlaySeconds);
            Assert.Equal(o2, s.OxygenLeft);
            Assert.True(s.Shipped > shipped);
            Assert.NotNull(s.LastResult);
        }

        [Fact]
        public void Signal_AddsTwoCardsToTheNextShopOnly_SongMakesEquipmentRare()
        {
            var s = Opened("signal");
            int cards = LineStore.CardCount(s);
            LineSpecial.SignalResult(s, true);
            Assert.Equal(2, s.ShopCardBonus);
            LineStore.Open(s);
            Assert.Equal(cards + 2, LineStore.CardCount(s));
            Assert.Equal(0, s.ShopCardBonus);
            LineStore.Close(s);
            Assert.Equal(cards, LineStore.CardCount(s));

            var t = Mid();
            LineSpecial.Start(t, "song");
            Assert.True(t.SongNext);
            LineStore.Open(t);
            Assert.False(t.SongNext);
            Assert.All(t.Offers.Where(o => o.Kind == LineOfferKind.Unit), o => Assert.True(o.Rarity >= 1));
        }

        [Fact]
        public void Pirate_ChestGivesABoostOrAnItem()
        {
            var s = Mid();
            LineSpecial.Start(s, "pirate");
            int items = LineItems.TotalCount(s);
            string r = LineSpecial.PirateOpen(s);
            Assert.NotNull(r);
            Assert.True(s.Boosts.ContainsKey("chest") || LineItems.TotalCount(s) == items + 1);
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
        }

        [Fact]
        public void Gamble_BetsAtMostHalf_DoubleOrNothing()
        {
            var s = Opened("gamble");
            double cr = s.Credits, max = LineSpecial.GambleMax(s);
            Assert.Equal(System.Math.Floor(cr / 2), max);
            bool win = LineSpecial.GambleFlip(s, cr, true);
            Assert.Equal(win ? cr + max : cr - max, s.Credits, 6);
        }

        [Fact]
        public void Crystal_MidIsThree_BigIsTen()
        {
            var s = Opened("crystal");
            double unit = LineSpecial.CrystalUnit(s), cr = s.Credits;
            Assert.Equal(unit * (2 + 3 + 10), LineSpecial.CrystalResult(s, 2, 1, 1), 6);
            Assert.Equal(cr + unit * 15, s.Credits, 6);
        }

        [Fact]
        public void Tower_FillsThreeTiers_EachGivesFrontierData_OncePerPlanet()
        {
            var s = Running("tower");
            Assert.True(s.TowerGoal > 0);
            double fr = s.Frontier;
            s.Shipped = s.TowerStart + s.TowerGoal * 0.7;
            LineSpecial.Advance(s, 1);
            Assert.Equal(2, s.TowerTier);
            Assert.Equal(fr + 2, s.Frontier);
            s.Shipped = s.TowerStart + s.TowerGoal * 2;
            LineSpecial.Advance(s, 1);
            Assert.Equal(fr + 3, s.Frontier);
            LineSpecial.End(s);
            for (int k = 0; k < 40; k++) { s.SpecialCount = k; Assert.NotEqual("tower", LineSpecial.Pick(s)?.Id); }
        }

        [Fact]
        public void Raid_PayingOrLosingCostsAQuarter_WinningDropsCredits()
        {
            var s = Mid();
            LineSpecial.Start(s, "raid");
            double cr = s.Credits;
            LineSpecial.Dismiss(s); // 払う
            Assert.Equal(cr - System.Math.Floor(cr * 0.25), s.Credits, 6);

            var t = Mid();
            LineSpecial.Start(t, "raid");
            cr = t.Credits;
            for (int i = 0; i < 8; i++) LineSpecial.Advance(t, 1); // 選ばずに時間切れ = 負け
            Assert.Equal(cr - System.Math.Floor(cr * 0.25), t.Credits, 6);

            var w = Opened("raid");
            cr = w.Credits;
            LineSpecial.RaidResult(w, true, 12);
            Assert.True(w.Credits > cr);
        }

        [Fact]
        public void Blackhole_FailTakesTheLowestUnitOfTheFullestStage()
        {
            var s = Opened("blackhole");
            string st = LineSpecial.BlackholeTarget(s);
            Assert.NotNull(st);
            int n = LineShop.Count(s, st);
            int lowest = s.Units[st].Min(u => LineUnit.Tier(u));
            int lost = LineSpecial.BlackholeResult(s, false);
            Assert.Equal(n - 1, LineShop.Count(s, st));
            Assert.Equal(lowest, LineUnit.Tier(lost));

            var ok = Opened("blackhole");
            st = LineSpecial.BlackholeTarget(ok);
            n = LineShop.Count(ok, st);
            Assert.Equal(-1, LineSpecial.BlackholeResult(ok, true));
            Assert.Equal(n, LineShop.Count(ok, st));
        }

        [Fact]
        public void Convoy_GoodsStackTheirTime()
        {
            var s = Opened("convoy");
            double cr = s.Credits;
            var g = LineSpecial.FindGood(s, "cv_boost");
            Assert.True(LineSpecial.Buy(s, "cv_boost"));
            Assert.True(LineSpecial.Buy(s, "cv_boost"));
            Assert.Equal(cr - 2 * LineSpecial.PriceOf(s, g), s.Credits, 6);
            Assert.Equal(120, s.Boosts["cv_boost"], 6);
            Assert.Equal(1.3, LineSpecial.SpeedMultiplier(s, s.Layout.Stages[0].Id), 6);
            Assert.True(LineSpecial.Buy(s, "cv_guard"));
            Assert.True(LineSpecial.NoFaults(s));
        }

        [Fact]
        public void RareShop_FourRareGoods_PutsTheUnitInTheSlot()
        {
            var s = Opened("rareshop");
            Assert.Equal(new[] { 1, 2, 2, 3 }, s.RareGoods.Select(g => g.Rarity));
            s.Credits = 1e9;
            foreach (var st in s.Layout.Stages) s.Units[st.Id] = new List<int> { 1 };
            var g0 = s.RareGoods[0];
            Assert.True(LineSpecial.Buy(s, g0.Id));
            Assert.Contains(s.Units[g0.Stage], u => LineUnit.Rarity(u) == 1);
            Assert.False(LineSpecial.Buy(s, g0.Id)); // 1 品 1 回
        }

        [Fact]
        public void Shady_ItemsAreHeld_AndUsedLater_WithTheirSideEffects()
        {
            var s = Opened("shady");
            Assert.True(LineSpecial.Buy(s, "sh_o2"));
            Assert.False(LineSpecial.Buy(s, "sh_o2"));
            Assert.Equal(1, LineSpecial.ShadyCount(s, "sh_o2"));
            s.OxygenLeft = 200;
            Assert.True(LineSpecial.UseShady(s, "sh_o2"));
            Assert.Equal(320, s.OxygenLeft, 6);
            Assert.Equal(-2, s.ShopCardBonus);
            Assert.Equal(0, LineSpecial.ShadyCount(s, "sh_o2"));

            var o = Opened("shady");
            LineSpecial.Buy(o, "sh_oil");
            LineSpecial.UseShady(o, "sh_oil");
            string st = o.Layout.Stages[0].Id;
            Assert.Equal(2.0, LineSpecial.SpeedMultiplier(o, st), 6);
            o.Boosts["sh_oil"] = 10;
            Assert.Equal(0, LineSpecial.SpeedMultiplier(o, st));
        }

        [Fact]
        public void ShadyFleet_SmuggleRepeatExtendsOnlyTheGoodPart_ContractDrainsOxygen()
        {
            var s = Opened("shadyfleet");
            LineSpecial.Buy(s, "sf_smuggle");
            Assert.Equal(90, s.Boosts["sf_smuggle"], 6);
            LineSpecial.Buy(s, "sf_smuggle");
            Assert.Equal(150, s.Boosts["sf_smuggle"], 6); // 副作用の 30 秒は 1 回分
            LineSpecial.Buy(s, "sf_contract");
            Assert.Equal(2.0, LineSpecial.SaleMultiplier(s), 6);
            Assert.Equal(1.5, LineSpecial.OxygenDrain(s), 6);
            double o2 = s.OxygenLeft;
            LineOxygen.Tick(s, 2, false);
            Assert.Equal(o2 - 3, s.OxygenLeft, 6);
        }

        [Fact]
        public void BlackMarket_FourOfEight_ReversalWithTwoOfTheSameTag()
        {
            var s = Opened("blackmarket");
            var goods = LineSpecial.GoodsOf(s);
            Assert.Equal(4, goods.Count);
            Assert.Equal(4, goods.Select(g => g.Tag).Distinct().Count());
            var g = goods[0];
            Assert.True(LineSpecial.Buy(s, g.Id));
            Assert.False(LineSpecial.Buy(s, g.Id));
            Assert.NotNull(s.BlackStage);
            Assert.False(LineSpecial.HasReversal(s, g.Tag, 2));
            s.Black.Add(g.Id);
            Assert.True(LineSpecial.HasReversal(s, g.Tag, 2));
            Assert.False(string.IsNullOrEmpty(LineSpecial.ReversalText(g.Tag, 2)));
            // 次の惑星には持っていかない
            LineSpecial.Plan(s);
            Assert.Empty(s.Black);
        }

        [Fact]
        public void BlackMarket_VaultPaysNow_AndDebtReversalPaysBackAtTheShip()
        {
            var s = Mid();
            s.SpecialId = "blackmarket";
            s.SpecialPhase = LineSpecialPhase.Open;
            s.Black.Add("bm_vault");
            s.Black.Add("bm_vault");
            s.BlackPaid = 100;
            double cr = s.Credits;
            Assert.Equal(200, LineSpecial.OnShipComplete(s));
            Assert.Equal(cr + 200, s.Credits, 6);
            Assert.Equal(0.8 * 0.8, LineSpecial.SaleMultiplier(s), 6);
        }

        [Fact]
        public void SaveRoundTrip_KeepsTheSpecialState_OpenScreensComeBackAsNotice()
        {
            var s = Opened("shady");
            LineSpecial.Buy(s, "sh_coin");
            s.Aurora = 2; s.ShopCardBonus = 2; s.SongNext = true;
            s.TowerDone = true; s.TowerTier = 1; s.TowerGoal = 50;
            s.Black.Add("bm_fan"); s.BlackStage = s.Layout.Stages[1].Id; s.BlackPaid = 40;
            s.Boosts["cv_sale"] = 33;
            var r = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal("shady", r.SpecialId);
            Assert.Equal(LineSpecialPhase.Notice, r.SpecialPhase);
            Assert.Equal(1, LineSpecial.ShadyCount(r, "sh_coin"));
            Assert.Equal(2, r.Aurora);
            Assert.Equal(2, r.ShopCardBonus);
            Assert.True(r.SongNext);
            Assert.True(r.TowerDone);
            Assert.Equal(1, r.TowerTier);
            Assert.Equal(new[] { "bm_fan" }, r.Black);
            Assert.Equal(s.BlackStage, r.BlackStage);
            Assert.Equal(40, r.BlackPaid);
            Assert.Equal(33, r.Boosts["cv_sale"], 6);
            Assert.Equal(s.SpecialNextAt, r.SpecialNextAt);
            Assert.Equal(s.SpecialCount, r.SpecialCount);
        }

        [Fact]
        public void SaveWithoutSpecialFields_PlansFromTheCurrentOxygen()
        {
            var s = Mid(2);
            s.OxygenLeft = 300;
            var d = LineSave.ToData(s);
            d.specialId = null; d.specialPhase = 0; d.specialNextAt = -1; d.specialCount = 0;
            var r = LineSave.FromData(d);
            Assert.Equal(LineSpecialPhase.None, r.SpecialPhase);
            Assert.True(r.SpecialNextAt > 0 && r.SpecialNextAt < 300);
        }

        [Fact]
        public void NoBadEventsProtocol_KeepsMinusEventsAway()
        {
            var s = Mid(4);
            var p = LineProtocols.All.FirstOrDefault(x => { var t = Mid(4); t.Protocols[x.Id] = 1; return LineProtocols.NoBadEvents(t); });
            if (p == null) return;
            s.Protocols[p.Id] = 1;
            for (int k = 0; k < 40; k++) { s.SpecialCount = k; Assert.True(LineSpecial.Pick(s).Plus); }
        }
    }
}

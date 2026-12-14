using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>速さの段位とフルライン (Issue #129)・着陸プロトコル (Issue #132)。</summary>
    public class LineRankProtocolTests
    {
        private static LineState With(string id, int level = 1, int planet = 0)
        {
            var s = LineState.NewGame(planet);
            s.Protocols[id] = level;
            s.ProtocolOrder.Add(id);
            return s;
        }

        private static void Calm(LineState s, double starved)
        {
            foreach (var st in s.Status.Values) { st.Starved = starved; st.Blocked = 0; }
        }

        // ---------------- 速さの段位 ----------------

        [Fact]
        public void RankStartsAtIgnition_AndRisesWithTheSlowestStage()
        {
            var s = LineState.NewGame(0);
            Calm(s, 1); // フルラインにはしない
            Assert.Equal(LineRankFlags.None, LineRank.Tick(s, 0.1) & LineRankFlags.RankUp);
            Assert.Equal(LineRank.Speed(s), s.RankBase, 9);
            Assert.Equal("点火", LineRank.Current(s).Name);
            // 全工程を Lv2 にすると ×2.5 → 推進 (×2)
            foreach (var def in s.Layout.Stages) s.Units[def.Id] = new System.Collections.Generic.List<int> { 2 };
            Assert.Equal(2.5, LineRank.Ratio(s), 6);
            Assert.True((LineRank.Tick(s, 0.1) & LineRankFlags.RankUp) != 0);
            Assert.Equal("推進", LineRank.Current(s).Name);
            Assert.Equal("巡航", LineRank.Next(s).Name);
            Assert.InRange(LineRank.Progress(s), 0.0, 1.0);
            // 下がっても段位はそのまま
            foreach (var def in s.Layout.Stages) s.Units[def.Id] = new System.Collections.Generic.List<int> { 1 };
            LineRank.Tick(s, 0.1);
            Assert.Equal(1, s.RankBest);
        }

        [Fact]
        public void RankTableMatchesTheMock()
        {
            Assert.Equal(10, LineRank.Ranks.Count);
            Assert.Equal(new double[] { 1, 2, 5, 10, 25, 50, 100, 250, 500, 1000 }, LineRank.Ranks.Select(r => r.Multiplier));
            Assert.Equal(new[] { 3, 6, 9 }, Enumerable.Range(0, 10).Where(i => LineRank.Ranks[i].Fx == 3));
            Assert.Equal(9, LineRank.IndexFor(5000));
            Assert.Equal(2, LineRank.IndexFor(7.4));
        }

        [Fact]
        public void MomentaryBoostsDoNotCountForTheRank()
        {
            var s = LineState.NewGame(0);
            double speed = LineRank.Speed(s);
            s.Boosts[LineItems.LineBoost] = 30;
            s.FullLeft = 10;
            Assert.Equal(speed, LineRank.Speed(s), 9);
            Assert.True(LineSim.LineProductsPerSecond(s) > speed * 2);
        }

        // ---------------- フルライン ----------------

        [Fact]
        public void FullLineAfterTenCalmSeconds_GivesTenPercentForThirtySeconds()
        {
            var s = LineState.NewGame(0);
            Calm(s, 0);
            double cap = LineSim.Capacity(s, "Mine");
            var flags = LineRankFlags.None;
            for (int i = 0; i < 99; i++) flags |= LineRank.Tick(s, 0.1);
            Assert.Equal(LineRankFlags.None, flags & LineRankFlags.FullStart);
            Assert.True(LineRank.CalmLeft(s) > 0);
            flags = LineRank.Tick(s, 0.2);
            Assert.True((flags & LineRankFlags.FullStart) != 0);
            Assert.Equal(1, s.FullCount);
            Assert.Equal(cap * 1.1, LineSim.Capacity(s, "Mine"), 6);
            Assert.Equal(cap, LineSim.Capacity(s, "Mine", false), 6);
            flags = LineRankFlags.None;
            for (int i = 0; i < 300; i++) flags |= LineRank.Tick(s, 0.1);
            Assert.True((flags & LineRankFlags.FullEnd) != 0);
            Assert.False(LineRank.FullActive(s));
        }

        [Fact]
        public void WaitingForMaterialsResetsTheCount_FullSyncShortensIt()
        {
            var s = LineState.NewGame(0);
            Calm(s, 0);
            LineRank.Tick(s, 6);
            s.Status["Assemble"].Starved = 0.5;
            LineRank.Tick(s, 0.1);
            Assert.Equal(0, s.FullCalm);
            var f = With(LineProtocols.FullSync);
            Calm(f, 0);
            Assert.True((LineRank.Tick(f, 5) & LineRankFlags.FullStart) != 0);
            Assert.Equal(1.3, LineRank.FullLineMultiplier(f), 9);
        }

        // ---------------- 引き・選ぶ ----------------

        [Fact]
        public void DealShowsThreeDifferentReadyProtocols_Deterministically()
        {
            for (int seed = 1; seed < 60; seed++)
            {
                var s = LineState.NewGame(0);
                LineProtocols.StartRun(s, seed);
                Assert.Equal(3, s.ProtocolOffer.Count);
                Assert.Equal(3, s.ProtocolOffer.Distinct().Count());
                Assert.All(s.ProtocolOffer, id => Assert.True(LineProtocols.Find(id).Ready));
                var again = LineState.NewGame(0);
                LineProtocols.StartRun(again, seed);
                Assert.Equal(s.ProtocolOffer, again.ProtocolOffer);
            }
            Assert.Equal(30, LineProtocols.All.Count);
            Assert.Equal(2, LineProtocols.All.Count(d => !d.Ready));
        }

        [Fact]
        public void RarityWeightsFollowTheMock()
        {
            Assert.Equal(1, LineProtocols.RarityFor(0.59));
            Assert.Equal(2, LineProtocols.RarityFor(0.61));
            Assert.Equal(3, LineProtocols.RarityFor(0.95));
            int legend = 0, n = 0;
            for (int seed = 1; seed <= 400; seed++)
            {
                var s = LineState.NewGame(0);
                LineProtocols.StartRun(s, seed);
                legend += s.ProtocolOffer.Count(id => LineProtocols.Find(id).Rarity == 3);
                n += 3;
            }
            Assert.InRange(legend / (double)n, 0.04, 0.13);
        }

        [Fact]
        public void PickingStacksUpToThree_AndMaxedOrSingleOnesAreNotOfferedAgain()
        {
            var s = LineState.NewGame(0);
            s.ProtocolOffer.Add(LineProtocols.FullThrottle);
            Assert.True(LineProtocols.IsPicking(s));
            Assert.True(LineProtocols.Pick(s, 0));
            Assert.False(LineProtocols.IsPicking(s));
            Assert.Equal(1, LineProtocols.Level(s, LineProtocols.FullThrottle));
            s.Protocols[LineProtocols.FullThrottle] = 3;
            s.Protocols[LineProtocols.AutoMerge] = 1;
            for (int seed = 1; seed < 80; seed++)
            {
                s.RunSeed = seed;
                LineProtocols.Deal(s);
                Assert.DoesNotContain(LineProtocols.FullThrottle, s.ProtocolOffer);
                Assert.DoesNotContain(LineProtocols.AutoMerge, s.ProtocolOffer);
            }
        }

        [Fact]
        public void EscapeKeepsProtocolsAndDealsAgain_RetryKeepsWithoutDealing()
        {
            var s = With(LineProtocols.HighPrice);
            s.RunSeed = 5;
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Equal(1, LineProtocols.Level(n, LineProtocols.HighPrice));
            Assert.True(LineProtocols.IsPicking(n));
            Assert.Equal(5, n.RunSeed);
            Assert.Equal(0, n.RankBase);
            var dead = With(LineProtocols.HighPrice);
            dead.OxygenLeft = 0;
            var r = LineOxygen.Retry(dead);
            Assert.Equal(1, LineProtocols.Level(r, LineProtocols.HighPrice));
            Assert.False(LineProtocols.IsPicking(r));
        }

        [Fact]
        public void SaveKeepsProtocolsOfferRankAndFullLine()
        {
            var s = With(LineProtocols.LuckyMerge, 2);
            s.Protocols[LineProtocols.SaveAir] = 1;
            s.ProtocolOrder.Add(LineProtocols.SaveAir);
            s.ProtocolOffer.AddRange(new[] { LineProtocols.HighPrice, LineProtocols.DoubleMine, LineProtocols.LightHull });
            s.RunSeed = 77; s.RankBase = 0.5; s.RankBest = 3; s.FullCalm = 4; s.FullLeft = 12; s.FullCount = 2; s.TailwindLeft = 9;
            var b = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(new[] { LineProtocols.LuckyMerge, LineProtocols.SaveAir }, b.ProtocolOrder);
            Assert.Equal(2, LineProtocols.Level(b, LineProtocols.LuckyMerge));
            Assert.Equal(s.ProtocolOffer, b.ProtocolOffer);
            Assert.Equal((77, 0.5, 3, 4.0, 12.0, 2, 9.0), (b.RunSeed, b.RankBase, b.RankBest, b.FullCalm, b.FullLeft, b.FullCount, b.TailwindLeft));
        }

        // ---------------- 効き目 ----------------

        [Fact]
        public void SpeedProtocolsMultiplyCapacity()
        {
            var plain = LineState.NewGame(0);
            double mine = LineSim.Capacity(plain, "Mine"), smelt = LineSim.Capacity(plain, "Smelt");
            Assert.Equal(mine * 1.35, LineSim.Capacity(With(LineProtocols.FullThrottle, 2), "Mine"), 6);
            Assert.Equal(mine * 1.5 * 1.5, LineSim.Capacity(With(LineProtocols.LastStand).Also(x => x.Protocols[LineProtocols.GlassCannon] = 1), "Mine"), 6);
            var dm = With(LineProtocols.DoubleMine, 3);
            Assert.Equal(mine * 2.5, LineSim.Capacity(dm, "Mine"), 6);
            Assert.Equal(smelt, LineSim.Capacity(dm, "Smelt"), 6);
            var start = With(LineProtocols.StartBoost);
            Assert.Equal(mine * 2, LineSim.Capacity(start, "Mine"), 6);
            start.PlaySeconds = 121;
            Assert.Equal(mine, LineSim.Capacity(start, "Mine"), 6);
        }

        [Fact]
        public void BottleneckFixSpeedsUpTheSlowestStageOnly()
        {
            var s = With(LineProtocols.BottleneckFix);
            var plain = LineState.NewGame(0);
            string slow = LineAnalysis.Bottleneck(plain);
            Assert.Equal(LineSim.Capacity(plain, slow) * 1.3, LineSim.Capacity(s, slow), 6);
            foreach (var def in s.Layout.Stages)
                if (def.Id != slow) Assert.Equal(LineSim.Capacity(plain, def.Id), LineSim.Capacity(s, def.Id), 6);
        }

        [Fact]
        public void LineAndShopRulesChange()
        {
            Assert.True(LineTree.BufferCap(With(LineProtocols.DirectBelt)) >= LineTree.NoBufferCap);
            var plain = LineState.NewGame(0);
            Assert.Equal(LineShop.SlotCap(plain) + 2, LineShop.SlotCap(With(LineProtocols.ExtraSlot, 2), "Smelt"));
            var focus = With(LineProtocols.FocusMine);
            Assert.Equal(LineShop.SlotCap(plain), LineShop.SlotCap(focus, "Mine"));
            Assert.Equal(LineShop.SlotCap(plain) - 1, LineShop.SlotCap(focus, "Smelt"));
            Assert.Equal(System.Math.Round(LineShop.Price(plain, "Smelt") * 0.7), LineShop.Price(With(LineProtocols.HalfPrice), "Smelt"), 0);

            var wide = With(LineProtocols.WideShop);
            Assert.Equal(8, LineStore.CardCount(wide));
            Assert.Equal(0, LineStore.RerollCost(wide));
            wide.Rerolls = 1;
            Assert.Equal(LineStore.RerollBase, LineStore.RerollCost(wide));
            Assert.Equal(5, LineStore.CardCount(With(LineProtocols.Gamble)));
            LineStore.Open(wide);
            Assert.Equal(8 + LineStore.ItemCards, wide.Offers.Count);
        }

        [Fact]
        public void SalePriceProtocols()
        {
            var plain = LineState.NewGame(0);
            double p = LineSim.SalePrice(plain);
            Assert.Equal(p * 1.45, LineSim.SalePrice(With(LineProtocols.HighPrice, 2)), 6);
            Assert.Equal(p * 1.3, LineSim.SalePrice(With(LineProtocols.GoldenRule)), 6);
            Assert.Equal(p * 1.2, LineSim.SalePrice(With(LineProtocols.FocusMine)), 6);
            Assert.Equal(p * 0.8, LineSim.SalePrice(With(LineProtocols.Loan)), 6);
            Assert.Equal(p * 1.5, LineSim.SalePrice(With(LineProtocols.Gamble)), 6);
        }

        [Fact]
        public void OxygenShipAndItemProtocols()
        {
            var air = With(LineProtocols.SaveAir);
            LineOxygen.Tick(air, 10, false);
            Assert.Equal(LineOxygen.Full - 8, air.OxygenLeft, 6);
            var last = With(LineProtocols.LastStand);
            LineOxygen.Tick(last, 10, false);
            Assert.Equal(LineOxygen.Full - 13, last.OxygenLeft, 6);
            var plain = LineState.NewGame(0);
            Assert.Equal(System.Math.Round(plain.ShipNeed * 0.8), With(LineProtocols.LightHull).ShipNeed);

            var items = With(LineProtocols.LongItems);
            LineItems.Add(items, LineItems.LineBoost);
            Assert.True(LineItems.TryUse(items, LineItems.LineBoost));
            Assert.Equal(LineItems.BoostSeconds * 2, LineItems.BoostLeft(items, LineItems.LineBoost), 6);

            var cargo = With(LineProtocols.BigCargo);
            cargo.Credits = 1e6;
            LineUfo.ArriveNow(cargo);
            Assert.True(LineUfo.Open(cargo));
            Assert.True(LineUfo.TryBuy(cargo, LineItems.Oxygen));
            Assert.Equal(2, LineItems.Count(cargo, LineItems.Oxygen));
        }

        [Fact]
        public void LuckyStarsStopsBadEventsAndAlwaysBringsTheUfo_GlassCannonBreaksMore()
        {
            for (int retry = 0; retry < 12; retry++)
            {
                var s = With(LineProtocols.LuckyStars, 1, 1);
                s.Retries = retry;
                LineProtocols.Land(s);
                Assert.True(s.UfoAt > 0);
                Assert.Equal(-1, s.FaultNextAt);
                Assert.Single(LineEvents.Schedule(s));
                s.OxygenLeft = 100;
                Assert.Equal(LineWeather.Clear, LineEvents.Weather(s));
            }
            var g = With(LineProtocols.GlassCannon, 1, 1);
            LineEvents.StartFault(g, "Mine", LineFaultKind.Jam);
            g.OxygenLeft = 500;
            LineEvents.EndFault(g);
            Assert.InRange(500 - g.FaultNextAt, 40 - 1, 60 + 1);
        }

        [Fact]
        public void MergeProtocols()
        {
            // 自動マージ (Issue #198: 最初は切。入にすると同じ Lv の2台がそろうとすぐまとまる)
            var auto = With(LineProtocols.Compound);
            auto.AutoMergeOn = true;
            auto.Units["Mine"].Add(1);
            Assert.Equal(1, LineProtocols.Tick(auto, 0.1));
            Assert.Equal(new[] { 2 }, auto.Units["Mine"]);
            // 大当たりマージ: 何度か試すと2段上がることがある
            int jumps = 0;
            for (int seed = 1; seed <= 40; seed++)
            {
                var m = With(LineProtocols.LuckyMerge, 3);
                m.RunSeed = seed;
                m.Units["Mine"].Add(1);
                if (LineShop.TryMerge(m, "Mine") == 3) jumps++;
            }
            Assert.InRange(jumps, 10, 34);
            // 生まれつき Lv3: 買った設備は Lv3。値段の伸びはカードの段位のまま
            var born = With(LineProtocols.BornLv3);
            born.Credits = 1e6;
            born.Offers.Add(new LineOffer { Stage = "Smelt", Tier = 1, Price = 10 });
            Assert.True(LineStore.TryBuy(born, 0));
            Assert.Contains(3, born.Units["Smelt"]);
            Assert.Equal(1, born.Bought["Smelt"]);
        }

        [Fact]
        public void CompoundLoanAndTailwind()
        {
            var c = With(LineProtocols.Compound);
            c.Credits = 100;
            c.PlaySeconds = 10.05;
            LineProtocols.Tick(c, 0.1);
            Assert.Equal(101, c.Credits, 6);
            c.PlaySeconds += 0.1; // LineSim.Tick が進めた後に呼ぶ
            LineProtocols.Tick(c, 0.1); // 区切りをまたがなければ増えない
            Assert.Equal(101, c.Credits, 6);

            var loan = With(LineProtocols.Loan);
            double before = loan.Credits;
            LineProtocols.Land(loan);
            Assert.Equal(before + LineProtocols.LoanCredits(loan, 1), loan.Credits, 6);
            Assert.True(LineProtocols.LoanCredits(loan, 1) > 0);

            var w = With(LineProtocols.RankWind);
            Calm(w, 1);
            LineRank.Tick(w, 0.1);
            foreach (var def in w.Layout.Stages) w.Units[def.Id] = new System.Collections.Generic.List<int> { 2 };
            LineRank.Tick(w, 0.1);
            Assert.Equal(30, w.TailwindLeft, 6);
            double cap = LineSim.Capacity(w, "Mine", false);
            Assert.Equal(cap * LineProtocols.TailwindMultiplier, LineSim.Capacity(w, "Mine"), 6);
        }
    }

    internal static class TestExt
    {
        public static LineState Also(this LineState s, System.Action<LineState> f) { f(s); return s; }
    }
}

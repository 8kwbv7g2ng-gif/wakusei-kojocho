using System;
using System.Collections.Generic;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核の開拓ツリー (Issue #77): 脱出でもらう開拓データで買う、惑星をまたいで残る強化。</summary>
    public class LineFrontierTests
    {
        private static LineState Escaped(double frontier)
        {
            var s = LineState.NewGame(1);
            s.Escapes = 1;
            s.Frontier = frontier;
            s.FrontierEarned = frontier;
            return s;
        }

        [Fact]
        public void LockedUntilTheFirstEscape()
        {
            var s = LineState.NewGame();
            s.Frontier = 1000; // データがあっても、脱出前は買えない
            Assert.False(LineFrontier.Unlocked(s));
            Assert.False(LineFrontier.CanBuy(s, LineFrontier.Credits));
            Assert.False(LineFrontier.AnyAffordable(s));
            Assert.True(LineFrontier.Unlocked(Escaped(0)));
        }

        [Fact]
        public void AClearBuysOneOrTwoNodes()
        {
            // Issue #80 のコメント: 5惑星クリアが前提。1惑星クリアで 1〜2 個買える程度
            var cheapest = new List<double>();
            foreach (var n in LineFrontier.Nodes) cheapest.Add(LineFrontier.NextCost(LineState.NewGame(), n));
            cheapest.Sort();
            Assert.Equal(1, cheapest[0]);
            var s = LineState.NewGame(0);
            s.Shipped = s.Layout.ShipRequirement;
            s.OxygenLeft = 90;
            s.BestTier = 3;
            double first = LineEscape.EscapeTotal(s); // 惑星0 をふつうに脱出したとき (4)
            Assert.Equal(4, first);
            Assert.True(cheapest[0] + cheapest[1] <= first);           // 2 個は買える
            Assert.True(cheapest[0] + cheapest[1] + cheapest[2] > first); // 3 個は買えない
        }

        [Fact]
        public void BuyingSpendsDataAndRaisesTheLevel_UpToTheMax()
        {
            var s = Escaped(10000);
            var n = LineFrontier.Find(LineFrontier.AwayCap);
            Assert.True(LineFrontier.TryBuy(s, n.Id));
            Assert.Equal(10000 - 3, s.Frontier);
            Assert.Equal(1, LineFrontier.Level(s, n.Id));
            Assert.True(LineFrontier.TryBuy(s, n.Id));
            Assert.Equal(10000 - 3 - 7, s.Frontier);
            Assert.False(LineFrontier.TryBuy(s, n.Id)); // 上げきった
            Assert.Equal(-1, LineFrontier.NextCost(s, n));
            Assert.Equal(10000 - 10, s.Frontier);
        }

        [Fact]
        public void NotEnoughDataCannotBuy()
        {
            var s = Escaped(0.5);
            Assert.False(LineFrontier.TryBuy(s, LineFrontier.Credits));
            Assert.Equal(0.5, s.Frontier);
            Assert.False(LineFrontier.AnyAffordable(s));
            s.Frontier = 1;
            Assert.True(LineFrontier.AnyAffordable(s));
            Assert.False(LineFrontier.TryBuy(s, "nope"));
        }

        [Fact]
        public void HullIsRepeatableWithRisingPrice()
        {
            var s = Escaped(1e9);
            var n = LineFrontier.Find(LineFrontier.Hull);
            Assert.Equal(5, LineFrontier.NextCost(s, n));
            LineFrontier.TryBuy(s, n.Id);
            Assert.Equal(8, LineFrontier.NextCost(s, n));
            for (int i = 1; i < n.MaxLevel; i++) Assert.True(LineFrontier.TryBuy(s, n.Id));
            Assert.False(LineFrontier.TryBuy(s, n.Id));
            Assert.Equal(0.665, LineFrontier.HullMultiplier(s), 3);
        }

        [Fact]
        public void SlotNodeIsTheExpensiveBuyOnce()
        {
            var n = LineFrontier.Find(LineFrontier.Slot);
            Assert.True(n.BuyOnce);
            double lap1 = 4 + 4 + 5 + 5 + 6; // 5惑星の開拓データ (100% で脱出)
            Assert.True(LineFrontier.NextCost(LineState.NewGame(), n) > lap1);
            foreach (var o in LineFrontier.Nodes)
                if (o != n) Assert.True(LineFrontier.NextCost(LineState.NewGame(), o) < LineFrontier.NextCost(LineState.NewGame(), n));
        }

        [Fact]
        public void EffectsReachTheEconomy()
        {
            var s = Escaped(1e9);
            double price0 = LineShop.Price(s, "Mine");
            double speed0 = LineSim.Capacity(s, "Mine");
            double sale0 = LineSim.SalePrice(s);
            int slots0 = LineShop.SlotCap(s);
            foreach (var id in new[] { LineFrontier.Discount, LineFrontier.Speed, LineFrontier.Sale, LineFrontier.Slot })
                Assert.True(LineFrontier.TryBuy(s, id));
            Assert.True(LineShop.Price(s, "Mine") <= price0);
            Assert.Equal(speed0 * 1.05, LineSim.Capacity(s, "Mine"), 6);
            Assert.Equal(sale0 * 1.05, LineSim.SalePrice(s), 6);
            Assert.Equal(slots0 + 1, LineShop.SlotCap(s));
            Assert.Equal(0.95, LineFrontier.PriceMultiplier(s), 6);
        }

        [Fact]
        public void AwayNodesRaiseOfflineRateAndCap()
        {
            var s = Escaped(1e9);
            Assert.Equal(0.5, LineOffline.Efficiency(s), 6);
            Assert.Equal(11 * 3600, LineOffline.CapSeconds(s));
            LineFrontier.TryBuy(s, LineFrontier.AwayRate);
            LineFrontier.TryBuy(s, LineFrontier.AwayCap);
            Assert.Equal(0.6, LineOffline.Efficiency(s), 6);
            Assert.Equal(13 * 3600, LineOffline.CapSeconds(s));
            var r = LineOffline.Run(s, 20 * 3600);
            Assert.Equal(13 * 3600, r.AppliedSeconds);
            Assert.Equal(0.6, r.Efficiency, 6);
        }

        [Fact]
        public void SecondLapNeedsMoreAndHullOffsetsIt()
        {
            var p0 = LineState.NewGame(0);
            var p4 = LineState.NewGame(4); // 2周目のプロメテウス
            Assert.Equal(p0.Layout, p4.Layout);
            Assert.Equal(p0.Layout.ShipRequirement, p0.ShipNeed);
            Assert.Equal(p0.Layout.ShipRequirement * 1.5, p4.ShipNeed);
            Assert.Equal(p0.Layout.ShipRequirement * 2.0, LineState.NewGame(8).ShipNeed);
            for (int i = 0; i < 10; i++) p4.FrontierTree[LineFrontier.Hull] = i + 1;
            Assert.True(p4.ShipNeed <= p0.ShipNeed); // 10段で 2周目の伸びを打ち消す
            p4.Shipped = p4.ShipNeed;
            Assert.True(p4.ShipComplete);
        }

        [Fact]
        public void EscapeCarriesTheTreeAndLandingCreditsApply()
        {
            var s = Escaped(1e9);
            LineFrontier.TryBuy(s, LineFrontier.Credits);
            LineFrontier.TryBuy(s, LineFrontier.Credits);
            LineFrontier.TryBuy(s, LineFrontier.Hull);
            s.Shipped = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Equal(2, LineFrontier.Level(n, LineFrontier.Credits));
            Assert.Equal(1, LineFrontier.Level(n, LineFrontier.Hull));
            Assert.Equal(LineDefs.StartCredits + 100, n.Credits);
            Assert.Equal(2, n.Escapes);
            Assert.Contains($"{LineFrontier.ShipNeedAt(n.Layout.ShipRequirement, n.Planet, 1):0} 個", LineEscape.IntroBody(n.Planet, 1, 0));
        }

        [Fact]
        public void SaveVersion4_RoundTripsTheTree_AndOlderSavesReadEmpty()
        {
            var s = Escaped(1e9);
            LineFrontier.TryBuy(s, LineFrontier.Speed);
            LineFrontier.TryBuy(s, LineFrontier.Speed);
            LineFrontier.TryBuy(s, LineFrontier.Slot);
            var d = LineSave.ToData(s);
            Assert.Equal(LineSave.CurrentVersion, d.version);
            var back = LineSave.FromData(d);
            Assert.Equal(2, LineFrontier.Level(back, LineFrontier.Speed));
            Assert.Equal(1, LineFrontier.Level(back, LineFrontier.Slot));

            d.frontierTree.Add(new LineTreeEntry { id = "unknown", level = 3 });
            d.frontierTree.Add(new LineTreeEntry { id = LineFrontier.AwayCap, level = 99 });
            back = LineSave.FromData(d);
            Assert.False(back.FrontierTree.ContainsKey("unknown"));
            Assert.Equal(2, LineFrontier.Level(back, LineFrontier.AwayCap)); // 上限で切る

            var old = LineSave.FromData(new LineSaveData { version = 3, planet = 1, escapes = 1, frontier = 300, frontierTree = null });
            Assert.Empty(old.FrontierTree);
            Assert.Equal(4, old.Frontier); // 版4までの開拓データは 1/78 に (Issue #80)
        }

        [Fact]
        public void DetailTextShowsNowAndAfter()
        {
            var s = Escaped(1e9);
            var n = LineFrontier.Find(LineFrontier.Credits);
            Assert.Equal("35 Cr", LineFrontier.EffectNow(s, n));
            Assert.Equal("85 Cr", LineFrontier.EffectAfter(s, n));
            var cap = LineFrontier.Find(LineFrontier.AwayCap);
            Assert.Equal("11時間", LineFrontier.EffectNow(s, cap));
            Assert.Equal("13時間", LineFrontier.EffectAfter(s, cap));
            Assert.Equal((0, 5), LineFrontier.GroupLevels(s, LineFrontierGroup.Away));
        }
    }
}

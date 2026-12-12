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
            foreach (var n in LineFrontier.Nodes) if (!n.Planned) cheapest.Add(LineFrontier.NextCost(LineState.NewGame(), n));
            cheapest.Sort();
            Assert.Equal(1, cheapest[0]);
            var s = LineState.NewGame(0);
            s.Earned = s.Layout.ShipRequirement;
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
            var n = LineFrontier.Find(LineFrontier.Sale);
            Assert.True(LineFrontier.TryBuy(s, n.Id));
            Assert.Equal(10000 - 2, s.Frontier);
            Assert.Equal(1, LineFrontier.Level(s, n.Id));
            Assert.True(LineFrontier.TryBuy(s, n.Id));
            Assert.True(LineFrontier.TryBuy(s, n.Id));
            Assert.False(LineFrontier.TryBuy(s, n.Id)); // 上げきった
            Assert.Equal(-1, LineFrontier.NextCost(s, n));
            Assert.Equal(10000 - 13, s.Frontier);
            Assert.Equal(LineFrontierLook.Bought, LineFrontier.LookOf(s, n));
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
            LineFrontier.TryBuy(s, LineFrontier.Sale); // 前提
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
                if (o != n && !o.Planned) Assert.True(LineFrontier.NextCost(LineState.NewGame(), o) < LineFrontier.NextCost(LineState.NewGame(), n));
        }

        [Fact]
        public void EffectsReachTheEconomy()
        {
            var s = Escaped(1e9);
            double price0 = LineShop.Price(s, "Mine");
            double speed0 = LineSim.Capacity(s, "Mine");
            double sale0 = LineSim.SalePrice(s);
            int slots0 = LineShop.SlotCap(s);
            foreach (var id in new[] { LineFrontier.Credits, LineFrontier.Discount, LineFrontier.Speed, LineFrontier.Sale, LineFrontier.Slot })
                Assert.True(LineFrontier.TryBuy(s, id));
            Assert.True(LineShop.Price(s, "Mine") <= price0);
            Assert.Equal(speed0 * 1.05, LineSim.Capacity(s, "Mine"), 6);
            Assert.Equal(sale0 * 1.05, LineSim.SalePrice(s), 6);
            Assert.Equal(slots0 + 1, LineShop.SlotCap(s));
            Assert.Equal(0.95, LineFrontier.PriceMultiplier(s), 6);
        }

        [Fact]
        public void MapNodesNeedTheOneBeforeThem()
        {
            // Issue #87: 開拓本部から伸びるマップ。前のノードを1段買うと次が買える
            var s = Escaped(1e9);
            var discount = LineFrontier.Find(LineFrontier.Discount);
            var hull = LineFrontier.Find(LineFrontier.Hull);
            Assert.Equal(LineFrontierLook.Waiting, LineFrontier.LookOf(s, discount));
            Assert.False(LineFrontier.TryBuy(s, discount.Id));
            Assert.False(LineFrontier.TryBuy(s, hull.Id));
            Assert.True(LineFrontier.TryBuy(s, LineFrontier.Credits));
            Assert.Equal(LineFrontierLook.CanBuy, LineFrontier.LookOf(s, discount));
            Assert.True(LineFrontier.TryBuy(s, discount.Id));
            Assert.True(LineFrontier.TryBuy(s, LineFrontier.Sale));
            Assert.True(LineFrontier.TryBuy(s, hull.Id));
            // 前の前を買っていないノードは「？」
            var poor = Escaped(0);
            Assert.Equal(LineFrontierLook.Poor, LineFrontier.LookOf(poor, LineFrontier.Find(LineFrontier.Credits)));
            Assert.Equal(LineFrontierLook.Waiting, LineFrontier.LookOf(poor, discount));
            Assert.Equal((6, 0), LineFrontier.Progress(poor)); // 着陸資金・高速化・値上げ + その先 (前提待ちは名前が見える)
        }

        [Fact]
        public void PlannedNodesAreShownButCannotBeBought()
        {
            var s = Escaped(1e9);
            foreach (var n in LineFrontier.Nodes)
            {
                if (!n.Planned) continue;
                Assert.Equal(LineFrontierLook.Planned, LineFrontier.LookOf(s, n));
                Assert.False(LineFrontier.TryBuy(s, n.Id));
            }
            Assert.Contains(LineFrontier.Nodes, n => n.Id == LineFrontier.OxygenTank && n.Planned);
            Assert.Equal(11, LineFrontier.Nodes.Count);
        }

        [Fact]
        public void AwayNodesAreGone_AndTheirDataComesBack()
        {
            // Issue #91: 留守中の進行と一緒に、留守のノードを無くした。買ってあった段の値段を返す
            Assert.Null(LineFrontier.Find(LineFrontier.AwayRate));
            Assert.Null(LineFrontier.Find(LineFrontier.AwayCap));
            Assert.Equal(3 + 6, LineFrontier.Refund(LineFrontier.AwayRate, 2));
            Assert.Equal(3 + 7, LineFrontier.Refund(LineFrontier.AwayCap, 99));
            Assert.Equal(0, LineFrontier.Refund("nope", 3));
            var d = new LineSaveData { version = 5, planet = 1, escapes = 1, frontier = 4 };
            d.frontierTree.Add(new LineTreeEntry { id = LineFrontier.AwayRate, level = 1 });
            d.frontierTree.Add(new LineTreeEntry { id = LineFrontier.AwayCap, level = 2 });
            d.frontierTree.Add(new LineTreeEntry { id = LineFrontier.Sale, level = 1 });
            var s = LineSave.FromData(d);
            Assert.Equal(4 + 3 + 10, s.Frontier);
            Assert.Equal(1, LineFrontier.Level(s, LineFrontier.Sale));
            Assert.Single(s.FrontierTree);
        }

        [Fact]
        public void SecondLapNeedsMoreAndHullOffsetsIt()
        {
            var p0 = LineState.NewGame(0);
            var p4 = LineState.NewGame(4); // 2周目のプロメテウス
            Assert.Equal(p0.Layout, p4.Layout);
            Assert.Equal(p0.Layout.ShipRequirement, p0.ShipNeed);
            Assert.Equal(p0.Layout.ShipRequirement * 8, p4.ShipNeed);   // 工場を持っていくので2周目は大きく
            Assert.Equal(p0.Layout.ShipRequirement * 15, LineState.NewGame(8).ShipNeed);
            double before = p4.ShipNeed;
            for (int i = 0; i < 10; i++) p4.FrontierTree[LineFrontier.Hull] = i + 1;
            Assert.True(p4.ShipNeed < before); // 船体設計で縮む
            p4.Earned = p4.ShipNeed;
            Assert.True(p4.ShipComplete);
        }

        [Fact]
        public void EscapeCarriesTheTreeAndLandingCreditsApply()
        {
            var s = Escaped(1e9);
            LineFrontier.TryBuy(s, LineFrontier.Credits);
            LineFrontier.TryBuy(s, LineFrontier.Credits);
            LineFrontier.TryBuy(s, LineFrontier.Sale);
            LineFrontier.TryBuy(s, LineFrontier.Hull);
            s.Earned = s.ShipNeed;
            double had = s.Credits;
            var n = LineEscape.Escape(s);
            Assert.Equal(2, LineFrontier.Level(n, LineFrontier.Credits));
            Assert.Equal(1, LineFrontier.Level(n, LineFrontier.Hull));
            Assert.Equal(had + 100, n.Credits); // クレジットは全部持っていき、着陸資金の分を足す
            Assert.Equal(2, n.Escapes);
            Assert.Contains($"{LineFrontier.ShipNeedAt(n.Layout.ShipRequirement, n.Planet, 1):N0} Cr", LineEscape.IntroBody(n.Planet, 1, 0));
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
            d.frontierTree.Add(new LineTreeEntry { id = LineFrontier.Sale, level = 99 });
            back = LineSave.FromData(d);
            Assert.False(back.FrontierTree.ContainsKey("unknown"));
            Assert.Equal(3, LineFrontier.Level(back, LineFrontier.Sale)); // 上限で切る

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
            var speed = LineFrontier.Find(LineFrontier.Speed);
            Assert.Equal("そのまま", LineFrontier.EffectNow(s, speed));
            Assert.Equal("+5%", LineFrontier.EffectAfter(s, speed));
            Assert.Equal((0, 6), LineFrontier.GroupLevels(s, LineFrontierGroup.Line));
        }
    }
}

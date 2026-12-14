using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核の開拓ツリー (Issue #77 / #87 / #121): 脱出・酸素切れ・実績でもらう開拓データで買う、惑星をまたいで残る強化。</summary>
    public class LineFrontierTests
    {
        private static LineState Escaped(double frontier, int planet = 1)
        {
            var s = LineState.NewGame(planet);
            s.Escapes = 1;
            s.Frontier = frontier;
            s.FrontierEarned = frontier;
            return s;
        }

        /// <summary>前提をたどって、そのノードまで全部1段ずつ買う。</summary>
        private static void BuyPath(LineState s, string id)
        {
            var chain = new List<string>();
            for (var n = LineFrontier.Find(id); n != null; n = LineFrontier.Find(n.Requires)) chain.Insert(0, n.Id);
            foreach (var c in chain)
                if (!LineFrontier.Find(c).Planned && LineFrontier.Level(s, c) == 0) Assert.True(LineFrontier.TryBuy(s, c), c);
        }

        [Fact]
        public void TheTreeHas94NodesIn8Groups()
        {
            Assert.Equal(94, LineFrontier.Nodes.Count); // Issue #197 で 127 → 87
            Assert.Equal(223, LineFrontier.Nodes.Sum(n => n.MaxLevel)); // (変更前 284)
            Assert.Equal(1768, LineFrontier.Nodes.Sum(n => n.Costs.Sum()));
            Assert.Equal(94, LineFrontier.Nodes.Select(n => n.Id).Distinct().Count());
            Assert.Equal(94, LineFrontier.Nodes.Select(n => (n.X, n.Y)).Distinct().Count()); // 位置は重ならない
            foreach (LineFrontierGroup g in Enum.GetValues(typeof(LineFrontierGroup)))
                Assert.Single(LineFrontier.Nodes, n => n.Group == g && n.Big); // 分類ごとに大ノードは1つ (Issue #197 でラインとレアも置き直した)
            foreach (var n in LineFrontier.Nodes)
            {
                Assert.True(n.Requires == null || LineFrontier.Find(n.Requires) != null, n.Id);
                Assert.Equal(n.MaxLevel, n.Costs.Length);
                if (n.Id != LineFrontier.Hull) Assert.Equal(LineFrontier.CostsFor(n.Big ? 7 : n.Distance, n.MaxLevel), n.Costs);
            }
            Assert.Equal(new double[] { 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, LineFrontier.Find(LineFrontier.Hull).Costs); // 船体設計はゆっくり上がる
            Assert.All(LineFrontier.Nodes.Where(n => n.Group == LineFrontierGroup.Event), n => Assert.False(n.Planned, n.Id)); // 特殊イベント方向は全部効く
        }

        [Fact]
        public void LockedUntilTheFirstEscapeOrOxygenOut()
        {
            var s = LineState.NewGame();
            s.Frontier = 1000; // 実績でデータがあっても、脱出・酸素切れの前は買えない
            s.FrontierEarned = 1000;
            Assert.False(LineFrontier.Unlocked(s));
            Assert.False(LineFrontier.CanBuy(s, LineFrontier.Credits));
            Assert.False(LineFrontier.AnyAffordable(s));
            Assert.True(LineFrontier.Unlocked(Escaped(0)));
            s.Retries = 1;
            Assert.True(LineFrontier.Unlocked(s));
        }

        [Fact]
        public void AnEscapeBuysOneOrTwoFirstNodes()
        {
            // Issue #121 のモック: 1惑星の脱出で ◈2 → はじめは 1〜2 個買える (距離1は ◈1)
            var s = LineState.NewGame(0);
            s.Earned = s.ShipNeed;
            Assert.Equal(2, LineEscape.EscapeTotal(s));
            var firsts = LineFrontier.Nodes.Where(n => n.Requires == null && !n.Planned).Select(n => n.Costs[0]).ToList();
            Assert.All(firsts, c => Assert.Equal(1, c));
            Assert.Equal(new double[] { 2, 2, 2, 3, 3, 3, 4, 4, 4, 5 }, Enumerable.Range(0, 10).Select(LineEscape.ClearPointsAt));
        }

        [Fact]
        public void BuyingSpendsDataAndRaisesTheLevel_UpToTheMax()
        {
            var s = Escaped(10000);
            var n = LineFrontier.Find(LineFrontier.Sale);
            for (int i = 0; i < n.MaxLevel; i++) Assert.True(LineFrontier.TryBuy(s, n.Id));
            Assert.False(LineFrontier.TryBuy(s, n.Id)); // 上げきった
            Assert.Equal(-1, LineFrontier.NextCost(s, n));
            Assert.Equal(10000 - (1 + 2 + 3 + 4 + 5), s.Frontier);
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
        public void MapNodesNeedTheOneBeforeThem_AndPlannedNodesLetYouThrough()
        {
            var s = Escaped(1e9);
            var hull = LineFrontier.Find(LineFrontier.Hull);
            Assert.Equal(LineFrontierLook.Waiting, LineFrontier.LookOf(s, hull));
            Assert.False(LineFrontier.TryBuy(s, hull.Id));
            Assert.True(LineFrontier.TryBuy(s, LineFrontier.Sale));
            Assert.Equal(LineFrontierLook.CanBuy, LineFrontier.LookOf(s, hull));
            // 前の前を買っていないノードは「？」
            var poor = Escaped(0);
            Assert.Equal(LineFrontierLook.Hidden, LineFrontier.LookOf(poor, LineFrontier.Find(LineFrontier.Discount)));
            // 「段飛ばしの勘」は職人の上限 I の先
            var skip = LineFrontier.Find(LineFrontier.Skip);
            Assert.Equal("mg_cap1", skip.Requires);
            Assert.Equal(LineFrontierLook.Hidden, LineFrontier.LookOf(s, skip));
            Assert.True(LineFrontier.TryBuy(s, LineFrontier.MergeTech));
            Assert.Equal(LineFrontierLook.Waiting, LineFrontier.LookOf(s, skip));
            Assert.True(LineFrontier.TryBuy(s, "mg_cap1"));
            Assert.True(LineFrontier.TryBuy(s, skip.Id));
            var skip2 = LineFrontier.Find(LineFrontier.Skip2);
            Assert.Equal("mg_cap1", skip2.Requires); // 追加予定のノードを無くした (Issue #197) ので、職人の上限 I につながる
            Assert.True(LineFrontier.TryBuy(s, skip2.Id));
        }

        [Fact]
        public void PlannedNodesCannotBeBought()
        {
            var s = Escaped(1e9);
            foreach (var n in LineFrontier.Nodes)
            {
                if (!n.Planned) continue;
                Assert.False(LineFrontier.TryBuy(s, n.Id));
                Assert.NotEqual(LineFrontierLook.CanBuy, LineFrontier.LookOf(s, n));
            }
            Assert.Equal(94, LineFrontier.Nodes.Count(n => !n.Planned)); // (変更前 107。Issue #197 で減らした)
        }

        [Fact]
        public void EveryWorkingNodeCanBeReachedAndMaxed()
        {
            var s = Escaped(1e9);
            foreach (var n in LineFrontier.Nodes.Where(n => !n.Planned)) BuyPath(s, n.Id);
            foreach (var n in LineFrontier.Nodes.Where(n => !n.Planned))
                while (LineFrontier.TryBuy(s, n.Id)) { }
            Assert.All(LineFrontier.Nodes.Where(n => !n.Planned), n => Assert.True(LineFrontier.Maxed(s, n), n.Id));
            Assert.All(LineFrontier.Nodes.Where(n => !n.Planned), n => Assert.NotEqual("—", LineFrontier.EffectNow(s, n)));
        }

        [Fact]
        public void LineNodesReachTheSpeedsSlotsAndBuffer()
        {
            var s = Escaped(1e9, 0);
            double mine0 = LineSim.Capacity(s, "Mine"), smelt0 = LineSim.Capacity(s, "Smelt");
            int slotMine0 = LineShop.SlotCap(s, "Mine"), slotSmelt0 = LineShop.SlotCap(s, "Smelt");
            double buf0 = LineTree.BufferCap(s);
            BuyPath(s, "ln_mine");
            BuyPath(s, "ln_slot_mine"); // ライン高速化 → 精錬の増速 → 置き場の拡張 → 採掘の増設
            Assert.Equal(1, LineFrontier.Level(s, LineFrontier.Buffer));
            Assert.Equal(mine0 * 1.03 * 1.05, LineSim.Capacity(s, "Mine"), 6); // ライン高速化 + 採掘の増速
            Assert.Equal(slotMine0 + 1, LineShop.SlotCap(s, "Mine"));
            Assert.Equal(slotSmelt0, LineShop.SlotCap(s, "Smelt"));
            Assert.Equal(buf0 * 1.1, LineTree.BufferCap(s), 6);
            Assert.True(LineSim.Capacity(s, "Smelt") > smelt0);
        }

        [Fact]
        public void BottleneckNodesSpeedUpOnlyTheSlowestStage()
        {
            var s = Escaped(1e9, 0);
            var before = s.Layout.Stages.ToDictionary(d => d.Id, d => LineSim.Capacity(s, d.Id));
            s.FrontierTree[LineFrontier.Bottleneck] = 3;
            int faster = s.Layout.Stages.Count(d => LineSim.Capacity(s, d.Id) > before[d.Id] + 1e-12);
            Assert.Equal(1, faster);
            Assert.Contains(s.Layout.Stages, d => Math.Abs(LineSim.Capacity(s, d.Id) - before[d.Id] * 1.12) < 1e-9);
        }

        [Fact]
        public void MergeTechBoostsTiersUpToFive_HighLvFromTen_AndPolishRares()
        {
            var s = Escaped(0, 0);
            double m = LineTree.MergeMultiplier(s);
            s.FrontierTree[LineFrontier.MergeTech] = 5;
            Assert.Equal(Math.Pow(3.0 / 2.5, 2), LineFrontier.UnitFactor(s, 3, m), 9);
            Assert.Equal(Math.Pow(3.0 / 2.5, 4), LineFrontier.UnitFactor(s, 9, m), 9); // Lv5 から上は伸びない
            s.FrontierTree.Clear();
            s.FrontierTree[LineFrontier.HighLv] = 2;
            Assert.Equal(1.0, LineFrontier.UnitFactor(s, 9, m));
            Assert.Equal(1.1, LineFrontier.UnitFactor(s, 10, m), 9);
            s.FrontierTree.Clear();
            s.FrontierTree[LineFrontier.Polish] = 3;
            Assert.Equal(1.0, LineFrontier.UnitFactor(s, 4, m));
            Assert.Equal(1.8 / 1.5, LineFrontier.UnitFactor(s, LineUnit.Make(4, 1), m), 9);
        }

        [Fact]
        public void ShipNodesReachSaleHullDiscountAndHeadStart()
        {
            var s = Escaped(0, 0);
            double sale0 = LineSim.SalePrice(s), need0 = s.ShipNeed, price0 = LineShop.PriceAt(s, "Smelt", 3);
            s.FrontierTree[LineFrontier.Sale] = 5;
            s.FrontierTree[LineFrontier.Bulk] = 2;
            Assert.Equal(sale0 * 1.15 * 1.1, LineSim.SalePrice(s), 6);
            s.FrontierTree[LineFrontier.Hull] = 10;
            Assert.Equal(Math.Round(need0 * 0.8), s.ShipNeed);
            s.FrontierTree[LineFrontier.Voyage] = 1;
            Assert.Equal(Math.Round(need0 * 0.8 * 0.9), s.ShipNeed);
            s.FrontierTree[LineFrontier.Discount] = 5;
            s.FrontierTree[LineFrontier.Discount2] = 3;
            Assert.True(LineShop.PriceAt(s, "Smelt", 3) < price0 * 0.77);
            s.FrontierTree[LineFrontier.HeadStart] = 3;
            LineFrontier.Arrive(s);
            Assert.Equal(0.06, s.Completion, 2);
        }

        [Fact]
        public void InterestPaysEveryThirtySecondsOfPlay()
        {
            var s = Escaped(0, 0);
            s.Units["Mine"].Clear(); // 何も作らない
            s.Credits = 1000;
            s.FrontierTree[LineFrontier.Interest] = 2;
            for (int i = 0; i < 29; i++) LineSim.Tick(s, 1.0);
            Assert.Equal(1000, s.Credits);
            LineSim.Tick(s, 1.0);
            Assert.Equal(1020, s.Credits);
            Assert.Equal(0, s.Earned); // 出荷ではないので船の完成度には入らない
        }

        [Fact]
        public void MergeRefundAndChainAndSkip()
        {
            var s = Escaped(0, 0);
            s.Units["Smelt"].Add(1);
            s.FrontierTree[LineFrontier.MergeRefund] = 3;
            s.FrontierTree[LineFrontier.Chain] = 2;
            double price = LineShop.Price(s, "Smelt"), credits = s.Credits, cap = LineSim.Capacity(s, "Smelt");
            Assert.Equal(2, LineShop.TryMerge(s, "Smelt"));
            Assert.Equal(credits + Math.Round(price * 0.09), s.Credits);
            double mult = LineTree.MergeMultiplier(s);
            Assert.Equal(cap / 2 * mult * 1.4, LineSim.Capacity(s, "Smelt"), 6); // 連鎖の勢い +40% (5秒)
            LineSim.Tick(s, 5.0);
            Assert.Equal(cap / 2 * mult, LineSim.Capacity(s, "Smelt"), 6);
            s.FrontierTree[LineFrontier.Skip] = 3;
            s.FrontierTree[LineFrontier.Skip2] = 2;
            s.FrontierTree[LineFrontier.Master] = 1;
            Assert.Equal(0.2, LineFrontier.SkipChance(s), 9);
        }

        [Fact]
        public void ShopNodesReachCardsRerollsSkillsAndTheFreeCard()
        {
            var s = Escaped(0, 0);
            s.Credits = 1e6;
            LineStore.Open(s);
            int cards0 = s.Offers.Count;
            LineStore.Close(s);
            s.FrontierTree[LineFrontier.ShopStock] = 1;
            s.FrontierTree[LineFrontier.ShopEye] = 1;
            s.FrontierTree[LineFrontier.FreeReroll] = 1;
            s.FrontierTree[LineFrontier.Reroll] = 3;
            s.FrontierTree[LineFrontier.Patron] = 1;
            LineStore.Open(s);
            Assert.Equal(cards0 + 2, s.Offers.Count); // 品物のカードは最初のショップにも出るので cards0 に入っている (Issue #187)
            Assert.Equal(0, LineStore.RerollCost(s)); // 1回目は無料
            Assert.True(LineStore.TryReroll(s));
            Assert.Equal(Math.Round(LineStore.RerollBase * 0.4), LineStore.RerollCost(s)); // −60%
            // ショップの常連: 最初の1枚は無料、2枚目からはふつう
            Assert.All(s.Offers, o => Assert.Equal(0, LineStore.PriceFor(s, o)));
            double before = s.Credits;
            Assert.True(LineStore.TryBuy(s, 0));
            Assert.Equal(before, s.Credits);
            Assert.Contains(s.Offers, o => !o.Sold && LineStore.PriceFor(s, o) > 0);
        }

        [Fact]
        public void EarlyFirstShopOpensSooner()
        {
            var s = Escaped(0, 0);
            s.FrontierTree[LineFrontier.EarlyShop] = 2;
            Assert.Equal(30, LineStore.SecondsLeft(s), 6);
            s.OxygenLeft = LineOxygen.Full - 31;
            Assert.True(LineStore.Advance(s));
            Assert.Equal(1, s.ShopVisits);
            LineStore.Close(s);
            Assert.False(LineStore.Advance(s));
            Assert.Equal(29, LineStore.SecondsLeft(s), 6); // 2回目はいつもどおり 2分の区切り
        }

        [Fact]
        public void ItemNodesReachTimeAndUfoPrices()
        {
            var s = Escaped(0, 0);
            double p0 = LineItems.PriceOf(s, LineItems.Oxygen);
            s.FrontierTree[LineFrontier.ItemPrice] = 3;
            s.FrontierTree[LineFrontier.FirstItem] = 1;
            Assert.True(LineItems.PriceOf(s, LineItems.Oxygen) < p0 * 0.75);
            s.UfoSold.Add(LineItems.LineBoost);
            Assert.True(LineItems.PriceOf(s, LineItems.Oxygen) > p0 * 0.8); // 2つ目からは2割引きなし
            s.FrontierTree[LineFrontier.ItemTime] = 3;
            LineItems.Add(s, LineItems.SaleBoost);
            Assert.True(LineItems.TryUse(s, LineItems.SaleBoost));
            Assert.Equal(LineItems.BoostSeconds * 1.3, LineItems.BoostLeft(s, LineItems.SaleBoost), 6);
        }

        [Fact]
        public void GuardNodesReachFaultsWeatherAndRepair()
        {
            var a = Escaped(0, 2);
            var b = Escaped(0, 2);
            b.FrontierTree[LineFrontier.FaultRate] = 2;
            b.FrontierTree[LineFrontier.WeatherRate] = 2;
            b.FrontierTree[LineFrontier.Repair] = 2;
            LineEvents.Plan(a);
            LineEvents.Plan(b);
            Assert.True(b.FaultNextAt < a.FaultNextAt); // 最初の障害が遅い (酸素の残りが少ないとき)
            Assert.True(LineEvents.Schedule(b)[0].End < LineEvents.Schedule(a)[0].End); // 最初の晴れが長い
            LineEvents.StartFault(b, "Mine", LineFaultKind.Jam);
            Assert.Equal(10, b.FaultLeft);
        }

        [Fact]
        public void IronWallBlocksTheFirstBadEventOnce()
        {
            for (int planet = 1; planet < 8; planet++)
            {
                var a = Escaped(0, planet);
                var b = Escaped(0, planet);
                b.FrontierTree[LineFrontier.IronWall] = 1;
                LineEvents.Plan(a);
                LineEvents.Plan(b);
                var wa = LineEvents.Schedule(a);
                var wb = LineEvents.Schedule(b);
                bool weatherFirst = wa[1].Start >= LineEvents.FirstFaultLeft(a);
                if (weatherFirst)
                {
                    Assert.Equal(LineWeather.Clear, wb[1].Weather);
                    Assert.Equal(a.FaultNextAt, b.FaultNextAt);
                }
                else
                {
                    Assert.Equal(wa[1].Weather, wb[1].Weather);
                    Assert.True(b.FaultNextAt < a.FaultNextAt);
                }
                Assert.Equal(wa[3].Weather, wb[3].Weather); // 2回目からはふつう
            }
        }

        [Fact]
        public void RareNodesRaiseTheOdds()
        {
            var s = Escaped(0, 0);
            var w0 = LineStore.RareWeightsFor(s);
            Assert.Equal(LineStore.RareWeights, w0);
            s.FrontierTree[LineFrontier.RareFinder] = 3;
            s.FrontierTree[LineFrontier.Epic] = 2;
            s.FrontierTree[LineFrontier.Legend] = 2;
            var w = LineStore.RareWeightsFor(s);
            Assert.Equal(0.06 * 1.3, w[0].Weight, 9);
            Assert.Equal(0.02 * 1.3 * 1.1, w[1].Weight, 9);
            Assert.Equal(0.005 * 1.3 * 1.1 + 0.02, w[2].Weight, 9);
        }

        [Fact]
        public void LandingNodesPlaceUnitsAndBoost()
        {
            var s = Escaped(1e9, 0);
            s.FrontierTree["la_vet_mine"] = 1;
            s.FrontierTree["la_master_smelt"] = 1;
            s.FrontierTree[LineFrontier.Rush] = 1;
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Contains(LineUnit.Make(2, 0), n.Units["Mine"]);
            Assert.Contains(LineUnit.Make(3, 0), n.Units["Smelt"]);
            Assert.Equal(LineFrontier.RushSeconds, LineItems.BoostLeft(n, LineItems.LineBoost));
            // 酸素切れのやり直しでは、着いたときの形に戻る (設備は増えない)。勢いはまた点く
            n.OxygenLeft = 0;
            int mine = n.Units["Mine"].Count;
            var r = LineOxygen.Retry(n);
            Assert.Equal(mine, r.Units["Mine"].Count);
            Assert.Equal(LineFrontier.RushSeconds, LineItems.BoostLeft(r, LineItems.LineBoost));
        }

        [Fact]
        public void EscapeRecordsAddData()
        {
            var s = Escaped(0, 6);
            s.Earned = s.ShipNeed;
            Assert.Equal(4, LineEscape.EscapeTotal(s));
            s.FrontierTree[LineFrontier.Record] = 1;
            s.FrontierTree[LineFrontier.Voyage] = 1;
            s.Earned = s.ShipNeed;
            Assert.Equal(6, LineEscape.EscapeTotal(s));
            Assert.Equal(3, LineOxygen.Breakdown(s, true).Count);
        }

        [Fact]
        public void NodesRemovedIn197_RefundWhatWasPaid_AndNoNodeKeepsAMissingRequirement()
        {
            Assert.Null(LineFrontier.Find("sp_headstart2"));
            Assert.Equal(8 + 12 + 16, LineFrontier.Refund("sp_headstart2", 3));
            Assert.Equal(8, LineFrontier.Refund("gd_hole", 1));
            var d = new LineSaveData { version = 9, planet = 1, escapes = 1, frontier = 4 };
            d.frontierTree.Add(new LineTreeEntry { id = "sp_headstart2", level = 2 });
            d.frontierTree.Add(new LineTreeEntry { id = "sp_sale", level = 1 });
            var s = LineSave.FromData(d);
            Assert.False(s.FrontierTree.ContainsKey("sp_headstart2"));
            Assert.Equal(1, LineFrontier.Level(s, "sp_sale"));
            Assert.Equal(4 + 8 + 12, s.Frontier);
            // 前提に無くしたノードが残っていない (どのノードも本部から買い進められる)
            Assert.All(LineFrontier.Nodes, n => Assert.True(n.Requires == null || LineFrontier.Find(n.Requires) != null, n.Id));
        }

        [Fact]
        public void OldNodesAreGone_AndTheirDataComesBack()
        {
            Assert.Null(LineFrontier.Find("fr_speed"));
            Assert.Equal(3 + 6, LineFrontier.Refund("fr_away_rate", 2));
            Assert.Equal(3 + 7, LineFrontier.Refund("fr_away_cap", 99));
            Assert.Equal(5 + 8 + 11, LineFrontier.Refund("fr_hull", 3));
            Assert.Equal(0, LineFrontier.Refund("nope", 3));
            var d = new LineSaveData { version = 8, planet = 1, escapes = 1, frontier = 4 };
            d.frontierTree.Add(new LineTreeEntry { id = "fr_credits", level = 3 });
            d.frontierTree.Add(new LineTreeEntry { id = "fr_slot", level = 1 });
            d.frontierTree.Add(new LineTreeEntry { id = LineFrontier.Sale, level = 2 });
            var s = LineSave.FromData(d);
            Assert.Equal(4 + 10 + 40, s.Frontier);
            Assert.Equal(2, LineFrontier.Level(s, LineFrontier.Sale));
            Assert.Single(s.FrontierTree);
        }

        [Fact]
        public void SecondLapNeedsMoreAndHullOffsetsIt()
        {
            var p0 = LineState.NewGame(0);
            var p4 = LineState.NewGame(5); // 2周目のプロメテウス (1周 = 5惑星)
            Assert.Equal(p0.Layout, p4.Layout);
            Assert.Equal(p0.Layout.ShipRequirement, p0.ShipNeed);
            Assert.Equal(LineLayouts.Elysion.ShipRequirement, LineState.NewGame(4).ShipNeed); // エリュシオンはまだ1周目
            Assert.Equal(p0.Layout.ShipRequirementLap2, p4.ShipNeed);   // 工場を持っていくので2周目は工場ごとの2周目の表 (Issue #179)
            Assert.True(p4.ShipNeed > LineLayouts.Elysion.ShipRequirement); // 2周目の最初は1周目の最後より重い
            Assert.Equal(p0.Layout.ShipRequirementLap2 * LineFrontier.LapGrowth, LineState.NewGame(10).ShipNeed); // 3周目は1周ごとに LapGrowth 倍
            double before = p4.ShipNeed;
            p4.FrontierTree[LineFrontier.Hull] = 10;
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
            Assert.Contains($"{LineFrontier.ShipNeedAt(n.Layout, n.Planet, 0.98):N0} Cr", LineEscape.IntroBody(n.Planet, 0.98, 0));
        }

        [Fact]
        public void SaveRoundTripsTheTree()
        {
            var s = Escaped(1e9);
            LineFrontier.TryBuy(s, LineFrontier.Speed);
            LineFrontier.TryBuy(s, LineFrontier.Speed);
            var d = LineSave.ToData(s);
            Assert.Equal(LineSave.CurrentVersion, d.version);
            var back = LineSave.FromData(d);
            Assert.Equal(2, LineFrontier.Level(back, LineFrontier.Speed));

            d.frontierTree.Add(new LineTreeEntry { id = "unknown", level = 3 });
            d.frontierTree.Add(new LineTreeEntry { id = LineFrontier.Sale, level = 99 });
            back = LineSave.FromData(d);
            Assert.False(back.FrontierTree.ContainsKey("unknown"));
            Assert.Equal(5, LineFrontier.Level(back, LineFrontier.Sale)); // 上限で切る

            var old = LineSave.FromData(new LineSaveData { version = 3, planet = 1, escapes = 1, frontier = 300, frontierTree = null });
            Assert.Empty(old.FrontierTree);
            Assert.Equal(4, old.Frontier); // 版4までの開拓データは 1/78 に (Issue #80)
        }

        [Fact]
        public void DetailTextShowsNowAndAfter()
        {
            var s = Escaped(1e9);
            var n = LineFrontier.Find(LineFrontier.Credits);
            Assert.Equal("そのまま", LineFrontier.EffectNow(s, n));
            Assert.Equal("+50 Cr", LineFrontier.EffectAfter(s, n));
            var speed = LineFrontier.Find(LineFrontier.Speed);
            Assert.Equal("+3%", LineFrontier.EffectAfter(s, speed));
            Assert.Equal("−2%", LineFrontier.EffectAfter(s, LineFrontier.Find(LineFrontier.Hull)));
            Assert.Equal((0, 39), LineFrontier.GroupLevels(s, LineFrontierGroup.Line));
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>スキルショップ (Issue #84)・レア設備と図鑑 (Issue #88)・交易UFOと消費アイテム (Issue #81)。</summary>
    public class LineShopEventsTests
    {
        // ---- レア設備 (Issue #88) ----

        [Fact]
        public void UnitValueKeepsTierAndRarity_PlainUnitsAreUnchanged()
        {
            Assert.Equal(3, LineUnit.Make(3, 0));
            int u = LineUnit.Make(2, 3);
            Assert.Equal(2, LineUnit.Tier(u));
            Assert.Equal(3, LineUnit.Rarity(u));
            Assert.Equal(1.5, LineUnit.RareMultiplier(1));
            Assert.Equal(2.0, LineUnit.RareMultiplier(2));
            Assert.Equal(3.0, LineUnit.RareMultiplier(3));
            Assert.Equal("◆◆", LineUnit.Diamonds(2));
            Assert.Equal(LineDefs.MergeMultiplier * 3.0, LineUnit.SpeedMultiplier(u, LineDefs.MergeMultiplier), 9);
        }

        [Fact]
        public void RareUnitIsFaster()
        {
            var s = LineState.NewGame();
            double before = LineSim.Capacity(s, "Smelt");
            s.Units["Smelt"][0] = LineUnit.Make(1, 1);
            Assert.Equal(before * 1.5, LineSim.Capacity(s, "Smelt"), 9);
            Assert.Equal(LineScreen.UnitPerMin(s, "Smelt", 1) * 1.5, LineScreen.UnitPerMin(s, "Smelt", s.Units["Smelt"][0]), 9);
        }

        [Fact]
        public void RareMergesWithPlain_AndTheRarityStays()
        {
            var s = LineState.NewGame();
            s.Units["Smelt"] = new List<int> { 1, LineUnit.Make(1, 2), 1 };
            Assert.True(LineShop.CanMerge(s, "Smelt", 1));
            Assert.Equal(2, LineShop.TryMerge(s, "Smelt", 1));
            // 一番レアな1台と一番ふつうの1台を合わせる: エピック Lv2 と ふつう Lv1 が残る
            Assert.Equal(new List<int> { LineUnit.Make(2, 2), 1 }, s.Units["Smelt"]);
            Assert.Equal(new List<int> { 2, 1 }, LineShop.Tiers(s, "Smelt"));
            Assert.Equal(2, s.BestTier);
        }

        [Fact]
        public void RareCardIsPricedBySpeed_AndFillsTheCodex()
        {
            var s = LineState.NewGame();
            double plain = LineStore.PriceOf(s, "Smelt", 1);
            Assert.Equal(System.Math.Round(plain * 2), LineStore.PriceOf(s, "Smelt", 1, 2));
            s.Offers.Add(new LineOffer { Stage = "Smelt", Tier = 1, Rarity = 2, Price = LineStore.PriceOf(s, "Smelt", 1, 2) });
            s.Credits = 1e6;
            Assert.True(LineCodex.IsNew(s, "Smelt", 2));
            Assert.True(LineStore.TryBuy(s, 0));
            LineBoardOps.AutoPlaceHand(s);
            Assert.Contains(LineUnit.Make(1, 2), s.Units["Smelt"]);
            Assert.True(LineCodex.Has(s, FacilityKind.Smelter, 2));
            Assert.False(LineCodex.IsNew(s, "Smelt", 2));
            Assert.Equal(1, LineCodex.Count(s));
            Assert.Equal(12, LineCodex.Total); // 4種類×3 (変更前 15。#286)
            Assert.Equal(1, s.Bought["Smelt"]); // レアでも Lv1 は1台分
        }

        [Fact]
        public void RareCardsShowUpRarelyAndRarerIsRarer()
        {
            Assert.Equal(0, LineStore.RarityFor(0.5));
            Assert.Equal(1, LineStore.RarityFor(0.0));
            Assert.Equal(2, LineStore.RarityFor(0.07));
            Assert.Equal(3, LineStore.RarityFor(0.081));
            var count = new int[4];
            for (int planet = 0; planet < 4; planet++)
            {
                var s = LineState.NewGame(planet);
                for (int v = 0; v < 400; v++) { LineStore.Open(s); foreach (var o in s.Offers) if (!o.IsSkill) count[o.Rarity]++; LineStore.Close(s); }
            }
            Assert.True(count[0] > count[1] && count[1] > count[2] && count[2] > count[3] && count[3] > 0, string.Join(" ", count));
        }

        [Fact]
        public void CodexSurvivesEscapeAndGameOver_AndRareUnitsAreCarried()
        {
            var s = LineState.NewGame();
            s.Units["Mine"][0] = LineUnit.Make(1, 3);
            LineCodex.Register(s, "Mine", 3);
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.True(LineCodex.Has(n, FacilityKind.Miner, 3));
            Assert.Contains(LineUnit.Make(1, 3), n.Units["Mine"]);
            n.OxygenLeft = 0;
            var r = LineRun.Abandon(LineOxygen.GameOver(n), 1); // ゲームオーバー: 工場は消えるが図鑑は残る
            Assert.True(LineCodex.Has(r, FacilityKind.Miner, 3));
        }

        // ---- スキルショップ (Issue #84) ----

        [Fact]
        public void FirstShopIsUnitsOnly_LaterShopsHaveTwoSkillCards()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            Assert.Equal(LineStore.Cards + LineStore.ItemCards, s.Offers.Count); // 最初のショップにも品物のカード (Issue #187)
            Assert.DoesNotContain(s.Offers, o => o.IsSkill);
            LineStore.Close(s);
            LineStore.Open(s);
            Assert.Equal(LineStore.Cards + LineStore.ItemCards, s.Offers.Count); // 2回目から品物のカードが別枠で付く (Issue #187)
            var skills = s.Offers.Where(o => o.IsSkill).ToList();
            Assert.Equal(LineStore.SkillCards, skills.Count);
            Assert.Equal(skills.Count, skills.Select(o => o.Node).Distinct().Count());
            foreach (var o in skills)
            {
                var n = LineTree.Find(s.Layout, o.Node);
                Assert.Equal(LineTreeNodeState.Available, LineTree.StateOf(s, n));
                Assert.Equal(LineTree.NextCost(s, n), o.Price);
            }
            Assert.Equal(LineStore.Cards - LineStore.SkillCards, s.Offers.Count(o => o.IsUnit));
        }

        // ---- 品物のカード (Issue #187) ----

        [Fact]
        public void ItemCardComesFromTheFirstShop_AndIsReDealtByReroll()
        {
            var s = LineState.NewGame();
            LineStore.Open(s);
            Assert.Single(s.Offers, o => o.IsItem); // 最初のショップにも出る
            LineStore.Close(s);
            var seen = new HashSet<string>();
            for (int k = 0; k < 60; k++)
            {
                LineStore.Open(s);
                var items = s.Offers.Where(o => o.IsItem).ToList();
                Assert.Single(items);
                Assert.Same(items[0], s.Offers[s.Offers.Count - 1]); // いちばん後ろ
                Assert.True(LineStore.IsShopItem(items[0].Item));
                Assert.Equal(LineStore.ItemPrice(s, items[0].Item), items[0].Price);
                seen.Add(items[0].Item);
                LineStore.Close(s);
            }
            // 消費アイテムも効果アイテムも出る
            Assert.Contains(seen, id => LineStore.IsEffectItem(id));
            Assert.Contains(seen, id => !LineStore.IsEffectItem(id));

            s.Credits = 1e6;
            LineStore.Open(s);
            Assert.True(LineStore.TryReroll(s));
            Assert.Single(s.Offers, o => o.IsItem); // 入れ替えても1枚
            int idx = s.Offers.FindIndex(o => o.IsItem);
            Assert.True(LineStore.TryBuy(s, idx));
            Assert.True(LineStore.TryReroll(s));
            var after = s.Offers.Where(o => o.IsItem).ToList();
            Assert.Single(after); // 買った品物は残り、新しく足さない
            Assert.True(after[0].Sold);
        }

        [Fact]
        public void ItemCardIsPricierThanTheUfoAndConvoy()
        {
            var s = LineState.NewGame();
            foreach (var d in LineItems.All)
                Assert.True(LineStore.ItemPrice(s, d.Id) > LineItems.PriceOf(s, d.Id));
            foreach (var g in LineSpecial.ConvoyGoods)
                Assert.True(LineStore.ItemPrice(s, g.Id) > LineSpecial.PriceOf(s, g) - 1e-9);
        }

        [Fact]
        public void BuyingItemCards_ConsumableGoesToTheSlot_EffectWorksAtOnce()
        {
            var s = LineState.NewGame();
            s.Credits = 1e6;
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = LineItems.Oxygen, Price = LineStore.ItemPrice(s, LineItems.Oxygen) });
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = "cv_boost", Price = LineStore.ItemPrice(s, "cv_boost") });
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = "cv_boost", Price = LineStore.ItemPrice(s, "cv_boost") });
            Assert.True(LineStore.TryBuy(s, 0));
            Assert.Equal(1, LineItems.Count(s, LineItems.Oxygen));
            Assert.True(LineStore.TryBuy(s, 1));
            Assert.True(LineStore.TryBuy(s, 2));
            Assert.Equal(2 * LineSpecial.ConvoySeconds("cv_boost"), s.Boosts["cv_boost"], 6); // 重ねると時間がのびる
            Assert.False(LineStore.TryBuy(s, 2)); // 買ったカードはもう買えない
        }

        [Fact]
        public void ItemCardSurvivesSaveAndLoad()
        {
            var s = LineState.NewGame();
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = "cv_sale", Price = 123, Sold = true });
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = "no_such_item", Price = 5 });
            var back = LineSave.FromData(LineSave.ToData(s));
            var o = Assert.Single(back.Offers);
            Assert.True(o.IsItem);
            Assert.Equal("cv_sale", o.Item);
            Assert.Equal(123, o.Price);
            Assert.True(o.Sold);
        }

        [Fact]
        public void BuyingASkillCardRaisesTheNode()
        {
            var s = LineState.NewGame();
            var n = LineTree.Find(s.Layout, LineTree.SaleNode);
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Skill, Node = n.Id, Price = LineTree.NextCost(s, n) });
            s.Credits = 400;
            Assert.Equal(LineOfferState.Poor, LineStore.StateOf(s, s.Offers[0]));
            s.Credits = 10000;
            Assert.True(LineStore.TryBuy(s, 0));
            Assert.Equal(1, LineTree.Level(s, n.Id));
            Assert.Equal(10000 - 500, s.Credits);
            Assert.Equal(LineOfferState.Sold, LineStore.StateOf(s, s.Offers[0]));
        }

        [Fact]
        public void SkillCardWithMissingPrerequisiteIsLocked()
        {
            var s = LineState.NewGame();
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Skill, Node = LineTree.MergeTechNode, Price = 3000 });
            s.Credits = 1e6;
            Assert.Equal(LineOfferState.Locked, LineStore.StateOf(s, s.Offers[0]));
            Assert.False(LineStore.TryBuy(s, 0));
        }

        [Fact]
        public void NoSkillCardsWhenEverySkillIsMaxed()
        {
            var s = LineState.NewGame();
            foreach (var n in LineTree.Nodes(s)) s.Tree[n.Id] = n.MaxLevel;
            LineStore.Open(s);
            LineStore.Close(s);
            LineStore.Open(s);
            Assert.Equal(LineStore.Cards, s.Offers.Count(o => !o.IsItem));
            Assert.DoesNotContain(s.Offers, o => o.IsSkill);
        }

        // ---- 交易UFO と消費アイテム (Issue #81) ----

        [Fact]
        public void UfoPlanIsDeterministic_AndInsideTheWindow()
        {
            int visits = 0;
            for (int planet = 0; planet < 40; planet++)
            {
                var a = LineState.NewGame(planet);
                var b = LineState.NewGame(planet);
                Assert.Equal(a.UfoAt, b.UfoAt);
                if (a.UfoAt < 0) continue;
                visits++;
                Assert.InRange(a.UfoAt, LineUfo.EarliestLeft - 5, LineUfo.LatestLeft + 5);
                double r = a.UfoAt % LineStore.RoundSeconds;
                Assert.True(r >= LineUfo.ShopMargin && r <= LineStore.RoundSeconds - 5, $"{a.UfoAt}"); // ショップの直前には来ない (Issue #168)
            }
            Assert.InRange(visits, 10, 35);
        }

        [Fact]
        public void UfoArrivesStaysAndLeaves()
        {
            var s = LineState.NewGame();
            s.UfoAt = 300;
            s.UfoState = LineUfoState.Waiting;
            s.OxygenLeft = 301;
            Assert.False(LineUfo.Advance(s));
            s.OxygenLeft = 300;
            Assert.True(LineUfo.Advance(s));
            Assert.True(LineUfo.IsHere(s));
            Assert.Equal(LineUfo.StaySeconds, LineUfo.SecondsLeft(s), 6);
            Assert.False(LineUfo.Advance(s)); // 1回だけ来る
            s.OxygenLeft = 300 - LineUfo.StaySeconds;
            LineUfo.Advance(s);
            Assert.Equal(LineUfoState.Gone, s.UfoState);
        }

        [Fact]
        public void UfoWaitsUntilAfterTheShopWhenTheShopIsAboutToOpen()
        {
            // Issue #168: 酸素が増えて区切りがずれ、ショップの直前に来ることになったら、ショップのあとまで待つ
            var s = LineState.NewGame();
            s.ShopVisits = 3;
            s.UfoAt = 250;
            s.UfoState = LineUfoState.Waiting;
            s.OxygenLeft = 250; // 次のショップ (240) まで 10 秒
            Assert.False(LineUfo.Advance(s));
            Assert.Equal(LineUfoState.Waiting, s.UfoState);
            Assert.Equal(235, s.UfoAt, 6);                 // ショップのあと 5 秒
            s.OxygenLeft = 235;
            Assert.True(LineUfo.Advance(s));
            Assert.True(LineUfo.IsHere(s));
        }

        [Fact]
        public void TradeOnce_BuyItems_AndTheUfoLeaves()
        {
            var s = LineState.NewGame();
            LineUfo.ArriveNow(s);
            Assert.False(LineUfo.TryBuy(s, LineItems.Oxygen)); // 交易を始める前は買えない
            Assert.True(LineUfo.Open(s));
            s.Credits = 1e6;
            double price = LineItems.PriceOf(s, LineItems.Oxygen);
            Assert.Equal(400, price); // 船の目標 4,000 Cr × 10%
            Assert.True(LineUfo.TryBuy(s, LineItems.Oxygen));
            Assert.False(LineUfo.TryBuy(s, LineItems.Oxygen)); // どの品も1つずつ
            Assert.Equal(1, LineItems.Count(s, LineItems.Oxygen));
            Assert.Equal(1e6 - price, s.Credits);
            LineUfo.Close(s);
            Assert.Equal(LineUfoState.Gone, s.UfoState);
            Assert.False(LineUfo.Open(s)); // 交易は1回だけ
        }

        [Fact]
        public void TradingPausesTheOxygenLikeTheShop()
        {
            var s = LineState.NewGame();
            LineUfo.ArriveNow(s);
            LineUfo.Open(s);
            double left = s.OxygenLeft;
            LineOxygen.Tick(s, 10, LineUfo.IsTrading(s));
            Assert.Equal(left, s.OxygenLeft);
        }

        [Fact]
        public void ItemsDoWhatTheySay()
        {
            var s = LineState.NewGame();
            foreach (var d in LineItems.All) LineItems.Add(s, d.Id);
            double cap = LineSim.Capacity(s, "Mine");
            double price = LineSim.SalePrice(s);
            Assert.True(LineItems.TryUse(s, LineItems.LineBoost));
            Assert.Equal(cap * 2, LineSim.Capacity(s, "Mine"), 9);
            Assert.True(LineItems.TryUse(s, LineItems.SaleBoost));
            Assert.Equal(price * 2, LineSim.SalePrice(s), 9);
            LineSim.Tick(s, LineItems.BoostSeconds);
            Assert.Equal(cap, LineSim.Capacity(s, "Mine"), 9); // 60秒で切れる
            Assert.Equal(0, LineItems.BoostLeft(s, LineItems.SaleBoost));

            Assert.False(LineItems.CanUse(s, LineItems.Oxygen)); // 満タンなら使えない
            s.OxygenLeft = 100;
            Assert.True(LineItems.TryUse(s, LineItems.Oxygen));
            Assert.Equal(160, s.OxygenLeft);

            string bn = LineAnalysis.Bottleneck(s);
            Assert.True(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.Contains(2, s.Units[bn]);
            Assert.Equal(0, LineItems.TotalCount(s));
            Assert.False(LineItems.TryUse(s, LineItems.BottleneckUp)); // もう持っていない
        }

        [Fact]
        public void ItemsAreCarriedToTheNextPlanet_BoostsAreNot()
        {
            var s = LineState.NewGame();
            LineItems.Add(s, LineItems.Oxygen, 2);
            LineItems.Add(s, LineItems.LineBoost);
            LineItems.TryUse(s, LineItems.LineBoost);
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Equal(2, LineItems.Count(n, LineItems.Oxygen));
            Assert.Equal(0, LineItems.BoostLeft(n, LineItems.LineBoost));
            Assert.Equal(2, n.Landing.Items[LineItems.Oxygen]);
        }

        // ---- セーブ (版8) ----

        [Fact]
        public void SaveVersion8_RoundTripsEverything()
        {
            var s = LineState.NewGame(1);
            s.Units["Cool"] = new List<int> { LineUnit.Make(2, 1), 1 };
            LineCodex.Register(s, "Process", 1);
            LineItems.Add(s, LineItems.BottleneckUp, 3);
            LineItems.Add(s, LineItems.SaleBoost);
            LineItems.TryUse(s, LineItems.SaleBoost);
            LineUfo.ArriveNow(s);
            LineUfo.Open(s);
            s.Credits = 1e6;
            LineUfo.TryBuy(s, LineItems.Oxygen);
            LineStore.Open(s); LineStore.Close(s); LineStore.Open(s);
            s.Earned = 10; s.Landing = LineCarry.From(s);

            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(10, LineSave.CurrentVersion);
            Assert.Equal(s.Units["Process"], back.Units["Process"]);
            Assert.Equal(s.Codex, back.Codex);
            Assert.Equal(3, LineItems.Count(back, LineItems.BottleneckUp));
            Assert.Equal(1, LineItems.Count(back, LineItems.Oxygen));
            Assert.Equal(LineItems.BoostLeft(s, LineItems.SaleBoost), LineItems.BoostLeft(back, LineItems.SaleBoost));
            Assert.Equal(s.UfoAt, back.UfoAt);
            Assert.Equal(LineUfoState.Here, back.UfoState);
            Assert.True(back.UfoTrading);
            Assert.Contains(LineItems.Oxygen, back.UfoSold);
            Assert.Equal(s.Offers.Select(o => $"{o.Kind}{o.Stage}{o.Node}{o.Tier}{o.Rarity}{o.Price}"),
                         back.Offers.Select(o => $"{o.Kind}{o.Stage}{o.Node}{o.Tier}{o.Rarity}{o.Price}"));
            Assert.Equal(s.Landing.Items, back.Landing.Items);
        }

        [Fact]
        public void OlderSavesGetAUfoPlan_PastArrivalMeansItAlreadyLeft()
        {
            var early = LineSave.FromData(new LineSaveData { version = 7, oxygenLeft = 590 });
            Assert.Equal(LineState.NewGame(0).UfoAt, early.UfoAt);
            Assert.Equal(LineUfoState.Waiting, early.UfoState);
            var late = LineSave.FromData(new LineSaveData { version = 7, oxygenLeft = 30 });
            if (late.UfoAt > 0) Assert.Equal(LineUfoState.Gone, late.UfoState);
        }
    }
}

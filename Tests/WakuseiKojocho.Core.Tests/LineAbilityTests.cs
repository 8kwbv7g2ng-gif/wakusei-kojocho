using System;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>キャラクターの 20 個の能力 (Issue #350)。数字は全部仮 (#295 で見直す) なので、定数 (LineAbilities.*) から期待値を出す。</summary>
    public class LineAbilityTests
    {
        private static string IdOf(int n) => "c" + n.ToString("00");

        /// <summary>能力 n を持つキャラクターを選んだ惑星 planet の状態。</summary>
        private static LineState With(int n, int planet = 1)
        {
            var s = LineState.NewGame(planet);
            Assert.True(LineAbilities.Select(s, IdOf(n)));
            return s;
        }

        private static LineState Plain(int planet = 1) => LineState.NewGame(planet);

        // ================= 定義 =================

        [Fact]
        public void Characters_TwentyDefinitions_UniqueIds_InAbilityOrder()
        {
            Assert.Equal(20, LineCharacters.All.Count);
            Assert.Equal(20, LineCharacters.All.Select(d => d.Id).Distinct().Count());
            Assert.All(LineCharacters.All, d => { Assert.False(string.IsNullOrEmpty(d.Id)); Assert.NotEqual(LineAbility.None, d.Ability); Assert.False(string.IsNullOrEmpty(d.Description)); });
            Assert.Equal(Enumerable.Range(1, 20), LineCharacters.All.Select(d => (int)d.Ability));
            Assert.Same(LineCharacters.All[4], LineCharacters.Find("c05"));
            Assert.Same(LineCharacters.All[4], LineCharacters.ByAbility(LineAbility.RareUp));
            Assert.Null(LineCharacters.Find("zzz"));
        }

        [Fact]
        public void NoCharacter_EveryHookIsNeutral()
        {
            var s = Plain();
            Assert.Equal(LineAbility.None, LineAbilities.Of(s));
            Assert.Equal(1.0, LineAbilities.EventChanceMultiplier(s));
            Assert.Equal(0.35, LineAbilities.MinusShare(s, 0.35));
            Assert.Equal(1.0, LineAbilities.SellMultiplier(s));
            Assert.Equal(1.0, LineAbilities.RareMultiplier(s));
            Assert.Equal(1.0, LineAbilities.SpeedMultiplier(s));
            Assert.Equal(1.0, LineAbilities.ShopPriceMultiplier(s));
            Assert.Equal(0.6, LineAbilities.WeatherMultiplier(s, 0.6)); // 能力なしは天気の値のまま
            Assert.Equal(0, LineAbilities.HandBonus(s));
            Assert.Equal(0, LineAbilities.ShopCardBonus(s));
            Assert.Equal(0, LineAbilities.BoardExpansion(s));
            Assert.Equal(LineAbilities.BaseItemSlots, LineAbilities.ItemSlots(s)); // 能力なしでも基本の枠は付く
            Assert.True(LineAbilities.CanRotate(s));
            Assert.False(LineAbilities.CanRewind(s));
        }

        [Fact]
        public void Select_UnknownId_IsRefused_AndNullClears()
        {
            var s = Plain();
            Assert.False(LineAbilities.Select(s, "nope"));
            Assert.Null(s.Character);
            Assert.True(LineAbilities.Select(s, "c03"));
            Assert.True(LineAbilities.Select(s, null));
            Assert.Equal(LineAbility.None, LineAbilities.Of(s));
        }

        [Fact]
        public void Character_SurvivesEscape_ButClonedStateKeepsNoSnapshots()
        {
            var s = With(20, 0);
            for (int i = 0; i < 20; i++) LineSim.Tick(s, 1);
            Assert.NotEmpty(s.Snapshots);
            var c = s.Clone();
            Assert.Equal("c20", c.Character);
            Assert.Empty(c.Snapshots); // 記録が入れ子に増えない
            s.Earned = s.ShipNeed; // 船が完成すれば脱出できる
            var n = LineEscape.Escape(s);
            Assert.NotNull(n);
            Assert.Equal("c20", n.Character);
        }

        // ================= 1・12・15: 特殊イベント =================

        [Fact]
        public void A01_EventSlow_ChanceIsLower()
        {
            double baseChance = LineSpecial.Chance(Plain());
            Assert.Equal(baseChance * LineAbilities.EventSlowChance, LineSpecial.Chance(With(1)), 9);
            Assert.True(LineSpecial.Chance(With(1)) < baseChance);
        }

        [Fact]
        public void A12_GoodEvents_MoreOften_GoodLastsTwice_ButBadAlsoMoreLikely()
        {
            var s = With(12);
            Assert.Equal(LineSpecial.Chance(Plain()) * LineAbilities.GoodChance, LineSpecial.Chance(s), 9);
            var comet = LineSpecial.Find("comet");
            var gravity = LineSpecial.Find("gravity");
            Assert.Equal(comet.Active * 2, LineSpecial.ActiveOf(s, comet));
            Assert.Equal(comet.Active, LineSpecial.ActiveOf(Plain(), comet));
            Assert.Equal(gravity.Active, LineSpecial.ActiveOf(s, gravity)); // 悪いイベントの時間は変わらない
            Assert.True(LineAbilities.MinusShare(s, LineSpecial.MinusShare) > LineSpecial.MinusShare);
        }

        [Fact]
        public void A12_GoodEvent_ActuallyRunsTwiceAsLong()
        {
            var s = With(12);
            LineSpecial.Start(s, "eclipse");
            while (s.SpecialPhase == LineSpecialPhase.Omen || s.SpecialPhase == LineSpecialPhase.Notice) LineSpecial.Advance(s, 1); // 前兆 (Issue #234) → 前ぶれ → 効いている
            Assert.Equal(LineSpecialPhase.Active, s.SpecialPhase);
            Assert.Equal(80, s.SpecialLeft); // 日食 40 秒 ×2
        }

        [Fact]
        public void A12_And16_BadEventsPickedMoreOften()
        {
            // 同じ引きの種で、悪い側に当たる回数が増える (Pick は SpecialCount ごとに別の種)
            int Bad(LineState s)
            {
                int n = 0;
                for (int i = 0; i < 400; i++) { s.SpecialCount = i; if (!LineSpecial.Pick(s).Plus) n++; }
                return n;
            }
            int baseBad = Bad(Plain(2));
            Assert.True(Bad(With(12, 2)) > baseBad + 20);
            Assert.True(Bad(With(16, 2)) > baseBad + 20);
        }

        [Fact]
        public void A15_ShopEvents_ShopKindWeightDoubles_AndOneMoreShopCard()
        {
            var convoy = LineSpecial.Find("convoy");
            var meteor = LineSpecial.Find("meteor");
            var s = With(15);
            Assert.Equal(LineSpecial.WeightOf(Plain(), convoy) * LineAbilities.ShopEventWeight, LineSpecial.WeightOf(s, convoy), 9);
            Assert.Equal(LineSpecial.WeightOf(Plain(), meteor), LineSpecial.WeightOf(s, meteor), 9);
            Assert.Equal(LineStore.CardCount(Plain()) + 1, LineStore.CardCount(s));
        }

        [Fact]
        public void A15_ShopEvents_EventShopsAlsoGetOneMoreGood()
        {
            foreach (var id in new[] { "convoy", "shady", "shadyfleet", "blackmarket", "rareshop" })
            {
                var p = Plain(2); var s = With(15, 2);
                LineSpecial.Start(p, id); while (p.SpecialPhase == LineSpecialPhase.Omen) LineSpecial.Advance(p, 1); Assert.True(LineSpecial.Accept(p));
                LineSpecial.Start(s, id); while (s.SpecialPhase == LineSpecialPhase.Omen) LineSpecial.Advance(s, 1); Assert.True(LineSpecial.Accept(s));
                Assert.Equal(LineSpecial.GoodsOf(p).Count + 1, LineSpecial.GoodsOf(s).Count);
                Assert.Equal(LineSpecial.GoodsOf(s).Count, LineSpecial.GoodsOf(s).Select(g => g.Id).Distinct().Count());
            }
        }

        [Fact]
        public void A15_BonusGoods_CanBeBoughtAndWork()
        {
            var s = With(15, 2);
            s.Credits = 1e6; s.OxygenLeft = 100;
            LineSpecial.Start(s, "convoy"); LineSpecial.Advance(s, LineSpecial.ConvoyOmenSeconds); Assert.True(LineSpecial.Accept(s)); // 前兆のあと (Issue #266)
            Assert.True(LineSpecial.Buy(s, "cv_o2"));
            Assert.Equal(160, s.OxygenLeft);
            LineSpecial.End(s);
            LineSpecial.Start(s, "shady"); Assert.True(LineSpecial.Accept(s));
            double c = s.Credits;
            Assert.True(LineSpecial.Buy(s, "sh_cash"));
            Assert.True(LineEvents.HasFault(s));
            Assert.True(s.Credits > c - LineSpecial.PriceOf(s, LineSpecial.FindGood(s, "sh_cash")));
        }

        // ================= 2: 形を変える =================

        /// <summary>形 shape の設備を 1 台盤に置いて、その Id を返す。</summary>
        private static int PlaceShape(LineState s, LineShape shape)
        {
            s.ShapeOverride = shape;
            s.Credits = 1e9;
            Assert.True(LineShop.TryBuyDirect(s, "Mine"));
            int idx = s.Hand.FindIndex(e => e.Shape == shape);
            Assert.True(LineBoardOps.TryAutoPlaceFromHand(s, idx));
            return s.Board.Pieces.Last(x => x.Equipment.Shape == shape).Id;
        }

        [Fact]
        public void A02_Reshape_ChangesShapeOnce_KeepsSpeedLevelAndRarity()
        {
            var s = With(2);
            int id = PlaceShape(s, LineShape.L4);
            var before = s.Board.Find(id).Equipment;
            double cap = LineSim.Capacity(s, "Mine");
            var units = s.Units.ToDictionary(kv => kv.Key, kv => kv.Value.ToList());
            Assert.True(LineAbilities.CanReshape(s, id));
            Assert.True(LineAbilities.TryReshape(s, id));
            var after = s.Board.Find(id).Equipment;
            Assert.NotEqual(before.Shape, after.Shape);
            Assert.Equal(before.CellCount, after.CellCount); // 速さはそのまま (形の速さはマス数で決まる)
            Assert.Equal(before.Tier, after.Tier);
            Assert.Equal(before.Rarity, after.Rarity);
            Assert.Equal(before.Kind, after.Kind);
            Assert.Equal(cap, LineSim.Capacity(s, "Mine"), 9);
            Assert.False(LineAbilities.CanReshape(s, id)); // 一度だけ
            Assert.False(LineAbilities.TryReshape(s, id));
            foreach (var kv in units) Assert.Equal(kv.Value, s.Units[kv.Key]);
        }

        [Fact]
        public void A02_Reshape_DominoHasNoOtherTwoCellShape()
        {
            var s = With(2);
            int id = PlaceShape(s, LineShape.Domino);
            Assert.False(LineAbilities.CanReshape(s, id));
            Assert.False(LineAbilities.TryReshape(s, id));
            Assert.Equal(0, s.AbilityUsed); // 回数は減らない
        }

        [Fact]
        public void A02_Reshape_NotForOtherCharacters()
        {
            var s = With(3);
            Assert.False(LineAbilities.TryReshape(s, PlaceShape(s, LineShape.L4)));
        }

        [Fact]
        public void A02_Reshape_ResetsOnNewPlanet()
        {
            var s = With(2, 0);
            Assert.True(LineAbilities.TryReshape(s, PlaceShape(s, LineShape.I3)));
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Equal(0, n.AbilityUsed);
            Assert.True(LineAbilities.TryReshape(n, PlaceShape(n, LineShape.I3)));
        }

        // ================= 3: 破棄 =================

        [Fact]
        public void A03_Scrap_SellValueIsMuchHigher()
        {
            var a = Plain(); var b = With(3);
            var eq = a.Board.Pieces[0].Equipment;
            double basic = LineBoardOps.SellValue(a, eq);
            Assert.InRange(LineBoardOps.SellValue(b, eq), basic * (LineAbilities.ScrapSellFactor - 0.5), basic * (LineAbilities.ScrapSellFactor + 0.5)); // どちらも整数に丸めるので少しずれる
            Assert.True(LineBoardOps.SellValue(b, eq) > basic * 2);
            double c0 = b.Credits;
            var first = b.Board.Pieces[0];
            double expect = LineBoardOps.SellValue(b, first.Equipment);
            Assert.True(LineBoardOps.TrySell(b, first.Id));
            Assert.Equal(c0 + expect, b.Credits, 6);
        }

        // ================= 4: ギャンブラー =================

        [Fact]
        public void A04_Gambler_GambleMoreLikely_LuckUp_ButCannotRotate()
        {
            var s = With(4);
            var gamble = LineSpecial.Find("gamble");
            Assert.Equal(LineSpecial.WeightOf(Plain(), gamble) * LineAbilities.GamblerWeight, LineSpecial.WeightOf(s, gamble), 9);
            Assert.Equal(LineAbilities.GamblerWinChance, LineAbilities.CoinWinChance(s));
            Assert.Equal(0.5, LineAbilities.CoinWinChance(Plain()));
            int id = s.Board.Pieces[0].Id;
            int rot = s.Board.Pieces[0].Rotation;
            Assert.False(LineBoardOps.TryRotate(s, id));
            Assert.Equal(rot, s.Board.Find(id).Rotation);
            Assert.False(LineAbilities.CanRotate(s));
        }

        [Fact]
        public void A04_Gambler_RotationIsNotChangedByRepositionEither()
        {
            var s = With(4);
            var p = s.Board.Pieces[0];
            int rot = p.Rotation;
            LineBoardOps.TryReposition(s, p.Id, p.X, p.Y, rot + 1);
            Assert.Equal(rot, s.Board.Find(p.Id).Rotation);
        }

        [Fact]
        public void A04_Gambler_WinsMoreOftenThanHalf()
        {
            int Wins(LineState s)
            {
                int w = 0;
                for (int i = 0; i < 600; i++)
                {
                    s.SpecialCount = i; s.Credits = 1000;
                    LineSpecial.Start(s, "gamble");
                    LineSpecial.Accept(s);
                    if (LineSpecial.GambleFlip(s, 10, true)) w++;
                }
                return w;
            }
            int g = Wins(With(4)), plain = Wins(Plain());
            Assert.True(g > plain + 30, $"gambler {g} / plain {plain}");
            Assert.True(g > 600 * 0.58);
        }

        // ================= 5: レア =================

        [Fact]
        public void A05_RareUp_RarityWeightsDouble()
        {
            var a = LineStore.RareWeightsFor(Plain());
            var b = LineStore.RareWeightsFor(With(5));
            for (int i = 0; i < a.Length; i++) Assert.Equal(a[i].Weight * LineAbilities.RareFactor, b[i].Weight, 9);
        }

        // ================= 6〜11: 速さ =================

        private static double Ratio(LineState with, LineState plain, string stage = "Mine")
            => LineSim.Capacity(with, stage) / LineSim.Capacity(plain, stage);

        [Fact]
        public void A06_FaultBoost_SpeedGrowsPerFault()
        {
            var s = With(6); var p = Plain();
            Assert.Equal(1.0, Ratio(s, p), 9);
            s.FaultCount = 3;
            Assert.Equal(1 + 3 * LineAbilities.FaultStep, Ratio(s, p), 9);
            s.FaultCount = 99;
            Assert.Equal(1 + LineAbilities.FaultStackMax * LineAbilities.FaultStep, Ratio(s, p), 9); // 上限
        }

        [Fact]
        public void A06_FaultBoost_AFaultOccurringRaisesIt()
        {
            var s = With(6);
            double m0 = LineAbilities.SpeedMultiplier(s);
            LineEvents.StartFault(s, "Mine", LineFaultKind.Jam);
            Assert.True(LineAbilities.SpeedMultiplier(s) > m0);
        }

        [Fact]
        public void A07_StockSpace_MoreFreeHandSlots_Faster()
        {
            var s = With(7); var p = Plain();
            Assert.Equal(1 + LineAbilities.StockStep * LineDefs.HandCap, Ratio(s, p), 9);
            LineBoardOps.AddToHand(s, "Mine", LineShape.Domino, 1);
            Assert.Equal(1 + LineAbilities.StockStep * (LineDefs.HandCap - 1), Ratio(s, p), 9);
        }

        [Fact]
        public void A08_EmptyCells_MoreEmptyCells_Faster()
        {
            var s = With(8); var p = Plain();
            double expect = 1 + Math.Min(LineAbilities.EmptyMax, LineAbilities.EmptyStep * s.Board.EmptyCount());
            Assert.Equal(expect, Ratio(s, p), 9);
            Assert.True(expect > 1.0);
            // 盤が広がる (空きが増える) と速くなる
            s.Board.Grow(s.Board.Cols + 1, s.Board.Rows);
            Assert.True(LineAbilities.SpeedMultiplier(s) >= expect);
        }

        [Fact]
        public void A09_FullBoard_FewerEmptyCells_Faster()
        {
            var s = With(9); var p = Plain();
            double filled = 1.0 - (double)s.Board.EmptyCount() / s.Board.CellTotal;
            Assert.Equal(1 + LineAbilities.FullMax * filled, Ratio(s, p), 9);
            double before = LineAbilities.SpeedMultiplier(s);
            s.Board.Grow(s.Board.Cols + 2, s.Board.Rows + 2); // 空きが増える → 遅くなる
            Assert.True(LineAbilities.SpeedMultiplier(s) < before);
        }

        [Fact]
        public void A08_And09_AreOpposites()
        {
            var a = With(8); var b = With(9);
            a.Board.Grow(a.Board.Cols + 3, a.Board.Rows + 3);
            b.Board.Grow(b.Board.Cols + 3, b.Board.Rows + 3);
            Assert.True(LineAbilities.SpeedMultiplier(a) > 1.0);
            Assert.True(LineAbilities.SpeedMultiplier(b) < 1.0 + LineAbilities.FullMax);
        }

        [Fact]
        public void A10_SameShape_EachDuplicateRaisesSpeed()
        {
            var s = With(10);
            var counts = s.Board.Pieces.GroupBy(x => x.Equipment.Shape).Sum(g => g.Count() - 1);
            Assert.Equal(counts, LineAbilities.SameShapeCount(s));
            // 手持ちを盤に置いて同じ形を増やす: ドミノを続けて置く
            s.ShapeOverride = LineShape.Domino;
            s.Credits = 1e9;
            int before = LineAbilities.SameShapeCount(s);
            Assert.True(LineShop.TryBuyDirect(s, "Mine"));
            Assert.True(LineBoardOps.TryAutoPlaceFromHand(s, 0));
            Assert.True(LineAbilities.SameShapeCount(s) >= before);
            double m = LineAbilities.SpeedMultiplier(s);
            Assert.Equal(1 + Math.Min(LineAbilities.SameMax, LineAbilities.SameStep * LineAbilities.SameShapeCount(s)), m, 9);
        }

        [Fact]
        public void A11_MiniStreak_SuccessRaisesFailureResets()
        {
            var s = With(11); var p = Plain();
            LineAbilities.OnMinigame(s, true);
            LineAbilities.OnMinigame(s, true);
            Assert.Equal(1 + 2 * LineAbilities.StreakStep, Ratio(s, p), 9);
            LineAbilities.OnMinigame(s, false);
            Assert.Equal(1.0, Ratio(s, p), 9);
        }

        [Fact]
        public void A11_MiniStreak_CountsEventMinigames()
        {
            var s = With(11);
            s.Credits = 5000;
            LineSpecial.Start(s, "signal");
            Assert.True(LineSpecial.Accept(s));
            LineSpecial.SignalResult(s, true);
            Assert.Equal(1, s.MiniStreak);
            LineSpecial.Start(s, "signal");
            Assert.True(LineSpecial.Accept(s));
            LineSpecial.SignalResult(s, false);
            Assert.Equal(0, s.MiniStreak);
        }

        [Fact]
        public void SpeedAbilities_ReallyChangeProduction()
        {
            var s = With(11); var p = Plain();
            for (int i = 0; i < 4; i++) LineAbilities.OnMinigame(s, true);
            for (int i = 0; i < 100; i++) { LineSim.Tick(s, 1); LineSim.Tick(p, 1); }
            Assert.True(s.Shipped >= p.Shipped);
            Assert.True(s.Stock("Ore") + s.Stock("Iron") >= 0);
        }

        // ================= 13・14: アイテム・手持ち・項目 =================

        [Fact]
        public void A13_ItemDouble_ConsumableEffectsDouble_ButTwoFewerSlots()
        {
            var s = With(13); var p = Plain();
            Assert.Equal(LineAbilities.BaseItemSlots - 2, LineAbilities.ItemSlots(s));
            // 酸素 +1 分 → +2 分
            s.OxygenLeft = 100; p.OxygenLeft = 100;
            LineItems.Add(s, LineItems.Oxygen); LineItems.Add(p, LineItems.Oxygen);
            Assert.True(LineItems.TryUse(s, LineItems.Oxygen)); Assert.True(LineItems.TryUse(p, LineItems.Oxygen));
            Assert.Equal(160, p.OxygenLeft);
            Assert.Equal(220, s.OxygenLeft);
            // ライン ×2 の持ち時間
            LineItems.Add(s, LineItems.LineBoost); LineItems.Add(p, LineItems.LineBoost);
            Assert.True(LineItems.TryUse(s, LineItems.LineBoost)); Assert.True(LineItems.TryUse(p, LineItems.LineBoost));
            Assert.Equal(LineItems.BoostLeft(p, LineItems.LineBoost) * 2, LineItems.BoostLeft(s, LineItems.LineBoost), 9);
        }

        [Fact]
        public void A13_ItemDouble_BottleneckUpRaisesTwoLevels()
        {
            var s = With(13, 3); var p = Plain(3);
            foreach (var x in new[] { s, p }) { x.Credits = 0; LineItems.Add(x, LineItems.BottleneckUp); }
            string stage = LineAnalysis.Bottleneck(s);
            int t0 = s.Units[stage].Min(u => LineUnit.Tier(u));
            Assert.True(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.True(LineItems.TryUse(p, LineItems.BottleneckUp));
            int sumS = s.Units[stage].Sum(u => LineUnit.Tier(u)), sumP = p.Units[stage].Sum(u => LineUnit.Tier(u));
            Assert.Equal(1, sumS - sumP); // ふつうは 1 段、能力 13 なら 2 段 (上限に届かない範囲)
            Assert.True(t0 >= 1);
        }

        [Fact]
        public void A13_ItemSlots_BlockBuyingWhenFull()
        {
            var s = With(13); // スロット 2
            LineItems.Add(s, LineItems.Oxygen, 2);
            Assert.False(LineItems.HasRoom(s));
            s.Credits = 1e9;
            LineStore.Open(s);
            for (int i = 0; i < s.Offers.Count; i++)
            {
                var o = s.Offers[i];
                if (o.IsItem && !LineStore.IsEffectItem(o.Item) && o.Item != LineAbilities.ExchangeId)
                    Assert.Equal(LineOfferState.NoRoom, LineStore.StateOf(s, o));
            }
            // 効果アイテムはスロットに入らないので影響なし
            var plain = Plain();
            Assert.True(LineItems.HasRoom(plain, LineAbilities.BaseItemSlots));
            Assert.False(LineItems.HasRoom(plain, LineAbilities.BaseItemSlots + 1)); // キャラなしでも基本 4 枠
        }

        [Fact]
        public void A14_Hoarder_MoreItemSlots_MoreHand_MoreShopCards()
        {
            var s = With(14); var p = Plain();
            Assert.Equal(LineAbilities.BaseItemSlots + 2, LineAbilities.ItemSlots(s));
            Assert.Equal(LineDefs.HandCap + 2, LineBoardOps.HandCapOf(s));
            Assert.Equal(LineStore.CardCount(p) + 2, LineStore.CardCount(s));
            // 手持ちに 4 つ入れられる (ふつうは 3 つまで)
            for (int i = 0; i < LineDefs.HandCap + 2; i++) { Assert.True(LineBoardOps.HandHasRoom(s)); LineBoardOps.AddToHand(s, "Mine", LineShape.Domino, 1); }
            Assert.False(LineBoardOps.HandHasRoom(s));
            LineStore.Open(s);
            Assert.True(s.Offers.Count(o => !o.IsItem) >= LineStore.CardCount(p) + 2 - 1);
        }

        // ================= 16: 天候 =================

        [Fact]
        public void A16_Weatherproof_BadWeatherBecomesPlus()
        {
            var s = With(16);
            Assert.Equal(1.0 + (1 - 0.6) * LineAbilities.WeatherFlip, LineAbilities.WeatherMultiplier(s, 0.6), 9);
            Assert.True(LineAbilities.WeatherMultiplier(s, 0.8) > 1.0);
            Assert.Equal(1.0, LineAbilities.WeatherMultiplier(s, 1.0)); // 天気の影響が無い工程はそのまま
            Assert.Equal(0.6, LineAbilities.WeatherMultiplier(Plain(), 0.6));
        }

        [Fact]
        public void A16_Weatherproof_StageSpeedUpDuringStormAndNotHit()
        {
            // 悪い天気の区間まで酸素を進めて、砂嵐 (採掘 ×0.6) のとき採掘が速くなる
            var s = With(16, 2); var p = Plain(2);
            foreach (var span in LineEvents.Schedule(s))
            {
                if (span.Weather != LineWeather.Sandstorm) continue;
                s.OxygenLeft = p.OxygenLeft = (span.Start + span.End) / 2;
                Assert.True(LineEvents.WeatherMultiplier(p, "Mine") < 1.0);
                Assert.True(LineEvents.WeatherMultiplier(s, "Mine") > 1.0);
                Assert.False(LineEvents.WeatherHits(s, "Mine"));
                return;
            }
        }

        [Fact]
        public void A16_Weatherproof_FaultsComeSooner()
        {
            // 最初の障害の酸素の残りが大きい = 早く起きる
            Assert.True(LineEvents.FirstFaultLeft(With(16, 2)) >= LineEvents.FirstFaultLeft(Plain(2)));
            Assert.Equal(LineAbilities.WeatherFaultRate, LineAbilities.FaultRateMultiplier(With(16)));
        }

        // ================= 17: 盤 =================

        [Fact]
        public void A17_BigBoard_OneMoreRowAndColumn()
        {
            var p = Plain(); var s = With(17);
            Assert.Equal(p.Board.Cols + 1, s.Board.Cols);
            Assert.Equal(p.Board.Rows + 1, s.Board.Rows);
            Assert.Equal(LineAbilities.BoardExpansions, LineAbilities.BoardExpansion(s));
        }

        [Fact]
        public void A17_BigBoard_FollowsToTheNextPlanet()
        {
            var s = With(17, 0);
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Equal(LineBoard.DefaultCols + 1, n.Board.Cols);
            Assert.Equal(LineBoard.DefaultRows + 1, n.Board.Rows);
        }

        // ================= 18: 酸素 → Cr =================

        [Fact]
        public void A18_OxygenExchange_ShopHasTheCard_AndConvertsOxygenToCredits()
        {
            var s = With(18);
            LineStore.Open(s);
            int i = s.Offers.FindIndex(o => o.IsItem && o.Item == LineAbilities.ExchangeId);
            Assert.True(i >= 0);
            Assert.Equal(LineOfferState.CanBuy, LineStore.StateOf(s, s.Offers[i]));
            Assert.Equal(0, LineStore.PriceFor(s, s.Offers[i]));
            double cr = s.Credits, ox = s.OxygenLeft, gain = LineAbilities.ExchangeCredits(s);
            Assert.Equal(Math.Max(10, Math.Round(s.ShipNeed * LineAbilities.ExchangeRate / 10) * 10), gain);
            Assert.True(LineStore.TryBuy(s, i));
            Assert.Equal(cr + gain, s.Credits, 6);
            Assert.Equal(ox - LineAbilities.ExchangeOxygen, s.OxygenLeft, 6);
            Assert.Equal(0.0, s.Earned); // 出荷ではないので船の完成度には入らない
            Assert.True(s.Offers[i].Sold);
            Assert.NotEqual(LineOfferState.CanBuy, LineStore.StateOf(s, s.Offers[i]));
        }

        [Fact]
        public void A18_OxygenExchange_NotForOthers_AndNeedsOxygen()
        {
            var p = Plain(); LineStore.Open(p);
            Assert.DoesNotContain(p.Offers, o => o.Item == LineAbilities.ExchangeId);
            var s = With(18); s.OxygenLeft = 10;
            LineStore.Open(s);
            var ex = s.Offers.First(o => o.Item == LineAbilities.ExchangeId);
            Assert.NotEqual(LineOfferState.CanBuy, LineStore.StateOf(s, ex));
            Assert.False(LineAbilities.TryExchange(s));
        }

        [Fact]
        public void A18_OxygenExchange_SurvivesReroll_WithoutDuplicates()
        {
            var s = With(18);
            s.Credits = 1e6;
            LineStore.Open(s);
            Assert.True(LineStore.TryReroll(s));
            Assert.Equal(1, s.Offers.Count(o => o.Item == LineAbilities.ExchangeId));
            Assert.True(s.Offers.Count(o => o.IsItem && o.Item != LineAbilities.ExchangeId) <= 1);
        }

        // ================= 19: 配当 =================

        [Fact]
        public void A19_Dividend_PaysShareOfCreditsEveryMinute()
        {
            var s = With(19); var p = Plain();
            s.Credits = p.Credits = 1000;
            for (int i = 0; i < 59; i++) { LineSim.Tick(s, 1); LineSim.Tick(p, 1); }
            Assert.Equal(p.Credits, s.Credits, 6); // 1 分たつまでは同じ
            LineSim.Tick(s, 1); LineSim.Tick(p, 1);
            double paid = s.Credits - p.Credits;
            Assert.Equal(Math.Floor(p.Credits * LineAbilities.DividendRate), paid, 0);
            Assert.True(paid > 40);
            Assert.Equal(p.Earned, s.Earned, 6); // 出荷ではないので完成度は同じ
        }

        [Fact]
        public void A19_Dividend_ShopPricesRise()
        {
            var s = With(19); var p = Plain();
            LineStore.Open(s); LineStore.Open(p);
            var a = p.Offers.First(o => !o.IsItem); var b = s.Offers.First(o => !o.IsItem);
            if (a.Kind == b.Kind && a.Stage == b.Stage && a.Tier == b.Tier && a.Rarity == b.Rarity && a.Node == b.Node)
                Assert.Equal(Math.Round(a.Price * LineAbilities.DividendPriceFactor), LineStore.PriceFor(s, b));
            Assert.Equal(Math.Round(b.Price * LineAbilities.DividendPriceFactor), LineStore.PriceFor(s, b));
            Assert.Equal(Math.Round(LineShop.DirectPrice(p, "Mine") * LineAbilities.DividendPriceFactor), LineShop.DirectPrice(s, "Mine"));
            Assert.True(LineItems.PriceOf(s, LineItems.Oxygen) > LineItems.PriceOf(p, LineItems.Oxygen));
        }

        // ================= 20: 巻き戻し =================

        [Fact]
        public void A20_Rewind_GoesBackAboutOneMinute_OnceAPlanet()
        {
            var s = With(20, 1);
            double creditsAt40 = 0, oxygenAt40 = 0;
            for (int t = 1; t <= 100; t++)
            {
                s.Credits += 7; // 手で触った分も戻る
                LineSim.Tick(s, 1);
                if (t == 40) { creditsAt40 = s.Credits; oxygenAt40 = s.OxygenLeft; } // 記録は Tick の終わりの状態
                s.OxygenLeft -= 1;
            }
            Assert.True(LineAbilities.CanRewind(s));
            Assert.True(LineAbilities.TryRewind(s));
            Assert.Equal(40, s.PlaySeconds, 6); // 100 秒の 60 秒前
            Assert.Equal(creditsAt40, s.Credits, 6);
            Assert.Equal(oxygenAt40, s.OxygenLeft, 6);
            Assert.Equal("c20", s.Character);
            Assert.Equal(1, s.AbilityUsed);
            Assert.False(LineAbilities.CanRewind(s)); // 惑星ごとに 1 回
            Assert.False(LineAbilities.TryRewind(s));
        }

        [Fact]
        public void A20_Rewind_NeedsAMinuteOfHistory_AndNotInShops()
        {
            var s = With(20, 1);
            for (int i = 0; i < 30; i++) LineSim.Tick(s, 1);
            Assert.False(LineAbilities.CanRewind(s));
            for (int i = 0; i < 60; i++) LineSim.Tick(s, 1);
            Assert.True(LineAbilities.CanRewind(s));
            LineStore.Open(s);
            Assert.False(LineAbilities.CanRewind(s)); // ショップを開いている間は戻せない
        }

        [Fact]
        public void A20_Rewind_SameEventsComeAgain()
        {
            // イベントの予定は酸素の残りと惑星・ランの種で決まるので、戻ったあとに来るものは前と同じ
            var s = With(20, 2);
            var log = new System.Collections.Generic.List<string>();
            void Step()
            {
                s.OxygenLeft -= 1;
                LineSim.Tick(s, 1);
                int before = s.SpecialCount;
                LineSpecial.Advance(s, 1);
                if (s.SpecialCount != before) log.Add($"{s.SpecialId}@{(int)s.OxygenLeft}");
            }
            for (int t = 0; t < 400; t++) Step();
            var original = new System.Collections.Generic.List<string>(log);
            Assert.NotEmpty(original); // 400 秒のあいだに少なくとも 1 回は来る
            int count = s.SpecialCount;
            Assert.True(LineAbilities.TryRewind(s));
            double back = s.PlaySeconds;
            log.Clear();
            while (s.PlaySeconds < 400 - 1e-9) Step();
            // 戻った時点から 400 秒まで再び進めたとき、来たイベントは元のときの同じ区間と同じ
            Assert.Equal(count, s.SpecialCount);
            var tail = original.Where(e => int.Parse(e.Substring(e.IndexOf('@') + 1)) <= (int)(LineOxygen.Full - back)).ToList();
            Assert.Equal(tail, log);
        }

        [Fact]
        public void A20_Rewind_KeepsSnapshotsBounded()
        {
            var s = With(20, 1);
            for (int i = 0; i < 600; i++) LineSim.Tick(s, 1);
            Assert.True(s.Snapshots.Count <= (int)((LineAbilities.RewindSeconds / LineAbilities.RewindStep) + 3));
        }

        [Fact]
        public void OtherCharacters_NeverRecordSnapshots()
        {
            var s = With(19, 1);
            for (int i = 0; i < 100; i++) LineSim.Tick(s, 1);
            Assert.Empty(s.Snapshots);
        }
    }
}

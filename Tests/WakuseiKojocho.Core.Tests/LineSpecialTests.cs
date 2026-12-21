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

        /// <summary>前兆 (日食・闇市・共通の前兆 #384) を済ませて、前兆の前と同じ流れへ。</summary>
        private static void SkipOmen(LineState s)
        {
            while (s.SpecialPhase == LineSpecialPhase.Omen) LineSpecial.Advance(s, 1);
        }

        private static LineState Running(string id, int planet = 1)
        {
            var s = Mid(planet);
            LineSpecial.Start(s, id);
            while ((s.SpecialPhase == LineSpecialPhase.Notice || s.SpecialPhase == LineSpecialPhase.Omen) && LineSpecial.Current(s).Kind is LineSpecialKind.Timed or LineSpecialKind.Tap)
                LineSpecial.Advance(s, 1);
            return s;
        }

        private static LineState Opened(string id, int planet = 1)
        {
            var s = Mid(planet);
            LineSpecial.Start(s, id);
            while (s.SpecialPhase == LineSpecialPhase.Omen) LineSpecial.Advance(s, 1); // 前兆 (日食・闇市) を済ませて前ぶれへ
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
        public void Plan_NoEventsRightAfterLanding_NorDuringTheTutorial()
        {
            var a = LineState.NewGame(0);
            Assert.Equal(LineOxygen.Full - LineEvents.TutorialCalm - 20, a.SpecialNextAt);
            var b = LineState.NewGame(3);
            Assert.Equal(LineOxygen.Full - LineSpecial.Cooldown, b.SpecialNextAt);
        }

        /// <summary>酸素を dt ずつ減らしながら Advance を呼び、始まった酸素の残りを返す (来なければ -1)。</summary>
        private static double DrainUntilStart(LineState s, double from, double dt = 0.25)
        {
            for (s.OxygenLeft = from; s.OxygenLeft > 0; s.OxygenLeft -= dt)
                if (LineSpecial.Advance(s, dt)) return s.OxygenLeft;
            return -1;
        }

        [Fact]
        public void Advance_ComesByChancePerOxygenSecond_SameSecondSameAnswer_ThenWaitsAfterItEnds()
        {
            var s = Mid(2);
            s.SpecialNextAt = LineOxygen.Full - LineSpecial.Cooldown;
            double at = DrainUntilStart(s, LineOxygen.Full);
            Assert.True(at > LineSpecial.LatestLeft && at <= s.SpecialNextAt + 1, $"at={at}");
            Assert.Equal(1, s.SpecialCount);
            // 同じ道すじならいつも同じ秒に来る
            var t = Mid(2);
            t.SpecialNextAt = LineOxygen.Full - LineSpecial.Cooldown;
            Assert.Equal(at, DrainUntilStart(t, LineOxygen.Full));
            // 来ない秒で何度呼んでも来ない (止めている間に振り直さない)
            var u = Mid(2);
            u.SpecialNextAt = LineOxygen.Full - LineSpecial.Cooldown;
            u.OxygenLeft = at + 1.5;
            for (int i = 0; i < 200; i++) Assert.False(LineSpecial.Advance(u, 0));
            // 終わってから Cooldown 秒は来ない
            LineSpecial.End(s);
            Assert.Equal(System.Math.Floor(s.OxygenLeft) - LineSpecial.Cooldown, s.SpecialNextAt);
            double from = s.OxygenLeft;
            double next = DrainUntilStart(s, from);
            Assert.True(next < 0 || from - next >= LineSpecial.Cooldown - 1, $"{from} → {next}");
        }

        [Fact]
        public void Chance_AboutTwicePerMinute_FrontierMakesItMoreLikely()
        {
            double Mean(int lv)
            {
                double sum = 0; int n = 0;
                for (int seed = 1; seed <= 400; seed++)
                {
                    var s = LineState.NewGame(2);
                    s.RunSeed = seed;
                    if (lv > 0) s.FrontierTree["ev_special"] = lv;
                    s.SpecialNextAt = 500;
                    double at = DrainUntilStart(s, 500, 1);
                    if (at < 0) continue;
                    sum += 500 - at; n++;
                }
                return sum / n;
            }
            double plain = Mean(0), boosted = Mean(3);
            Assert.InRange(plain, 22, 38); // 1/30 の確率なら平均 30 秒ほど (Issue #189。変更前 1/60 で 60 秒)
            Assert.True(boosted < plain * 0.9, $"{plain} → {boosted}");
            Assert.Equal(LineSpecial.ChancePerSecond * 1.3, LineSpecial.Chance(new LineState { FrontierTree = { ["ev_special"] = 3 } }), 9);
        }

        [Fact]
        public void Forecast_TellsTheNextEventWithin30Seconds_OnlyWithTheNode()
        {
            var s = Mid(2);
            s.SpecialNextAt = 560;
            s.OxygenLeft = 560;
            Assert.Null(LineSpecial.Forecast(s));
            s.FrontierTree["ev_forecast"] = 1;
            (LineSpecialDef def, double seconds)? f = null;
            for (; s.OxygenLeft > 100; s.OxygenLeft -= 1)
            {
                f = LineSpecial.Forecast(s);
                if (f.HasValue && f.Value.seconds >= 10) break;
            }
            Assert.True(f.HasValue);
            Assert.InRange(f.Value.seconds, 10, LineSpecial.ForecastSeconds);
            double expectAt = s.OxygenLeft - f.Value.seconds;
            double at = DrainUntilStart(s, s.OxygenLeft, 0.1);
            Assert.InRange(at, expectAt - 1.01, expectAt + 0.01);
            Assert.Equal(f.Value.def.Id, s.SpecialId);
            Assert.Null(LineSpecial.Forecast(s)); // 来ている間は出さない
        }

        [Fact]
        public void EventNodes_AllWork_AndChangeTheirEvent()
        {
            Assert.All(LineFrontier.Nodes.Where(n => n.Group == LineFrontierGroup.Event), n => Assert.False(n.Planned, n.Id));
            var s = Mid(2);
            var whale = LineSpecial.Find("whale");
            double w = LineSpecial.WeightOf(s, whale), bubble = LineSpecial.BubbleCredits(s, false), gamble = LineSpecial.GambleMax(s);
            Assert.Equal(1.5, LineSpecial.EclipseSaleOf(s), 6);
            Assert.Equal(60, LineSpecial.WarpSecondsOf(s));
            Assert.Equal(8, LineSpecial.SignalTime(s), 6);
            Assert.Equal(1, LineSpecial.CrystalNet(s), 6);
            Assert.Equal(60, LineSpecial.TowerCharge(s, LineSpecial.Find("tower")), 6);
            foreach (var n in LineFrontier.Nodes.Where(n => n.Group == LineFrontierGroup.Event)) s.FrontierTree[n.Id] = n.MaxLevel;
            Assert.Equal(w * 1.6, LineSpecial.WeightOf(s, whale), 6);
            foreach (var id in new[] { "convoy", "aurora", "eclipse", "crystal", "pirate", "song" })
                Assert.Equal(LineSpecial.Find(id).Weight * 1.6, LineSpecial.WeightOf(s, LineSpecial.Find(id)), 6);
            Assert.Equal(1.0, LineSpecial.WeightOf(s, LineSpecial.Find("meteor")), 6);
            Assert.Equal(bubble * 1.5, LineSpecial.BubbleCredits(s, false), 6);
            Assert.Equal(2.0, LineSpecial.EclipseSaleOf(s), 6);
            Assert.Equal(90, LineSpecial.WarpSecondsOf(s));
            Assert.Equal(12, LineSpecial.SignalTime(s), 6);
            Assert.Equal(1.4, LineSpecial.CrystalNet(s), 6);
            Assert.Equal(System.Math.Floor(s.Credits * 0.6), LineSpecial.GambleMax(s));
            Assert.True(LineSpecial.GambleMax(s) > gamble);
            Assert.Equal(40, LineSpecial.TowerCharge(s, LineSpecial.Find("tower")), 6);
            s.Aurora = 2;
            Assert.Equal(1.7, LineSpecial.RareMultiplier(s), 6);
            Assert.Contains("+35%", LineSpecial.SummaryOf(s, LineSpecial.Find("aurora")));
            Assert.Contains("×2", LineSpecial.SummaryOf(s, LineSpecial.Find("eclipse")));
            Assert.Contains("90 秒ぶん", LineSpecial.SummaryOf(s, LineSpecial.Find("warp")));
            // 日食の売値は効いている間だけ
            var e = Running("eclipse", 2);
            e.FrontierTree["ev_eclipse_sale"] = 2;
            Assert.Equal(2.0, LineSpecial.SaleMultiplier(e), 6);
        }

        [Fact]
        public void GuardNodes_SoftenTheMinusEvents()
        {
            var s = Mid(2);
            Assert.Equal(30, LineSpecial.ActiveOf(s, LineSpecial.Find("freeze")), 6);
            Assert.Equal(30, LineSpecial.ActiveOf(s, LineSpecial.Find("debris")), 6);
            double toll = LineSpecial.RaidToll(s), raidW = LineSpecial.WeightOf(s, LineSpecial.Find("raid"));
            foreach (var id in new[] { "gd_quake", "gd_power", "gd_freeze", "gd_cleaner", "gd_toll", "gd_pirate", "rr_chest" })
            {
                var n = LineFrontier.Find(id);
                Assert.False(n.Planned, id);
                s.FrontierTree[id] = n.MaxLevel;
            }
            Assert.Equal(18, LineSpecial.ActiveOf(s, LineSpecial.Find("freeze")), 6);
            Assert.Equal(20, LineSpecial.ActiveOf(s, LineSpecial.Find("debris")), 6);
            Assert.Equal(20 / 0.6, LineSpecial.QuakeGapOf(s), 6);
            Assert.Equal(0.07 / 0.6, LineSpecial.BlackoutTapOf(s), 6);
            Assert.Equal(System.Math.Floor(s.Credits * 0.1875), LineSpecial.RaidToll(s));
            Assert.True(LineSpecial.RaidToll(s) < toll);
            Assert.Equal(raidW * 0.75, LineSpecial.WeightOf(s, LineSpecial.Find("raid")), 6);
            Assert.Equal(0.3, LineSpecial.ChestRareChance(s), 6);
            // 効いている時間が実際に短い
            var f = Mid(2);
            f.FrontierTree["gd_freeze"] = 2;
            LineSpecial.Start(f, "freeze");
            SkipOmen(f);
            Assert.True(LineSpecial.IsActive(f, "freeze"));
            Assert.Equal(18, f.SpecialLeft, 6);
        }

        [Fact]
        public void ChestKey_SometimesGivesARareUnit_IntoAFreeSlot()
        {
            int rare = 0;
            for (int seed = 1; seed <= 200; seed++)
            {
                var s = Mid(2);
                s.RunSeed = seed;
                s.FrontierTree["rr_chest"] = 2;
                int before = 0; foreach (var kv in s.Units) foreach (var u in kv.Value) if (LineUnit.Rarity(u) > 0) before++;
                foreach (var h in s.Hand) if (h.Rarity > 0) before++; // 置ける場所が無ければ手持ちに入る (#280)
                LineSpecial.Start(s, "pirate");
                string got = LineSpecial.PirateOpen(s);
                int after = 0; foreach (var kv in s.Units) foreach (var u in kv.Value) if (LineUnit.Rarity(u) > 0) after++;
                foreach (var h in s.Hand) if (h.Rarity > 0) after++;
                if (got.StartsWith("レア設備")) { rare++; Assert.Equal(before + 1, after); }
                else Assert.Equal(before, after);
                Assert.Contains("効果アイテム", got); // レア設備はふつうの中身に上乗せ
                Assert.Contains("入手アイテム", got);
            }
            Assert.InRange(rare, 30, 90); // 30% のはず (空き枠が無いと出ない)
        }

        [Fact]
        public void EventAmp_DoublesTheGoodEvents()
        {
            Assert.True(LineProtocols.Find(LineProtocols.EventAmp).Ready);
            var a = Mid(2);
            var b = Mid(2);
            b.Protocols[LineProtocols.EventAmp] = 1;
            Assert.Equal(2 * LineSpecial.BubbleCredits(a, false), LineSpecial.BubbleCredits(b, false), 6);
            Assert.Equal(2 * LineSpecial.CrystalUnit(a), LineSpecial.CrystalUnit(b), 6);
            Assert.Equal(2.0, LineSpecial.CometSpeedOf(b), 6);
            Assert.Equal(2.0, LineSpecial.EclipseSaleOf(b), 6);
            Assert.Equal(120, LineSpecial.WarpSecondsOf(b));
            Assert.Equal(4, LineSpecial.SignalCardsOf(b));
            Assert.Equal(2, LineSpecial.SongMinRarity(b));
            var m = Running("meteor", 2); m.Protocols[LineProtocols.EventAmp] = 1;
            Assert.Equal(2, LineSpecial.MergeBonus(m), 6);
            var au = Mid(2); au.Protocols[LineProtocols.EventAmp] = 1;
            LineSpecial.Start(au, "aurora");
            SkipOmen(au);
            Assert.Equal(2, au.Aurora);
            // 賭けの当たりは 3 倍 (+賭け金 ×2)
            for (int seed = 1; seed < 50; seed++)
            {
                var gm = Opened("gamble", 2); gm.RunSeed = seed; gm.Protocols[LineProtocols.EventAmp] = 1;
                double cr = gm.Credits, bet = 100;
                if (LineSpecial.GambleFlip(gm, bet, true)) { Assert.Equal(cr + 200, gm.Credits, 6); break; }
            }
            // 宝箱は 2 つ
            var p = Mid(2); p.Protocols[LineProtocols.EventAmp] = 1;
            LineSpecial.Start(p, "pirate");
            Assert.Equal(2, LineSpecial.PirateOpen(p).Split('\n').Length);
            // レア設備ショップは半額
            var r1 = Opened("rareshop", 2); var r2 = Opened("rareshop", 2); r2.Protocols[LineProtocols.EventAmp] = 1;
            var g1 = LineSpecial.GoodsOf(r1)[0]; var g2 = LineSpecial.GoodsOf(r2)[0];
            Assert.InRange(LineSpecial.PriceOf(r2, g2), LineSpecial.PriceOf(r1, g1) / 2 - 10, LineSpecial.PriceOf(r1, g1) / 2 + 10);
            // 信号塔は 1 段で開拓データ +2
            var tw = Mid(2); tw.Protocols[LineProtocols.EventAmp] = 1;
            LineSpecial.Start(tw, "tower");
            double fr = tw.Frontier;
            tw.Shipped = tw.TowerStart + tw.TowerGoal * 0.4;
            LineSpecial.Advance(tw, 0.01);
            Assert.Equal(fr + 2, tw.Frontier, 6);
            Assert.Contains("+2〜6", LineSpecial.SummaryOf(tw, LineSpecial.Find("tower")));
        }

        [Fact]
        public void TowerNode_ShortensTheCharge_SoTheGoalIsSmaller()
        {
            var a = Running("tower", 2);
            var bs = Mid(2);
            bs.FrontierTree["ev_tower"] = 2;
            LineSpecial.Start(bs, "tower");
            Assert.True(LineSpecial.IsActive(bs, "tower"));
            Assert.True(bs.TowerGoal < a.TowerGoal, $"{a.TowerGoal} → {bs.TowerGoal}");
        }

        [Fact]
        public void WarpNode_RunsLonger()
        {
            var a = Mid(2); var b = Mid(2);
            b.FrontierTree["ev_warp"] = 2;
            double ca = a.Shipped, cb = b.Shipped;
            LineSpecial.Start(a, "warp"); SkipOmen(a); LineSpecial.Advance(a, 10);
            LineSpecial.Start(b, "warp"); SkipOmen(b); LineSpecial.Advance(b, 10);
            while (a.SpecialPhase != LineSpecialPhase.None) LineSpecial.Advance(a, 1);
            while (b.SpecialPhase != LineSpecialPhase.None) LineSpecial.Advance(b, 1);
            Assert.True(b.Shipped - cb > a.Shipped - ca, $"{a.Shipped - ca} vs {b.Shipped - cb}");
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
            for (int i = 0; i < 10; i++) LineSpecial.Advance(s, 1); // 前兆 6 秒 + 前ぶれ 4 秒 (Issue #234): まだ効かない
            Assert.Equal(p, LineSim.SalePrice(s), 6);
            LineSpecial.Advance(s, 1);
            Assert.Equal(p * 1.5, LineSim.SalePrice(s), 6);
        }

        // ---- 日食の前兆 (Issue #234) ----

        [Fact]
        public void Eclipse_OmenSixSeconds_ThenNoticeFive_ThenActiveForty_NumbersUnchanged()
        {
            var d = LineSpecial.Find("eclipse");
            Assert.Equal(6, d.Omen, 6);
            Assert.Equal(5, d.Notice, 6);
            Assert.Equal(40, d.Active, 6);
            Assert.Equal(1.5, LineSpecial.EclipseSale, 6); // 効き目の数値は変えていない
            var s = Mid();
            LineSpecial.Start(s, "eclipse");
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.True(LineSpecial.IsOmen(s));
            Assert.Equal(6, s.SpecialLeft, 6);
            for (int i = 0; i < 5; i++) Assert.False(LineSpecial.Advance(s, 1)); // 前兆のあいだは段階が変わらない
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.True(LineSpecial.Advance(s, 1)); // 6 秒目で前ぶれへ
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.Equal(5, s.SpecialLeft, 6);
            for (int i = 0; i < 4; i++) Assert.False(LineSpecial.Advance(s, 1));
            Assert.True(LineSpecial.Advance(s, 1));
            Assert.Equal(LineSpecialPhase.Active, s.SpecialPhase);
            Assert.Equal(40, s.SpecialLeft, 6);
        }

        [Fact]
        public void Eclipse_Omen_HasNoEffect_AndDoesNotStopTheFactory()
        {
            var s = Mid();
            LineSpecial.Start(s, "eclipse");
            Assert.Equal(1.0, LineSpecial.SaleMultiplier(s), 6); // 前兆・前ぶれのあいだは売値が上がらない
            double credits = s.Credits;
            for (int i = 0; i < 6; i++) { LineSim.Tick(s, 1.0); LineSpecial.Advance(s, 1); }
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.True(s.Credits >= credits); // 前兆のあいだも工場は動いている (止めるのは店・ミニゲームだけ)
            Assert.False(LineSpecial.IsOpen(s)); // 前兆は画面を開かない
        }

        private static readonly string[] CommonOmenIds = { "aurora", "warp", "quake", "freeze" };

        [Fact]
        public void OnlyTheseHaveAnOmen_OthersGoStraightToTheNotice()
        {
            // 日食・闇市の専用の前兆 (6 秒) と、共通の前兆 (#384 の3。2026-12-21 ユーザーが対象を #238〜#241 の4つと決定)
            foreach (var d in LineSpecial.All)
            {
                bool has = d.Id == "eclipse" || d.Id == "blackmarket" || d.Id == "convoy" || System.Array.IndexOf(CommonOmenIds, d.Id) >= 0;
                Assert.Equal(has ? 6 : 0, d.Omen, 6);
            }
            Assert.Equal(6, LineSpecial.CommonOmen, 6);
            var s = Mid();
            LineSpecial.Start(s, "comet");
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase); // 彗星 #232 の前兆は、彗星の実装を入れるときに Omen を足す
            Assert.False(LineSpecial.IsOmen(s));
        }

        [Theory]
        [InlineData("aurora")]
        [InlineData("warp")]
        [InlineData("quake")]
        [InlineData("freeze")]
        public void CommonOmen_SixSeconds_ThenTheOldFlowFollows_NumbersUnchanged(string id)
        {
            var d = LineSpecial.Find(id);
            double notice = d.Notice, active = d.Active;
            var s = Mid();
            LineSpecial.Start(s, id);
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.True(LineSpecial.IsOmen(s));
            Assert.Equal(6, s.SpecialLeft, 6);
            Assert.Equal(1.0, LineSpecial.SaleMultiplier(s), 6);
            for (int i = 0; i < 5; i++) Assert.False(LineSpecial.Advance(s, 1)); // 前兆のあいだは段階が変わらず、効き目も出ない
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.True(LineSpecial.Advance(s, 1)); // 6 秒目で、前兆の前と同じ流れへ
            if (notice > 0)
            {
                Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
                Assert.Equal(notice, s.SpecialLeft, 6);
            }
            else if (d.Kind == LineSpecialKind.Instant) Assert.Equal(LineSpecialPhase.None, s.SpecialPhase); // オーロラ: 前兆のあとすぐ効いて終わる
            else
            {
                Assert.Equal(LineSpecialPhase.Active, s.SpecialPhase);
                Assert.Equal(active, s.SpecialLeft, 6);
            }
        }

        [Theory]
        [InlineData("aurora")]
        [InlineData("warp")]
        [InlineData("quake")]
        [InlineData("freeze")]
        public void CommonOmen_DoesNotStopTheFactory_AndHasNoEffect(string id)
        {
            var s = Mid();
            LineSpecial.Start(s, id);
            double credits = s.Credits;
            for (int i = 0; i < 5; i++) { LineSim.Tick(s, 1.0); LineSpecial.Advance(s, 1); }
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.True(s.Credits >= credits); // 前兆のあいだも工場は動いている
            Assert.False(LineSpecial.IsOpen(s)); // 前兆は画面を開かない
        }

        [Fact]
        public void Omen_CannotBeAccepted_ButCanBeDismissed()
        {
            var s = Mid();
            LineSpecial.Start(s, "eclipse");
            Assert.False(LineSpecial.Accept(s)); // 日食は選ぶものではない (前兆のあいだはなおさら)
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            LineSpecial.Dismiss(s);
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
        }

        [Fact]
        public void EventAmpProtocol_DoesNotStretchTheOmen()
        {
            // 着陸プロトコル P25 (イベント増幅) は効き目だけ。前兆は 6 秒のまま
            var s = Mid();
            s.Protocols[LineProtocols.EventAmp] = 1;
            LineSpecial.Start(s, "eclipse");
            Assert.Equal(6, s.SpecialLeft, 6);
        }

        [Fact]
        public void Omen_SurvivesSaveAndLoad_WithTheRemainingSeconds()
        {
            var s = Mid();
            LineSpecial.Start(s, "eclipse");
            for (int i = 0; i < 2; i++) LineSpecial.Advance(s, 1);
            var d = LineSave.ToData(s);
            Assert.Equal((int)LineSpecialPhase.Omen, d.specialPhase);
            Assert.Equal(LineSave.CurrentVersion, d.version); // 版は上げない (形は変わらない。理由は LineSave.CurrentVersion のコメント)
            var back = LineSave.FromData(d);
            Assert.Equal(LineSpecialPhase.Omen, back.SpecialPhase);
            Assert.Equal("eclipse", back.SpecialId);
            Assert.Equal(4, back.SpecialLeft, 6);
            for (int i = 0; i < 4; i++) LineSpecial.Advance(back, 1);
            Assert.Equal(LineSpecialPhase.Notice, back.SpecialPhase);
        }

        [Fact]
        public void Save_OlderPhases_AndBrokenOmen_StillLoad()
        {
            // 前兆より前の版10のセーブ (前ぶれ・効いている) は今までどおり
            var s = Mid();
            LineSpecial.Start(s, "eclipse");
            for (int i = 0; i < 6; i++) LineSpecial.Advance(s, 1);
            Assert.Equal(LineSpecialPhase.Notice, LineSave.FromData(LineSave.ToData(s)).SpecialPhase);
            for (int i = 0; i < 5; i++) LineSpecial.Advance(s, 1);
            Assert.Equal(LineSpecialPhase.Active, LineSave.FromData(LineSave.ToData(s)).SpecialPhase);
            // 前兆を持たないイベントに 4 が書いてあったら前ぶれへ。範囲外 (5 以上) は「なし」
            var c = Mid();
            LineSpecial.Start(c, "comet");
            var d = LineSave.ToData(c);
            d.specialPhase = 4;
            Assert.Equal(LineSpecialPhase.Notice, LineSave.FromData(d).SpecialPhase);
            d.specialPhase = 5;
            Assert.Equal(LineSpecialPhase.None, LineSave.FromData(d).SpecialPhase);
            // 前兆の残りが 0 以下なら前兆の秒数に戻す
            var e = Mid();
            LineSpecial.Start(e, "eclipse");
            var de = LineSave.ToData(e);
            de.specialLeft = 0;
            var r = LineSave.FromData(de);
            Assert.Equal(LineSpecialPhase.Omen, r.SpecialPhase);
            Assert.Equal(6, r.SpecialLeft, 6);
        }

        [Fact]
        public void Freeze_BlocksMerges_AndDebrisFillsFreeSlots()
        {
            var s = Mid();
            string st = s.Layout.Stages[0].Id;
            s.Units[st] = new List<int> { 1, 1 };
            Assert.True(LineShop.CanMerge(s, st));
            LineSpecial.Start(s, "freeze");
            SkipOmen(s);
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
        public void Debris_ClearingGivesCredits_AndFreesTheSlot()
        {
            var d = Mid();
            LineSpecial.Start(d, "debris");
            int n = LineSpecial.DebrisLeft(d);
            Assert.True(n >= 2);
            int free = LineSpecial.FreeSlots(d);
            double cr = d.Credits, one = LineSpecial.DebrisCredits(d);
            Assert.Equal(System.Math.Max(10, System.Math.Round(d.ShipNeed * 0.003 / 10) * 10), one, 6);
            Assert.Equal(one, LineSpecial.DebrisClear(d), 6);
            Assert.Equal(cr + one, d.Credits, 6);
            Assert.Equal(n - 1, LineSpecial.DebrisLeft(d));
            Assert.Equal(free + 1, LineSpecial.FreeSlots(d));
            Assert.True(LineSpecial.IsActive(d, "debris"));
            for (int i = 1; i < n; i++) LineSpecial.DebrisClear(d);
            Assert.Equal(cr + one * n, d.Credits, 6);
            Assert.Equal(LineSpecialPhase.None, d.SpecialPhase); // 全部片付けたら終わる
            Assert.Contains($"+{one * n:0} Cr", d.LastResult);
            Assert.Equal(0, LineSpecial.DebrisClear(d)); // 終わったあとは何も起きない
        }

        [Fact]
        public void Signal_IsTheOnlyGameThatKeepsTheFactoryRunning()
        {
            foreach (var def in LineSpecial.All)
                Assert.Equal(def.Id == "signal", LineSpecial.FactoryRunsDuringGame(def.Id));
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
            SkipOmen(s);
            LineSpecial.Start(s, "aurora");
            SkipOmen(s);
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
            SkipOmen(s);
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
            // 前兆 6 秒のあとで効く (Issue #358。変更前は Start ですぐ SongNext が立った)
            Assert.Equal(LineSpecialPhase.Notice, t.SpecialPhase);
            Assert.Equal(LineSpecial.SongNoticeSeconds, t.SpecialLeft, 6);
            Assert.False(t.SongNext);
            LineSpecial.Advance(t, 5.9);
            Assert.False(t.SongNext);
            LineSpecial.Advance(t, 0.2);
            Assert.True(t.SongNext);
            Assert.Equal(LineSpecialPhase.None, t.SpecialPhase);
            LineStore.Open(t);
            Assert.False(t.SongNext);
            Assert.All(t.Offers.Where(o => o.Kind == LineOfferKind.Unit), o => Assert.True(o.Rarity >= 1));
        }

        [Fact]
        public void Pirate_ChestGivesBothABoostAndAnItem()
        {
            for (int seed = 1; seed <= 20; seed++)
            {
                var s = Mid();
                s.RunSeed = seed;
                LineSpecial.Start(s, "pirate");
                int items = LineItems.TotalCount(s);
                string r = LineSpecial.PirateOpen(s);
                Assert.NotNull(r);
                Assert.Equal(60, s.Boosts["chest"], 6); // 効果アイテム: 全工程 +30% 60 秒
                Assert.Equal(items + 1, LineItems.TotalCount(s)); // 入手アイテム (消費アイテム) も 1 つ
                Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
            }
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
        public void Raid_AlwaysFights_LosingCostsAQuarter_WinningDropsCredits()
        {
            // 通行料を払って逃げる選択は無い: 「あとで」も時間切れも迎え撃つ (ミニゲームが開く。Issue #109 の答え)
            var s = Mid();
            LineSpecial.Start(s, "raid");
            double cr = s.Credits;
            LineSpecial.Dismiss(s);
            Assert.True(LineSpecial.IsOpen(s));
            Assert.Equal(cr, s.Credits, 6);

            var t = Mid();
            LineSpecial.Start(t, "raid");
            cr = t.Credits;
            for (int i = 0; i < 9; i++) LineSpecial.Advance(t, 1);
            Assert.True(LineSpecial.IsOpen(t));
            Assert.Equal("raid", t.SpecialId);
            Assert.Equal(cr, t.Credits, 6);
            LineSpecial.RaidResult(t, false, 4); // 破られた
            Assert.Equal(cr - System.Math.Floor(cr * 0.25), t.Credits, 6);

            var w = Opened("raid");
            cr = w.Credits;
            LineSpecial.RaidResult(w, true, 12);
            Assert.True(w.Credits > cr);
        }

        [Fact]
        public void Blackhole_FailWithoutInfo_TakesThePieceNearestTheCore()
        {
            // Issue #292: 吸われた台を知らせないときは、盤の核 (中心) に一番近い設備をうしなう (変更前: 目印の工程の一番低い台)
            var s = Opened("blackhole");
            var victim = LineSpecial.BlackholeVictimPiece(s);
            Assert.NotNull(victim);
            double d = LineSpecial.CoreDistance(s.Board, victim);
            foreach (var p in s.Board.Pieces) Assert.True(LineSpecial.CoreDistance(s.Board, p) >= d - 1e-9);
            int pieces = s.Board.Pieces.Count, units = s.Units.Values.Sum(l => l.Count);
            int lost = LineSpecial.BlackholeResult(s, false);
            Assert.Equal(victim.Equipment.Unit, lost);
            Assert.Null(s.Board.Find(victim.Id));
            Assert.Equal(pieces - 1, s.Board.Pieces.Count);
            Assert.Equal(units - 1, s.Units.Values.Sum(l => l.Count));

            var ok = Opened("blackhole");
            pieces = ok.Board.Pieces.Count;
            Assert.Equal(-1, LineSpecial.BlackholeResult(ok, true));
            Assert.Equal(pieces, ok.Board.Pieces.Count);
        }

        [Fact]
        public void Blackhole_CoreTieBreak_LowerLvThenLowerRarityThenLowerId()
        {
            var s = Mid();
            s.Board.Clear();
            foreach (var st in s.Layout.Stages) s.Units[st.Id].Clear();
            // 盤の中心 (6×7 の核は (2.5, 3)) をはさんで同じ距離の 2 台 (どちらも一番近いマスまで 1.5): Lv の低いほうが吸われる
            var a = LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 3);
            var b = LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 2);
            int ia = s.Board.Place(a, 0, 3, 0), ib = s.Board.Place(b, 4, 3, 0);
            s.Units["Mine"].AddRange(new[] { 3, 2 });
            Assert.Equal(ib, LineSpecial.BlackholeVictimPiece(s).Id);
            // 同じ Lv なら Id の小さいほう
            s.Board.Replace(ib, LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 3));
            s.Units["Mine"].Clear(); s.Units["Mine"].AddRange(new[] { 3, 3 });
            Assert.Equal(ia, LineSpecial.BlackholeVictimPiece(s).Id);
        }

        [Fact]
        public void Blackhole_FailTakesThePieceById_EvenWhenTheSameLvExistsTwice()
        {
            // Issue #292: 吸われた設備を Id で指す。同じ工程・同じ Lv の台が複数あっても、吸われた 1 台だけをうしなう
            var s = Opened("blackhole");
            s.Board.Clear();
            foreach (var st in s.Layout.Stages) s.Units[st.Id].Clear();
            int near = s.Board.Place(LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 2), 2, 3, 0);
            int far = s.Board.Place(LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 2), 0, 0, 0);
            s.Units["Mine"].AddRange(new[] { 2, 2 });
            Assert.Equal(2, LineSpecial.BlackholeResult(s, false, "Mine", 2, far));
            Assert.NotNull(s.Board.Find(near));
            Assert.Null(s.Board.Find(far));
            Assert.Single(s.Units["Mine"]);
        }

        [Fact]
        public void Blackhole_VictimWhoIsBoosted_EndsTheBoost()
        {
            var s = Mid();
            LineSpecial.Start(s, "blackhole");
            var piece = s.Board.Pieces.First(p => LineAdjacency.IsActive(s, p));
            string stage = s.Layout.Stages.First(d => d.Kind == piece.Equipment.Kind).Id;
            s.BoostStage = stage; s.BoostPieceId = piece.Id; s.BoostLeft = 20;
            LineSpecial.Accept(s);
            LineSpecial.BlackholeResult(s, false, null, 0, piece.Id);
            Assert.False(LineFacilityBoost.Active(s));
        }

        [Fact]
        public void Blackhole_FailTakesTheUnitTheMinigameLost()
        {
            // Issue #272: ミニゲームで吸われた台 (工程・Lv) をうしなう。台数が一番多い工程でなくてもよい
            var s = Opened("blackhole");
            string target = LineSpecial.BlackholeTarget(s);
            string other = s.Layout.Stages.Select(d => d.Id).First(id => id != target);
            s.Units[other] = new List<int> { 3, LineUnit.Make(2, 1), 2, 1 };
            int lost = LineSpecial.BlackholeResult(s, false, other, 2);
            Assert.Equal(2, lost); // 同じ Lv2 ならレア度の低い台
            Assert.Equal(new[] { LineUnit.Make(2, 1), 3, 1 }, s.Units[other].OrderByDescending(u => u).ToArray()); // 残りはレアの Lv2・Lv3・Lv1
            var name = s.Layout.Get(other).Name;
            Assert.Equal($"吸い込まれた…… {name}の Lv2 をうしなった (盤のマスが空いた)", s.LastResult);
            Assert.Equal(2, s.SpecialScore, 6);
            Assert.Equal(LineSpecialPhase.None, s.SpecialPhase);
        }

        [Fact]
        public void Blackhole_VictimPicksTheNearestLv_AndFallsBackToTheCore()
        {
            var s = Opened("blackhole");
            string target = LineSpecial.BlackholeTarget(s);
            string other = s.Layout.Stages.Select(d => d.Id).First(id => id != target);
            s.Units[other] = new List<int> { 5, 3 };
            // 無い Lv4 → 同じだけ離れた Lv5 と Lv3 のうち低い Lv3
            Assert.True(LineSpecial.BlackholeVictim(s, other, 4, out var st, out int u));
            Assert.Equal(other, st);
            Assert.Equal(3, u);
            // Lv0 以下 → その工程の一番低い台
            Assert.True(LineSpecial.BlackholeVictim(s, other, 0, out st, out u));
            Assert.Equal(3, u);
            // 工程が無い・空 → 盤の核に一番近い台 (Issue #292。変更前は前ぶれの目印の一番低い台)
            var core = LineSpecial.BlackholeVictimPiece(s);
            Assert.True(LineSpecial.BlackholeVictim(s, null, 0, out st, out u));
            Assert.Equal(core.Equipment.Unit, u);
            Assert.Equal(core.Equipment.Kind, s.Layout.Get(st).Kind);
            Assert.True(LineSpecial.BlackholeVictim(s, "no-such-stage", 3, out st, out u));
            Assert.Equal(core.Equipment.Unit, u);
        }

        [Fact]
        public void Chest_RareEquipment_GoesToTheHand_ThenBecomesCreditsWhenTheHandIsFull()
        {
            // Issue #292: 置き場所が無いとき → 手持ちへ → 手持ちも満杯なら売値ぶんの Cr に換える
            var s = Mid();
            string stage = s.Layout.Stages[0].Id;
            var shape = LineShape.Domino;
            // 盤を埋める (置き場所を無くす)
            for (int y = 0; y < s.Board.Rows; y++) for (int x = 0; x < s.Board.Cols; x++) s.Board.Block(x, y, 9);
            Assert.Equal(LineBoardOps.GrantResult.Hand, LineBoardOps.GrantTo(s, stage, shape, LineUnit.Make(1, 1)));
            Assert.Single(s.Hand);
            while (s.Hand.Count < LineDefs.HandCap) s.Hand.Add(LineEquipment.FromUnit(LineKind.Mine, shape, 1));
            double cr = s.Credits;
            var eq = LineEquipment.FromUnit(s.Layout.Get(stage).Kind, shape, LineUnit.Make(1, 1));
            Assert.Equal(LineBoardOps.GrantResult.Credits, LineBoardOps.GrantTo(s, stage, shape, LineUnit.Make(1, 1)));
            Assert.Equal(LineDefs.HandCap, s.Hand.Count); // 上限を超えて持たない
            Assert.Equal(cr + LineBoardOps.SellValue(s, eq), s.Credits, 6);
        }

        [Fact]
        public void Blackhole_AfterTheNotice_WaitsForThePlayer_NothingIsLost()
        {
            // Issue #272: 前ぶれの 5 秒が過ぎても自動では失敗しない。札で「設備を守る」(Accept) を押すまで待つ
            var s = Mid();
            LineSpecial.Start(s, "blackhole");
            string target = LineSpecial.BlackholeTarget(s);
            int n = LineShop.Count(s, target);
            for (int i = 0; i < 60; i++) LineSpecial.Advance(s, 1); // 1 分たっても
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.Equal("blackhole", s.SpecialId);
            Assert.Equal(0, s.SpecialLeft, 6);
            Assert.Equal(n, LineShop.Count(s, target));
            Assert.True(LineSpecial.Accept(s)); // 押したらミニゲームへ
            Assert.Equal(LineSpecialPhase.Open, s.SpecialPhase);
        }

        [Fact]
        public void Blackhole_WaitingForThePlayer_SurvivesSaveAndLoad()
        {
            var s = Mid();
            LineSpecial.Start(s, "blackhole");
            for (int i = 0; i < 10; i++) LineSpecial.Advance(s, 1);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(LineSpecialPhase.Notice, back.SpecialPhase);
            Assert.Equal(0, back.SpecialLeft, 6); // 読み直しても前ぶれを数え直さない (ほかのイベントは 5 秒に戻す)
            Assert.True(LineSpecial.Accept(back));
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
            Assert.Single(s.Hand); // 買うと手持ちへ (#280)
            LineBoardOps.AutoPlaceHand(s);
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

        // ---- 闇市の専用演出 (Issue #271): 前兆・逆手の段・止まる残り秒 ----

        [Fact]
        public void BlackMarket_OmenIsSixSeconds_AndTheOtherOmensAreTheKnownOnes()
        {
            Assert.Equal(6, LineSpecial.BlackmarketOmen);
            Assert.Equal(6, LineSpecial.Find("blackmarket").Omen);
            Assert.Equal(24, LineSpecial.Find("blackmarket").Notice); // 前ぶれ 24 秒は今までどおり
            Assert.Equal(new[] { "aurora", "blackmarket", "convoy", "eclipse", "freeze", "quake", "warp" }, LineSpecial.All.Where(d => d.Omen > 0).Select(d => d.Id).OrderBy(x => x)); // 共通の前兆 (#384 の3) の4つが加わった
        }

        [Fact]
        public void BlackMarket_Omen_IsAPhase_ThenStartsTheNoticeWithTheFullTime()
        {
            // 前兆は日食と同じ段階 (SpecialPhase.Omen)。Start が前兆から始め、終わったら前ぶれ (24 秒) へ
            var s = Mid(1);
            LineSpecial.Start(s, "blackmarket");
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.True(LineSpecial.IsOmen(s));
            Assert.Equal("blackmarket", s.SpecialId);
            Assert.Equal(6, s.SpecialLeft, 6);
            Assert.False(LineSpecial.Advance(s, 4));
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.Equal(2, s.SpecialLeft, 6);
            Assert.True(LineSpecial.Advance(s, 2)); // 前兆が終わった = 前ぶれが始まった
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.Equal("blackmarket", s.SpecialId);
            Assert.Equal(24, s.SpecialLeft, 6);
            Assert.False(LineSpecial.IsOmen(s));
        }

        [Fact]
        public void BlackMarket_Omen_IsSaved_AsTheOmenPhase()
        {
            var s = Mid(1);
            LineSpecial.Start(s, "blackmarket");
            s.SpecialLeft = 3;
            var d = LineSave.ToData(s);
            Assert.Equal((int)LineSpecialPhase.Omen, d.specialPhase);
            var r = LineSave.FromData(d);
            Assert.Equal(LineSpecialPhase.Omen, r.SpecialPhase);
            Assert.Equal("blackmarket", r.SpecialId);
            Assert.Equal(3, r.SpecialLeft, 6);
        }

        [Fact]
        public void BlackMarket_ReversalLevel_IsOneForTwoOfTheSameTag_TwoForThree()
        {
            Assert.Equal(0, LineSpecial.ReversalLevel(new string[0]));
            Assert.Equal(0, LineSpecial.ReversalLevel(new[] { "bm_crane", "bm_fan", "bm_press" })); // 違う困りごと
            Assert.Equal(1, LineSpecial.ReversalLevel(new[] { "bm_crane", "bm_crane" }));
            Assert.Equal(1, LineSpecial.ReversalLevel(new[] { "bm_crane", "bm_fan", "bm_crane" }));
            Assert.Equal(2, LineSpecial.ReversalLevel(new[] { "bm_crane", "bm_crane", "bm_crane" }));
            // 先頭から count 個だけ数える (据え付けの演出で、1 つずつ当たるたびに段が上がる)
            var all = new[] { "bm_crane", "bm_crane", "bm_crane" };
            Assert.Equal(0, LineSpecial.ReversalLevel(all, 1));
            Assert.Equal(1, LineSpecial.ReversalLevel(all, 2));
            Assert.Equal(2, LineSpecial.ReversalLevel(all, 3));
            var s = Mid(1);
            s.Black.AddRange(all);
            Assert.Equal(2, LineSpecial.ReversalLevel(s));
            Assert.True(LineSpecial.HasReversal(s, "故障", 3)); // 効き目の側と同じ数え方
        }

        private static LineState DrillOn(out long stoppedSlot, out long runSlot)
        {
            var s = Mid(1);
            s.Black.Add("bm_drill");
            s.BlackStage = s.Layout.Stages[1].Id;
            stoppedSlot = -1; runSlot = -1;
            // 止まる 10 秒枠を探す (止まる確率 20%。枠ごとに決まった乱数)
            for (long k = 1; k < 400 && (stoppedSlot < 0 || runSlot < 0); k++)
            {
                s.PlaySeconds = k * 10 + 1;
                if (LineSpecial.BlackStopLeft(s) > 0) { if (stoppedSlot < 0) stoppedSlot = k; }
                else if (runSlot < 0) runSlot = k;
            }
            return s;
        }

        [Fact]
        public void BlackMarket_StopLeft_CountsDownTheStoppedTenSecondSlot()
        {
            var s = DrillOn(out long stopped, out long run);
            Assert.True(stopped > 0 && run > 0);
            s.PlaySeconds = stopped * 10 + 1;
            Assert.Equal(9, LineSpecial.BlackStopLeft(s), 6);
            s.PlaySeconds = stopped * 10 + 7.5;
            Assert.Equal(2.5, LineSpecial.BlackStopLeft(s), 6);
            // 速さの側 (SpeedMultiplier) と同じ答え: 止まっている間は置いた工程が 0
            Assert.Equal(0, LineSpecial.SpeedMultiplier(s, s.BlackStage), 6);
            s.PlaySeconds = run * 10 + 1;
            Assert.Equal(0, LineSpecial.BlackStopLeft(s), 6);
            Assert.True(LineSpecial.SpeedMultiplier(s, s.BlackStage) > 0);
        }

        [Fact]
        public void BlackMarket_StopLeft_IsZeroWithoutAStoppingGood_OrWithTheGamblingReversal()
        {
            var s = Mid(1);
            s.BlackStage = s.Layout.Stages[1].Id;
            s.Black.Add("bm_crane");
            for (int k = 1; k < 60; k++) { s.PlaySeconds = k * 10 + 1; Assert.Equal(0, LineSpecial.BlackStopLeft(s), 6); }
            Assert.Equal(0, LineSpecial.BlackStopLeft(null), 6);
            // くじ引き炉 3 つ = 博打の逆手で、止まる確率が 0 に
            var t = Mid(1);
            t.BlackStage = t.Layout.Stages[1].Id;
            t.Black.AddRange(new[] { "bm_lottery", "bm_lottery", "bm_lottery" });
            for (int k = 1; k < 60; k++) { t.PlaySeconds = k * 10 + 1; Assert.Equal(0, LineSpecial.BlackStopLeft(t), 6); }
        }

        [Fact]
        public void BlackMarket_BoostLeft_IsTheRestOfTheEightSecondsAfterAStop_OnlyWithTheStopReversal()
        {
            var s = Mid(1);
            s.BlackStage = s.Layout.Stages[1].Id;
            s.Black.AddRange(new[] { "bm_drill", "bm_drill" }); // 停止 2 つ = 逆手 I
            long after = -1;
            for (long k = 2; k < 400 && after < 0; k++)
            {
                s.PlaySeconds = (k - 1) * 10 + 1;
                bool prevStopped = LineSpecial.BlackStopLeft(s) > 0;
                s.PlaySeconds = k * 10 + 1;
                if (prevStopped && LineSpecial.BlackStopLeft(s) <= 0) after = k;
            }
            Assert.True(after > 0);
            s.PlaySeconds = after * 10 + 1;
            Assert.Equal(7, LineSpecial.BlackBoostLeft(s), 6);
            double boosted = LineSpecial.SpeedMultiplier(s, s.BlackStage);
            s.PlaySeconds = after * 10 + 8.5;
            Assert.Equal(3, boosted / LineSpecial.SpeedMultiplier(s, s.BlackStage), 6); // 画面の「×3」と速さの側が同じ
            s.PlaySeconds = after * 10 + 8.5;
            Assert.Equal(0, LineSpecial.BlackBoostLeft(s), 6); // 8 秒を過ぎたら終わり
            // 逆手がなければ出ない
            s.Black.RemoveAt(1);
            s.PlaySeconds = after * 10 + 1;
            Assert.Equal(0, LineSpecial.BlackBoostLeft(s), 6);
        }
    }
}

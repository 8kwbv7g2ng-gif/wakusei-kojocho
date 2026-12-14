using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>施設ブースト (1 ラウンド 1 回・ミニゲームクリアで設備 1 台 ×3・30 秒)。</summary>
    public class LineFacilityBoostTests
    {
        private static LineState Mid(int planet = 1)
        {
            var s = LineDemo.MidGame(planet);
            s.Boosts.Clear();
            s.Offers.Clear();
            return s;
        }

        private static string StageWithUnits(LineState s, int min = 1)
            => s.Units.First(kv => kv.Value.Count >= min).Key;

        [Theory]
        [InlineData(0, 1)]
        [InlineData(1, 1)]
        [InlineData(2, 2)]
        [InlineData(3, 2)]
        [InlineData(4, 3)]
        [InlineData(7, 4)]
        [InlineData(8, 5)]
        [InlineData(20, 5)]
        public void LevelFollowsPlanet(int planet, int level)
            => Assert.Equal(level, LineFacilityBoost.LevelOf(planet));

        [Fact]
        public void EveryGameHasParamsForEveryLevel_HarderUp()
        {
            foreach (var g in LineFacilityBoost.Games)
            {
                Assert.True(LineFacilityBoost.IsGame(g));
                Assert.False(string.IsNullOrEmpty(LineFacilityBoost.GameName(g)));
                Assert.False(string.IsNullOrEmpty(LineFacilityBoost.GameHowTo(g)));
                for (int lv = 1; lv <= 5; lv++)
                {
                    var p = LineFacilityBoost.ParamsOf(g, lv);
                    Assert.Equal(g, p.Game);
                    Assert.Equal(lv, p.Level);
                    Assert.True(p.Time > 0);
                    Assert.False(string.IsNullOrEmpty(LineFacilityBoost.ParamsText(p)));
                }
            }
            Assert.True(LineFacilityBoost.ParamsOf("weld", 5).Zone < LineFacilityBoost.ParamsOf("weld", 1).Zone);
            Assert.True(LineFacilityBoost.ParamsOf("seq", 5).Steps > LineFacilityBoost.ParamsOf("seq", 1).Steps);
            Assert.True(LineFacilityBoost.ParamsOf("catch", 5).Need > LineFacilityBoost.ParamsOf("catch", 1).Need);
            Assert.False(LineFacilityBoost.IsGame("nope"));
        }

        [Fact]
        public void OncePerRound_ComesBackAfterShop()
        {
            var s = Mid();
            string st = StageWithUnits(s);
            Assert.True(LineFacilityBoost.CanStart(s));
            string g = LineFacilityBoost.Begin(s, st, 0);
            Assert.True(LineFacilityBoost.IsGame(g));
            Assert.False(LineFacilityBoost.CanStart(s));
            Assert.Null(LineFacilityBoost.Begin(s, st, 0));
            LineFacilityBoost.Finish(s, false);
            Assert.False(LineFacilityBoost.CanStart(s)); // 失敗してもこのラウンドは終わり
            s.ShopVisits++; // 次のラウンド
            Assert.True(LineFacilityBoost.CanStart(s));
        }

        [Fact]
        public void CannotStartWhileShopOpenOrShipDone()
        {
            var s = Mid();
            double earned = s.Earned;
            s.Earned = s.ShipNeed;
            Assert.False(LineFacilityBoost.CanStart(s));
            s.Earned = earned;
            s.OxygenLeft = 0;
            Assert.False(LineFacilityBoost.CanStart(s));
            Assert.False(LineFacilityBoost.CanPick(Mid(), "no_such_stage", 0));
            Assert.False(LineFacilityBoost.CanPick(Mid(), StageWithUnits(Mid()), 999));
        }

        [Fact]
        public void GameMatchesTheFacility()
        {
            // Issue #188: 設備の種類で決まる (採掘 = 鉱石えらび、精錬 = 温度、加工 = 溶接、組立 = 配線、出荷 = 手順)
            Assert.Equal("catch", LineFacilityBoost.GameFor(FacilityKind.Miner));
            Assert.Equal("press", LineFacilityBoost.GameFor(FacilityKind.Smelter));
            Assert.Equal("weld", LineFacilityBoost.GameFor(FacilityKind.Processor));
            Assert.Equal("wire", LineFacilityBoost.GameFor(FacilityKind.Assembler));
            Assert.Equal("seq", LineFacilityBoost.GameFor(FacilityKind.Port));
            var s = Mid();
            foreach (var kv in s.Units.Where(kv => kv.Value.Count > 0).ToList())
            {
                var t = Mid();
                string g = LineFacilityBoost.Begin(t, kv.Key, 0);
                Assert.Equal(LineFacilityBoost.GameFor(LineScreen.Machine(t.Layout.Get(kv.Key))), g);
                Assert.Equal(g, t.BoostLastGame);
            }
            // 同じ設備ならラウンドが変わっても同じミニゲーム
            string st = StageWithUnits(s);
            string first = LineFacilityBoost.Begin(s, st, 0);
            LineFacilityBoost.Finish(s, false);
            s.ShopVisits++;
            Assert.Equal(first, LineFacilityBoost.Begin(s, st, 0));
            Assert.Null(LineFacilityBoost.GameForStage(s, "no_such_stage"));
        }

        [Fact]
        public void Level1IsHarderThanBefore()
        {
            // Issue #188「簡単すぎる」: Lv1 を前の Lv2〜3 くらいに
            Assert.True(LineFacilityBoost.ParamsOf("weld", 1).Hits >= 2);
            Assert.True(LineFacilityBoost.ParamsOf("weld", 1).Zone <= 0.16 + 1e-9);
            Assert.True(LineFacilityBoost.ParamsOf("wire", 1).Pairs >= 4);
            Assert.True(LineFacilityBoost.ParamsOf("press", 1).Bands >= 2);
            Assert.True(LineFacilityBoost.ParamsOf("seq", 1).Steps >= 4);
            Assert.True(LineFacilityBoost.ParamsOf("catch", 1).Need >= 7);
            for (int lv = 1; lv <= 5; lv++)
            {
                var seq = LineFacilityBoost.ParamsOf("seq", lv);
                Assert.Contains(seq.Keys, new[] { 4, 6, 9 }); // 画面のスイッチの並び
                Assert.InRange(LineFacilityBoost.ParamsOf("catch", lv).Decoys, 1, 3); // 画面の石は 4 種
            }
        }

        [Fact]
        public void Clear_TriplesOneUnit_For30Seconds()
        {
            var s = Mid();
            string st = StageWithUnits(s);
            var units = s.Units[st];
            double before = LineSim.Capacity(s, st);
            double share = before / units.Count; // 目安。厳密には 1 台ぶんを計算する
            int pick = units.Count - 1;
            var solo = s.Clone();
            solo.Units[st] = new System.Collections.Generic.List<int> { units[pick] };
            double one = LineSim.Capacity(solo, st);

            LineFacilityBoost.Begin(s, st, pick);
            Assert.True(LineFacilityBoost.Finish(s, true));
            Assert.True(LineFacilityBoost.Active(s));
            Assert.Equal(pick, LineFacilityBoost.ActiveIndex(s, st));
            Assert.Equal(before + 2 * one, LineSim.Capacity(s, st), 6);
            Assert.Equal(before, LineSim.Capacity(s, st, momentary: false), 6); // 見通し (ならし) には入れない
            Assert.True(share > 0);

            LineFacilityBoost.Tick(s, 29);
            Assert.True(LineFacilityBoost.Active(s));
            LineFacilityBoost.Tick(s, 1.5);
            Assert.False(LineFacilityBoost.Active(s));
            Assert.Equal(before, LineSim.Capacity(s, st), 6);
        }

        [Fact]
        public void Fail_GivesNothing()
        {
            var s = Mid();
            string st = StageWithUnits(s);
            double before = LineSim.Capacity(s, st);
            LineFacilityBoost.Begin(s, st, 0);
            Assert.False(LineFacilityBoost.Finish(s, false));
            Assert.False(LineFacilityBoost.Active(s));
            Assert.Equal(before, LineSim.Capacity(s, st), 6);
        }

        [Fact]
        public void BoostMovesToMergedUnit()
        {
            var s = Mid();
            string st = StageWithUnits(s);
            s.Units[st] = new System.Collections.Generic.List<int> { LineUnit.Make(1, 0), LineUnit.Make(1, 0) };
            LineFacilityBoost.Begin(s, st, 0);
            LineFacilityBoost.Finish(s, true);
            int up = LineShop.TryMerge(s, st, 1);
            Assert.True(up >= 2);
            Assert.True(LineFacilityBoost.Active(s));
            Assert.Equal(0, LineFacilityBoost.ActiveIndex(s, st));
            Assert.Equal(s.Units[st][0], s.BoostUnit);
        }

        [Fact]
        public void SaveRoundTrip_KeepsBoostAndRound()
        {
            var s = Mid();
            string st = StageWithUnits(s);
            LineFacilityBoost.Begin(s, st, 0);
            LineFacilityBoost.Finish(s, true);
            LineFacilityBoost.Tick(s, 10);
            var b = LineSave.FromData(LineSave.ToData(s));
            Assert.True(LineFacilityBoost.Active(b));
            Assert.Equal(st, b.BoostStage);
            Assert.Equal(s.BoostUnit, b.BoostUnit);
            Assert.Equal(20, b.BoostLeft, 3);
            Assert.True(LineFacilityBoost.UsedThisRound(b));
            Assert.Equal(s.BoostLastGame, b.BoostLastGame);
        }

        [Fact]
        public void EffectsRowShowsWhileActive()
        {
            var s = Mid();
            string st = StageWithUnits(s);
            Assert.DoesNotContain(LineEffects.Active(s), r => r.Key == "facboost");
            LineFacilityBoost.Begin(s, st, 0);
            LineFacilityBoost.Finish(s, true);
            var row = LineEffects.Active(s).Single(r => r.Key == "facboost");
            Assert.Equal("×3", row.Badge);
            Assert.Equal(LineFacilityBoost.Seconds, row.Total, 6);
        }
    }
}

using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核の実績: 達成すると開拓データ (◈1〜25) がもらえる。セーブの枠ごとに持つ。</summary>
    public class LineAchievementsTests
    {
        [Fact]
        public void ListIsWellFormed()
        {
            Assert.Equal(LineAchievements.All.Count, LineAchievements.All.Select(a => a.Id).Distinct().Count());
            Assert.All(LineAchievements.All, a => Assert.InRange(a.Reward, 1, 25));
            Assert.Contains(LineAchievements.All, a => a.Reward == 25);
            Assert.All(LineAchievements.All, a => Assert.False(string.IsNullOrEmpty(a.Condition)));
            Assert.Empty(LineAchievements.Check(null));
        }

        [Fact]
        public void NewGameHasNothing_AndFirstMergeGivesData()
        {
            var s = LineState.NewGame();
            Assert.Empty(LineAchievements.Check(s));
            s.Units["Mine"].Add(1);
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            var got = LineAchievements.Check(s);
            Assert.Equal(new[] { "ach_merge1" }, got.Select(a => a.Id));
            Assert.Equal(1, s.Frontier);
            Assert.Equal(1, s.FrontierEarned);
            Assert.Empty(LineAchievements.Check(s)); // 2回はもらえない
            Assert.False(LineFrontier.Unlocked(s)); // 貯まるだけで、ツリーは脱出・酸素切れのあとに開く
        }

        [Fact]
        public void TiersRaritiesAndPlanetsUnlock()
        {
            var s = LineState.NewGame(8);
            s.Units["Mine"].Add(LineUnit.Make(10, 3));
            s.FullCount = 1;
            var ids = LineAchievements.Check(s).Select(a => a.Id).ToList();
            foreach (var id in new[] { "ach_planet3", "ach_lap1", "ach_planet6", "ach_lap2", "ach_tier5", "ach_tier8", "ach_tier10",
                                       "ach_rare", "ach_epic", "ach_legend", "ach_fullline" })
                Assert.Contains(id, ids);
            Assert.DoesNotContain("ach_planet12", ids);
            Assert.DoesNotContain("ach_spare", ids); // 脱出の仕方は脱出のときだけ
        }

        [Fact]
        public void EscapeStyleIsJudgedAtTheEscape()
        {
            var s = LineState.NewGame(0);
            s.Earned = s.ShipNeed * 4;
            s.OxygenLeft = 400;
            var n = LineEscape.Escape(s);
            Assert.True(LineAchievements.Has(n, "ach_spare"));
            Assert.True(LineAchievements.Has(n, "ach_over4"));
            Assert.False(LineAchievements.Has(n, "ach_close"));
            Assert.Equal(LineEscape.EscapeTotal(s) + 3 + 5, n.Frontier);
        }

        [Fact]
        public void CloseEscapeNeedsTheShipFinishedLate_NotJustWaitingAfterIt()
        {
            // Issue #185: 完成のあとも酸素が減る。早く完成させて 0:10 まで待っても取れない
            var s = LineState.NewGame(0);
            s.Earned = s.ShipNeed;
            s.CompleteOxygen = 300; // 残り 5:00 で完成
            s.OxygenLeft = 5;
            Assert.False(LineAchievements.Has(LineEscape.Escape(s), "ach_close"));
            var t = LineState.NewGame(0);
            t.Earned = t.ShipNeed;
            t.CompleteOxygen = 8; // 残り 0:08 で完成
            t.OxygenLeft = 2;
            Assert.True(LineAchievements.Has(LineEscape.Escape(t), "ach_close"));
        }

        [Fact]
        public void CompleteOxygenIsRecordedWhenTheShipFinishes_AndSurvivesSaving()
        {
            var s = LineState.NewGame(0);
            Assert.Equal(-1, s.CompleteOxygen);
            s.Earned = s.ShipNeed - 1;
            s.OxygenLeft = 123;
            for (int i = 0; i < 2000 && !s.ShipComplete; i++) LineSim.Tick(s, 0.1);
            if (s.ShipComplete) Assert.True(s.CompleteOxygen > 0 || s.OxygenLeft == 123);
            s.CompleteOxygen = 42;
            Assert.Equal(42, LineSave.FromData(LineSave.ToData(s)).CompleteOxygen);
            s.CompleteOxygen = -1;
            Assert.Equal(-1, LineSave.FromData(LineSave.ToData(s)).CompleteOxygen);
        }

        [Fact]
        public void MergesCountAcrossPlanetsAndGameOver()
        {
            var s = LineState.NewGame(0);
            s.Merges = 150;
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Equal(150, n.PastMerges);
            n.Merges = 49;
            n.OxygenLeft = 0;
            var r = LineRun.Abandon(LineOxygen.GameOver(n), 1);
            Assert.Equal(199, LineAchievements.TotalMerges(r));
            r.Merges = 1;
            Assert.Contains(LineAchievements.Check(r), a => a.Id == "ach_merges200");
        }

        [Fact]
        public void SaveRoundTripsAchievements()
        {
            var s = LineState.NewGame(3);
            LineAchievements.Check(s);
            s.PastMerges = 12;
            s.PlanetRetries = 2;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(s.Achievements.OrderBy(x => x), back.Achievements.OrderBy(x => x));
            Assert.Equal(12, back.PastMerges);
            Assert.Equal(2, back.PlanetRetries);
            var d = LineSave.ToData(s);
            d.achievements.Add("nope");
            Assert.DoesNotContain("nope", LineSave.FromData(d).Achievements);
            var (done, total) = LineAchievements.Count(back);
            Assert.Equal(s.Achievements.Count, done);
            Assert.Equal(LineAchievements.All.Count, total);
        }

        [Fact]
        public void ListMatchesSharedDecisions_24Achievements_146Data()
        {
            // docs/shared-decisions.md: 実績24件・合計◈146 (#293。Issue 本文の 25件・148 は #225 の前の数)
            Assert.Equal(24, LineAchievements.All.Count);
            Assert.Equal(146, LineAchievements.All.Sum(a => a.Reward));
        }

        [Fact]
        public void FirstMergeText_SaysSameShapeAndKind()
        {
            Assert.Equal("同じ形・同じ種類の設備を2台マージする", LineAchievements.Find("ach_merge1").Condition);
        }

        [Fact]
        public void CodexAchievementUsesTwelveSlots_AndStaysOnceDone()
        {
            Assert.Equal(12, LineCodex.Total);
            var s = LineState.NewGame();
            foreach (var k in LineCodex.Kinds)
                for (int r = 1; r <= LineUnit.MaxRarity; r++) s.Codex.Add(LineCodex.Key(k, r));
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_codex"); // 12枠で達成 (15枠のままなら届かない)
            Assert.Equal((12, 12), LineAchievements.Find("ach_codex").Progress(s));
            s.Codex.Clear(); // 図鑑が減っても、達成済みは取り消さない
            Assert.Empty(LineAchievements.Check(s));
            Assert.True(LineAchievements.Has(s, "ach_codex"));
        }

        [Fact]
        public void LegacySaveKeepsAchievementsMergesAndCodex()
        {
            // 版9の旧セーブ (#289の移行) でも、達成済みの実績・通算マージ数・図鑑は失われない
            var d = new LineSaveData { version = 9, planet = 2, bestTier = 4, merges = 30, pastMerges = 180 };
            d.achievements.AddRange(new[] { "ach_merge1", "ach_codex" });
            d.codex.AddRange(new[] { "Miner:1", "Smelter:2", "Port:3" });
            var s = LineSave.FromData(d);
            Assert.True(LineAchievements.Has(s, "ach_merge1"));
            Assert.True(LineAchievements.Has(s, "ach_codex")); // 図鑑が 2 枠でも取り消さない
            Assert.Equal(210, LineAchievements.TotalMerges(s));
            Assert.Contains("Miner:1", s.Codex);
            Assert.Contains("Smelter:2", s.Codex);
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_merges200");
        }

        [Fact]
        public void FrontierLevelsUnlock()
        {
            var s = LineState.NewGame(1);
            s.Escapes = 1;
            s.Frontier = 1e9;
            foreach (var n in LineFrontier.Nodes.Where(n => n.Requires == null && !n.Planned))
                while (LineFrontier.TryBuy(s, n.Id)) { }
            Assert.True(LineFrontier.LevelsBought(s) >= 10);
            s.FrontierTree[LineFrontier.Hull] = 10;
            s.FrontierTree[LineFrontier.Sale2] = 5;
            Assert.True(LineFrontier.LevelsBought(s) >= 20);
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_frontier20");
        }
    }
}

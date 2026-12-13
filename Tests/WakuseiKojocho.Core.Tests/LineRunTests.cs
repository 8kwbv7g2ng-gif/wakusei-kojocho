using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>ランの区切り (設定の「いまのランをやめる」・タイトルの「消して新しく発進」)。</summary>
    public class LineRunTests
    {
        private static LineState Played()
        {
            var s = LineState.NewGame(2);
            s.Frontier = 12;
            s.FrontierEarned = 30;
            s.FrontierTree[LineFrontier.Nodes[0].Id] = 1;
            s.Achievements.Add(LineAchievements.All[0].Id);
            s.Codex.Add("x");
            s.Escapes = 2;
            s.Retries = 3;
            s.Merges = 5;
            s.PastMerges = 7;
            s.PlaySeconds = 100;
            s.Credits = 9999;
            s.BestPlanet = 4;
            s.Protocols["p"] = 1;
            return s;
        }

        [Fact]
        public void AbandonStartsAtPlanetZeroWithoutPoints()
        {
            var s = Played();
            var n = LineRun.Abandon(s, 77);
            Assert.Equal(0, n.Planet);
            Assert.Equal(12, n.Frontier);       // 開拓ポイントはもらえない (増えない)
            Assert.Equal(30, n.FrontierEarned);
            Assert.Equal(1, n.FrontierTree[LineFrontier.Nodes[0].Id]);
            Assert.Contains(LineAchievements.All[0].Id, n.Achievements);
            Assert.Contains("x", n.Codex);
            Assert.Equal(2, n.Escapes);
            Assert.Equal(3, n.Retries);
            Assert.Equal(12, n.PastMerges);
            Assert.Equal(100, n.PastPlaySeconds);
            Assert.Equal(4, n.BestPlanet);
            Assert.Empty(n.Protocols);
            Assert.Equal(77, n.RunSeed);
            Assert.True(n.Credits < 9999);
            Assert.Equal(2, s.Planet); // 元は変えない
        }

        [Fact]
        public void FarthestKeepsTheBestPlanet()
        {
            var s = LineState.NewGame(3);
            Assert.Equal(3, LineRun.Farthest(s));
            s.BestPlanet = 5;
            Assert.Equal(5, LineRun.Farthest(s));
            var back = LineSave.FromData(LineSave.ToData(s, 0));
            Assert.Equal(5, LineRun.Farthest(back));
        }

        [Fact]
        public void RecordsCountTreeAndAchievements()
        {
            var r = LineRun.Records(Played());
            Assert.Equal(12, r.Points);
            Assert.Equal(1, r.TreeLevels);
            Assert.True(r.TreeTotal > 100);
            Assert.Equal(1, r.Achievements);
            Assert.Equal(LineAchievements.All.Count, r.AchievementTotal);
            Assert.Equal(4, r.Farthest);
        }
        [Fact]
        public void RunOverSurvivesSaveAndNewRunClearsIt()
        {
            var s = Played();
            s.RunOver = true;
            var back = LineSave.FromData(LineSave.ToData(s, 0));
            Assert.True(back.RunOver);
            Assert.False(LineRun.Abandon(back, 1).RunOver);
            Assert.True(s.Clone().RunOver);
        }

        [Fact]
        public void NewRunShowsTutorialOnlyWhenNotFinishedOrAskedAgain()
        {
            var fresh = LineRun.Abandon(null, 5);
            Assert.True(LineTutorial.Active(LineTutorial.OnNewRun(false, LineTutorial.Undecided, fresh)));
            Assert.Equal(LineTutorial.Done, LineTutorial.OnNewRun(false, LineTutorial.Done, fresh));
            Assert.Equal(LineTutorial.Skipped, LineTutorial.OnNewRun(false, LineTutorial.Skipped, fresh));
            Assert.True(LineTutorial.Active(LineTutorial.OnNewRun(true, LineTutorial.Done, fresh)));
            Assert.True(LineTutorial.Active(LineTutorial.OnNewRun(true, LineTutorial.Skipped, fresh)));
        }
    }
}

using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核の最初の案内 (Issue #72) の手順の進み方。</summary>
    public class LineTutorialTests
    {
        [Fact]
        public void TargetIsCheapestStage_MineOnPlanet0()
        {
            Assert.Equal("Mine", LineTutorial.TargetStage(LineState.NewGame()));
        }

        [Fact]
        public void FreshGameStartsAtBuy_ExistingSaveNeverShows()
        {
            var s = LineState.NewGame();
            Assert.True(LineTutorial.IsFresh(s));
            Assert.Equal(LineTutorial.Buy, LineTutorial.Initial(LineTutorial.Undecided, s));

            s.Credits = 1000;
            Assert.True(LineShop.TryBuy(s, "Smelt"));
            Assert.False(LineTutorial.IsFresh(s));
            Assert.Equal(LineTutorial.Done, LineTutorial.Initial(LineTutorial.Undecided, s));
        }

        [Fact]
        public void SkippedOrDoneStaysOff()
        {
            var s = LineState.NewGame();
            Assert.Equal(LineTutorial.Skipped, LineTutorial.Initial(LineTutorial.Skipped, s));
            Assert.Equal(LineTutorial.Done, LineTutorial.Initial(LineTutorial.Done, s));
            Assert.False(LineTutorial.Active(LineTutorial.Skipped));
            Assert.False(LineTutorial.Active(LineTutorial.Done));
        }

        [Fact]
        public void BuyThenMergeAdvances()
        {
            var s = LineState.NewGame();
            Assert.Equal(LineTutorial.Buy, LineTutorial.Advance(LineTutorial.Buy, s));
            s.Credits = 1000;
            Assert.True(LineShop.TryBuy(s, "Mine"));
            Assert.Equal(LineTutorial.Merge, LineTutorial.Advance(LineTutorial.Buy, s));
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(LineTutorial.Bottleneck, LineTutorial.Advance(LineTutorial.Merge, s));
            // 3〜5 は状態では進まない (画面の「次へ」・スキルツリー)
            Assert.Equal(LineTutorial.Bottleneck, LineTutorial.Advance(LineTutorial.Bottleneck, s));
        }

        [Fact]
        public void ResumesFromSavedStep_SkipsWhatIsAlreadyDone()
        {
            var s = LineState.NewGame();
            s.Credits = 1000;
            LineShop.TryBuy(s, "Mine");
            // 手順1の途中で閉じて、そのあと買ってあった → 手順2から
            Assert.Equal(LineTutorial.Merge, LineTutorial.Initial(LineTutorial.Buy, s));
            // 手順4の途中で閉じた → 手順4から (状態が進んでいても)
            Assert.Equal(LineTutorial.Tree, LineTutorial.Initial(LineTutorial.Tree, s));
        }

        [Fact]
        public void FirstUnitIsAffordableSoon_WithoutChangingBalance()
        {
            // 始めはお金 0。採掘の1台目が買えるまでの時間 (案内は「たまるまで待つ」と出す)。長すぎないこと
            var s = LineState.NewGame();
            double t = 0;
            while (!LineShop.CanBuy(s, "Mine") && t < 120) { LineSim.Tick(s, 0.5); t += 0.5; }
            Assert.True(t < 60, $"採掘の1台目まで {t} 秒");
        }

        [Fact]
        public void TextIsOneShortLinePerStep()
        {
            var s = LineState.NewGame();
            for (int step = LineTutorial.Buy; step <= LineTutorial.Ship; step++)
            {
                string t = LineTutorial.Text(step, s);
                Assert.False(string.IsNullOrEmpty(t));
                Assert.DoesNotContain("\n", t);
                Assert.True(t.Length <= 40, $"{step}: {t}");
            }
            Assert.Contains("たまるまで", LineTutorial.Text(LineTutorial.Buy, s));
            s.Credits = 1000;
            Assert.DoesNotContain("たまるまで", LineTutorial.Text(LineTutorial.Buy, s));
        }
    }
}

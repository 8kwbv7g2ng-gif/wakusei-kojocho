using WakuseiKojocho.Core;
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
        public void StartCreditsBuyTwoOfTheTargetStageWithoutWaiting()
        {
            // 始めのお金で、案内の工程 (一番安い工程) を待たずに2台買える (Issue #72 の判断)
            var s = LineState.NewGame();
            string stage = LineTutorial.TargetStage(s);
            Assert.True(LineShop.TryBuy(s, stage));
            Assert.True(LineShop.TryBuy(s, stage));
            Assert.True(s.Credits >= -1e-9);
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
            // 設備はショップでだけ買える (Issue #89): 閉じている間は次のショップまでの秒数、開いたらカードを買う
            Assert.Contains($"{LineStore.FirstIn:0}秒", LineTutorial.Text(LineTutorial.Buy, s));
            LineStore.Open(s);
            Assert.Contains("ショップで「採掘」", LineTutorial.Text(LineTutorial.Buy, s));
            Assert.True(LineTutorial.Text(LineTutorial.Buy, s).Length <= 40);
        }

        [Fact]
        public void NewGameFromTitleAlwaysStartsAtStep1_EvenAfterDoneOrSkipped()
        {
            // 「はじめから」は案内を終えた・スキップしたことがあっても毎回手順1から (Issue #75)
            foreach (int saved in new[] { LineTutorial.Undecided, LineTutorial.Done, LineTutorial.Skipped, LineTutorial.Tree })
                Assert.Equal(LineTutorial.Buy, LineTutorial.OnStart(true, saved, LineState.NewGame()));
        }

        [Fact]
        public void ContinueShowsOnlyAnUnfinishedTutorial()
        {
            // 「続きから」は出さない。そのデータで途中だった案内だけ続きから
            var fresh = LineState.NewGame();
            Assert.Equal(LineTutorial.Done, LineTutorial.OnStart(false, LineTutorial.Undecided, fresh));
            Assert.Equal(LineTutorial.Done, LineTutorial.OnStart(false, LineTutorial.Done, fresh));
            Assert.Equal(LineTutorial.Skipped, LineTutorial.OnStart(false, LineTutorial.Skipped, fresh));
            Assert.Equal(LineTutorial.Tree, LineTutorial.OnStart(false, LineTutorial.Tree, fresh));
        }

        [Fact]
        public void SlotSummaryOfLine_ShowsPlanetAndShipCompletion()
        {
            var s = LineState.NewGame();
            s.Shipped = s.Layout.ShipRequirement * 0.45;
            var sum = SlotSummary.OfLine(2, s, 0);
            Assert.True(sum.HasData && sum.Readable);
            Assert.Equal("スロット2　惑星0 プロメテウス　船の完成度 45%", sum.Headline());
            Assert.False(SlotSummary.OfLine(1, null, 0).Readable);
        }
    }
}

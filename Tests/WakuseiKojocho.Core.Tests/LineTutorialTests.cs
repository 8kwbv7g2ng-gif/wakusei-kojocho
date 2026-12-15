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

        /// <summary>着陸プロトコルのカードが出ている始めたばかりのデータ。</summary>
        private static LineState Landing()
        {
            var s = LineState.NewGame();
            LineProtocols.Deal(s);
            Assert.True(LineProtocols.IsPicking(s));
            return s;
        }

        [Fact]
        public void FreshGameStartsAtProtocol_ExistingSaveNeverShows()
        {
            var s = Landing();
            Assert.True(LineTutorial.IsFresh(s));
            Assert.Equal(LineTutorial.Protocol, LineTutorial.Initial(LineTutorial.Undecided, s));
            // プロトコルを選び終えていればショップから
            Assert.True(LineProtocols.Pick(s, 0));
            Assert.Equal(LineTutorial.Shop, LineTutorial.Initial(LineTutorial.Undecided, s));

            s.Credits = 1000;
            Assert.True(LineShop.TryBuy(s, "Smelt"));
            Assert.False(LineTutorial.IsFresh(s));
            Assert.Equal(LineTutorial.Done, LineTutorial.Initial(LineTutorial.Undecided, s));
        }

        [Fact]
        public void SkippedOrDoneStaysOff()
        {
            var s = Landing();
            Assert.Equal(LineTutorial.Skipped, LineTutorial.Initial(LineTutorial.Skipped, s));
            Assert.Equal(LineTutorial.Done, LineTutorial.Initial(LineTutorial.Done, s));
            Assert.False(LineTutorial.Active(LineTutorial.Skipped));
            Assert.False(LineTutorial.Active(LineTutorial.Done));
            Assert.Equal(9, LineTutorial.StepCount);
            for (int i = LineTutorial.Protocol; i <= LineTutorial.Special; i++) Assert.True(LineTutorial.Active(i));
        }

        [Fact]
        public void ProtocolThenShopThenMergeAdvanceByState()
        {
            var s = Landing();
            Assert.Equal(LineTutorial.Protocol, LineTutorial.Advance(LineTutorial.Protocol, s));
            Assert.True(LineProtocols.Pick(s, 0));
            Assert.Equal(LineTutorial.Shop, LineTutorial.Advance(LineTutorial.Protocol, s));

            // 案内のためにショップを開く。目標の工程のカードがあり、買うまで閉じられない
            LineTutorial.OpenShop(s);
            Assert.True(LineStore.IsOpen(s));
            var o = LineTutorial.TargetOffer(s);
            Assert.NotNull(o);
            Assert.False(LineTutorial.CanCloseShop(s));
            Assert.True(LineStore.TryBuy(s, s.Offers.IndexOf(o)));
            Assert.True(LineTutorial.Bought(s)); // 買った台は手持ちにある (#280)
            Assert.True(LineTutorial.CanCloseShop(s));
            // 開いている間はショップの手順のまま。閉じたら Cr へ
            Assert.Equal(LineTutorial.Shop, LineTutorial.Advance(LineTutorial.Shop, s));
            LineStore.Close(s);
            LineTutorial.ShopClosed(s);
            Assert.Equal(LineTutorial.Credits, LineTutorial.Advance(LineTutorial.Shop, s));
            // 3 は状態では進まない (次へ)
            Assert.Equal(LineTutorial.Credits, LineTutorial.Advance(LineTutorial.Credits, s));

            LineBoardOps.AutoPlaceHand(s); // 買った台を盤に置く (#280)
            Assert.True(LineTutorial.CanMerge(s));
            Assert.Equal(LineTutorial.Merge, LineTutorial.Advance(LineTutorial.Merge, s));
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(LineTutorial.Boost, LineTutorial.Advance(LineTutorial.Merge, s));
            // 5〜9 は「次へ」。見せない障害・災害 (7・8) は最後の手順へ (Issue #167)
            for (int i = LineTutorial.Boost; i <= LineTutorial.Special; i++)
                Assert.Equal(LineTutorial.Shown(i) ? i : LineTutorial.Special, LineTutorial.Advance(i, s));
        }

        [Fact]
        public void TutorialShopIsExtra_FirstShopStillComesOnTime()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            double first = LineStore.FirstShopLeft(s);
            LineTutorial.OpenShop(s);
            LineStore.Close(s);
            LineTutorial.ShopClosed(s);
            Assert.Equal(0, s.ShopVisits);
            Assert.Equal(s.OxygenLeft - first, LineStore.SecondsLeft(s), 6);
        }

        [Fact]
        public void ShopCanCloseWhenTargetCannotBeBought()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            LineTutorial.OpenShop(s);
            s.Credits = 0;
            Assert.True(LineTutorial.CanCloseShop(s));
        }

        [Fact]
        public void ResumesFromSavedStep_SkipsWhatIsAlreadyDone()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            s.Credits = 1000;
            LineShop.TryBuy(s, "Mine");
            LineBoardOps.AutoPlaceHand(s);
            // 手順2の途中で閉じて、そのあと買ってあった → 手順3から
            Assert.Equal(LineTutorial.Credits, LineTutorial.Initial(LineTutorial.Shop, s));
            // 酸素の手順の途中で閉じた → そこから
            Assert.Equal(LineTutorial.Oxygen, LineTutorial.Initial(LineTutorial.Oxygen, s));
            // 見せなくなった障害・災害の手順の途中で閉じていた → 最後の手順から (Issue #167)
            Assert.Equal(LineTutorial.Special, LineTutorial.Initial(LineTutorial.Fault, s));
            Assert.Equal(LineTutorial.Special, LineTutorial.Initial(LineTutorial.Weather, s));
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
        public void SampleFaultComesAndGoesWithoutTouchingTheSchedule()
        {
            var s = Landing();
            double next = s.FaultNextAt;
            int count = s.FaultCount;
            LineTutorial.ShowFault(s);
            Assert.True(LineEvents.HasFault(s));
            Assert.Equal("Smelt", s.FaultStage);
            Assert.Equal(LineTutorial.SampleFaultSeconds, s.FaultLeft, 6);
            LineTutorial.HideFault(s);
            Assert.False(LineEvents.HasFault(s));
            Assert.Equal(next, s.FaultNextAt, 6);
            Assert.Equal(count, s.FaultCount);
        }

        [Fact]
        public void SampleWeatherIsSandstormAndNotSaved()
        {
            var s = Landing();
            Assert.Equal(LineWeather.Clear, LineEvents.Weather(s));
            LineTutorial.ShowWeather(s, true);
            Assert.Equal(LineWeather.Sandstorm, LineEvents.Weather(s));
            Assert.Equal(LineTutorial.SampleWeatherSeconds, LineEvents.WeatherSecondsLeft(s), 6);
            Assert.True(LineEvents.WeatherHits(s, "Mine"));
            Assert.Equal(LineWeather.Clear, LineEvents.Weather(LineSave.FromData(LineSave.ToData(s))));
            LineTutorial.ShowWeather(s, false);
            Assert.Equal(LineWeather.Clear, LineEvents.Weather(s));
        }

        [Fact]
        public void TextFollowsTheMock()
        {
            var s = Landing();
            for (int step = LineTutorial.Protocol; step <= LineTutorial.Special; step++)
            {
                var t = LineTutorial.Text(step, s);
                Assert.False(string.IsNullOrEmpty(t.Title));
                Assert.False(string.IsNullOrEmpty(t.Body));
                Assert.DoesNotContain("\n", t.Body);
                Assert.True(t.Body.Length <= 60, $"{step}: {t.Body}");
                // 案内をもう一度見るときは全部「次へ」
                Assert.Null(LineTutorial.Text(step, s, replay: true).Action);
            }
            Assert.Equal("着陸プロトコル", LineTutorial.Text(LineTutorial.Protocol, s).Title);
            Assert.NotNull(LineTutorial.Text(LineTutorial.Protocol, s).Action);
            LineProtocols.Pick(s, 0);
            LineTutorial.OpenShop(s);
            Assert.Contains("1 分ごと", LineTutorial.Text(LineTutorial.Shop, s).Body);
            Assert.Contains("「採掘」", LineTutorial.Text(LineTutorial.Shop, s).Action);
            Assert.Null(LineTutorial.Text(LineTutorial.Credits, s).Action);
            Assert.Contains("酸素", LineTutorial.Text(LineTutorial.Oxygen, s).Body);
            var boost = LineTutorial.Text(LineTutorial.Boost, s);
            Assert.Equal("施設ブースト", boost.Title);
            Assert.Contains("1 分のラウンドで 1 回", boost.Body);
            Assert.Contains("ミニゲーム", boost.Body);
            Assert.Contains("1 台が 30 秒間 ×3", boost.Body);
            Assert.Null(boost.Action);
            Assert.Contains("特殊イベント", LineTutorial.Text(LineTutorial.Special, s).Body);
            Assert.Contains("はじめる", LineTutorial.NextLabel(LineTutorial.Special, false));
            Assert.Equal("次へ", LineTutorial.NextLabel(LineTutorial.Fault, false));
            // Issue #167: 手順3 でラインのつながりと律速を見せる
            Assert.Equal("ラインと律速", LineTutorial.Text(LineTutorial.Credits, s).Title);
            Assert.Contains("律速", LineTutorial.Text(LineTutorial.Credits, s).Body);
            Assert.Contains("Cr", LineTutorial.Text(LineTutorial.Credits, s).Body);
        }

        [Fact]
        public void FaultAndWeatherStepsAreNotShown()
        {
            // Issue #167: 障害・災害は起きたときにトーストで説明が出るので、案内では見せない (7 手順)
            Assert.False(LineTutorial.Shown(LineTutorial.Fault));
            Assert.False(LineTutorial.Shown(LineTutorial.Weather));
            Assert.Equal(LineTutorial.Special, LineTutorial.NextStep(LineTutorial.Oxygen));
            Assert.Equal(LineTutorial.Done, LineTutorial.NextStep(LineTutorial.Special));
            Assert.Equal(LineTutorial.Credits, LineTutorial.NextStep(LineTutorial.Shop));
            int shown = 0;
            for (int i = LineTutorial.Protocol; i <= LineTutorial.Special; i++) if (LineTutorial.Shown(i)) shown++;
            Assert.Equal(LineTutorial.ShownCount, shown);
            Assert.Equal(1, LineTutorial.DisplayIndex(LineTutorial.Protocol));
            Assert.Equal(6, LineTutorial.DisplayIndex(LineTutorial.Oxygen));
            Assert.Equal(LineTutorial.ShownCount, LineTutorial.DisplayIndex(LineTutorial.Special));
        }

        [Fact]
        public void NewGameFromTitleAlwaysStartsAtStep1_EvenAfterDoneOrSkipped()
        {
            // 「はじめから」は案内を終えた・スキップしたことがあっても毎回手順1から (Issue #75)
            foreach (int saved in new[] { LineTutorial.Undecided, LineTutorial.Done, LineTutorial.Skipped, LineTutorial.Fault })
                Assert.Equal(LineTutorial.Protocol, LineTutorial.OnStart(true, saved, Landing()));
        }

        [Fact]
        public void ContinueShowsOnlyAnUnfinishedTutorial()
        {
            // 「続きから」は出さない。そのデータで途中だった案内だけ続きから
            var fresh = Landing();
            Assert.Equal(LineTutorial.Done, LineTutorial.OnStart(false, LineTutorial.Undecided, fresh));
            Assert.Equal(LineTutorial.Done, LineTutorial.OnStart(false, LineTutorial.Done, fresh));
            Assert.Equal(LineTutorial.Skipped, LineTutorial.OnStart(false, LineTutorial.Skipped, fresh));
            Assert.Equal(LineTutorial.Oxygen, LineTutorial.OnStart(false, LineTutorial.Oxygen, fresh));
            Assert.Equal(LineTutorial.Special, LineTutorial.OnStart(false, LineTutorial.Weather, fresh)); // 見せなくなった手順 (Issue #167)
        }

        [Fact]
        public void SlotSummaryOfLine_ShowsPlanetAndShipCompletion()
        {
            var s = LineState.NewGame();
            s.Earned = s.Layout.ShipRequirement * 0.45;
            var sum = SlotSummary.OfLine(2, s, 0);
            Assert.True(sum.HasData && sum.Readable);
            Assert.Equal("スロット2　惑星0 プロメテウス　船の完成度 45%", sum.Headline());
            Assert.False(SlotSummary.OfLine(1, null, 0).Readable);
        }

        [Fact]
        public void OldEightStepNumbersMoveOneBack_DoneAndSkippedStay()
        {
            Assert.Equal(LineTutorial.Undecided, LineTutorial.FromEightSteps(0));
            Assert.Equal(LineTutorial.Skipped, LineTutorial.FromEightSteps(-1));
            Assert.Equal(LineTutorial.Merge, LineTutorial.FromEightSteps(4));
            Assert.Equal(LineTutorial.Oxygen, LineTutorial.FromEightSteps(5));
            Assert.Equal(LineTutorial.Special, LineTutorial.FromEightSteps(8));
            Assert.Equal(LineTutorial.Done, LineTutorial.FromEightSteps(9)); // 終えた人に施設ブーストの手順は出さない
        }
    }
}

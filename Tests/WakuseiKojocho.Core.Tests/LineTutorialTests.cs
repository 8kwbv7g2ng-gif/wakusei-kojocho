using System.Collections.Generic;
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
            Assert.Equal(13, LineTutorial.StepCount);
            for (int i = LineTutorial.Protocol; i <= LineTutorial.Special; i++) Assert.True(LineTutorial.Active(i));
        }

        [Fact]
        public void ProtocolThenShopThenPuzzleThenMergeAdvanceByState()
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
            // 開いている間はショップの手順のまま。閉じたら「置く」へ
            Assert.Equal(LineTutorial.Shop, LineTutorial.Advance(LineTutorial.Shop, s));
            LineStore.Close(s);
            LineTutorial.ShopClosed(s);
            Assert.Equal(LineTutorial.Place, LineTutorial.Advance(LineTutorial.Shop, s));

            // 置く: 手持ちの設備を盤に置くまで (Issue #294)
            Assert.True(LineTutorial.CanPlace(s));
            Assert.False(LineTutorial.Placed(s));
            Assert.Equal(LineTutorial.Place, LineTutorial.Advance(LineTutorial.Place, s));
            LineBoardOps.AutoPlaceHand(s); // 買った台を盤に置く (#280)
            Assert.True(LineTutorial.Placed(s));
            Assert.Equal(LineTutorial.Rotate, LineTutorial.Advance(LineTutorial.Place, s));

            // 回す: 「回す」を押したら (画面が覚える rotated)
            Assert.Equal(LineTutorial.Rotate, LineTutorial.Advance(LineTutorial.Rotate, s));
            Assert.Equal(LineTutorial.Connect, LineTutorial.Advance(LineTutorial.Rotate, s, rotated: true));

            // つなぐ・隣接ボーナスは状態では進まない (条件が済むと「次へ」が出る)
            Assert.Equal(LineTutorial.Connect, LineTutorial.Advance(LineTutorial.Connect, s));
            Assert.Equal(LineTutorial.Adjacency, LineTutorial.Advance(LineTutorial.Adjacency, s));

            // マージ: 同じ形の 2 台 (案内のショップは形をそろえる)
            Assert.True(LineTutorial.CanMerge(s));
            Assert.Equal(LineTutorial.Merge, LineTutorial.Advance(LineTutorial.Merge, s));
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(LineTutorial.Credits, LineTutorial.Advance(LineTutorial.Merge, s));
            // 8 以降は「次へ」。見せない障害・災害は最後の手順へ (Issue #167)
            for (int i = LineTutorial.Credits; i <= LineTutorial.Special; i++)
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
            // 手順2の途中で閉じて、そのあと買って置いてあった → 「回す」から (置くは済んでいる。回したかは覚えていない)
            Assert.Equal(LineTutorial.Rotate, LineTutorial.Initial(LineTutorial.Shop, s));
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
            Assert.Equal(LineTutorial.Place, LineTutorial.NextStep(LineTutorial.Shop));
            int shown = 0;
            for (int i = LineTutorial.Protocol; i <= LineTutorial.Special; i++) if (LineTutorial.Shown(i)) shown++;
            Assert.Equal(LineTutorial.ShownCount, shown);
            Assert.Equal(1, LineTutorial.DisplayIndex(LineTutorial.Protocol));
            Assert.Equal(11, LineTutorial.ShownCount);
            Assert.Equal(10, LineTutorial.DisplayIndex(LineTutorial.Oxygen));
            Assert.Equal(7, LineTutorial.DisplayIndex(LineTutorial.Merge)); // 置く・回す・つなぐ・隣接 のあと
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
        public void OldEightStepNumbersAreReadAsTodaysSteps_DoneAndSkippedStay()
        {
            Assert.Equal(LineTutorial.Undecided, LineTutorial.FromEightSteps(0));
            Assert.Equal(LineTutorial.Skipped, LineTutorial.FromEightSteps(-1));
            Assert.Equal(LineTutorial.Shop, LineTutorial.FromEightSteps(2));
            Assert.Equal(LineTutorial.Place, LineTutorial.FromEightSteps(4)); // 8 手順のマージ → 置くから
            Assert.Equal(LineTutorial.Oxygen, LineTutorial.FromEightSteps(5)); // 8 手順の酸素 (9 手順では 6)
            Assert.Equal(LineTutorial.Special, LineTutorial.FromEightSteps(8));
            Assert.Equal(LineTutorial.Done, LineTutorial.FromEightSteps(9)); // 終えた人に施設ブーストの手順は出さない
        }

        /// <summary>パズル配置の 4 手順を足す前 (9 手順: 10 = 終わった) に端末へ覚えた番号を、今の番号へ読み替える (Issue #294)。</summary>
        [Fact]
        public void OldNineStepNumbersAreReadAsTodaysSteps_DoneAndSkippedStay()
        {
            Assert.Equal(LineTutorial.Undecided, LineTutorial.FromNineSteps(0));
            Assert.Equal(LineTutorial.Skipped, LineTutorial.FromNineSteps(-1));
            Assert.Equal(LineTutorial.Protocol, LineTutorial.FromNineSteps(1));
            Assert.Equal(LineTutorial.Shop, LineTutorial.FromNineSteps(2));
            // 途中だった 3 (Cr)・4 (マージ) は、新しい「置く」から (置き終えていれば Advance が状態で先へ進める)
            Assert.Equal(LineTutorial.Place, LineTutorial.FromNineSteps(3));
            Assert.Equal(LineTutorial.Place, LineTutorial.FromNineSteps(4));
            // 5 (施設ブースト) 〜 9 (特殊イベント) は同じ手順 (4 つ後ろ)
            Assert.Equal(LineTutorial.Boost, LineTutorial.FromNineSteps(5));
            Assert.Equal(LineTutorial.Oxygen, LineTutorial.FromNineSteps(6));
            Assert.Equal(LineTutorial.Fault, LineTutorial.FromNineSteps(7));
            Assert.Equal(LineTutorial.Weather, LineTutorial.FromNineSteps(8));
            Assert.Equal(LineTutorial.Special, LineTutorial.FromNineSteps(9));
            // 終えた (10) は終えたまま。新しい番号の Done (14) になる (読み替えたあとの 10 = 酸素 と混ざらない)
            Assert.Equal(LineTutorial.Done, LineTutorial.FromNineSteps(10));
            Assert.Equal(LineTutorial.Done, LineTutorial.FromNineSteps(11)); // 想定外の大きい値も終えた扱い (詰まらせない)
            // 読み替えた結果は、必ず今の手順か 0・終わった・スキップのどれか
            for (int v = -1; v <= 10; v++)
            {
                int n = LineTutorial.FromNineSteps(v);
                Assert.True(n == LineTutorial.Skipped || n == LineTutorial.Undecided || n == LineTutorial.Done || LineTutorial.Active(n), $"{v} → {n}");
            }
        }

        /// <summary>覚えていた手順を読み替えたあとも、画面を開けば状態に合う手順から続く (既存の端末データを壊さない)。</summary>
        [Fact]
        public void MigratedStepResumesBySavedState()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            s.Credits = 1000;
            LineShop.TryBuy(s, "Mine"); // 手持ちにある (まだ置いていない)
            // 9 手順のとき「マージ」(4) の途中で閉じた端末: 置いていなければ「置く」から
            Assert.Equal(LineTutorial.Place, LineTutorial.Initial(LineTutorial.FromNineSteps(4), s));
            LineBoardOps.AutoPlaceHand(s);
            // 置き終えていれば「回す」から
            Assert.Equal(LineTutorial.Rotate, LineTutorial.Initial(LineTutorial.FromNineSteps(4), s));
            // 終えた・スキップした端末は新しい手順を出さない
            Assert.Equal(LineTutorial.Done, LineTutorial.Initial(LineTutorial.FromNineSteps(10), s));
            Assert.Equal(LineTutorial.Skipped, LineTutorial.Initial(LineTutorial.FromNineSteps(-1), s));
        }

        /// <summary>始めたばかりのデータは、盤の初期配置 (各工程の Lv1 が 1 台ずつ・つながっている) で決まる (Issue #294)。</summary>
        [Fact]
        public void FreshMeansTheStartingBoard()
        {
            var s = LineState.NewGame();
            Assert.Equal(s.Layout.Stages.Count, s.Board.Pieces.Count);
            Assert.True(LineTutorial.IsFresh(s));
            Assert.True(LineTutorial.IsConnected(s)); // 始めからつながっている (つなぐの手順はこれを見せる)

            // 手持ちに設備がある (もらった) → 始めたばかりではない
            var withHand = LineState.NewGame();
            withHand.Hand.Add(LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 1));
            Assert.False(LineTutorial.IsFresh(withHand));

            // 台数だけ合っていても、盤に余分な設備がある (置き直した・もらって置いた) → 始めたばかりではない
            var extra = LineState.NewGame();
            Assert.True(extra.Board.FirstPlacement(LineShape.Domino, out var at));
            extra.Board.Place(LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 1), at.X, at.Y, at.Rotation);
            Assert.False(LineTutorial.IsFresh(extra));

            // 盤の設備を動かして工程が切れた → 始めたばかりではない
            var broken = LineState.NewGame();
            var smelt = FirstPieceOf(broken, LineKind.Smelt);
            Assert.NotNull(smelt);
            MoveAway(broken, smelt);
            Assert.NotNull(LineAdjacency.FirstBreak(broken));
            Assert.False(LineTutorial.IsFresh(broken));

            // Units だけ書き換えた (盤に置いていない) データも、始めたばかりではない
            var noBoard = LineState.NewGame();
            noBoard.Board.Clear();
            Assert.False(LineTutorial.IsFresh(noBoard));
        }

        /// <summary>どの惑星の工場でも、始めたばかりのデータは「始めたばかり」で、案内が出る (盤の初期配置の定義が惑星で崩れない)。</summary>
        [Fact]
        public void EveryPlanetStartsFresh()
        {
            for (int planet = 0; planet < 8; planet++)
            {
                var s = LineState.NewGame(planet);
                Assert.True(LineTutorial.IsFresh(s), $"惑星 {planet}");
            }
        }

        /// <summary>案内のショップは、買う設備の形を盤にある案内の設備の形にそろえる (同じ形でないとマージできないため。仮)。</summary>
        [Fact]
        public void TutorialShopMatchesTheShapeOnTheBoard()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            var mine = FirstPieceOf(s, LineKind.Mine);
            Assert.NotNull(mine);
            LineTutorial.OpenShop(s);
            Assert.Equal(mine.Equipment.Shape, s.TutorialShape);
            for (int i = 0; i < s.Offers.Count; i++)
                if (s.Offers[i].IsUnit) Assert.Equal(mine.Equipment.Shape, LineBoardOps.OfferShape(s, i));
            // 買った設備も同じ形 → 置けば同じ形の 2 台になりマージできる
            Assert.True(LineStore.TryBuy(s, s.Offers.IndexOf(LineTutorial.TargetOffer(s))));
            Assert.Equal(mine.Equipment.Shape, s.Hand[0].Shape);
            LineStore.Close(s);
            LineTutorial.ShopClosed(s);
            Assert.Null(s.TutorialShape); // 閉じたら解く
            LineBoardOps.AutoPlaceHand(s);
            Assert.True(LineTutorial.CanMerge(s));
        }

        /// <summary>形のそろえは、ショップが開いているあいだだけ効く (閉じたあとにほかの道すじの形を変えない)。</summary>
        [Fact]
        public void TutorialShapeLockOnlyWorksWhileTheShopIsOpen()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            var expected = new LineShape[12];
            for (int i = 0; i < expected.Length; i++) expected[i] = LineBoardOps.ShapeFor(s, i * 7 + 1, i);
            s.TutorialShape = LineShape.I4;
            Assert.False(LineStore.IsOpen(s));
            for (int i = 0; i < expected.Length; i++) Assert.Equal(expected[i], LineBoardOps.ShapeFor(s, i * 7 + 1, i));
            // 複製しても引き継ぐ (開いているあいだだけ効くことは変わらない)
            Assert.Equal(LineShape.I4, s.Clone().TutorialShape);
        }

        /// <summary>置く・回す・つなぐ・隣接の手順は、条件が済むまで「やってみること」を出し、済むと「次へ」に変わる。</summary>
        [Fact]
        public void PuzzleStepsAskUntilTheirConditionIsDone()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            LineTutorial.OpenShop(s);
            Assert.True(LineStore.TryBuy(s, s.Offers.IndexOf(LineTutorial.TargetOffer(s))));
            LineStore.Close(s);
            LineTutorial.ShopClosed(s);

            // 置く: 手持ちがあるあいだは「置いてみよう」。置いたら「次へ」(Advance が進める)
            Assert.NotNull(LineTutorial.Text(LineTutorial.Place, s).Action);
            Assert.Null(LineTutorial.Text(LineTutorial.Place, s, replay: true).Action);
            LineBoardOps.AutoPlaceHand(s);
            Assert.Null(LineTutorial.Text(LineTutorial.Place, s).Action);

            // 回す: 向きが 2 つ以上ある形 (ドミノ) なら「回してみよう」
            Assert.True(LineTutorial.CanRotate(s));
            Assert.NotNull(LineTutorial.Text(LineTutorial.Rotate, s).Action);
            Assert.Null(LineTutorial.Text(LineTutorial.Rotate, s, replay: true).Action);

            // つなぐ: つながっていれば「次へ」。切れていれば、切れている工程を挙げて「つなごう」
            Assert.True(LineTutorial.IsConnected(s));
            Assert.Null(LineTutorial.Text(LineTutorial.Connect, s).Action);
            var smelt = FirstPieceOf(s, LineKind.Smelt);
            MoveAway(s, smelt);
            Assert.False(LineTutorial.IsConnected(s));
            var cut = LineTutorial.Text(LineTutorial.Connect, s);
            Assert.NotNull(cut.Action);
            Assert.Contains("切れている", cut.Action);
            Assert.Contains("精錬", cut.Action);
            Assert.Null(LineTutorial.Text(LineTutorial.Connect, s, replay: true).Action);
            Assert.Contains("採掘 → 精錬", LineTutorial.Text(LineTutorial.Connect, s).Body);

            // 隣接ボーナス: 目標の工程の 2 台が離れていれば「くっつけてみよう」。接すれば「次へ」
            var mines = PiecesOf(s, LineKind.Mine);
            Assert.Equal(2, mines.Count);
            Assert.True(LineTutorial.CanTouch(s));
            Assert.True(MoveApart(s, mines[1], mines[0]));
            Assert.False(LineTutorial.HasTouchingPair(s));
            Assert.NotNull(LineTutorial.Text(LineTutorial.Adjacency, s).Action);
            Assert.True(MoveNextTo(s, mines[1], mines[0]));
            Assert.True(LineTutorial.HasTouchingPair(s));
            Assert.Null(LineTutorial.Text(LineTutorial.Adjacency, s).Action);
            Assert.Null(LineTutorial.Text(LineTutorial.Adjacency, s, replay: true).Action);
            var body = LineTutorial.Text(LineTutorial.Adjacency, s).Body;
            Assert.Contains("+10%", body);
            Assert.Contains("+30%", body);
        }

        /// <summary>条件を満たせない (置ける設備が無い・接する相手が無い・マージできない) ときは「次へ」で進める (詰まらせない)。</summary>
        [Fact]
        public void PuzzleStepsNeverTrapThePlayer()
        {
            var s = Landing();
            LineProtocols.Pick(s, 0);
            // 何も買っていない: 置く設備が無い・接する 2 台が無い・マージする組が無い → 全部「次へ」
            Assert.False(LineTutorial.CanPlace(s));
            Assert.Null(LineTutorial.Text(LineTutorial.Place, s).Action);
            Assert.False(LineTutorial.CanTouch(s));
            Assert.Null(LineTutorial.Text(LineTutorial.Adjacency, s).Action);
            Assert.False(LineTutorial.CanMerge(s));
            Assert.Null(LineTutorial.Text(LineTutorial.Merge, s).Action);
            Assert.False(LineTutorial.Placed(s));
        }

        /// <summary>マージの手順の文は「同じ形・同じ種類の設備を 2 台」で、形が違う 2 台ではマージの「やってみること」を出さない。</summary>
        [Fact]
        public void MergeStepNeedsTheSameShape()
        {
            var s = Landing();
            Assert.Contains("同じ形・同じ種類の設備を 2 台", LineTutorial.Text(LineTutorial.Merge, s).Body);
            LineProtocols.Pick(s, 0);
            // 形の違う 2 台 (ドミノ + 3 マスの I 字): Lv は同じでもマージできないので、押せない「やってみること」は出さない
            s.Units["Mine"].Add(1);
            Assert.True(s.Board.FirstPlacement(LineShape.I3, out var i3));
            Assert.NotEqual(0, s.Board.Place(LineEquipment.FromUnit(LineKind.Mine, LineShape.I3, 1), i3.X, i3.Y, i3.Rotation));
            Assert.Equal(2, PiecesOf(s, LineKind.Mine).Count);
            Assert.False(LineTutorial.CanMerge(s));
            Assert.Null(LineTutorial.Text(LineTutorial.Merge, s).Action);
            // 同じ形ならできる
            var t = Landing();
            t.Units["Mine"].Add(1);
            Assert.True(t.Board.FirstPlacement(LineShape.Domino, out var at));
            t.Board.Place(LineEquipment.FromUnit(LineKind.Mine, LineShape.Domino, 1), at.X, at.Y, at.Rotation);
            Assert.True(LineTutorial.CanMerge(t));
            Assert.NotNull(LineTutorial.Text(LineTutorial.Merge, t).Action);
            Assert.Null(LineTutorial.Text(LineTutorial.Merge, t, replay: true).Action);
        }

        // ---- 盤を組む小道具 ----

        private static LinePiece FirstPieceOf(LineState s, LineKind kind)
        {
            foreach (var p in s.Board.Pieces) if (p.Equipment.Kind == kind) return p;
            return null;
        }

        private static List<LinePiece> PiecesOf(LineState s, LineKind kind)
        {
            var list = new List<LinePiece>();
            foreach (var p in s.Board.Pieces) if (p.Equipment.Kind == kind) list.Add(p);
            return list;
        }

        /// <summary>設備を盤の一番後ろの置ける場所へ動かす (ほかの設備から離す)。</summary>
        private static void MoveAway(LineState s, LinePiece piece)
        {
            var all = s.Board.Placements(piece.Equipment.Shape, piece.Id);
            Assert.NotEmpty(all);
            var last = all[all.Count - 1];
            Assert.True(LineBoardOps.TryReposition(s, piece.Id, last.X, last.Y, last.Rotation));
        }

        /// <summary>piece を other から離れた場所へ動かす (接している置き場所は避ける)。動かせたか。</summary>
        private static bool MoveApart(LineState s, LinePiece piece, LinePiece other)
        {
            var all = s.Board.Placements(piece.Equipment.Shape, piece.Id);
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var pl = all[i];
                if (!LineBoardOps.TryReposition(s, piece.Id, pl.X, pl.Y, pl.Rotation)) continue;
                var now = s.Board.Find(piece.Id);
                if (!LineAdjacency.Touches(now, s.Board.Find(other.Id))) return true;
            }
            return false;
        }

        /// <summary>piece を other に辺で接する場所へ動かす。動かせたか。</summary>
        private static bool MoveNextTo(LineState s, LinePiece piece, LinePiece other)
        {
            var all = s.Board.Placements(piece.Equipment.Shape, piece.Id);
            foreach (var pl in all)
            {
                if (!LineBoardOps.TryReposition(s, piece.Id, pl.X, pl.Y, pl.Rotation)) continue;
                if (LineAdjacency.Touches(s.Board.Find(piece.Id), s.Board.Find(other.Id))) return true;
            }
            return false;
        }
    }
}

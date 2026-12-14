using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>酸素タイマー (Issue #80)。</summary>
    public class LineOxygenTests
    {
        [Fact]
        public void NewPlanetStartsWithTenMinutes_AndTicksDownOnlyWhilePlaying()
        {
            var s = LineState.NewGame(0);
            Assert.Equal(600, s.OxygenLeft);
            LineOxygen.Tick(s, 10, paused: false);
            Assert.Equal(590, s.OxygenLeft);
            LineOxygen.Tick(s, 10, paused: true); // 買い物の画面を開いている間は止まる
            Assert.Equal(590, s.OxygenLeft);
        }

        [Fact]
        public void RunningOutIsReported_AndStopsAtZero()
        {
            var s = LineState.NewGame(0);
            s.OxygenLeft = 5;
            Assert.True(LineOxygen.Warning(s));
            Assert.True(LineOxygen.Tick(s, 7, false));
            Assert.Equal(0, s.OxygenLeft);
            Assert.True(LineOxygen.Out(s));
            Assert.False(LineOxygen.Warning(s));
            Assert.False(LineOxygen.Tick(s, 1, false)); // 2回目は知らせない
        }

        [Fact]
        public void CompletedShipKeepsDraining_ButIsNotAFailure()
        {
            // Issue #185: 発射の準備ができても酸素は減り続ける。尽きても酸素切れ (やり直し) にはしない
            var s = LineState.NewGame(0);
            s.Earned = s.Layout.ShipRequirement;
            s.OxygenLeft = 130;
            Assert.False(LineOxygen.Tick(s, 50, false));
            Assert.Equal(80, s.OxygenLeft);
            Assert.False(LineOxygen.Tick(s, 10, true)); // 画面を開いている間は今まで通り止まる
            Assert.Equal(80, s.OxygenLeft);
            Assert.False(LineOxygen.Tick(s, 30, false));
            Assert.True(LineOxygen.Warning(s)); // ラスト1分の警告も出す
            Assert.True(LineOxygen.Tick(s, 60, false));
            Assert.Equal(0, s.OxygenLeft);
            Assert.False(LineOxygen.Out(s));
            Assert.Null(LineOxygen.Retry(s));
            Assert.True(LineOxygen.SpentAfterComplete(s));
            Assert.True(LineEscape.CanEscape(s));
            Assert.True(LineEscape.MustLaunch(s)); // 強制発射 (Issue #192)
            var next = LineEscape.Escape(s);
            Assert.NotNull(next); // ふつうの脱出と同じに次の惑星へ
            Assert.Equal(s.Planet + 1, next.Planet);
            Assert.Equal(LineOxygen.Full, next.OxygenLeft);
        }

        [Fact]
        public void NoForcedLaunchBeforeZeroOrWithoutTheShip()
        {
            var s = LineState.NewGame(0);
            s.Earned = s.Layout.ShipRequirement;
            s.OxygenLeft = 0.5;
            Assert.False(LineEscape.MustLaunch(s));
            var t = LineState.NewGame(0);
            t.OxygenLeft = 0;
            Assert.False(LineEscape.MustLaunch(t)); // 船が無ければ酸素切れ
            Assert.True(LineOxygen.Out(t));
        }

        [Theory]
        [InlineData(600, "10:00", 10)]
        [InlineData(504, "8:24", 9)]
        [InlineData(58.2, "0:59", 1)]
        [InlineData(0.4, "0:01", 1)]
        [InlineData(0, "0:00", 0)]
        public void TextAndTicks(double sec, string text, int ticks)
        {
            Assert.Equal(text, LineOxygen.Text(sec));
            Assert.Equal(ticks, LineOxygen.Ticks(sec));
        }

        [Fact]
        public void FailingStillEarnsFrontierData_AndRetryKeepsIt()
        {
            var s = LineState.NewGame(0);
            s.Earned = s.Layout.ShipRequirement * 0.64;
            s.BestTier = 4;
            s.Frontier = 10;
            s.PlaySeconds = 600;
            s.OxygenLeft = 0;
            var rows = LineOxygen.Breakdown(s, false);
            Assert.Equal(new[] { "酸素切れ" }, rows.Select(r => r.Label));
            double total = LineOxygen.Total(s, false);
            Assert.Equal(1, total); // Issue #121 のモックの案: 酸素切れは ◈1

            var n = LineOxygen.Retry(s);
            Assert.Equal(0, n.Planet);
            Assert.Equal(10 + total, n.Frontier);
            Assert.Equal(1, n.Retries);
            Assert.Equal(600, n.OxygenLeft);
            Assert.Equal(600, n.PastPlaySeconds);
            Assert.Equal(0, n.Shipped);
        }

        [Fact]
        public void GameOver_AddsFrontierAndEndsTheRun_WithoutCreditPoints()
        {
            var s = LineState.NewGame(2);
            Assert.Null(LineOxygen.GameOver(s)); // 酸素が残っているうちは null
            s.OxygenLeft = 0;
            s.Frontier = 10;
            s.Credits = 999999; // 残りのクレジットは開拓ポイントにならない
            var n = LineOxygen.GameOver(s);
            Assert.True(n.RunOver);
            Assert.Equal(11, n.Frontier);
            Assert.Equal(0, n.Credits);
            var next = LineRun.Abandon(n, 1); // 次に始めると惑星0 の新しいラン
            Assert.Equal(0, next.Planet);
            Assert.Equal(11, next.Frontier);
        }

        [Fact]
        public void RetryOnlyWhenOut()
        {
            var s = LineState.NewGame(0);
            Assert.Null(LineOxygen.Retry(s));
        }

        [Fact]
        public void ClearingEarnsMuchMoreThanFailing()
        {
            var s = LineState.NewGame(0);
            s.Earned = s.Layout.ShipRequirement * 0.99;
            s.OxygenLeft = 0;
            double fail = LineOxygen.Total(s, false);
            var w = LineState.NewGame(0);
            w.Earned = w.Layout.ShipRequirement;
            w.OxygenLeft = 0;
            Assert.True(LineOxygen.Total(w, true) >= 2 * fail);
        }

        [Fact]
        public void RetryKeepsFrontierTree()
        {
            var s = LineState.NewGame(0);
            s.Frontier = 1e9;
            s.FrontierEarned = 1e9;
            s.Retries = 1; // 開拓ツリーは、初めての脱出か酸素切れのあとに開く
            Assert.True(LineFrontier.TryBuy(s, LineFrontier.Credits));
            s.OxygenLeft = 0;
            var n = LineOxygen.Retry(s);
            Assert.Equal(1, LineFrontier.Level(n, LineFrontier.Credits));
            Assert.Equal(LineFrontier.StartCredits(n), n.Credits);
        }

        [Fact]
        public void RetryGoesBackToTheFactoryYouLandedWith()
        {
            var s = LineState.NewGame(0);
            s.Units["Mine"] = new System.Collections.Generic.List<int> { 2, 2 };
            s.Credits = 777;
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);       // 惑星1 に、採掘 Lv2×2 と 777 Cr で着く
            n.Units["Mine"].Add(1);             // 惑星1 で買った分
            n.Credits = 5;
            n.OxygenLeft = 0;
            var r = LineOxygen.Retry(n);
            Assert.Equal(1, r.Planet);
            Assert.Equal(new System.Collections.Generic.List<int> { 2, 2 }, r.Units["Mine"]);
            Assert.Equal(777, r.Credits);
            Assert.NotNull(r.Landing);
            // セーブして読み直しても、着いたときの形は残る
            var back = LineSave.FromData(LineSave.ToData(n));
            Assert.Equal(777, back.Landing.Credits);
            Assert.Equal(new System.Collections.Generic.List<int> { 2, 2 }, back.Landing.Units["Mine"]);
        }

        [Fact]
        public void MergeRaisesBestTier()
        {
            var s = LineState.NewGame(0);
            string st = s.Layout.Stages[0].Id;
            s.Units[st].Add(1);
            Assert.Equal(2, LineShop.TryMerge(s, st, 1));
            Assert.Equal(2, s.BestTier);
        }

        [Fact]
        public void SaveRoundTrips_AndOldSavesStartFull()
        {
            var s = LineState.NewGame(0);
            s.OxygenLeft = 123.5;
            s.BestTier = 3;
            s.Retries = 2;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(123.5, back.OxygenLeft);
            Assert.Equal(3, back.BestTier);
            Assert.Equal(2, back.Retries);

            var old = LineSave.ToData(s);
            old.version = 3;
            old.oxygenLeft = 0;
            Assert.Equal(LineOxygen.Full, LineSave.FromData(old).OxygenLeft);
        }

        [Fact]
        public void Version4FrontierDataIsRescaled()
        {
            var s = LineState.NewGame(1);
            s.Frontier = 312;
            s.FrontierEarned = 863;
            var d = LineSave.ToData(s);
            d.version = 4;
            var back = LineSave.FromData(d);
            Assert.Equal(4, back.Frontier);   // 312 ÷ 78
            Assert.Equal(12, back.FrontierEarned);
            d.version = LineSave.CurrentVersion;
            Assert.Equal(312, LineSave.FromData(d).Frontier);
        }
    }
}

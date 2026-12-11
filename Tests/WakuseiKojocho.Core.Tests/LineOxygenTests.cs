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
        public void CompletedShipStopsTheTimer()
        {
            var s = LineState.NewGame(0);
            s.Shipped = s.Layout.ShipRequirement;
            s.OxygenLeft = 130;
            LineOxygen.Tick(s, 50, false);
            Assert.Equal(130, s.OxygenLeft);
            Assert.False(LineOxygen.Out(s));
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
            s.Shipped = s.Layout.ShipRequirement * 0.64;
            s.BestTier = 4;
            s.Frontier = 10;
            s.PlaySeconds = 600;
            s.OxygenLeft = 0;
            var rows = LineOxygen.Breakdown(s, false);
            Assert.Equal(new[] { "船の完成度", "最高のマージ" }, rows.Select(r => r.Label));
            Assert.Equal(1, rows[0].Points); // 64% → floor(3 × 0.64)
            Assert.Equal(1, rows[1].Points); // Lv4 → (4 − 1) ÷ 2 の切り捨て
            double total = LineOxygen.Total(s, false);
            Assert.True(total > 0);

            var n = LineOxygen.Retry(s);
            Assert.Equal(0, n.Planet);
            Assert.Equal(10 + total, n.Frontier);
            Assert.Equal(1, n.Retries);
            Assert.Equal(600, n.OxygenLeft);
            Assert.Equal(600, n.PastPlaySeconds);
            Assert.Equal(0, n.Shipped);
        }

        [Fact]
        public void RetryOnlyWhenOut()
        {
            var s = LineState.NewGame(0);
            Assert.Null(LineOxygen.Retry(s));
        }

        [Fact]
        public void EscapeAddsOxygenBonus()
        {
            var s = LineState.NewGame(0);
            s.Shipped = s.Layout.ShipRequirement;
            s.OxygenLeft = 130;
            var rows = LineOxygen.Breakdown(s, true);
            Assert.Contains(rows, r => r.Label == "残りの酸素ボーナス" && r.Value == "2:10");
            Assert.Equal(1, rows.First(r => r.Label == "残りの酸素ボーナス").Points); // 2分ごとに 1
            Assert.Equal(LineEscape.Reward(s) + 1, LineEscape.EscapeTotal(s));
        }

        [Fact]
        public void ClearingEarnsMuchMoreThanFailing()
        {
            var s = LineState.NewGame(0);
            s.Shipped = s.Layout.ShipRequirement * 0.99;
            s.OxygenLeft = 0;
            double fail = LineOxygen.Total(s, false);
            var w = LineState.NewGame(0);
            w.Shipped = w.Layout.ShipRequirement;
            w.OxygenLeft = 0;
            Assert.True(LineOxygen.Total(w, true) >= 3 * fail);
        }

        [Fact]
        public void RetryKeepsFrontierTree()
        {
            var s = LineState.NewGame(0);
            s.Frontier = 1e9;
            s.FrontierEarned = 1e9;
            Assert.True(LineFrontier.TryBuy(s, LineFrontier.Credits));
            s.OxygenLeft = 0;
            var n = LineOxygen.Retry(s);
            Assert.Equal(1, LineFrontier.Level(n, LineFrontier.Credits));
            Assert.Equal(LineFrontier.StartCredits(n), n.Credits);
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
            Assert.Equal(8, back.Frontier);   // 312 ÷ 39
            Assert.Equal(23, back.FrontierEarned);
            d.version = LineSave.CurrentVersion;
            Assert.Equal(312, LineSave.FromData(d).Frontier);
        }
    }
}

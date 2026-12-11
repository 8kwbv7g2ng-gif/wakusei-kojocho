using System;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核の留守中の進行 (段3)。</summary>
    public class LineOfflineTests
    {
        private static LineState Running(int planet = 0)
        {
            var s = LineDemo.MidGame(planet);
            s.Shipped = 0;
            return s;
        }

        [Fact]
        public void AwayRunsAtHalfSpeedOfPlaying()
        {
            // 同じ形から、遊んで 1 時間 と 留守で 2 時間 は同じ量だけ進む
            var play = Running();
            var away = play.Clone();
            for (int i = 0; i < 3600; i++) LineSim.Tick(play, 1.0);
            var r = LineOffline.Run(away, 2 * 3600);
            Assert.Equal(play.Credits, away.Credits, 6);
            Assert.Equal(play.Shipped, r.Sold, 6);
            Assert.Equal(0, away.Shipped); // 船の完成度は進まない
            foreach (var item in play.Layout.BufferItems) Assert.Equal(play.Stock(item), away.Stock(item), 6);
            Assert.True(r.Earned > 0);
            Assert.Equal(0.5, r.Efficiency);
            Assert.False(r.Capped);
        }

        [Fact]
        public void AwayIsCappedAtElevenHours()
        {
            var a = Running();
            var b = a.Clone();
            var ra = LineOffline.Run(a, 11 * 3600);
            var rb = LineOffline.Run(b, 30 * 3600);
            Assert.Equal(11 * 3600, rb.AppliedSeconds);
            Assert.Equal(30 * 3600, rb.AwaySeconds);
            Assert.True(rb.Capped);
            Assert.False(ra.Capped);
            Assert.Equal(ra.Sold, rb.Sold, 6);
            Assert.Equal(a.Credits, b.Credits, 6);
        }

        [Fact]
        public void AwayDoesNotBuyMergeOrCountAsPlayTime()
        {
            var s = Running(2);
            var before = s.Clone();
            LineOffline.Run(s, 3 * 3600);
            foreach (var def in s.Layout.Stages)
            {
                Assert.Equal(before.Units[def.Id], s.Units[def.Id]);
                Assert.Equal(before.Bought[def.Id], s.Bought[def.Id]);
            }
            Assert.Equal(before.Merges, s.Merges);
            Assert.Equal(before.PlaySeconds, s.PlaySeconds);
            foreach (var r in s.Layout.BufferItems) Assert.InRange(s.Stock(r), 0, LineTree.BufferCap(s) + 1e-6);
        }

        [Fact]
        public void NothingHappensForNoOrNegativeAbsence()
        {
            var s = Running();
            var before = s.Clone();
            foreach (double t in new[] { 0, -100, double.NaN, double.PositiveInfinity })
            {
                var r = LineOffline.Run(s, t);
                Assert.Equal(0, r.AppliedSeconds);
            }
            Assert.Equal(before.Shipped, s.Shipped);
            Assert.Equal(0, LineOffline.AwaySeconds(0, 1000));     // 保存の時刻が無い (版1のセーブ)
            Assert.Equal(0, LineOffline.AwaySeconds(2000, 1000));  // 時計が戻った
            Assert.Equal(500, LineOffline.AwaySeconds(1000, 1500));
        }

        [Fact]
        public void ShipIsNotCompletedWhileAway()
        {
            // 完成まであと1個でも、留守の間は完成しない (売れてクレジットになるだけ)
            var s = Running();
            s.Shipped = s.Layout.ShipRequirement - 1;
            double cr = s.Credits;
            var r = LineOffline.Run(s, 3600);
            Assert.False(s.ShipComplete);
            Assert.Equal(s.Layout.ShipRequirement - 1, s.Shipped);
            Assert.Equal(s.Completion, r.Completion, 6);
            Assert.True(r.Sold > 1);
            Assert.True(s.Credits > cr);
        }

        [Fact]
        public void SavedTimeRoundTripsAndOldSavesReadAsZero()
        {
            var s = Running();
            var d = LineSave.ToData(s, 1_800_000_000);
            Assert.Equal(LineSave.CurrentVersion, d.version);
            Assert.Equal(1_800_000_000, LineSave.FromData(d).SavedUnix);
            d.savedUnix = 0; d.version = 1; // 版1のセーブには時刻が無い
            Assert.Equal(0, LineSave.FromData(d).SavedUnix);
        }

        [Theory]
        [InlineData(30, "1分未満")]
        [InlineData(5 * 60, "5分")]
        [InlineData(3 * 3600, "3時間")]
        [InlineData(3 * 3600 + 12 * 60 + 40, "3時間12分")]
        public void DurationText(double seconds, string text) => Assert.Equal(text, LineOffline.DurationText(seconds));
    }
}

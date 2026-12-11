using System;
using System.Collections.Generic;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核の脱出 (Issue #76): 船の完成 → 開拓データ → 次の惑星。引き継ぐもの・リセットされるもの。</summary>
    public class LineEscapeTests
    {
        private static LineState Completed(int planet = 0)
        {
            var s = LineState.NewGame(planet);
            s.Units["Mine"] = new List<int> { 3, 2 };
            s.Bought["Mine"] = 3;
            s.Credits = 5000;
            s.Tree[LineTree.SpeedSmelt] = 2;
            s.Shipped = s.Layout.ShipRequirement;
            s.Earned = 9999;
            s.PlaySeconds = 800;
            s.Merges = 12;
            s.Buffer[s.Layout.BufferItems[0]] = 7;
            return s;
        }

        [Fact]
        public void CannotEscapeBeforeTheShipIsComplete()
        {
            var s = LineState.NewGame();
            s.Shipped = s.Layout.ShipRequirement - 1;
            Assert.False(LineEscape.CanEscape(s));
            Assert.Null(LineEscape.Escape(s));
        }

        [Fact]
        public void EscapeMovesToTheNextPlanet_ResetsTheFactory()
        {
            var s = Completed();
            var n = LineEscape.Escape(s);
            Assert.Equal(1, n.Planet);
            Assert.Equal(LineLayouts.ForPlanet(1).Id, n.Layout.Id);
            Assert.All(n.Layout.Stages, d => Assert.Equal(new List<int> { 1 }, n.Units[d.Id])); // 設備
            Assert.All(n.Layout.Stages, d => Assert.Equal(0, n.Bought[d.Id]));
            Assert.All(n.Layout.BufferItems, r => Assert.Equal(0, n.Stock(r)));                  // 在庫
            Assert.Equal(LineDefs.StartCredits, n.Credits);                                       // クレジットは始めのお金に
            Assert.Empty(n.Tree);                                                                 // 惑星のスキルツリー
            Assert.Equal(0, n.Shipped);                                                           // 出荷数
            Assert.Equal(0, n.Merges);
            Assert.Equal(0, n.PlaySeconds);
            // 元の状態は変えない
            Assert.Equal(0, s.Planet);
            Assert.Equal(5000, s.Credits);
        }

        [Fact]
        public void EscapeKeepsFrontierDataAndRecords()
        {
            var s = Completed();
            s.Frontier = 3;
            s.FrontierEarned = 3;
            var n = LineEscape.Escape(s);
            double r = LineEscape.EscapeTotal(s); // 酸素の残りと最高のマージも足す (Issue #80)
            Assert.True(r > LineEscape.Reward(s));
            Assert.Equal(3 + r, n.Frontier);
            Assert.Equal(3 + r, n.FrontierEarned);
            Assert.Equal(1, n.Escapes);
            Assert.Equal(800, n.PastPlaySeconds);
            Assert.Equal(s.Layout.ShipRequirement, n.PastShipped);

            var n2 = n;
            n2.Shipped = n2.Layout.ShipRequirement;
            n2.PlaySeconds = 100;
            var n3 = LineEscape.Escape(n2);
            Assert.Equal(2, n3.Planet);
            Assert.Equal(2, n3.Escapes);
            Assert.Equal(900, n3.PastPlaySeconds);
        }

        [Theory]
        // 惑星: 100% ちょうどの量 (Issue #76 のコメント: 惑星0 で 300 前後)
        [InlineData(0, 312)]
        [InlineData(1, 551)]
        [InlineData(2, 566)]
        [InlineData(3, 1091)]
        public void RewardAtExactly100Percent(int planet, double expected)
        {
            var s = LineState.NewGame(planet);
            s.Shipped = s.Layout.ShipRequirement;
            Assert.Equal(expected, LineEscape.Reward(s));
        }

        [Fact]
        public void RewardGrowsALittleWhenShippingPast100Percent_WithACap()
        {
            var s = LineState.NewGame();
            double need = s.Layout.ShipRequirement;
            s.Shipped = need;
            double at100 = LineEscape.Reward(s);
            s.Shipped = need * 2;   // 2倍: +25%
            Assert.Equal(Math.Round(LineEscape.BaseReward(s) * 1.25), LineEscape.Reward(s));
            s.Shipped = need * 4;   // 4倍: 上限 +50%
            double at4 = LineEscape.Reward(s);
            s.Shipped = need * 100; // それ以上は増えない
            Assert.Equal(at4, LineEscape.Reward(s));
            Assert.Equal(Math.Round(at100 * 1.5), at4, 0);
        }

        [Fact]
        public void RewardGrowsPlanetByPlanetOnTheFirstLap()
        {
            // 1周目 (惑星0〜3)。2周目からは必要数の伸ばし方を決めてから (PR で相談)
            double prev = 0;
            for (int p = 0; p < 4; p++)
            {
                var s = LineState.NewGame(p);
                s.Shipped = s.Layout.ShipRequirement;
                double r = LineEscape.Reward(s);
                Assert.True(r > prev, $"惑星{p}: {r} <= {prev}");
                prev = r;
            }
        }

        [Fact]
        public void AfterTheLastPlanetTheFactoriesRepeat()
        {
            var n = LineEscape.Escape(Completed(3));
            Assert.Equal(4, n.Planet);
            Assert.Equal(LineLayouts.Iron.Id, n.Layout.Id);
        }

        [Fact]
        public void SaveVersion3_RoundTripsTheCarriedValues_AndOlderSavesReadZero()
        {
            var n = LineEscape.Escape(Completed());
            var back = LineSave.FromData(LineSave.ToData(n));
            Assert.Equal(1, back.Planet);
            Assert.Equal(n.Frontier, back.Frontier);
            Assert.Equal(n.FrontierEarned, back.FrontierEarned);
            Assert.Equal(1, back.Escapes);
            Assert.Equal(n.PastPlaySeconds, back.PastPlaySeconds);
            Assert.Equal(n.PastShipped, back.PastShipped);
            Assert.True(LineSave.CurrentVersion >= 3);

            var old = new LineSaveData { version = 2, planet = 0, credits = 10 };
            var s = LineSave.FromData(old);
            Assert.Equal(0, s.Frontier);
            Assert.Equal(0, s.Escapes);
        }

        [Fact]
        public void ConfirmListsAndIntroText()
        {
            Assert.Contains("開拓データ・開拓ツリー", LineEscape.Kept);
            Assert.Contains("設備", LineEscape.Reset);
            Assert.Equal("惑星1 グレイシア", LineEscape.IntroTitle(1));
            string body = LineEscape.IntroBody(1);
            Assert.Contains("合流", body);
            Assert.Contains("600", body);
        }
    }
}

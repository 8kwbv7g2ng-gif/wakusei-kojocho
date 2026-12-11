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
            Assert.Equal(LineEscape.FrontierBase, LineEscape.Reward(s));
            Assert.Equal(3 + LineEscape.FrontierBase, n.Frontier);
            Assert.Equal(3 + LineEscape.FrontierBase, n.FrontierEarned);
            Assert.Equal(1, n.Escapes);
            Assert.Equal(800, n.PastPlaySeconds);
            Assert.Equal(s.Layout.ShipRequirement, n.PastShipped);

            // 次の惑星でも完成させて脱出すると、もらう量は惑星が進むほど多い
            var n2 = n;
            n2.Shipped = n2.Layout.ShipRequirement;
            n2.PlaySeconds = 100;
            Assert.Equal(LineEscape.FrontierBase * 2, LineEscape.Reward(n2));
            var n3 = LineEscape.Escape(n2);
            Assert.Equal(2, n3.Planet);
            Assert.Equal(2, n3.Escapes);
            Assert.Equal(900, n3.PastPlaySeconds);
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
            Assert.Equal(3, LineSave.CurrentVersion);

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

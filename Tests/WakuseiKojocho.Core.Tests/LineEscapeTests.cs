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
            s.Shipped = 230;
            s.Earned = s.Layout.ShipRequirement;
            s.PlaySeconds = 800;
            s.Merges = 12;
            s.Buffer[s.Layout.BufferItems[0]] = 7;
            return s;
        }

        [Fact]
        public void CannotEscapeBeforeTheShipIsComplete()
        {
            var s = LineState.NewGame();
            s.Earned = s.Layout.ShipRequirement - 1;
            Assert.False(LineEscape.CanEscape(s));
            Assert.Null(LineEscape.Escape(s));
        }

        [Fact]
        public void EscapeMovesToTheNextPlanet_CarryingTheWholeFactory()
        {
            var s = Completed();
            s.Buffer["Iron"] = 12;
            s.Buffer["IronPlate"] = 7; // 次の工場 (冷却ライン) では使わない物も持っていく
            var n = LineEscape.Escape(s);
            Assert.Equal(1, n.Planet);
            Assert.Equal(LineLayouts.ForPlanet(1).Id, n.Layout.Id);
            Assert.Equal(new List<int> { 3, 2 }, n.Units["Mine"]);                     // 設備はそのまま
            Assert.Equal(LineDefs.StartBoughtPerPlanet * 1, n.Bought["Mine"]);         // 買った台数 (値段) は惑星番号にそろえる (Issue #226。変更前 3 をそのまま持ち越し)
            Assert.Equal(new List<int> { 1 }, n.Units["Cool"]);                        // 新しい工程は段位1を1台
            Assert.Equal(s.Units["Plate"], n.Units["Plate"]);                          // 次の工場に無い工程も持っておく
            Assert.Equal(12, n.Stock("Iron"));                                         // 在庫
            Assert.Equal(7, n.Stock("IronPlate"));
            Assert.Equal(5000, n.Credits);                                             // クレジットも全部
            Assert.Equal(2, n.TreeLevel(LineTree.SpeedSmelt));                         // 惑星のスキルツリー
            Assert.Equal(3, n.BestTier);
            Assert.NotNull(n.Landing);
            Assert.Equal(0, n.Earned);                                                 // 稼いだ額・出荷数は0から
            Assert.Equal(0, n.Shipped);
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
            double r = LineEscape.EscapeTotal(s);
            double ach = LineAchievements.Earned(n) - LineAchievements.Earned(s); // 脱出の仕方の実績 (余裕の脱出など)
            Assert.Equal(3 + r + ach, n.Frontier);
            Assert.Equal(3 + r + ach, n.FrontierEarned);
            Assert.Equal(1, n.Escapes);
            Assert.Equal(800, n.PastPlaySeconds);
            Assert.Equal(s.Shipped, n.PastShipped);

            var n2 = n;
            n2.Earned = n2.Layout.ShipRequirement;
            n2.PlaySeconds = 100;
            var n3 = LineEscape.Escape(n2);
            Assert.Equal(2, n3.Planet);
            Assert.Equal(2, n3.Escapes);
            Assert.Equal(900, n3.PastPlaySeconds);
        }

        [Theory]
        // 惑星クリア (Issue #121 のモックの案): 惑星0〜2 で 2、3〜5 で 3、6〜8 で 4
        [InlineData(0, 2)]
        [InlineData(2, 2)]
        [InlineData(3, 3)]
        [InlineData(6, 4)]
        public void RewardByPlanetBand(int planet, double expected)
        {
            var s = LineState.NewGame(planet);
            s.Earned = s.ShipNeed;
            Assert.Equal(expected, LineEscape.EscapeTotal(s));
            s.Earned = s.ShipNeed * 100; // 多く稼いでも増えない
            s.OxygenLeft = 500;          // 酸素が多く残っていても増えない (実績「余裕の脱出」は別)
            Assert.Equal(expected, LineEscape.EscapeTotal(s));
        }

        [Fact]
        public void AfterTheLastPlanetTheFactoriesRepeat()
        {
            var e = LineEscape.Escape(Completed(3));
            Assert.Equal(4, e.Planet);
            Assert.Equal(LineLayouts.Elysion.Id, e.Layout.Id); // 惑星4 はエリュシオン (1周 = 5惑星)
            var n = LineEscape.Escape(Completed(4));
            Assert.Equal(5, n.Planet);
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
            Assert.Contains("設備", LineEscape.Kept);
            Assert.Contains("クレジット", LineEscape.Kept);
            Assert.Contains("稼いだ額・出荷数", LineEscape.Reset);
            Assert.Equal("惑星1 グレイシア", LineEscape.IntroTitle(1));
            Assert.Equal("惑星4 エリュシオン", LineEscape.IntroTitle(4));
            string body = LineEscape.IntroBody(1);
            Assert.Contains("合流", body);
            Assert.Contains("21,000 Cr", body);
        }

        [Fact]
        public void StoredNoteNamesStagesTheNextFactoryDoesNotUse()
        {
            // Issue #171: グレイシアには鉄板の工程が無い。鉄板の設備はしまっておくことを紹介に書く
            var s = LineState.NewGame();
            s.Units["Plate"] = new List<int> { 2 };
            s.Earned = s.ShipNeed;
            var next = LineEscape.Escape(s);
            Assert.NotNull(next);
            string note = LineEscape.StoredNote(next);
            Assert.Contains("鉄板", note);
            Assert.DoesNotContain("パイプ", note); // パイプはグレイシアにもある
            Assert.Equal("", LineEscape.StoredNote(LineState.NewGame()));
        }

        [Fact]
        public void StartPrices_AreTheSameForEveryStage_AfterLanding()
        {
            // Issue #226: 前の惑星でどれだけ買っていても、着いたときの値段は基本の値段 × 1.25^(惑星番号)
            var s = LineState.NewGame(0);
            s.Bought["Mine"] = 9; s.Bought["Ship"] = 0;
            LineCarry.From(s).ApplyTo(LineState.NewGame(1)); // 例外が出ないこと
            var n = LineState.NewGame(1);
            LineCarry.From(s).ApplyTo(n);
            foreach (var def in n.Layout.Stages)
                Assert.Equal(LineDefs.StartBoughtPerPlanet, n.Bought[def.Id]);
        }
    }
}

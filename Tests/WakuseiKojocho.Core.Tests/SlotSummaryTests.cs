using System;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// タイトル画面のスロット一覧の文面 (SlotSummary)・日時の表示・開拓データの累計・生涯統計の一覧と、
    /// 起動時の知らせ (プロフィールの読み込み・旧セーブの引き継ぎ)。
    /// </summary>
    public class SlotSummaryTests
    {
        private static readonly TimeSpan Jst = TimeSpan.FromHours(9);

        private static long Unix(int y, int mo, int d, int h, int mi, TimeSpan offset)
            => new DateTimeOffset(y, mo, d, h, mi, 0, offset).ToUnixTimeSeconds();

        // ---------------- 開拓データの累計 ----------------

        [Fact]
        public void DataSpent_SumsThePricesOfTheBoughtLevels()
        {
            var s = new GameState();
            Assert.Equal(0, FrontierTree.DataSpent(s));
            s.FrontierUpgrades["offline_efficiency"] = 2;   // 60 + 120
            s.FrontierUpgrades["start_credits"] = 1;        // 60
            Assert.Equal(240, FrontierTree.DataSpent(s));
            s.FrontierUpgrades["start_credits"] = 5;        // 最大 (1) を超えた値は最大で頭打ち
            s.FrontierUpgrades["no_such_node"] = 3;         // 知らない項目は数えない
            Assert.Equal(240, FrontierTree.DataSpent(s));
            Assert.Equal(0, FrontierTree.DataSpent(null));
        }

        [Fact]
        public void DataEarned_DoesNotChange_WhenBuyingFromTheTree()
        {
            var s = new GameState { FrontierData = 500 };
            Assert.Equal(500, FrontierTree.DataEarned(s));
            Assert.True(FrontierTree.TryBuy(s, "blueprint_carryover")); // 120
            Assert.Equal(380, s.FrontierData);
            Assert.Equal(500, FrontierTree.DataEarned(s)); // 手持ちが減ってもツリーに使った分を足すので累計は同じ
            s.FrontierData += 100;                          // 脱出でもらった分は増える
            Assert.Equal(600, FrontierTree.DataEarned(s));
            Assert.Equal(0, FrontierTree.DataEarned(null));
        }

        // ---------------- スロットの文面 ----------------

        [Fact]
        public void EmptySlot_SaysSo()
        {
            var e = SlotSummary.Empty(2);
            Assert.False(e.HasData);
            Assert.False(e.Readable);
            Assert.Equal("スロット2　― 空きデータ ―", e.Headline());
            Assert.Equal("", e.Details(Jst));
            Assert.Equal("空きデータ", e.Brief());
        }

        [Fact]
        public void UnreadableSlot_SaysSo_AndKeepsTheDate()
        {
            long at = Unix(2026, 12, 9, 14, 30, Jst);
            var u = SlotSummary.Unreadable(3, at);
            Assert.True(u.HasData);
            Assert.False(u.Readable);
            Assert.Equal("スロット3　読めないデータ", u.Headline());
            Assert.Equal("最終プレイ 2026/12/09 14:30", u.Details(Jst));
            Assert.Equal("読めないデータ", u.Brief());
            Assert.Equal("", SlotSummary.Unreadable(3, 0).Details(Jst)); // 時刻も分からなければ空
        }

        [Fact]
        public void ReadableSlot_ShowsPlanetDevelopmentDateAndFrontierData()
        {
            var s = TestWorld.Empty(planet: 2);
            s.FrontierData = 1000;
            s.FrontierUpgrades["start_credits"] = 1; // 60 使った → 累計 1,060
            long at = Unix(2026, 12, 9, 14, 30, Jst);
            var sum = SlotSummary.Of(1, s, at);
            Assert.True(sum.HasData);
            Assert.True(sum.Readable);
            Assert.Equal(2, sum.Planet);
            Assert.Equal(1060, sum.FrontierEarned);
            string pct = SlotSummary.Percent(FactorySim.DevelopmentRate(s));
            Assert.Equal($"スロット1　惑星2 {PlanetSetup.DisplayName(2)}　船の完成度 {pct}", sum.Headline());
            Assert.Equal("最終プレイ 2026/12/09 14:30　開拓データ 累計 1060", sum.Details(Jst));
            Assert.Equal($"惑星2 {PlanetSetup.DisplayName(2)}・船の完成度 {pct}", sum.Brief());
        }

        [Fact]
        public void ReadableSlot_LeavesOutWhatIsNotThereYet()
        {
            var s = TestWorld.Empty(); // 開拓データ 0 (最初の惑星)
            var sum = SlotSummary.Of(1, s, 0);
            Assert.Equal("", sum.Details(Jst));
            Assert.StartsWith("スロット1　惑星0 ", sum.Headline());
        }

        [Fact]
        public void Of_NullState_IsUnreadable()
        {
            var sum = SlotSummary.Of(2, null, 5);
            Assert.True(sum.HasData);
            Assert.False(sum.Readable);
        }

        [Theory]
        [InlineData(0.0, "0%")]
        [InlineData(0.456, "46%")]
        [InlineData(1.0, "100%")]
        [InlineData(1.7, "100%")]   // 100% を超えて出さない
        [InlineData(-0.2, "0%")]
        [InlineData(double.NaN, "0%")]
        public void Percent_IsAWholeNumberBetween0And100(double rate, string expected)
        {
            Assert.Equal(expected, SlotSummary.Percent(rate));
        }

        // ---------------- 日時 ----------------

        [Fact]
        public void DateText_UsesTheGivenOffset()
        {
            long at = Unix(2026, 12, 9, 5, 30, TimeSpan.Zero);
            Assert.Equal("2026/12/09 05:30", DateText.Format(at, TimeSpan.Zero));
            Assert.Equal("2026/12/09 14:30", DateText.Format(at, Jst));
            Assert.Equal("2026/12/08 21:30", DateText.Format(at, TimeSpan.FromHours(-8)));
        }

        [Theory]
        [InlineData(0L)]
        [InlineData(-5L)]
        [InlineData(long.MaxValue)] // 壊れた値でも例外にしない
        public void DateText_IsEmpty_WhenUnknownOrBroken(long unix)
        {
            Assert.Equal("", DateText.Format(unix, Jst));
        }

        // ---------------- 生涯統計の一覧 ----------------

        [Fact]
        public void StatsText_ListsTheLifetimeStats()
        {
            var p = new Profile();
            p.Stats.Escapes = 3;
            p.Stats.Taps = 12345;
            p.Stats.PartsProduced = 6789.9;
            p.Stats.ProductsShipped = 1000;
            p.Stats.OrnamentsFound = 4;
            p.Stats.BoostActivations = 2;
            p.Stats.MaxPlanet = 2;
            string text = Achievements.StatsText(p);
            Assert.Contains("脱出 3 回", text);
            Assert.Contains("累計タップ 12,345 回", text);
            Assert.Contains("作った部品 6,789 個", text);
            Assert.Contains("出荷した製品 1,000 個", text);
            Assert.Contains("見つけた装飾品 4 個", text);
            Assert.Contains("ごほうびゲージ 2 回", text);
            Assert.Contains($"最高到達 惑星2 {PlanetSetup.DisplayName(2)}", text);
            Assert.Contains("脱出 0 回", Achievements.StatsText(null)); // プロフィールが無くても壊れない
        }

        // ---------------- 起動時の知らせ ----------------

        [Theory]
        [InlineData(SaveLoadOutcome.NoSave)]
        [InlineData(SaveLoadOutcome.Loaded)]
        [InlineData(SaveLoadOutcome.RestoredFromTemp)]
        public void ProfileLoadText_IsSilent_WhenNothingWasLost(SaveLoadOutcome outcome)
        {
            Assert.Equal("", SaveNotice.ProfileLoadText(outcome));
        }

        [Fact]
        public void ProfileLoadText_TellsThePlayer_WhenTheRecordWasBroken()
        {
            Assert.Contains("ひとつ前の保存", SaveNotice.ProfileLoadText(SaveLoadOutcome.RestoredFromBackup));
            string unreadable = SaveNotice.ProfileLoadText(SaveLoadOutcome.Unreadable);
            Assert.Contains("数え直した", unreadable);
            Assert.Contains("別の名前で残して", unreadable);
            Assert.Contains("スロット1", SaveNotice.MigratedText);
            Assert.Contains("続きから", SaveNotice.MigratedText);
        }
    }
}

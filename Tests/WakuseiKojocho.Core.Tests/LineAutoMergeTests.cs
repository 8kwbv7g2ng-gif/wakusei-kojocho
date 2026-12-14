using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>自動マージの入／切 (Issue #198)。</summary>
    public class LineAutoMergeTests
    {
        private static LineState Game()
        {
            var s = LineState.NewGame();
            s.Units["Mine"].Clear();
            return s;
        }

        [Fact]
        public void IsOffFromTheStart_AndMergesPairsOfTheSameLevelWhenOn()
        {
            var s = Game();
            Assert.False(s.AutoMergeOn);
            s.Units["Mine"].AddRange(new[] { 1, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // 切のあいだは自動でまとまらない
            s.Units["Mine"].Clear();
            s.AutoMergeOn = true;
            s.Units["Mine"].AddRange(new[] { 1, 1, 1, 1 });
            // 1,1,1,1 → 2,2 → 3 とそろうところまで続く
            Assert.Equal(3, LineProtocols.Tick(s, 0.1));
            Assert.Equal(new[] { 3 }, s.Units["Mine"]);
            Assert.Equal(3, s.Merges);
        }

        [Fact]
        public void DoesNothing_WhenSwitchedOff_ButManualMergeStillWorks()
        {
            var s = Game();
            s.Units["Mine"].AddRange(new[] { 1, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1));
            Assert.Equal(new[] { 1, 1 }, s.Units["Mine"]);
            Assert.Equal(2, LineShop.TryMerge(s, "Mine")); // 手動はそのまま
            Assert.Equal(new[] { 2 }, s.Units["Mine"]);
        }

        [Fact]
        public void LeavesRareUnitsToTheHand()
        {
            var rare = LineUnit.Make(1, 1);
            var s = Game();
            s.AutoMergeOn = true;
            s.Units["Mine"].AddRange(new[] { rare, rare, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // ふつうの 1 台しかないのでマージしない
            Assert.Equal(3, s.Units["Mine"].Count);
            s.Units["Mine"].Add(1);
            Assert.Equal(1, LineProtocols.Tick(s, 0.1)); // ふつうの 2 台だけをマージ。レアは残る
            Assert.Equal(2, s.Units["Mine"].Count(u => LineUnit.Rarity(u) == 1));
            Assert.Contains(2, s.Units["Mine"]);
        }

        [Fact]
        public void MergeFeeProtocol_ReturnsCreditsPerMerge_AndNoLongerAutoMerges()
        {
            var s = Game();
            s.Protocols[LineProtocols.AutoMerge] = 1; // マージの手間賃 (P09)
            s.Units["Mine"].AddRange(new[] { 1, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // 自動マージは入れていないのでまとまらない
            double before = s.Credits, price = LineShop.Price(s, "Mine");
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(before + System.Math.Round(price * LineProtocols.MergeFeeRate), s.Credits, 6);
        }

        [Fact]
        public void SurvivesSaveAndTheNextPlanet_AndOldSavesAreOff()
        {
            var s = LineState.NewGame();
            Assert.False(s.AutoMergeOn);
            s.AutoMergeOn = true;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.True(back.AutoMergeOn);
            var d = LineSave.ToData(LineState.NewGame());
            d.autoMergeOn = false; // 古いセーブ (この項目が無い) は false (切) で読まれる
            Assert.False(LineSave.FromData(d).AutoMergeOn);
        }
    }
}

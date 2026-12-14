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
        public void IsOnFromTheStart_AndMergesPairsOfTheSameLevel()
        {
            var s = Game();
            Assert.False(s.AutoMergeOff);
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
            s.AutoMergeOff = true;
            s.Units["Mine"].AddRange(new[] { 1, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1));
            Assert.Equal(new[] { 1, 1 }, s.Units["Mine"]);
            Assert.Equal(2, LineShop.TryMerge(s, "Mine")); // 手動はそのまま
            Assert.Equal(new[] { 2 }, s.Units["Mine"]);
        }

        [Fact]
        public void LeavesRareUnitsToTheHand_UnlessTheProtocolIsHeld()
        {
            var rare = LineUnit.Make(1, 1);
            var s = Game();
            s.Units["Mine"].AddRange(new[] { rare, rare, 1 });
            Assert.Equal(0, LineProtocols.Tick(s, 0.1)); // ふつうの 1 台しかないのでマージしない
            Assert.Equal(3, s.Units["Mine"].Count);
            s.Units["Mine"].Add(1);
            Assert.Equal(1, LineProtocols.Tick(s, 0.1)); // ふつうの 2 台だけをマージ。レアは残る
            Assert.Equal(2, s.Units["Mine"].Count(u => LineUnit.Rarity(u) == 1));
            Assert.Contains(2, s.Units["Mine"]);

            var p = Game();
            p.Protocols[LineProtocols.AutoMerge] = 1; // 着陸プロトコル: レアも対象
            p.Units["Mine"].AddRange(new[] { rare, rare });
            Assert.Equal(1, LineProtocols.Tick(p, 0.1));
            Assert.Equal(new[] { LineUnit.Make(2, 1) }, p.Units["Mine"]);
        }

        [Fact]
        public void SurvivesSaveAndTheNextPlanet_AndOldSavesAreOn()
        {
            var s = LineState.NewGame();
            s.AutoMergeOff = true;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.True(back.AutoMergeOff);
            var d = LineSave.ToData(LineState.NewGame());
            d.autoMergeOff = false; // 古いセーブ (この項目が無い) は false で読まれる
            Assert.False(LineSave.FromData(d).AutoMergeOff);
        }
    }
}

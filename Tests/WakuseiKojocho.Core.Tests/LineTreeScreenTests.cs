using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    public class LineTreeScreenTests
    {
        private static LineTreeNode Node(LineState s, string id) => LineTree.Find(s.Layout, id);

        [Fact]
        public void LookFollowsLevelMoneyAndPrerequisites()
        {
            var s = LineState.NewGame(0);
            s.Credits = 100;
            Assert.Equal(LineTreeLook.NeedMoney, LineTreeScreen.Look(s, Node(s, "speed_mine")));
            Assert.Equal(LineTreeLook.Locked, LineTreeScreen.Look(s, Node(s, LineTree.MergeTechNode)));
            s.Credits = 1e6;
            Assert.Equal(LineTreeLook.CanBuy, LineTreeScreen.Look(s, Node(s, "speed_mine")));
            s.Tree["speed_mine"] = 3;
            Assert.Equal(LineTreeLook.Maxed, LineTreeScreen.Look(s, Node(s, "speed_mine")));
        }

        [Fact]
        public void GroupProgressCountsBoughtLevels()
        {
            var s = LineState.NewGame(0);
            s.Tree["speed_mine"] = 2; s.Tree["speed_smelt"] = 1; s.Tree["speed_assemble"] = 3;
            var (b, t) = LineTreeScreen.GroupProgress(s, LineTreeGroup.Speed);
            Assert.Equal(6, b);
            Assert.Equal(12, t); // 4工程 × 3段 (変更前 5工程で 15)
            Assert.Equal(new[] { LineTreeGroup.Speed, LineTreeGroup.Logistics, LineTreeGroup.Workshop }, LineTreeScreen.Groups(s));
        }

        [Fact]
        public void SpeedEffectShowsPercentAndLiveRate()
        {
            var s = LineState.NewGame(0);
            s.AssumeConnected = true; // 台数の計算だけを見る (Issue #281)
            s.Units["Smelt"] = new System.Collections.Generic.List<int> { 2, 1 };
            s.Tree["speed_smelt"] = 1;
            var rows = LineTreeScreen.Effect(s, Node(s, "speed_smelt"));
            Assert.Equal("精錬の処理量", rows[0].Label);
            Assert.Equal("+25%", rows[0].Now);
            Assert.Equal("+50%", rows[0].After);
            Assert.Equal("いまの精錬", rows[1].Label);
            // 段位2 (2.5) + 段位1 (1) = 3.5 台ぶん x 0.25/秒 x 60 = 52.5/分。+25% で 65.6、+50% で 78.75
            Assert.Equal("66", rows[1].Now);
            Assert.Equal("79", rows[1].After);
            Assert.Equal(1, s.TreeLevel("speed_smelt")); // 状態は変えない
        }

        [Fact]
        public void SpeedNodeNamesItsStage()
        {
            var s = LineState.NewGame(0);
            var rows = LineTreeScreen.Effect(s, Node(s, "speed_process"));
            Assert.Equal("いまの加工", rows[1].Label);
        }

        [Fact]
        public void MaxedNodeShowsOnlyTheCurrentValue()
        {
            var s = LineState.NewGame(0);
            s.Tree[LineTree.BufferNode] = 2;
            var row = LineTreeScreen.Effect(s, Node(s, LineTree.BufferNode)).Single();
            Assert.Equal("120", row.Now);
            Assert.Equal("", row.After);
        }

        [Fact]
        public void WorkshopEffects()
        {
            var s = LineState.NewGame(0);
            var d = LineTreeScreen.Effect(s, Node(s, LineTree.DiscountNode));
            Assert.Equal("±0%", d[0].Now);
            Assert.Equal("−10%", d[0].After);
            var m = LineTreeScreen.Effect(s, Node(s, LineTree.MergeTechNode));
            Assert.Equal("x2.5", m[0].Now);
            Assert.Equal("x2.75", m[0].After);
            var x = LineTreeScreen.Effect(s, Node(s, LineTree.ExtraSlotNode));
            Assert.Equal("6×7", x[0].Now); // 台数の上限は無くなった (#280)。盤の拡張は #291
            Assert.Equal("6×7", x[0].After);
        }
    }
}

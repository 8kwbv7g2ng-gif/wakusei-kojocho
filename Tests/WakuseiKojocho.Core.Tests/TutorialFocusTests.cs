using System;
using System.Linq;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>チュートリアルの「次に操作すべき対象」の定義 (UI 修正 第2弾。UI はこれを光る枠で示す)。</summary>
    public class TutorialFocusTests
    {
        [Fact]
        public void Focus_IsDefinedForEveryStepThatShowsABubble()
        {
            foreach (TutorialStep step in Enum.GetValues(typeof(TutorialStep)))
            {
                if (step == TutorialStep.Done || step == TutorialStep.ConnectLine) continue; // 吹き出しを出さない・廃止したステップ
                Assert.True(TutorialDirector.Focus.TryGetValue(step, out var list), $"{step} に強調する対象が無い");
                Assert.NotEmpty(list);
            }
        }

        [Fact]
        public void TapVein_PointsAtTheVeinThenThePickaxe()
        {
            var s = TestWorld.Empty();
            Assert.Equal(new[] { TutorialTarget.TutorialVein, TutorialTarget.PickaxeButton },
                TutorialDirector.Targets(s, TutorialStep.TapVein).ToArray());
        }

        [Fact]
        public void ShoppingSteps_PointAtSellingUntilTheyCanAffordIt()
        {
            var s = TestWorld.Empty();
            s.Credits = 0;
            Assert.Equal(new[] { TutorialTarget.SellButton }, TutorialDirector.Targets(s, TutorialStep.UpgradeIntro).ToArray());
            Assert.Equal(new[] { TutorialTarget.SellButton }, TutorialDirector.Targets(s, TutorialStep.PlaceMiner).ToArray());
            Assert.Equal(new[] { TutorialTarget.SellButton }, TutorialDirector.Targets(s, TutorialStep.UnlockOre).ToArray());

            s.Credits = 1e6;
            Assert.Equal(new[] { TutorialTarget.UpgradeButton, TutorialTarget.PickaxeUpgradeRow },
                TutorialDirector.Targets(s, TutorialStep.UpgradeIntro).ToArray());
            Assert.Equal(new[] { TutorialTarget.PaletteMiner, TutorialTarget.TutorialVein },
                TutorialDirector.Targets(s, TutorialStep.PlaceMiner).ToArray());
            Assert.Equal(new[] { TutorialTarget.UpgradeButton, TutorialTarget.UnlockOreRow },
                TutorialDirector.Targets(s, TutorialStep.UnlockOre).ToArray());
        }

        [Fact]
        public void FirstSmelt_PointsAtTheTabPaletteAndCell_ThenTheStockOnceASmelterIsPlaced()
        {
            var s = TestWorld.Empty();
            s.Credits = 1e6;
            Assert.Equal(new[] { TutorialTarget.StageTabSmelting, TutorialTarget.PaletteSmelter, TutorialTarget.EmptyCell },
                TutorialDirector.Targets(s, TutorialStep.FirstSmelt).ToArray());
            TestWorld.Place(s, 0, 0, FacilityKind.Smelter, ResourceId.Iron);
            // 置いた後は、精錬のステージと、鉄が貯まった精錬炉のマス (受け取る) を示す (第3弾)
            Assert.Equal(new[] { TutorialTarget.StageTabSmelting, TutorialTarget.StockCell },
                TutorialDirector.Targets(s, TutorialStep.FirstSmelt).ToArray());
        }

        [Fact]
        public void TargetsMoveOnAsTheStepAdvances()
        {
            var s = TestWorld.Empty();
            s.Credits = 1e6;
            s.TutorialStep = TutorialStep.Welcome;
            Assert.Equal(TutorialTarget.AckButton, TutorialDirector.Targets(s, s.TutorialStep).First());
            s.TutorialAcknowledged = true;
            Assert.True(TutorialDirector.AdvanceIfComplete(s));
            Assert.Equal(TutorialTarget.TutorialVein, TutorialDirector.Targets(s, s.TutorialStep).First());
            Assert.Equal(TutorialTarget.EscapeButton, TutorialDirector.Targets(s, TutorialStep.EscapeReady).First());
            Assert.Empty(TutorialDirector.Targets(s, TutorialStep.Done));
        }
    }
}

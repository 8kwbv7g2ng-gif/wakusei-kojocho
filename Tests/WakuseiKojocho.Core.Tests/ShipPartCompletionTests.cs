using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>船部品が必要数に届いたときの案内 (完了の検出・レシピ切替先の提案)。生産は止めない。</summary>
    public class ShipPartCompletionTests
    {
        private static double Need(GameState s, ResourceId id)
        {
            foreach (var p in FactorySim.ShipRequirementBreakdown(s)) if (p.Part == id) return p.Need;
            return 0;
        }

        private static void Complete(GameState s, ResourceId id) => s.AddShipped(id, Need(s, id) - s.ShippedOf(id));

        [Fact]
        public void Tracker_ReportsOnlyTheMomentOfCompletion()
        {
            var s = TestWorld.Empty(planet: 1);
            var t = new ShipPartCompletionTracker();
            Assert.Empty(t.Poll(s));
            s.AddShipped(ResourceId.ColdHullPanel, Need(s, ResourceId.ColdHullPanel) - 1);
            Assert.Empty(t.Poll(s));
            s.AddShipped(ResourceId.ColdHullPanel, 1);
            Assert.Equal(new[] { ResourceId.ColdHullPanel }, t.Poll(s));
            Assert.Empty(t.Poll(s)); // 1回だけ
            s.AddShipped(ResourceId.ColdHullPanel, 50); // 作り続けても再通知しない
            Assert.Empty(t.Poll(s));
        }

        [Fact]
        public void Tracker_ReportsStandardPartsToo_WhenOnlyOneSideIsDone()
        {
            var s = TestWorld.Empty(planet: 0);
            var t = new ShipPartCompletionTracker();
            t.Poll(s);
            Complete(s, ResourceId.RocketPart);
            Assert.Equal(new[] { ResourceId.RocketPart }, t.Poll(s));
            Assert.False(FactorySim.CanEscape(s));
            Complete(s, ResourceId.HullPanel);
            Assert.Equal(new[] { ResourceId.HullPanel }, t.Poll(s));
            Assert.True(FactorySim.CanEscape(s));
        }

        [Fact]
        public void Tracker_IsSilentForPartsAlreadyDoneAtLoadOrAfterPlanetChange()
        {
            var s = TestWorld.Empty(planet: 1);
            Complete(s, ResourceId.ColdHullPanel);
            var t = new ShipPartCompletionTracker();
            Assert.Empty(t.Poll(s)); // ロード直後に済んでいた分は「届いた瞬間」ではない

            var loaded = TestWorld.Empty(planet: 1);
            Complete(loaded, ResourceId.ColdHullPanel);
            Complete(loaded, ResourceId.RocketPart);
            Assert.Empty(t.Poll(loaded)); // GameState の差し替え (ロード) でも同じ

            s.PlanetIndex = 2; // 脱出で惑星が変わった
            Assert.Empty(t.Poll(s));
        }

        [Fact]
        public void Suggest_PicksTheMostLaggingPendingPart()
        {
            var s = TestWorld.Empty(planet: 1); // 内訳: ロケット部品 / 船体パネル / 耐寒船体パネル
            Complete(s, ResourceId.ColdHullPanel);
            s.AddShipped(ResourceId.HullPanel, Need(s, ResourceId.HullPanel) * 0.5);
            s.AddShipped(ResourceId.RocketPart, Need(s, ResourceId.RocketPart) * 0.2);
            Assert.Equal(ResourceId.RocketPart, FactorySim.SuggestRecipeSwitch(s, ResourceId.ColdHullPanel));
        }

        [Fact]
        public void Suggest_PrefersTheSameSideOnTies()
        {
            var s = TestWorld.Empty(planet: 3); // 4項目
            Complete(s, ResourceId.ColdHullPanel);
            Assert.Equal(ResourceId.HullPanel, FactorySim.SuggestRecipeSwitch(s, ResourceId.ColdHullPanel));
            var r = TestWorld.Empty(planet: 3);
            Complete(r, ResourceId.HeatRocketPart);
            Assert.Equal(ResourceId.RocketPart, FactorySim.SuggestRecipeSwitch(r, ResourceId.HeatRocketPart));
        }

        [Fact]
        public void Suggest_Planet0_RocketDone_SuggestsHull()
        {
            var s = TestWorld.Empty(planet: 0);
            Complete(s, ResourceId.RocketPart);
            Assert.Equal(ResourceId.HullPanel, FactorySim.SuggestRecipeSwitch(s, ResourceId.RocketPart));
        }

        [Fact]
        public void Suggest_IsNull_WhenNotDone_NotAShipPart_OrEverythingIsDone()
        {
            var s = TestWorld.Empty(planet: 1);
            Assert.Null(FactorySim.SuggestRecipeSwitch(s, ResourceId.ColdHullPanel));     // まだ届いていない
            Assert.Null(FactorySim.SuggestRecipeSwitch(s, ResourceId.IndustrialMachine)); // 船部品ではない
            Assert.Null(FactorySim.SuggestRecipeSwitch(s, ResourceId.HeatRocketPart));    // この惑星の内訳に無い
            foreach (var p in FactorySim.ShipRequirementBreakdown(s)) Complete(s, p.Part);
            Assert.Null(FactorySim.SuggestRecipeSwitch(s, ResourceId.ColdHullPanel));     // 全部届いた = 脱出の案内
        }

        [Fact]
        public void CompletedPart_KeepsBeingProducedAndShipped()
        {
            // 案内だけで生産は止めない: 届いた後も組立機は動き、余りは通常の製品として出荷される
            var s = TestWorld.Empty(planet: 0);
            Complete(s, ResourceId.HullPanel);
            TestWorld.Comb(s, new[] { (FacilityKind.Assembler, ResourceId.HullPanel, 1) });
            foreach (var input in ResourceCatalog.All[ResourceId.HullPanel].Recipe) s.Add(input.Key, 1e6);
            double credits = s.Credits;
            TestWorld.RunOnline(s, 1.0, 60);
            Assert.True(s.ShippedOf(ResourceId.HullPanel) > Need(s, ResourceId.HullPanel));
            Assert.True(s.Credits > credits);
        }
    }
}

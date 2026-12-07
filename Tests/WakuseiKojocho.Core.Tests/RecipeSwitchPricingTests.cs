using System;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// レシピ切替の価格 (レビュー第2〜3弾の「既定レシピで置いて切り替える価格すり抜け」対策)。
    ///
    /// 注意: 切替の課金処理そのものは現在 Unity 側 (Assets/Scripts/Unity/GameUI.cs の
    /// レシピ切替チップ) に書かれていて Core にはない。ここでは GameUI.cs と同じ式
    /// (差額 = max(0, 新レシピの現在価格 − PaidAmount)) を Core の部品で組み直して仕様を固定する。
    /// GameUI.cs 側の式が変わってもこのテストは検知できない。Core へ移す (例: FactorySim.TrySwitchRecipe) と、
    /// UI とテストが同じコードを通るようになる。
    /// </summary>
    public class RecipeSwitchPricingTests
    {
        /// <summary>GameUI.cs のレシピ切替と同じ手順 (Core の公開 API だけで組み立てた写し)。</summary>
        private static bool SwitchRecipe(GameState s, PlacedFacility f, ResourceId newRecipe)
        {
            if (f.Recipe == newRecipe) return false;
            double newPrice = FactorySim.FacilityCost(f.Kind, newRecipe, FactorySim.CountOwned(s, f.Kind, newRecipe), s);
            double charge = Math.Max(0, newPrice - f.PaidAmount);
            if (s.Credits < charge) return false;
            s.Credits -= charge;
            f.PaidAmount += charge;
            f.Recipe = newRecipe;
            return true;
        }

        /// <summary>GameUI.cs の設置と同じ手順。</summary>
        private static PlacedFacility Buy(GameState s, int x, int y, FacilityKind kind, ResourceId recipe)
        {
            double cost = FactorySim.FacilityCost(kind, recipe, FactorySim.CountOwned(s, kind, recipe), s);
            Assert.True(s.Credits >= cost, "test setup: not enough credits");
            s.Credits -= cost;
            var f = new PlacedFacility { Kind = kind, Recipe = recipe, PaidAmount = cost };
            s.Facilities[s.CellIndex(x, y)] = f;
            return f;
        }

        [Fact]
        public void FacilityCost_GrowsWithSameRecipeCount_AndBeltIsFlat()
        {
            double prev = 0;
            for (int n = 0; n < 6; n++)
            {
                double c = FactorySim.FacilityCost(FacilityKind.Smelter, ResourceId.Steel, n);
                Assert.True(c > prev);
                prev = c;
                Assert.Equal(15, FactorySim.FacilityCost(FacilityKind.Belt, null, n));
            }
        }

        [Fact]
        public void Charge_IsDifferenceToNewRecipePrice_NeverNegative()
        {
            var s = TestWorld.Empty();
            s.Credits = 1e9;
            for (int i = 0; i < 3; i++) Buy(s, i, 0, FacilityKind.Smelter, ResourceId.Steel);

            // 既定レシピ (鉄) は所有0基なので基準価格 180 で買える
            var f = Buy(s, 5, 5, FacilityKind.Smelter, ResourceId.Iron);
            Assert.Equal(180, f.PaidAmount);

            double steelPrice = FactorySim.FacilityCost(FacilityKind.Smelter, ResourceId.Steel,
                FactorySim.CountOwned(s, FacilityKind.Smelter, ResourceId.Steel), s);
            double before = s.Credits;
            Assert.True(SwitchRecipe(s, f, ResourceId.Steel));
            Assert.Equal(steelPrice - 180, before - s.Credits, 6);

            // 安いレシピへ戻すときは差額 0 (返金もしない)
            before = s.Credits;
            Assert.True(SwitchRecipe(s, f, ResourceId.Copper));
            Assert.Equal(before, s.Credits);
        }

        [Fact]
        public void PlaceCheapThenSwitch_CostsAtLeastDirectPurchase()
        {
            var s = TestWorld.Empty();
            s.Credits = 1e9;
            for (int i = 0; i < 4; i++) Buy(s, i, 0, FacilityKind.Assembler, ResourceId.HullPanel);
            double direct = FactorySim.FacilityCost(FacilityKind.Assembler, ResourceId.HullPanel,
                FactorySim.CountOwned(s, FacilityKind.Assembler, ResourceId.HullPanel), s);

            double before = s.Credits;
            var f = Buy(s, 5, 5, FacilityKind.Assembler, ResourceId.IndustrialMachine);
            Assert.True(SwitchRecipe(s, f, ResourceId.HullPanel));
            Assert.True(before - s.Credits >= direct - 1e-6,
                $"switch path paid {before - s.Credits}, direct purchase is {direct}");
        }

        [Fact]
        public void PaidAmount_IsMonotonic_AndRefundNeverExceedsWhatWasPaid()
        {
            var s = TestWorld.Empty();
            s.Credits = 1e9;
            for (int i = 0; i < 3; i++) Buy(s, i, 0, FacilityKind.Processor, ResourceId.Motor);
            for (int i = 0; i < 2; i++) Buy(s, i, 1, FacilityKind.Processor, ResourceId.Gear);

            double start = s.Credits;
            var f = Buy(s, 5, 5, FacilityKind.Processor, ResourceId.IronPlate);
            var sequence = new[] { ResourceId.Gear, ResourceId.Wire, ResourceId.Motor, ResourceId.IronPlate, ResourceId.Motor, ResourceId.Bolt };
            double prevPaid = f.PaidAmount;
            foreach (var r in sequence)
            {
                SwitchRecipe(s, f, r);
                Assert.True(f.PaidAmount >= prevPaid, $"PaidAmount decreased when switching to {r}");
                prevPaid = f.PaidAmount;
                Assert.Equal(start - s.Credits, f.PaidAmount, 6); // 払った総額 = PaidAmount
            }
            // 撤去の返金は PaidAmount の50% (GameUI.cs と同じ) なので、払った総額を超えない
            Assert.True(f.PaidAmount / 2 <= start - s.Credits);
        }
    }
}

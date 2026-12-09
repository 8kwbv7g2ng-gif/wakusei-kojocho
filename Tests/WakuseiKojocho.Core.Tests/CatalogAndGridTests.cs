using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>過去のレビューで見つかった構造的なバグの回帰テスト (資源カタログ・鉱脈・グリッド)。</summary>
    public class CatalogAndGridTests
    {
        [Fact]
        public void Catalog_CoversEveryResourceId()
        {
            foreach (ResourceId id in Enum.GetValues(typeof(ResourceId)))
                Assert.True(ResourceCatalog.All.ContainsKey(id), $"{id} missing");
        }

        [Fact]
        public void Recipes_OnlyUseLowerTiers()
        {
            foreach (var def in ResourceCatalog.All.Values)
                foreach (var input in def.Recipe.Keys)
                    Assert.True(ResourceCatalog.All[input].Tier <= def.Tier,
                        $"{def.Id} uses higher-tier input {input}");
        }

        [Fact]
        public void NoDeadEndIntermediates()
        {
            // 製品以外はどこかのレシピで使われること (レビュー第1弾: 行き止まり資源5種)
            var used = new HashSet<ResourceId>(ResourceCatalog.All.Values.SelectMany(d => d.Recipe.Keys));
            foreach (var def in ResourceCatalog.All.Values)
                if (def.Tier != ResourceTier.Product)
                    Assert.True(used.Contains(def.Id), $"{def.Id} is never consumed");
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void EveryPlanet_HasVeinsOfEachUnlockedOre_AtStartAndAfterEachUnlock(int planet)
        {
            // レビュー第3弾: 3惑星目でチタン鉱石が保証されず脱出できない恐れがあった (フェーズ2: 解放のたびに保証)
            var s = new GameState { PlanetIndex = planet };
            PlanetSetup.InitNewGame(s);
            AssertPoolPresent(s);
            s.Credits = 1e9;
            while (OreUnlock.TryUnlockNext(s)) AssertPoolPresent(s);
            Assert.Equal(OreUnlock.Order.Length, s.OresUnlocked);
            Assert.Equal(Board.FieldMax, Board.FieldSize(s));
        }

        private static void AssertPoolPresent(GameState s)
        {
            var present = new HashSet<ResourceId>(s.Veins.Values);
            for (int i = 0; i < s.OresUnlocked; i++)
                Assert.True(present.Contains(OreUnlock.Order[i]), $"planet {s.PlanetIndex} ores {s.OresUnlocked}: no {OreUnlock.Order[i]} vein");
            foreach (var ore in present)
                Assert.True(OreUnlock.IsUnlocked(s, ore), $"{ore} vein before it is unlocked");
            foreach (var cell in s.Veins.Keys)
            {
                Assert.Equal(Stage.Mining, Board.StageOf(cell));
                Assert.True(Board.InBounds(s, cell));
                Assert.NotEqual(Board.PortCell, cell);
            }
        }

        [Fact]
        public void HullAndRocketChains_AreBuildableOnEveryPlanetAtMaxGrid()
        {
            // 惑星専用部品を含め、その惑星の必要数の内訳に出る部品はすべて作れること
            for (int planet = 0; planet < 6; planet++)
            {
                var pool = new HashSet<ResourceId>(OreUnlock.Order);
                var s = TestWorld.Empty(planet: planet);
                foreach (var part in FactorySim.ShipRequirementBreakdown(s))
                {
                    Assert.True(PlanetSetup.IsRecipeAvailable(planet, part.Part), $"planet {planet}: {part.Part} is needed but not available");
                    foreach (var raw in RawInputs(part.Part))
                        Assert.True(pool.Contains(raw), $"planet {planet}: {part.Part} needs {raw}");
                }
            }
        }

        private static IEnumerable<ResourceId> RawInputs(ResourceId id)
        {
            var def = ResourceCatalog.All[id];
            if (def.Tier == ResourceTier.Raw) { yield return id; yield break; }
            foreach (var input in def.Recipe.Keys)
                foreach (var r in RawInputs(input)) yield return r;
        }

        [Fact]
        public void OreUnlock_KeepsFacilityPositions_AndGrowsTheFieldByOneRing()
        {
            // レビュー第1弾: セルキーが広さ依存で、拡張すると設備の位置がずれていた。フェーズ2でも中央固定の座標で保つ
            var s = new GameState();
            PlanetSetup.InitNewGame(s);
            int cell = TestWorld.Place(s, 2, 3, FacilityKind.Smelter, ResourceId.Iron);
            int before = Board.FieldSize(s);
            s.Credits = OreUnlock.NextCost(s);
            Assert.True(OreUnlock.TryUnlockNext(s));
            Assert.Equal(before + 2, Board.FieldSize(s));
            Assert.Equal(0, s.Credits);
            Assert.Equal((2, 3), GameState.CellXY(cell));
            Assert.True(s.Facilities.ContainsKey(cell));
        }

        [Fact]
        public void ProportionalAllocation_SharesScarceInput()
        {
            // レビュー第1弾: 先に処理された設備が共有の材料を全部持っていき、他が一生動かなかった
            var s = TestWorld.Empty();
            TestWorld.Comb(s, new[]
            {
                (FacilityKind.Miner, ResourceId.IronOre, 1),
                (FacilityKind.Smelter, ResourceId.Iron, 1),
                (FacilityKind.Processor, ResourceId.IronPlate, 3),
                (FacilityKind.Processor, ResourceId.Pipe, 3),
                (FacilityKind.Smelter, ResourceId.Steel, 3),
                (FacilityKind.Miner, ResourceId.Coal, 1),
            });
            TestWorld.RunOnline(s, 1.0, 1800);
            Assert.True(s.Get(ResourceId.IronPlate) > 0);
            Assert.True(s.Get(ResourceId.Pipe) > 0);
            Assert.True(s.Get(ResourceId.Steel) > 0);
        }

        [Fact]
        public void EveryPlacedProducer_Runs_WithoutBeltsOrPort()
        {
            // フェーズ2: ベルトと接続は廃止。置いた設備は共有の在庫で全部動く
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[]
            {
                (FacilityKind.Miner, ResourceId.IronOre, 1),
                (FacilityKind.Smelter, ResourceId.Iron, 1),
            });
            FactorySim.Tick(s, 1.0);
            foreach (var c in cells) Assert.True(s.Facilities[c].Utilization > 0);
            Assert.Equal(Stage.Mining, Board.StageOf(cells[0]));
            Assert.Equal(Stage.Smelting, Board.StageOf(cells[1]));
        }
    }
}

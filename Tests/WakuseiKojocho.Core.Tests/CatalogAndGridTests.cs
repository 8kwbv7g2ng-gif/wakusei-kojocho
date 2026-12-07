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
        public void EveryPlanet_GuaranteesItsVeinPool_AtStartAndAfterEachExpansion(int planet)
        {
            // レビュー第3弾: 3惑星目でチタン鉱石が保証されず脱出できない恐れがあった
            var s = new GameState { PlanetIndex = planet };
            PlanetSetup.InitNewGame(s);
            AssertPoolPresent(s);
            while (s.GridSize < FactorySim.GridSizeLimit)
            {
                s.GridSize++;
                PlanetSetup.OnGridExpanded(s);
                AssertPoolPresent(s);
            }
        }

        private static void AssertPoolPresent(GameState s)
        {
            var present = new HashSet<ResourceId>(s.Veins.Values);
            foreach (var r in PlanetSetup.VeinPool(s.PlanetIndex, s.GridSize))
                Assert.True(present.Contains(r), $"planet {s.PlanetIndex} {s.GridSize}x{s.GridSize}: no {r} vein");
            foreach (var cell in s.Veins.Keys)
            {
                var (x, y) = GameState.CellXY(cell);
                Assert.True(s.InBounds(x, y));
                Assert.False(s.Facilities.ContainsKey(cell) && s.Facilities[cell].Kind == FacilityKind.Port,
                    "a vein was seeded under the port");
            }
        }

        [Fact]
        public void HullAndRocketChains_AreBuildableOnEveryPlanetAtMaxGrid()
        {
            // 惑星専用部品を含め、その惑星の必要数の内訳に出る部品はすべて作れること
            for (int planet = 0; planet < 6; planet++)
            {
                var pool = new HashSet<ResourceId>(PlanetSetup.VeinPool(planet, FactorySim.GridSizeLimit));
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
        public void GridExpansion_KeepsFacilityPositions()
        {
            // レビュー第1弾: セルキーが GridSize 依存で、拡張すると設備の位置がずれていた
            var s = TestWorld.Empty(gridSize: 5);
            int cell = TestWorld.Place(s, 2, 3, FacilityKind.Smelter, ResourceId.Iron);
            s.GridSize = 6;
            PlanetSetup.OnGridExpanded(s);
            Assert.Equal((2, 3), GameState.CellXY(cell));
            Assert.Equal(cell, s.CellIndex(2, 3));
            Assert.True(s.Facilities.ContainsKey(s.CellIndex(2, 3)));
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
        public void CombLayout_HasNoAdjacencyBonus_AndIsFullyConnected()
        {
            // パリティテストの前提 (隣接ボーナス 0・全設備がポートに繋がる) を確かめる
            var s = TestWorld.Empty();
            var list = new List<(FacilityKind, ResourceId, int)>();
            var recipes = new[] { ResourceId.IronOre, ResourceId.Iron, ResourceId.IronPlate, ResourceId.FuelTank, ResourceId.Pipe };
            for (int i = 0; i < 24; i++)
            {
                var r = recipes[i % recipes.Length];
                list.Add((ResourceCatalog.All[r].MadeBy, r, 1));
            }
            var cells = TestWorld.Comb(s, list);
            var connected = FactorySim.ConnectedCells(s);
            foreach (var c in cells)
            {
                Assert.Contains(c, connected);
                Assert.Equal(0, FactorySim.AdjacencyBonus(s, c, connected));
            }
        }
    }
}

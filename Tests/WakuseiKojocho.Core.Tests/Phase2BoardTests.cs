using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>フェーズ2: 採掘フィールドと鉱石の解放・ステージ・設置・港の強化・ピッケル・版9への移行。</summary>
    public class Phase2BoardTests
    {
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true };

        private static GameState NewGame(int planet = 0)
        {
            var s = new GameState { PlanetIndex = planet };
            PlanetSetup.InitNewGame(s);
            return s;
        }

        // ---------------- フィールド ----------------

        [Fact]
        public void Field_StartsAt13_GrowsByOneRingPerUnlock_UpTo29()
        {
            Assert.Equal(13, Board.FieldSize(1));
            Assert.Equal(15, Board.FieldSize(2));
            Assert.Equal(29, Board.FieldSize(OreUnlock.Order.Length));
            Assert.Equal(Board.FieldMax, Board.FieldSize(99));
            Assert.True(Board.FieldMax <= Board.Stride);
        }

        [Fact]
        public void Bounds_AreCenteredOnThePort()
        {
            var s = NewGame();
            var (x0, y0, size) = Board.Bounds(s, Stage.Mining);
            Assert.Equal(13, size);
            Assert.Equal(Board.Center, x0 + size / 2);
            Assert.Equal(Board.Center, y0 + size / 2);
            Assert.Equal(Board.PortCell, Board.Cell(Stage.Mining, Board.Center, Board.Center));
            Assert.True(Board.InBounds(s, Stage.Mining, x0, y0));
            Assert.False(Board.InBounds(s, Stage.Mining, x0 - 1, y0));
            Assert.Equal((0, 0, Board.StageSize), Board.Bounds(s, Stage.Assembly));
        }

        [Fact]
        public void CellKeys_DoNotCollideAcrossStages()
        {
            int a = Board.Cell(Stage.Smelting, 3, 5);
            Assert.Equal(Stage.Smelting, Board.StageOf(a));
            Assert.Equal((3, 5), Board.XY(a));
            Assert.NotEqual(a, Board.Cell(Stage.Processing, 3, 5));
            Assert.Equal(Stage.Mining, Board.StageOf(Board.Cell(Stage.Mining, Board.FieldMax - 1, Board.FieldMax - 1)));
        }

        // ---------------- 鉱石の解放 ----------------

        [Fact]
        public void NewGame_StartsWithThreeIronVeinsOnly_NearThePortButNotOnIt()
        {
            var s = NewGame();
            Assert.Equal(1, s.OresUnlocked);
            Assert.Equal(OreUnlock.FirstVeins, s.Veins.Count);
            Assert.All(s.Veins, kv => Assert.Equal(ResourceId.IronOre, kv.Value));
            Assert.All(s.Veins.Keys, c =>
            {
                var (x, y) = Board.XY(c);
                Assert.InRange(Board.Ring(x, y), 2, (Board.FirstFieldSize - 1) / 2);
            });
            Assert.Empty(s.Facilities);
        }

        [Fact]
        public void Unlock_FollowsTheOrder_CostsEscalate_AndNewVeinsAppearOnTheNewRing()
        {
            var s = NewGame();
            for (int i = 1; i < OreUnlock.Costs.Length; i++) Assert.True(OreUnlock.Costs[i] > OreUnlock.Costs[i - 1]);
            Assert.Equal(ResourceId.CopperOre, OreUnlock.Next(s));
            Assert.Equal(100, OreUnlock.NextCost(s));

            s.Credits = 99;
            Assert.False(OreUnlock.TryUnlockNext(s));
            Assert.Equal(1, s.OresUnlocked);

            s.Credits = 100;
            Assert.True(OreUnlock.TryUnlockNext(s));
            Assert.Equal(0, s.Credits);
            Assert.True(OreUnlock.IsUnlocked(s, ResourceId.CopperOre));
            var copper = s.Veins.Where(kv => kv.Value == ResourceId.CopperOre).Select(kv => kv.Key).ToList();
            Assert.Equal(OreUnlock.VeinsPerUnlock, copper.Count);
            int ring = (Board.FieldSize(s) - 1) / 2;
            Assert.All(copper, c => { var (x, y) = Board.XY(c); Assert.Equal(ring, Board.Ring(x, y)); });
        }

        [Fact]
        public void Unlock_StopsAtTheLastOre()
        {
            var s = NewGame();
            s.Credits = 1e9;
            while (OreUnlock.TryUnlockNext(s)) { }
            Assert.Equal(OreUnlock.Order.Length, s.OresUnlocked);
            Assert.Null(OreUnlock.Next(s));
            Assert.Equal(0, OreUnlock.NextCost(s));
            Assert.Equal(ResourceId.UraniumOre, OreUnlock.Order[OreUnlock.Order.Length - 1]);
        }

        [Fact]
        public void Unlock_IsPerPlanet_EscapeResetsToThePlanetsStart()
        {
            var s = NewGame();
            s.Credits = 1e9;
            OreUnlock.TryUnlockNext(s);
            OreUnlock.TryUnlockNext(s);
            Assert.Equal(3, s.OresUnlocked);

            foreach (var part in FactorySim.ShipRequirementBreakdown(s)) s.AddShipped(part.Part, part.Need);
            Assert.True(FactorySim.CanEscape(s));
            FactorySim.Escape(s);
            Assert.Equal(1, s.PlanetIndex);
            Assert.Equal(OreUnlock.PreUnlocked(1), s.OresUnlocked);
            Assert.All(s.Veins.Values, ore => Assert.True(OreUnlock.IsUnlocked(s, ore)));
            Assert.Equal(1, OreUnlock.PreUnlocked(0));
            Assert.Equal(OreUnlock.Order.Length - 1, OreUnlock.PreUnlocked(2));
        }

        [Fact]
        public void SameField_ForTheSamePlanet()
        {
            var a = NewGame(1);
            var b = NewGame(1);
            Assert.Equal(a.Veins.OrderBy(kv => kv.Key), b.Veins.OrderBy(kv => kv.Key));
        }

        // ---------------- 設置 ----------------

        [Fact]
        public void Placement_EachKindGoesOnItsOwnStage()
        {
            var s = NewGame();
            s.Credits = 1e9;
            int vein = s.Veins.Keys.First();
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, Board.Cell(Stage.Smelting, 0, 0), FacilityKind.Miner));
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, Board.Cell(Stage.Mining, 0, 0), FacilityKind.Smelter));
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, Board.Cell(Stage.Smelting, Board.StageSize, 0), FacilityKind.Smelter));
            Assert.Equal(PlaceResult.Placed, Placement.Place(s, vein, FacilityKind.Miner, out double minerCost));
            Assert.Equal(60, minerCost);
            Assert.Equal(ResourceId.IronOre, s.Facilities[vein].Recipe);
            Assert.Equal(PlaceResult.Occupied, Placement.Check(s, vein, FacilityKind.Miner));
            int smelter = Board.Cell(Stage.Smelting, 2, 2);
            Assert.Equal(PlaceResult.Placed, Placement.Place(s, smelter, FacilityKind.Smelter, out _));
            Assert.Equal(ResourceId.Iron, s.Facilities[smelter].Recipe);
        }

        [Fact]
        public void Placement_MinerNeedsAVein_PortCellIsTaken_AssemblerIsLocked()
        {
            var s = NewGame();
            s.Credits = 1e9;
            int empty = Board.Cell(Stage.Mining, Board.Center + 1, Board.Center);
            Assert.False(s.Veins.ContainsKey(empty));
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, empty, FacilityKind.Miner));
            Assert.Equal(PlaceResult.Occupied, Placement.Check(s, Board.PortCell, FacilityKind.Miner));
            Assert.Equal(PlaceResult.Locked, Placement.Check(s, Board.Cell(Stage.Assembly, 0, 0), FacilityKind.Assembler));
            // ベルト (第3弾): 採掘場には置けない。精錬などのステージはベルト輸送の解放まで置けない
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, Board.Cell(Stage.Mining, Board.Center - 1, Board.Center), FacilityKind.Belt));
            Assert.Equal(PlaceResult.Locked, Placement.Check(s, Board.Cell(Stage.Smelting, 0, 0), FacilityKind.Belt));
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, Board.Cell(Stage.Smelting, 0, 0), FacilityKind.Port));
        }

        [Fact]
        public void Placement_NoCredits_ChangesNothing_FreePlacementIsUsedFirst()
        {
            var s = NewGame();
            int cell = Board.Cell(Stage.Smelting, 0, 0);
            Assert.Equal(PlaceResult.NoCredits, Placement.Place(s, cell, FacilityKind.Smelter, out _));
            Assert.Empty(s.Facilities);

            s.FreePlacements = 1;
            Assert.Equal(0, Placement.Cost(s, cell, FacilityKind.Smelter));
            Assert.Equal(PlaceResult.Placed, Placement.Place(s, cell, FacilityKind.Smelter, out double cost));
            Assert.Equal(0, cost);
            Assert.Equal(0, s.FreePlacements);
        }

        [Fact]
        public void FreeCells_ListsTheStageInReadingOrder_AndSkipsTaken()
        {
            var s = NewGame();
            TestWorld.Place(s, 0, 0, FacilityKind.Processor, ResourceId.IronPlate);
            var free = Board.FreeCells(s, Stage.Processing).ToList();
            Assert.Equal(Board.StageSize * Board.StageSize - 1, free.Count);
            Assert.Equal(Board.Cell(Stage.Processing, 1, 0), free[0]);
            Assert.Empty(Board.FreeCells(s, Stage.Mining));
            Assert.Equal(1, Board.CountOn(s, Stage.Processing));
        }

        // ---------------- 港の強化 ----------------

        [Fact]
        public void PortUpgrade_RaisesTheShipRate()
        {
            var s = TestWorld.Empty();
            Assert.Equal(0.5, FactorySim.ShipRatePerSecond(s));
            Assert.Equal(300, FactorySim.PortUpgradeCost(0));
            Assert.Equal(570, FactorySim.PortUpgradeCost(1));
            s.Credits = 299;
            Assert.False(FactorySim.TryUpgradePort(s));
            s.Credits = 300;
            Assert.True(FactorySim.TryUpgradePort(s));
            Assert.Equal(1, s.PortLevel);
            Assert.Equal(1.0, FactorySim.ShipRatePerSecond(s));

            s.Inventory[ResourceId.IndustrialMachine] = 100;
            FactorySim.Tick(s, 10);
            Assert.Equal(90, s.Get(ResourceId.IndustrialMachine), 9); // 1個/秒 x 10秒
        }

        // ---------------- ピッケル ----------------

        [Fact]
        public void Pickaxe_TiersNamesAndSpeed()
        {
            Assert.Equal(7, TapSystem.PickaxeNames.Length);
            Assert.Equal("石のピッケル", TapSystem.PickaxeName(0));
            Assert.Equal("ドリル", TapSystem.PickaxeName(TapSystem.PickaxeMaxLevel));
            Assert.Equal(2.0, TapSystem.PickaxeSwingsPerSecond(0));
            Assert.Equal(3.5, TapSystem.PickaxeSwingsPerSecond(TapSystem.PickaxeMaxLevel));

            var s = TestWorld.Empty();
            s.Credits = 1e9;
            for (int i = 0; i < TapSystem.PickaxeMaxLevel; i++) Assert.True(TapSystem.TryUpgradePickaxe(s));
            Assert.False(TapSystem.CanUpgradePickaxe(s));
            Assert.False(TapSystem.TryUpgradePickaxe(s));
            Assert.Equal(1 + 0.5 * TapSystem.PickaxeMaxLevel, TapSystem.TapPower(s), 9);
        }

        [Fact]
        public void PickaxeSwing_HoldRepeatsAtTheSwingSpeed()
        {
            var swing = new TapSystem.PickaxeSwing();
            Assert.True(swing.Press(0)); // 押した瞬間に1回
            int n = 0;
            for (int i = 0; i < 100; i++) n += swing.Tick(0, 0.01); // 1秒押しっぱなし
            Assert.Equal(2, n); // 毎秒2回
            swing.Release();
            n = 0;
            for (int i = 0; i < 100; i++) n += swing.Tick(0, 0.01);
            Assert.Equal(0, n);
        }

        [Fact]
        public void PickaxeSwing_MashingIsCappedButFasterThanHolding()
        {
            var swing = new TapSystem.PickaxeSwing();
            int swings = 0;
            // 0.1秒ごとに押して離す (毎秒10回の連打) を1秒
            for (int i = 0; i < 10; i++)
            {
                if (swing.Press(0)) swings++;
                swing.Tick(0, 0.05);
                swing.Release();
                swing.Tick(0, 0.05);
            }
            Assert.InRange(swings, 3, 4); // 最短間隔 0.25 秒 (長押し 0.5 秒の半分)
        }

        // ---------------- 版8 → 版9 ----------------

        private static GameState Load(string json) => SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opts));

        [Fact]
        public void V8Board_IsMovedToStages_BeltsAndUnplaceableRefunded_ExtraPortsBecomeLevels()
        {
            int miner = (int)FacilityKind.Miner, smelter = (int)FacilityKind.Smelter, belt = (int)FacilityKind.Belt, port = (int)FacilityKind.Port;
            int iron = (int)ResourceId.IronOre, copper = (int)ResourceId.CopperOre;
            string json = "{\"version\":8,\"gridSize\":6,\"planetIndex\":0,\"credits\":1000," +
                "\"facilities\":[" +
                $"{{\"cell\":0,\"kind\":{port},\"level\":1,\"paidAmount\":0}}," +
                $"{{\"cell\":1,\"kind\":{belt},\"level\":1,\"paidAmount\":15}}," +
                $"{{\"cell\":2,\"kind\":{belt},\"level\":1,\"paidAmount\":15}}," +
                $"{{\"cell\":3,\"kind\":{port},\"level\":1,\"paidAmount\":300}}," +
                $"{{\"cell\":4,\"kind\":{smelter},\"recipe\":{(int)ResourceId.Steel},\"level\":3,\"paidAmount\":180}}," +
                $"{{\"cell\":16,\"kind\":{miner},\"recipe\":{iron},\"level\":2,\"paidAmount\":60}}," +
                $"{{\"cell\":17,\"kind\":{miner},\"recipe\":{copper},\"level\":1,\"paidAmount\":60}}," +
                $"{{\"cell\":18,\"kind\":{miner},\"recipe\":{copper},\"level\":1,\"paidAmount\":60}}," +
                $"{{\"cell\":19,\"kind\":{miner},\"recipe\":{copper},\"level\":1,\"paidAmount\":60}}]," +
                $"\"veins\":[{{\"cell\":16,\"resource\":{iron}}},{{\"cell\":17,\"resource\":{copper}}},{{\"cell\":18,\"resource\":{copper}}},{{\"cell\":19,\"resource\":{copper}}}]," +
                $"\"cellOrnaments\":[{{\"cell\":4,\"code\":0}},{{\"cell\":1,\"code\":0}}]," +
                $"\"tutorialStep\":{(int)TutorialStep.ConnectLine},\"milestonesDone\":[\"grid_6\"]}}";
            var s = Load(json);

            Assert.Equal(2, s.OresUnlocked);                 // 銅の鉱脈があった → 銅まで解放
            Assert.Equal(1, s.PortLevel);                    // 2基目のポート → 強化1段
            Assert.DoesNotContain(s.Facilities.Values, f => f.Kind == FacilityKind.Belt || f.Kind == FacilityKind.Port);

            var miners = s.Facilities.Where(kv => kv.Value.Kind == FacilityKind.Miner).ToList();
            Assert.Equal(3, miners.Count);                   // 鉄1 + 銅2 (銅の鉱脈は2つ)。3基目の銅は返金
            Assert.All(miners, kv => Assert.Equal(s.Veins[kv.Key], kv.Value.Recipe));
            Assert.Equal(2, miners.Single(kv => kv.Value.Recipe == ResourceId.IronOre).Value.Level);

            var sm = Assert.Single(s.Facilities, kv => kv.Value.Kind == FacilityKind.Smelter);
            Assert.Equal(Board.Cell(Stage.Smelting, 0, 0), sm.Key);
            Assert.Equal(ResourceId.Steel, sm.Value.Recipe);
            Assert.Equal(3, sm.Value.Level);
            Assert.True(s.CellOrnaments.ContainsKey(sm.Key));   // 精錬炉の装飾品は付け替え
            Assert.Equal(1, s.OrnamentInventory.Values.Sum());   // ベルトの装飾品は手持ちに戻る

            // 返金: ベルト 15 x 2 + 載せられなかった採掘機の投資額
            var lost = new PlacedFacility { Kind = FacilityKind.Miner, Recipe = ResourceId.CopperOre, Level = 1, PaidAmount = 60 };
            Assert.Equal(1000 + 30 + FactorySim.FacilityInvestment(lost), s.Credits, 9);

            Assert.Equal(TutorialStep.UnlockOre, s.TutorialStep);
            Assert.Contains(Milestones.OresUnlock, s.MilestonesDone);
            Assert.DoesNotContain("grid_6", s.MilestonesDone);

            // 保存し直すと版9。もう一度読んでも移行は走らない (位置が変わらない)
            var back = SaveFormat.FromData(SaveFormat.ToData(s));
            Assert.Equal(SaveFormat.CurrentVersion, SaveFormat.ToData(s).version);
            Assert.Equal(s.Facilities.Keys.OrderBy(k => k), back.Facilities.Keys.OrderBy(k => k));
            Assert.Equal(s.Credits, back.Credits);
        }

        [Fact]
        public void V9_RoundTrip_KeepsUnlocksAndPortLevel()
        {
            var s = NewGame();
            s.Credits = 1e6;
            OreUnlock.TryUnlockNext(s);
            FactorySim.TryUpgradePort(s);
            var back = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(SaveFormat.ToData(s), Opts), Opts));
            Assert.Equal(2, back.OresUnlocked);
            Assert.Equal(1, back.PortLevel);
            Assert.Equal(s.Veins.OrderBy(kv => kv.Key), back.Veins.OrderBy(kv => kv.Key));
        }

        // ---------------- チュートリアル ----------------

        [Fact]
        public void Tutorial_UnlockOreStep_FollowsPlaceMiner_AndCompletesOnTheFirstUnlock()
        {
            var s = NewGame();
            s.TutorialStep = TutorialStep.UnlockOre;
            Assert.False(TutorialDirector.IsStepComplete(s));
            s.Credits = OreUnlock.Costs[0];
            Assert.True(OreUnlock.TryUnlockNext(s));
            Assert.True(TutorialDirector.IsStepComplete(s));
            Assert.Contains("鉱石の解放", TutorialDirector.Lines[TutorialStep.UnlockOre]);
            Assert.Contains("精錬", TutorialDirector.Lines[TutorialStep.FirstSmelt]);
        }
    }
}

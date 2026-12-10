using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 第3弾の収取場所 (精錬・加工・組立の成果物はマスに貯まり、タップで受け取る・上限で止まる) と、
    /// ベルト輸送 (解放後、外周の搬出口までベルトでつないだ設備は在庫に直接入る) と、セーブ版10。
    /// </summary>
    public class CollectionAndBeltTests
    {
        private static GameState WithIronOre(double ore = 1e6)
        {
            var s = TestWorld.Empty();
            s.Add(ResourceId.IronOre, ore);
            return s;
        }

        [Fact]
        public void SmelterOutput_GoesToItsStock_NotToTheInventory()
        {
            var s = WithIronOre();
            int cell = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            TestWorld.RunOnline(s, 1.0, 100); // 0.25 個/秒 x 100 秒
            Assert.Equal(0, s.Get(ResourceId.Iron));
            Assert.Equal(25, s.Facilities[cell].Stock, 6);
            Assert.Equal(1e6 - 25, s.Get(ResourceId.IronOre), 6); // 材料は作った分だけ減る
            Assert.Equal(StallReason.None, s.Facilities[cell].Stall);
        }

        [Fact]
        public void Collect_MovesTheWholeStockIntoTheInventory()
        {
            var s = WithIronOre();
            int cell = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            TestWorld.RunOnline(s, 1.0, 100);
            double got = Collection.Collect(s, cell);
            Assert.Equal(25, got, 6);
            Assert.Equal(25, s.Get(ResourceId.Iron), 6);
            Assert.Equal(0, s.Facilities[cell].Stock);
            Assert.Equal(0, Collection.Collect(s, cell)); // 空なら 0
            Assert.Equal(0, Collection.Collect(s, Board.Cell(Stage.Smelting, 7, 7))); // 何も無いマス
        }

        [Fact]
        public void Cap_IsThirtyMinutesOfBaseOutput_AndScalesWithLevel()
        {
            Assert.Equal(450, Collection.Cap(new PlacedFacility { Kind = FacilityKind.Smelter, Recipe = ResourceId.Iron, Level = 1 }));
            Assert.Equal(900, Collection.Cap(new PlacedFacility { Kind = FacilityKind.Smelter, Recipe = ResourceId.Iron, Level = 2 }));
            Assert.Equal(225, Collection.Cap(new PlacedFacility { Kind = FacilityKind.Processor, Recipe = ResourceId.IronPlate, Level = 1 }));
            Assert.Equal(450, Collection.Cap(new PlacedFacility { Kind = FacilityKind.Processor, Recipe = ResourceId.Screw, Level = 1 })); // 2個ずつ作る
            Assert.Equal(113, Collection.Cap(new PlacedFacility { Kind = FacilityKind.Assembler, Recipe = ResourceId.RocketPart, Level = 1 }));
            Assert.Equal(0, Collection.Cap(new PlacedFacility { Kind = FacilityKind.Miner, Recipe = ResourceId.IronOre, Level = 1 }));
        }

        [Fact]
        public void FullStock_StopsTheFacility_AndItTakesNoMoreInput_UntilCollected()
        {
            var s = WithIronOre();
            int cell = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            TestWorld.RunOnline(s, 1.0, 1900); // 30 分で満杯 (450 個)
            var f = s.Facilities[cell];
            Assert.Equal(450, f.Stock, 6);
            Assert.True(Collection.IsFull(f));
            Assert.Equal(StallReason.StockFull, f.Stall);
            double ore = s.Get(ResourceId.IronOre);
            TestWorld.RunOnline(s, 1.0, 60);
            Assert.Equal(ore, s.Get(ResourceId.IronOre), 6); // 止まっている間は材料を取らない
            Assert.Equal(450, f.Stock, 6);

            Collection.Collect(s, cell);
            Assert.NotEqual(StallReason.StockFull, f.Stall);
            TestWorld.RunOnline(s, 1.0, 4);
            Assert.Equal(1, f.Stock, 6); // 受け取ったらまた動く
            Assert.Equal(StallReason.None, f.Stall);
        }

        [Fact]
        public void OfflineTick_FillsTheStockUpToTheCapAndStops()
        {
            var s = WithIronOre();
            int cell = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            FactorySim.Tick(s, 8 * 3600, offlineMode: true); // 8 時間の留守を1回で (オフライン効率 50%)
            Assert.Equal(450, s.Facilities[cell].Stock, 6);
            Assert.Equal(1e6 - 450, s.Get(ResourceId.IronOre), 6);
        }

        [Fact]
        public void DownstreamStarves_WhileTheMaterialSitsInTheStock()
        {
            var s = WithIronOre();
            int smelter = TestWorld.Place(s, 0, 0, FacilityKind.Smelter, ResourceId.Iron);
            int plate = TestWorld.Place(s, 0, 0, FacilityKind.Processor, ResourceId.IronPlate);
            TestWorld.RunOnline(s, 1.0, 60);
            Assert.Equal(0, s.Facilities[plate].Stock);
            Assert.Equal(StallReason.InputShortage, s.Facilities[plate].Stall);
            Assert.Equal(ResourceId.Iron, s.Facilities[plate].MissingInput);

            Collection.Collect(s, smelter); // 鉄を受け取ると加工機が動く
            TestWorld.RunOnline(s, 1.0, 8);
            Assert.True(s.Facilities[plate].Stock > 0);
        }

        [Fact]
        public void Miners_AreNotAffected()
        {
            var s = TestWorld.Empty();
            int miner = TestWorld.Place(s, 1, 0, FacilityKind.Miner, ResourceId.IronOre);
            TestWorld.RunOnline(s, 1.0, 10);
            Assert.Equal(10, s.Get(ResourceId.IronOre), 6);
            Assert.Equal(0, s.Facilities[miner].Stock);
        }

        [Fact]
        public void PartsProduced_CountsWhatGoesIntoTheStock()
        {
            var s = TestWorld.Empty();
            s.Add(ResourceId.Iron, 1000);
            TestWorld.Place(s, 0, 0, FacilityKind.Processor, ResourceId.IronPlate);
            TestWorld.RunOnline(s, 1.0, 80); // 0.125 個/秒 x 80 = 10
            Assert.Equal(10, s.TotalPartsProduced, 6); // 組立機の解放の条件は作った時点で数える
        }

        // ---------------- ベルト ----------------

        private static GameState Unlocked()
        {
            var s = WithIronOre();
            s.BeltTransport = true;
            s.Credits = 1e6;
            return s;
        }

        private static int Belt(GameState s, Stage stage, int x, int y)
        {
            int cell = Board.Cell(stage, x, y);
            Assert.Equal(PlaceResult.Placed, Placement.Place(s, cell, FacilityKind.Belt, out _));
            return cell;
        }

        [Fact]
        public void Unlock_NeedsTheAssemblerUnlockAndCredits()
        {
            var s = TestWorld.Empty();
            s.Credits = Belts.UnlockCost;
            Assert.False(Belts.CanUnlock(s));
            Assert.False(Belts.TryUnlock(s));
            s.TotalPartsProduced = Belts.RequiredParts;
            s.Credits = Belts.UnlockCost - 1;
            Assert.True(Belts.CanUnlock(s));
            Assert.False(Belts.TryUnlock(s));
            s.Credits = Belts.UnlockCost;
            Assert.True(Belts.TryUnlock(s));
            Assert.True(s.BeltTransport);
            Assert.Equal(0, s.Credits);
            Assert.False(Belts.CanUnlock(s)); // 二度は買えない
        }

        [Fact]
        public void Placement_BeltNeedsTheUnlock_AndOnlyOutsideTheMiningField()
        {
            var s = TestWorld.Empty();
            s.Credits = 1000;
            int cell = Board.Cell(Stage.Smelting, 2, 2);
            Assert.Equal(PlaceResult.Locked, Placement.Place(s, cell, FacilityKind.Belt, out _));
            s.BeltTransport = true;
            s.FreePlacements = 3;
            Assert.Equal(PlaceResult.Placed, Placement.Place(s, cell, FacilityKind.Belt, out double cost));
            Assert.Equal(Belts.BeltCost, cost);
            Assert.Equal(1000 - Belts.BeltCost, s.Credits);
            Assert.Equal(3, s.FreePlacements); // 設計図の無料枠は使わない
            Assert.Null(s.Facilities[cell].Recipe);
            Assert.Equal(Belts.BeltCost, s.Facilities[cell].PaidAmount);
            Assert.Equal(PlaceResult.Occupied, Placement.Check(s, cell, FacilityKind.Belt));
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, Board.Cell(Stage.Mining, Board.Center - 1, Board.Center), FacilityKind.Belt));
            Assert.Equal(PlaceResult.WrongCell, Placement.Check(s, Board.Cell(Stage.Smelting, 8, 0), FacilityKind.Belt)); // ステージの外
        }

        [Fact]
        public void ConnectedFacility_PutsItsOutputIntoTheInventory_AndFlushesTheOldStock()
        {
            var s = Unlocked();
            int smelter = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            TestWorld.RunOnline(s, 1.0, 40);
            Assert.Equal(10, s.Facilities[smelter].Stock, 6);

            // 外周 (x = 0) から (3, 3) の左隣まで、横に1列のベルト
            for (int x = 0; x <= 2; x++) Belt(s, Stage.Smelting, x, 3);
            Assert.True(Belts.IsConnected(s, smelter));
            TestWorld.RunOnline(s, 1.0, 40);
            Assert.Equal(0, s.Facilities[smelter].Stock);
            Assert.Equal(20, s.Get(ResourceId.Iron), 6); // 貯まっていた 10 + つないだ後の 10
            Assert.True(s.NetRates[ResourceId.Iron] > 0); // 在庫のレート表示にも出る
        }

        [Fact]
        public void BeltThatDoesNotReachTheEdge_DoesNotConnect()
        {
            var s = Unlocked();
            int smelter = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            int belt = Belt(s, Stage.Smelting, 2, 3); // 外周まで届かない
            Assert.False(Belts.IsBeltConnected(s, belt));
            Assert.False(Belts.IsConnected(s, smelter));
            TestWorld.RunOnline(s, 1.0, 40);
            Assert.Equal(10, s.Facilities[smelter].Stock, 6);
            Assert.Equal(0, s.Get(ResourceId.Iron));

            // 縦の列で外周 (y = 0) につなげば流れる (曲がっていてもよい)
            Belt(s, Stage.Smelting, 2, 2);
            Belt(s, Stage.Smelting, 2, 1);
            Belt(s, Stage.Smelting, 2, 0);
            Assert.True(Belts.IsBeltConnected(s, belt));
            Assert.True(Belts.IsConnected(s, smelter));
        }

        [Fact]
        public void DiagonalBelt_DoesNotConnect_AndBeltsDoNotReachOtherStages()
        {
            var s = Unlocked();
            int smelter = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            for (int x = 0; x <= 2; x++) Belt(s, Stage.Smelting, x, 2); // 斜め上の行までしか来ていない
            Assert.False(Belts.IsConnected(s, smelter));

            // 加工のステージのベルトは、精錬の設備をつながない (同じ座標でもステージが違う)
            int plate = TestWorld.Place(s, 3, 3, FacilityKind.Processor, ResourceId.IronPlate);
            for (int x = 0; x <= 2; x++) Belt(s, Stage.Processing, x, 3);
            Assert.True(Belts.IsConnected(s, plate));
            Assert.False(Belts.IsConnected(s, smelter));
        }

        [Fact]
        public void EdgeFacility_StillNeedsABelt()
        {
            var s = Unlocked();
            int smelter = TestWorld.Place(s, 0, 0, FacilityKind.Smelter, ResourceId.Iron);
            Assert.False(Belts.IsConnected(s, smelter)); // 外周にある設備でも、ベルトが無ければ収取場所に貯まる
            Belt(s, Stage.Smelting, 1, 0);
            Assert.True(Belts.IsConnected(s, smelter));
        }

        [Fact]
        public void Escape_LocksTheBeltsAgain()
        {
            var s = Unlocked();
            s.ShippedRocketParts = 1e9;
            s.ShippedHullPanels = 1e9;
            Assert.True(FactorySim.CanEscape(s));
            FactorySim.Escape(s);
            Assert.False(s.BeltTransport);
            Assert.Empty(s.Facilities);
        }

        [Fact]
        public void Clone_CopiesStockAndBelts()
        {
            var s = Unlocked();
            int smelter = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            s.Facilities[smelter].Stock = 12.5;
            var c = s.Clone();
            Assert.True(c.BeltTransport);
            Assert.Equal(12.5, c.Facilities[smelter].Stock);
        }

        // ---------------- セーブ ----------------

        private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true };

        private static GameState RoundTrip(GameState s)
        {
            string json = JsonSerializer.Serialize(SaveFormat.ToData(s), Opt);
            return SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opt));
        }

        [Fact]
        public void Save_KeepsStockBeltsAndTheUnlock()
        {
            var s = Unlocked();
            int smelter = TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
            s.Facilities[smelter].Stock = 123.25;
            int belt = Belt(s, Stage.Smelting, 0, 3);
            var data = SaveFormat.ToData(s);
            Assert.True(data.version >= 10); // 版10で追加した欄 (以降の版でも残る)
            var t = RoundTrip(s);
            Assert.True(t.BeltTransport);
            Assert.Equal(123.25, t.Facilities[smelter].Stock);
            Assert.Equal(FacilityKind.Belt, t.Facilities[belt].Kind);
            Assert.Null(t.Facilities[belt].Recipe);
            Assert.Equal(Belts.BeltCost, t.Facilities[belt].PaidAmount);
        }

        [Fact]
        public void Version9Save_LoadsWithEmptyStocks_AndUnlocksBeltsOnlyAfterTheAssembler()
        {
            foreach (var (parts, expectBelts) in new[] { (100.0, false), (Belts.RequiredParts, true) })
            {
                var s = WithIronOre();
                TestWorld.Place(s, 3, 3, FacilityKind.Smelter, ResourceId.Iron);
                s.TotalPartsProduced = parts;
                var data = SaveFormat.ToData(s);
                data.version = 9;
                data.beltTransport = false;
                foreach (var e in data.facilities) e.stock = 0;
                string json = JsonSerializer.Serialize(data, Opt)
                    .Replace(",\"beltTransport\":false", "").Replace(",\"stock\":0", ""); // 版9には無い欄
                Assert.DoesNotContain("beltTransport", json);
                var t = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opt));
                Assert.Equal(expectBelts, t.BeltTransport);
                Assert.All(t.Facilities.Values, f => Assert.Equal(0, f.Stock));
            }
        }

        [Fact]
        public void Tutorial_FirstSmelt_CompletesOnceTheIronIsCollected()
        {
            var s = WithIronOre();
            s.TutorialStep = TutorialStep.FirstSmelt;
            int smelter = TestWorld.Place(s, 0, 0, FacilityKind.Smelter, ResourceId.Iron);
            TestWorld.RunOnline(s, 1.0, 10);
            Assert.False(TutorialDirector.AdvanceIfComplete(s)); // 収取場所に貯まっただけではまだ
            Collection.Collect(s, smelter);
            Assert.True(TutorialDirector.AdvanceIfComplete(s));
            Assert.Equal(TutorialStep.MaintainIntro, s.TutorialStep);
        }
    }
}

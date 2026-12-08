using System;
using System.Collections.Generic;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>決まった数列を返す乱数 (抽選の境界を試す)。尽きたら 0.99 (= 外れ側) を返す。</summary>
    internal sealed class SeqRandom : Random
    {
        private readonly Queue<double> _values;
        public SeqRandom(params double[] values) { _values = new Queue<double>(values); }
        public override double NextDouble() => _values.Count > 0 ? _values.Dequeue() : 0.99;
        protected override double Sample() => NextDouble();
    }

    /// <summary>装飾品 (レアドロップ) の抽選・装着・生産への効果・セーブ。</summary>
    public class OrnamentTests
    {
        // ---- ドロップ抽選の境界 ----

        [Fact]
        public void TapChance_Boundary()
        {
            Assert.True(OrnamentDrops.TapHits(0));
            Assert.True(OrnamentDrops.TapHits(0.000199));   // 0.02%
            Assert.False(OrnamentDrops.TapHits(0.0002));
            Assert.False(OrnamentDrops.TapHits(0.001));     // 旧 0.1% の範囲はもう当たらない
            Assert.False(OrnamentDrops.TapHits(0.5));
        }

        [Fact]
        public void OfflineChance_Boundary_RequiresEightHours()
        {
            double eight = 8 * 3600;
            Assert.False(OrnamentDrops.OfflineHits(eight - 1, 0));       // 8時間未満は抽選なし
            Assert.True(OrnamentDrops.OfflineHits(eight, 0.299999));
            Assert.False(OrnamentDrops.OfflineHits(eight, 0.3));
            Assert.True(OrnamentDrops.OfflineHits(100 * 3600, 0.1));      // 上限を超えた不在でも抽選する
        }

        [Fact]
        public void RarityWeights_Boundary()
        {
            Assert.Equal(OrnamentRarity.Normal, OrnamentDrops.PickRarity(0));
            Assert.Equal(OrnamentRarity.Normal, OrnamentDrops.PickRarity(0.6999));
            Assert.Equal(OrnamentRarity.Rare, OrnamentDrops.PickRarity(0.70));
            Assert.Equal(OrnamentRarity.Rare, OrnamentDrops.PickRarity(0.9499));
            Assert.Equal(OrnamentRarity.Epic, OrnamentDrops.PickRarity(0.95));
            Assert.Equal(OrnamentRarity.Epic, OrnamentDrops.PickRarity(0.999999));
        }

        [Fact]
        public void SpecialistShare_And_Target_Boundary()
        {
            Assert.Equal(FacilityKind.Miner, OrnamentDrops.Pick(0, 0.4999, 0).Target);
            Assert.Null(OrnamentDrops.Pick(0, 0.5, 0).Target);                  // 0.5 以上は汎用品
            Assert.Equal(FacilityKind.Smelter, OrnamentDrops.Pick(0, 0, 0.25).Target);
            Assert.Equal(FacilityKind.Processor, OrnamentDrops.Pick(0, 0, 0.5).Target);
            Assert.Equal(FacilityKind.Assembler, OrnamentDrops.Pick(0, 0, 0.999999).Target);
            Assert.Equal(FacilityKind.Assembler, OrnamentDrops.Pick(0, 0, 1.0).Target); // 端は丸めて最後の種類
        }

        [Fact]
        public void TapMine_RollsOrnamentAfterStar_WithInjectedRng()
        {
            var s = TestWorld.Empty();
            // crit(外れ) → 星(外れ) → 装飾品(当たり) → レア度(レア) → 専用(はい) → 対象(精錬炉)
            var r = TapSystem.TapMine(s, ResourceId.IronOre, new SeqRandom(0.99, 0.99, 0.0001, 0.8, 0.1, 0.3));
            Assert.False(r.IsCritical);
            Assert.False(r.GotStarFragment);
            Assert.True(r.FoundOrnament.HasValue);
            var o = r.FoundOrnament.Value;
            Assert.Equal(OrnamentRarity.Rare, o.Rarity);
            Assert.Equal(FacilityKind.Smelter, o.Target);
            Assert.Equal(1, Ornaments.Count(s, o));

            var miss = TapSystem.TapMine(s, ResourceId.IronOre, new SeqRandom(0.99, 0.99, 0.001));
            Assert.Null(miss.FoundOrnament);
            Assert.Equal(1, Ornaments.TotalOwned(s));
        }

        [Fact]
        public void TapFacility_DropsAndAllowsDuplicates()
        {
            var s = TestWorld.Empty();
            Assert.Null(TapSystem.TapFacility(s, new SeqRandom(0.001)));
            var a = TapSystem.TapFacility(s, new SeqRandom(0, 0, 0.9, 0));  // ノーマル汎用
            var b = TapSystem.TapFacility(s, new SeqRandom(0, 0, 0.9, 0));
            Assert.Equal(new Ornament(OrnamentRarity.Normal), a);
            Assert.Equal(a, b);
            Assert.Equal(2, Ornaments.Count(s, a.Value)); // 重複可・上限なし
        }

        [Fact]
        public void OfflineApply_RollsOnlyAfterLongAbsence()
        {
            var s = TestWorld.Empty();
            Assert.Null(OfflineProgress.Apply(s, 8 * 3600 - 60, new SeqRandom(0)).FoundOrnament);
            var rep = OfflineProgress.Apply(s, 8 * 3600, new SeqRandom(0.1, 0.96, 0.7, 0));
            Assert.Equal(new Ornament(OrnamentRarity.Epic), rep.FoundOrnament);
            Assert.Null(OfflineProgress.Apply(s, 9 * 3600, new SeqRandom(0.3)).FoundOrnament);
        }

        // ---- 装着のきまり ----

        [Fact]
        public void BonusValues_PerRarityAndSpecialist()
        {
            Assert.Equal(0.30, new Ornament(OrnamentRarity.Normal).BonusFor(FacilityKind.Smelter), 12);
            Assert.Equal(0.50, new Ornament(OrnamentRarity.Rare).BonusFor(FacilityKind.Assembler), 12);
            Assert.Equal(0.80, new Ornament(OrnamentRarity.Epic).BonusFor(FacilityKind.Miner), 12);
            var rareMiner = new Ornament(OrnamentRarity.Rare, FacilityKind.Miner);
            Assert.Equal(0.70, rareMiner.BonusFor(FacilityKind.Miner), 12);
            Assert.Equal(0, rareMiner.BonusFor(FacilityKind.Smelter), 12);
            Assert.False(new Ornament(OrnamentRarity.Epic).CanAttachTo(FacilityKind.Belt));
            Assert.False(new Ornament(OrnamentRarity.Epic).CanAttachTo(FacilityKind.Port));
            foreach (var o in Ornament.All) Assert.Equal(o, Ornament.FromCode(o.Code));
        }

        [Fact]
        public void Attach_Swap_Detach_And_SpecialistRestriction()
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[]
            {
                (FacilityKind.Smelter, ResourceId.Iron, 1),
                (FacilityKind.Processor, ResourceId.Screw, 1)
            });
            var generic = new Ornament(OrnamentRarity.Normal);
            var smelterOnly = new Ornament(OrnamentRarity.Epic, FacilityKind.Smelter);
            Assert.False(Ornaments.TryAttach(s, cells[0], generic)); // 持っていない
            Ornaments.AddToInventory(s, generic);
            Ornaments.AddToInventory(s, smelterOnly);

            Assert.False(Ornaments.TryAttach(s, cells[1], smelterOnly)); // 加工機には付けられない
            Assert.False(Ornaments.TryAttach(s, s.CellIndex(1, 0), generic)); // ベルト
            Assert.False(Ornaments.TryAttach(s, s.CellIndex(5, 5), generic)); // 空きマス

            Assert.True(Ornaments.TryAttach(s, cells[0], generic));
            Assert.Equal(0, Ornaments.Count(s, generic));
            Assert.True(Ornaments.TryAttach(s, cells[0], smelterOnly)); // 付け替え: 前の品は手持ちに戻る
            Assert.Equal(1, Ornaments.Count(s, generic));
            Assert.Equal(smelterOnly, Ornaments.AttachedAt(s, cells[0]));
            Assert.Equal(1.0, Ornaments.Bonus(s, cells[0]), 12);
            Assert.Equal(2, Ornaments.TotalOwned(s));

            Assert.True(Ornaments.Detach(s, cells[0]));
            Assert.False(Ornaments.Detach(s, cells[0]));
            Assert.Equal(1, Ornaments.Count(s, smelterOnly));
            Assert.Empty(s.CellOrnaments);
        }

        // ---- 生産への効果 ----

        private static double ProducedInOneTick(GameState s, ResourceId id, double dt = 1.0)
        {
            var produced = new Dictionary<ResourceId, double>();
            FactorySim.Tick(s, dt, producedSink: produced);
            return produced.TryGetValue(id, out var v) ? v : 0;
        }

        [Fact]
        public void Ornament_MultipliesTickProduction_And_OutputRate()
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[]
            {
                (FacilityKind.Smelter, ResourceId.Iron, 2),
                (FacilityKind.Smelter, ResourceId.Copper, 2)
            });
            s.Add(ResourceId.IronOre, 1e6);
            s.Add(ResourceId.CopperOre, 1e6);
            double plainIron = ProducedInOneTick(s, ResourceId.Iron, 2.0);
            Assert.Equal(FactorySim.OutputRate(s, ResourceId.Iron, 2) * 2.0, plainIron, 9);

            var o = new Ornament(OrnamentRarity.Rare, FacilityKind.Smelter); // +70%
            Ornaments.AddToInventory(s, o);
            Assert.True(Ornaments.TryAttach(s, cells[0], o));
            var produced = new Dictionary<ResourceId, double>();
            FactorySim.Tick(s, 2.0, producedSink: produced);
            Assert.Equal(plainIron * 1.7, produced[ResourceId.Iron], 9);
            Assert.Equal(FactorySim.OutputRate(s, ResourceId.Copper, 2) * 2.0, produced[ResourceId.Copper], 9); // 隣のマスには効かない
            Assert.Equal(FactorySim.CellOutputRate(s, cells[0]) * 2.0, produced[ResourceId.Iron], 9);         // ツールチップの値と一致
        }

        [Fact]
        public void Ornament_IsSeparateMultiplierFromAdjacency()
        {
            // 隣接 +50% と装飾品 +50% は足し算 (x2.0) ではなく掛け算 (x2.25)
            var s = TestWorld.Empty();
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            int asm = TestWorld.Place(s, 1, 0, FacilityKind.Assembler, ResourceId.IndustrialMachine, 2);
            TestWorld.Place(s, 2, 0, FacilityKind.Processor, ResourceId.Gear);
            foreach (var input in ResourceCatalog.All[ResourceId.IndustrialMachine].Recipe) s.Add(input.Key, 1e6);
            s.Add(ResourceId.Iron, 1e6);
            Assert.Equal(0.5, FactorySim.AdjacencyBonus(s, asm), 12);
            Ornaments.AddToInventory(s, new Ornament(OrnamentRarity.Rare));
            Assert.True(Ornaments.TryAttach(s, asm, new Ornament(OrnamentRarity.Rare)));

            double baseRate = FactorySim.OutputRate(s, ResourceId.IndustrialMachine, 2);
            Assert.Equal(baseRate * 2.25, FactorySim.CellOutputRate(s, asm), 9);
            Assert.Equal(baseRate * 2.25, ProducedInOneTick(s, ResourceId.IndustrialMachine), 9);
        }

        [Fact]
        public void Escape_ReturnsAttachedOrnamentsToInventory()
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[] { (FacilityKind.Smelter, ResourceId.Iron, 1) });
            var o = new Ornament(OrnamentRarity.Epic);
            Ornaments.AddToInventory(s, o);
            Ornaments.TryAttach(s, cells[0], o);
            s.BoostCell = cells[0];
            s.BoostSecondsLeft = 100;
            s.ShippedRocketParts = 1e9; s.ShippedHullPanels = 1e9; s.ShippedColdHullPanels = 1e9; s.ShippedHeatRocketParts = 1e9;
            FactorySim.Escape(s);
            Assert.Empty(s.CellOrnaments);
            Assert.Equal(1, Ornaments.Count(s, o));
            Assert.False(PlayBoost.IsActive(s));
        }

        [Fact]
        public void ReleaseCell_ReturnsOrnament_AndEndsBoostOnThatCell()
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[]
            {
                (FacilityKind.Smelter, ResourceId.Iron, 1),
                (FacilityKind.Smelter, ResourceId.Copper, 1)
            });
            var o = new Ornament(OrnamentRarity.Rare);
            Ornaments.AddToInventory(s, o);
            Ornaments.TryAttach(s, cells[0], o);
            s.BoostCell = cells[1];
            s.BoostSecondsLeft = 100;

            s.Facilities.Remove(cells[0]);
            Ornaments.ReleaseCell(s, cells[0]);
            Assert.Equal(1, Ornaments.Count(s, o));
            Assert.True(PlayBoost.IsActive(s)); // 別のマスのブーストはそのまま

            s.Facilities.Remove(cells[1]);
            Ornaments.ReleaseCell(s, cells[1]);
            Assert.False(PlayBoost.IsActive(s));
        }

        // ---- セーブの往復 ----

        [Fact]
        public void Save_RoundTrip_KeepsOrnamentsAndBoost()
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[]
            {
                (FacilityKind.Smelter, ResourceId.Iron, 3),
                (FacilityKind.Miner, ResourceId.IronOre, 1)
            });
            Ornaments.AddToInventory(s, new Ornament(OrnamentRarity.Normal), 3);
            Ornaments.AddToInventory(s, new Ornament(OrnamentRarity.Epic, FacilityKind.Miner), 2);
            Ornaments.TryAttach(s, cells[1], new Ornament(OrnamentRarity.Epic, FacilityKind.Miner));
            s.RewardGaugeSeconds = 345.5;
            s.BoostCell = cells[0];
            s.BoostSecondsLeft = 123.25;
            s.Credits = 4567;

            var d = SaveFormat.ToData(s);
            Assert.Equal(SaveFormat.CurrentVersion, d.version);
            // JsonUtility と同じく公開フィールドを JSON にして戻す
            var opts = new JsonSerializerOptions { IncludeFields = true };
            var back = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(d, opts), opts));

            Assert.Equal(3, Ornaments.Count(back, new Ornament(OrnamentRarity.Normal)));
            Assert.Equal(1, Ornaments.Count(back, new Ornament(OrnamentRarity.Epic, FacilityKind.Miner)));
            Assert.Equal(new Ornament(OrnamentRarity.Epic, FacilityKind.Miner), Ornaments.AttachedAt(back, cells[1]));
            Assert.Equal(345.5, back.RewardGaugeSeconds, 12);
            Assert.Equal(cells[0], back.BoostCell);
            Assert.Equal(123.25, back.BoostSecondsLeft, 12);
            Assert.Equal(4567, back.Credits, 12);
            Assert.Equal(s.Facilities.Count, back.Facilities.Count);
            Assert.Equal(FactorySim.CellMultiplier(s, cells[1]), FactorySim.CellMultiplier(back, cells[1]), 12);
        }

        [Fact]
        public void Save_OldVersionWithoutNewFields_LoadsWithDefaults()
        {
            // 版2 のセーブ (装飾品・ブーストの欄なし)
            const string json = "{\"version\":2,\"credits\":10,\"gridSize\":10,\"inventory\":[],\"facilities\":[],\"veins\":[]}";
            var opts = new JsonSerializerOptions { IncludeFields = true };
            var s = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, opts));
            Assert.Equal(10, s.Credits, 12);
            Assert.Empty(s.OrnamentInventory);
            Assert.Empty(s.CellOrnaments);
            Assert.Equal(-1, s.BoostCell);
            Assert.False(PlayBoost.IsActive(s));
            Assert.Equal(0, s.RewardGaugeSeconds, 12);
        }
    }

    /// <summary>プレイ時間ブースト (ごほうびゲージ)。</summary>
    public class PlayBoostTests
    {
        private static (GameState s, List<int> cells) Line()
        {
            var s = TestWorld.Empty();
            var cells = TestWorld.Comb(s, new[]
            {
                (FacilityKind.Smelter, ResourceId.Iron, 1),
                (FacilityKind.Smelter, ResourceId.Copper, 1)
            });
            s.Add(ResourceId.IronOre, 1e6);
            s.Add(ResourceId.CopperOre, 1e6);
            return (s, cells);
        }

        [Fact]
        public void Gauge_FillsInTwentyMinutes_AndCapsAtOneCharge()
        {
            var s = TestWorld.Empty();
            PlayBoost.AddPlayTime(s, 1199);
            Assert.False(PlayBoost.GaugeFull(s));
            PlayBoost.AddPlayTime(s, 1);
            Assert.True(PlayBoost.GaugeFull(s));
            PlayBoost.AddPlayTime(s, 5000);
            Assert.Equal(PlayBoost.GaugeFullSeconds, s.RewardGaugeSeconds, 12); // 溜めすぎない
            Assert.Equal(1.0, PlayBoost.GaugeProgress(s), 12);
        }

        [Fact]
        public void CannotActivate_WhenNothingIsRunning()
        {
            var s = TestWorld.Empty();
            PlayBoost.AddPlayTime(s, PlayBoost.GaugeFullSeconds);
            Assert.False(PlayBoost.CanActivate(s));
            Assert.Equal(-1, PlayBoost.Activate(s, 0.5));
            Assert.True(PlayBoost.GaugeFull(s)); // 押せなければゲージは残る

            // 設備はあるが材料が無い (稼働率 0) ときも押せない
            var cells = TestWorld.Comb(s, new[] { (FacilityKind.Smelter, ResourceId.Iron, 1) });
            for (int i = 0; i < 5; i++) FactorySim.Tick(s, 2.0);
            Assert.False(PlayBoost.CanActivate(s));
            Assert.DoesNotContain(cells[0], PlayBoost.Candidates(s));
        }

        [Fact]
        public void Boost_StartsDoublesProduction_AndEndsAfterFiveMinutes()
        {
            var (s, cells) = Line();
            FactorySim.Tick(s, 1.0); // 稼働率を立てる
            Assert.False(PlayBoost.CanActivate(s)); // ゲージ空
            PlayBoost.AddPlayTime(s, PlayBoost.GaugeFullSeconds);
            Assert.True(PlayBoost.CanActivate(s));
            Assert.Equal(cells, PlayBoost.Candidates(s));

            int target = PlayBoost.Activate(s, 0.0);
            Assert.Equal(cells[0], target);
            Assert.Equal(0, s.RewardGaugeSeconds, 12);  // ゲージは空になる
            Assert.False(PlayBoost.CanActivate(s));       // 発動中は押せない
            Assert.True(PlayBoost.IsActive(s));

            var produced = new Dictionary<ResourceId, double>();
            FactorySim.Tick(s, 1.0, producedSink: produced);
            double rate = FactorySim.OutputRate(s, ResourceId.Iron, 1);
            Assert.Equal(rate * 2, produced[ResourceId.Iron], 9);
            Assert.Equal(rate, produced[ResourceId.Copper], 9); // 対象のマスだけ

            // 残り 299 秒 → 298 秒進めても発動中、さらに 1 秒で終わる
            FactorySim.Tick(s, 298.0);
            Assert.True(PlayBoost.IsActive(s));
            FactorySim.Tick(s, 1.0);
            Assert.False(PlayBoost.IsActive(s));
            Assert.Equal(-1, s.BoostCell);
            produced.Clear();
            FactorySim.Tick(s, 1.0, producedSink: produced);
            Assert.Equal(rate, produced[ResourceId.Iron], 9);
        }

        [Fact]
        public void Boost_PicksByUniformValue_AndMultipliesWithOrnament()
        {
            var (s, cells) = Line();
            FactorySim.Tick(s, 1.0);
            PlayBoost.AddPlayTime(s, PlayBoost.GaugeFullSeconds);
            Assert.Equal(cells[1], PlayBoost.Activate(s, 0.999));
            var o = new Ornament(OrnamentRarity.Normal);
            Ornaments.AddToInventory(s, o);
            Ornaments.TryAttach(s, cells[1], o);
            Assert.Equal(2.0 * 1.3, FactorySim.CellMultiplier(s, cells[1]), 12);
            Assert.Equal(FactorySim.OutputRate(s, ResourceId.Copper, 1) * 2.6, FactorySim.CellOutputRate(s, cells[1]), 9);
        }
    }
}

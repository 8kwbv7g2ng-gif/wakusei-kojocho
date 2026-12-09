using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 第9弾レビュー (プレイヤー視点) の修正: タップの振り分け・チュートリアルの進み具合・
    /// 惑星の表示・不在中レポートの完成度と上限。
    /// </summary>
    public class PlayerGuidanceTests
    {
        // ---------------- タップの振り分け ----------------

        private static (GameState s, int vein, int empty, int port) Board()
        {
            var s = TestWorld.Empty(gridSize: 5);
            int port = TestWorld.Place(s, 4, 4, FacilityKind.Port);
            int vein = s.CellIndex(1, 4);
            s.Veins[vein] = ResourceId.IronOre;
            return (s, vein, s.CellIndex(0, 0), port);
        }

        [Fact]
        public void BuildModeWithMiner_OnEmptyVein_Places()
        {
            // 以前はここが手掘りになり、採掘機をどこにも置けなかった (チュートリアル4で全員が止まる)
            var (s, vein, _, _) = Board();
            Assert.Equal(CellTapAction.PlaceFacility, CellTap.Resolve(s, vein, attachMode: false, buildMode: true, FacilityKind.Miner));
        }

        [Fact]
        public void Vein_IsMinedOutsideBuildMode_AndWithOtherPalettes()
        {
            var (s, vein, _, _) = Board();
            Assert.Equal(CellTapAction.MineVein, CellTap.Resolve(s, vein, false, buildMode: false, FacilityKind.Miner));
            // 採掘機以外は鉱脈に置けないので、建設モードでも従来どおり手掘り
            foreach (var kind in new[] { FacilityKind.Smelter, FacilityKind.Processor, FacilityKind.Assembler, FacilityKind.Port, FacilityKind.Belt })
                Assert.Equal(CellTapAction.MineVein, CellTap.Resolve(s, vein, false, buildMode: true, kind));
        }

        [Fact]
        public void EmptyCell_PlacesOnlyInBuildMode()
        {
            var (s, _, empty, _) = Board();
            Assert.Equal(CellTapAction.PlaceFacility, CellTap.Resolve(s, empty, false, buildMode: true, FacilityKind.Smelter));
            Assert.Equal(CellTapAction.None, CellTap.Resolve(s, empty, false, buildMode: false, FacilityKind.Smelter));
        }

        [Fact]
        public void Facility_IsTouched_EvenInBuildMode_AndAttachModeWinsEverything()
        {
            var (s, vein, empty, port) = Board();
            int miner = TestWorld.Place(s, 2, 4, FacilityKind.Miner, ResourceId.Quartz);
            Assert.Equal(CellTapAction.TouchMinedVein, CellTap.Resolve(s, miner, false, buildMode: true, FacilityKind.Miner)); // 採掘機の載った鉱脈は選択 + 手掘り (フェーズ1)
            Assert.Equal(CellTapAction.TouchFacility, CellTap.Resolve(s, port, false, buildMode: false, FacilityKind.Belt));
            foreach (int cell in new[] { vein, empty, port, miner })
                Assert.Equal(CellTapAction.Attach, CellTap.Resolve(s, cell, attachMode: true, buildMode: true, FacilityKind.Miner));
        }

        // ---------------- チュートリアルの進み具合 ----------------

        [Fact]
        public void TapVein_CountsTaps_AndShowsThem()
        {
            var s = TestWorld.Empty(gridSize: 5);
            s.TutorialStep = TutorialStep.TapVein;
            Assert.Equal("(0/30回)", TutorialDirector.ProgressText(s));
            s.ManualCounts[ResourceId.IronOre] = 12;
            s.Inventory[ResourceId.IronOre] = 45; // 個数はコンボ・クリティカルで先に30を超える
            Assert.Equal("(12/30回)", TutorialDirector.ProgressText(s));
            Assert.False(TutorialDirector.IsStepComplete(s));
            Assert.EndsWith("  (12/30回)", TutorialDirector.BubbleText(s));
            s.ManualCounts[ResourceId.IronOre] = 30;
            Assert.True(TutorialDirector.IsStepComplete(s));
            Assert.Contains("30回タップ", TutorialDirector.Lines[TutorialStep.TapVein]);
        }

        [Fact]
        public void PurchaseSteps_ShowTheGoalInCredits()
        {
            var s = TestWorld.Empty(gridSize: 5);
            s.TutorialStep = TutorialStep.UpgradeIntro;
            s.Credits = 12.7;
            Assert.Equal("(いま 12/30 Cr)", TutorialDirector.ProgressText(s));
            s.Credits = 31;
            Assert.Equal("(いま 31 Cr: 買える！)", TutorialDirector.ProgressText(s));

            s.TutorialStep = TutorialStep.PlaceMiner;
            s.Credits = 45;
            Assert.Equal("(いま 45/60 Cr)", TutorialDirector.ProgressText(s));

            s.TutorialStep = TutorialStep.FirstSmelt;
            Assert.Equal("(いま 45/180 Cr)", TutorialDirector.ProgressText(s));
            TestWorld.Place(s, 0, 0, FacilityKind.Smelter, ResourceId.Iron);
            Assert.Equal("", TutorialDirector.ProgressText(s)); // 置いた後は代金の話ではない
            Assert.Equal(TutorialDirector.Lines[TutorialStep.FirstSmelt], TutorialDirector.BubbleText(s));
        }

        [Fact]
        public void TutorialLines_QuoteTheRealPrices()
        {
            Assert.Contains($"{TapSystem.TapPowerCost(0):0} Cr", TutorialDirector.Lines[TutorialStep.UpgradeIntro]);
            Assert.Contains($"{FactorySim.FacilityCost(FacilityKind.Miner, ResourceId.IronOre, 0):0} Cr", TutorialDirector.Lines[TutorialStep.PlaceMiner]);
            Assert.Contains($"{FactorySim.FacilityCost(FacilityKind.Smelter, ResourceId.Iron, 0):0} Cr", TutorialDirector.Lines[TutorialStep.FirstSmelt]);
            // 画面の言葉 (船の完成度) に揃える。「開拓率」は画面に出てこない
            foreach (var line in TutorialDirector.Lines.Values) Assert.DoesNotContain("開拓率", line);
        }

        [Fact]
        public void FirstPlanet_IronMiner_IsWalledIn_UntilAVeinBetweenGetsAMiner()
        {
            // 最初の惑星の初期配置: ポートの周りを鉱脈 (石英・石炭・銅鉱石) が囲み、鉄鉱石の採掘機からポートへベルトだけの道が無い
            var s = new GameState();
            PlanetSetup.InitNewGame(s);
            int iron = -1, quartz = -1;
            foreach (var kv in s.Veins)
            {
                if (kv.Value == ResourceId.IronOre) iron = kv.Key;
                if (kv.Value == ResourceId.Quartz) quartz = kv.Key;
            }
            s.TutorialStep = TutorialStep.ConnectLine;
            Assert.Equal("", TutorialDirector.ProgressText(s)); // 採掘機がまだ無い

            s.Facilities[iron] = new PlacedFacility { Kind = FacilityKind.Miner, Recipe = ResourceId.IronOre, Level = 1 };
            Assert.False(TutorialDirector.CanReachPortByBelts(s, iron));
            Assert.True(TutorialDirector.MinerWalledIn(s));
            Assert.Equal(TutorialDirector.WalledInNote, TutorialDirector.ProgressText(s));

            // 間の石英に採掘機を置くと、そこを通ってベルトで繋げる
            s.Facilities[quartz] = new PlacedFacility { Kind = FacilityKind.Miner, Recipe = ResourceId.Quartz, Level = 1 };
            Assert.True(TutorialDirector.CanReachPortByBelts(s, iron));
            Assert.False(TutorialDirector.MinerWalledIn(s));
            Assert.Equal("", TutorialDirector.ProgressText(s));
        }

        [Fact]
        public void OpenBoard_IsNotWalledIn()
        {
            var (s, vein, _, _) = Board();
            s.Facilities[vein] = new PlacedFacility { Kind = FacilityKind.Miner, Recipe = ResourceId.IronOre, Level = 1 };
            s.TutorialStep = TutorialStep.ConnectLine;
            Assert.True(TutorialDirector.CanReachPortByBelts(s, vein));
            Assert.False(TutorialDirector.MinerWalledIn(s));
        }

        // ---------------- 中間目標の行 ----------------

        [Fact]
        public void AssemblerGoal_SaysWhatIsCounted()
        {
            var s = TestWorld.Empty(gridSize: 5);
            Assert.Equal("目標 1/7: 組立機の解放まで 部品あと 500 個  ★2", Milestones.NextLine(s));
        }

        [Fact]
        public void GridGoal_OnLaterPlanets_ShowsTheShortfall()
        {
            var s = TestWorld.Empty(gridSize: 5, planet: 1);
            s.Credits = 0;
            Assert.Equal("目標 1/7: グリッドを6×6に拡張 (あと 2.00万 Cr)  ★2", Milestones.NextLine(s));
        }

        // ---------------- 惑星の表示 ----------------

        [Fact]
        public void PlanetNames_AreNumberedAfterTheLastOne()
        {
            Assert.Equal("プロメテウス", PlanetSetup.DisplayName(0));
            Assert.Equal("テンペスト", PlanetSetup.DisplayName(3));
            Assert.Equal("テンペスト II", PlanetSetup.DisplayName(4));
            Assert.Equal("テンペスト III", PlanetSetup.DisplayName(5));
            Assert.Equal("テンペスト IX", PlanetSetup.DisplayName(11));
        }

        [Fact]
        public void PlanetTraits_FollowTheModifiers()
        {
            Assert.Equal("", PlanetSetup.TraitText(0));
            Assert.Equal("採掘機 ×1.5・精錬炉 ×0.8", PlanetSetup.TraitText(1));
            Assert.Equal("採掘機 ×0.7・精錬炉 ×1.5", PlanetSetup.TraitText(2));
            Assert.Equal("", PlanetSetup.TraitText(3));
        }

        // ---------------- 星のかけらの強化 (説明と効果が同じ式) ----------------

        [Fact]
        public void StarUpgradeHelpers_MatchTheEffects()
        {
            Assert.Equal(TapSystem.StarChance, TapSystem.StarChanceAt(0));
            Assert.Equal(TapSystem.StarChance * 1.5, TapSystem.StarChanceAt(1), 12);
            Assert.Equal(TapSystem.CritMultiplier * 1.2, TapSystem.CritMultiplierAt(1), 12);

            var s = TestWorld.Empty(gridSize: 5);
            double before = FactorySim.GlobalBoost(s);
            s.StarUpgrades[TapSystem.StarProductionKey] = 2;
            Assert.Equal(before + 2 * TapSystem.StarProductionPerLevel, FactorySim.GlobalBoost(s), 12);

            // クリティカル強化 Lv1: クリティカル1回の量が x12
            s.StarUpgrades[TapSystem.StarCritKey] = 1;
            var r = TapSystem.TapMine(s, ResourceId.IronOre, new AlwaysLow());
            Assert.True(r.IsCritical);
            Assert.Equal(TapSystem.CritMultiplierAt(1) * TapSystem.TapPower(s), r.Amount, 9);
        }

        /// <summary>抽選が常に当たる乱数 (クリティカル・星のかけら)。</summary>
        private sealed class AlwaysLow : System.Random
        {
            public override double NextDouble() => 0.0;
        }

        // ---------------- 不在中レポート ----------------

        [Fact]
        public void OfflineReport_KnowsTheCapAndTheCompletionDelta()
        {
            var s = TestWorld.Empty(gridSize: 5);
            PlanetSetup.LockShipRequirement(s);
            TestWorld.Place(s, 4, 4, FacilityKind.Port);
            s.Inventory[ResourceId.RocketPart] = 2000; // 出荷待ちの船の部品 (ポートが毎秒0.5個ずつ出す)
            double before = FactorySim.DevelopmentRate(s);

            double cap = FrontierTree.OfflineCapSeconds(s);
            var r = OfflineProgress.Apply(s, cap + 3 * 3600);
            Assert.Equal(cap, r.SecondsApplied);
            Assert.Equal(cap + 3 * 3600, r.AwaySeconds);
            Assert.Equal(cap, r.CapSeconds);
            Assert.Equal(before, r.DevelopmentBefore);
            Assert.Equal(FactorySim.DevelopmentRate(s), r.DevelopmentAfter);
            Assert.True(r.DevelopmentAfter > r.DevelopmentBefore);
        }
    }
}

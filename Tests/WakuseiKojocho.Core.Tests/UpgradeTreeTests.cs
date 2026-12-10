using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// アップグレードのツリー化 (第4弾): 旧アップグレード → ノードの対応、前提条件、状態、購入、
    /// 惑星ごとのリセット、セーブ版11の移行 (買った効果が消えないこと)。
    /// </summary>
    public class UpgradeTreeTests
    {
        private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true };

        private static GameState RoundTrip(SaveData d)
        {
            string json = JsonSerializer.Serialize(d, Opt);
            return SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opt));
        }

        private static GameState NewGame(double credits = 0)
        {
            var s = TestWorld.Empty();
            PlanetSetup.InitNewGame(s);
            s.Credits = credits;
            return s;
        }

        /// <summary>以前の版で、いろいろ買い進めたセーブ。</summary>
        private static GameState LegacyProgress()
        {
            var s = NewGame(12345);
            s.TapPowerLevel = 3;
            s.MultiTapLevel = 2;
            s.TotalTaps = 3000;
            s.OresUnlocked = 5;
            s.PortLevel = 4;
            s.TotalPartsProduced = 800;
            s.BeltTransport = true;
            s.StarUpgrades[TapSystem.StarRateKey] = 2;
            s.StarUpgrades[TapSystem.StarCritKey] = 1;
            s.StarUpgrades[TapSystem.StarProductionKey] = 3;
            return s;
        }

        // ---------------- 旧 → 新の対応 ----------------

        [Fact]
        public void EveryLegacyUpgrade_HasANode()
        {
            var ids = UpgradeTree.Nodes.Select(n => n.Id).ToHashSet();
            for (int lv = 1; lv <= TapSystem.PickaxeMaxLevel; lv++) Assert.Contains($"tap_pickaxe_{lv}", ids); // ピッケル (→ドリル)
            for (int lv = 1; lv <= 4; lv++) Assert.Contains($"tap_multi_{lv}", ids);                       // マルチタップ x2〜x5
            for (int i = 1; i < OreUnlock.Order.Length; i++) Assert.Contains($"grid_ore_{i}", ids);         // 鉱石の解放 8 種
            Assert.Contains("logi_port", ids);       // 出荷ポートの強化
            Assert.Contains("logi_belt", ids);       // ベルト輸送 (第3弾)
            Assert.Contains("star_rate", ids);       // ★星のかけら率
            Assert.Contains("star_crit", ids);       // ★クリティカル強化
            Assert.Contains("star_production", ids); // ★全体生産アップ
            Assert.Equal(ids.Count, UpgradeTree.Nodes.Count); // Id は重ならない
        }

        [Fact]
        public void EveryNode_HasAKnownParent_AndTheTreeHasNoCycle()
        {
            foreach (var n in UpgradeTree.Nodes)
            {
                foreach (var (id, lv) in n.Requires)
                {
                    var p = UpgradeTree.Find(id);
                    Assert.NotNull(p);
                    Assert.True(lv >= 1 && lv <= p.MaxLevel);
                }
                // 前提をたどると根に着く (循環しない)
                var seen = new HashSet<string>();
                var stack = new Stack<TreeNode>(new[] { n });
                while (stack.Count > 0)
                {
                    var x = stack.Pop();
                    Assert.True(seen.Add(x.Id) || x == n, $"{n.Id} の前提が循環している");
                    foreach (var p in UpgradeTree.Parents(x)) { Assert.NotEqual(n.Id, p.Id); stack.Push(p); }
                }
            }
        }

        [Fact]
        public void LegacyPrices_AreUnchanged()
        {
            var s = NewGame();
            for (int lv = 1; lv <= TapSystem.PickaxeMaxLevel; lv++)
                Assert.Equal(TapSystem.TapPowerCost(lv - 1), UpgradeTree.NextCost(s, UpgradeTree.Find($"tap_pickaxe_{lv}")));
            for (int lv = 1; lv <= 4; lv++)
                Assert.Equal(TapSystem.MultiTapCost(lv - 1), UpgradeTree.NextCost(s, UpgradeTree.Find($"tap_multi_{lv}")));
            for (int i = 1; i < OreUnlock.Order.Length; i++)
                Assert.Equal(OreUnlock.Costs[i - 1], UpgradeTree.NextCost(s, UpgradeTree.Find($"grid_ore_{i}")));
            var port = UpgradeTree.Find("logi_port");
            for (int lv = 0; lv < 6; lv++)
            {
                s.PortLevel = lv;
                Assert.Equal(FactorySim.PortUpgradeCost(lv), UpgradeTree.NextCost(s, port));
            }
            Assert.Equal(Belts.UnlockCost, UpgradeTree.NextCost(s, UpgradeTree.Find("logi_belt")));
            foreach (var (key, baseCost) in new[] { (TapSystem.StarRateKey, 3.0), (TapSystem.StarCritKey, 5.0), (TapSystem.StarProductionKey, 8.0) })
            {
                s.StarUpgrades[key] = 2;
                Assert.Equal(baseCost * 4, UpgradeTree.NextCost(s, UpgradeTree.Find("star_" + key.Replace("star_", ""))));
            }
        }

        // ---------------- セーブ版11の移行 ----------------

        [Fact]
        public void Version10Save_KeepsEveryBoughtEffect()
        {
            var before = LegacyProgress();
            var d = SaveFormat.ToData(before);
            d.version = 10;
            d.planetTree = null; // 版10には欄が無い
            var s = RoundTrip(d);

            // 効果がそのまま
            Assert.Equal(TapSystem.TapPower(before), TapSystem.TapPower(s));
            Assert.Equal(TapSystem.PickaxeSwingsPerSecond(TapSystem.PickaxeLevel(before)), TapSystem.PickaxeSwingsPerSecond(TapSystem.PickaxeLevel(s)));
            Assert.Equal(TapSystem.MultiTapCount(before), TapSystem.MultiTapCount(s));
            Assert.Equal(FactorySim.ShipRatePerSecond(before), FactorySim.ShipRatePerSecond(s));
            Assert.Equal(FactorySim.GlobalBoost(before), FactorySim.GlobalBoost(s));
            Assert.Equal(Board.FieldSize(before), Board.FieldSize(s));
            Assert.Equal(before.OresUnlocked, s.OresUnlocked);
            Assert.True(s.BeltTransport);
            foreach (var key in before.StarUpgrades.Keys) Assert.Equal(before.StarUpgrades[key], TapSystem.StarLevel(s, key));
            foreach (var ore in OreUnlock.Order) Assert.Equal(OreUnlock.IsUnlocked(before, ore), OreUnlock.IsUnlocked(s, ore));
            Assert.Empty(s.PlanetTree); // 第4弾の新しいノードは未購入で読む
            Assert.Equal(1.0, UpgradeTree.MinerRateMultiplier(s));

            // 対応するノードが購入済み (段のあるノードはその段)
            for (int lv = 1; lv <= TapSystem.PickaxeMaxLevel; lv++)
                Assert.Equal(lv <= 3, UpgradeTree.Level(s, $"tap_pickaxe_{lv}") == 1);
            for (int lv = 1; lv <= 4; lv++)
                Assert.Equal(lv <= 2, UpgradeTree.Level(s, $"tap_multi_{lv}") == 1);
            for (int i = 1; i < OreUnlock.Order.Length; i++)
                Assert.Equal(i <= 4, UpgradeTree.StateOf(s, UpgradeTree.Find($"grid_ore_{i}")) == TreeNodeState.Owned);
            Assert.Equal(4, UpgradeTree.Level(s, "logi_port"));
            Assert.Equal(TreeNodeState.Owned, UpgradeTree.StateOf(s, UpgradeTree.Find("logi_belt")));
            Assert.Equal(2, UpgradeTree.Level(s, "star_rate"));
            Assert.Equal(1, UpgradeTree.Level(s, "star_crit"));
            Assert.Equal(3, UpgradeTree.Level(s, "star_production"));
            Assert.Equal(SaveFormat.CurrentVersion, SaveFormat.ToData(s).version);
        }

        [Fact]
        public void BoughtWithoutThePrerequisite_StaysOwned_AndTheNextStepCanBeBought()
        {
            // 以前は前提が無かったので、ピッケル無しでマルチタップ・クリティカルを買ったセーブもありうる
            var before = NewGame(1e6);
            before.MultiTapLevel = 1;
            before.TotalTaps = 5000;
            before.StarUpgrades[TapSystem.StarCritKey] = 2;
            before.StarFragments = 1000;
            var d = SaveFormat.ToData(before);
            d.version = 10;
            var s = RoundTrip(d);

            Assert.Equal(0, s.TapPowerLevel);
            Assert.Equal(2, TapSystem.MultiTapCount(s)); // 効果は残る
            Assert.Equal(TreeNodeState.Owned, UpgradeTree.StateOf(s, UpgradeTree.Find("tap_multi_1")));
            Assert.Equal(TreeNodeState.Available, UpgradeTree.StateOf(s, UpgradeTree.Find("tap_multi_2"))); // その先も買える
            Assert.True(UpgradeTree.TryBuy(s, "tap_multi_2"));
            Assert.Equal(2, s.MultiTapLevel);
            // 段のある★ノードも、続きの段を買える
            Assert.Equal(TreeNodeState.Available, UpgradeTree.StateOf(s, UpgradeTree.Find("star_crit")));
            Assert.True(UpgradeTree.TryBuy(s, "star_crit"));
            Assert.Equal(3, TapSystem.StarLevel(s, TapSystem.StarCritKey));
        }

        [Fact]
        public void NegativeLegacyLevels_AreRaisedToZero_OnlyForOldSaves()
        {
            var before = NewGame();
            before.TapPowerLevel = -2;
            before.PortLevel = -1;
            before.StarUpgrades[TapSystem.StarRateKey] = -3;
            var d = SaveFormat.ToData(before);
            d.version = 10;
            var s = RoundTrip(d);
            Assert.Equal(0, s.TapPowerLevel);
            Assert.Equal(0, s.PortLevel);
            Assert.Equal(0, TapSystem.StarLevel(s, TapSystem.StarRateKey));
        }

        [Fact]
        public void Version11Save_KeepsTheNewNodes()
        {
            var s = NewGame(1e6);
            s.PortLevel = 1;
            Assert.True(UpgradeTree.TryBuy(s, "auto_miner_1"));
            Assert.True(UpgradeTree.TryBuy(s, "bonus_gauge_1"));
            Assert.True(UpgradeTree.TryBuy(s, "logi_stock_1"));
            var t = RoundTrip(SaveFormat.ToData(s));
            Assert.Equal(1, UpgradeTree.Level(t, "auto_miner_1"));
            Assert.Equal(1, UpgradeTree.Level(t, "bonus_gauge_1"));
            Assert.Equal(1, UpgradeTree.Level(t, "logi_stock_1"));
            Assert.Equal(0, UpgradeTree.Level(t, "auto_miner_2"));
            Assert.Equal(1.1, UpgradeTree.MinerRateMultiplier(t), 12);
            Assert.Equal(1.25, UpgradeTree.GaugeSpeed(t), 12);
            Assert.Equal(Collection.CapSeconds + 900, UpgradeTree.StockCapSeconds(t), 9);
        }

        [Fact]
        public void Clone_CopiesTheNewNodes()
        {
            var s = NewGame(1e6);
            Assert.True(UpgradeTree.TryBuy(s, "auto_miner_1"));
            var c = s.Clone();
            Assert.Equal(1, UpgradeTree.Level(c, "auto_miner_1"));
            c.PlanetTree.Clear();
            Assert.Equal(1, UpgradeTree.Level(s, "auto_miner_1")); // 深いコピー
        }

        // ---------------- 前提条件と状態 ----------------

        [Fact]
        public void TheFirstSteps_HaveNoPrerequisite()
        {
            // 序盤の動線 (チュートリアル): ピッケルを強くする → 鉱石を解放する → ポートを強くする。どれも前提なしで買える
            foreach (var id in new[] { "tap_pickaxe_1", "grid_ore_1", "logi_port", "star_production", "auto_miner_1", "bonus_gauge_1" })
                Assert.Empty(UpgradeTree.Find(id).Requires);
            var s = NewGame(1e6);
            Assert.Equal(TreeNodeState.Available, UpgradeTree.StateOf(s, UpgradeTree.Find("tap_pickaxe_1")));
            Assert.Equal(TreeNodeState.Available, UpgradeTree.StateOf(s, UpgradeTree.Find("grid_ore_1")));
        }

        [Fact]
        public void LockedNode_CannotBeBought_UntilItsParentIs()
        {
            foreach (var (child, parent) in new[]
                     {
                         ("tap_multi_1", "tap_pickaxe_1"), ("star_rate", "tap_pickaxe_1"), ("tap_pickaxe_2", "tap_pickaxe_1"),
                         ("grid_ore_2", "grid_ore_1"), ("logi_belt", "logi_port"), ("logi_stock_1", "logi_port"),
                         ("bonus_maintain_1", "bonus_gauge_1"), ("auto_miner_2", "auto_miner_1"),
                     })
            {
                var s = NewGame(1e7);
                s.TotalTaps = 100000;
                s.StarFragments = 1000;
                s.TotalPartsProduced = 1000;
                var n = UpgradeTree.Find(child);
                Assert.Equal(TreeNodeState.Locked, UpgradeTree.StateOf(s, n));
                Assert.False(UpgradeTree.TryBuy(s, child));
                Assert.Contains(UpgradeTree.Find(parent).Name, UpgradeTree.MissingRequirementsText(s, n));
                Assert.True(UpgradeTree.TryBuy(s, parent));
                Assert.NotEqual(TreeNodeState.Locked, UpgradeTree.StateOf(s, n));
                Assert.True(UpgradeTree.TryBuy(s, child), child);
            }
            // クリティカルはピッケル2段目の後
            var g = NewGame(1e7);
            g.StarFragments = 1000;
            Assert.True(UpgradeTree.TryBuy(g, "tap_pickaxe_1"));
            Assert.Equal(TreeNodeState.Locked, UpgradeTree.StateOf(g, UpgradeTree.Find("star_crit")));
            Assert.True(UpgradeTree.TryBuy(g, "tap_pickaxe_2"));
            Assert.Equal(TreeNodeState.Available, UpgradeTree.StateOf(g, UpgradeTree.Find("star_crit")));
        }

        [Fact]
        public void States_FollowFundsConditionsAndOwnership()
        {
            var s = NewGame(0);
            var pick = UpgradeTree.Find("tap_pickaxe_1");
            Assert.Equal(TreeNodeState.TooExpensive, UpgradeTree.StateOf(s, pick));
            s.Credits = UpgradeTree.NextCost(s, pick);
            Assert.Equal(TreeNodeState.Available, UpgradeTree.StateOf(s, pick));
            Assert.True(UpgradeTree.TryBuy(s, "tap_pickaxe_1"));
            Assert.Equal(0, s.Credits);
            Assert.Equal(1, s.TapPowerLevel);
            Assert.Equal(TreeNodeState.Owned, UpgradeTree.StateOf(s, pick));
            Assert.False(UpgradeTree.TryBuy(s, "tap_pickaxe_1")); // 買い切りは2度買えない

            // 条件 (累計タップ) が足りないと、お金があっても「資金不足」と同じ扱いで買えない
            s.Credits = 1e6;
            var multi = UpgradeTree.Find("tap_multi_1");
            s.TotalTaps = 10;
            Assert.Equal(TreeNodeState.TooExpensive, UpgradeTree.StateOf(s, multi));
            Assert.NotNull(UpgradeTree.UnmetCondition(s, multi));
            Assert.False(UpgradeTree.TryBuy(s, "tap_multi_1"));
            s.TotalTaps = TapSystem.MultiTapRequirement(1);
            Assert.Null(UpgradeTree.UnmetCondition(s, multi));
            Assert.True(UpgradeTree.TryBuy(s, "tap_multi_1"));

            // ★の強化は星のかけらで払う (クレジットでは買えない)
            var star = UpgradeTree.Find("star_rate");
            Assert.Equal(TreeCurrency.Stars, star.Currency);
            s.StarFragments = 2;
            Assert.Equal(TreeNodeState.TooExpensive, UpgradeTree.StateOf(s, star));
            s.StarFragments = 3;
            Assert.True(UpgradeTree.TryBuy(s, "star_rate"));
            Assert.Equal(0, s.StarFragments);
            Assert.Equal(1e6 - TapSystem.MultiTapCost(0), s.Credits);
        }

        [Fact]
        public void RepeatableNodes_NeverMaxOut()
        {
            var s = NewGame(1e12);
            for (int i = 0; i < 10; i++) Assert.True(UpgradeTree.TryBuy(s, "logi_port"));
            Assert.Equal(10, s.PortLevel);
            Assert.Equal(TreeNodeState.Available, UpgradeTree.StateOf(s, UpgradeTree.Find("logi_port")));
        }

        [Fact]
        public void OreNodes_BuyInOrder_AndSpreadTheField()
        {
            var s = NewGame(1e7);
            int size = Board.FieldSize(s);
            Assert.False(UpgradeTree.TryBuy(s, "grid_ore_2")); // 順番どおり
            Assert.True(UpgradeTree.TryBuy(s, "grid_ore_1"));
            Assert.Equal(2, s.OresUnlocked);
            Assert.True(Board.FieldSize(s) > size);
            Assert.True(OreUnlock.IsUnlocked(s, ResourceId.CopperOre));
            Assert.Contains(s.Veins.Values, v => v == ResourceId.CopperOre);
        }

        [Fact]
        public void EveryNode_HasTextForItsDetails()
        {
            var s = NewGame();
            foreach (var n in UpgradeTree.Nodes)
            {
                Assert.False(string.IsNullOrWhiteSpace(n.Name), n.Id);
                Assert.False(string.IsNullOrWhiteSpace(UpgradeTree.EffectText(s, n)), n.Id);
                Assert.False(string.IsNullOrWhiteSpace(UpgradeTree.LineName(n.Line)), n.Id);
            }
        }

        [Fact]
        public void NodePositions_DoNotOverlap()
        {
            var seen = new HashSet<(int, int)>();
            foreach (var n in UpgradeTree.Nodes) Assert.True(seen.Add((n.Col, n.Row)), $"{n.Id} の位置が重なっている");
        }

        // ---------------- 新しいノードの効果 ----------------

        [Fact]
        public void MinerSpeedUp_AffectsOnlyRawResources()
        {
            var s = NewGame(1e6);
            double ore = FactorySim.BaseCycleRate(s, ResourceId.IronOre, 1);
            double iron = FactorySim.BaseCycleRate(s, ResourceId.Iron, 1);
            Assert.True(UpgradeTree.TryBuy(s, "auto_miner_1"));
            Assert.True(UpgradeTree.TryBuy(s, "auto_miner_2"));
            Assert.Equal(ore * 1.2, FactorySim.BaseCycleRate(s, ResourceId.IronOre, 1), 12);
            Assert.Equal(iron, FactorySim.BaseCycleRate(s, ResourceId.Iron, 1), 12);
        }

        [Fact]
        public void GaugeSpeedUp_FillsTheGaugeFaster()
        {
            var s = NewGame(1e6);
            Assert.Equal(PlayBoost.GaugeFullSeconds, PlayBoost.SecondsToFull(s), 9);
            Assert.True(UpgradeTree.TryBuy(s, "bonus_gauge_1"));
            Assert.Equal(PlayBoost.GaugeFullSeconds / 1.25, PlayBoost.SecondsToFull(s), 9); // 16分
            PlayBoost.AddPlayTime(s, PlayBoost.GaugeFullSeconds / 1.25);
            Assert.True(PlayBoost.GaugeFull(s));
            Assert.Equal(0, PlayBoost.SecondsToFull(s), 9);
        }

        [Fact]
        public void OfflineNodes_RaiseTheOfflineEfficiency_ButNeverAboveOnline()
        {
            var s = NewGame(1e7);
            Assert.Equal(FrontierTree.OfflineBaseEfficiency(s), UpgradeTree.OfflineBaseEfficiency(s), 12);
            Assert.Equal(FrontierTree.MaintainedEfficiency(s), UpgradeTree.MaintainedEfficiency(s), 12);
            foreach (var id in new[] { "bonus_gauge_1", "bonus_maintain_1", "bonus_maintain_2", "bonus_offline_1" })
                Assert.True(UpgradeTree.TryBuy(s, id), id);
            Assert.Equal(0.55, UpgradeTree.OfflineBaseEfficiency(s), 12);
            Assert.Equal(0.55 + 0.25 + 0.10, UpgradeTree.MaintainedEfficiency(s), 12);
            s.FrontierUpgrades["offline_efficiency"] = 5; // 開拓ツリーで上げきっても 1.0 を超えない
            Assert.True(UpgradeTree.MaintainedEfficiency(s) <= 1.0);
        }

        [Fact]
        public void OfflineNodes_AreUsedByTheOfflineTick()
        {
            var a = NewGame();
            TestWorld.Place(a, 3, 3, FacilityKind.Miner, ResourceId.IronOre);
            var b = a.Clone();
            b.Credits = 1e7;
            foreach (var id in new[] { "bonus_gauge_1", "bonus_maintain_1", "bonus_offline_1" }) Assert.True(UpgradeTree.TryBuy(b, id), id);
            b.Credits = 0;
            FactorySim.Tick(a, 600, offlineMode: true);
            FactorySim.Tick(b, 600, offlineMode: true);
            double got = b.Get(ResourceId.IronOre), base0 = a.Get(ResourceId.IronOre);
            Assert.True(base0 > 0);
            Assert.Equal(0.55 / 0.5, got / base0, 6);
        }

        [Fact]
        public void StockExpansion_RaisesTheCap()
        {
            var s = NewGame(1e6);
            s.PortLevel = 1;
            var f = new PlacedFacility { Kind = FacilityKind.Smelter, Recipe = ResourceId.Iron, Level = 1 };
            Assert.Equal(450, Collection.Cap(s, f));
            Assert.True(UpgradeTree.TryBuy(s, "logi_stock_1"));
            Assert.Equal(675, Collection.Cap(s, f)); // 45分ぶん
            Assert.True(UpgradeTree.TryBuy(s, "logi_stock_2"));
            Assert.Equal(900, Collection.Cap(s, f)); // 60分ぶん
            Assert.Equal(450, Collection.Cap(f));    // 状態を見ない版は素の上限
            f.Stock = 600;
            Assert.False(Collection.IsFull(s, f));
            Assert.True(Collection.IsFull(f));
        }

        // ---------------- 惑星ごと / 持ち越し ----------------

        [Fact]
        public void Escape_ResetsPerPlanetNodes_AndKeepsTheTapLine()
        {
            var s = NewGame(1e8);
            s.TotalTaps = 3000;
            s.StarFragments = 100;
            foreach (var id in new[] { "tap_pickaxe_1", "tap_pickaxe_2", "tap_multi_1", "star_rate", "grid_ore_1", "logi_port", "auto_miner_1", "bonus_gauge_1", "logi_stock_1" })
                Assert.True(UpgradeTree.TryBuy(s, id), id);
            s.ShippedRocketParts = 1e9;
            s.ShippedHullPanels = 1e9;
            Assert.True(FactorySim.CanEscape(s));
            FactorySim.Escape(s);

            // 持ち越し: タップ路線 (ピッケル・マルチタップ・★)
            Assert.Equal(1, UpgradeTree.Level(s, "tap_pickaxe_2"));
            Assert.Equal(1, UpgradeTree.Level(s, "tap_multi_1"));
            Assert.Equal(1, UpgradeTree.Level(s, "star_rate"));
            // 惑星ごと: ポート・第4弾のノード。鉱石の解放は次の惑星の初期値 (惑星1は6種) から
            Assert.Equal(0, UpgradeTree.Level(s, "logi_port"));
            Assert.Empty(s.PlanetTree);
            Assert.Equal(1.0, UpgradeTree.MinerRateMultiplier(s));
            Assert.Equal(OreUnlock.PreUnlocked(1), s.OresUnlocked);
            for (int i = 1; i < OreUnlock.Order.Length; i++)
                Assert.Equal(i < OreUnlock.PreUnlocked(1), UpgradeTree.Level(s, $"grid_ore_{i}") == 1);
            foreach (var n in UpgradeTree.Nodes)
                if (n.PerPlanet) Assert.NotEqual(TreeLine.Tap, n.Line); // 惑星ごとのノードはタップ路線に無い
        }

        // ---------------- 資源リストの表示 ----------------

        [Fact]
        public void ResourceList_ShowsOnlyWhatCanBeObtainedNow()
        {
            var s = NewGame();
            var list = ResourceAvailability.ListFor(s);
            // 惑星0の始め: 鉄鉱石と、鉄鉱石だけで作れる物
            foreach (var id in new[] { ResourceId.IronOre, ResourceId.Iron, ResourceId.IronPlate, ResourceId.Screw, ResourceId.Bolt, ResourceId.Pipe, ResourceId.Gear, ResourceId.FuelTank })
                Assert.Contains(id, list);
            foreach (var id in new[] { ResourceId.CopperOre, ResourceId.Copper, ResourceId.Wire, ResourceId.Steel, ResourceId.Coal, ResourceId.RocketPart, ResourceId.HullPanel })
                Assert.DoesNotContain(id, list);

            // 銅鉱石を解放すると、銅鉱石と銅・導線 (と鉄を足して作るコイル) が現れる
            s.Credits = 1e6;
            Assert.True(UpgradeTree.TryBuy(s, "grid_ore_1"));
            list = ResourceAvailability.ListFor(s);
            foreach (var id in new[] { ResourceId.CopperOre, ResourceId.Copper, ResourceId.Wire, ResourceId.Coil })
                Assert.Contains(id, list);
            Assert.Contains(ResourceId.Motor, list);
            Assert.DoesNotContain(ResourceId.Steel, list); // 石炭が要る
        }

        [Fact]
        public void ResourceList_ShowsProducts_OnlyAfterTheAssemblerIsUnlocked()
        {
            var s = TestWorld.Empty(planet: 0, ores: OreUnlock.Order.Length);
            PlanetSetup.LockShipRequirement(s);
            Assert.DoesNotContain(ResourceId.IndustrialMachine, ResourceAvailability.ListFor(s));
            s.TotalPartsProduced = FactorySim.AssemblerUnlockParts;
            var list = ResourceAvailability.ListFor(s);
            Assert.Contains(ResourceId.IndustrialMachine, list);
            Assert.Contains(ResourceId.RocketPart, list);
            // 惑星専用部品は、その惑星でだけ
            foreach (var id in new[] { ResourceId.ColdHullPanel, ResourceId.HeatRocketPart })
                Assert.Equal(PlanetSetup.IsRecipeAvailable(s.PlanetIndex, id), list.Contains(id));
        }

        [Fact]
        public void ResourceList_StillShowsWhatIsInStock()
        {
            var s = NewGame();
            Assert.False(ResourceAvailability.ShowInList(s, ResourceId.Copper));
            s.Add(ResourceId.Copper, 5); // 手元にあるものは見失わないように出す
            Assert.True(ResourceAvailability.ShowInList(s, ResourceId.Copper));
            Assert.False(ResourceAvailability.IsObtainable(s, ResourceId.Copper));
        }
    }
}

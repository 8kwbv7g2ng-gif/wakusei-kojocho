using System;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>装飾品の確定ドロップ (最初の1個)・自動出荷のドロップ・版4のセーブ。</summary>
    public class OrnamentFirstDropTests
    {
        private static readonly JsonSerializerOptions Opts = new JsonSerializerOptions { IncludeFields = true };

        private static GameState RoundTrip(GameState s)
            => SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(JsonSerializer.Serialize(SaveFormat.ToData(s), Opts), Opts));

        /// <summary>外れの乱数でタップを n 回 (鉱脈タップ)。最後のタップの結果を返す。</summary>
        private static TapResult TapN(GameState s, int n)
        {
            TapResult last = default;
            for (int i = 0; i < n; i++) last = TapSystem.TapMine(s, ResourceId.IronOre, new SeqRandom(0.99, 0.99, 0.99));
            return last;
        }

        // ---- 確定ドロップ ----

        [Fact]
        public void Guaranteed_NotAt299_ButAt300()
        {
            var s = TestWorld.Empty();
            var r299 = TapN(s, 299);
            Assert.Null(r299.FoundOrnament);
            Assert.Equal(299, s.OrnamentTaps);
            Assert.Equal(0, Ornaments.TotalOwned(s));

            var r300 = TapN(s, 1);
            Assert.Equal(OrnamentDrops.FirstOrnament, r300.FoundOrnament);
            Assert.Equal(new Ornament(OrnamentRarity.Normal), r300.FoundOrnament.Value); // ノーマルの汎用品
            Assert.Null(r300.FoundOrnament.Value.Target);
            Assert.True(s.HasFoundOrnament);
            Assert.Equal(1, Ornaments.TotalOwned(s));

            // 確定は一度だけ
            Assert.Null(TapN(s, 500).FoundOrnament);
            Assert.Equal(1, Ornaments.TotalOwned(s));
        }

        [Fact]
        public void Guaranteed_CountsFacilityTapsToo()
        {
            var s = TestWorld.Empty();
            TapN(s, 150);
            for (int i = 0; i < 149; i++) Assert.Null(TapSystem.TapFacility(s, new SeqRandom(0.99)));
            Assert.Equal(OrnamentDrops.FirstOrnament, TapSystem.TapFacility(s, new SeqRandom(0.99)));
        }

        [Fact]
        public void Guaranteed_NotGiven_WhenAlreadyFoundByChance()
        {
            var s = TestWorld.Empty();
            // 10回目のタップで普通に当たる (レア・専用・採掘機用)
            TapN(s, 9);
            var hit = TapSystem.TapMine(s, ResourceId.IronOre, new SeqRandom(0.99, 0.99, 0.0001, 0.8, 0.1, 0));
            Assert.True(hit.FoundOrnament.HasValue);
            Assert.True(s.HasFoundOrnament);
            Assert.Null(TapN(s, 400).FoundOrnament);
            Assert.Equal(1, Ornaments.TotalOwned(s));
        }

        [Fact]
        public void Guaranteed_NotGiven_WhenFoundOffline()
        {
            var s = TestWorld.Empty();
            Assert.True(OfflineProgress.Apply(s, 9 * 3600, new SeqRandom(0.1, 0, 0.9, 0)).FoundOrnament.HasValue);
            Assert.True(s.HasFoundOrnament);
            Assert.Null(TapN(s, 300).FoundOrnament);
        }

        [Fact]
        public void Save_RoundTrip_KeepsTapCountAndFlags()
        {
            var s = TestWorld.Empty();
            TapN(s, 299);
            s.OrnamentHintShown = false;
            var back = RoundTrip(s);
            Assert.Equal(299, back.OrnamentTaps);
            Assert.False(back.HasFoundOrnament);
            Assert.Equal(OrnamentDrops.FirstOrnament, TapN(back, 1).FoundOrnament); // 読み直しても 300 回目で出る

            back.OrnamentHintShown = true;
            var again = RoundTrip(back);
            Assert.True(again.HasFoundOrnament);
            Assert.True(again.OrnamentHintShown);
            Assert.Equal(300, again.OrnamentTaps);
            Assert.Null(TapN(again, 1).FoundOrnament); // 確定済みは読み直しても二度目は出ない
        }

        // ---- 版3以前のセーブ ----

        [Fact]
        public void Migrate_V3_WithOrnament_NoGuarantee()
        {
            // 版3: 装飾品を1個持っている
            const string json = "{\"version\":3,\"gridSize\":10,\"totalTaps\":50,\"ornamentInventory\":[{\"code\":0,\"count\":1}],\"facilities\":[],\"veins\":[]}";
            var s = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opts));
            Assert.True(s.HasFoundOrnament);
            Assert.True(s.OrnamentHintShown); // すでに持っている人には案内を出さない
            Assert.Null(TapN(s, 400).FoundOrnament);
        }

        [Fact]
        public void Migrate_V3_AttachedOnly_CountsAsFound()
        {
            const string json = "{\"version\":3,\"gridSize\":10,\"cellOrnaments\":[{\"cell\":3,\"code\":0}],\"facilities\":[],\"veins\":[]}";
            var s = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opts));
            Assert.True(s.HasFoundOrnament);
        }

        [Fact]
        public void Migrate_V3_WithoutOrnament_PastThreshold_DropsOnNextTap()
        {
            const string json = "{\"version\":3,\"gridSize\":10,\"totalTaps\":1200,\"facilities\":[],\"veins\":[]}";
            var s = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opts));
            Assert.False(s.HasFoundOrnament);
            Assert.Equal(1200, s.OrnamentTaps);
            Assert.Equal(OrnamentDrops.FirstOrnament, TapN(s, 1).FoundOrnament);
        }

        [Fact]
        public void Migrate_V3_WithoutOrnament_BelowThreshold_StartsFromVeinTaps()
        {
            const string json = "{\"version\":3,\"gridSize\":10,\"totalTaps\":250,\"facilities\":[],\"veins\":[]}";
            var s = SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opts));
            Assert.Null(TapN(s, 49).FoundOrnament);
            Assert.Equal(OrnamentDrops.FirstOrnament, TapN(s, 1).FoundOrnament);
        }

        // ---- 自動出荷のドロップ ----

        [Fact]
        public void ShipHitChance_MatchesPerItemRolls()
        {
            Assert.Equal(0, OrnamentDrops.ShipHitChance(0));
            Assert.Equal(OrnamentDrops.ShipChance, OrnamentDrops.ShipHitChance(1), 15);
            Assert.Equal(1 - Math.Pow(1 - OrnamentDrops.ShipChance, 1000), OrnamentDrops.ShipHitChance(1000), 15);
            Assert.True(OrnamentDrops.ShipChance < OrnamentDrops.TapChance); // タップより十分低い
        }

        [Fact]
        public void Tick_WithDropRng_RollsOnShipments()
        {
            var s = TestWorld.Empty();
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            s.Add(ResourceId.RocketPart, 100);
            FactorySim.Tick(s, 1.0, dropRng: new SeqRandom(0.5));       // 外れ
            Assert.Empty(s.PendingShipDrops);
            FactorySim.Tick(s, 1.0, dropRng: new SeqRandom(0, 0, 0.9, 0)); // 当たり (ノーマル汎用)
            Assert.Single(s.PendingShipDrops);
            Assert.Equal(new Ornament(OrnamentRarity.Normal), s.PendingShipDrops[0]);
            Assert.Equal(1, Ornaments.TotalOwned(s));
            Assert.True(s.HasFoundOrnament);
        }

        [Fact]
        public void Tick_WithoutDropRng_NeverRolls_AndNoShipmentNoRoll()
        {
            var s = TestWorld.Empty();
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            s.Add(ResourceId.RocketPart, 100);
            FactorySim.Tick(s, 1.0);
            Assert.Equal(0, Ornaments.TotalOwned(s));
            var empty = TestWorld.Empty();
            TestWorld.Place(empty, 0, 0, FacilityKind.Port);
            FactorySim.Tick(empty, 1.0, dropRng: new SeqRandom(0)); // 出荷 0 個なら抽選しない
            Assert.Equal(0, Ornaments.TotalOwned(empty));
        }

        [Fact]
        public void OfflineApply_ShipDrops_GoToReport()
        {
            var s = TestWorld.Empty();
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            s.Add(ResourceId.RocketPart, 1000);
            var rep = OfflineProgress.Apply(s, 600, new SeqRandom(0, 0, 0.9, 0)); // 最初の出荷で当たり、あとは外れ
            Assert.Single(rep.ShipOrnaments);
            Assert.Empty(s.PendingShipDrops); // UI のバナーには回さない (レポートで知らせる)
            Assert.Null(rep.FoundOrnament);   // 8時間未満なので不在ボーナスの抽選はない
            Assert.Equal(1, Ornaments.TotalOwned(s));
        }
    }
}

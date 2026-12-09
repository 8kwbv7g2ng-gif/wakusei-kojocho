using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// プロフィール (全スロット共通): 生涯統計の差分集計 (二重に数えない) と、保存データの読み書き (版の互換)。
    /// 保存データは本体では Unity の JsonUtility で読むが、ここでは SaveCompatTests と同じく System.Text.Json で読む。
    /// </summary>
    public class ProfileTests
    {
        private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true };

        private static Profile RoundTrip(Profile p)
            => ProfileFormat.FromData(JsonSerializer.Deserialize<ProfileData>(JsonSerializer.Serialize(ProfileFormat.ToData(p), Opt), Opt));

        private static GameState Slot(long taps = 0, double parts = 0, double shipped = 0, int escapes = 0, int planet = 0, int boosts = 0, int ornaments = 0)
        {
            var s = new GameState
            {
                TotalTaps = taps, TotalPartsProduced = parts, ShippedProductsAllTime = shipped,
                EscapeCount = escapes, PlanetIndex = planet, BoostActivations = boosts
            };
            if (ornaments > 0) Ornaments.AddToInventory(s, new Ornament(OrnamentRarity.Normal), ornaments);
            return s;
        }

        // ---------------- 差分集計 ----------------

        [Fact]
        public void Sync_TwiceWithTheSameState_CountsOnce()
        {
            var p = new Profile();
            var s = Slot(taps: 500, parts: 120.5, shipped: 40, escapes: 1, planet: 1, boosts: 2, ornaments: 3);
            LifetimeTally.Sync(p, 1, s);
            LifetimeTally.Sync(p, 1, s);
            LifetimeTally.Sync(p, 1, s);
            Assert.Equal(500, p.Stats.Taps);
            Assert.Equal(120.5, p.Stats.PartsProduced);
            Assert.Equal(40, p.Stats.ProductsShipped);
            Assert.Equal(1, p.Stats.Escapes);
            Assert.Equal(2, p.Stats.BoostActivations);
            Assert.Equal(3, p.Stats.OrnamentsFound);
            Assert.Equal(1, p.Stats.MaxPlanet);
        }

        [Fact]
        public void Sync_AddsOnlyTheIncrease()
        {
            var p = new Profile();
            var s = Slot(taps: 100);
            LifetimeTally.Sync(p, 1, s);
            s.TotalTaps = 250;
            LifetimeTally.Sync(p, 1, s);
            Assert.Equal(250, p.Stats.Taps);
        }

        [Fact]
        public void ReloadingTheSameSave_DoesNotCountAgain()
        {
            var p = new Profile();
            var s = Slot(taps: 800, parts: 300);
            LifetimeTally.Sync(p, 2, s);
            // 保存して読み直した状態 (別のオブジェクト・同じ値) を、保存して読み直したプロフィールで集計する
            var again = SaveFormat.FromData(SaveFormat.ToData(s));
            var p2 = RoundTrip(p);
            LifetimeTally.Sync(p2, 2, again);
            Assert.Equal(800, p2.Stats.Taps);
            Assert.Equal(300, p2.Stats.PartsProduced);
        }

        [Fact]
        public void Slots_AreTalliedSeparately()
        {
            var p = new Profile();
            LifetimeTally.Sync(p, 1, Slot(taps: 600, planet: 2));
            LifetimeTally.Sync(p, 2, Slot(taps: 400, planet: 1));
            LifetimeTally.Sync(p, 1, Slot(taps: 600, planet: 2)); // 切り替えて戻っても増えない
            Assert.Equal(1000, p.Stats.Taps);
            Assert.Equal(2, p.Stats.MaxPlanet);
        }

        [Fact]
        public void NewGameInTheSameSlot_StartsCountingFromZero_WithoutLosingTheLifetime()
        {
            var p = new Profile();
            LifetimeTally.Sync(p, 1, Slot(taps: 1000));
            LifetimeTally.ForgetSlot(p, 1); // スロットを消した / 上書きして はじめから
            var fresh = Slot();
            LifetimeTally.Sync(p, 1, fresh);
            Assert.Equal(1000, p.Stats.Taps);
            fresh.TotalTaps = 30;
            LifetimeTally.Sync(p, 1, fresh);
            Assert.Equal(1030, p.Stats.Taps);
        }

        [Fact]
        public void SmallerCounters_BecomeTheNewBaseline()
        {
            // ForgetSlot を通らずに通算が減った (1世代前のセーブから再開した) ときも、引かずにそこから数える
            var p = new Profile();
            LifetimeTally.Sync(p, 1, Slot(taps: 1000));
            LifetimeTally.Sync(p, 1, Slot(taps: 900));
            Assert.Equal(1000, p.Stats.Taps);
            LifetimeTally.Sync(p, 1, Slot(taps: 950));
            Assert.Equal(1050, p.Stats.Taps);
        }

        [Fact]
        public void InvalidSlot_OrNoState_IsIgnored()
        {
            var p = new Profile();
            LifetimeTally.Sync(p, 0, Slot(taps: 10));
            LifetimeTally.Sync(p, Profile.SlotCount + 1, Slot(taps: 10));
            LifetimeTally.Sync(p, 1, null);
            Assert.Equal(0, p.Stats.Taps);
            Assert.Empty(p.Tallied);
        }

        [Fact]
        public void Escape_KeepsTheAllTimeShipments()
        {
            var s = new GameState();
            PlanetSetup.InitNewGame(s);
            double need = FactorySim.ShipRequirement(s);
            s.ShippedRocketParts = need;
            s.ShippedHullPanels = need;
            s.TotalShippedProducts = 2 * need;
            s.ShippedProductsAllTime = 2 * need;
            FactorySim.Escape(s);
            Assert.Equal(0, s.TotalShippedProducts);          // 惑星ごとの出荷 (開拓データの元) は戻る
            Assert.Equal(2 * need, s.ShippedProductsAllTime);  // 通算は残る
            Assert.Equal(1, s.EscapeCount);
        }

        [Fact]
        public void Shipping_AddsToTheAllTimeShipments()
        {
            var s = TestWorld.Empty();
            TestWorld.Place(s, 0, 0, FacilityKind.Port);
            s.Add(ResourceId.IndustrialMachine, 5);
            FactorySim.Tick(s, 10.0); // ポート1基で 0.5 個/秒
            FactorySim.Tick(s, 10.0);
            Assert.True(s.TotalShippedProducts > 0);
            Assert.Equal(s.TotalShippedProducts, s.ShippedProductsAllTime, 9);
        }

        // ---------------- 保存データ (版の互換) ----------------

        [Fact]
        public void RoundTrip_KeepsEverything()
        {
            var p = new Profile { LastSlot = 2 };
            p.Unlocked[Achievements.Taps1K] = 1_800_000_000;
            p.Unlocked["future_achievement"] = 1_800_000_100; // 新しい版の実績も消さない
            p.Stats.Escapes = 3; p.Stats.Taps = 12345; p.Stats.PartsProduced = 678.5; p.Stats.ProductsShipped = 90;
            p.Stats.OrnamentsFound = 4; p.Stats.BoostActivations = 5; p.Stats.MaxPlanet = 3;
            LifetimeTally.Sync(p, 3, Slot(taps: 10, parts: 2.5, shipped: 1, escapes: 1, boosts: 1, ornaments: 2));

            var back = RoundTrip(p);
            Assert.Equal(2, back.LastSlot);
            Assert.Equal(p.Unlocked.OrderBy(kv => kv.Key), back.Unlocked.OrderBy(kv => kv.Key));
            Assert.Equal(p.Stats.Taps, back.Stats.Taps);
            Assert.Equal(p.Stats.PartsProduced, back.Stats.PartsProduced);
            Assert.Equal(p.Stats.ProductsShipped, back.Stats.ProductsShipped);
            Assert.Equal(p.Stats.Escapes, back.Stats.Escapes);
            Assert.Equal(p.Stats.OrnamentsFound, back.Stats.OrnamentsFound);
            Assert.Equal(p.Stats.BoostActivations, back.Stats.BoostActivations);
            Assert.Equal(p.Stats.MaxPlanet, back.Stats.MaxPlanet);
            Assert.Equal(2.5, back.Tallied[3].PartsProduced);
            Assert.Equal(2, back.Tallied[3].OrnamentsFound);
            Assert.Equal(ProfileFormat.CurrentVersion, ProfileFormat.ToData(back).version);
            // もう一度書いても同じ (並び順が決まっている)
            Assert.Equal(JsonSerializer.Serialize(ProfileFormat.ToData(p), Opt), JsonSerializer.Serialize(ProfileFormat.ToData(back), Opt));
        }

        [Fact]
        public void MissingFields_ReadAsDefaults()
        {
            var p = ProfileFormat.FromData(JsonSerializer.Deserialize<ProfileData>(
                "{\"version\":1,\"achievements\":[{\"id\":\"taps_1k\",\"unlockedUnix\":5}]}", Opt));
            Assert.True(p.IsUnlocked(Achievements.Taps1K));
            Assert.Equal(0, p.Stats.Taps);
            Assert.Equal(0, p.LastSlot);
            Assert.Empty(p.Tallied);
        }

        /// <summary>JsonUtility が欄の初期値を残さなかった場合 (リストは null) と、壊れた値 (負の数・範囲外のスロット)。</summary>
        [Fact]
        public void NullListsAndBrokenValues_StillLoad()
        {
            var d = new ProfileData { achievements = null, tallies = null, taps = -5, partsProduced = double.NaN, lastSlot = 9 };
            var p = ProfileFormat.FromData(d);
            Assert.Empty(p.Unlocked);
            Assert.Equal(0, p.Stats.Taps);
            Assert.Equal(0, p.Stats.PartsProduced);
            Assert.Equal(0, p.LastSlot);

            var d2 = new ProfileData();
            d2.achievements.Add(null);
            d2.achievements.Add(new AchievementEntry { id = "", unlockedUnix = 1 });
            d2.achievements.Add(new AchievementEntry { id = "taps_1k", unlockedUnix = 20 });
            d2.achievements.Add(new AchievementEntry { id = "taps_1k", unlockedUnix = 10 }); // 重複は早い方
            d2.tallies.Add(new SlotTallyEntry { slot = 0, taps = 5 });
            d2.tallies.Add(new SlotTallyEntry { slot = 2, taps = 7 });
            var p2 = ProfileFormat.FromData(d2);
            Assert.Single(p2.Unlocked);
            Assert.Equal(10, p2.Unlocked["taps_1k"]);
            Assert.Equal(new[] { 2 }, p2.Tallied.Keys.ToArray());
            Assert.Equal(new Profile().Stats.Taps, ProfileFormat.FromData(null).Stats.Taps);
        }

        [Fact]
        public void NewerVersion_ReadsWhatItKnows()
        {
            Assert.True(ProfileFormat.IsNewerThanCurrent(ProfileFormat.CurrentVersion + 1));
            Assert.False(ProfileFormat.IsNewerThanCurrent(ProfileFormat.CurrentVersion));
            var p = ProfileFormat.FromData(JsonSerializer.Deserialize<ProfileData>(
                "{\"version\":99,\"taps\":42,\"somethingNew\":[1,2,3],\"achievements\":[{\"id\":\"x_new\",\"unlockedUnix\":3}]}", Opt));
            Assert.Equal(42, p.Stats.Taps);
            Assert.True(p.IsUnlocked("x_new"));
            Assert.Equal(0, Achievements.UnlockedCount(p)); // この版の16件には数えない
        }
    }
}

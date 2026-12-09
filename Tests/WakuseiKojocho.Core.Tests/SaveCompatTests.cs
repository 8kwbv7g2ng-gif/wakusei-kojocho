using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 古い版 (1〜4) のセーブを JSON から読む (第8弾レビュー)。
    /// 版ごとに「その版のセーブにあった欄だけ」を書いた JSON を作り、SaveData → FromData (移行込み) で読む。
    ///
    /// 本体は Unity の JsonUtility で読むが、Core のテストでは System.Text.Json (公開フィールドを読む設定) を使う。
    /// どちらも JSON に無い欄は触らない。ただし JsonUtility が欄の初期値 (boostCell = -1 など) を残すかは
    /// Editor で確かめていないので、初期値が 0 や null になった最悪の場合も別のテストで読む。
    /// </summary>
    public class SaveCompatTests
    {
        private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true };

        private static GameState Load(string json) => SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opt));

        private static string Q(string s) => s.Replace('\'', '"');

        // 版1・2 にあった欄 (惑星1の途中。設備1基・在庫・自動売却・アップグレードあり)
        private static string V1Fields(int version, int planet) => Q(
            $"'version':{version},'inventory':[{{'id':{(int)ResourceId.IronOre},'amount':1234.5}}],'credits':5000,'frontierData':40,'starFragments':12," +
            $"'gridSize':6,'facilities':[{{'cell':7,'kind':{(int)FacilityKind.Miner},'recipe':{(int)ResourceId.IronOre},'level':2,'paidAmount':60,'maintainedSeconds':3600}}]," +
            $"'veins':[{{'cell':7,'resource':{(int)ResourceId.IronOre}}}],'tapPowerLevel':3,'multiTapLevel':1," +
            "'starUpgrades':[{'key':'star_production','level':2}],'frontierUpgrades':[{'key':'product_rate','level':1}]," +
            $"'planetIndex':{planet},'shippedRocketParts':900,'shippedHullPanels':1400,'totalPartsProduced':8000,'totalTaps':1000," +
            $"'manualCounts':[],'totalShippedProducts':2600,'tutorialStep':{(int)TutorialStep.Done},'tutorialAcknowledged':true,'escapeExplained':true," +
            $"'autoSell':[{{'id':{(int)ResourceId.IronOre},'keep':500}}],'autoSellKeepDefault':100,'freePlacements':0");

        private static string V3Fields(bool withOrnament) => Q(
            (withOrnament ? "'ornamentInventory':[{'code':0,'count':1}]," : "'ornamentInventory':[],") +
            "'cellOrnaments':[],'rewardGaugeSeconds':600,'boostCell':-1,'boostSecondsLeft':0");

        private const string V4Fields = "\"ornamentTaps\":250,\"hasFoundOrnament\":false,\"ornamentHintShown\":false";

        [Fact]
        public void Version1_PlanetOne_ReadsWithCurrentSpec()
        {
            var s = Load("{" + V1Fields(1, 1) + "}");
            Assert.Equal(1, s.PlanetIndex);
            Assert.Equal(5000, s.Credits);
            Assert.Equal(1234.5, s.Get(ResourceId.IronOre));
            // フェーズ2 (版9): 旧盤面の採掘機は新しいフィールドの同じ鉱石の鉱脈へ移る
            var miner = Assert.Single(s.Facilities.Values);
            Assert.Equal(FacilityKind.Miner, miner.Kind);
            Assert.Equal(2, miner.Level);
            Assert.Equal(500, s.AutoSellKeep[ResourceId.IronOre]);
            Assert.Equal(2, s.StarUpgrades["star_production"]);
            Assert.Equal(0, s.ShippedColdHullPanels);                       // 版1には無い欄 → まだ出荷していない
            Assert.Contains(FactorySim.ShipRequirementBreakdown(s), p => p.Part == ResourceId.ColdHullPanel);
            Assert.Empty(s.OrnamentInventory);                              // 版3より前 → 装飾品なし
            Assert.False(PlayBoost.IsActive(s));
            Assert.False(s.HasFoundOrnament);
            Assert.Equal(1000, s.OrnamentTaps);                             // タップ累計から始める (300 を超えているので次のタップで確定)
            Assert.True(OrnamentDrops.GuaranteedDue(s));
            Assert.Contains(OneTimeHints.FirstEscape, s.SeenHints);         // 惑星1以降 → 脱出済み
        }

        [Fact]
        public void Version2_PlanetZero_StartsHintsAndMilestonesFresh()
        {
            var s = Load("{" + V1Fields(2, 0) + "}");
            Assert.Empty(s.SeenHints);
            Assert.Empty(s.MilestonesDone);
            // 届いている目標は最初の判定でまとめて達成になり、報酬も出る (初出荷・製品100・製品2,600・組立機)。
            // 旧 6×6 の目標は「鉱石の解放」に変わり、鉄鉱石しか持たないこのセーブではまだ届かない
            double before = s.StarFragments;
            var reached = Milestones.CheckAndReward(s);
            Assert.Equal(new[] { Milestones.AssemblerUnlock, Milestones.FirstShipPart, Milestones.Products100, Milestones.Products2600 },
                reached.Select(m => m.Id).ToArray());
            Assert.Equal(before + reached.Sum(m => m.StarReward), s.StarFragments);
            Assert.Empty(Milestones.CheckAndReward(s)); // 二度目は何も出ない
        }

        [Fact]
        public void Version3_WithOrnament_CountsAsFound()
        {
            var s = Load("{" + V1Fields(3, 0) + "," + V3Fields(withOrnament: true) + "}");
            Assert.Equal(1, s.OrnamentInventory.Values.Sum());
            Assert.True(s.HasFoundOrnament);
            Assert.True(s.OrnamentHintShown);
            Assert.False(OrnamentDrops.GuaranteedDue(s));
            Assert.Equal(600, s.RewardGaugeSeconds);
        }

        [Fact]
        public void Version4_KeepsOrnamentTapsAsSaved()
        {
            var s = Load("{" + V1Fields(4, 2) + "," + V3Fields(withOrnament: false) + "," + V4Fields + "}");
            Assert.Equal(250, s.OrnamentTaps); // 版4は保存した値をそのまま使う (タップ累計からは作り直さない)
            Assert.False(OrnamentDrops.GuaranteedDue(s));
            Assert.Contains(OneTimeHints.FirstEscape, s.SeenHints);
        }

        [Fact]
        public void Version5_RoundTrip()
        {
            var s = Load("{" + V1Fields(4, 1) + "," + V3Fields(withOrnament: true) + "," + V4Fields + "}");
            Milestones.CheckAndReward(s);
            var json = JsonSerializer.Serialize(SaveFormat.ToData(s), Opt);
            var back = Load(json);
            Assert.Equal(SaveFormat.CurrentVersion, SaveFormat.ToData(back).version);
            Assert.Equal(s.MilestonesDone.OrderBy(x => x), back.MilestonesDone.OrderBy(x => x));
            Assert.Equal(s.SeenHints.OrderBy(x => x), back.SeenHints.OrderBy(x => x));
            Assert.Equal(s.StarFragments, back.StarFragments);
            Assert.Equal(s.OrnamentTaps, back.OrnamentTaps);
            Assert.Equal(json, JsonSerializer.Serialize(SaveFormat.ToData(back), Opt));
        }

        [Fact]
        public void Version6_FillsTheAllTimeCounters()
        {
            // 版6以前には通算の欄が無い: 脱出した回数は惑星番号から、出荷の通算はこの惑星の出荷数から始める
            var s = Load("{" + V1Fields(6, 2) + "," + V3Fields(withOrnament: false) + "," + V4Fields + "}");
            Assert.Equal(2, s.EscapeCount);
            Assert.Equal(2600, s.ShippedProductsAllTime);
            Assert.Equal(0, s.BoostActivations);

            // ブースト発動中のセーブは、少なくとも1回は発動している
            var boosting = Load("{" + V1Fields(6, 0) + "," +
                V3Fields(withOrnament: false).Replace("\"boostCell\":-1,\"boostSecondsLeft\":0", "\"boostCell\":7,\"boostSecondsLeft\":120") +
                "," + V4Fields + "}");
            Assert.Equal(1, boosting.BoostActivations);
            Assert.Equal(0, boosting.EscapeCount);
        }

        [Fact]
        public void Version7_KeepsTheAllTimeCounters()
        {
            var s = Load("{" + V1Fields(7, 2) + "," + V3Fields(withOrnament: false) + "," + V4Fields +
                ",\"escapeCount\":5,\"shippedProductsAllTime\":99999.5,\"boostActivations\":3}");
            Assert.Equal(5, s.EscapeCount);          // 版7は保存した値をそのまま使う (惑星番号からは作り直さない)
            Assert.Equal(99999.5, s.ShippedProductsAllTime);
            Assert.Equal(3, s.BoostActivations);
            var back = Load(JsonSerializer.Serialize(SaveFormat.ToData(s), Opt));
            Assert.Equal(5, back.EscapeCount);
            Assert.Equal(99999.5, back.ShippedProductsAllTime);
            Assert.Equal(3, back.BoostActivations);
            Assert.Equal(SaveFormat.CurrentVersion, SaveFormat.ToData(back).version);
        }

        [Fact]
        public void Version7_HasNoPlanetNames_UsesDefaultNames()
        {
            // 版7以前には惑星の名前の欄が無い: 全部既定の名前で読み、保存し直すと現在の版になる
            var s = Load("{" + V1Fields(7, 2) + "," + V3Fields(withOrnament: false) + "," + V4Fields +
                ",\"escapeCount\":2,\"shippedProductsAllTime\":0,\"boostActivations\":0}");
            Assert.Empty(s.CustomPlanetNames);
            Assert.Equal("ヴォルカン", PlanetSetup.DisplayName(s));
            var d = SaveFormat.ToData(s);
            Assert.Equal(SaveFormat.CurrentVersion, d.version);
            Assert.Empty(d.planetNames);
        }

        [Fact]
        public void Version8_KeepsPlanetNamesPerPlanet()
        {
            var s = Load("{" + V1Fields(8, 2) + "," + V3Fields(withOrnament: false) + "," + V4Fields +
                ",\"escapeCount\":2,\"shippedProductsAllTime\":0,\"boostActivations\":0" +
                ",\"planetNames\":[{\"planet\":0,\"name\":\"はじまりの星\"},{\"planet\":2,\"name\":\"あつい星\"}]}");
            Assert.Equal("あつい星", PlanetSetup.DisplayName(s));
            Assert.Equal("はじまりの星", PlanetSetup.DisplayName(s, 0));
            Assert.Equal("グレイシア", PlanetSetup.DisplayName(s, 1)); // 付けていない惑星は既定の名前
            var back = Load(JsonSerializer.Serialize(SaveFormat.ToData(s), Opt));
            Assert.Equal("あつい星", PlanetSetup.DisplayName(back));
            Assert.Equal("はじまりの星", PlanetSetup.DisplayName(back, 0));
        }

        [Fact]
        public void Version8_BadPlanetNames_AreCleanedOnLoad()
        {
            // 手で書き換えたセーブ: 空の名前は既定に戻し、長すぎる名前とタグは整える
            var s = Load("{" + V1Fields(8, 1) + "," + V3Fields(withOrnament: false) + "," + V4Fields +
                ",\"escapeCount\":1,\"shippedProductsAllTime\":0,\"boostActivations\":0" +
                ",\"planetNames\":[{\"planet\":0,\"name\":\"   \"},{\"planet\":1,\"name\":\"<b>とても長い長い長い名前の惑星です</b>\"}]}");
            Assert.False(s.CustomPlanetNames.ContainsKey(0));
            Assert.Equal(PlanetSetup.MaxCustomNameLength, PlanetSetup.DisplayName(s).Length);
            Assert.DoesNotContain("<", PlanetSetup.DisplayName(s));
        }

        /// <summary>JsonUtility が欄の初期値を残さなかった場合 (リストは null、数は 0) でも読めて、ブーストも付かない。</summary>
        [Fact]
        public void MissingFields_AsZeroOrNull_StillLoad()
        {
            var d = new SaveData
            {
                version = 2, planetIndex = 0, gridSize = 5,
                inventory = null, facilities = null, veins = null, starUpgrades = null, frontierUpgrades = null,
                manualCounts = null, autoSell = null, ornamentInventory = null, cellOrnaments = null,
                milestonesDone = null, seenHints = null,
                boostCell = 0, boostSecondsLeft = 0, autoSellKeepDefault = 0
            };
            var s = SaveFormat.FromData(d);
            Assert.False(PlayBoost.IsActive(s));
            Assert.Equal(1.0, PlayBoost.Multiplier(s, 0));
            Assert.Equal(100, s.AutoSellKeepDefault);
            Assert.Empty(s.Facilities);
            Assert.Empty(s.SeenHints);
        }
    }
}

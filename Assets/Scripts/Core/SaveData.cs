using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    // セーブの中身 (JSON にする形)。Unity の JsonUtility は Dictionary を扱えないので、リストの DTO にする。
    // 公開フィールドの名前がそのまま JSON のキーになるので、名前を変えると古いセーブが読めなくなる。
    // GameState との変換は SaveFormat.ToData / FromData (Core にあるので Unity なしでテストできる)。

    [Serializable] public sealed class InvEntry { public int id; public double amount; }
    [Serializable] public sealed class FacilityEntry { public int cell; public int kind; public int recipe; public int level; public double paidAmount; public double maintainedSeconds; public double stock; }
    [Serializable] public sealed class AutoSellEntry { public int id; public double keep; }
    [Serializable] public sealed class VeinEntry { public int cell; public int resource; }
    [Serializable] public sealed class ManualEntry { public int id; public long count; }
    [Serializable] public sealed class UpgradeEntry { public string key; public int level; }
    /// <summary>装飾品の所持 (種類 = Ornament.Code と個数)。版3で追加。</summary>
    [Serializable] public sealed class OrnamentStackEntry { public int code; public int count; }
    /// <summary>装飾品の装着 (セルと種類)。版3で追加。</summary>
    [Serializable] public sealed class OrnamentCellEntry { public int cell; public int code; }
    /// <summary>プレイヤーが付けた惑星の名前 (惑星番号と名前)。版8で追加。</summary>
    [Serializable] public sealed class PlanetNameEntry { public int planet; public string name; }

    /// <summary>依頼ボードの依頼1件。版12で追加。</summary>
    [Serializable]
    public sealed class QuestEntry
    {
        public int kind; public int target; public double amount; public double progress;
        public double rewardCredits; public int rewardOrnament = -1; public double rewardGauge;
    }

    [Serializable]
    public sealed class SaveData
    {
        // 保存した版 (SaveFormat.CurrentVersion)。この欄の無い JSON は無いが、念のため既定は 1 (最初の版) にしておく。
        // 方針は SaveFormat のコメント: 船の必要数は惑星の開始時に確定してセーブに残す (版6)。それ以外の仕様は現行を適用する
        public int version = 1;
        public List<InvEntry> inventory = new List<InvEntry>();
        public double credits;
        public double frontierData;
        public double starFragments;
        // 版8まで: 工場グリッドの一辺 (版9からは使わない。移行で解放数の目安にだけ使う)
        public int gridSize;
        public List<FacilityEntry> facilities = new List<FacilityEntry>();
        public List<VeinEntry> veins = new List<VeinEntry>();
        public int tapPowerLevel;
        public int multiTapLevel;
        public List<UpgradeEntry> starUpgrades = new List<UpgradeEntry>();
        public List<UpgradeEntry> frontierUpgrades = new List<UpgradeEntry>();
        public int planetIndex;
        public double shippedRocketParts;
        public double shippedHullPanels;
        // 惑星専用部品の出荷数 (後から追加。古いセーブには無く、JsonUtility が 0 で読む = まだ1つも出荷していない)
        public double shippedColdHullPanels;
        public double shippedHeatRocketParts;
        public double totalPartsProduced;
        public long totalTaps;
        public List<ManualEntry> manualCounts = new List<ManualEntry>();
        public double totalShippedProducts;
        public int tutorialStep;
        public bool tutorialAcknowledged;
        public bool escapeExplained;
        public List<AutoSellEntry> autoSell = new List<AutoSellEntry>();
        public double autoSellKeepDefault = 100;
        public int freePlacements;
        // ---- 版3: 装飾品とプレイ時間ブースト (古いセーブには無く、下の既定値で読む = 何も持っていない) ----
        public List<OrnamentStackEntry> ornamentInventory = new List<OrnamentStackEntry>();
        public List<OrnamentCellEntry> cellOrnaments = new List<OrnamentCellEntry>();
        public double rewardGaugeSeconds;
        public int boostCell = -1;
        public double boostSecondsLeft;
        // 版4: 装飾品の確定ドロップと最初の案内
        public long ornamentTaps;
        public bool hasFoundOrnament;
        public bool ornamentHintShown;
        // 版5: 中間目標 (この惑星で達成したもの) と一度だけの案内 (表示済み)
        public List<string> milestonesDone = new List<string>();
        public List<string> seenHints = new List<string>();
        // 版6: この惑星を始めた時点で確定した船の必要数 (基準) と専用部品の割合。版5以前は読み込み時に現行の式で確定する
        public double planetShipBase;
        public double planetExclusiveShare;
        // 版7: このデータの通算 (脱出しても減らない。実績と生涯統計の集計用)。版6以前は SaveFormat.Migrate で埋める
        public int escapeCount;
        public double shippedProductsAllTime;
        public int boostActivations;
        // 版8: プレイヤーが付けた惑星の名前 (付けた惑星だけ)。版7以前には無く、空 = 全部既定の名前で読む
        public List<PlanetNameEntry> planetNames = new List<PlanetNameEntry>();
        // 版9: 鉱石の解放数とポートの強化。セル番号はステージ付き (Board.Cell)。版8以前は SaveFormat.Migrate で作り直す
        public int oresUnlocked;
        public int portLevel;
        // 版10: ベルト輸送の解放 (設備ごとの収取場所の在庫は FacilityEntry.stock)
        public bool beltTransport;
        // 版11: アップグレードツリーの、第4弾で足したノードの段 (惑星ごと)。版10以前には無く、空 = 何も買っていないで読む
        public List<UpgradeEntry> planetTree = new List<UpgradeEntry>();
        // 版12: 依頼 (惑星ごと) とチャレンジ (このデータの通算)。版11以前には無く、SaveFormat.Migrate で埋める
        public List<QuestEntry> quests = new List<QuestEntry>();
        public double questRerollCooldown;
        public int questSerial;
        public long questsCompleted;
        public long collectCount;
        public bool beltDelivered;
        public List<string> challengesReached = new List<string>();
        public List<string> challengesClaimed = new List<string>();
    }

    public static partial class SaveFormat
    {
        /// <summary>GameState をセーブの形にする (version は CurrentVersion)。</summary>
        public static SaveData ToData(GameState s)
        {
            var d = new SaveData
            {
                version = CurrentVersion,
                credits = s.Credits,
                frontierData = s.FrontierData,
                starFragments = s.StarFragments,
                oresUnlocked = s.OresUnlocked,
                portLevel = s.PortLevel,
                beltTransport = s.BeltTransport,
                tapPowerLevel = s.TapPowerLevel,
                multiTapLevel = s.MultiTapLevel,
                planetIndex = s.PlanetIndex,
                shippedRocketParts = s.ShippedRocketParts,
                shippedHullPanels = s.ShippedHullPanels,
                shippedColdHullPanels = s.ShippedColdHullPanels,
                shippedHeatRocketParts = s.ShippedHeatRocketParts,
                planetShipBase = s.PlanetShipBase,
                planetExclusiveShare = s.PlanetExclusiveShare,
                totalPartsProduced = s.TotalPartsProduced,
                totalTaps = s.TotalTaps,
                totalShippedProducts = s.TotalShippedProducts,
                tutorialStep = (int)s.TutorialStep,
                tutorialAcknowledged = s.TutorialAcknowledged,
                escapeExplained = s.EscapeExplained,
                autoSellKeepDefault = s.AutoSellKeepDefault,
                freePlacements = s.FreePlacements,
                rewardGaugeSeconds = s.RewardGaugeSeconds,
                boostCell = s.BoostCell,
                boostSecondsLeft = s.BoostSecondsLeft,
                ornamentTaps = s.OrnamentTaps,
                hasFoundOrnament = s.HasFoundOrnament,
                ornamentHintShown = s.OrnamentHintShown,
                escapeCount = s.EscapeCount,
                shippedProductsAllTime = s.ShippedProductsAllTime,
                boostActivations = s.BoostActivations,
                questRerollCooldown = s.QuestRerollCooldown,
                questSerial = s.QuestSerial,
                questsCompleted = s.QuestsCompleted,
                collectCount = s.CollectCount,
                beltDelivered = s.BeltDelivered
            };
            foreach (var q in s.Quests)
                d.quests.Add(new QuestEntry
                {
                    kind = (int)q.Kind, target = (int)q.Target, amount = q.Amount, progress = q.Progress,
                    rewardCredits = q.RewardCredits, rewardOrnament = q.RewardOrnament, rewardGauge = q.RewardGaugeSeconds
                });
            d.challengesReached.AddRange(s.ChallengesReached);
            d.challengesReached.Sort(StringComparer.Ordinal);
            d.challengesClaimed.AddRange(s.ChallengesClaimed);
            d.challengesClaimed.Sort(StringComparer.Ordinal);
            foreach (var kv in s.AutoSellKeep) d.autoSell.Add(new AutoSellEntry { id = (int)kv.Key, keep = kv.Value });
            foreach (var kv in s.Inventory) d.inventory.Add(new InvEntry { id = (int)kv.Key, amount = kv.Value });
            foreach (var kv in s.Facilities)
                d.facilities.Add(new FacilityEntry
                {
                    cell = kv.Key,
                    kind = (int)kv.Value.Kind,
                    recipe = kv.Value.Recipe.HasValue ? (int)kv.Value.Recipe.Value : -1,
                    level = kv.Value.Level,
                    paidAmount = kv.Value.PaidAmount,
                    maintainedSeconds = kv.Value.MaintainedSecondsLeft,
                    stock = kv.Value.Stock
                });
            foreach (var kv in s.Veins) d.veins.Add(new VeinEntry { cell = kv.Key, resource = (int)kv.Value });
            foreach (var kv in s.ManualCounts) d.manualCounts.Add(new ManualEntry { id = (int)kv.Key, count = kv.Value });
            foreach (var kv in s.StarUpgrades) d.starUpgrades.Add(new UpgradeEntry { key = kv.Key, level = kv.Value });
            foreach (var kv in s.FrontierUpgrades) d.frontierUpgrades.Add(new UpgradeEntry { key = kv.Key, level = kv.Value });
            var treeIds = new List<string>(s.PlanetTree.Keys);
            treeIds.Sort(StringComparer.Ordinal);
            foreach (var id in treeIds) d.planetTree.Add(new UpgradeEntry { key = id, level = s.PlanetTree[id] });
            foreach (var kv in s.OrnamentInventory) d.ornamentInventory.Add(new OrnamentStackEntry { code = kv.Key, count = kv.Value });
            foreach (var kv in s.CellOrnaments) d.cellOrnaments.Add(new OrnamentCellEntry { cell = kv.Key, code = kv.Value });
            d.milestonesDone.AddRange(s.MilestonesDone);
            d.milestonesDone.Sort(StringComparer.Ordinal);
            d.seenHints.AddRange(s.SeenHints);
            d.seenHints.Sort(StringComparer.Ordinal);
            var planets = new List<int>(s.CustomPlanetNames.Keys);
            planets.Sort();
            foreach (var p in planets) d.planetNames.Add(new PlanetNameEntry { planet = p, name = s.CustomPlanetNames[p] });
            return d;
        }

        /// <summary>セーブの形から GameState を作り、Migrate を通す。</summary>
        public static GameState FromData(SaveData d)
        {
            var s = new GameState
            {
                Credits = d.credits,
                FrontierData = d.frontierData,
                StarFragments = d.starFragments,
                OresUnlocked = Math.Max(1, d.oresUnlocked),
                PortLevel = Math.Max(0, d.portLevel),
                BeltTransport = d.beltTransport,
                TapPowerLevel = d.tapPowerLevel,
                MultiTapLevel = d.multiTapLevel,
                PlanetIndex = d.planetIndex,
                ShippedRocketParts = d.shippedRocketParts,
                ShippedHullPanels = d.shippedHullPanels,
                ShippedColdHullPanels = d.shippedColdHullPanels,
                ShippedHeatRocketParts = d.shippedHeatRocketParts,
                PlanetShipBase = d.planetShipBase,
                PlanetExclusiveShare = d.planetExclusiveShare,
                TotalPartsProduced = d.totalPartsProduced,
                TotalTaps = d.totalTaps,
                TotalShippedProducts = d.totalShippedProducts,
                TutorialStep = (TutorialStep)d.tutorialStep,
                TutorialAcknowledged = d.tutorialAcknowledged,
                EscapeExplained = d.escapeExplained,
                AutoSellKeepDefault = d.autoSellKeepDefault > 0 ? d.autoSellKeepDefault : 100,
                FreePlacements = d.freePlacements,
                RewardGaugeSeconds = d.rewardGaugeSeconds,
                BoostCell = d.boostCell,
                BoostSecondsLeft = d.boostSecondsLeft,
                OrnamentTaps = d.ornamentTaps,
                HasFoundOrnament = d.hasFoundOrnament,
                OrnamentHintShown = d.ornamentHintShown,
                EscapeCount = d.escapeCount,
                ShippedProductsAllTime = d.shippedProductsAllTime,
                BoostActivations = d.boostActivations,
                QuestRerollCooldown = Finite(d.questRerollCooldown, 0, Quests.RerollCooldownSeconds),
                QuestSerial = d.questSerial,
                QuestsCompleted = Math.Max(0, d.questsCompleted),
                CollectCount = Math.Max(0, d.collectCount),
                BeltDelivered = d.beltDelivered
            };
            if (d.quests != null)
                foreach (var e in d.quests)
                {
                    // 壊れた依頼 (知らない種類・資源、数が 0 以下) は読み捨てる。空いた枠は次の判定で補充される
                    if (e == null || (e.kind != 0 && e.kind != 1) || !Enum.IsDefined(typeof(ResourceId), e.target)) continue;
                    if (!(e.amount > 0) || double.IsInfinity(e.amount) || s.Quests.Count >= Quests.BoardSize) continue;
                    s.Quests.Add(new Quest
                    {
                        Kind = (QuestKind)e.kind, Target = (ResourceId)e.target, Amount = e.amount,
                        Progress = Finite(e.progress, 0, e.amount),
                        RewardCredits = Finite(e.rewardCredits, 0, double.MaxValue),
                        RewardOrnament = Ornament.TryFromCode(e.rewardOrnament, out _) ? e.rewardOrnament : -1,
                        RewardGaugeSeconds = Finite(e.rewardGauge, 0, PlayBoost.GaugeFullSeconds)
                    });
                }
            if (d.challengesReached != null) foreach (var id in d.challengesReached) if (!string.IsNullOrEmpty(id)) s.ChallengesReached.Add(id);
            if (d.challengesClaimed != null) foreach (var id in d.challengesClaimed) if (!string.IsNullOrEmpty(id)) s.ChallengesClaimed.Add(id);
            if (d.autoSell != null) foreach (var e in d.autoSell) s.AutoSellKeep[(ResourceId)e.id] = e.keep;
            if (d.inventory != null) foreach (var e in d.inventory) s.Inventory[(ResourceId)e.id] = e.amount;
            if (d.facilities != null)
                foreach (var e in d.facilities)
                    s.Facilities[e.cell] = new PlacedFacility
                    {
                        Kind = (FacilityKind)e.kind,
                        Recipe = e.recipe >= 0 ? (ResourceId)e.recipe : (ResourceId?)null,
                        Level = e.level,
                        PaidAmount = e.paidAmount,
                        MaintainedSecondsLeft = e.maintainedSeconds,
                        Stock = Math.Max(0, double.IsNaN(e.stock) || double.IsInfinity(e.stock) ? 0 : e.stock)
                    };
            if (d.veins != null) foreach (var e in d.veins) s.Veins[e.cell] = (ResourceId)e.resource;
            if (d.manualCounts != null) foreach (var e in d.manualCounts) s.ManualCounts[(ResourceId)e.id] = e.count;
            if (d.starUpgrades != null) foreach (var e in d.starUpgrades) s.StarUpgrades[e.key] = e.level;
            if (d.frontierUpgrades != null) foreach (var e in d.frontierUpgrades) s.FrontierUpgrades[e.key] = e.level;
            if (d.planetTree != null)
                foreach (var e in d.planetTree)
                    if (!string.IsNullOrEmpty(e.key) && e.level > 0) s.PlanetTree[e.key] = e.level;
            if (d.ornamentInventory != null)
                foreach (var e in d.ornamentInventory)
                    if (e.count > 0 && Ornament.TryFromCode(e.code, out var o)) Ornaments.AddToInventory(s, o, e.count);
            if (d.cellOrnaments != null)
                foreach (var e in d.cellOrnaments)
                    if (Ornament.TryFromCode(e.code, out _)) s.CellOrnaments[e.cell] = e.code;
            if (d.milestonesDone != null) foreach (var id in d.milestonesDone) s.MilestonesDone.Add(id);
            if (d.seenHints != null) foreach (var id in d.seenHints) s.SeenHints.Add(id);
            // 名前は読み込み時にも整える (手で書き換えたセーブの長すぎる名前・タグなど)。空になったものは既定の名前に戻す
            if (d.planetNames != null)
                foreach (var e in d.planetNames)
                    if (e != null) PlanetSetup.SetCustomName(s, e.planet, e.name);
            Migrate(s, d.version);
            return s;
        }

        /// <summary>NaN・無限大を lo に、範囲外を lo..hi に寄せる。</summary>
        private static double Finite(double v, double lo, double hi)
            => double.IsNaN(v) || double.IsInfinity(v) ? lo : Math.Max(lo, Math.Min(hi, v));
    }
}

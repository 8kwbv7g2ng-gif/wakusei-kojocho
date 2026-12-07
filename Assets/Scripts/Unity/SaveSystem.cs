using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// GameState の JSON セーブ/ロード。Dictionary は JsonUtility で扱えないため
    /// リスト形式の DTO に変換してから保存する。
    /// </summary>
    public static class SaveSystem
    {
        private static string SavePath => Path.Combine(Application.persistentDataPath, "save.json");
        public const string LastSavedKey = "wk_last_saved_unix";

        [Serializable]
        private sealed class InvEntry { public int id; public double amount; }
        [Serializable]
        private sealed class FacilityEntry { public int cell; public int kind; public int recipe; public int level; public double paidAmount; public double maintainedSeconds; }
        [Serializable]
        private sealed class AutoSellEntry { public int id; public double keep; }
        [Serializable]
        private sealed class VeinEntry { public int cell; public int resource; }
        [Serializable]
        private sealed class ManualEntry { public int id; public long count; }
        [Serializable]
        private sealed class UpgradeEntry { public string key; public int level; }

        [Serializable]
        private sealed class SaveData
        {
            // 保存した版 (SaveFormat.CurrentVersion)。この欄の無い JSON は無いが、念のため既定は 1 (最初の版) にしておく。
            // 方針は SaveFormat のコメント: 古い版でも仕様は現行を適用し、形式の変換が要るときだけ移行を足す
            public int version = 1;
            public List<InvEntry> inventory = new List<InvEntry>();
            public double credits;
            public double frontierData;
            public double starFragments;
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
        }

        public static void Save(GameState s)
        {
            var d = new SaveData
            {
                version = SaveFormat.CurrentVersion,
                credits = s.Credits,
                frontierData = s.FrontierData,
                starFragments = s.StarFragments,
                gridSize = s.GridSize,
                tapPowerLevel = s.TapPowerLevel,
                multiTapLevel = s.MultiTapLevel,
                planetIndex = s.PlanetIndex,
                shippedRocketParts = s.ShippedRocketParts,
                shippedHullPanels = s.ShippedHullPanels,
                shippedColdHullPanels = s.ShippedColdHullPanels,
                shippedHeatRocketParts = s.ShippedHeatRocketParts,
                totalPartsProduced = s.TotalPartsProduced,
                totalTaps = s.TotalTaps,
                totalShippedProducts = s.TotalShippedProducts,
                tutorialStep = (int)s.TutorialStep,
                tutorialAcknowledged = s.TutorialAcknowledged,
                escapeExplained = s.EscapeExplained,
                autoSellKeepDefault = s.AutoSellKeepDefault,
                freePlacements = s.FreePlacements
            };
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
                    maintainedSeconds = kv.Value.MaintainedSecondsLeft
                });
            foreach (var kv in s.Veins) d.veins.Add(new VeinEntry { cell = kv.Key, resource = (int)kv.Value });
            foreach (var kv in s.ManualCounts) d.manualCounts.Add(new ManualEntry { id = (int)kv.Key, count = kv.Value });
            foreach (var kv in s.StarUpgrades) d.starUpgrades.Add(new UpgradeEntry { key = kv.Key, level = kv.Value });
            foreach (var kv in s.FrontierUpgrades) d.frontierUpgrades.Add(new UpgradeEntry { key = kv.Key, level = kv.Value });

            File.WriteAllText(SavePath, JsonUtility.ToJson(d));
            PlayerPrefs.SetString(LastSavedKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            PlayerPrefs.Save();
        }

        public static bool TryLoad(out GameState state)
        {
            state = null;
            if (!File.Exists(SavePath)) return false;
            var d = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
            if (d == null) return false;

            var s = new GameState
            {
                Credits = d.credits,
                FrontierData = d.frontierData,
                StarFragments = d.starFragments,
                GridSize = d.gridSize,
                TapPowerLevel = d.tapPowerLevel,
                MultiTapLevel = d.multiTapLevel,
                PlanetIndex = d.planetIndex,
                ShippedRocketParts = d.shippedRocketParts,
                ShippedHullPanels = d.shippedHullPanels,
                ShippedColdHullPanels = d.shippedColdHullPanels,
                ShippedHeatRocketParts = d.shippedHeatRocketParts,
                TotalPartsProduced = d.totalPartsProduced,
                TotalTaps = d.totalTaps,
                TotalShippedProducts = d.totalShippedProducts,
                TutorialStep = (TutorialStep)d.tutorialStep,
                TutorialAcknowledged = d.tutorialAcknowledged,
                EscapeExplained = d.escapeExplained,
                AutoSellKeepDefault = d.autoSellKeepDefault > 0 ? d.autoSellKeepDefault : 100,
                FreePlacements = d.freePlacements
            };
            if (d.autoSell != null) foreach (var e in d.autoSell) s.AutoSellKeep[(ResourceId)e.id] = e.keep;
            foreach (var e in d.inventory) s.Inventory[(ResourceId)e.id] = e.amount;
            foreach (var e in d.facilities)
                s.Facilities[e.cell] = new PlacedFacility
                {
                    Kind = (FacilityKind)e.kind,
                    Recipe = e.recipe >= 0 ? (ResourceId)e.recipe : (ResourceId?)null,
                    Level = e.level,
                    PaidAmount = e.paidAmount,
                    MaintainedSecondsLeft = e.maintainedSeconds
                };
            foreach (var e in d.veins) s.Veins[e.cell] = (ResourceId)e.resource;
            foreach (var e in d.manualCounts) s.ManualCounts[(ResourceId)e.id] = e.count;
            foreach (var e in d.starUpgrades) s.StarUpgrades[e.key] = e.level;
            foreach (var e in d.frontierUpgrades) s.FrontierUpgrades[e.key] = e.level;
            if (SaveFormat.IsNewerThanCurrent(d.version))
                Debug.LogWarning($"セーブの版 {d.version} はこのアプリ ({SaveFormat.CurrentVersion}) より新しい。分かる項目だけ読み込む");
            SaveFormat.Migrate(s, d.version); // 古い版は現行の仕様をそのまま適用する (今は形式の変換なし)
            state = s;
            return true;
        }

        /// <summary>前回保存からの経過秒 (オフライン進行用)。</summary>
        public static double SecondsSinceLastSave()
        {
            var raw = PlayerPrefs.GetString(LastSavedKey, "");
            if (!long.TryParse(raw, out var last)) return 0;
            return Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - last);
        }
    }
}

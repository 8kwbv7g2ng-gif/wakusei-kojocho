using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    // プロフィール (profile.json) の中身。SaveData と同じく JsonUtility で読み書きできる形 (Dictionary はリストの DTO にする)。
    // 公開フィールドの名前がそのまま JSON のキーになるので、名前を変えると古いプロフィールが読めなくなる。

    /// <summary>解放した実績 (Id と解放した日時 = Unix 秒)。</summary>
    [Serializable] public sealed class AchievementEntry { public string id; public long unlockedUnix; }

    /// <summary>スロットごとの「前回集計した時点の通算」(生涯統計を二重に数えないための基準)。</summary>
    [Serializable]
    public sealed class SlotTallyEntry
    {
        public int slot;
        public long escapes;
        public long taps;
        public double partsProduced;
        public double productsShipped;
        public long ornamentsFound;
        public long boostActivations;
    }

    [Serializable]
    public sealed class ProfileData
    {
        public int version = 1;
        public List<AchievementEntry> achievements = new List<AchievementEntry>();
        // 生涯統計
        public long escapes;
        public long taps;
        public double partsProduced;
        public double productsShipped;
        public long ornamentsFound;
        public long boostActivations;
        public int maxPlanet;
        public int lastSlot;
        public List<SlotTallyEntry> tallies = new List<SlotTallyEntry>();
    }

    /// <summary>
    /// プロフィールの版と変換。方針は SaveFormat と同じ: 欄を足すだけなら古い版は既定値で読み、
    /// 変換が要るときだけ FromData に版ごとの移行を足して CurrentVersion を上げる。
    ///
    /// 版の履歴:
    ///   1: 最初の版 (解放した実績・生涯統計・最後に遊んだスロット・スロットごとの集計の基準)
    /// </summary>
    public static class ProfileFormat
    {
        public const int CurrentVersion = 1;

        public static bool IsNewerThanCurrent(int savedVersion) => savedVersion > CurrentVersion;

        public static ProfileData ToData(Profile p)
        {
            var st = p.Stats;
            var d = new ProfileData
            {
                version = CurrentVersion,
                escapes = st.Escapes,
                taps = st.Taps,
                partsProduced = st.PartsProduced,
                productsShipped = st.ProductsShipped,
                ornamentsFound = st.OrnamentsFound,
                boostActivations = st.BoostActivations,
                maxPlanet = st.MaxPlanet,
                lastSlot = p.LastSlot
            };
            foreach (var kv in p.Unlocked) d.achievements.Add(new AchievementEntry { id = kv.Key, unlockedUnix = kv.Value });
            d.achievements.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
            foreach (var kv in p.Tallied)
            {
                var c = kv.Value;
                d.tallies.Add(new SlotTallyEntry
                {
                    slot = kv.Key,
                    escapes = c.Escapes,
                    taps = c.Taps,
                    partsProduced = c.PartsProduced,
                    productsShipped = c.ProductsShipped,
                    ornamentsFound = c.OrnamentsFound,
                    boostActivations = c.BoostActivations
                });
            }
            d.tallies.Sort((a, b) => a.slot.CompareTo(b.slot));
            return d;
        }

        /// <summary>
        /// 保存の形から Profile を作る。欄の欠け (JsonUtility が null や 0 で読んだ場合) と、負の数・範囲外のスロットのような
        /// 壊れた値は既定値に寄せて読む。新しい版で増えた欄は読み捨てるが、知らない実績の Id は残す (古いアプリで開いても消さない)。
        /// </summary>
        public static Profile FromData(ProfileData d)
        {
            var p = new Profile();
            if (d == null) return p;
            var st = p.Stats;
            st.Escapes = Math.Max(0, d.escapes);
            st.Taps = Math.Max(0, d.taps);
            st.PartsProduced = NonNegative(d.partsProduced);
            st.ProductsShipped = NonNegative(d.productsShipped);
            st.OrnamentsFound = Math.Max(0, d.ornamentsFound);
            st.BoostActivations = Math.Max(0, d.boostActivations);
            st.MaxPlanet = Math.Max(0, d.maxPlanet);
            p.LastSlot = Profile.IsValidSlot(d.lastSlot) ? d.lastSlot : 0;
            if (d.achievements != null)
                foreach (var e in d.achievements)
                {
                    if (e == null || string.IsNullOrEmpty(e.id)) continue;
                    // 同じ Id が2つあれば早い方の日時を残す
                    if (!p.Unlocked.TryGetValue(e.id, out var at) || e.unlockedUnix < at) p.Unlocked[e.id] = e.unlockedUnix;
                }
            if (d.tallies != null)
                foreach (var e in d.tallies)
                {
                    if (e == null || !Profile.IsValidSlot(e.slot)) continue;
                    p.Tallied[e.slot] = new SlotCounters
                    {
                        Escapes = Math.Max(0, e.escapes),
                        Taps = Math.Max(0, e.taps),
                        PartsProduced = NonNegative(e.partsProduced),
                        ProductsShipped = NonNegative(e.productsShipped),
                        OrnamentsFound = Math.Max(0, e.ornamentsFound),
                        BoostActivations = Math.Max(0, e.boostActivations)
                    };
                }
            return p;
        }

        private static double NonNegative(double v) => double.IsNaN(v) || v < 0 ? 0 : v;
    }
}

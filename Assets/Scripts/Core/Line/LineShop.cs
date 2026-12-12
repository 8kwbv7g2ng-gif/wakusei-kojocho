using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>設備の購入とマージ (同じ工程・同じ段位の2台 → 1段上の1台)。</summary>
    public static class LineShop
    {
        /// <summary>1工程に置ける台数の上限: 惑星0で3台、惑星が1つ進むごとに +1 (ツリー「増設」でさらに +1)。</summary>
        public static int SlotCap(LineState s) => LineDefs.BaseSlotCap + Math.Max(0, s.Planet) + LineTree.SlotBonus(s);

        public static int Count(LineState s, string stage) => s.Units.TryGetValue(stage ?? "", out var u) ? u.Count : 0;

        public static bool HasFreeSlot(LineState s, string stage) => Count(s, stage) < SlotCap(s);

        /// <summary>この工程の次の1台の値段 (Cr、1の位で丸め)。</summary>
        public static double Price(LineState s, string stage)
            => PriceAt(s, stage, s.Bought.TryGetValue(stage ?? "", out var b) ? b : 0);

        /// <summary>その工程を bought 台買ったあとの、次の1台の値段。</summary>
        public static double PriceAt(LineState s, string stage, int bought)
        {
            var def = s.Layout.Get(stage);
            if (def == null) return double.PositiveInfinity;
            return Math.Round(def.BasePrice * Math.Pow(LineDefs.PriceGrowth, bought) * LineTree.PriceMultiplier(s));
        }

        public static bool CanBuy(LineState s, string stage)
            => s != null && s.Layout.HasStage(stage) && HasFreeSlot(s, stage) && s.Credits >= Price(s, stage) - 1e-9;

        /// <summary>段位1の設備を1台買って置く。空きが無い・お金が足りないなら false。</summary>
        public static bool TryBuy(LineState s, string stage)
        {
            if (!CanBuy(s, stage)) return false;
            s.Credits -= Price(s, stage);
            s.Bought[stage] = (s.Bought.TryGetValue(stage, out var b) ? b : 0) + 1;
            s.Units[stage].Add(1);
            return true;
        }

        /// <summary>マージできる一番低い段位 (同じ段位が2台以上)。無ければ 0。</summary>
        public static int LowestMergeableTier(LineState s, string stage)
        {
            if (!s.Units.TryGetValue(stage ?? "", out var units)) return 0;
            var counts = new SortedDictionary<int, int>();
            foreach (int t in units) counts[t] = (counts.TryGetValue(t, out var c) ? c : 0) + 1;
            foreach (var kv in counts) if (kv.Value >= 2) return kv.Key;
            return 0;
        }

        public static bool CanMerge(LineState s, string stage, int tier = 0)
        {
            if (s == null || !s.Units.TryGetValue(stage ?? "", out var units)) return false;
            if (tier <= 0) return LowestMergeableTier(s, stage) > 0;
            int n = 0;
            foreach (int t in units) if (t == tier) n++;
            return n >= 2;
        }

        /// <summary>
        /// 同じ段位の2台を1段上の1台にする (無料・すぐ)。tier を省くと一番低い組をマージする。できたら新しい段位、できなければ 0。
        /// </summary>
        public static int TryMerge(LineState s, string stage, int tier = 0)
        {
            if (tier <= 0) tier = LowestMergeableTier(s, stage);
            if (tier <= 0 || !CanMerge(s, stage, tier)) return 0;
            var units = s.Units[stage];
            units.Remove(tier);
            units.Remove(tier);
            units.Add(tier + 1);
            units.Sort((a, b) => b.CompareTo(a)); // 高い段位から並べる (表示の順)
            s.Merges++;
            s.BestTier = Math.Max(s.BestTier, tier + 1);
            return tier + 1;
        }

        /// <summary>この工程の段位の並び (高い順)。</summary>
        public static List<int> Tiers(LineState s, string stage)
        {
            var list = s.Units.TryGetValue(stage ?? "", out var u) ? new List<int>(u) : new List<int>();
            list.Sort((a, b) => b.CompareTo(a));
            return list;
        }
    }
}

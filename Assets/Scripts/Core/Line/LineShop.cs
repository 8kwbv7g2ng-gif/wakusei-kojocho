using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 設備の購入とマージ (同じ工程・同じ段位の2台 → 1段上の1台。レア設備はふつうともマージでき、レア度の高いほうが残る。LineUnit)。
    /// マージで届くのは Lv5 まで (LineDefs.MergeMaxTier)。Lv5 から先は、同じ工程のほかの設備を素材にして1段ずつ強化する (TryUpgrade。Lv30 まで)。
    /// </summary>
    public static class LineShop
    {
        /// <summary>
        /// 1工程に置ける台数の上限: 惑星0で3台、惑星が1つ進むごとに +1 (ツリー「増設」でさらに +1)。
        /// 着陸プロトコルの増設許可で +、一点集中で採掘のほかの工程 −1 (stage を渡したとき。最低1台)。
        /// </summary>
        public static int SlotCap(LineState s, string stage = null)
            => Math.Max(1, LineDefs.BaseSlotCap + Math.Max(0, s.Planet) + LineTree.SlotBonus(s) + LineProtocols.SlotBonus(s, stage)
                           + (stage == null ? 0 : LineFrontier.StageSlotBonus(s, stage)) // 開拓ツリー「採掘の増設」など
                           - LineSpecial.DebrisIn(s, stage)); // 宇宙ゴミ (特殊イベント #114)

        public static int Count(LineState s, string stage) => s.Units.TryGetValue(stage ?? "", out var u) ? u.Count : 0;

        public static bool HasFreeSlot(LineState s, string stage) => Count(s, stage) < SlotCap(s, stage);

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

        // ---- 段位1の直接購入 (ショップを待つ間の放置を減らす) ----
        // Lv2 から上はショップのカードだけ。直接買う Lv1 は、ショップの Lv1 のカードの DirectPremium 倍の値段で、
        // 買うと次の値段が DirectUnits 台分 (Lv2 のカードと同じ) 上がる。ショップのほうが安いので、ショップを待つ意味は残る。
        // 試算 (Tools/line_sim.py。惑星0〜9 を工場を持って続けて遊ぶ・12シード): 直接購入なしで平均 8.6分・10分を超えた回 19/120、
        // この値で 8.2分・17/120 (何もできずに待つ判断の割合 82% → 69%)。×1.5・1台分だと平均 6.9分まで速くなりすぎた。
        // 値を変えたら Tools/line_sim.py の DIRECT_PREMIUM・DIRECT_UNITS も合わせる。
        public const double DirectPremium = 3.0;
        public const int DirectUnits = 2;

        /// <summary>この工程の Lv1 を直接1台買う値段 (ショップの Lv1 のカードの <see cref="DirectPremium"/> 倍。Cr 単位で丸め)。</summary>
        public static double DirectPrice(LineState s, string stage) => Math.Round(Price(s, stage) * DirectPremium);

        public static bool CanBuyDirect(LineState s, string stage)
            => s != null && s.Layout.HasStage(stage) && HasFreeSlot(s, stage) && s.Credits >= DirectPrice(s, stage) - 1e-9;

        /// <summary>最後に直接買った設備の形 (画面の表示用。盤面 (#280) ができるまでの仮。セーブしない)。</summary>
        public static LineShape LastDirectShape;

        /// <summary>Lv1 を直接1台買って置く (空きが無い・お金が足りないなら false)。次の値段は <see cref="DirectUnits"/> 台分上がる。</summary>
        public static bool TryBuyDirect(LineState s, string stage)
        {
            if (!CanBuyDirect(s, stage)) return false;
            s.Credits -= DirectPrice(s, stage);
            int bought = s.Bought.TryGetValue(stage, out var b) ? b : 0;
            // 形はランダム固定 (仮。Issue #279): 買った台数を番号にして LineGen の入口で引く
            LastDirectShape = LineGen.RollFor(s, LineGen.SeedFor(s, LineGen.PathDirect, bought), stage).Shape;
            s.Bought[stage] = bought + DirectUnits;
            s.Units[stage].Add(LineUnit.Make(1, 0));
            LineUnit.SortDesc(s.Units[stage]);
            return true;
        }

        /// <summary>段位1の設備を1台買って置く (ショップの Lv1 のカードと同じ値段。照合・試験用。画面からは <see cref="TryBuyDirect"/>)。空きが無い・お金が足りないなら false。</summary>
        public static bool TryBuy(LineState s, string stage)
        {
            if (!CanBuy(s, stage)) return false;
            s.Credits -= Price(s, stage);
            s.Bought[stage] = (s.Bought.TryGetValue(stage, out var b) ? b : 0) + 1;
            s.Units[stage].Add(1);
            return true;
        }

        /// <summary>マージできる一番低い段位 (同じ段位が2台以上。Lv5 より下だけ)。無ければ 0。</summary>
        public static int LowestMergeableTier(LineState s, string stage)
        {
            if (!s.Units.TryGetValue(stage ?? "", out var units)) return 0;
            var counts = new SortedDictionary<int, int>();
            foreach (int u in units) { int t = LineUnit.Tier(u); counts[t] = (counts.TryGetValue(t, out var c) ? c : 0) + 1; }
            foreach (var kv in counts) if (kv.Value >= 2 && kv.Key < LineDefs.MergeMaxTier) return kv.Key;
            return 0;
        }

        /// <summary>
        /// 自動マージ (Issue #198) でマージする段位: ふつうの設備 (レア度 0) だけで同じ段位が2台以上ある一番低い段位。無ければ 0。
        /// なぜ: レア設備は自動で消えると困るので、ふつうは手動に任せる (レアも含めるのは着陸プロトコル P09)。
        /// </summary>
        public static int LowestPlainMergeableTier(LineState s, string stage)
        {
            if (s == null || !s.Units.TryGetValue(stage ?? "", out var units)) return 0;
            var counts = new SortedDictionary<int, int>();
            foreach (int u in units)
            {
                if (LineUnit.Rarity(u) > 0) continue;
                int t = LineUnit.Tier(u);
                counts[t] = (counts.TryGetValue(t, out var c) ? c : 0) + 1;
            }
            foreach (var kv in counts) if (kv.Value >= 2 && kv.Key < LineDefs.MergeMaxTier) return kv.Key;
            return 0;
        }

        public static bool CanMerge(LineState s, string stage, int tier = 0)
        {
            if (s == null || !s.Units.TryGetValue(stage ?? "", out var units)) return false;
            if (LineSpecial.MergeBlocked(s)) return false; // 凍結 (特殊イベント #113)
            if (tier <= 0) return LowestMergeableTier(s, stage) > 0;
            if (tier >= LineDefs.MergeMaxTier) return false; // Lv5 から先は強化 (TryUpgrade)
            int n = 0;
            foreach (int u in units) if (LineUnit.Tier(u) == tier) n++;
            return n >= 2;
        }

        /// <summary>
        /// 同じ段位の2台を1段上の1台にする (無料・すぐ)。tier を省くと一番低い組をマージする。できたら新しい段位、できなければ 0。
        /// </summary>
        public static int TryMerge(LineState s, string stage, int tier = 0, bool plainOnly = false)
        {
            if (tier <= 0) tier = LowestMergeableTier(s, stage);
            if (tier <= 0 || !CanMerge(s, stage, tier)) return 0;
            var units = s.Units[stage];
            // 一番レアな1台と一番ふつうの1台を合わせる (レアを無駄にしない)。できた1台には高いほうのレア度が残る
            int hi = -1, lo = -1;
            foreach (int u in units)
            {
                if (LineUnit.Tier(u) != tier || (plainOnly && LineUnit.Rarity(u) > 0)) continue;
                if (hi < 0 || LineUnit.Rarity(u) > LineUnit.Rarity(hi)) hi = u;
            }
            units.Remove(hi);
            foreach (int u in units)
            {
                if (LineUnit.Tier(u) != tier || (plainOnly && LineUnit.Rarity(u) > 0)) continue;
                if (lo < 0 || LineUnit.Rarity(u) < LineUnit.Rarity(lo)) lo = u;
            }
            units.Remove(lo);
            int up = tier + 1;
            // 大当たりマージ (着陸プロトコル)・段飛ばしの勘と合成の極意 (開拓ツリー): 決まった確率で2段上がる
            double lucky = LineProtocols.LuckyMergeChance(s) + LineFrontier.SkipChance(s);
            lucky += LineSpecial.LuckyBonus(s, lucky); // 闇市: くじ引き炉・勝負師の血
            if (lucky > 0 && new Random(LuckySeed(s)).NextDouble() < lucky) up = tier + 2;
            up = Math.Min(up, LineDefs.MergeMaxTier); // マージで届くのは Lv5 まで
            int made = LineUnit.Make(up, LineUnit.Rarity(hi));
            units.Add(made);
            LineUnit.SortDesc(units); // 高い段位から並べる (表示の順)
            LineFacilityBoost.OnMerge(s, stage, hi, lo, made); // 施設ブーストはできた 1 台に移る
            s.Merges++;
            s.BestTier = Math.Max(s.BestTier, up);
            LineFrontier.OnMerge(s, stage); // マージ還元・連鎖の勢い (開拓ツリー)
            LineProtocols.OnMerge(s, stage); // マージの手間賃 (着陸プロトコル P09)
            return up;
        }

        // ---- Lv5 から先の強化 (Lv30 化・案1) ----

        /// <summary>この段位の設備を1段強化するのに素材として消える台数 (Lv5→6 から。強化できない段位なら 0)。</summary>
        public static int UpgradeCost(int tier) => tier >= LineDefs.MergeMaxTier ? LineDefs.UpgradeMaterials(tier + 1) : 0;

        /// <summary>強化する1台: その段位で一番レアな1台 (レア設備の強化 R41 が無ければふつうの設備だけ。無ければ -1)。</summary>
        private static int UpgradeTarget(LineState s, List<int> units, int tier)
        {
            int hi = -1;
            bool rare = LineFrontier.CanUpgradeRare(s);
            foreach (int u in units)
            {
                if (LineUnit.Tier(u) != tier) continue;
                if (!rare && LineUnit.Rarity(u) > 0) continue;
                if (hi < 0 || LineUnit.Rarity(u) > LineUnit.Rarity(hi)) hi = u;
            }
            return hi;
        }

        /// <summary>
        /// 強化の素材にする設備 (同じ工程のほかの設備から、Lv の低い順・同じ Lv ならふつうから)。足りなければ足りる分だけ。
        /// 状態は変えない。
        /// </summary>
        public static List<int> UpgradeMaterials(LineState s, string stage, int tier)
        {
            var list = new List<int>();
            if (s == null || !s.Units.TryGetValue(stage ?? "", out var units)) return list;
            int cost = UpgradeCost(tier), target = UpgradeTarget(s, units, tier);
            if (cost <= 0 || target < 0) return list;
            var rest = new List<int>(units);
            rest.Remove(target);
            rest.Sort((a, b) =>
            {
                int c = LineUnit.Tier(a).CompareTo(LineUnit.Tier(b));
                return c != 0 ? c : LineUnit.Rarity(a).CompareTo(LineUnit.Rarity(b));
            });
            for (int i = 0; i < rest.Count && i < cost; i++) list.Add(rest[i]);
            return list;
        }

        /// <summary>この段位の設備を強化できるか (Lv5〜29 の強化できる1台があり、職人の上限の内で、素材の台数が足り、凍結していない)。</summary>
        public static bool CanUpgrade(LineState s, string stage, int tier)
        {
            if (s == null || !s.Units.TryGetValue(stage ?? "", out var units)) return false;
            if (LineSpecial.MergeBlocked(s)) return false; // 凍結 (特殊イベント #113)
            int cost = UpgradeCost(tier);
            if (tier + 1 > LineFrontier.TierCap(s)) return false; // 職人の上限 (開拓ツリー)
            return cost > 0 && UpgradeTarget(s, units, tier) >= 0 && units.Count - 1 >= cost;
        }

        /// <summary>強化できる一番高い段位 (Lv5〜29)。無ければ 0。</summary>
        public static int HighestUpgradableTier(LineState s, string stage)
        {
            int best = 0;
            if (s?.Units.TryGetValue(stage ?? "", out var units) == true)
                foreach (int u in units)
                {
                    int t = LineUnit.Tier(u);
                    if (t > best && CanUpgrade(s, stage, t)) best = t;
                }
            return best;
        }

        /// <summary>
        /// Lv5 以上の1台を、同じ工程のほかの設備を素材にして1段上げる (Lv6〜10 は1台、Lv11〜20 は2台、Lv21〜30 は3台が消える)。
        /// レア度は強化した1台のまま。できたら新しい段位、できなければ 0。マージの回数・マージ還元・連鎖の勢いはマージと同じに数える。
        /// </summary>
        public static int TryUpgrade(LineState s, string stage, int tier)
        {
            if (!CanUpgrade(s, stage, tier)) return 0;
            var units = s.Units[stage];
            var materials = UpgradeMaterials(s, stage, tier);
            int target = UpgradeTarget(s, units, tier);
            units.Remove(target);
            foreach (int m in materials) units.Remove(m);
            int up = tier + 1;
            int made = LineUnit.Make(up, LineUnit.Rarity(target));
            units.Add(made);
            LineUnit.SortDesc(units);
            LineFacilityBoost.OnMerge(s, stage, target, target, made); // 施設ブーストは強化した 1 台について行く
            s.Merges++;
            s.BestTier = Math.Max(s.BestTier, up);
            LineFrontier.OnMerge(s, stage); // マージ還元・連鎖の勢い (開拓ツリー)
            return up;
        }

        private static int LuckySeed(LineState s)
        {
            unchecked { return ((15485863 * 31 + s.RunSeed) * 31 + s.Planet) * 31 + s.Merges; }
        }

        /// <summary>この工程の段位の並び (高い順。レア度は除く)。</summary>
        public static List<int> Tiers(LineState s, string stage)
        {
            var list = new List<int>();
            foreach (int u in UnitsOf(s, stage)) list.Add(LineUnit.Tier(u));
            return list;
        }

        /// <summary>この工程の設備の値 (段位 + レア度。LineUnit) の並び (高い順)。</summary>
        public static List<int> UnitsOf(LineState s, string stage)
        {
            var list = s.Units.TryGetValue(stage ?? "", out var u) ? new List<int>(u) : new List<int>();
            LineUnit.SortDesc(list);
            return list;
        }
    }
}

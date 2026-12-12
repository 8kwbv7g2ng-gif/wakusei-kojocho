using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>ショップのカード1枚 (設備1台)。値段はカードが出たときに決まる。</summary>
    public sealed class LineOffer
    {
        public string Stage;
        /// <summary>段位 (1 ふつう / 2 レア / 3 超レア)。</summary>
        public int Tier = 1;
        public double Price;
        /// <summary>このショップで買ったか。</summary>
        public bool Sold;
    }

    /// <summary>カードを買えない理由 (画面の表示)。</summary>
    public enum LineOfferState { CanBuy, Poor, Full, Sold }

    /// <summary>
    /// ラウンドごとのショップ (Issue #84 / #89。設備の直接購入をやめたので、設備はここでだけ手に入る。モック Tools/design-mock-skillshop)。
    /// - 酸素 (10分) の1分ごとを1ラウンドとみなす (<see cref="Rounds"/> ラウンド)。ラウンドの終わり (酸素の残り 9:00, 8:00 … 1:00) に開く。
    ///   開いている間は酸素も止まるので、ラウンドの区切りは酸素の目盛りといつも同じ。最初のショップは着いて1分後
    /// - カードは <see cref="Cards"/> 枚。どれも設備1台 (工程はなるべく重ならない)。段位はレア度で、高いほど出にくい
    ///   (<see cref="TierWeights"/>: Lv1 ふつう 78% / Lv2 レア 18% / Lv3 超レア 4%)。
    ///   値段は直接購入の値段 (LineShop.Price) の式で、Lv1 の何台分かだけ続けて買った合計 (Lv2 = 2台分、Lv3 = 4台分)
    /// - 買える分だけ何枚でも買える。置き場 (台数の上限) が満杯の工程のカードは買えない
    /// - 「入れ替え」(<see cref="RerollCost"/> Cr。1回ごとに倍) で、買っていないカードを引き直す
    /// - 閉じると残りのカードは消える
    /// スキルのカードと、惑星5つ・10分クリアに合わせた調整は Issue #84 (ここは設備のカードだけ)。
    /// 引きは惑星番号・何回目のショップか・入れ替え回数・やり直し回数から決める (乱数の状態はセーブしない)。
    /// 値を変えたら Tools/line_sim.py の --shop も合わせる。
    /// </summary>
    public static class LineStore
    {
        /// <summary>1ラウンドの秒数 (酸素の目盛り1つ)。</summary>
        public const double RoundSeconds = LineOxygen.Full / Rounds;
        /// <summary>1惑星のラウンド数 (酸素 10分 ÷ 1分)。</summary>
        public const int Rounds = 10;
        public const int Cards = 4;
        /// <summary>レア度ごとの出やすさ (段位, 割合)。合計 1。</summary>
        public static readonly (int Tier, double Weight)[] TierWeights = { (1, 0.78), (2, 0.18), (3, 0.04) };
        public const double RerollBase = 20;

        public static bool IsOpen(LineState s) => s != null && s.Offers.Count > 0;

        /// <summary>いまのラウンド (1..Rounds)。酸素の減り方で決まる。</summary>
        public static int Round(LineState s)
            => s == null ? 1 : Math.Min(Rounds, Elapsed(s) + 1);

        /// <summary>もう終わったラウンドの区切りのうち、ショップを開く分 (0..Rounds-1。最後のラウンドの後は酸素切れなので開かない)。</summary>
        public static int ShopsDue(LineState s) => s == null ? 0 : Math.Min(Rounds - 1, Elapsed(s));

        private static int Elapsed(LineState s)
            => Math.Max(0, (int)Math.Floor((LineOxygen.Full - s.OxygenLeft) / RoundSeconds + 1e-6));

        /// <summary>次のショップまでの秒数 (開いている間は 0。最後のラウンドで、もう来ないなら -1)。</summary>
        public static double SecondsLeft(LineState s)
        {
            if (s == null || IsOpen(s)) return 0;
            double next = Math.Floor((s.OxygenLeft - 1e-6) / RoundSeconds) * RoundSeconds;
            return next <= 0 ? -1 : s.OxygenLeft - next;
        }

        /// <summary>ラウンドの区切りを過ぎていたら開く (酸素を減らしたあとに呼ぶ)。開いたら true。</summary>
        public static bool Advance(LineState s)
        {
            if (s == null || IsOpen(s) || s.ShipComplete || s.OxygenLeft <= 0) return false;
            if (s.ShopVisits >= ShopsDue(s)) return false;
            Open(s);
            return true;
        }

        /// <summary>ショップを開いてカードを並べる (確かめ用にいつでも開ける)。</summary>
        public static void Open(LineState s)
        {
            if (s == null) return;
            s.ShopVisits = Math.Max(s.ShopVisits + 1, ShopsDue(s)); // 区切りをいくつか飛ばしても1回だけ開く
            s.Rerolls = 0;
            s.Offers.Clear();
            Deal(s, Cards);
        }

        /// <summary>閉じる。残りのカードは消え、次はラウンドの区切りで開く。</summary>
        public static void Close(LineState s)
        {
            if (s == null) return;
            s.Offers.Clear();
            s.Rerolls = 0;
        }

        public static double RerollCost(LineState s) => Math.Round(RerollBase * Math.Pow(2, s == null ? 0 : s.Rerolls));

        public static bool CanReroll(LineState s) => IsOpen(s) && s.Credits >= RerollCost(s) - 1e-9 && s.Offers.Exists(o => !o.Sold);

        /// <summary>買っていないカードを引き直す。</summary>
        public static bool TryReroll(LineState s)
        {
            if (!CanReroll(s)) return false;
            s.Credits -= RerollCost(s);
            s.Rerolls++;
            int keep = 0;
            var kept = new List<LineOffer>();
            foreach (var o in s.Offers) if (o.Sold) { kept.Add(o); keep++; }
            s.Offers.Clear();
            s.Offers.AddRange(kept);
            Deal(s, Cards - keep);
            return true;
        }

        public static LineOfferState StateOf(LineState s, LineOffer o)
        {
            if (o.Sold) return LineOfferState.Sold;
            if (LineShop.Count(s, o.Stage) >= LineShop.SlotCap(s)) return LineOfferState.Full;
            return s.Credits >= o.Price - 1e-9 ? LineOfferState.CanBuy : LineOfferState.Poor;
        }

        /// <summary>i 枚目のカードを買う。設備はその工程の空き枠に入る。</summary>
        public static bool TryBuy(LineState s, int index)
        {
            if (!IsOpen(s) || index < 0 || index >= s.Offers.Count) return false;
            var o = s.Offers[index];
            if (StateOf(s, o) != LineOfferState.CanBuy) return false;
            s.Credits -= o.Price;
            s.Units[o.Stage].Add(o.Tier);
            s.Units[o.Stage].Sort((a, b) => b.CompareTo(a));
            s.Bought[o.Stage] = (s.Bought.TryGetValue(o.Stage, out var b0) ? b0 : 0) + UnitsOf(o.Tier);
            s.BestTier = Math.Max(s.BestTier, o.Tier);
            o.Sold = true;
            return true;
        }

        /// <summary>段位 tier の1台が Lv1 の何台分か (Lv1 = 1、Lv2 = 2、Lv3 = 4)。買うと、その分だけ値段が上がる。</summary>
        public static int UnitsOf(int tier) => 1 << (Math.Max(1, tier) - 1);

        /// <summary>レア度の名前 (画面の表示)。</summary>
        public static string RarityName(int tier) => tier >= 3 ? "超レア" : tier == 2 ? "レア" : "ふつう";

        /// <summary>カードの値段: 直接購入の値段 (LineShop.Price) で、Lv1 を <see cref="UnitsOf"/> 台続けて買った合計。</summary>
        public static double PriceOf(LineState s, string stage, int tier)
        {
            int b0 = s.Bought.TryGetValue(stage ?? "", out var b) ? b : 0;
            double p = 0;
            for (int k = 0; k < UnitsOf(tier); k++) p += LineShop.PriceAt(s, stage, b0 + k);
            return p;
        }

        /// <summary>0..1 の値からレア度を決める (TierWeights の順に区切る)。</summary>
        public static int TierFor(double r)
        {
            foreach (var (tier, w) in TierWeights)
            {
                if (r < w) return tier;
                r -= w;
            }
            return TierWeights[TierWeights.Length - 1].Tier;
        }

        private static void Deal(LineState s, int count)
        {
            if (count <= 0 || s.Layout == null) return;
            var rng = new Random(Seed(s));
            var pool = new List<string>();
            foreach (var def in s.Layout.Stages) pool.Add(def.Id);
            var used = new HashSet<string>();
            foreach (var o in s.Offers) used.Add(o.Stage);
            // 惑星に着いて最初のショップは、案内 (手順1) の工程を必ず1枚入れる
            if (s.ShopVisits == 1 && s.Rerolls == 0)
            {
                string first = LineTutorial.TargetStage(s);
                if (first != null && !used.Contains(first)) { s.Offers.Add(Make(s, first, 1)); used.Add(first); count--; }
            }
            for (int i = 0; i < count; i++)
            {
                var free = pool.FindAll(id => !used.Contains(id));
                if (free.Count == 0) free = pool;
                string stage = free[rng.Next(free.Count)];
                used.Add(stage);
                int tier = TierFor(rng.NextDouble());
                s.Offers.Add(Make(s, stage, tier));
            }
        }

        private static LineOffer Make(LineState s, string stage, int tier)
            => new LineOffer { Stage = stage, Tier = tier, Price = PriceOf(s, stage, tier) };

        private static int Seed(LineState s)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + s.Planet;
                h = h * 31 + s.ShopVisits;
                h = h * 31 + s.Rerolls;
                h = h * 31 + s.Retries;
                return h;
            }
        }
    }
}

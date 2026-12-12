using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>ショップのカード1枚 (設備1台)。値段はカードが出たときに決まる。</summary>
    public sealed class LineOffer
    {
        public string Stage;
        /// <summary>段位 (1 か 2)。</summary>
        public int Tier = 1;
        public double Price;
        /// <summary>このショップで買ったか。</summary>
        public bool Sold;
    }

    /// <summary>カードを買えない理由 (画面の表示)。</summary>
    public enum LineOfferState { CanBuy, Poor, Full, Sold }

    /// <summary>
    /// 1分ごとのショップ (Issue #89 で設備の直接購入をやめたので、設備はここでだけ手に入る。モック Tools/design-mock-skillshop)。
    /// - 惑星に着いて <see cref="FirstIn"/> 秒、その後は閉じてから <see cref="Interval"/> 秒ごとに開く。数えるのは酸素と同じ遊んでいる時間
    /// - カードは <see cref="Cards"/> 枚。どれも設備1台 (工程はなるべく重ならない。<see cref="Tier2Chance"/> で Lv2)。
    ///   値段はいまの直接購入の値段 (LineShop.Price) と同じ式。Lv2 は2台分
    /// - 買える分だけ何枚でも買える。置き場 (台数の上限) が満杯の工程のカードは買えない
    /// - 「入れ替え」(<see cref="RerollCost"/> Cr。1回ごとに倍) で、買っていないカードを引き直す
    /// - 閉じると残りのカードは消える
    /// スキルのカードと、惑星5つ・10分クリアに合わせた調整は Issue #84 (ここは設備のカードだけ)。
    /// 引きは惑星番号・何回目のショップか・入れ替え回数・やり直し回数から決める (乱数の状態はセーブしない)。
    /// 値を変えたら Tools/line_sim.py の --shop も合わせる。
    /// </summary>
    public static class LineStore
    {
        public const double FirstIn = 30;
        public const double Interval = 60;
        public const int Cards = 4;
        public const double Tier2Chance = 0.2;
        public const double RerollBase = 20;

        public static bool IsOpen(LineState s) => s != null && s.Offers.Count > 0;

        /// <summary>次のショップまでの秒数 (開いている間は 0)。</summary>
        public static double SecondsLeft(LineState s) => s == null || IsOpen(s) ? 0 : Math.Max(0, s.ShopIn);

        /// <summary>遊んだ時間 dt だけ数え、0 になったら開く。開いたら true。</summary>
        public static bool Advance(LineState s, double dt)
        {
            if (s == null || IsOpen(s) || dt <= 0 || double.IsNaN(dt)) return false;
            s.ShopIn -= dt;
            if (s.ShopIn > 1e-9) return false;
            Open(s);
            return true;
        }

        /// <summary>ショップを開いてカードを並べる (確かめ用にいつでも開ける)。</summary>
        public static void Open(LineState s)
        {
            if (s == null) return;
            s.ShopVisits++;
            s.Rerolls = 0;
            s.ShopIn = 0;
            s.Offers.Clear();
            Deal(s, Cards);
        }

        /// <summary>閉じる。残りのカードは消え、次まで Interval 秒。</summary>
        public static void Close(LineState s)
        {
            if (s == null) return;
            s.Offers.Clear();
            s.Rerolls = 0;
            s.ShopIn = Interval;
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
            s.Bought[o.Stage] = (s.Bought.TryGetValue(o.Stage, out var b0) ? b0 : 0) + (o.Tier >= 2 ? 2 : 1);
            s.BestTier = Math.Max(s.BestTier, o.Tier);
            o.Sold = true;
            return true;
        }

        /// <summary>カードの値段: 直接購入の値段 (LineShop.Price) と同じ。Lv2 は 次の1台 + その次の1台。</summary>
        public static double PriceOf(LineState s, string stage, int tier)
        {
            double p = LineShop.Price(s, stage);
            if (tier < 2) return p;
            return p + Math.Round(p * LineDefs.PriceGrowth);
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
                int tier = rng.NextDouble() < Tier2Chance ? 2 : 1;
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

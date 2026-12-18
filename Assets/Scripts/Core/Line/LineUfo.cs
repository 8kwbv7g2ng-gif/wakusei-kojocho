using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>交易UFOの様子 (セーブする)。</summary>
    public enum LineUfoState { Waiting = 0, Here = 1, Gone = 2 }

    /// <summary>
    /// 交易UFO (Issue #81。行商人から変更。モック Tools/design-mock-ufo)。
    /// - 惑星ごとに <see cref="VisitChance"/> の確率で1回来る。来る時刻は酸素の残り <see cref="EarliestLeft"/>〜<see cref="LatestLeft"/> の間
    ///   (着いて3分たってから。ショップの開く1分ごとの区切りとは重ねない)
    /// - 来たら <see cref="StaySeconds"/> 秒 (酸素の秒) とどまる。「あとで」で閉じても、とどまっている間はヘッダーから交易できる
    /// - 交易は1回だけ。交易中は工場も酸素も止まる (ショップと同じ)。交易を終えると UFO は去る
    /// - 売るのは消費アイテム (LineItems) をどれも1つずつ。支払いは Cr
    /// 来るかどうか・来る時刻は惑星番号とやり直し回数から決める (セーブにも残す)。確率・時刻・値段は仮。
    /// </summary>
    public static class LineUfo
    {
        public const double VisitChance = 0.6;
        public const double LatestLeft = 420;   // 酸素の残り 7:00 より後に来る
        public const double EarliestLeft = 150; // 酸素の残り 2:30 より前に来る
        public const double StaySeconds = 90;
        /// <summary>
        /// ショップが開くこれだけ前 (秒) には来ない (Issue #168)。来た直後にショップに切り替わると、買った品を使う前に画面が変わってしまう。
        /// ショップが開いた直後 (区切りの後 5 秒) も避ける。
        /// </summary>
        public const double ShopMargin = 20;

        /// <summary>この惑星に来るか・いつ来るかを決める (着いたとき・やり直したときに呼ぶ)。</summary>
        public static void Plan(LineState s)
        {
            if (s == null) return;
            s.UfoState = LineUfoState.Waiting;
            s.UfoSold.Clear();
            s.UfoTrading = false;
            var rng = new Random(Seed(s));
            if (rng.NextDouble() >= VisitChance * LineProtocols.UfoChanceMultiplier(s)) { s.UfoAt = -1; return; } // 幸運の星図で2倍 (Issue #132)
            double at = EarliestLeft + rng.NextDouble() * (LatestLeft - EarliestLeft);
            // 1分ごとのショップの区切りの前 ShopMargin 秒と後 5 秒は避ける (Issue #168。r は次のショップまでの秒数)
            double r = at % LineStore.RoundSeconds;
            if (r < ShopMargin) at += ShopMargin - r; else if (r > LineStore.RoundSeconds - 5) at -= r - (LineStore.RoundSeconds - 5);
            s.UfoAt = Math.Round(at);
        }

        public static bool IsHere(LineState s) => s != null && s.UfoState == LineUfoState.Here;
        public static bool IsTrading(LineState s) => IsHere(s) && s.UfoTrading;

        /// <summary>去るまでの秒数 (来ていなければ 0)。</summary>
        public static double SecondsLeft(LineState s) => IsHere(s) ? Math.Max(0, s.OxygenLeft - (s.UfoAt - StaySeconds)) : 0;

        /// <summary>
        /// 酸素を減らしたあとに呼ぶ。来たら true (お知らせを出す)。とどまる時間を過ぎたら去る。
        /// 船が完成した後・酸素切れの後は来ない。
        /// </summary>
        public static bool Advance(LineState s)
        {
            if (s == null || s.UfoTrading) return false;
            if (s.UfoState == LineUfoState.Here && SecondsLeft(s) <= 0) { s.UfoState = LineUfoState.Gone; return false; }
            if (s.UfoState != LineUfoState.Waiting || s.UfoAt <= 0 || s.ShipComplete || s.OxygenLeft <= 0) return false;
            if (s.OxygenLeft > s.UfoAt + 1e-6) return false;
            // 酸素が増えた (酸素 +1分) などで区切りがずれ、もうすぐショップが開くなら、ショップのあと 5 秒まで待つ (Issue #168)
            double toShop = LineStore.SecondsLeft(s);
            if (toShop > 0 && toShop < ShopMargin && !LineStore.IsOpen(s))
            {
                double later = s.OxygenLeft - toShop - 5;
                s.UfoAt = later > 0 ? later : -1;
                return false;
            }
            s.UfoState = LineUfoState.Here;
            if (SecondsLeft(s) <= 0) { s.UfoState = LineUfoState.Gone; return false; } // 飛ばしすぎて、もう去った
            return true;
        }

        /// <summary>確かめ用: 今すぐ来させる。</summary>
        public static void ArriveNow(LineState s)
        {
            if (s == null) return;
            s.UfoAt = s.OxygenLeft;
            s.UfoState = LineUfoState.Here;
            s.UfoSold.Clear();
            s.UfoTrading = false;
        }

        /// <summary>交易を始める (1回だけ)。</summary>
        public static bool Open(LineState s)
        {
            if (!IsHere(s) || s.UfoTrading) return false;
            s.UfoTrading = true;
            return true;
        }

        /// <summary>交易を終える。UFO は去る。</summary>
        public static void Close(LineState s)
        {
            if (s == null || !s.UfoTrading) return;
            s.UfoTrading = false;
            s.UfoState = LineUfoState.Gone;
        }

        public static IReadOnlyList<LineItemDef> Stock => LineItems.All;

        public static bool Sold(LineState s, string id) => s != null && s.UfoSold.Contains(id);

        public static LineOfferState StateOf(LineState s, string id)
        {
            if (Sold(s, id)) return LineOfferState.Sold;
            return s.Credits >= LineItems.PriceOf(s, id) - 1e-9 ? LineOfferState.CanBuy : LineOfferState.Poor;
        }

        /// <summary>品を1つ買う (持ち物に入る)。</summary>
        public static bool TryBuy(LineState s, string id)
        {
            if (!IsTrading(s) || LineItems.Find(id) == null || StateOf(s, id) != LineOfferState.CanBuy) return false;
            if (!LineItems.HasRoom(s, LineProtocols.CargoCount(s))) return false; // キャラクターのアイテムスロット (Issue #350)
            s.Credits -= LineItems.PriceOf(s, id);
            s.UfoSold.Add(id);
            LineItems.Add(s, id, LineProtocols.CargoCount(s)); // 大きな荷台 (Issue #132)
            return true;
        }

        private static int Seed(LineState s)
        {
            unchecked
            {
                int h = 7919;
                h = h * 31 + s.Planet;
                h = h * 31 + s.Retries;
                return h;
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>消費アイテム1種類 (交易UFOで買い、持っておいて好きなときに使う)。</summary>
    public sealed class LineItemDef
    {
        public string Id;
        public string Name;
        public string Description;
        /// <summary>交易UFOの値段 = 船の目標の Cr × この割合 (10 Cr 単位で丸め)。</summary>
        public double PriceRate;
        /// <summary>しばらく効く品の秒数 (遊んだ秒数で減る。0 ならすぐ効く品)。</summary>
        public double Seconds;
    }

    /// <summary>
    /// 消費アイテム (Issue #81 の整理「交易UFOは消費アイテムを売る」)。買った品は持っておき、ステータスの欄でタップして使う。
    /// 持っている品は脱出で次の惑星へ持っていく (工場と同じ。LineCarry)。しばらく効く品の残り時間は惑星ごと (脱出で消える)。
    /// 値段・効き目は仮 (Issue #81 のモックの品から、10分の惑星に合うものを選んだ)。
    /// </summary>
    public static class LineItems
    {
        public const string LineBoost = "line_x2";
        public const string SaleBoost = "sale_x2";
        public const string Oxygen = "oxygen";
        public const string BottleneckUp = "bn_up";

        public const double BoostSeconds = 60;
        public const double OxygenSeconds = 60;

        public static readonly IReadOnlyList<LineItemDef> All = new[]
        {
            new LineItemDef { Id = LineBoost, Name = "ライン ×2", Description = "60秒間、全工程の速さ ×2", PriceRate = 0.08, Seconds = BoostSeconds },
            new LineItemDef { Id = SaleBoost, Name = "売値 ×2", Description = "60秒間、出荷の売値 ×2", PriceRate = 0.08, Seconds = BoostSeconds },
            new LineItemDef { Id = Oxygen, Name = "酸素 +1分", Description = "残りの酸素を1分増やす (満タンまで)", PriceRate = 0.10 },
            new LineItemDef { Id = BottleneckUp, Name = "律速の工程 +1 Lv", Description = "律速の工程の一番低い Lv の設備を1つ上げる", PriceRate = 0.12 },
        };

        public static LineItemDef Find(string id)
        {
            foreach (var d in All) if (d.Id == id) return d;
            return null;
        }

        public static int Count(LineState s, string id) => s != null && id != null && s.Items.TryGetValue(id, out var n) ? n : 0;

        public static int TotalCount(LineState s)
        {
            int n = 0;
            if (s != null) foreach (var kv in s.Items) n += Math.Max(0, kv.Value);
            return n;
        }

        public static void Add(LineState s, string id, int n = 1)
        {
            if (s == null || Find(id) == null || n <= 0) return;
            s.Items[id] = Count(s, id) + n;
        }

        /// <summary>しばらく効く品の残り秒数 (効いていなければ 0)。</summary>
        public static double BoostLeft(LineState s, string id) => s != null && id != null && s.Boosts.TryGetValue(id, out var v) ? Math.Max(0, v) : 0;

        /// <summary>使えるか (持っていて、今使って意味がある)。</summary>
        public static bool CanUse(LineState s, string id)
        {
            if (s == null || Count(s, id) <= 0 || s.ShipComplete && id != Oxygen) return false;
            switch (id)
            {
                case Oxygen: return s.OxygenLeft > 0 && s.OxygenLeft < LineOxygen.Full - 1e-6;
                case BottleneckUp: return LowestUnitIndex(s, LineAnalysis.Bottleneck(s)) >= 0;
                default: return Find(id) != null;
            }
        }

        /// <summary>使う。使えたら true。</summary>
        public static bool TryUse(LineState s, string id)
        {
            if (!CanUse(s, id)) return false;
            switch (id)
            {
                case LineBoost:
                case SaleBoost:
                    s.Boosts[id] = BoostLeft(s, id) + Find(id).Seconds * LineProtocols.ItemSecondsMultiplier(s) * LineFrontier.ItemSecondsMultiplier(s); // 効いている間に使うと延びる。効果の持続 (Issue #132)
                    break;
                case Oxygen:
                    s.OxygenLeft = Math.Min(LineOxygen.Full, s.OxygenLeft + OxygenSeconds);
                    break;
                case BottleneckUp:
                {
                    string stage = LineAnalysis.Bottleneck(s);
                    var units = s.Units[stage];
                    int i = LowestUnitIndex(s, stage);
                    int u = units[i];
                    int up = LineUnit.Tier(u) + 1; // 職人の上限 (開拓ツリー) を超えないことは LowestUnitIndex が見ている
                    units[i] = LineUnit.Make(up, LineUnit.Rarity(u));
                    LineUnit.SortDesc(units);
                    s.BestTier = Math.Max(s.BestTier, up);
                    break;
                }
            }
            s.Items[id] = Count(s, id) - 1;
            if (s.Items[id] <= 0) s.Items.Remove(id);
            return true;
        }

        private static int LowestUnitIndex(LineState s, string stage)
        {
            if (stage == null || !s.Units.TryGetValue(stage, out var units) || units.Count == 0) return -1;
            int best = 0;
            for (int i = 1; i < units.Count; i++)
                if (LineUnit.CompareDesc(units[i], units[best]) > 0) best = i; // 段位が低いほう (同じならふつうのほう)
            return LineUnit.Tier(units[best]) >= LineFrontier.TierCap(s) ? -1 : best; // 一番低いのが職人の上限 (はじめは Lv5) なら上げられない
        }

        // ---- 効き目 (LineSim が使う) ----

        public static double SpeedMultiplier(LineState s) => BoostLeft(s, LineBoost) > 0 ? 2.0 : 1.0;
        public static double SaleMultiplier(LineState s) => BoostLeft(s, SaleBoost) > 0 ? 2.0 : 1.0;

        /// <summary>しばらく効く品の時間を進める (LineSim.Tick の終わりで、遊んだ秒数ぶん)。</summary>
        public static void Tick(LineState s, double dt)
        {
            if (s == null || s.Boosts.Count == 0) return;
            var keys = new List<string>(s.Boosts.Keys);
            foreach (var k in keys)
            {
                double v = s.Boosts[k] - dt;
                if (v <= 1e-9) s.Boosts.Remove(k); else s.Boosts[k] = v;
            }
        }

        /// <summary>交易UFOでの値段 (船の目標の Cr に比べた割合。10 Cr 単位)。</summary>
        public static double PriceOf(LineState s, string id)
        {
            var d = Find(id);
            if (s == null || d == null) return double.PositiveInfinity;
            return Math.Max(10, Math.Round(s.ShipNeed * d.PriceRate * LineFrontier.ItemPriceMultiplier(s) / 10) * 10); // 品物の値引き・お得意さま (開拓ツリー)
        }
    }
}

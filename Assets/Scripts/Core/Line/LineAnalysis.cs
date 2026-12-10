using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>工程1つの表示用データ (画面はこれを並べるだけ。式を画面側に写さない)。</summary>
    public sealed class LineStageReport
    {
        public LineStageId Id;
        public string Name;
        /// <summary>最大の速さ (1分あたりに作れる数。出荷は売れる数)。</summary>
        public double CapacityPerMin;
        /// <summary>実際に作っている数 (1分あたり、平滑化)。</summary>
        public double FlowPerMin;
        /// <summary>燃料タンク換算の最大の速さ (1分あたり)。工程どうしの比較用。</summary>
        public double TanksPerMin;
        /// <summary>材料待ちの割合 0..1。</summary>
        public double Starved;
        /// <summary>置き場が満杯で止まっている割合 0..1。</summary>
        public double Blocked;
        /// <summary>この工程の前の置き場 (材料 → 個数)。</summary>
        public List<(ResourceId item, double count)> InputPiles = new List<(ResourceId, double)>();
        /// <summary>一番遅い工程か (ボトルネック)。</summary>
        public bool IsBottleneck;
        /// <summary>この工程が一番遅くなくなる所まで速くすると、チェーン全体が何倍になるか (ボトルネックでなければ 1)。</summary>
        public double GainIfFixed = 1.0;
        public int Units;
        public int SlotCap;
        public List<int> Tiers;
        public double Price;
        public bool CanBuy;
        public bool CanMerge;
        public bool HasFreeSlot;
    }

    /// <summary>チェーン全体の表示用データ。</summary>
    public sealed class LineReport
    {
        public List<LineStageReport> Stages = new List<LineStageReport>();
        /// <summary>ボトルネックの工程。</summary>
        public LineStageId Bottleneck;
        /// <summary>チェーンの最大の速さ (燃料タンク/分)。</summary>
        public double LineTanksPerMin;
        /// <summary>実際の出荷 (燃料タンク/分、平滑化)。</summary>
        public double ShippedPerMin;
        /// <summary>完成までの目安の秒数 (いまの出荷の速さのまま。出荷が止まっていれば -1)。</summary>
        public double EtaSeconds;
    }

    /// <summary>ボトルネックの判定と、画面に出す数字をまとめる。</summary>
    public static class LineAnalysis
    {
        /// <summary>
        /// 一番遅い工程 (燃料タンク換算の速さが最小)。並んだら上流 (工程の順で前) を選ぶ
        /// (上流が詰まっていれば下流は待つしかないので、先に手を入れるべきは上流)。
        /// </summary>
        public static LineStageId Bottleneck(LineState s)
        {
            LineStageId best = LineDefs.Stages[0].Id;
            double min = double.MaxValue;
            foreach (var def in LineDefs.Stages)
            {
                double v = LineSim.TanksPerSecond(s, def.Id);
                if (v < min - 1e-12) { min = v; best = def.Id; }
            }
            return best;
        }

        /// <summary>ボトルネックを2番目に遅い工程の速さまで上げたら、全体が何倍になるか。</summary>
        public static double GainIfFixed(LineState s, LineStageId stage)
        {
            double self = LineSim.TanksPerSecond(s, stage);
            double next = double.MaxValue, min = double.MaxValue;
            foreach (var def in LineDefs.Stages)
            {
                double v = LineSim.TanksPerSecond(s, def.Id);
                min = Math.Min(min, v);
                if (def.Id != stage) next = Math.Min(next, v);
            }
            if (self > min + 1e-12 || self <= 1e-12) return 1.0;
            return next / self;
        }

        public static LineReport Report(LineState s)
        {
            s.EnsureShape();
            var r = new LineReport { Bottleneck = Bottleneck(s), LineTanksPerMin = LineSim.LineTanksPerSecond(s) * 60 };
            foreach (var def in LineDefs.Stages)
            {
                var st = s.Status[def.Id];
                var sr = new LineStageReport
                {
                    Id = def.Id, Name = def.Name,
                    CapacityPerMin = LineSim.Capacity(s, def.Id) * 60,
                    FlowPerMin = st.Flow * 60,
                    TanksPerMin = LineSim.TanksPerSecond(s, def.Id) * 60,
                    Starved = st.Starved, Blocked = st.Blocked,
                    IsBottleneck = def.Id == r.Bottleneck,
                    GainIfFixed = def.Id == r.Bottleneck ? GainIfFixed(s, def.Id) : 1.0,
                    Units = LineShop.Count(s, def.Id), SlotCap = LineShop.SlotCap(s),
                    Tiers = LineShop.Tiers(s, def.Id),
                    Price = LineShop.Price(s, def.Id), CanBuy = LineShop.CanBuy(s, def.Id),
                    CanMerge = LineShop.CanMerge(s, def.Id), HasFreeSlot = LineShop.HasFreeSlot(s, def.Id)
                };
                foreach (var (item, _) in def.Inputs) sr.InputPiles.Add((item, s.Stock(item)));
                r.Stages.Add(sr);
                if (def.Id == LineStageId.Ship) r.ShippedPerMin = st.Flow * 60;
            }
            double left = Math.Max(0, LineDefs.ShipRequirement - s.Shipped);
            r.EtaSeconds = left <= 0 ? 0 : (r.ShippedPerMin > 1e-6 ? left / (r.ShippedPerMin / 60) : -1);
            return r;
        }

        /// <summary>工程の状態のひとこと (仮の画面とプローブ用)。</summary>
        public static string StatusText(LineStageReport r)
        {
            if (r.IsBottleneck) return r.GainIfFixed > 1.005 ? $"詰まり (解消で +{(r.GainIfFixed - 1) * 100:0}%)" : "詰まり";
            if (r.Blocked > 0.5) return "置き場が満杯";
            if (r.Starved > 0.5) return $"素材待ち {r.Starved * 100:0}%";
            return "順調";
        }
    }
}

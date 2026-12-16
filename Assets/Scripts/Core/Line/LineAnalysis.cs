using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>工程1つの表示用データ (画面はこれを並べるだけ。式を画面側に写さない)。</summary>
    public sealed class LineStageReport
    {
        public string Id;
        public string Name;
        /// <summary>最大の速さ (1分あたりに作れる数。1回で何個もできる工程は個数で数える。出荷は売れる数)。</summary>
        public double CapacityPerMin;
        /// <summary>実際に作っている数 (1分あたり、平滑化。個数で数える)。</summary>
        public double FlowPerMin;
        /// <summary>1回に作る個数 (充電は4個ずつ、ボルトや導線は2本ずつ)。</summary>
        public double OutputCount = 1;
        /// <summary>出荷品に換算した最大の速さ (1分あたり)。工程どうしの比較用。</summary>
        public double ProductsPerMin;
        /// <summary>材料待ちの割合 0..1。</summary>
        public double Starved;
        /// <summary>置き場が満杯で止まっている割合 0..1。</summary>
        public double Blocked;
        /// <summary>この工程の前の置き場 (材料 → 個数)。</summary>
        public List<(string item, double count)> InputPiles = new List<(string, double)>();
        /// <summary>一番遅い工程か (ボトルネック)。</summary>
        public bool IsBottleneck;
        /// <summary>この工程が一番遅くなくなる所まで速くすると、チェーン全体が何倍になるか (ボトルネックでなければ 1)。</summary>
        public double GainIfFixed = 1.0;
        /// <summary>この工程の盤に置いてある台数 (手持ちは入らない)。</summary>
        public int Units;
        public List<int> Tiers;
        /// <summary>設備の値 (段位 + 100×レア度。LineUnit。Tiers と同じ並び)。</summary>
        public List<int> UnitValues;
        /// <summary>設備ごとに稼働しているか (UnitValues と同じ並び。つながっていなければ false。Issue #281)。</summary>
        public List<bool> UnitActive;
        /// <summary>設備ごとの隣接ボーナスの倍率 (UnitValues と同じ並び。1.0 ならボーナスなし。Issue #282)。</summary>
        public List<double> UnitBonus;
        /// <summary>稼働している台数 (盤に置いてあってもつながっていない台は入らない)。</summary>
        public int ActiveUnits;
        public double Price;
        public bool CanBuy;
        public bool CanMerge;
        /// <summary>次に買う1台を受け取れるか (盤に置ける場所か手持ちの空きがある。変更前: 工程の空き枠 HasFreeSlot)。</summary>
        public bool CanStore;
    }

    /// <summary>チェーン全体の表示用データ。</summary>
    public sealed class LineReport
    {
        public List<LineStageReport> Stages = new List<LineStageReport>();
        /// <summary>ボトルネックの工程。</summary>
        public string Bottleneck;
        /// <summary>チェーンの最大の速さ (出荷品/分)。</summary>
        public double LineProductsPerMin;
        /// <summary>実際の出荷 (出荷品/分、平滑化)。</summary>
        public double ShippedPerMin;
        /// <summary>完成までの目安の秒数 (いまの出荷の速さのまま。出荷が止まっていれば -1)。</summary>
        public double EtaSeconds;
    }

    /// <summary>ボトルネックの判定と、画面に出す数字をまとめる。</summary>
    public static class LineAnalysis
    {
        /// <summary>
        /// 一番遅い工程 (出荷品に換算した速さが最小)。並んだら上流 (工程の順で前) を選ぶ
        /// (上流が詰まっていれば下流は待つしかないので、先に手を入れるべきは上流)。
        /// </summary>
        public static string Bottleneck(LineState s)
        {
            string best = s.Layout.Stages[0].Id;
            double min = double.MaxValue;
            foreach (var def in s.Layout.Stages)
            {
                double v = LineSim.ProductsPerSecond(s, def.Id);
                if (v < min - 1e-12) { min = v; best = def.Id; }
            }
            return best;
        }

        /// <summary>ボトルネックを2番目に遅い工程の速さまで上げたら、全体が何倍になるか。</summary>
        public static double GainIfFixed(LineState s, string stage)
        {
            double self = LineSim.ProductsPerSecond(s, stage);
            double next = double.MaxValue, min = double.MaxValue;
            foreach (var def in s.Layout.Stages)
            {
                double v = LineSim.ProductsPerSecond(s, def.Id);
                min = Math.Min(min, v);
                if (def.Id != stage) next = Math.Min(next, v);
            }
            if (self > min + 1e-12 || self <= 1e-12) return 1.0;
            return next / self;
        }

        public static LineReport Report(LineState s)
        {
            s.EnsureShape();
            var r = new LineReport { Bottleneck = Bottleneck(s), LineProductsPerMin = LineSim.LineProductsPerSecond(s) * 60 };
            foreach (var def in s.Layout.Stages)
            {
                var st = s.Status[def.Id];
                var unitValues = LineShop.UnitsOf(s, def.Id);
                var sr = new LineStageReport
                {
                    Id = def.Id, Name = def.Name,
                    CapacityPerMin = LineSim.Capacity(s, def.Id) * 60 * def.OutputCount,
                    FlowPerMin = st.Flow * 60 * def.OutputCount,
                    OutputCount = def.OutputCount,
                    ProductsPerMin = LineSim.ProductsPerSecond(s, def.Id) * 60,
                    Starved = st.Starved, Blocked = st.Blocked,
                    IsBottleneck = def.Id == r.Bottleneck,
                    GainIfFixed = def.Id == r.Bottleneck ? GainIfFixed(s, def.Id) : 1.0,
                    Units = LineShop.Count(s, def.Id),
                    Tiers = LineShop.Tiers(s, def.Id),
                    UnitValues = unitValues,
                    UnitActive = LineAdjacency.ActiveFlags(s, def.Id, unitValues),
                    UnitBonus = LineAdjacency.ActiveBonusMultipliers(s, def.Id, unitValues),
                    ActiveUnits = LineAdjacency.ActiveCount(s, def.Id),
                    Price = LineShop.Price(s, def.Id), CanBuy = LineShop.CanBuy(s, def.Id),
                    CanMerge = LineShop.CanMerge(s, def.Id), CanStore = LineBoardOps.CanStore(s, LineBoardOps.NextBuyShape(s, def.Id))
                };
                foreach (var (item, _) in def.Inputs) sr.InputPiles.Add((item, s.Stock(item)));
                r.Stages.Add(sr);
                if (def.IsFinal) r.ShippedPerMin = st.Flow * def.OutputCount * 60; // 組立が作った出荷品がそのまま売れる
            }
            r.EtaSeconds = EtaSeconds(s, EtaCrPerSecond(s));
            return r;
        }

        /// <summary>
        /// 「完成まで」の見込みに使う稼ぎの速さ (Cr/秒)。出荷の実際の速さを、障害や災害で跳ねないようゆっくりならしたもの (Issue #166)。
        /// </summary>
        public static double EtaCrPerSecond(LineState s)
        {
            s.EnsureShape();
            var fin = s.Layout.FinalStage;
            return s.Status[fin.Id].EtaFlow * fin.OutputCount * LineSim.SalePrice(s);
        }

        /// <summary>稼ぎの速さ (Cr/秒) から完成までの秒数。完成していれば 0、出荷が止まっていて見込めなければ −1。</summary>
        public static double EtaSeconds(LineState s, double crPerSec)
        {
            // 目標は Cr なので、残りを稼ぎの速さで割る
            double left = Math.Max(0, s.ShipNeed - s.Earned);
            return left <= 0 ? 0 : (crPerSec > 1e-6 ? left / crPerSec : -1);
        }

        /// <summary>工程の状態のひとこと (仮の画面とプローブ用)。</summary>
        public static string StatusText(LineStageReport r)
        {
            if (r.Units > 0 && r.ActiveUnits == 0) return "つながっていない"; // 前後の工程の設備に接していない (Issue #281)
            if (r.IsBottleneck) return r.GainIfFixed > 1.005 ? $"詰まり (解消で +{(r.GainIfFixed - 1) * 100:0}%)" : "詰まり";
            if (r.Blocked > 0.5) return "置き場が満杯";
            if (r.Starved > 0.5) return $"素材待ち {r.Starved * 100:0}%";
            return "順調";
        }
    }
}

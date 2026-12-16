using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>ラインの詰まりの原因 (Issue #288)。直し方が違う: 遅いなら設備を増やす・マージ・強化、つながっていないなら配置を直す。</summary>
    public enum LineBottleneckCause
    {
        /// <summary>遅い工程が律速 (設備を増やす／マージ／強化)。</summary>
        Slow,
        /// <summary>つながっていない工程がある (配置を直す。速さは 0)。律速の札より先に出す (仮置き。docs/shared-decisions.md「パズル配置式」)。</summary>
        Disconnected,
    }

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
        /// <summary>置いてあるのにつながっていない台数 (Units - ActiveUnits。Issue #288)。</summary>
        public int InactiveUnits;
        /// <summary>設備はあるのに 1 台も稼働していない (配置が原因で速さ 0)。設備が 0 台の工程は含まない (Issue #288)。</summary>
        public bool Disconnected;
        /// <summary>稼働している設備の隣接ボーナスの平均 (0.15 = +15%。Issue #288)。</summary>
        public double BonusNow;
        /// <summary>隣接ボーナスの最大 (0.30)。</summary>
        public double BonusMax;
        /// <summary>
        /// 隣接ボーナスにまだ伸びしろがあるか (稼働が 2 台以上で、平均が最大に届かない)。
        /// 同じ工程の設備が 1 台しかなければ、増やさない限りボーナスは付かないので false。
        /// </summary>
        public bool BonusHeadroom;
        /// <summary>稼働している各設備にもう 1 台ずつ接したら、この工程の速さが何倍になるか (1 以上。「あと1台接すれば」の見込み)。</summary>
        public double GainIfOneMoreNeighbor = 1.0;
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
        /// <summary>詰まりの原因 (つながっていない工程があれば Disconnected。そのとき律速の札 IsBottleneck はどの工程にも付かない)。</summary>
        public LineBottleneckCause Cause;
        /// <summary>つながっていない工程 (工程の順。Issue #288)。</summary>
        public List<string> DisconnectedStages = new List<string>();
        /// <summary>鎖が切れている所 (この工程が前の工程につながっていない)。つながっていない工程がなければ null。</summary>
        public string BreakStage;
        /// <summary>つなぎ直したらチェーンが出す速さ (出荷品/分)。稼働していない設備があるときだけ (なければ 0)。隣接ボーナスなしで数える (最低限の見込み)。</summary>
        public double LineProductsPerMinIfReconnected;
        /// <summary>
        /// つなぎ直したときの改善率 (つなぎ直した速さ ÷ いまの速さ)。いまが 0 のときは倍率にならないので 0 (LineProductsPerMinIfReconnected を見る)。
        /// 稼働していない設備がなければ 1。
        /// </summary>
        public double GainIfReconnected = 1.0;
        /// <summary>各設備にもう 1 台ずつ接し直したら、チェーン全体が何倍になるか (1 以上。ボトルネックが動くので工程ごとの合計ではない)。</summary>
        public double GainIfOneMoreNeighbor = 1.0;
        /// <summary>各設備が最大の隣接ボーナスまで接し直したら、チェーン全体が何倍になるか (1 以上)。</summary>
        public double GainIfBonusMaxed = 1.0;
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
            // 設備が 0 台の工程があれば、そこが律速 (止めているのは設備の不足)。全工程が 0 になる (盤がつながらない) ので、速さでは決められない (Issue #288)
            foreach (var def in s.Layout.Stages)
                if (!s.Units.TryGetValue(def.Id, out var have) || have.Count == 0) return def.Id;
            foreach (var def in s.Layout.Stages)
            {
                // つながっていない工程は速さ 0 で必ず最小になってしまう。それは「遅い」ではなく「配置の問題」なので律速からは外す
                // (律速の強化アイテム・補正・ツリーは、動いている工程のうち一番遅いところに効かせる。Issue #288)
                if (LineAdjacency.IsDisconnected(s, def.Id)) continue;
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
                if (LineAdjacency.IsDisconnected(s, def.Id)) continue; // 配置の問題の工程は、速さを上げる比べ合いに入れない (Issue #288)
                double v = LineSim.ProductsPerSecond(s, def.Id);
                min = Math.Min(min, v);
                if (def.Id != stage) next = Math.Min(next, v);
            }
            if (self > min + 1e-12 || self <= 1e-12 || next == double.MaxValue) return 1.0;
            return next / self;
        }

        /// <summary>つながっていない工程があるか (Issue #288)。</summary>
        public static bool AnyDisconnected(LineState s)
        {
            foreach (var def in s.Layout.Stages) if (LineAdjacency.IsDisconnected(s, def.Id)) return true;
            return false;
        }

        /// <summary>
        /// 設備の置き場所に関係なく全部つながっているとしたときの、チェーンの速さ (出荷品/秒)。隣接ボーナスは付けない (最低限の見込み)。
        /// 盤は変えない (一時的に AssumeConnected を立てて戻す。つながりのキャッシュも元に戻す)。
        /// </summary>
        public static double ReconnectedProductsPerSecond(LineState s)
        {
            LineAdjacency.Of(s); // 先に作っておく (戻すキャッシュを持つため)
            var saved = s.AdjacencyCache;
            bool prev = s.AssumeConnected;
            s.AssumeConnected = true;
            try { return LineSim.LineProductsPerSecond(s); }
            finally { s.AssumeConnected = prev; s.AdjacencyCache = saved; }
        }

        public static LineReport Report(LineState s)
        {
            s.EnsureShape();
            var r = new LineReport { Bottleneck = Bottleneck(s), LineProductsPerMin = LineSim.LineProductsPerSecond(s) * 60 };
            foreach (var def in s.Layout.Stages)
                if (LineAdjacency.IsDisconnected(s, def.Id)) r.DisconnectedStages.Add(def.Id);
            r.Cause = r.DisconnectedStages.Count > 0 ? LineBottleneckCause.Disconnected : LineBottleneckCause.Slow;
            bool anyInactive = false;
            foreach (var def in s.Layout.Stages) if (LineAdjacency.InactiveCount(s, def.Id) > 0) anyInactive = true;
            if (anyInactive)
            {
                // つなぎ直したら (置いてあるのに稼働していない設備が全部つながったら) どれだけ速くなるか。いまが 0 なら倍率にならないので 0 とし、速さそのものを見る
                double now = LineSim.LineProductsPerSecond(s), re = ReconnectedProductsPerSecond(s);
                r.LineProductsPerMinIfReconnected = re * 60;
                r.GainIfReconnected = now > 1e-12 ? re / now : 0;
            }
            if (r.Cause == LineBottleneckCause.Disconnected) r.BreakStage = LineAdjacency.FirstBreak(s);
            double cur = LineSim.LineProductsPerSecond(s);
            if (cur > 1e-12)
            {
                r.GainIfOneMoreNeighbor = Math.Max(1.0, LineSim.LineProductsPerSecond(s, true, LineAdjacencyMode.OneMore) / cur);
                r.GainIfBonusMaxed = Math.Max(1.0, LineSim.LineProductsPerSecond(s, true, LineAdjacencyMode.Max) / cur);
            }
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
                    // つながっていない工程があるあいだは律速の札を付けない (配置の直しが先。Issue #288 の案・仮置き)
                    IsBottleneck = r.Cause == LineBottleneckCause.Slow && def.Id == r.Bottleneck,
                    GainIfFixed = r.Cause == LineBottleneckCause.Slow && def.Id == r.Bottleneck ? GainIfFixed(s, def.Id) : 1.0,
                    Units = LineShop.Count(s, def.Id),
                    Tiers = LineShop.Tiers(s, def.Id),
                    UnitValues = unitValues,
                    UnitActive = LineAdjacency.ActiveFlags(s, def.Id, unitValues),
                    UnitBonus = LineAdjacency.ActiveBonusMultipliers(s, def.Id, unitValues),
                    ActiveUnits = LineAdjacency.ActiveCount(s, def.Id),
                    InactiveUnits = LineAdjacency.InactiveCount(s, def.Id),
                    Disconnected = LineAdjacency.IsDisconnected(s, def.Id),
                    BonusNow = LineAdjacency.MeanBonus(s, def.Id),
                    BonusMax = LineDefs.AdjacencyBonusMax,
                    Price = LineShop.Price(s, def.Id), CanBuy = LineShop.CanBuy(s, def.Id),
                    CanMerge = LineShop.CanMerge(s, def.Id), CanStore = LineBoardOps.CanStore(s, LineBoardOps.NextBuyShape(s, def.Id))
                };
                sr.BonusHeadroom = sr.ActiveUnits >= 2 && sr.BonusNow < sr.BonusMax - 1e-9;
                double capNow = LineSim.Capacity(s, def.Id);
                if (sr.BonusHeadroom && capNow > 1e-12)
                    sr.GainIfOneMoreNeighbor = Math.Max(1.0, LineSim.Capacity(s, def.Id, true, LineAdjacencyMode.OneMore) / capNow);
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
            if (r.Disconnected) return "つながっていない"; // 前後の工程の設備に接していない (Issue #281・#288)
            if (r.IsBottleneck) return r.GainIfFixed > 1.005 ? $"詰まり (解消で +{(r.GainIfFixed - 1) * 100:0}%)" : "詰まり";
            if (r.Blocked > 0.5) return "置き場が満杯";
            if (r.Starved > 0.5) return $"素材待ち {r.Starved * 100:0}%";
            return "順調";
        }
    }
}

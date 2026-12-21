using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 新核の流れの計算。工程ごとに「置ける分だけ作りたい量」を出し、材料を分け合って作る (2パス)。
    ///
    /// 1パス目: 各工程の作りたい回数 = 速さ x dt。出す先の置き場の空き (上限 - いまの数) を超えない (満杯なら止まる = 前に山積み)。
    ///          材料ごとに、使いたい量の合計を出す。
    /// 2パス目: 材料ごとの配分率 = min(1, 置き場にある数 / 使いたい量の合計)。足りなければ使う工程が等しく絞られる
    ///          (鉄は鉄板とパイプが使いたい量の比で分け合う)。各工程は一番足りない材料の率で回る (= 素材待ち)。
    ///          材料を引いてから、作った物を置き場に足す (この tick に作った物は次の tick から使える)。
    /// 出荷は盤面外の常設 (Issue #278): 最後の工程 (組立) の出力はそのまま売ってクレジットにし、船の完成度の分子に足す (置き場には置かない)。
    /// 1回で何個もできる工程 (OutputCount) は、その数だけ置き場 (組立は売る個数) に足す。
    /// 工程の並び・レシピは工場の表 (s.Layout)。表の順に計算する (順で結果は変わらない: 材料を引いてから作った物を足すため)。
    /// 値を変えたら Tools/line_sim.py も合わせる (照合テスト)。
    /// </summary>
    public static class LineSim
    {
        /// <summary>
        /// 工程の最大の速さ (サイクル/秒): 設備の段位の倍率の合計 x 基本 x ツリーの増速 x プロトコル。
        /// momentary = false なら、しばらくだけの増減 (効果アイテム・天気・障害・フルライン・始動ブースト・段位の追い風) を入れない
        /// (速さの段位 LineRank はこちらで比べる)。律速の自動補正 (プロトコル) は、いちばん遅い工程に掛かる。
        /// </summary>
        public static double Capacity(LineState s, string stage, bool momentary = true, LineAdjacencyMode bonus = LineAdjacencyMode.Actual)
        {
            double c = BaseCapacity(s, stage, momentary, bonus);
            if (c > 0 && HasBottleneckBoost(s) && stage == SlowestBase(s, momentary, bonus))
                c *= BottleneckBoost(s);
            return c;
        }

        private static double BaseCapacity(LineState s, string stage, bool momentary, LineAdjacencyMode bonus = LineAdjacencyMode.Actual)
        {
            var def = s.Layout.Get(stage);
            if (def == null) return 0;
            double mult = LineTree.MergeMultiplier(s) + (momentary ? LineSpecial.MergeBonus(s) : 0); // 流星群・合成の触媒 (特殊イベント)
            double sum = 0;
            // つながっていない設備は 0 (Issue #281。採掘から組立まで途切れずにつながっている設備だけが数に入る)
            // 隣接ボーナス (Issue #282): 設備ごとの速さに (1 + ボーナス) を掛ける。ブースト ×3・段位・ツリーとはすべて乗算
            var entries = LineAdjacency.ActiveEntries(s, stage);
            if (entries.Count > 0)
            {
                int boostId = momentary && LineFacilityBoost.Active(s) && stage == s.BoostStage ? s.BoostPieceId : 0; // 施設ブースト: 設備 1 台ぶんだけ ×3 (盤の設備の Id で指す。Issue #292)
                var ids = LineAdjacency.ActiveEntryIds(s, stage);
                for (int i = 0; i < entries.Count; i++)
                {
                    var (u, adj) = entries[i];
                    // 隣接ボーナスを「もし」で見る分析 (Issue #288): もう 1 台接したら / 最大まで接したら。通常 (Actual) の速さは変わらない
                    double a = bonus == LineAdjacencyMode.Actual ? adj : LineAdjacency.WhatIfMultiplier(adj, bonus);
                    double f = LineUnit.SpeedMultiplier(u, mult) * LineFrontier.UnitFactor(s, u, mult) * a; // 開拓ツリー (合成の技術など)
                    if (boostId != 0 && i < ids.Count && ids[i] == boostId) f *= LineFacilityBoost.Multiplier;
                    sum += f;
                }
            }
            double c = def.BaseRate * sum * LineTree.StageSpeedMultiplier(s, stage)
                       * LineProtocols.SpeedMultiplier(s) * LineProtocols.StageMultiplier(s, stage); // 着陸プロトコル (Issue #132)
            if (!momentary) return c;
            return c * LineItems.SpeedMultiplier(s)
                   * LineEvents.WeatherMultiplier(s, stage) * LineEvents.FaultMultiplier(s, stage) // 天気と障害 (Issue #82 / #83)
                   * LineRank.FullLineMultiplier(s) * LineProtocols.MomentaryMultiplier(s) // フルライン (Issue #129)・始動ブーストなど
                   * LineFrontier.ChainMultiplier(s, stage) // 連鎖の勢い (開拓ツリー)
                   * LineSpecial.SpeedMultiplier(s, stage) // 彗星・重力異常・停電・商船団など (特殊イベント #94〜#117)
                   * LineAbilities.SpeedMultiplier(s); // キャラクターの能力 6〜11 (Issue #350。能力なしは 1)
        }

        /// <summary>律速の自動補正 (着陸プロトコル) でその工程に掛かる倍率 (掛からなければ 1)。</summary>
        public static double BottleneckFactor(LineState s, string stage, bool momentary = true)
            => HasBottleneckBoost(s) && stage == SlowestBase(s, momentary) ? BottleneckBoost(s) : 1.0;

        /// <summary>いちばん遅い工程に掛ける倍率 (律速の自動補正 (プロトコル) × 律速の手当て・完全なライン (開拓ツリー))。</summary>
        private static double BottleneckBoost(LineState s)
            => (LineProtocols.Has(s, LineProtocols.BottleneckFix) ? LineProtocols.BottleneckMultiplier(s) : 1.0) * LineFrontier.BottleneckMultiplier(s);

        private static bool HasBottleneckBoost(LineState s) => BottleneckBoost(s) > 1.0 + 1e-12;

        /// <summary>律速の自動補正より前の速さで、いちばん遅い工程 (並んだら上流)。</summary>
        private static string SlowestBase(LineState s, bool momentary, LineAdjacencyMode bonus = LineAdjacencyMode.Actual)
        {
            string best = null;
            double min = double.MaxValue;
            foreach (var def in s.Layout.Stages)
            {
                // つながっていない工程 (設備はあるが 1 台も稼働しない) は速さ 0 だが、補正を掛けても動かない。
                // 補正は「動いている工程のうち一番遅いところ」に回す (Issue #288。変更前は 0 の工程が選ばれて補正が空振りした)
                if (LineAdjacency.IsDisconnected(s, def.Id)) continue;
                double v = BaseCapacity(s, def.Id, momentary, bonus) / def.CyclesPerProduct;
                if (v < min - 1e-12) { min = v; best = def.Id; }
            }
            return best;
        }

        /// <summary>この工程が出荷品何個/秒ぶんの速さか (工程どうしを比べる物差し)。</summary>
        public static double ProductsPerSecond(LineState s, string stage, bool momentary = true, LineAdjacencyMode bonus = LineAdjacencyMode.Actual)
        {
            var def = s.Layout.Get(stage);
            return def == null ? 0 : Capacity(s, stage, momentary, bonus) / def.CyclesPerProduct;
        }

        /// <summary>チェーン全体の最大の速さ (出荷品/秒) = 一番遅い工程の速さ。</summary>
        public static double LineProductsPerSecond(LineState s, bool momentary = true, LineAdjacencyMode bonus = LineAdjacencyMode.Actual)
        {
            double min = double.MaxValue;
            foreach (var def in s.Layout.Stages) min = Math.Min(min, ProductsPerSecond(s, def.Id, momentary, bonus));
            return min == double.MaxValue ? 0 : min;
        }

        /// <summary>出荷品1個の売値 (ツリーの値上げ込み)。</summary>
        public static double SalePrice(LineState s) => s.Layout.ProductPrice * LineTree.SaleMultiplier(s) * LineItems.SaleMultiplier(s)
                                                    * LineProtocols.SaleMultiplier(s) * LineSpecial.SaleMultiplier(s); // 日食・商船団など

        /// <summary>dt 秒進める。出荷で得たクレジットを返す。</summary>
        public static double Tick(LineState s, double dt)
        {
            if (s == null || dt <= 0) return 0;
            s.EnsureShape();
            double cap = LineTree.BufferCap(s);
            var stages = s.Layout.Stages;
            int n = stages.Count;
            var want = new double[n];
            var full = new double[n];   // 置き場の空きで削られる前の量 (止まっていた割合の分母)
            var demand = new Dictionary<string, double>();

            for (int i = 0; i < n; i++)
            {
                var def = stages[i];
                double w = Capacity(s, def.Id) * dt;
                full[i] = w;
                // 置き場の空きの分だけ回る (1回で何個もできる工程は、空きをその数で割った回数まで)
                if (!def.IsFinal)
                    w = Math.Min(w, Math.Max(0, cap - s.Stock(def.Output)) / def.OutputCount);
                want[i] = w;
                foreach (var (item, count) in def.Inputs)
                    demand[item] = (demand.TryGetValue(item, out var d) ? d : 0) + count * w;
            }

            var ratio = new Dictionary<string, double>();
            foreach (var kv in demand)
                ratio[kv.Key] = kv.Value > 1e-12 ? Math.Min(1.0, s.Stock(kv.Key) / kv.Value) : 1.0;

            var cycles = new double[n];
            for (int i = 0; i < n; i++)
            {
                var def = stages[i];
                double r = 1.0;
                foreach (var (item, _) in def.Inputs) r = Math.Min(r, ratio[item]);
                cycles[i] = want[i] * r;
            }
            // 材料を引いてから作った物を足す (同じ tick の中で、作った物をすぐ次の工程が使わない)
            for (int i = 0; i < n; i++)
                foreach (var (item, count) in stages[i].Inputs)
                    s.Buffer[item] = Math.Max(0, s.Stock(item) - count * cycles[i]);
            double earned = 0;
            double price = SalePrice(s);
            for (int i = 0; i < n; i++)
            {
                var def = stages[i];
                if (!def.IsFinal) s.Buffer[def.Output] = s.Stock(def.Output) + cycles[i] * def.OutputCount;
                else
                {
                    double made = cycles[i] * def.OutputCount; // 組立が作った出荷品の数 (そのまま売れる)
                    s.Shipped += made;
                    earned += made * price;
                }
            }
            bool wasDone = s.ShipComplete;
            s.Credits += earned;
            s.Earned += earned;
            if (!wasDone && s.ShipComplete) s.CompleteOxygen = s.OxygenLeft; // 完成した時点の酸素を覚える (Issue #185)
            if (!wasDone && s.ShipComplete) LineSpecial.OnShipComplete(s); // 闇市の逆手「利払いの見返り」
            // 利子 (開拓ツリー): 遊んだ InterestSeconds 秒ごとに、持っている Cr の何% かが増える (出荷ではないので船の完成度には入れない)
            double rate = LineFrontier.InterestRate(s);
            if (rate > 0)
            {
                int k = (int)Math.Floor((s.PlaySeconds + dt) / LineFrontier.InterestSeconds) - (int)Math.Floor(s.PlaySeconds / LineFrontier.InterestSeconds);
                if (k > 0) s.Credits += Math.Floor(s.Credits * rate * k);
            }
            s.PlaySeconds += dt;
            LineItems.Tick(s, dt); // しばらく効く品の残り時間 (Issue #81)
            LineFacilityBoost.Tick(s, dt); // 施設ブーストの残り時間
            LineAbilities.OnTick(s, dt); // キャラクターの能力: 1 分ごとの配当・巻き戻しの記録 (Issue #350)

            // 表示用の様子 (フレームごとの tick では平滑化してチラつきを抑える)
            double a = dt <= 1.0 ? Math.Min(1.0, dt * 2.0) : 1.0;
            double ae = Math.Min(1.0, dt / EtaSmoothingSeconds); // 「完成まで」用はもっとゆっくり (Issue #166)
            for (int i = 0; i < n; i++)
            {
                var st = s.Status[stages[i].Id];
                double flow = cycles[i] / dt;
                double blocked = full[i] > 1e-12 ? 1.0 - want[i] / full[i] : 0;
                double starved = full[i] > 1e-12 ? (want[i] - cycles[i]) / full[i] : 0;
                st.Flow += (flow - st.Flow) * a;
                st.Blocked += (Clamp01(blocked) - st.Blocked) * a;
                st.Starved += (Clamp01(starved) - st.Starved) * a;
                // 動き出すまでは 0 から追いかけず、最初に回った速さから始める
                st.EtaFlow = st.EtaFlow <= 1e-12 ? flow : st.EtaFlow + (flow - st.EtaFlow) * ae;
            }
            return earned;
        }

        /// <summary>「完成まで」の見込みに使う速さをならす時間 (秒。Issue #166)。障害・災害 (数十秒) で見込みが跳ねないくらい。</summary>
        public const double EtaSmoothingSeconds = 20.0;

        private static double Clamp01(double v) => v < 0 ? 0 : (v > 1 ? 1 : v);
    }
}

using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>工程チェーン画面での工程1つの見え方 (Issue #52 の状態札)。</summary>
    public enum LineFlowState
    {
        /// <summary>稼働中 (ティール)。</summary>
        Running,
        /// <summary>律速 (オレンジ)。いちばん遅く、直す場所。</summary>
        Bottleneck,
        /// <summary>つながっていない (Issue #288。仮)。設備はあるのに前後の工程に接していない。律速の札より先に出す。</summary>
        Disconnected,
        /// <summary>出口待ち (灰。Issue #165 までは赤い「▼ 減速中」)。後ろの置き場が満杯で止まりがち (律速より前で山積みになっている)。</summary>
        Slowed,
        /// <summary>材料待ち (灰)。前から材料が来ないので、能力を出し切れていない (律速より後ろ)。</summary>
        Waiting,
    }

    /// <summary>マージの前と後の見比べ (マージ確認パネル用)。</summary>
    public sealed class LineMergePreview
    {
        public string Stage;
        public int FromTier, ToTier;
        /// <summary>Lv5 から先の強化 (素材を消して1段上げる。LineShop.TryUpgrade)。false ならふつうのマージ (同じ Lv の2台)。</summary>
        public bool Upgrade;
        /// <summary>強化で消える設備の値 (LineUnit。Lv の低い順)。マージでは空。</summary>
        public List<int> Materials = new List<int>();
        /// <summary>その工程の能力 (1分あたりの個数) の前と後。</summary>
        public double StageBefore, StageAfter;
        /// <summary>ライン全体の速さ (出荷品/分) の前と後。</summary>
        public double LineBefore, LineAfter;
        /// <summary>改善率 (ライン全体が何倍になるか − 1)。</summary>
        public double Gain => LineBefore > 1e-9 ? LineAfter / LineBefore - 1 : 0;
        /// <summary>マージした後に、いちばん遅くなる工程。</summary>
        public string NextBottleneck;
        public double NextBottleneckPerMin;
        /// <summary>マージした後の、完成までの見込み (秒)。出荷が止まると見込めない (−1)。</summary>
        public double EtaAfterSeconds;
    }

    /// <summary>
    /// 工程チェーン画面 (Issue #52) に出す数字の決め方。画面 (Unity) は並べるだけにし、式はここに置いてテストする。
    /// </summary>
    public static class LineScreen
    {
        /// <summary>律速を直したときの伸び (改善率) がこれより小さければ「詰まりなし」と見せる。</summary>
        public const double JamThreshold = 0.10;

        /// <summary>
        /// 工程の設備の種類 (アイコンと名前。旧核と共用の FacilityKind で引く既存の表示向け)。
        /// 種類は工場の表にデータで持つ (<see cref="LineStageDef.Kind"/>)。変更前は材料の構成から推定していた (Issue #278)。
        /// 出荷ポートは盤面外の常設になり、設備ではなくなった。
        /// </summary>
        public static FacilityKind Machine(LineStageDef def) => LineKinds.ToFacilityKind(def.Kind);

        public static string MachineName(FacilityKind k) => k switch
        {
            FacilityKind.Miner => "採掘機",
            FacilityKind.Smelter => "精錬炉",
            FacilityKind.Processor => "加工機",
            FacilityKind.Assembler => "組立機",
            FacilityKind.Port => "出荷ポート", // 旧核のみ (新核の出荷は盤面外の常設)
            _ => "設備",
        };

        /// <summary>
        /// ショップのカードに出す設備の名前 (Issue #164)。同じ種類の設備を使う工程が2つ以上ある工場では
        /// (鉄板とパイプの加工機、2つの採掘場の採掘機など)、何を作る設備かを添えて見分けられるようにする
        /// (例「加工機（鉄板）」)。1つしかなければ設備の名前だけ。
        /// </summary>
        public static string UnitCardName(LineLayout l, string stageId)
        {
            var def = l?.Get(stageId);
            if (def == null) return stageId ?? "";
            var kind = Machine(def);
            string name = MachineName(kind);
            int same = 0;
            foreach (var d in l.Stages) if (Machine(d) == kind) same++;
            if (same < 2) return name;
            string what = def.Output != null ? l.ItemName(def.Output) : def.Name;
            return $"{name}（{what}）";
        }

        /// <summary>この工程の詰まり具合を、律速の改善率と合わせて見せるか (改善率が小さければ「詰まりなし」)。</summary>
        public static bool HasJam(LineReport r)
        {
            foreach (var sr in r.Stages)
                if (sr.IsBottleneck) return sr.GainIfFixed - 1 >= JamThreshold;
            return false;
        }

        /// <summary>工程の状態札。律速は改善率が小さいとき (詰まりなし) は稼働中と見せる。</summary>
        public static LineFlowState FlowState(LineReport r, LineStageReport sr)
        {
            if (sr.Disconnected) return LineFlowState.Disconnected;
            bool jam = HasJam(r);
            if (sr.IsBottleneck && jam) return LineFlowState.Bottleneck;
            if (sr.Blocked > 0.5) return LineFlowState.Slowed;
            if (sr.Starved > 0.5) return LineFlowState.Waiting;
            return LineFlowState.Running;
        }

        /// <summary>
        /// ライン効率 (0..1)。工程どうしの釣り合い: いちばん遅い工程の速さ ÷ 全工程の速さの平均 (出荷品に換算)。
        /// 全工程が同じ速さなら 100%。1か所だけ遅いほど下がる。
        /// </summary>
        public static double Efficiency(LineReport r)
        {
            if (r.Stages.Count == 0) return 0;
            double sum = 0, min = double.MaxValue;
            foreach (var sr in r.Stages)
            {
                sum += sr.ProductsPerMin;
                min = Math.Min(min, sr.ProductsPerMin);
            }
            double avg = sum / r.Stages.Count;
            return avg > 1e-9 ? Math.Min(1, min / avg) : 0;
        }

        /// <summary>選んだ2台 (同じ工程・同じ段位) をマージしたらどうなるか。マージできなければ null。状態は変えない。</summary>
        public static LineMergePreview PreviewMerge(LineState s, string stage, int tier)
        {
            if (!LineShop.CanMerge(s, stage, tier)) return null;
            return MergePreviewOn(s, stage, tier, tier + 1, a => LineShop.TryMerge(a, stage, tier));
        }

        /// <summary>
        /// 盤の上で選んだ指定の2台 (Issue #290) をマージしたらどうなるか。マージできなければ null。状態は変えない。
        /// 結果の段位 (ToTier) は案C (<see cref="LineShop.MergeResultTier"/>。大当たりの上振れは含めない見込み)。
        /// </summary>
        public static LineMergePreview PreviewMergePieces(LineState s, int pieceA, int pieceB)
        {
            if (!LineBoardOps.TryResolveMergePair(s, pieceA, pieceB, out string stage, out var hi, out var lo)) return null;
            int to = LineShop.MergeResultTier(hi.Equipment.Tier, lo.Equipment.Tier);
            return MergePreviewOn(s, stage, hi.Equipment.Tier, to, a => LineShop.TryMergePieces(a, pieceA, pieceB));
        }

        private static LineMergePreview MergePreviewOn(LineState s, string stage, int tier, int toTier, Func<LineState, int> merge)
        {
            var def = s.Layout.Get(stage);
            var after = s.Clone();
            merge(after);
            var nb = LineAnalysis.Bottleneck(after);
            var p = new LineMergePreview
            {
                Stage = stage, FromTier = tier, ToTier = toTier,
                StageBefore = LineSim.Capacity(s, stage) * 60 * def.OutputCount,
                StageAfter = LineSim.Capacity(after, stage) * 60 * def.OutputCount,
                LineBefore = LineSim.LineProductsPerSecond(s) * 60,
                LineAfter = LineSim.LineProductsPerSecond(after) * 60,
                NextBottleneck = nb,
                NextBottleneckPerMin = LineSim.ProductsPerSecond(after, nb) * 60,
            };
            p.EtaAfterSeconds = EtaAfter(s, after, p);
            return p;
        }

        /// <summary>選んだ Lv5 以上の1台を強化したらどうなるか (素材は同じ工程の Lv の低い設備から)。強化できなければ null。状態は変えない。</summary>
        public static LineMergePreview PreviewUpgrade(LineState s, string stage, int tier)
        {
            if (!LineShop.CanUpgrade(s, stage, tier)) return null;
            var def = s.Layout.Get(stage);
            var mats = LineShop.UpgradeMaterials(s, stage, tier);
            var after = s.Clone();
            if (LineShop.TryUpgrade(after, stage, tier) <= 0) return null;
            var nb = LineAnalysis.Bottleneck(after);
            var p = new LineMergePreview
            {
                Stage = stage, FromTier = tier, ToTier = tier + 1, Upgrade = true, Materials = mats,
                StageBefore = LineSim.Capacity(s, stage) * 60 * def.OutputCount,
                StageAfter = LineSim.Capacity(after, stage) * 60 * def.OutputCount,
                LineBefore = LineSim.LineProductsPerSecond(s) * 60,
                LineAfter = LineSim.LineProductsPerSecond(after) * 60,
                NextBottleneck = nb,
                NextBottleneckPerMin = LineSim.ProductsPerSecond(after, nb) * 60,
            };
            p.EtaAfterSeconds = EtaAfter(s, after, p);
            return p;
        }

        /// <summary>
        /// マージ・強化したあとの完成までの見込み (秒)。いま出している見込み (実際の出荷をならした速さ) に、
        /// ライン全体の速さの伸び (後 ÷ 前) を掛けて出す (Issue #166)。理屈の最大の速さで割ると、
        /// 実際の出荷 (材料待ち・障害・災害で理屈より遅い) より速く見えて、「約12分 → 約5分」のように大げさになっていた。
        /// まだ出荷が始まっていなければ、理屈の速さで出す。
        /// </summary>
        public static double EtaAfter(LineState s, LineState after, LineMergePreview p)
        {
            double now = LineAnalysis.EtaCrPerSecond(s);
            double crPerSec = now > 1e-6 && p.LineBefore > 1e-9
                ? now * (p.LineAfter / p.LineBefore) * (LineSim.SalePrice(after) / Math.Max(1e-9, LineSim.SalePrice(s)))
                : p.LineAfter / 60 * LineSim.SalePrice(after);
            return LineAnalysis.EtaSeconds(s, crPerSec);
        }

        /// <summary>強化の素材の短い説明 (例: "Lv1 ×1" / "Lv1 ×2・Lv2 ×1")。</summary>
        public static string MaterialsText(IEnumerable<int> materials)
        {
            var counts = new SortedDictionary<int, int>();
            foreach (int u in materials) { int t = LineUnit.Tier(u); counts[t] = (counts.TryGetValue(t, out var c) ? c : 0) + 1; }
            var parts = new List<string>();
            foreach (var kv in counts) parts.Add($"Lv{kv.Key} ×{kv.Value}");
            return string.Join("・", parts);
        }

        /// <summary>この工程に段位1を1台足したときの、ライン全体の速さ (出荷品/分)。値段・空きは見ない。</summary>
        public static double LineAfterBuy(LineState s, string stage)
        {
            var after = s.Clone();
            if (after.Units.TryGetValue(stage ?? "", out var u)) u.Add(1);
            return LineSim.LineProductsPerSecond(after) * 60;
        }

        /// <summary>この工程でマージできる2台の段位 (いちばん低い組)。無ければ 0。</summary>
        public static int SuggestMergeTier(LineState s, string stage) => LineShop.LowestMergeableTier(s, stage);

        /// <summary>見込み時間の文字 (「約 2時間14分」「約 9分」)。見込めなければ「出荷が止まっている」。</summary>
        public static string EtaText(double seconds)
        {
            if (seconds < 0) return "出荷が止まっている";
            if (seconds <= 0) return "完成";
            int min = (int)Math.Ceiling(seconds / 60);
            return min >= 60 ? $"約 {min / 60}時間{min % 60}分" : $"約 {min}分";
        }

        /// <summary>まとめて出る工程か (1回で何個も出て、1回に 20 秒以上かかる。例: 充電は60秒で4個)。画面で進み具合のゲージを出す。</summary>
        public static bool IsBatchStage(LineStageDef def)
            => def != null && def.OutputCount > 1 && def.BaseRate > 0 && 1.0 / def.BaseRate >= 20.0;

        /// <summary>設備1台 (unit は段位、またはレア度つきの値。LineUnit) が1回 (まとめて OutputCount 個) にかかる秒数 (ツリーの増速込み)。</summary>
        public static double CycleSeconds(LineState s, string stage, int unit)
        {
            var def = s.Layout.Get(stage);
            if (def == null || def.BaseRate <= 0 || !LineAdjacency.UnitRuns(s, stage, unit)) return double.PositiveInfinity; // つながっていない設備は回らない (Issue #281)
            double r = def.BaseRate * LineUnit.SpeedMultiplier(unit, LineTree.MergeMultiplier(s)) * LineAdjacency.BonusMultiplierOf(s, stage, unit) * LineTree.StageSpeedMultiplier(s, stage)
                       * LineItems.SpeedMultiplier(s) * LineEvents.WeatherMultiplier(s, stage) * LineEvents.FaultMultiplier(s, stage);
            return r > 0 ? 1.0 / r : double.PositiveInfinity;
        }

        /// <summary>工程がいま能力の何割で回っているか 0..1 (材料待ち・置き場が満杯の分だけ下がる)。</summary>
        public static double Utilization(LineState s, string stage)
        {
            double cap = LineSim.Capacity(s, stage);
            if (cap <= 1e-12 || !s.Status.TryGetValue(stage, out var st)) return 0;
            return Math.Max(0, Math.Min(1, st.Flow / cap));
        }

        /// <summary>設備1台 (unit は段位、またはレア度つきの値。LineUnit) が1分に作る数。持っている設備でつながっていなければ 0 (LineAdjacency.UnitRuns)。</summary>
        public static double UnitPerMin(LineState s, string stage, int unit)
        {
            var def = s.Layout.Get(stage);
            if (def == null || !LineAdjacency.UnitRuns(s, stage, unit)) return 0; // LineSim.Capacity と同じ判定 (Issue #281)
            return def.BaseRate * LineUnit.SpeedMultiplier(unit, LineTree.MergeMultiplier(s)) * LineAdjacency.BonusMultiplierOf(s, stage, unit) // 隣接ボーナス (Issue #282)
                   * LineTree.StageSpeedMultiplier(s, stage) * LineItems.SpeedMultiplier(s)
                   * LineEvents.WeatherMultiplier(s, stage) * LineEvents.FaultMultiplier(s, stage)
                   * LineProtocols.SpeedMultiplier(s) * LineProtocols.StageMultiplier(s, stage) * LineProtocols.MomentaryMultiplier(s) // 着陸プロトコル (Issue #132)
                   * LineRank.FullLineMultiplier(s) * LineSim.BottleneckFactor(s, stage) * 60 * def.OutputCount; // フルライン (Issue #129)
        }

        /// <summary>
        /// 資源パネルの1行: 置き場の物・在庫・増減 (1秒あたり、平滑化した実際の流れから。作る − 使う)。
        /// 工場の表の置き場の順 (原料 → 部品 → 出荷品)。
        /// </summary>
        public static List<(string item, double stock, double perSec)> ItemRates(LineState s)
        {
            s.EnsureShape();
            var rate = new Dictionary<string, double>();
            foreach (var def in s.Layout.Stages)
            {
                double flow = s.Status[def.Id].Flow;
                if (def.Output != null) rate[def.Output] = (rate.TryGetValue(def.Output, out var a) ? a : 0) + flow * def.OutputCount;
                foreach (var (item, count) in def.Inputs) rate[item] = (rate.TryGetValue(item, out var b) ? b : 0) - flow * count;
            }
            var list = new List<(string, double, double)>();
            foreach (var item in s.Layout.BufferItems)
                list.Add((item, s.Stock(item), rate.TryGetValue(item, out var r) ? r : 0));
            return list;
        }

        /// <summary>律速の前の置き場でいちばん多い山 (物と個数)。律速が掘る工程なら null。</summary>
        public static (string item, double count)? PileBefore(LineReport r)
        {
            foreach (var sr in r.Stages)
            {
                if (!sr.IsBottleneck || sr.InputPiles.Count == 0) continue;
                var best = sr.InputPiles[0];
                foreach (var p in sr.InputPiles) if (p.count > best.count) best = p;
                return best;
            }
            return null;
        }

        /// <summary>設備のレベル色の段 (1..5。5 は Lv5 以上の虹)。</summary>
        public static int LevelColorStep(int tier) => Math.Max(1, Math.Min(5, LineUnit.Tier(tier)));
    }
}

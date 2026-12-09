using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 工場グリッドのシミュレーション。
    /// 出荷ポートに「繋がっている」ライン (設備・ベルトの隣接連結) だけが流れる。
    /// 入力の取り合いは需要比例配分: 同じ資源を欲しがる設備同士で供給を分け合う
    /// (先に処理された設備が全部持っていく事故を防ぐ)。
    /// </summary>
    public static class FactorySim
    {
        /// <summary>
        /// 設備の価格。価格の上昇は「同じ設備・同じレシピ」の所有数で数える
        /// (カテゴリ全体で数えると多品種の工場が買えなくなるため)。
        /// </summary>
        public static double FacilityCost(FacilityKind kind, ResourceId? recipe, int ownedSameKindAndRecipe)
        {
            if (kind == FacilityKind.Belt) return 15; // ベルトは固定価格 (延長ケーブル扱い)
            double baseCost = kind switch
            {
                FacilityKind.Miner => 60,
                FacilityKind.Smelter => 180,
                FacilityKind.Processor => 550,
                FacilityKind.Assembler => 8000,
                FacilityKind.Port => 300,
                _ => 100
            };
            return Math.Floor(baseCost * Math.Pow(1.9, ownedSameKindAndRecipe));
        }

        /// <summary>その設備・レシピを今何基持っているか (価格計算用)。</summary>
        public static int CountOwned(GameState s, FacilityKind kind, ResourceId? recipe)
        {
            int n = 0;
            foreach (var kv in s.Facilities)
                if (kv.Value.Kind == kind && kv.Value.Recipe == recipe) n++;
            return n;
        }

        /// <summary>組立機の解放に必要な部品の累計生産数。</summary>
        public const double AssemblerUnlockParts = 500;

        public static bool CanPlace(GameState s, FacilityKind kind)
        {
            if (kind == FacilityKind.Assembler && s.TotalPartsProduced < AssemblerUnlockParts) return false;
            return true;
        }

        /// <summary>設備のレベル強化費: 基準価格 x 2^Lv。生産は Lv に比例して +100%/Lv。</summary>
        public static double FacilityLevelUpCost(PlacedFacility f, GameState s = null)
            => Math.Floor(FacilityCost(f.Kind, f.Recipe, 0) * Math.Pow(2.0, f.Level));

        public static bool TryLevelUp(GameState s, int cell)
        {
            if (!s.Facilities.TryGetValue(cell, out var f)) return false;
            double cost = FacilityLevelUpCost(f);
            if (s.Credits < cost) return false;
            s.Credits -= cost;
            f.Level++;
            return true;
        }

        /// <summary>グリッド拡張の上限。スマホのワンスクリーンで操作できるのは 10x10 まで。</summary>
        public const int GridSizeLimit = 10;

        public static double GridExpandCost(int currentSize)
        {
            int step = currentSize - 5;
            return Math.Floor(20000 * Math.Pow(3.0, step));
        }

        /// <summary>ポートに接続しているセル集合を返す (BFS)。</summary>
        public static HashSet<int> ConnectedCells(GameState s)
        {
            var connected = new HashSet<int>();
            var queue = new Queue<int>();
            foreach (var kv in s.Facilities)
            {
                if (kv.Value.Kind == FacilityKind.Port)
                {
                    connected.Add(kv.Key);
                    queue.Enqueue(kv.Key);
                }
            }
            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };
            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                var (cx, cy) = GameState.CellXY(cur);
                for (int i = 0; i < 4; i++)
                {
                    int nx = cx + dx[i], ny = cy + dy[i];
                    if (!s.InBounds(nx, ny)) continue;
                    int ni = s.CellIndex(nx, ny);
                    if (connected.Contains(ni)) continue;
                    if (!s.Facilities.ContainsKey(ni)) continue; // 設備かベルトがあるセルだけ通れる
                    connected.Add(ni);
                    queue.Enqueue(ni);
                }
            }
            return connected;
        }

        /// <summary>
        /// 隣接ボーナス (配置パズル)。戻り値は倍率の加算分 (0.25 = +25%)。
        /// - 自分の入力を作る設備 (上流) と辺で接するごとに +25%、上限 +50%
        /// - 自分の出力を消費する設備 (下流) と接しても同じく数える (ラインを固める意味)
        /// - 組立機が出荷ポートと接すると追加で +25%
        /// ただし数えるのは「ポートに繋がっていて、実際に稼働している (前tickの稼働率 > 0)」
        /// 隣だけ。止まった設備を隣に置くだけでボーナスを稼ぐ「お飾りの隣人」を防ぐ。
        /// </summary>
        public static double AdjacencyBonus(GameState s, int cell, HashSet<int> connected = null)
        {
            if (!s.Facilities.TryGetValue(cell, out var self) || self.Recipe == null) return 0;
            connected ??= ConnectedCells(s);
            var selfDef = ResourceCatalog.All[self.Recipe.Value];
            var (x, y) = GameState.CellXY(cell);
            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };
            int edges = 0;
            bool portAdjacent = false;
            for (int i = 0; i < 4; i++)
            {
                int nx = x + dx[i], ny = y + dy[i];
                if (!s.InBounds(nx, ny)) continue;
                int ncell = s.CellIndex(nx, ny);
                if (!s.Facilities.TryGetValue(ncell, out var other)) continue;
                if (other.Kind == FacilityKind.Port)
                {
                    if (self.Kind == FacilityKind.Assembler) portAdjacent = true;
                    continue;
                }
                if (other.Recipe == null) continue;
                if (!connected.Contains(ncell)) continue;   // 繋がっていない隣は数えない
                if (other.Utilization <= 0) continue;        // 止まっている隣は数えない
                var otherDef = ResourceCatalog.All[other.Recipe.Value];
                bool upstream = selfDef.Recipe.ContainsKey(otherDef.Id);   // 隣が自分の材料を作る
                bool downstream = otherDef.Recipe.ContainsKey(selfDef.Id); // 隣が自分の出力を消費する
                if (upstream || downstream) edges++;
            }
            double bonus = Math.Min(0.50, edges * 0.25);
            if (portAdjacent) bonus += 0.25;
            return bonus;
        }

        /// <summary>ボトルネック追跡の結果。どちらか一方が入る。</summary>
        public sealed class BottleneckTrace
        {
            /// <summary>原因が原料の不足なら、その原料 (鉱脈を光らせる)。</summary>
            public ResourceId? RawResource;
            /// <summary>原因が特定の設備 (能力不足・未接続など) なら、そのセル。</summary>
            public int FacilityCell = -1;
        }

        /// <summary>
        /// 材料不足の原因を上流へ辿る: 足りない材料 → それを作る設備 → その設備の不足…と繰り返し、
        /// 原料に着けばその原料を、途中で「材料はあるのに能力が足りない/止まっている設備」に
        /// 着けばその設備を返す。UI の誘導 (どこを掘る/どこを手伝う) に使う。
        /// </summary>
        public static BottleneckTrace TraceBottleneck(GameState s, int startCell)
        {
            var result = new BottleneckTrace { FacilityCell = startCell };
            int cell = startCell;
            for (int depth = 0; depth < 12; depth++)
            {
                if (!s.Facilities.TryGetValue(cell, out var f)) break;
                if (f.Stall != StallReason.InputShortage || !f.MissingInput.HasValue)
                {
                    result.FacilityCell = cell;
                    return result;
                }
                var missing = f.MissingInput.Value;
                if (ResourceCatalog.All[missing].Tier == ResourceTier.Raw)
                {
                    result.RawResource = missing;
                    result.FacilityCell = -1;
                    return result;
                }
                int producer = -1;
                foreach (var kv in s.Facilities)
                    if (kv.Value.Recipe == missing && (producer < 0 || kv.Key < producer)) producer = kv.Key;
                if (producer < 0) { result.FacilityCell = cell; return result; } // 作る設備自体がない
                if (s.Facilities[producer].Stall == StallReason.InputShortage) { cell = producer; continue; }
                result.FacilityCell = producer; // 稼働中なのに足りない = 能力不足。その設備が原因
                return result;
            }
            result.FacilityCell = cell;
            return result;
        }

        /// <summary>全体ブースト倍率 (恒久アップグレード等)。</summary>
        public static double GlobalBoost(GameState s)
        {
            double boost = 1.0;
            if (s.FrontierUpgrades.TryGetValue("overclock", out var lv)) boost += 0.06 * lv;
            if (s.StarUpgrades.TryGetValue(TapSystem.StarProductionKey, out var slv)) boost += TapSystem.StarProductionPerLevel * slv;
            return boost;
        }

        /// <summary>
        /// 1基あたりの素のサイクル数 (回/秒): レシピの基本レート x Lv x 全体ブースト x 惑星補正 x 製品ライン高速化。
        /// 隣接ボーナス・手伝い・オフライン効率・材料不足は含まない。設備の種類はレシピで決まる (ResourceDef.MadeBy)。
        /// Tick の希望サイクル数はこれに (1 + 隣接ボーナス) x 効率 x dt を掛けたもの。
        /// </summary>
        public static double BaseCycleRate(GameState s, ResourceId recipe, int level)
            => BaseCycleRate(s, ResourceCatalog.All[recipe], level, GlobalBoost(s));

        private static double BaseCycleRate(GameState s, ResourceDef def, int level, double boost)
            => def.BaseRate * level * boost
               * PlanetSetup.PlanetModifier(s.PlanetIndex, def.Id)
               * (def.Tier == ResourceTier.Product ? FrontierTree.ProductRateMultiplier(s) : 1.0);

        /// <summary>
        /// 1基あたりの生産レート (個/秒、フル稼働・オンライン・手伝いなし)。
        /// adjacencyBonus を省くと隣接なしの素のレート。UI のツールチップはここを表示する (式を UI 側に複写しない)。
        /// </summary>
        public static double OutputRate(GameState s, ResourceId recipe, int level, double adjacencyBonus = 0, double cellMultiplier = 1.0)
            => ResourceCatalog.All[recipe].OutputCount * BaseCycleRate(s, recipe, level) * (1.0 + adjacencyBonus) * cellMultiplier;

        /// <summary>
        /// マスごとの倍率: 装飾品 (1 + 効果量) x プレイ時間ブースト (対象マスなら x2)。隣接ボーナスとは別枠の乗算。
        /// </summary>
        public static double CellMultiplier(GameState s, int cell) => Ornaments.Multiplier(s, cell) * PlayBoost.Multiplier(s, cell);

        /// <summary>
        /// 置いてある設備1基の生産レート (個/秒、フル稼働・オンライン・手伝いなし)。
        /// 隣接ボーナス・装飾品・プレイ時間ブーストを含む (Tick の希望サイクル数と同じ式)。生産設備でなければ 0。
        /// </summary>
        public static double CellOutputRate(GameState s, int cell)
        {
            if (!s.Facilities.TryGetValue(cell, out var f) || !f.Recipe.HasValue) return 0;
            return OutputRate(s, f.Recipe.Value, f.Level, AdjacencyBonus(s, cell), CellMultiplier(s, cell));
        }

        /// <summary>全設備を一括整備する (組立機の解放後に使える後半の手間対策)。戻り値は整備した基数。</summary>
        public static int MaintainAll(GameState s)
        {
            double cap = FrontierTree.MaintenanceCap(s);
            int n = 0;
            foreach (var kv in s.Facilities)
            {
                var f = kv.Value;
                if (f.Recipe == null) continue;
                if (f.MaintainedSecondsLeft < cap) { f.MaintainedSecondsLeft = cap; n++; }
            }
            return n;
        }

        /// <summary>「手伝い」ブーストの持続秒数。</summary>
        public const double HelpDurationSeconds = 10.0;

        /// <summary>
        /// 設備をタップして「手伝う」: その設備が10秒間 x2 で動く。
        /// 重ねがけはしない (発動中は再発動できない)。戻り値は発動したかどうか。
        /// </summary>
        public static bool HelpFacility(GameState s, int cell)
        {
            if (!s.Facilities.TryGetValue(cell, out var f)) return false;
            if (f.Recipe == null || f.HelpSecondsLeft > 0) return false;
            f.HelpSecondsLeft = HelpDurationSeconds;
            return true;
        }

        /// <summary>手伝い中の生産倍率。</summary>
        public static double HelpMultiplier(GameState s, PlacedFacility f)
        {
            if (f.HelpSecondsLeft <= 0) return 1.0;
            return 2.0;
        }

        /// <summary>
        /// 設備を「整備」する: 1タップで上限まで満タンになる。
        /// 整備済みの間、その設備はオフラインでも高効率で動く (整備時間はオフライン中だけ減る)。
        /// </summary>
        public static bool MaintainFacility(GameState s, int cell)
        {
            if (!s.Facilities.TryGetValue(cell, out var f)) return false;
            if (f.Recipe == null) return false;
            double cap = FrontierTree.MaintenanceCap(s);
            if (f.MaintainedSecondsLeft >= cap) return false;
            f.MaintainedSecondsLeft = cap;
            return true;
        }

        /// <summary>
        /// dt 秒ぶん生産を進める。戻り値はこの tick で出荷された製品のクレジット収入。
        /// あわせて各設備の稼働率 (Utilization / Stall / MissingInput) と資源レートを更新する。
        /// offlineMode のときは設備ごとにオフライン効率 (整備済みは高効率) が掛かる。
        /// producedSink / maintenanceBonusSink は不在中レポート用の集計 (任意)。
        /// dropRng を渡すと、この tick の自動出荷ぶんの装飾品を抽選し、当たりを s.PendingShipDrops に積む
        /// (省くと抽選しない。テスト・シミュレーションの比較・反実仮想は省いて決定的に回す)。
        /// </summary>
        public static double Tick(GameState s, double dt, bool offlineMode = false,
            Dictionary<ResourceId, double> producedSink = null, Random dropRng = null)
        {
            if (dt <= 0) return 0;
            var connected = ConnectedCells(s);
            double boost = GlobalBoost(s);
            var delta = new Dictionary<ResourceId, double>(); // この tick の在庫増減 (レート表示用)

            // 稼働診断のリセット: まず全設備を「止まっている」側に倒し、動けた設備だけ回復させる
            foreach (var kv in s.Facilities)
            {
                var f = kv.Value;
                if (f.HelpSecondsLeft > 0) f.HelpSecondsLeft = Math.Max(0, f.HelpSecondsLeft - dt);
                // 整備時間はオフライン中だけ減る (オンラインで遊んでいる間に溶けない)
                if (offlineMode && f.MaintainedSecondsLeft > 0) f.MaintainedSecondsLeft = Math.Max(0, f.MaintainedSecondsLeft - dt);
                if (f.Recipe == null) { f.Utilization = 1.0; f.Stall = StallReason.None; f.MissingInput = null; continue; }
                if (!connected.Contains(kv.Key)) { f.Utilization = 0; f.Stall = StallReason.NotConnected; f.MissingInput = null; continue; }
                if (f.Kind == FacilityKind.Miner &&
                    (!s.Veins.TryGetValue(kv.Key, out var vr) || vr != f.Recipe.Value))
                { f.Utilization = 0; f.Stall = StallReason.WrongVein; f.MissingInput = null; continue; }
                // ここに残った設備はこの tick で生産判定される (Utilization は2パス目で平滑化して更新)
                f.Stall = StallReason.InputShortage; f.MissingInput = null;
            }

            // 稼働可能な設備を集める (決定的な順序: Tier降順 -> セル番号昇順)
            var producers = new List<KeyValuePair<int, PlacedFacility>>();
            foreach (var kv in s.Facilities)
            {
                if (!connected.Contains(kv.Key)) continue;
                var f = kv.Value;
                if (f.Recipe == null) continue;
                if (f.Kind == FacilityKind.Miner)
                {
                    // 採掘機は鉱脈の上でのみ、鉱脈の種類だけを掘る
                    if (!s.Veins.TryGetValue(kv.Key, out var veinRes) || veinRes != f.Recipe.Value) continue;
                }
                producers.Add(kv);
            }
            producers.Sort((a, b) =>
            {
                int byTier = ResourceCatalog.All[b.Value.Recipe.Value].Tier
                    .CompareTo(ResourceCatalog.All[a.Value.Recipe.Value].Tier);
                return byTier != 0 ? byTier : a.Key.CompareTo(b.Key);
            });

            // 1パス目: 希望サイクル数と、資源ごとの総需要を出す
            var wants = new Dictionary<int, double>();
            var baseWants = new Dictionary<int, double>(); // 手伝い抜きの希望量 (表示用稼働率の分母)
            var demand = new Dictionary<ResourceId, double>();
            double offlineBase = FrontierTree.OfflineBaseEfficiency(s);
            double offlineMaintained = FrontierTree.MaintainedEfficiency(s);
            foreach (var kv in producers)
            {
                var f = kv.Value;
                var def = ResourceCatalog.All[f.Recipe.Value];
                double eff = !offlineMode ? 1.0
                    : (f.MaintainedSecondsLeft > 0 ? offlineMaintained : offlineBase);
                double baseWant = BaseCycleRate(s, def, f.Level, boost)
                    * (1.0 + AdjacencyBonus(s, kv.Key, connected))
                    * CellMultiplier(s, kv.Key) // 装飾品・プレイ時間ブースト (無ければ 1)
                    * eff * dt;
                baseWants[kv.Key] = baseWant;
                double want = baseWant * HelpMultiplier(s, f);
                wants[kv.Key] = want;
                foreach (var input in def.Recipe)
                {
                    demand.TryGetValue(input.Key, out var d);
                    demand[input.Key] = d + input.Value * want;
                }
            }
            // 資源ごとの配分率 (供給が足りなければ全員が等しく絞られる)
            var supplyRatio = new Dictionary<ResourceId, double>();
            foreach (var kv in demand)
            {
                double have = s.Get(kv.Key);
                supplyRatio[kv.Key] = kv.Value > 0 ? Math.Min(1.0, have / kv.Value) : 1.0;
            }

            // 2パス目: 配分率を適用して実際に生産する
            foreach (var kv in producers)
            {
                var f = kv.Value;
                var def = ResourceCatalog.All[f.Recipe.Value];
                double want = wants[kv.Key];
                double cycles = want;
                ResourceId? binding = null;
                double bindingRatio = 1.0;
                foreach (var input in def.Recipe)
                {
                    double r = supplyRatio[input.Key];
                    cycles = Math.Min(cycles, want * r);
                    if (r < bindingRatio) { bindingRatio = r; binding = input.Key; }
                }
                // 稼働率の記録 (フレーム単位の tick では平滑化してチラつきを抑える)。
                // 分母は「手伝い抜き」の希望量: 手伝った瞬間に表示が下がって見えるのを防ぐ
                double baseWant = baseWants[kv.Key];
                double instant = baseWant > 0 ? Math.Min(1.0, cycles / baseWant) : 1.0;
                f.Utilization = dt <= 1.0 ? f.Utilization * 0.7 + instant * 0.3 : instant;
                if (instant >= 0.999) { f.Stall = StallReason.None; f.MissingInput = null; }
                else { f.Stall = StallReason.InputShortage; f.MissingInput = binding; }
                if (cycles <= 0) continue;
                foreach (var input in def.Recipe)
                {
                    double used = input.Value * cycles;
                    s.Add(input.Key, -used);
                    delta[input.Key] = (delta.TryGetValue(input.Key, out var d0) ? d0 : 0) - used;
                }
                double produced = def.OutputCount * cycles;
                s.Add(def.Id, produced);
                delta[def.Id] = (delta.TryGetValue(def.Id, out var d1) ? d1 : 0) + produced;
                if (producedSink != null)
                    producedSink[def.Id] = (producedSink.TryGetValue(def.Id, out var p0) ? p0 : 0) + produced;
                if (def.Tier == ResourceTier.Part) s.TotalPartsProduced += produced;
            }

            var shipped = new Dictionary<ResourceId, double>();
            double earned = ShipProducts(s, dt, shipped);
            double shippedCount = 0;
            foreach (var kv in shipped)
            {
                delta[kv.Key] = (delta.TryGetValue(kv.Key, out var d2) ? d2 : 0) - kv.Value;
                shippedCount += kv.Value;
            }
            if (dropRng != null)
            {
                var found = OrnamentDrops.RollShipment(s, shippedCount, dropRng);
                if (found.HasValue) s.PendingShipDrops.Add(found.Value);
            }

            // 自動売却 (設定した資源の余剰を買取価格で売る)。
            // 残量は「この tick の需要量」を下回らない (ラインが細るのを防ぐ)
            var sold = new Dictionary<ResourceId, double>();
            Economy.AutoSell(s, sold, demand);
            foreach (var kv in sold)
                delta[kv.Key] = (delta.TryGetValue(kv.Key, out var d3) ? d3 : 0) - kv.Value;

            PlayBoost.Advance(s, dt); // ブーストの残り時間 (この tick の生産には効かせてから減らす)

            // レート (個/秒) の平滑化更新。増減のなかった資源は 0 へ減衰させる
            double alpha = dt <= 1.0 ? 0.1 : 1.0;
            foreach (var def in ResourceCatalog.All.Values)
            {
                if (delta.TryGetValue(def.Id, out var dv))
                {
                    double inst = dv / dt;
                    s.NetRates[def.Id] = s.NetRates.TryGetValue(def.Id, out var cur)
                        ? cur * (1 - alpha) + inst * alpha : inst;
                }
                else if (s.NetRates.TryGetValue(def.Id, out var cur2))
                {
                    double decayed = cur2 * (1 - alpha);
                    if (Math.Abs(decayed) < 0.001) s.NetRates.Remove(def.Id);
                    else s.NetRates[def.Id] = decayed;
                }
            }
            return earned;
        }

        /// <summary>製品を自動出荷してクレジット化する。船の部品 (惑星専用部品を含む) は開拓率にも加算。</summary>
        public static double ShipProducts(GameState s, double dt, Dictionary<ResourceId, double> shippedSink = null)
        {
            int ports = 0;
            foreach (var kv in s.Facilities) if (kv.Value.Kind == FacilityKind.Port) ports++;
            if (ports == 0) return 0;
            double budget = ports * 0.5 * dt;
            double earned = 0;
            // 出荷優先は動的: 必要数に届いていない船の部品を先にし、その中では
            // 進捗率の低い (遅れている) ものを先にする。惑星専用部品も内訳の1項目として同じ規則で並ぶ。
            // 届いた部品と、この惑星で必要ない部品は通常製品と同じ扱い
            var pending = new Dictionary<ResourceId, double>(); // 未完成の船の部品 -> 進捗率
            foreach (var part in ShipRequirementBreakdown(s))
                if (!part.Done) pending[part.Part] = part.Progress;
            double Progress(ResourceId id) => pending.TryGetValue(id, out var p) ? p : 1.0;
            int ShipGroup(ResourceDef d) => pending.ContainsKey(d.Id) ? 0 : 1;
            var ordered = new List<ResourceDef>(ResourceCatalog.All.Values);
            ordered.Sort((a, b) =>
            {
                int g = ShipGroup(a).CompareTo(ShipGroup(b));
                if (g != 0) return g;
                if (ShipGroup(a) == 0)
                {
                    int p = Progress(a.Id).CompareTo(Progress(b.Id));
                    if (p != 0) return p;
                }
                // 同順位はカタログ順 (Id) で決める (List.Sort は不安定なので決定的にする)。
                // 完成済みの船部品は通常製品と同格になる
                return a.Id.CompareTo(b.Id);
            });
            foreach (var def in ordered)
            {
                if (def.Tier != ResourceTier.Product) continue;
                double have = s.Get(def.Id);
                if (have <= 0) continue;
                double ship = Math.Min(have, budget);
                if (ship <= 0) continue;
                s.Add(def.Id, -ship);
                if (shippedSink != null)
                    shippedSink[def.Id] = (shippedSink.TryGetValue(def.Id, out var sh0) ? sh0 : 0) + ship;
                earned += ship * def.SellPrice;
                s.TotalShippedProducts += ship;
                s.ShippedProductsAllTime += ship; // 脱出しても戻らない通算 (実績・生涯統計用)
                s.AddShipped(def.Id, ship); // 船の部品なら開拓率の分子に足す (それ以外は何もしない)
                budget -= ship;
                if (budget <= 0) break;
            }
            s.Credits += earned;
            return earned;
        }

        /// <summary>
        /// 船の完成度 0..1 (UI表示名は「船の完成度」。内部名は開拓率のまま)。
        /// 内訳の全項目の合算 (各項目は自分の必要数で頭打ち) で、どれか1つだけ進んでもゲージが動く。
        /// 惑星0 では「ロケット部品と船体パネルの進捗の平均」と同じ値になる。脱出条件は全項目100%。
        /// </summary>
        public static double DevelopmentRate(GameState s)
        {
            if (CanEscape(s)) return 1.0;
            double done = 0, total = 0;
            foreach (var part in ShipRequirementBreakdown(s))
            {
                done += Math.Min(part.Shipped, part.Need);
                total += part.Need;
            }
            return total > 0 ? done / total : 1.0;
        }

        /// <summary>惑星0の船の必要数 (ロケット側・船体側それぞれ)。標準プレイヤーで最初の脱出が2〜3日になる値 (Tools/balance_sim.py の SHIP_NEED と一致させる)。</summary>
        public const double BaseShipRequirement = 16000.0;

        /// <summary>
        /// 必要数の計算式 (開拓ツリーの割引の前)。惑星ごとの伸びは x1.2。
        /// 惑星を始めた時点でこの値を GameState.PlanetShipBase に確定し、その惑星の間はずっと確定値を使う
        /// (PlanetSetup.LockShipRequirement。バランス調整で式を変えても、途中の惑星には効かせない)。
        /// </summary>
        public static double ShipRequirementFormula(int planetIndex) => BaseShipRequirement * Math.Pow(1.2, planetIndex);

        /// <summary>この惑星の必要数の基準 (確定値。未確定の状態だけ現行の式)。</summary>
        public static double PlanetShipBase(GameState s)
            => s.PlanetShipBase > 0 ? s.PlanetShipBase : ShipRequirementFormula(s.PlanetIndex);

        /// <summary>この惑星の専用部品の割合 (確定値。未確定の状態だけ現行の値)。</summary>
        public static double PlanetExclusiveShare(GameState s)
            => s.PlanetExclusiveShare > 0 ? s.PlanetExclusiveShare : ExclusivePartShare;

        /// <summary>
        /// 船の完成に必要な出荷数 (ロケット側・船体側それぞれの総数) = 惑星を始めた時点の確定値 × ツリー「船体設計の最適化」(-4%/回)。
        /// ツリーの割引はプレイヤーの購入なので、惑星の途中で買ってもすぐ効く (従来どおり)。
        /// 惑星専用部品はこの総数を「分ける」だけで、総数は増やさない (内訳は ShipRequirementBreakdown)。
        /// </summary>
        public static double ShipRequirement(GameState s)
            => PlanetShipBase(s) * FrontierTree.ShipRequirementMultiplier(s);

        /// <summary>惑星専用部品が受け持つ割合 (ロケット側・船体側それぞれの総数に対して)。残りは従来の部品。</summary>
        public const double ExclusivePartShare = 0.3;

        /// <summary>船の部品1種類ぶんの必要数と出荷数 (ShipRequirementBreakdown の1項目)。</summary>
        public readonly struct ShipPartRequirement
        {
            public readonly ResourceId Part;
            public readonly double Need;
            public readonly double Shipped;
            public ShipPartRequirement(ResourceId part, double need, double shipped) { Part = part; Need = need; Shipped = shipped; }
            /// <summary>進捗率 (1 を超えることもある)。</summary>
            public double Progress => Need > 0 ? Shipped / Need : 1.0;
            public bool Done => Shipped >= Need;
        }

        /// <summary>
        /// 船の必要数の内訳。並びはロケット側 (ロケット部品 → 耐熱ロケット部品)、船体側 (船体パネル → 耐寒船体パネル)。
        /// 惑星専用部品がある側は、その側の総数の 30% (整数に丸める) を専用部品、残りを従来の部品に分ける
        /// (総数は ShipRequirement のまま。専用部品を整数にすると、画面の数字の和が総数と合う)。
        /// この惑星で必要ない部品は項目に入らない。
        /// </summary>
        public static List<ShipPartRequirement> ShipRequirementBreakdown(GameState s)
        {
            double need = ShipRequirement(s);
            var list = new List<ShipPartRequirement>(4);
            AddSide(list, s, ResourceId.RocketPart, PlanetSetup.ExclusiveRocketPart(s.PlanetIndex), need);
            AddSide(list, s, ResourceId.HullPanel, PlanetSetup.ExclusiveHullPart(s.PlanetIndex), need);
            return list;
        }

        private static void AddSide(List<ShipPartRequirement> list, GameState s, ResourceId standard, ResourceId? exclusive, double sideNeed)
        {
            if (exclusive == null)
            {
                list.Add(new ShipPartRequirement(standard, sideNeed, s.ShippedOf(standard)));
                return;
            }
            double exclusiveNeed = Math.Floor(sideNeed * PlanetExclusiveShare(s) + 0.5);
            list.Add(new ShipPartRequirement(standard, sideNeed - exclusiveNeed, s.ShippedOf(standard)));
            list.Add(new ShipPartRequirement(exclusive.Value, exclusiveNeed, s.ShippedOf(exclusive.Value)));
        }

        /// <summary>船の部品か (ロケット部品・船体パネル・惑星専用部品)。</summary>
        public static bool IsShipPart(ResourceId id)
            => id == ResourceId.RocketPart || id == ResourceId.HullPanel || IsExclusivePart(id);

        /// <summary>惑星専用の船部品か (耐寒船体パネル・耐熱ロケット部品)。</summary>
        public static bool IsExclusivePart(ResourceId id)
            => id == ResourceId.ColdHullPanel || id == ResourceId.HeatRocketPart;

        /// <summary>その部品が、この惑星の内訳で必要数に届いているか (内訳に無い部品は false)。</summary>
        public static bool IsShipPartDone(GameState s, ResourceId id)
        {
            foreach (var part in ShipRequirementBreakdown(s))
                if (part.Part == id) return part.Done;
            return false;
        }

        /// <summary>
        /// 必要数に届いた船部品を作っている組立機の、レシピ切替先の提案。
        /// 未完成の項目のうち進捗率がいちばん低いもの (同率ならロケット側/船体側が同じ方) を返す。
        /// current がまだ未完成・船部品でない・未完成の項目が無い (脱出できる) ときは null。
        /// 提案だけで、生産は止めない (作り続けた分は通常の製品として出荷される)。
        /// </summary>
        public static ResourceId? SuggestRecipeSwitch(GameState s, ResourceId current)
        {
            if (!IsShipPartDone(s, current)) return null;
            bool currentRocket = IsRocketSidePart(current);
            ResourceId? best = null;
            double bestProgress = 0;
            bool bestSameSide = false;
            foreach (var part in ShipRequirementBreakdown(s))
            {
                if (part.Done) continue;
                bool sameSide = IsRocketSidePart(part.Part) == currentRocket;
                if (best == null || part.Progress < bestProgress - 1e-12
                    || (Math.Abs(part.Progress - bestProgress) <= 1e-12 && sameSide && !bestSameSide))
                {
                    best = part.Part;
                    bestProgress = part.Progress;
                    bestSameSide = sameSide;
                }
            }
            return best;
        }

        private static bool IsRocketSidePart(ResourceId id)
            => id == ResourceId.RocketPart || id == ResourceId.HeatRocketPart;

        /// <summary>撤去に確認 (2回目の操作) を求める投資額の目安 (Cr)。</summary>
        public const double RemovalConfirmThreshold = 5000;

        /// <summary>
        /// その設備に注ぎ込んだ額の目安: 設置で払った額 + Lv1 から今の Lv までの強化費。
        /// 撤去すると設置額の半分しか戻らず、強化費は戻らない。
        /// (熟練工で Lv2 から建った分も強化費に数えるので、少し多めに見積もる = 確認が出やすい側に倒す)
        /// </summary>
        public static double FacilityInvestment(PlacedFacility f)
        {
            double total = f.PaidAmount;
            if (f.Kind == FacilityKind.Belt || f.Kind == FacilityKind.Port) return total;
            double baseCost = FacilityCost(f.Kind, f.Recipe, 0);
            for (int lv = 1; lv < f.Level; lv++) total += Math.Floor(baseCost * Math.Pow(2.0, lv));
            return total;
        }

        /// <summary>
        /// 撤去に確認を挟むか: 組立機は常に、ほかは注ぎ込んだ額が RemovalConfirmThreshold 以上のとき。
        /// ベルトや安い設備は従来どおり即撤去。
        /// </summary>
        public static bool RemovalNeedsConfirm(PlacedFacility f)
            => f.Kind == FacilityKind.Assembler || FacilityInvestment(f) >= RemovalConfirmThreshold;

        /// <summary>脱出できるか: 内訳の全項目が必要数に届いていること。</summary>
        public static bool CanEscape(GameState s)
        {
            foreach (var part in ShipRequirementBreakdown(s))
                if (!part.Done) return false;
            return true;
        }

        /// <summary>脱出で得られる開拓データ (UIのプレビュー表示用)。</summary>
        public static double EscapeGainPreview(GameState s)
            => Math.Floor(Math.Sqrt(s.TotalShippedProducts) * 2.0);

        /// <summary>脱出 (転生)。開拓データを得て次の惑星へ。在庫・グリッド・クレジットはリセット。</summary>
        public static double Escape(GameState s)
        {
            if (!CanEscape(s)) return 0;
            double gain = EscapeGainPreview(s);
            s.FrontierData += gain;
            s.PlanetIndex++;
            s.EscapeCount++; // このデータの通算 (実績・生涯統計用。脱出しても減らない)
            s.Inventory.Clear();
            Ornaments.ReturnAll(s); // 装飾品は手持ちに戻して次の惑星へ持っていく
            PlayBoost.Clear(s);     // ブーストの対象マスは消える (ゲージは持ち越す)
            s.Facilities.Clear();
            s.NetRates.Clear();
            // 自動売却の設定は脱出後も持ち越す
            s.Credits = FrontierTree.StartCredits(s); // 開拓ツリー「着陸資金」
            s.ShippedRocketParts = 0;
            s.ShippedHullPanels = 0;
            s.ShippedColdHullPanels = 0;
            s.ShippedHeatRocketParts = 0;
            s.TotalShippedProducts = 0;
            s.MilestonesDone.Clear(); // 中間目標は次の惑星の目標に切り替わる
            s.GridSize = 5;
            s.FreePlacements = FrontierTree.FreePlacements(s); // 開拓ツリー「設計図の持ち越し」
            PlanetSetup.InitNewGame(s);
            return gain;
        }
    }

    /// <summary>資源の売却など、経済まわりの操作。</summary>
    public static class Economy
    {
        /// <summary>手動売却は「スクラップ買取」で SellPrice の25%。出荷 (製品) は満額。
        /// 経済の重心を「売る」から「作って出荷する」に戻すための調整。</summary>
        public const double ManualSellFactor = 0.25;

        /// <summary>
        /// 資源をスクラップ買取で売却する (序盤の収入源)。
        /// 製品は開拓率に直結するため手動売却できない (自動出荷専用)。
        /// 戻り値は得たクレジット。
        /// </summary>
        public static double SellResource(GameState s, ResourceId id, double amount)
        {
            var def = ResourceCatalog.All[id];
            if (def.Tier == ResourceTier.Product) return 0;
            double sell = Math.Min(Math.Max(amount, 0), s.Get(id));
            if (sell <= 0) return 0;
            s.Add(id, -sell);
            double earned = sell * def.SellPrice * ManualSellFactor;
            s.Credits += earned;
            return earned;
        }

        /// <summary>
        /// 自動売却: AutoSellKeep に登録された資源について、残量を超えた分を買取価格で売る。
        /// 残量の実効値は max(設定値, この tick の需要量) で、生産ラインが在庫不足で
        /// 細るのを防ぐ。soldSink には資源ごとの売却数が入る (レート表示用)。
        /// </summary>
        public static double AutoSell(GameState s, Dictionary<ResourceId, double> soldSink = null,
            Dictionary<ResourceId, double> demand = null)
        {
            if (s.AutoSellKeep.Count == 0) return 0;
            double earned = 0;
            foreach (var kv in new List<KeyValuePair<ResourceId, double>>(s.AutoSellKeep))
            {
                double keep = kv.Value;
                if (demand != null && demand.TryGetValue(kv.Key, out var dem)) keep = Math.Max(keep, dem);
                double surplus = s.Get(kv.Key) - keep;
                if (surplus <= 0) continue;
                double before = s.Get(kv.Key);
                earned += SellResource(s, kv.Key, surplus);
                double soldAmt = before - s.Get(kv.Key);
                if (soldSink != null && soldAmt > 0)
                    soldSink[kv.Key] = (soldSink.TryGetValue(kv.Key, out var s0) ? s0 : 0) + soldAmt;
            }
            return earned;
        }
    }

    /// <summary>惑星ごとの初期配置 (鉱脈) と補正。</summary>
    public static class PlanetSetup
    {
        public static readonly string[] PlanetNames = { "プロメテウス", "グレイシア", "ヴォルカン", "テンペスト" };

        /// <summary>
        /// 画面に出す惑星名。名前は4つしかないので、5つ目 (index 4) 以降は「テンペスト II」「テンペスト III」…と番号を付ける
        /// (第9弾レビュー: 以前は同じ「テンペスト」のままで、脱出しても同じ惑星に戻ったように見えた)。
        /// </summary>
        public static string DisplayName(int planetIndex)
        {
            int last = PlanetNames.Length - 1;
            if (planetIndex <= last) return PlanetNames[Math.Max(0, planetIndex)];
            return $"{PlanetNames[last]} {Roman(planetIndex - last + 1)}";
        }

        /// <summary>プレイヤーが付ける惑星の名前の最大の長さ (文字数)。ヘッダーとスロット一覧に収まる長さ。</summary>
        public const int MaxCustomNameLength = 12;

        /// <summary>
        /// 画面に出す惑星名 (いる惑星)。プレイヤーが名前を付けていればそれ、無ければ既定の名前 (<see cref="DisplayName(int)"/>)。
        /// </summary>
        public static string DisplayName(GameState s) => DisplayName(s, s.PlanetIndex);

        /// <summary>惑星 planetIndex の画面に出す名前 (付けた名前があればそれ)。</summary>
        public static string DisplayName(GameState s, int planetIndex)
            => s != null && s.CustomPlanetNames.TryGetValue(planetIndex, out var n) && !string.IsNullOrEmpty(n)
                ? n
                : DisplayName(planetIndex);

        /// <summary>
        /// 入力された名前を整える: 前後の空白・改行などの制御文字・リッチテキストの山かっこ (&lt; &gt;) を除き、
        /// <see cref="MaxCustomNameLength"/> 文字までに切る (サロゲートペアの途中では切らない)。
        /// </summary>
        public static string SanitizeName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new System.Text.StringBuilder(raw.Length);
            foreach (char c in raw)
            {
                if (char.IsControl(c) || c == '<' || c == '>') continue;
                sb.Append(c);
            }
            string t = sb.ToString().Trim();
            var info = new System.Globalization.StringInfo(t);
            if (info.LengthInTextElements > MaxCustomNameLength) t = info.SubstringByTextElements(0, MaxCustomNameLength).TrimEnd();
            return t;
        }

        /// <summary>
        /// 惑星に名前を付ける。整えた結果が空か既定の名前と同じなら、付けた名前を消して既定の名前に戻す。
        /// 戻り値は設定後に画面に出る名前。
        /// </summary>
        public static string SetCustomName(GameState s, int planetIndex, string raw)
        {
            if (planetIndex < 0) return DisplayName(0);
            string name = SanitizeName(raw);
            if (name.Length == 0 || name == DisplayName(planetIndex)) s.CustomPlanetNames.Remove(planetIndex);
            else s.CustomPlanetNames[planetIndex] = name;
            return DisplayName(s, planetIndex);
        }

        private static string Roman(int n)
        {
            var sb = new System.Text.StringBuilder();
            int[] values = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
            string[] marks = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
            for (int i = 0; i < values.Length; i++)
                while (n >= values[i]) { sb.Append(marks[i]); n -= values[i]; }
            return sb.ToString();
        }

        /// <summary>
        /// その惑星の生産補正を一言で (例: 「採掘機 ×1.5・精錬炉 ×0.8」)。補正が無ければ空。
        /// 着陸のバナーと生産の内訳に出す (第9弾レビュー: 補正がどこにも表示されず、惑星の個性が伝わらなかった)。
        /// </summary>
        public static string TraitText(int planetIndex)
        {
            var parts = new List<string>();
            foreach (var kind in new[] { FacilityKind.Miner, FacilityKind.Smelter, FacilityKind.Processor, FacilityKind.Assembler })
            {
                double m = 1.0;
                foreach (var def in ResourceCatalog.All.Values)
                    if (def.MadeBy == kind) { m = PlanetModifier(planetIndex, def.Id); break; }
                if (m != 1.0) parts.Add($"{KindLabel(kind)} ×{m:0.##}");
            }
            return string.Join("・", parts);
        }

        private static string KindLabel(FacilityKind kind) => kind switch
        {
            FacilityKind.Miner => "採掘機",
            FacilityKind.Smelter => "精錬炉",
            FacilityKind.Processor => "加工機",
            FacilityKind.Assembler => "組立機",
            _ => kind.ToString()
        };

        /// <summary>惑星ごとの生産補正。</summary>
        public static double PlanetModifier(int planetIndex, ResourceId id)
        {
            return (planetIndex, ResourceCatalog.All[id].MadeBy) switch
            {
                (1, FacilityKind.Miner) => 1.5,
                (1, FacilityKind.Smelter) => 0.8,
                (2, FacilityKind.Smelter) => 1.5,
                (2, FacilityKind.Miner) => 0.7,
                _ => 1.0
            };
        }

        /// <summary>
        /// その惑星の船体側の専用部品 (船体側の必要数の 30% を受け持つ)。無ければ null。
        /// 1 グレイシアと 3 テンペスト以降は耐寒船体パネル。0 プロメテウスには専用部品を入れない (序盤の分かりやすさ)。
        /// </summary>
        public static ResourceId? ExclusiveHullPart(int planetIndex)
            => planetIndex == 1 || planetIndex >= 3 ? ResourceId.ColdHullPanel : (ResourceId?)null;

        /// <summary>その惑星のロケット側の専用部品 (ロケット側の必要数の 30%)。2 ヴォルカン以降は耐熱ロケット部品。無ければ null。</summary>
        public static ResourceId? ExclusiveRocketPart(int planetIndex)
            => planetIndex >= 2 ? ResourceId.HeatRocketPart : (ResourceId?)null;

        /// <summary>
        /// そのレシピをこの惑星で選べるか。惑星専用部品は、それを必要とする惑星でだけ作れる
        /// (「その惑星でしか作れない部品」)。それ以外のレシピは常に true。
        /// </summary>
        public static bool IsRecipeAvailable(int planetIndex, ResourceId id)
        {
            if (id == ResourceId.ColdHullPanel) return ExclusiveHullPart(planetIndex) == id;
            if (id == ResourceId.HeatRocketPart) return ExclusiveRocketPart(planetIndex) == id;
            return true;
        }

        /// <summary>新規ゲーム / 転生直後の初期配置: 船の必要数を確定し、鉱脈を蒔き、出荷ポートを1基無料で置く。</summary>
        public static void InitNewGame(GameState s)
        {
            LockShipRequirement(s);
            // ポートは右下の角に置く (鉱脈と重ならないように先に確保)
            int portCell = s.CellIndex(s.GridSize - 1, s.GridSize - 1);
            s.Facilities[portCell] = new PlacedFacility { Kind = FacilityKind.Port };
            SeedVeins(s, excludeCell: portCell);
        }

        /// <summary>
        /// 船の必要数を「今の計算式」で確定する (惑星の開始時と、版5以前のセーブの読み込み時)。
        /// 以後この惑星の間は、脱出の判定・完成度・内訳がすべてこの確定値を使う。
        /// </summary>
        public static void LockShipRequirement(GameState s)
        {
            s.PlanetShipBase = FactorySim.ShipRequirementFormula(s.PlanetIndex);
            s.PlanetExclusiveShare = FactorySim.ExclusivePartShare;
        }

        /// <summary>
        /// グリッド拡張で解禁される原料の順番。船体側 (ボーキサイト→チタン) を先にし、
        /// エンジン側 (氷結水・原油) を後にする (ロケット部品だけが先行して余るのを防ぐ)。
        /// </summary>
        private static readonly ResourceId[] UnlockOrder =
        {
            ResourceId.Bauxite, ResourceId.TitaniumOre, ResourceId.IceWater,
            ResourceId.CrudeOil, ResourceId.UraniumOre
        };

        /// <summary>その惑星・そのグリッドサイズで出現する原料プール。</summary>
        public static ResourceId[] VeinPool(int planetIndex, int gridSize)
        {
            var pool = new List<ResourceId>
            {
                ResourceId.IronOre, ResourceId.CopperOre, ResourceId.Coal, ResourceId.Quartz
            };
            // 惑星が進むほど初期プールが広い
            int preUnlocked = planetIndex switch { 0 => 0, 1 => 2, _ => UnlockOrder.Length };
            // グリッド拡張でも広がる: 6x6で+2種 (ボーキサイト・チタン), 7x7で+2種 (氷結水・原油), 8x8で全種
            int bySize = gridSize switch { 5 => 0, 6 => 2, 7 => 4, _ => UnlockOrder.Length };
            int unlock = Math.Max(preUnlocked, bySize);
            for (int i = 0; i < unlock && i < UnlockOrder.Length; i++) pool.Add(UnlockOrder[i]);
            return pool.ToArray();
        }

        public static void SeedVeins(GameState s, int excludeCell = -1)
        {
            s.Veins.Clear();
            var pool = VeinPool(s.PlanetIndex, s.GridSize);
            var rng = new Random(1234 + s.PlanetIndex * 777);
            // 脱出に必要な原料が揃わない惑星を作らない: プールの全種を最低1本ずつ保証する
            int veinCount = Math.Max(5 + s.PlanetIndex, pool.Length);
            int placed = 0;
            int guard = 0;
            while (placed < veinCount && guard++ < 1000)
            {
                int x = rng.Next(s.GridSize), y = rng.Next(s.GridSize);
                int cell = s.CellIndex(x, y);
                if (cell == excludeCell || s.Veins.ContainsKey(cell)) continue;
                // 最初の pool.Length 本は各種類を最低1つ保証する
                var res = placed < pool.Length ? pool[placed] : pool[rng.Next(pool.Length)];
                s.Veins[cell] = res;
                placed++;
            }
        }

        /// <summary>
        /// グリッドを拡張した直後に呼ぶ。新しく増えた外周マスに、
        /// そのサイズで解禁された原料の鉱脈を最低1つずつ出現させる。
        /// 呼び出し前に s.GridSize を新しいサイズにしておくこと。
        /// </summary>
        public static void OnGridExpanded(GameState s)
        {
            var before = VeinPool(s.PlanetIndex, s.GridSize - 1);
            var after = VeinPool(s.PlanetIndex, s.GridSize);
            var rng = new Random(999 + s.PlanetIndex * 131 + s.GridSize * 17);

            var ring = new List<int>();
            for (int x = 0; x < s.GridSize; x++)
                for (int y = 0; y < s.GridSize; y++)
                    if (x == s.GridSize - 1 || y == s.GridSize - 1)
                    {
                        int cell = s.CellIndex(x, y);
                        if (!s.Facilities.ContainsKey(cell) && !s.Veins.ContainsKey(cell)) ring.Add(cell);
                    }

            foreach (var res in after)
            {
                if (Array.IndexOf(before, res) >= 0) continue; // 新規解禁分だけ保証する
                if (ring.Count == 0) break;
                int pick = rng.Next(ring.Count);
                s.Veins[ring[pick]] = res;
                ring.RemoveAt(pick);
            }
            // 余った外周マスにも少しだけ鉱脈を足す
            while (ring.Count > 0 && rng.NextDouble() < 0.35)
            {
                int pick = rng.Next(ring.Count);
                s.Veins[ring[pick]] = after[rng.Next(after.Length)];
                ring.RemoveAt(pick);
            }
        }
    }
}

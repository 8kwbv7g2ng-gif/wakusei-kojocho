using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 収取場所 (第3弾)。精錬・加工・組立の設備は、作った物を自分のマスの収取場所 (PlacedFacility.Stock) に貯める。
    /// - 貯まった分は在庫 (資源) に入らないので、次の工程も使えない。マスをタップすると全部受け取れる (<see cref="Collect"/>)
    /// - 上限 (<see cref="Cap"/>) で満杯になると、その設備は止まる (StallReason.StockFull。材料も取らない)
    /// - ベルト輸送を解放し、ベルトで外周 (搬出口) までつないだ設備は、従来どおり在庫に直接入る (<see cref="Belts"/>)
    /// - 採掘機は対象外 (掘った原料はそのまま在庫に入る。従来どおり)
    /// オフライン中も同じ規則で貯まり、上限で止まる。
    /// </summary>
    public static class Collection
    {
        /// <summary>
        /// 上限 = その設備の素の生産レート (Lv 込み・ブースト抜き) でこの秒数ぶん。
        /// 30分: ゲーム中に数分おきに受け取るなら満杯にならず、留守中は30分ぶんだけ貯めて止まる
        /// (Tools/balance_sim.py --stock の STOCK_CAP_SECONDS と一致)。
        /// </summary>
        public const double CapSeconds = 1800.0;

        /// <summary>上限の最小値 (レートの低い製品でも、少しは貯まるように)。</summary>
        public const double MinCap = 10.0;

        /// <summary>その種類の設備は収取場所を使うか (精錬炉・加工機・組立機)。</summary>
        public static bool UsesStock(FacilityKind kind)
            => kind == FacilityKind.Smelter || kind == FacilityKind.Processor || kind == FacilityKind.Assembler;

        /// <summary>
        /// 収取場所の上限 (個)。Lv1 で 30 分ぶん: 鉄 (精錬) 450・鉄板 (加工) 225・ネジ 450・製品 (組立) 113。
        /// Lv に比例して増える (Lv を上げても満杯までの時間は変わらない)。生産設備でなければ 0。
        /// </summary>
        public static double Cap(PlacedFacility f) => Cap(f, CapSeconds);

        /// <summary>収取場所の上限 (個)。アップグレードツリー「収取場所の拡張」の分も入れる (ゲームではこちらを使う)。</summary>
        public static double Cap(GameState s, PlacedFacility f) => Cap(f, s == null ? CapSeconds : UpgradeTree.StockCapSeconds(s));

        /// <summary>上限 = 素の生産レート x 秒数 (最小 MinCap)。</summary>
        public static double Cap(PlacedFacility f, double capSeconds)
        {
            if (f == null || !f.Recipe.HasValue || !UsesStock(f.Kind)) return 0;
            var def = ResourceCatalog.All[f.Recipe.Value];
            return Math.Max(MinCap, Math.Ceiling(def.OutputCount * def.BaseRate * Math.Max(1, f.Level) * capSeconds));
        }

        /// <summary>収取場所が満杯か (ツリーの拡張込みの上限で見る)。</summary>
        public static bool IsFull(GameState s, PlacedFacility f) => UsesStock(f.Kind) && f.Recipe.HasValue && f.Stock >= Cap(s, f) - 1e-9;

        /// <summary>収取場所が満杯か (拡張なしの上限で見る。テスト用)。</summary>
        public static bool IsFull(PlacedFacility f) => IsFull(null, f);

        /// <summary>
        /// そのマスの収取場所の物を全部受け取って在庫に入れる。戻り値は受け取った量 (無ければ 0)。
        /// レシピの切替・撤去の前にも呼ぶ (貯まっていた物を失わないように)。
        /// </summary>
        public static double Collect(GameState s, int cell)
        {
            if (!s.Facilities.TryGetValue(cell, out var f) || !f.Recipe.HasValue || f.Stock <= 0) return 0;
            double amount = f.Stock;
            f.Stock = 0;
            s.Add(f.Recipe.Value, amount);
            s.CollectCount++; // チャレンジ「収取場所から受け取る」
            if (f.Stall == StallReason.StockFull) f.Stall = StallReason.None; // 次の Tick で動き出す (表示を先に戻す)
            return amount;
        }

        /// <summary>全部の収取場所を受け取る (資源ごとの受け取った量)。テスト・シミュレーションと移行用。</summary>
        public static Dictionary<ResourceId, double> CollectAll(GameState s)
        {
            var got = new Dictionary<ResourceId, double>();
            foreach (var kv in s.Facilities)
            {
                var f = kv.Value;
                if (!f.Recipe.HasValue || f.Stock <= 0) continue;
                got[f.Recipe.Value] = (got.TryGetValue(f.Recipe.Value, out var g) ? g : 0) + f.Stock;
                s.Add(f.Recipe.Value, f.Stock);
                f.Stock = 0;
            }
            return got;
        }

        /// <summary>そのステージの収取場所に貯まっている数の合計 (タブの印などに使う)。</summary>
        public static double StockOn(GameState s, Stage stage)
        {
            double n = 0;
            foreach (var kv in s.Facilities)
                if (Board.StageOf(kv.Key) == stage) n += kv.Value.Stock;
            return n;
        }
    }

    /// <summary>
    /// ベルト輸送 (第3弾の段階2)。アップグレードで解放すると、精錬・加工・組立のステージにベルトを置ける。
    /// つながり方の規則 (採掘場の「中央の出荷ポートに集まる」に寄せた):
    /// - 採掘場の出荷ポートの代わりに、各ステージの外周 (一番外側の列・行) を「搬出口」とする。
    ///   ステージの中にポートのマスを足すと、今ある設備の配置とぶつかるため
    /// - ベルトは上下左右につながる。外周のマスにあるベルトから、つながっているベルトが「搬出口につながったベルト」
    /// - 設備は、上下左右のどれかに「搬出口につながったベルト」があれば、つながった設備になる。
    ///   つながった設備の作った物は収取場所に貯めず、在庫に直接入る (貯まっていた分も流れて在庫に入る)
    /// - ベルトは設備と同じくマスを1つ使う (設備を置ける数が減る代わりに、受け取りの手間が無くなる)
    /// 解放は惑星ごと (鉱石の解放・ポートの強化と同じ): 脱出で戻る。
    /// </summary>
    public static class Belts
    {
        /// <summary>
        /// 解放の価格 (Cr)。組立機の解放 (部品 500 個) の後に、もう少し貯めて買う額
        /// (標準プレイヤーで惑星0の約13時間目。序盤は手作業で受け取り、中盤から自動にする。Tools/balance_sim.py --stock)。
        /// </summary>
        public const double UnlockCost = 20000;

        /// <summary>解放の条件: 部品の累計生産数 (組立機の解放と同じ)。</summary>
        public const double RequiredParts = FactorySim.AssemblerUnlockParts;

        /// <summary>ベルト1マスの価格 (Cr。何本置いても同じ)。</summary>
        public const double BeltCost = 30;

        /// <summary>解放の条件を満たしているか (価格は見ない)。</summary>
        public static bool CanUnlock(GameState s) => !s.BeltTransport && s.TotalPartsProduced >= RequiredParts;

        /// <summary>ベルト輸送を解放する。戻り値は解放できたか。</summary>
        public static bool TryUnlock(GameState s)
        {
            if (!CanUnlock(s) || s.Credits < UnlockCost) return false;
            s.Credits -= UnlockCost;
            s.BeltTransport = true;
            return true;
        }

        /// <summary>そのステージにベルトを置けるか (採掘場には置かない)。</summary>
        public static bool AllowedOn(Stage stage) => stage != Stage.Mining;

        /// <summary>そのマスがステージの外周か (搬出口)。</summary>
        public static bool IsEdge(int cell)
        {
            var (x, y) = Board.XY(cell);
            return x == 0 || y == 0 || x == Board.StageSize - 1 || y == Board.StageSize - 1;
        }

        private static readonly int[] Dx = { 1, -1, 0, 0 };
        private static readonly int[] Dy = { 0, 0, 1, -1 };

        private static int Neighbor(int cell, int dir)
        {
            var (x, y) = Board.XY(cell);
            int nx = x + Dx[dir], ny = y + Dy[dir];
            if (nx < 0 || ny < 0 || nx >= Board.Stride) return -1;
            return Board.Cell(Board.StageOf(cell), nx, ny);
        }

        private static bool IsBelt(GameState s, int cell)
            => cell >= 0 && s.Facilities.TryGetValue(cell, out var f) && f.Kind == FacilityKind.Belt;

        /// <summary>搬出口 (外周) までつながっているベルトのマス (全ステージ)。</summary>
        public static HashSet<int> ConnectedBelts(GameState s)
        {
            var seen = new HashSet<int>();
            var stack = new Stack<int>();
            foreach (var kv in s.Facilities)
                if (kv.Value.Kind == FacilityKind.Belt && IsEdge(kv.Key) && seen.Add(kv.Key)) stack.Push(kv.Key);
            while (stack.Count > 0)
            {
                int c = stack.Pop();
                for (int d = 0; d < 4; d++)
                {
                    int n = Neighbor(c, d);
                    if (IsBelt(s, n) && seen.Add(n)) stack.Push(n);
                }
            }
            return seen;
        }

        /// <summary>ベルトで搬出口につながっている、収取場所を使う設備のマス。ベルトが1本も無ければ空。</summary>
        public static HashSet<int> ConnectedFacilities(GameState s)
        {
            var result = new HashSet<int>();
            bool any = false;
            foreach (var kv in s.Facilities) if (kv.Value.Kind == FacilityKind.Belt) { any = true; break; }
            if (!any) return result;
            var belts = ConnectedBelts(s);
            if (belts.Count == 0) return result;
            foreach (var kv in s.Facilities)
            {
                if (!Collection.UsesStock(kv.Value.Kind)) continue;
                for (int d = 0; d < 4; d++)
                    if (belts.Contains(Neighbor(kv.Key, d))) { result.Add(kv.Key); break; }
            }
            return result;
        }

        /// <summary>その設備がベルトで搬出口につながっているか (UI の表示用。Tick はまとめて求める)。</summary>
        public static bool IsConnected(GameState s, int cell) => ConnectedFacilities(s).Contains(cell);

        /// <summary>そのベルトのマスが搬出口までつながっているか (UI の表示用)。</summary>
        public static bool IsBeltConnected(GameState s, int cell) => ConnectedBelts(s).Contains(cell);
    }
}

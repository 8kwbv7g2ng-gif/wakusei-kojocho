using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 工程のステージ (フェーズ2)。本編の画面をタブで切り替えて、ステージごとに設備を置く。
    /// 値はセル番号に入る (Board.Cell) ので、並びを変えないこと。
    /// </summary>
    public enum Stage { Mining = 0, Smelting = 1, Processing = 2, Assembly = 3 }

    /// <summary>
    /// 盤面の形 (フェーズ2)。
    /// - セル番号 = ステージ x <see cref="StageStride"/> + x + y x <see cref="Stride"/>。ステージはセル番号から分かる
    /// - 採掘ステージ: 鉱脈のフィールド。最大 <see cref="FieldMax"/> x <see cref="FieldMax"/> の正方形で、中央に出荷ポートが1つ固定。
    ///   鉱石を1種類解放するごとに外側へ1周 (一辺 +2) 広がる。最初は <see cref="FirstFieldSize"/> x <see cref="FirstFieldSize"/>
    /// - 精錬・加工・組立のステージ: <see cref="StageSize"/> x <see cref="StageSize"/> の専用面。どこに置いても同じ (隣接ボーナスは廃止)
    /// - ポートの配置は廃止。ステージ間の資源は在庫を共有して流れる。ただし精錬・加工・組立の設備の成果物は、
    ///   受け取るかベルトで運ぶまで、そのマスの収取場所に貯まる (第3弾。Collection / Belts)
    /// </summary>
    public static class Board
    {
        /// <summary>セル番号の行の幅 (フィールドの最大より大きい固定値)。</summary>
        public const int Stride = 32;
        /// <summary>セル番号のステージの幅。</summary>
        public const int StageStride = 1024;
        /// <summary>採掘フィールドの最大の一辺 (9種すべて解放したとき)。</summary>
        public const int FieldMax = 29;
        /// <summary>採掘フィールドの最初の一辺 (鉄鉱石だけのとき)。</summary>
        public const int FirstFieldSize = 13;
        /// <summary>フィールドの中央 (出荷ポートの座標)。</summary>
        public const int Center = FieldMax / 2;
        /// <summary>精錬・加工・組立のステージの一辺。</summary>
        public const int StageSize = 8;

        public static int Cell(Stage stage, int x, int y) => (int)stage * StageStride + x + y * Stride;
        public static Stage StageOf(int cell) => (Stage)(cell / StageStride);
        public static (int x, int y) XY(int cell)
        {
            int local = cell % StageStride;
            return (local % Stride, local / Stride);
        }

        /// <summary>出荷ポートのセル (採掘フィールドの中央。プレイヤーは置けない・動かせない)。</summary>
        public static int PortCell => Cell(Stage.Mining, Center, Center);

        /// <summary>その設備を置くステージ。ベルト・ポートはどこにも置けない (null)。</summary>
        public static Stage? StageFor(FacilityKind kind) => kind switch
        {
            FacilityKind.Miner => Stage.Mining,
            FacilityKind.Smelter => Stage.Smelting,
            FacilityKind.Processor => Stage.Processing,
            FacilityKind.Assembler => Stage.Assembly,
            _ => (Stage?)null
        };

        /// <summary>そのステージに置く設備 (採掘ステージは採掘機)。</summary>
        public static FacilityKind KindFor(Stage stage) => stage switch
        {
            Stage.Mining => FacilityKind.Miner,
            Stage.Smelting => FacilityKind.Smelter,
            Stage.Processing => FacilityKind.Processor,
            _ => FacilityKind.Assembler
        };

        /// <summary>ステージの名前 (タブの文字)。</summary>
        public static string StageName(Stage stage) => stage switch
        {
            Stage.Mining => "採掘",
            Stage.Smelting => "精錬",
            Stage.Processing => "加工",
            _ => "組立"
        };

        /// <summary>解放済みの種類数での採掘フィールドの一辺。</summary>
        public static int FieldSize(int oresUnlocked)
            => Math.Min(FieldMax, FirstFieldSize + 2 * (Math.Max(1, oresUnlocked) - 1));

        /// <summary>いまの採掘フィールドの一辺。</summary>
        public static int FieldSize(GameState s) => FieldSize(s.OresUnlocked);

        /// <summary>フィールドの中央からの距離 (チェビシェフ距離。リングの番号)。</summary>
        public static int Ring(int x, int y) => Math.Max(Math.Abs(x - Center), Math.Abs(y - Center));

        /// <summary>そのステージの、いま使えるマスか。</summary>
        public static bool InBounds(GameState s, Stage stage, int x, int y)
        {
            if (stage == Stage.Mining)
                return x >= 0 && y >= 0 && x < FieldMax && y < FieldMax && Ring(x, y) <= (FieldSize(s) - 1) / 2;
            return x >= 0 && y >= 0 && x < StageSize && y < StageSize;
        }

        public static bool InBounds(GameState s, int cell)
        {
            if (cell < 0) return false;
            var (x, y) = XY(cell);
            return InBounds(s, StageOf(cell), x, y);
        }

        /// <summary>
        /// そのステージの、いま見えている範囲 (左上の座標と一辺)。採掘フィールドは中央に寄せた正方形。
        /// </summary>
        public static (int x0, int y0, int size) Bounds(GameState s, Stage stage)
        {
            if (stage != Stage.Mining) return (0, 0, StageSize);
            int size = FieldSize(s);
            int r = (size - 1) / 2;
            return (Center - r, Center - r, size);
        }

        /// <summary>そのステージに置いてある設備の数 (空きマスの判定)。</summary>
        public static int CountOn(GameState s, Stage stage)
        {
            int n = 0;
            foreach (var kv in s.Facilities) if (StageOf(kv.Key) == stage) n++;
            return n;
        }

        /// <summary>そのステージの空いているマスを、左上から順に (移行・自動配置用)。</summary>
        public static IEnumerable<int> FreeCells(GameState s, Stage stage)
        {
            if (stage == Stage.Mining) yield break; // 採掘ステージは鉱脈の上だけに置く (空きマスの順番は使わない)
            var (x0, y0, size) = Bounds(s, stage);
            for (int y = y0; y < y0 + size; y++)
                for (int x = x0; x < x0 + size; x++)
                {
                    int cell = Cell(stage, x, y);
                    if (!s.Facilities.ContainsKey(cell)) yield return cell;
                }
        }
    }

    /// <summary>
    /// 鉱石の解放 (フェーズ2)。最初に掘れるのは鉄鉱石だけで、アップグレードで1種類ずつ解放する。
    /// 解放するとフィールドが外側へ1周広がり、広がったマスに新しい鉱石の鉱脈がランダムに出る。
    /// 解放は惑星ごと (グリッド拡張と同じ流儀): 脱出で戻り、次の惑星は惑星ごとの初期値 (PreUnlocked) から始める。
    /// </summary>
    public static class OreUnlock
    {
        /// <summary>
        /// 解放の順番。原料カタログの並び (鉄→銅→石炭→石英→原油→チタン→…) を基本にし、
        /// 船に使わないウラン鉱石 (発電機だけの材料) を最後へ回した (途中に挟まると、要らない解放を買わされる)。
        /// </summary>
        public static readonly ResourceId[] Order =
        {
            ResourceId.IronOre, ResourceId.CopperOre, ResourceId.Coal, ResourceId.Quartz, ResourceId.CrudeOil,
            ResourceId.TitaniumOre, ResourceId.IceWater, ResourceId.Bauxite, ResourceId.UraniumOre
        };

        /// <summary>Order[i + 1] を解放する価格 (Cr)。序盤は安く、後半の鉱石ほど高い (Tools/balance_sim.py の UNLOCK_COST と一致)。</summary>
        public static readonly double[] Costs = { 100, 400, 1500, 6000, 20000, 50000, 100000, 200000 };

        /// <summary>最初のフィールドの鉄鉱脈の数。</summary>
        public const int FirstVeins = 3;
        /// <summary>解放で広がったマスに出る、新しい鉱石の鉱脈の数。</summary>
        public const int VeinsPerUnlock = 2;

        /// <summary>
        /// 惑星の開始時点で解放済みの種類数。惑星0は鉄鉱石だけ、惑星1は原油・チタン鉱石まで (6種)、
        /// 惑星2以降はウラン鉱石以外の8種 (以前のグリッド拡張の「惑星が進むほど初期の鉱脈が多い」に合わせた)。
        /// </summary>
        public static int PreUnlocked(int planetIndex) => planetIndex switch { 0 => 1, 1 => 6, _ => 8 };

        public static bool IsUnlocked(GameState s, ResourceId ore)
        {
            int i = Array.IndexOf(Order, ore);
            return i >= 0 && i < s.OresUnlocked;
        }

        /// <summary>次に解放できる鉱石 (全部解放済みなら null)。</summary>
        public static ResourceId? Next(GameState s) => s.OresUnlocked < Order.Length ? Order[s.OresUnlocked] : (ResourceId?)null;

        /// <summary>次の鉱石の解放価格 (全部解放済みなら 0)。</summary>
        public static double NextCost(GameState s) => s.OresUnlocked < Order.Length ? Costs[s.OresUnlocked - 1] : 0;

        /// <summary>次の鉱石を解放する (代金を払い、フィールドを広げて鉱脈を出す)。戻り値は解放できたか。</summary>
        public static bool TryUnlockNext(GameState s)
        {
            if (Next(s) == null) return false;
            double cost = NextCost(s);
            if (s.Credits < cost) return false;
            s.Credits -= cost;
            s.OresUnlocked++;
            AddRingVeins(s, s.OresUnlocked - 1);
            return true;
        }

        /// <summary>
        /// 惑星の開始時のフィールド: 鉱脈を消して、鉄鉱石の鉱脈と、解放済みの各鉱石のリングの鉱脈を出し直す。
        /// 位置は惑星番号から決まる (同じ惑星なら毎回同じ)。ポートとそのまわり8マスには出さない。
        /// </summary>
        public static void InitField(GameState s)
        {
            s.Veins.Clear();
            var rng = new Random(1234 + s.PlanetIndex * 777);
            int r = (Board.FirstFieldSize - 1) / 2;
            var cells = new List<int>();
            for (int y = Board.Center - r; y <= Board.Center + r; y++)
                for (int x = Board.Center - r; x <= Board.Center + r; x++)
                    if (Board.Ring(x, y) >= 2) cells.Add(Board.Cell(Stage.Mining, x, y));
            for (int i = 0; i < FirstVeins && cells.Count > 0; i++)
            {
                int pick = rng.Next(cells.Count);
                s.Veins[cells[pick]] = Order[0];
                cells.RemoveAt(pick);
            }
            for (int i = 1; i < s.OresUnlocked; i++) AddRingVeins(s, i);
        }

        /// <summary>解放した i 番目の鉱石の鉱脈を、そのとき広がったリング (外周1周) に出す。</summary>
        public static void AddRingVeins(GameState s, int index)
        {
            if (index <= 0 || index >= Order.Length) return;
            int ring = (Board.FieldSize(index + 1) - 1) / 2;
            var rng = new Random(999 + s.PlanetIndex * 131 + index * 17);
            var cells = new List<int>();
            for (int y = Board.Center - ring; y <= Board.Center + ring; y++)
                for (int x = Board.Center - ring; x <= Board.Center + ring; x++)
                {
                    if (Board.Ring(x, y) != ring) continue;
                    int cell = Board.Cell(Stage.Mining, x, y);
                    if (!s.Veins.ContainsKey(cell) && !s.Facilities.ContainsKey(cell)) cells.Add(cell);
                }
            for (int i = 0; i < VeinsPerUnlock && cells.Count > 0; i++)
            {
                int pick = rng.Next(cells.Count);
                s.Veins[cells[pick]] = Order[index];
                cells.RemoveAt(pick);
            }
        }
    }

    /// <summary>設置の結果 (UI が文面を出す)。</summary>
    public enum PlaceResult { Placed, Occupied, WrongCell, Locked, NoCredits }

    /// <summary>設備の設置 (フェーズ2で UI から Core に移した。ステージの規則を含む)。</summary>
    public static class Placement
    {
        /// <summary>置いた直後のレシピ (採掘機はそのマスの鉱脈、ほかは各設備の最初のレシピ)。</summary>
        public static ResourceId? DefaultRecipe(GameState s, int cell, FacilityKind kind)
        {
            switch (kind)
            {
                case FacilityKind.Miner: return s.Veins.TryGetValue(cell, out var vein) ? vein : (ResourceId?)null;
                case FacilityKind.Smelter: return ResourceId.Iron;
                case FacilityKind.Processor: return ResourceId.IronPlate;
                case FacilityKind.Assembler: return ResourceId.IndustrialMachine;
                default: return null;
            }
        }

        /// <summary>そのマスに置くときの代金 (設計図の無料枠があれば 0。ベルトは無料枠を使わず一律の価格)。</summary>
        public static double Cost(GameState s, int cell, FacilityKind kind)
        {
            if (kind == FacilityKind.Belt) return Belts.BeltCost;
            var recipe = DefaultRecipe(s, cell, kind);
            return s.FreePlacements > 0 ? 0 : FactorySim.FacilityCost(kind, recipe, FactorySim.CountOwned(s, kind, recipe));
        }

        /// <summary>そのマスに置けるか (代金は見ない)。</summary>
        public static PlaceResult Check(GameState s, int cell, FacilityKind kind)
        {
            if (kind == FacilityKind.Belt)
            {
                // ベルト (第3弾): 精錬・加工・組立のステージの空きマスに。ベルト輸送の解放が要る
                if (!Belts.AllowedOn(Board.StageOf(cell)) || !Board.InBounds(s, cell)) return PlaceResult.WrongCell;
                if (s.Facilities.ContainsKey(cell)) return PlaceResult.Occupied;
                if (!s.BeltTransport) return PlaceResult.Locked;
                return PlaceResult.Placed;
            }
            var stage = Board.StageFor(kind);
            if (stage == null || Board.StageOf(cell) != stage.Value || !Board.InBounds(s, cell)) return PlaceResult.WrongCell;
            if (cell == Board.PortCell) return PlaceResult.Occupied;
            if (s.Facilities.ContainsKey(cell)) return PlaceResult.Occupied;
            if (kind == FacilityKind.Miner && !s.Veins.ContainsKey(cell)) return PlaceResult.WrongCell; // 採掘機は鉱脈の上だけ
            if (kind == FacilityKind.Assembler && !FactorySim.CanPlace(s, kind)) return PlaceResult.Locked;
            return PlaceResult.Placed;
        }

        /// <summary>空きマスに設備を1基置いて代金を払う。</summary>
        public static PlaceResult Place(GameState s, int cell, FacilityKind kind, out double cost)
        {
            cost = 0;
            var check = Check(s, cell, kind);
            if (check != PlaceResult.Placed) return check;
            bool useFree = s.FreePlacements > 0 && kind != FacilityKind.Belt;
            cost = Cost(s, cell, kind);
            if (s.Credits < cost) return PlaceResult.NoCredits;
            s.Credits -= cost;
            if (useFree) s.FreePlacements--;
            s.Facilities[cell] = new PlacedFacility
            {
                Kind = kind,
                Recipe = DefaultRecipe(s, cell, kind),
                Level = FrontierTree.StartLevelFor(s, kind), // 開拓ツリー「熟練工」
                PaidAmount = cost
            };
            return PlaceResult.Placed;
        }
    }
}

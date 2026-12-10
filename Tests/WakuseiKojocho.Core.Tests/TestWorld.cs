using System;
using System.Collections.Generic;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>テスト用の盤面を組み立てる小さなヘルパー。</summary>
    internal static class TestWorld
    {
        /// <summary>
        /// 鉱脈も設備もない空の盤面。ores は解放済みの鉱石の種類数 (採掘場の広さが決まる)。
        /// ポートは採掘場の中央に固定なので置かない (フェーズ2)。
        /// </summary>
        public static GameState Empty(int planet = 0, int ores = 1)
        {
            var s = new GameState { PlanetIndex = planet, OresUnlocked = ores };
            return s;
        }

        /// <summary>
        /// 設備をその種類の工程のステージの (x, y) に置く (採掘機なら採掘場、精錬炉なら精錬ステージ…)。
        /// 採掘機は鉱脈ごと置く。費用は払わない。
        /// </summary>
        public static int Place(GameState s, int x, int y, FacilityKind kind, ResourceId? recipe = null, int level = 1)
        {
            var stage = Board.StageFor(kind) ?? throw new ArgumentException($"{kind} is not placeable");
            int cell = Board.Cell(stage, x, y);
            if (kind == FacilityKind.Miner)
            {
                if (recipe == null) throw new ArgumentException("Miner needs a raw recipe");
                s.Veins[cell] = recipe.Value; // 採掘機は鉱脈の上にしか置けないので、鉱脈ごと置く
            }
            s.Facilities[cell] = new PlacedFacility { Kind = kind, Recipe = recipe, Level = level };
            return cell;
        }

        /// <summary>
        /// 設備を種類ごとのステージに順に並べる (各ステージで左上から 8 列ずつ)。戻り値は置いた順のセル番号。
        /// connect = true (既定) なら、精錬・加工・組立の設備は1行おきに置き、間の行にベルトを敷いてつなぐ
        /// (ベルトの行は左端 = 外周に届くので、全部の設備の成果物が在庫に直接入る。第3弾より前と同じ動き)。
        /// connect = false なら詰めて並べ、成果物は各マスの収取場所に貯まる。
        /// 置く数が多いとステージ (8×8) の外の行まで使う (Tick はマスの範囲を見ないので、テストではそのまま使える)。
        /// </summary>
        public static List<int> Comb(GameState s, IList<(FacilityKind kind, ResourceId recipe, int level)> facilities, bool connect = true)
        {
            var next = new Dictionary<Stage, int>();
            var cells = new List<int>();
            foreach (var (kind, recipe, level) in facilities)
            {
                var stage = Board.StageFor(kind).Value;
                next.TryGetValue(stage, out int i);
                next[stage] = i + 1;
                int x = i % Board.StageSize, y = i / Board.StageSize;
                if (connect && Collection.UsesStock(kind))
                {
                    y *= 2;
                    LayBeltRow(s, stage, y + 1);
                }
                cells.Add(Place(s, x, y, kind, recipe, level));
            }
            return cells;
        }

        /// <summary>ステージの y 行にベルトを1行敷く (左端が外周なので搬出口につながる)。</summary>
        public static void LayBeltRow(GameState s, Stage stage, int y)
        {
            for (int x = 0; x < Board.StageSize; x++)
            {
                int cell = Board.Cell(stage, x, y);
                if (!s.Facilities.ContainsKey(cell)) s.Facilities[cell] = new PlacedFacility { Kind = FacilityKind.Belt };
            }
        }

        /// <summary>
        /// (x, y) の設備をベルトでつなぐ: すぐ下の行 (y+1) にベルトを1行敷く。
        /// その行の設備の成果物は在庫に直接入る (第3弾より前と同じ動き)。
        /// </summary>
        public static void ConnectRow(GameState s, Stage stage, int y) => LayBeltRow(s, stage, y + 1);

        /// <summary>採掘機1基だけの最小ライン (ポートは固定)。採掘機のセルを返す。</summary>
        public static int PortAndMiner(GameState s, ResourceId raw = ResourceId.IronOre)
        {
            return Place(s, 1, 0, FacilityKind.Miner, raw);
        }

        /// <summary>dt 秒ずつ steps 回、オンラインで Tick する。</summary>
        public static void RunOnline(GameState s, double dt, int steps)
        {
            for (int i = 0; i < steps; i++) FactorySim.Tick(s, dt);
        }
    }
}

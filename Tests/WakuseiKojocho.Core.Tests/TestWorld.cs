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
        /// 設備を種類ごとのステージに順に並べる (各ステージで左上から 8 列ずつ)。
        /// フェーズ2で隣接ボーナスとベルトが無くなったので、並べ方は結果に影響しない。
        /// 戻り値は置いた順のセル番号。
        /// </summary>
        public static List<int> Comb(GameState s, IList<(FacilityKind kind, ResourceId recipe, int level)> facilities)
        {
            var next = new Dictionary<Stage, int>();
            var cells = new List<int>();
            foreach (var (kind, recipe, level) in facilities)
            {
                var stage = Board.StageFor(kind).Value;
                next.TryGetValue(stage, out int i);
                next[stage] = i + 1;
                // 採掘場は中央 (ポート) を避けて左上から
                int x = i % Board.StageSize, y = i / Board.StageSize;
                cells.Add(Place(s, x, y, kind, recipe, level));
            }
            return cells;
        }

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

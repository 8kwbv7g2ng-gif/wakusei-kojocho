using System;
using System.Collections.Generic;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>テスト用の盤面を組み立てる小さなヘルパー。</summary>
    internal static class TestWorld
    {
        /// <summary>鉱脈も設備もない空の盤面 (ポートも置かない)。</summary>
        public static GameState Empty(int gridSize = 10, int planet = 0)
        {
            var s = new GameState { GridSize = gridSize, PlanetIndex = planet };
            return s;
        }

        public static int Place(GameState s, int x, int y, FacilityKind kind, ResourceId? recipe = null, int level = 1)
        {
            int cell = s.CellIndex(x, y);
            if (kind == FacilityKind.Miner)
            {
                if (recipe == null) throw new ArgumentException("Miner needs a raw recipe");
                s.Veins[cell] = recipe.Value; // 採掘機は鉱脈の上にしか置けないので、鉱脈ごと置く
            }
            s.Facilities[cell] = new PlacedFacility { Kind = kind, Recipe = recipe, Level = level };
            return cell;
        }

        /// <summary>
        /// 隣接ボーナスが一切付かない「櫛形」レイアウトで設備を並べる。
        /// - ポートは (0,0)。偶数行はベルトの通路、右端 (x=9) の奇数行はベルトの連絡路
        /// - 生産設備は奇数行の偶数列に置く。生産設備どうしは辺で接しないので隣接ボーナスは常に 0
        /// - (0,1) はポートに接するので使わない (組立機のポート隣接ボーナスを避ける)
        /// 戻り値は置いた順のセル番号。最大 24 基。
        /// </summary>
        public static List<int> Comb(GameState s, IList<(FacilityKind kind, ResourceId recipe, int level)> facilities)
        {
            if (s.GridSize < 10) throw new ArgumentException("Comb layout needs a 10x10 grid");
            Place(s, 0, 0, FacilityKind.Port);
            for (int x = 1; x < 10; x++) Place(s, x, 0, FacilityKind.Belt);
            for (int y = 2; y <= 8; y += 2)
                for (int x = 0; x < 10; x++) Place(s, x, y, FacilityKind.Belt);
            for (int y = 1; y <= 7; y += 2) Place(s, 9, y, FacilityKind.Belt);

            var slots = new List<(int x, int y)>();
            for (int y = 1; y <= 9; y += 2)
                for (int x = 0; x <= 8; x += 2)
                    if (!(x == 0 && y == 1)) slots.Add((x, y));
            if (facilities.Count > slots.Count) throw new ArgumentException("Too many facilities for the comb layout");

            var cells = new List<int>();
            for (int i = 0; i < facilities.Count; i++)
            {
                var (kind, recipe, level) = facilities[i];
                cells.Add(Place(s, slots[i].x, slots[i].y, kind, recipe, level));
            }
            return cells;
        }

        /// <summary>ポート1基と、その隣に採掘機1基だけの最小ライン。採掘機のセルを返す。</summary>
        public static int PortAndMiner(GameState s, ResourceId raw = ResourceId.IronOre)
        {
            Place(s, 0, 0, FacilityKind.Port);
            return Place(s, 1, 0, FacilityKind.Miner, raw);
        }

        /// <summary>dt 秒ずつ steps 回、オンラインで Tick する。</summary>
        public static void RunOnline(GameState s, double dt, int steps)
        {
            for (int i = 0; i < steps; i++) FactorySim.Tick(s, dt);
        }
    }
}

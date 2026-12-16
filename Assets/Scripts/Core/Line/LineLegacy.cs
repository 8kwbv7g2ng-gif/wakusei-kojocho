using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 旧セーブ (版9まで) の読み替え (Issue #289)。版9までは工程が惑星ごとに違い (鉄板・パイプ・出荷など)、盤も設備の形も無かった。
    /// - 旧の工程 Id → 新しい4種 (Mine / Smelt / Process / Assemble) へ読み替える。同じ種類に集まった台数は足す。
    /// - 旧「出荷」設備は無くなった (出荷は盤面外の常設。#278) ので、買値の <see cref="ShipRefundRate"/> を Cr で返す (損をさせない)。
    /// - 盤が無いので、読み込むとき工程の順 (採掘→精錬→加工→組立) に、段位の高い台から、つながる場所を優先して貪欲に置く。
    ///   置けない台は手持ちへ (手持ちの上限 <see cref="LineDefs.HandCap"/> は超えてよい。設備を1台も失わないため。上限を超えた分は置くか売るまで動かない)。
    /// 乱数を使わず、工程の順・段位の並び・盤の空きだけで決まるので、同じセーブからは同じ盤になり、保存し直して読んでも変わらない。
    /// </summary>
    public static class LineLegacy
    {
        /// <summary>旧「出荷」設備の払い戻しの割合 (仮。案：買値の100%。ユーザーの確認待ち)。</summary>
        public const double ShipRefundRate = 1.0;

        /// <summary>旧「出荷」設備の基本の値段 (旧の工場の表の値。惑星4 エリュシオンだけ 120、あとは 80)。</summary>
        public static double ShipBasePrice(int planet) => LineLayouts.PlanetIndex(planet) == 4 ? 120 : 80;

        public static bool IsShip(string oldStage) => oldStage == "Ship";

        /// <summary>旧の工程 Id が属する新しい工程 Id。新しい Id (Mine など) はそのまま。出荷・知らない Id は null。</summary>
        public static string Map(string oldStage)
        {
            switch (oldStage)
            {
                case "Mine": case "MineIce": case "MineCoal": case "MineOil": case "MineCu": return "Mine";
                case "Smelt": case "Cool": case "Alloy": case "Plastic": case "Glass": case "Silicon": return "Smelt";
                case "Process": case "Plate": case "Pipe": case "Bolt": case "SteelPlate": case "Wire": case "Spring": return "Process";
                case "Assemble": case "Charge": return "Assemble";
                default: return null;
            }
        }

        /// <summary>旧「出荷」設備1台の払い戻し (Cr)。段位ごとの台数 (Lv1 を何台ぶんか) × レア倍率 × 基本の値段 × 割合。</summary>
        public static double ShipRefund(int planet, int unit)
            => Math.Round(ShipBasePrice(planet) * LineStore.UnitsOf(Math.Min(LineUnit.Tier(unit), LineDefs.MergeMaxTier)) * LineUnit.RareMultiplier(LineUnit.Rarity(unit)) * ShipRefundRate);

        /// <summary>
        /// 盤が無い状態 (Units だけ) を、盤と手持ちへ並べる。Units は「盤に置けた台」だけに絞る。形は <see cref="LineState.ShapeOverride"/>、無ければドミノ
        /// (旧セーブの形は仮でドミノ。どれも同じ形なのでマージできる。docs/shared-decisions.md の (h))。
        /// </summary>
        public static void PlaceAll(LineState s)
        {
            if (s?.Layout == null) return;
            s.EnsureShape();
            var shape = s.ShapeOverride ?? LineShape.Domino;
            foreach (var def in s.Layout.Stages)
            {
                var kept = new List<int>();
                foreach (int u in s.Units[def.Id])
                {
                    var eq = LineEquipment.FromUnit(def.Kind, shape, u);
                    if (LineAdjacency.FirstPlacementFor(s, shape, def.Kind, out var at) && s.Board.Place(eq, at.X, at.Y, at.Rotation) > 0) kept.Add(u);
                    else s.Hand.Add(eq);
                }
                s.Units[def.Id] = kept;
            }
        }

        /// <summary>旧セーブの着いたときの工場 (持ち越し) に盤と手持ちを与える。その惑星の工場の盤で <see cref="PlaceAll"/> と同じように並べる。</summary>
        public static void PlaceCarry(LineCarry c, int planet, LineShape? shapeOverride)
        {
            var t = new LineState { Planet = planet, ShapeOverride = shapeOverride };
            t.Layout = LineLayouts.ForPlanet(planet);
            t.EnsureShape();
            foreach (var def in t.Layout.Stages)
                if (c.Units.TryGetValue(def.Id, out var list)) t.Units[def.Id] = new List<int>(list);
            PlaceAll(t);
            foreach (var def in t.Layout.Stages)
                if (c.Units.ContainsKey(def.Id)) c.Units[def.Id] = t.Units[def.Id];
            c.Board = t.Board;
            c.Hand.Clear();
            c.Hand.AddRange(t.Hand);
        }
    }
}

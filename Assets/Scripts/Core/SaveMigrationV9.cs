using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    public static partial class SaveFormat
    {
        /// <summary>
        /// 版8以前の盤面 (1枚のグリッド・ベルトとポートで接続) を、版9の盤面 (ステージ別・採掘フィールドは解放制) に移す。
        /// 古い位置は使わず、古いセル番号の順番だけを使う。資源・資金・開拓データ・強化・出荷数はそのまま。
        ///
        /// - 鉱石の解放: 古い盤面に鉱脈があった鉱石はすべて解放済みにする (惑星ごとの初期値より少なくはしない)。
        ///   フィールドは解放数から作り直す (鉱脈の位置は新しいフィールドの位置になる)
        /// - 採掘機: 同じ鉱石の新しい鉱脈へ、Lv と払った額ごと載せ替える。鉱脈が足りずに載せられない採掘機は、
        ///   注ぎ込んだ額 (設置額 + 強化費) を全額クレジットで返す
        /// - 精錬炉・加工機・組立機: それぞれのステージの空きマスへ、古いセル番号の順に Lv・レシピ・払った額ごと移す
        ///   (隣接ボーナスが無くなったので、位置は生産に関係しない)。ステージが埋まったら残りは全額返す
        /// - ベルト: 廃止。払った額を全額返す
        /// - ポート: 中央の1つに固定になったので、2基目以降は「ポート強化」1段ずつに置き換える (出荷の速さは変わらない)
        /// - 装飾品・ごほうびゲージの対象: 移した設備に付いていたものは新しいマスへ付け替え、行き先の無いものは手持ちに戻す
        /// </summary>
        public static void MigrateBoardFromLegacy(GameState s)
        {
            var old = new List<KeyValuePair<int, PlacedFacility>>(s.Facilities);
            old.Sort((a, b) => a.Key.CompareTo(b.Key));
            var oldVeins = new Dictionary<int, ResourceId>(s.Veins);
            var oldOrnaments = new Dictionary<int, int>(s.CellOrnaments);
            int oldBoost = s.BoostCell;

            s.Facilities.Clear();
            s.CellOrnaments.Clear();

            int unlocked = OreUnlock.PreUnlocked(s.PlanetIndex);
            foreach (var ore in oldVeins.Values)
                unlocked = Math.Max(unlocked, Array.IndexOf(OreUnlock.Order, ore) + 1);
            foreach (var kv in old)
                if (kv.Value.Kind == FacilityKind.Miner && kv.Value.Recipe.HasValue)
                    unlocked = Math.Max(unlocked, Array.IndexOf(OreUnlock.Order, kv.Value.Recipe.Value) + 1);
            s.OresUnlocked = Math.Max(1, Math.Min(OreUnlock.Order.Length, unlocked));
            OreUnlock.InitField(s);

            // 新しいフィールドの、鉱石ごとの鉱脈 (セル番号の順)
            var veinsByOre = new Dictionary<ResourceId, Queue<int>>();
            var veinCells = new List<int>(s.Veins.Keys);
            veinCells.Sort();
            foreach (int cell in veinCells)
            {
                var ore = s.Veins[cell];
                if (!veinsByOre.TryGetValue(ore, out var q)) veinsByOre[ore] = q = new Queue<int>();
                q.Enqueue(cell);
            }
            var stageCells = new Dictionary<Stage, IEnumerator<int>>();
            IEnumerator<int> FreeOn(Stage st)
            {
                if (!stageCells.TryGetValue(st, out var e)) stageCells[st] = e = Board.FreeCells(s, st).GetEnumerator();
                return e;
            }

            var moved = new Dictionary<int, int>(); // 古いセル -> 新しいセル
            double refund = 0;
            int ports = 0;
            foreach (var kv in old)
            {
                var f = kv.Value;
                switch (f.Kind)
                {
                    case FacilityKind.Port:
                        ports++;
                        break;
                    case FacilityKind.Belt:
                        refund += f.PaidAmount;
                        break;
                    case FacilityKind.Miner:
                        if (f.Recipe.HasValue && veinsByOre.TryGetValue(f.Recipe.Value, out var q) && q.Count > 0)
                        {
                            int cell = q.Dequeue();
                            s.Facilities[cell] = f;
                            moved[kv.Key] = cell;
                        }
                        else refund += FactorySim.FacilityInvestment(f);
                        break;
                    default:
                        var stage = Board.StageFor(f.Kind);
                        var free = stage.HasValue ? FreeOn(stage.Value) : null;
                        if (free != null && free.MoveNext())
                        {
                            // 列挙中に Facilities を書き換えるので、空きマスは書き換え前に取り出して確かめる
                            int cell = free.Current;
                            s.Facilities[cell] = f;
                            moved[kv.Key] = cell;
                        }
                        else refund += FactorySim.FacilityInvestment(f);
                        break;
                }
            }
            s.PortLevel = Math.Max(s.PortLevel, ports - 1);
            s.Credits += refund;

            foreach (var kv in oldOrnaments)
            {
                if (moved.TryGetValue(kv.Key, out int to)) s.CellOrnaments[to] = kv.Value;
                else if (Ornament.TryFromCode(kv.Value, out var o)) Ornaments.AddToInventory(s, o);
            }
            if (oldBoost >= 0 && moved.TryGetValue(oldBoost, out int boostTo)) s.BoostCell = boostTo;
            else if (oldBoost >= 0) PlayBoost.Clear(s);
        }
    }
}

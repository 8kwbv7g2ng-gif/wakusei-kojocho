using System;
using System.Collections.Generic;
using System.Reflection;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// キャラクターの能力の「受け口」と、20 個の効果 (Issue #350。受け口は #325 の最小版)。
    /// 生産・ショップ・イベント・盤のコードは、ここの関数だけを呼ぶ (能力の中身を各所に散らさない)。
    ///
    /// 決まり (docs/shared-decisions.md にはまだ無い。決めるのはマックス。PR 本文で確認):
    /// - 能力なし (<see cref="LineState.Character"/> が null) のとき、すべての関数は「何もしない値」(倍率 1・加算 0・false) を返す。既存の数値は 1 つも変わらない
    /// - 速さの効果 (6〜11) は、他の「しばらくの増減」(フルライン・天気など) と同じく掛け算で、工程ごとの速さ (<see cref="LineSim.Capacity"/>) の最後に掛かる。
    ///   速さの段位 (<see cref="LineRank"/>) の比べには入れない
    /// - 数字は全部仮 (#295 で見直す)
    /// </summary>
    public static class LineAbilities
    {
        // ---- 数字 (すべて仮。#295 で試算し直す) ----
        /// <summary>1: 特殊イベントが来る確率の倍率 (来る間隔は 1/この値 ≒ 1.7 倍)。</summary>
        public const double EventSlowChance = 0.6;
        /// <summary>2: 形を変えられる回数 (惑星ごと)。</summary>
        public const int ReshapeUses = 1;
        /// <summary>3: 設備を売る金額の倍率 (ふつうは <see cref="LineDefs.SellRate"/> = 0.5 なので、×3 で買値の 1.5 倍になる)。</summary>
        public const double ScrapSellFactor = 3.0;
        /// <summary>4: ギャンブルイベントの出やすさ (重みの倍率)・コイントスに勝つ確率 (ふつうは 0.5)。</summary>
        public const double GamblerWeight = 3.0, GamblerWinChance = 0.65;
        /// <summary>5: レア設備の出現率の倍率。</summary>
        public const double RareFactor = 2.0;
        /// <summary>6: 故障 1 回ごとに足す速さの割合・数える上限。</summary>
        public const double FaultStep = 0.04; public const int FaultStackMax = 10;
        /// <summary>7: 手持ちの空き 1 枠ごとに足す速さの割合。</summary>
        public const double StockStep = 0.06;
        /// <summary>8: 盤の空きマス 1 つごとに足す速さの割合・上限。</summary>
        public const double EmptyStep = 0.01, EmptyMax = 0.5;
        /// <summary>9: 盤がすべて埋まったときに足す速さの割合 (埋まっている割合に比例)。</summary>
        public const double FullMax = 0.6;
        /// <summary>10: 同じ形の設備 (2 台目から数える) 1 台ごとに足す速さの割合・上限。</summary>
        public const double SameStep = 0.05, SameMax = 0.5;
        /// <summary>11: ミニゲーム成功 1 回 (失敗せず続けた数) ごとに足す速さの割合・上限。</summary>
        public const double StreakStep = 0.05, StreakMax = 0.5;
        /// <summary>12: 特殊イベントが来る確率の倍率・悪いイベントの割合 (ふつうは <see cref="LineSpecial.MinusShare"/>)・良いイベントの効果時間の倍率。</summary>
        public const double GoodChance = 1.4, GoodMinusShare = 0.5, GoodDuration = 2.0;
        /// <summary>13: 消費アイテムの効果の倍率。</summary>
        public const int ItemEffect = 2;
        /// <summary>13・14: 消費アイテムのスロットの基本の数 (仮。能力を持つキャラだけに効く。能力なしは制限なし)・13 の減り・14 の増え。</summary>
        public const int BaseItemSlots = 4, ItemDoubleSlots = -2, HoarderSlots = 2;
        /// <summary>14: ストック (手持ち) の増え・ショップの項目の増え。</summary>
        public const int HoarderHand = 2, HoarderCards = 2;
        /// <summary>15: ショップ系イベントの重みの倍率・ふだんのショップの項目の増え・イベントの店の品の増え (LineSpecial.BonusGoods)。</summary>
        public const double ShopEventWeight = 2.0; public const int ShopEventCards = 1, ShopEventGoods = 1;
        /// <summary>16: 天候不調 (遅くなる分) をプラスに反転する割合 (1 なら遅くなる分と同じだけ速くなる)・悪いイベントの割合・障害の起きやすさ (間が 1/この値)。</summary>
        public const double WeatherFlip = 1.0, WeatherMinusShare = 0.5, WeatherFaultRate = 1.5;
        /// <summary>17: 盤の拡張の回数 (2 回 = 一列と一行)。</summary>
        public const int BoardExpansions = 2;
        /// <summary>18: 酸素の代わりに払う秒数・もらえる Cr (船の目標の割合)。</summary>
        public const double ExchangeOxygen = 30, ExchangeRate = 0.06;
        /// <summary>18: ショップのカードの Id (品物のカードとして並ぶ)。</summary>
        public const string ExchangeId = "ox_to_cr";
        /// <summary>19: 1 分ごとにもらえる所持 Cr の割合・ショップの金額の倍率。</summary>
        public const double DividendRate = 0.05, DividendPriceFactor = 1.25;
        /// <summary>19: 配当の間隔 (秒。遊んだ秒数)。</summary>
        public const double DividendSeconds = 60;
        /// <summary>20: 巻き戻す秒数・覚えておく間隔・惑星ごとに戻せる回数。</summary>
        public const double RewindSeconds = 60, RewindStep = 5; public const int RewindUses = 1;

        // ---- 受け口 ----

        /// <summary>選んでいるキャラクターの能力 (選んでいなければ None)。</summary>
        public static LineAbility Of(LineState s)
            => s == null ? LineAbility.None : (LineCharacters.Find(s.Character)?.Ability ?? LineAbility.None);

        public static bool Has(LineState s, LineAbility a) => Of(s) == a;

        /// <summary>キャラクターを選ぶ (null で外す)。ランの前に 1 回選ぶ想定 (#332 で決まる)。知らない Id なら false。</summary>
        public static bool Select(LineState s, string characterId)
        {
            if (s == null) return false;
            if (characterId != null && LineCharacters.Find(characterId) == null) return false;
            s.Character = characterId;
            s.AbilityUsed = 0;
            s.MiniStreak = 0;
            s.Snapshots.Clear();
            LineBoardOps.SyncSize(s); // 17: 盤の大きさ
            return true;
        }

        /// <summary>惑星で工場が動き出すとき: この惑星だけの記録を消す (LineSpecial.Plan が呼ぶ)。</summary>
        public static void Plan(LineState s)
        {
            if (s == null) return;
            s.AbilityUsed = 0;
            s.MiniStreak = 0;
            s.Snapshots.Clear();
        }

        // ---- 1・12・15・4・16: 特殊イベント ----

        /// <summary>特殊イベントが 1 秒ごとに来る確率の倍率 (1: 長くなる。12: 良いイベントが出やすい分、全体も増える)。</summary>
        public static double EventChanceMultiplier(LineState s)
        {
            switch (Of(s))
            {
                case LineAbility.EventSlow: return EventSlowChance;
                case LineAbility.GoodEvents: return GoodChance;
                default: return 1.0;
            }
        }

        /// <summary>悪いイベントが選ばれる割合 (12・16: 悪いイベントも出やすい)。</summary>
        public static double MinusShare(LineState s, double baseShare)
        {
            switch (Of(s))
            {
                case LineAbility.GoodEvents: return Math.Max(baseShare, GoodMinusShare);
                case LineAbility.Weatherproof: return Math.Max(baseShare, WeatherMinusShare);
                default: return baseShare;
            }
        }

        /// <summary>種類ごとの出やすさの倍率 (4: ギャンブル。15: ショップ系)。</summary>
        public static double EventWeightMultiplier(LineState s, LineSpecialDef d)
        {
            if (d == null) return 1.0;
            switch (Of(s))
            {
                case LineAbility.Gambler: return d.Id == "gamble" ? GamblerWeight : 1.0;
                case LineAbility.ShopEvents: return d.Kind == LineSpecialKind.Shop ? ShopEventWeight : 1.0;
                default: return 1.0;
            }
        }

        /// <summary>効いている秒数の倍率 (12: 良い特殊イベントは 2 倍)。</summary>
        public static double EventDurationMultiplier(LineState s, LineSpecialDef d)
            => d != null && d.Plus && Has(s, LineAbility.GoodEvents) ? GoodDuration : 1.0;

        /// <summary>コイントスに勝つ確率 (4: 運が上がる。ふつうは 0.5)。</summary>
        public static double CoinWinChance(LineState s) => Has(s, LineAbility.Gambler) ? GamblerWinChance : 0.5;

        /// <summary>障害の起きやすさの倍率 (16: 悪いイベントが起きやすい。間が 1/この値)。</summary>
        public static double FaultRateMultiplier(LineState s) => Has(s, LineAbility.Weatherproof) ? WeatherFaultRate : 1.0;

        // ---- 16: 天候不調 ----

        /// <summary>天気が工程に掛ける速さの倍率を能力に合わせる (16: 遅くなる天気は、遅くなる分だけ速くなる)。</summary>
        public static double WeatherMultiplier(LineState s, double m)
            => m < 1.0 - 1e-12 && Has(s, LineAbility.Weatherproof) ? 1.0 + (1.0 - m) * WeatherFlip : m;

        // ---- 2: 形を変える ----

        public static bool CanReshape(LineState s, int pieceId)
        {
            if (!Has(s, LineAbility.Reshape) || s.AbilityUsed >= ReshapeUses) return false;
            var p = s.Board.Find(pieceId);
            if (p == null) return false;
            foreach (var x in LineShapes.All) // 同じマス数の別の形があるか (ドミノは 2 マスの形が他に無いので変えられない)
                if (x != p.Equipment.Shape && LineShapes.CellCount(x) == p.Equipment.CellCount) return true;
            return false;
        }

        /// <summary>
        /// 盤の設備 1 台の形を、ほかの形からランダムに 1 つ選んで変える (惑星ごとに <see cref="ReshapeUses"/> 回)。
        /// 置ける形だけが選ばれる (同じ位置を左上に、まず今の向き、次に回した向き。置けなければ盤のほかの場所)。置ける形が無ければ false (回数は減らない)。
        /// 段位・レア度・つながりの記録 (設備の Id・施設ブースト) は変わらない。
        /// </summary>
        public static bool TryReshape(LineState s, int pieceId)
        {
            if (!CanReshape(s, pieceId)) return false;
            LineBoardOps.Reconcile(s);
            var p = s.Board.Find(pieceId);
            if (p == null) return false;
            var eq = p.Equipment;
            var rng = new Random(unchecked((s.RunSeed * 31 + s.Planet) * 31 + s.Merges * 17 + pieceId * 7919 + s.AbilityUsed));
            var shapes = new List<LineShape>(LineShapes.All);
            shapes.RemoveAll(x => x == eq.Shape || LineShapes.CellCount(x) != LineShapes.CellCount(eq.Shape)); // 速さは形のマス数で決まるので、同じマス数の形だけ (速さ・段位・レア度はそのまま。マックス決定 2026-12-18)
            while (shapes.Count > 0)
            {
                var shape = shapes[rng.Next(shapes.Count)];
                shapes.Remove(shape);
                if (!TryFit(s.Board, p, shape, out var at)) continue;
                var neu = LineEquipment.FromUnit(eq.Kind, shape, eq.Unit);
                s.Board.Remove(pieceId);
                s.Board.PlaceWithId(neu, at.X, at.Y, at.Rotation, pieceId);
                s.AbilityUsed++;
                LineBoardOps.Reconcile(s);
                return true;
            }
            return false;
        }

        // 設備 p を shape にして、p の元のマスを空けた状態で置ける場所 (今の左上・向きを先に)
        private static bool TryFit(LineBoard board, LinePiece p, LineShape shape, out LinePlacement at)
        {
            foreach (int rot in LineBoard.DistinctRotations(shape))
                if (board.CanPlace(shape, p.X, p.Y, rot, p.Id)) { at = new LinePlacement(p.X, p.Y, rot); return true; }
            return board.FirstPlacement(shape, out at, p.Id);
        }

        // ---- 3: 売る ----

        /// <summary>設備を売る金額の倍率 (3)。</summary>
        public static double SellMultiplier(LineState s) => Has(s, LineAbility.Scrap) ? ScrapSellFactor : 1.0;

        // ---- 4: 回せない ----

        /// <summary>設備を回せるか (4: 回せない)。</summary>
        public static bool CanRotate(LineState s) => !Has(s, LineAbility.Gambler);

        // ---- 5: レア ----

        public static double RareMultiplier(LineState s) => Has(s, LineAbility.RareUp) ? RareFactor : 1.0;

        // ---- 6〜11: 速さ ----

        /// <summary>全工程の速さに掛ける倍率 (6〜11。ほかの能力は 1)。</summary>
        public static double SpeedMultiplier(LineState s)
        {
            switch (Of(s))
            {
                case LineAbility.FaultBoost:
                    return 1.0 + FaultStep * Math.Min(FaultStackMax, Math.Max(0, s.FaultCount));
                case LineAbility.StockSpace:
                    return 1.0 + StockStep * Math.Max(0, LineBoardOps.HandCapOf(s) - s.Hand.Count);
                case LineAbility.EmptyCells:
                    return 1.0 + Math.Min(EmptyMax, EmptyStep * s.Board.EmptyCount());
                case LineAbility.FullBoard:
                {
                    int total = s.Board.CellTotal;
                    return total <= 0 ? 1.0 : 1.0 + FullMax * (1.0 - (double)s.Board.EmptyCount() / total);
                }
                case LineAbility.SameShape:
                    return 1.0 + Math.Min(SameMax, SameStep * SameShapeCount(s));
                case LineAbility.MiniStreak:
                    return 1.0 + Math.Min(StreakMax, StreakStep * Math.Max(0, s.MiniStreak));
                default:
                    return 1.0;
            }
        }

        /// <summary>同じ形の設備の数 (形ごとに 2 台目から数える。盤の上だけ)。</summary>
        public static int SameShapeCount(LineState s)
        {
            if (s == null) return 0;
            var count = new Dictionary<LineShape, int>();
            foreach (var p in s.Board.Pieces)
                count[p.Equipment.Shape] = (count.TryGetValue(p.Equipment.Shape, out var n) ? n : 0) + 1;
            int dup = 0;
            foreach (var kv in count) dup += Math.Max(0, kv.Value - 1);
            return dup;
        }

        /// <summary>ミニゲームの結果を知らせる (11)。失敗で数え直し。</summary>
        public static void OnMinigame(LineState s, bool success)
        {
            if (s == null) return;
            s.MiniStreak = success ? s.MiniStreak + 1 : 0;
        }

        // ---- 13・14: アイテム・手持ち・ショップの項目 ----

        /// <summary>消費アイテムの効果の倍率 (13)。</summary>
        public static int ItemEffectMultiplier(LineState s) => Has(s, LineAbility.ItemDouble) ? ItemEffect : 1;

        /// <summary>
        /// 消費アイテムのスロットの数。基本は <see cref="BaseItemSlots"/> 枠で、キャラクターを選んでいなくても付く (マックス決定 2026-12-18。
        /// 変更前: 選んでいないときは制限なし)。
        /// </summary>
        public static int ItemSlots(LineState s)
        {
            if (s == null) return int.MaxValue;
            int n = BaseItemSlots;
            if (Has(s, LineAbility.ItemDouble)) n += ItemDoubleSlots;
            if (Has(s, LineAbility.Hoarder)) n += HoarderSlots;
            return Math.Max(0, n);
        }

        public static int HandBonus(LineState s) => Has(s, LineAbility.Hoarder) ? HoarderHand : 0;
        /// <summary>イベントの店の品の増え (15)。</summary>
        public static int ShopEventGoodsBonus(LineState s) => Has(s, LineAbility.ShopEvents) ? ShopEventGoods : 0;

        /// <summary>ショップの項目 (カード) の増え (14: +2・15: +1)。</summary>
        public static int ShopCardBonus(LineState s) => Has(s, LineAbility.Hoarder) ? HoarderCards : Has(s, LineAbility.ShopEvents) ? ShopEventCards : 0;

        // ---- 17: 盤 ----

        public static int BoardExpansion(LineState s) => Has(s, LineAbility.BigBoard) ? BoardExpansions : 0;

        // ---- 18: 酸素 → Cr ----

        public static bool HasExchange(LineState s) => Has(s, LineAbility.OxygenExchange);

        /// <summary>交換でもらえる Cr (船の目標 × 割合。10 Cr 単位)。</summary>
        public static double ExchangeCredits(LineState s)
            => s == null ? 0 : Math.Max(10, Math.Round(s.ShipNeed * ExchangeRate / 10) * 10);

        public static bool CanExchange(LineState s)
            => HasExchange(s) && s.OxygenLeft > ExchangeOxygen + 1e-6;

        /// <summary>酸素を払って Cr に換える (出荷ではないので船の完成度には入れない)。</summary>
        public static bool TryExchange(LineState s)
        {
            if (!CanExchange(s)) return false;
            s.OxygenLeft -= ExchangeOxygen;
            s.Credits += ExchangeCredits(s);
            return true;
        }

        // ---- 19: 配当 ----

        /// <summary>ショップの金額の倍率 (19)。</summary>
        public static double ShopPriceMultiplier(LineState s) => Has(s, LineAbility.Dividend) ? DividendPriceFactor : 1.0;

        // ---- 20: 巻き戻し ----

        /// <summary>巻き戻せるか: 能力があり、惑星ごとの回数が残り、1 分以上前の記録があり、店・交易を開いていない。</summary>
        public static bool CanRewind(LineState s)
            => Has(s, LineAbility.Rewind) && s.AbilityUsed < RewindUses && !LineStore.IsOpen(s) && !s.UfoTrading
               && !LineSpecial.IsOpen(s) && FindSnapshot(s) >= 0;

        private static int FindSnapshot(LineState s)
        {
            if (s == null) return -1;
            for (int i = s.Snapshots.Count - 1; i >= 0; i--)
                if (s.PlaySeconds - s.Snapshots[i].PlaySeconds >= RewindSeconds - 1e-9) return i;
            return -1;
        }

        /// <summary>
        /// 1 分前 (以上前で一番新しい記録) の状態に戻す。s の中身をその場で書き換える (画面が持っている参照はそのまま使える)。
        /// イベントの予定 (特殊イベント・天気・障害) は酸素の残りと惑星・ランの種から決まるので、戻ったあとに起きるものは前と同じになる。
        /// </summary>
        public static bool TryRewind(LineState s)
        {
            if (!CanRewind(s)) return false;
            int i = FindSnapshot(s);
            var back = s.Snapshots[i].Clone();
            var keep = s.Snapshots.GetRange(0, i); // それより古い記録は残す
            int used = s.AbilityUsed + 1;
            string character = s.Character;
            RestoreInto(s, back);
            s.Character = character;
            s.AbilityUsed = used;
            s.Snapshots.Clear();
            s.Snapshots.AddRange(keep);
            LineBoardOps.Reconcile(s);
            return true;
        }

        // 公開のフィールドを全部写す (LineState.Clone と同じ集まり。新しいフィールドを足しても写し漏れが無いよう、反射で写す)
        private static void RestoreInto(LineState dst, LineState src)
        {
            foreach (var f in typeof(LineState).GetFields(BindingFlags.Public | BindingFlags.Instance))
                f.SetValue(dst, f.GetValue(src));
        }

        // ---- 毎フレーム ----

        /// <summary>LineSim.Tick の終わりで、遊んだ dt 秒ぶん進める (PlaySeconds は進めたあと)。19 の配当と、20 の記録。</summary>
        public static void OnTick(LineState s, double dt)
        {
            if (s == null || dt <= 0) return;
            var a = Of(s);
            if (a == LineAbility.None) return;
            double prev = s.PlaySeconds - dt;
            if (a == LineAbility.Dividend)
            {
                int k = (int)Math.Floor(s.PlaySeconds / DividendSeconds) - (int)Math.Floor(prev / DividendSeconds);
                for (int i = 0; i < k; i++) s.Credits += Math.Floor(s.Credits * DividendRate);
            }
            else if (a == LineAbility.Rewind)
            {
                if (Math.Floor(s.PlaySeconds / RewindStep) != Math.Floor(prev / RewindStep))
                {
                    s.Snapshots.Add(s.Clone());
                    // 1 分前に戻すのに要るぶん (+ 1 記録) より古いものは捨てる
                    while (s.Snapshots.Count > 2 && s.PlaySeconds - s.Snapshots[1].PlaySeconds >= RewindSeconds) s.Snapshots.RemoveAt(0);
                }
            }
        }

        // ---- 説明 ----

        public static string Describe(LineAbility a)
        {
            switch (a)
            {
                case LineAbility.EventSlow: return "特殊イベントの発生間隔が長くなる";
                case LineAbility.Reshape: return "パズルの形状を一度だけランダムで変える";
                case LineAbility.Scrap: return "設備を破棄した時の金額が大幅に増える";
                case LineAbility.Gambler: return "ギャンブルイベントが発生しやすくなり、運が上がる。ただし、設備を回転できなくなる";
                case LineAbility.RareUp: return "レア設備の出現率アップ";
                case LineAbility.FaultBoost: return "故障が発生するたびに速度が上がる";
                case LineAbility.StockSpace: return "ストックの空きが多いほど速度が上がる";
                case LineAbility.EmptyCells: return "余っているマスが多いほど速度が上がる";
                case LineAbility.FullBoard: return "空きマスが少ないほど速度が上がる";
                case LineAbility.SameShape: return "同じ形状の設備があるたびに速度が上がる";
                case LineAbility.MiniStreak: return "ミニゲームを失敗せずに成功するたび速度が上がる";
                case LineAbility.GoodEvents: return "良い特殊イベントが出やすくなり、効果時間が2倍になる。ただし悪い特殊イベントも出やすくなる";
                case LineAbility.ItemDouble: return "消費アイテムの効果が二倍になる。ただし、消費アイテムスロットが2減る";
                case LineAbility.Hoarder: return "消費アイテムスロット+2、ストック+2、ショップの項目+2";
                case LineAbility.ShopEvents: return "ショップ系イベントが発生しやすくなり、ショップの選択がひとつ増える";
                case LineAbility.Weatherproof: return "天候不調イベントが発生すると逆にプラス効果が着く。ただし悪いイベントが起きやすくなる";
                case LineAbility.BigBoard: return "盤面が一行一列増える";
                case LineAbility.OxygenExchange: return "1分ごとのショップに、酸素と引き換えに目標クレジットの割合分のCrへ変換する項目が増える";
                case LineAbility.Dividend: return "一分毎に所持Crの割合分貰える。ただし、ショップの金額が増える";
                case LineAbility.Rewind: return "一分前まで時を巻き戻せる。それ以降起きるイベントは同じ";
                default: return "";
            }
        }
    }
}

using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 1つのデータ (スロット) の GameState が持つ通算。どれも脱出しても減らない。
    /// 生涯統計 (Profile.Stats) には、この値の「前回集計してから増えた分」だけを足す (LifetimeTally)。
    /// </summary>
    public sealed class SlotCounters
    {
        public long Escapes;
        public long Taps;
        public double PartsProduced;
        public double ProductsShipped;
        public long OrnamentsFound;
        public long BoostActivations;

        public static SlotCounters Of(GameState s) => new SlotCounters
        {
            Escapes = s.EscapeCount,
            Taps = s.TotalTaps,
            PartsProduced = s.TotalPartsProduced,
            ProductsShipped = s.ShippedProductsAllTime,
            // 装飾品は手放せない (外しても手持ちに戻り、脱出でも持ち越す) ので、持っている数 = そのデータで見つけた数
            OrnamentsFound = Ornaments.TotalOwned(s),
            BoostActivations = s.BoostActivations
        };

        public SlotCounters Clone() => (SlotCounters)MemberwiseClone();
    }

    /// <summary>生涯統計 (全スロットの通算。データを消しても減らない)。</summary>
    public sealed class LifetimeStats
    {
        /// <summary>総脱出回数。</summary>
        public long Escapes;
        /// <summary>累計タップ (鉱脈の手掘り。GameState.TotalTaps と同じ数え方)。</summary>
        public long Taps;
        /// <summary>累計の部品生産数。</summary>
        public double PartsProduced;
        /// <summary>累計の製品出荷数。</summary>
        public double ProductsShipped;
        /// <summary>装飾品の発見総数。</summary>
        public long OrnamentsFound;
        /// <summary>ごほうびゲージの発動回数。</summary>
        public long BoostActivations;
        /// <summary>到達した最高の惑星 (0 始まりの惑星番号)。</summary>
        public int MaxPlanet;
    }

    /// <summary>
    /// 全スロット共通のプロフィール: 解放した実績と生涯統計 (保存は Unity 側の profile.json)。
    /// 中間目標 (惑星ごとの Milestones) とは別物で、データを消しても実績は残る。
    /// </summary>
    public sealed class Profile
    {
        /// <summary>セーブスロットの数 (スロット番号は 1 始まり)。</summary>
        public const int SlotCount = 3;

        /// <summary>解放した実績: 実績の Id → 解放した日時 (Unix 秒)。知らない Id (新しい版の実績) も消さずに持つ。</summary>
        public readonly Dictionary<string, long> Unlocked = new Dictionary<string, long>();
        public readonly LifetimeStats Stats = new LifetimeStats();
        /// <summary>最後に遊んだスロット (表示用。0 = まだ無い)。</summary>
        public int LastSlot;
        /// <summary>スロット → 前回生涯統計に集計した時点のそのスロットの通算 (二重に数えないための基準)。</summary>
        public readonly Dictionary<int, SlotCounters> Tallied = new Dictionary<int, SlotCounters>();

        public bool IsUnlocked(string id) => id != null && Unlocked.ContainsKey(id);

        public static bool IsValidSlot(int slot) => slot >= 1 && slot <= SlotCount;
    }

    /// <summary>
    /// 生涯統計の集計。スロットの通算は「そのスロットで前回集計した値」を Profile に覚えておき、増えた分だけを足す。
    /// 何度ロードしても・同じ状態で何度呼んでも二重に数えない。
    /// スロットの通算が前回より小さい (そのスロットで最初から始め直した・1世代前のセーブから再開した) ときは、
    /// その時点を新しい基準にする (減った分は引かない。そこから増えた分をまた数える)。
    /// </summary>
    public static class LifetimeTally
    {
        /// <summary>スロット slot の状態 s を生涯統計に反映する。範囲外のスロット・s が null なら何もしない。</summary>
        public static void Sync(Profile p, int slot, GameState s)
        {
            if (p == null || s == null || !Profile.IsValidSlot(slot)) return;
            var now = SlotCounters.Of(s);
            p.Tallied.TryGetValue(slot, out var last);
            last ??= new SlotCounters();
            var st = p.Stats;
            st.Escapes += Gain(now.Escapes, last.Escapes);
            st.Taps += Gain(now.Taps, last.Taps);
            st.PartsProduced += Gain(now.PartsProduced, last.PartsProduced);
            st.ProductsShipped += Gain(now.ProductsShipped, last.ProductsShipped);
            st.OrnamentsFound += Gain(now.OrnamentsFound, last.OrnamentsFound);
            st.BoostActivations += Gain(now.BoostActivations, last.BoostActivations);
            st.MaxPlanet = Math.Max(st.MaxPlanet, s.PlanetIndex);
            p.Tallied[slot] = now;
        }

        /// <summary>
        /// スロットを消した・そのスロットで最初から始めたとき: 基準を忘れる (次の Sync は 0 から数える)。
        /// 生涯統計と実績はそのまま残る。
        /// </summary>
        public static void ForgetSlot(Profile p, int slot)
        {
            if (p == null) return;
            p.Tallied.Remove(slot);
        }

        private static long Gain(long now, long last) => Math.Max(0, now - last);
        private static double Gain(double now, double last) => Math.Max(0, now - last);
    }
}

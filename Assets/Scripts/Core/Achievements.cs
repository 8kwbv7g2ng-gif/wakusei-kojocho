using System;
using System.Collections.Generic;
using System.Globalization;

namespace WakuseiKojocho.Core
{
    /// <summary>実績1件の定義 (表示の文言と、解放の条件)。</summary>
    public sealed class Achievement
    {
        /// <summary>保存 (profile.json) に残る Id。変えると解放済みが外れるので変えない。</summary>
        public readonly string Id;
        public readonly string Name;
        /// <summary>条件文。未解放でも見せる (隠し実績は作らない = 目標として見えるようにする)。</summary>
        public readonly string Condition;
        /// <summary>この値に届いたら解放 (Value >= Target)。</summary>
        public readonly double Target;
        /// <summary>true: 遊んでいるデータ (スロット) の状態で判定する。タイトル画面では進み具合が分からない。</summary>
        public readonly bool PerSlot;
        /// <summary>進み具合の見出し (例: 「累計タップ」)。null なら進み具合は出さない (1回で済む条件)。</summary>
        public readonly string Measure;
        public readonly string Unit;
        internal readonly Func<Profile, GameState, double> Value;
        /// <summary>数の見せ方 (惑星番号・工場の広さ)。null なら「1,000 / 10,000 回 (あと 9,000 回)」の形。</summary>
        internal readonly Func<double, string> Format;

        internal Achievement(string id, string name, string condition, double target, bool perSlot,
            Func<Profile, GameState, double> value, string measure = null, string unit = "", Func<double, string> format = null)
        {
            Id = id; Name = name; Condition = condition; Target = target; PerSlot = perSlot;
            Value = value; Measure = measure; Unit = unit; Format = format;
        }
    }

    /// <summary>
    /// 実績 (全スロット共通・プロフィール単位)。判定はここ (純粋な関数) で、Unity 側は知らせと表示だけ。
    /// 生涯統計で判定するもの (タップ・脱出・出荷など) と、遊んでいるデータの状態で判定するもの
    /// (工場の広さ・開拓ツリー・組立機・エピックの装飾品) がある。どちらも一度解放したら、データを消しても残る。
    /// 中間目標 (惑星ごとの Milestones) とは別物。プラットフォームの実績 (Steam など) とはまだ繋いでいない。
    /// </summary>
    public static class Achievements
    {
        public const string FirstEscape = "first_escape";
        public const string ReachPlanet3 = "reach_planet_3";
        public const string ReachPlanet5 = "reach_planet_5";
        public const string Taps1K = "taps_1k";
        public const string Taps10K = "taps_10k";
        public const string Taps100K = "taps_100k";
        public const string FirstOrnament = "first_ornament";
        public const string EpicOrnament = "epic_ornament";
        public const string Ornaments10 = "ornaments_10";
        public const string FrontierComplete = "frontier_complete";
        public const string Escapes5 = "escapes_5";
        public const string Parts10K = "parts_10k";
        public const string Products10K = "products_10k";
        public const string GridMax = "grid_max";
        public const string AssemblerUnlocked = "assembler_unlocked";
        public const string FirstBoost = "first_boost";

        private static string PlanetLabel(double v) => $"惑星{Math.Floor(v):0}";
        private static string GridLabel(double v) => $"{Math.Floor(v):0}×{Math.Floor(v):0}";

        private static double ReachedPlanet(Profile p, GameState s) => Math.Max(p.Stats.MaxPlanet, s != null ? s.PlanetIndex : 0);

        /// <summary>初期の16件 (表示もこの順)。</summary>
        public static readonly IReadOnlyList<Achievement> All = new[]
        {
            new Achievement(FirstEscape, "はじめての脱出",
                $"惑星0 ({PlanetSetup.DisplayName(0)}) で船を完成させて脱出する",
                1, false, (p, s) => p.Stats.Escapes),
            new Achievement(ReachPlanet3, "惑星3に到達",
                $"惑星3 ({PlanetSetup.DisplayName(3)}) にたどり着く",
                3, false, ReachedPlanet, "到達した惑星", "", PlanetLabel),
            new Achievement(ReachPlanet5, "惑星5に到達",
                $"惑星5 ({PlanetSetup.DisplayName(5)}) にたどり着く",
                5, false, ReachedPlanet, "到達した惑星", "", PlanetLabel),
            new Achievement(Taps1K, "累計タップ 1,000回",
                "鉱脈のタップ (手掘り) を全データの通算で 1,000 回",
                1000, false, (p, s) => p.Stats.Taps, "累計タップ", "回"),
            new Achievement(Taps10K, "累計タップ 10,000回",
                "鉱脈のタップ (手掘り) を全データの通算で 10,000 回",
                10000, false, (p, s) => p.Stats.Taps, "累計タップ", "回"),
            new Achievement(Taps100K, "累計タップ 100,000回",
                "鉱脈のタップ (手掘り) を全データの通算で 100,000 回",
                100000, false, (p, s) => p.Stats.Taps, "累計タップ", "回"),
            new Achievement(FirstOrnament, "装飾品を初めて見つける",
                "装飾品を1個見つける (タップ・出荷・長い留守のあとにまれに見つかる)",
                1, false, (p, s) => p.Stats.OrnamentsFound),
            new Achievement(EpicOrnament, "エピックの装飾品を見つける",
                "いちばん珍しい「エピック」の装飾品を1個見つける (遊んでいるデータで判定)",
                1, true, (p, s) => Ornaments.HasRarity(s, OrnamentRarity.Epic) ? 1 : 0),
            new Achievement(Ornaments10, "装飾品を10個集める",
                "装飾品を全データの通算で 10 個見つける",
                10, false, (p, s) => p.Stats.OrnamentsFound, "見つけた装飾品", "個"),
            new Achievement(FrontierComplete, "開拓ツリーを買い切る",
                "開拓ツリーの項目をすべて最大まで買う (1つのデータで)",
                FrontierTree.TotalLevels, true, (p, s) => FrontierTree.LevelsBought(s), "開拓ツリー", "段"),
            new Achievement(Escapes5, "脱出を合計5回",
                "脱出を全データの通算で 5 回",
                5, false, (p, s) => p.Stats.Escapes, "脱出", "回"),
            new Achievement(Parts10K, "部品を累計10,000個生産",
                "部品 (鉄板など) を全データの通算で 10,000 個作る",
                10000, false, (p, s) => p.Stats.PartsProduced, "作った部品", "個"),
            new Achievement(Products10K, "製品を累計10,000個出荷",
                "製品 (船の部品を含む) を全データの通算で 10,000 個出荷する",
                10000, false, (p, s) => p.Stats.ProductsShipped, "出荷した製品", "個"),
            new Achievement(GridMax, "工場を最大まで広げる",
                $"工場を {FactorySim.GridSizeLimit}×{FactorySim.GridSizeLimit} まで広げる (遊んでいるデータで判定)",
                FactorySim.GridSizeLimit, true, (p, s) => s.GridSize, "工場の広さ", "", GridLabel),
            new Achievement(AssemblerUnlocked, "組立機を解放する",
                $"部品を {Count(FactorySim.AssemblerUnlockParts)} 個作って組立機を解放する (遊んでいるデータで判定)",
                FactorySim.AssemblerUnlockParts, true, (p, s) => s.TotalPartsProduced, "このデータの部品", "個"),
            new Achievement(FirstBoost, "ごほうびゲージを初めて発動する",
                "ごほうびゲージを満タンにして発動する",
                1, false, (p, s) => p.Stats.BoostActivations),
        };

        public static Achievement Find(string id)
        {
            foreach (var a in All) if (a.Id == id) return a;
            return null;
        }

        /// <summary>
        /// いまの値。データの状態で判定する実績で s が null (タイトル画面) なら null (分からない)。
        /// </summary>
        public static double? Current(Achievement a, Profile p, GameState s)
        {
            if (a == null || p == null) return null;
            if (a.PerSlot && s == null) return null;
            return a.Value(p, s);
        }

        /// <summary>条件を満たしているか (解放済みかどうかは見ない)。</summary>
        public static bool IsMet(Achievement a, Profile p, GameState s)
        {
            var v = Current(a, p, s);
            return v.HasValue && v.Value >= a.Target - 1e-9;
        }

        /// <summary>まだ解放していなくて、いま条件を満たしている実績 (表示の順)。何も変えない。</summary>
        public static List<Achievement> NewlyReached(Profile p, GameState s)
        {
            var list = new List<Achievement>();
            if (p == null) return list;
            foreach (var a in All)
                if (!p.IsUnlocked(a.Id) && IsMet(a, p, s)) list.Add(a);
            return list;
        }

        /// <summary>NewlyReached を解放済みにして (日時 = nowUnix) 返す。一度解放したものは二度と返さない。</summary>
        public static List<Achievement> Unlock(Profile p, GameState s, long nowUnix)
        {
            var list = NewlyReached(p, s);
            foreach (var a in list) p.Unlocked[a.Id] = nowUnix;
            return list;
        }

        /// <summary>
        /// 遊んでいるスロットの状態を生涯統計に反映してから (LifetimeTally.Sync)、新しく解放された実績を返す。
        /// 本編で定期的に呼ぶ入口。
        /// </summary>
        public static List<Achievement> Check(Profile p, int slot, GameState s, long nowUnix)
        {
            LifetimeTally.Sync(p, slot, s);
            return Unlock(p, s, nowUnix);
        }

        /// <summary>解放した数 (この版の実績のうち)。</summary>
        public static int UnlockedCount(Profile p)
        {
            int n = 0;
            if (p == null) return n;
            foreach (var a in All) if (p.IsUnlocked(a.Id)) n++;
            return n;
        }

        /// <summary>
        /// 進み具合の一行 (例: 「累計タップ 320 / 1,000 回 (あと 680 回)」)。1回で済む条件と、
        /// 分からないとき (タイトル画面でのデータごとの実績) は空。
        /// </summary>
        public static string ProgressText(Achievement a, Profile p, GameState s)
        {
            if (a == null || a.Measure == null) return "";
            var v = Current(a, p, s);
            if (!v.HasValue) return "";
            double cur = Math.Max(0, Math.Min(a.Target, v.Value));
            if (a.Format != null) return $"{a.Measure} {a.Format(cur)} / {a.Format(a.Target)}";
            string unit = a.Unit.Length > 0 ? " " + a.Unit : "";
            double left = a.Target - Math.Floor(cur);
            return $"{a.Measure} {Count(cur)} / {Count(a.Target)}{unit} (あと {Count(left)}{unit})";
        }

        /// <summary>解放のバナー: 「実績を解放：「◯◯」」。同時に3件以上なら2件まで名前を出して「ほかN件」。</summary>
        public static string BannerText(IReadOnlyList<Achievement> unlocked)
        {
            if (unlocked == null || unlocked.Count == 0) return "";
            var sb = new System.Text.StringBuilder("実績を解放：");
            for (int i = 0; i < unlocked.Count && i < 2; i++) sb.Append('「').Append(unlocked[i].Name).Append('」');
            if (unlocked.Count > 2) sb.Append($" ほか{unlocked.Count - 2}件");
            return sb.ToString();
        }

        /// <summary>
        /// 生涯統計の一覧 (実績パネルの見出しの下)。全データの通算で、データを消しても減らない。
        /// 例: 「脱出 3 回 ・ 累計タップ 1,234 回 ・ … ・ 最高到達 惑星2 ヴォルカン」
        /// </summary>
        public static string StatsText(Profile p)
        {
            var st = p != null ? p.Stats : new LifetimeStats();
            return $"脱出 {Count(st.Escapes)} 回 ・ 累計タップ {Count(st.Taps)} 回 ・ 作った部品 {Count(st.PartsProduced)} 個 ・ "
                + $"出荷した製品 {Count(st.ProductsShipped)} 個 ・ 見つけた装飾品 {Count(st.OrnamentsFound)} 個 ・ "
                + $"ごほうびゲージ {Count(st.BoostActivations)} 回 ・ 最高到達 {SlotSummary.PlanetLabel(st.MaxPlanet)}";
        }

        /// <summary>「1,000」の形 (端数は切り捨て)。端末の言語設定に左右されないよう区切りは常にカンマ。</summary>
        internal static string Count(double v) => Math.Floor(Math.Max(0, v)).ToString("#,0", CultureInfo.InvariantCulture);
    }
}

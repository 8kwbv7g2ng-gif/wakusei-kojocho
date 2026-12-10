using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>
    /// 惑星ごとの小さな目標 (中間目標) の1つ。進み具合は Progress (現在値, 目標値) で測る。
    /// </summary>
    public sealed class Milestone
    {
        public readonly string Id;
        /// <summary>一覧に出す名前 (例: 「組立機の解放」)。</summary>
        public readonly string Title;
        /// <summary>残りの数え方 (例: 「個」「%」「回」)。</summary>
        public readonly string Unit;
        /// <summary>達成したときにもらえる星のかけら。</summary>
        public readonly int StarReward;
        /// <summary>残りが何の数かを添える言葉 (例: 「部品」→「部品あと 123 個」)。題名で分かるときは空。</summary>
        public readonly string Measure;
        private readonly Func<GameState, (double current, double target)> _progress;

        public Milestone(string id, string title, string unit, int starReward, Func<GameState, (double, double)> progress, string measure = "")
        {
            Id = id; Title = title; Unit = unit; StarReward = starReward; _progress = progress; Measure = measure ?? "";
        }

        public (double current, double target) Progress(GameState s) => _progress(s);
        public bool IsReached(GameState s) { var (c, t) = _progress(s); return c >= t; }
    }

    /// <summary>
    /// 中間目標 (2026-12-08、第7弾レビュー 2-1)。必要数・レート・価格は変えずに、
    /// 最初の1日に「進んでいる手応え」を見せるための小さな目標を惑星ごとに置く (惑星0は7つ、惑星1以降も7つ)。
    /// 達成はその惑星で一度だけ (GameState.MilestonesDone。脱出で空になり、次の惑星の目標に切り替わる)。
    /// 報酬の星のかけらは惑星0の全目標で14個 (タップの 0.2% の抽選とは別枠で直接渡す)。
    /// 5〜30時間の空白を埋める目標 (製品2,600個・完成度5%/10%) は後から足したもので、既存の目標の条件・報酬は変えていない。
    /// </summary>
    public static class Milestones
    {
        public const string AssemblerUnlock = "assembler_unlock";
        public const string FirstShipPart = "first_ship_part";
        public const string FirstExclusivePart = "first_exclusive_part";
        public const string Products100 = "products_100";
        public const string OresUnlock = "ores_unlock";
        public const string Ship25 = "ship_25";
        public const string Products2600 = "products_2600";
        public const string Ship5 = "ship_5";
        public const string Ship10 = "ship_10";

        /// <summary>「製品を出荷」の目標数。</summary>
        public const double ProductsTarget = 100;
        /// <summary>
        /// 「製品をたくさん出荷」の目標数 (惑星0の5〜30時間の空白を埋める)。指示の仮の値は 5,000 個だったが、
        /// balance_sim の標準プレイヤーでは 25.5h で完成度10% (24.4h) と重なるため、5〜10時間おきになる 2,600 個 (14.9h) にした。
        /// </summary>
        public const double ProductsManyTarget = 2600;
        /// <summary>
        /// 「鉱石の解放」の目標の種類数。フェーズ2でグリッド拡張 (6×6 に 2万 Cr) の代わりにした。
        /// 惑星0は 6種 (5回目の解放が 2万 Cr で、旧グリッド6×6 と同じ額)。2つ目以降の惑星は最初から解放済みの数 +1。
        /// </summary>
        public static int OreTarget(int planet) =>
            planet == 0 ? 6 : Math.Min(OreUnlock.Order.Length, OreUnlock.PreUnlocked(planet) + 1);
        /// <summary>「船の完成度」の目標 (%)。</summary>
        public const double ShipPercentTarget = 25;

        // 「組立機の解放まで あと 123 個」では何の数か分からなかったので「部品あと」と添える (第9弾レビュー)
        private static readonly Milestone MAssembler = new Milestone(AssemblerUnlock, "組立機の解放", "個", 2,
            s => (s.TotalPartsProduced, FactorySim.AssemblerUnlockParts), measure: "部品");
        private static readonly Milestone MFirstShip = new Milestone(FirstShipPart, "船の部品の初出荷", "個", 1,
            s => (s.ShippedRocketParts + s.ShippedHullPanels, 1));
        private static readonly Milestone MFirstExclusive = new Milestone(FirstExclusivePart, "惑星専用部品の初出荷", "個", 2,
            s => (s.ShippedColdHullPanels + s.ShippedHeatRocketParts, 1));
        private static readonly Milestone MProducts0 = new Milestone(Products100, "製品100個の出荷", "個", 2,
            s => (s.TotalShippedProducts, ProductsTarget));
        private static readonly Milestone MProducts = new Milestone(Products100, "製品100個の出荷", "個", 1,
            s => (s.TotalShippedProducts, ProductsTarget));
        private static readonly Milestone MOres = new Milestone(OresUnlock, "新しい鉱石の解放", "種", 2,
            s => (s.OresUnlocked >= OreTarget(s.PlanetIndex) ? 1 : 0, 1));
        private static readonly Milestone MShip25 = new Milestone(Ship25, "船の完成度25%", "%", 3,
            s => (FactorySim.DevelopmentRate(s) * 100.0, ShipPercentTarget));
        // ---- 5〜30時間の空白を埋める目標 (後から追加) ----
        private static readonly Milestone MProductsMany = new Milestone(Products2600, "製品2,600個の出荷", "個", 2,
            s => (s.TotalShippedProducts, ProductsManyTarget));
        private static readonly Milestone MShip5 = new Milestone(Ship5, "船の完成度5%", "%", 1,
            s => (FactorySim.DevelopmentRate(s) * 100.0, 5));
        private static readonly Milestone MShip10 = new Milestone(Ship10, "船の完成度10%", "%", 2,
            s => (FactorySim.DevelopmentRate(s) * 100.0, 10));

        /// <summary>
        /// 惑星0: 組立機の解放 → 6×6 → 船の部品の初出荷 → 製品100個 → 製品2,600個 → 完成度10% → 完成度25% (報酬 計14)。
        /// 並びは balance_sim の標準プレイヤーで届く順 (0.4h / 4.7h / 4.8h / 5.1h / 14.9h / 24.4h / 30.7h)。
        /// </summary>
        private static readonly IReadOnlyList<Milestone> Planet0 = new[] { MAssembler, MOres, MFirstShip, MProducts0, MProductsMany, MShip10, MShip25 };
        /// <summary>
        /// 惑星1以降: 組立機は解放済みなので、代わりに惑星専用部品の初出荷を置く (元の5つで報酬 計9)。
        /// 惑星1以降には必ず専用部品がある (PlanetSetup.ExclusiveHullPart / ExclusiveRocketPart)。
        /// 空白を埋めるため完成度5%・10%を25%の前に足す (報酬 計12)。標準プレイヤーでの時刻:
        /// 惑星1 0.3h(製品100) / 6.2h(5%) / 11.0h(専用部品) / 12.3h(10%) / 20.7h(25%)、惑星2 0.8 / 6.8 / 11.2 / 18.0h、惑星3 0.4 / 5.3 / 7.3 / 13.6h。
        /// </summary>
        private static readonly IReadOnlyList<Milestone> Later = new[] { MOres, MFirstShip, MFirstExclusive, MProducts, MShip5, MShip10, MShip25 };

        /// <summary>その惑星の目標 (表示順 = だいたい達成する順)。</summary>
        public static IReadOnlyList<Milestone> For(int planetIndex) => planetIndex <= 0 ? Planet0 : Later;

        public static bool IsDone(GameState s, Milestone m) => s.MilestonesDone.Contains(m.Id);

        /// <summary>まだ達成していない最初の目標 (全部済みなら null)。</summary>
        public static Milestone Next(GameState s)
        {
            foreach (var m in For(s.PlanetIndex)) if (!IsDone(s, m)) return m;
            return null;
        }

        public static int DoneCount(GameState s)
        {
            int n = 0;
            foreach (var m in For(s.PlanetIndex)) if (IsDone(s, m)) n++;
            return n;
        }

        /// <summary>
        /// 新しく届いた目標を達成済みにし、星のかけらを渡す。新しく達成した目標を返す (無ければ空)。
        /// 表示順に関係なく、届いたものから達成する。達成済みの目標は二度と報酬を出さない。
        /// </summary>
        public static List<Milestone> CheckAndReward(GameState s)
        {
            var reached = new List<Milestone>();
            foreach (var m in For(s.PlanetIndex))
            {
                if (IsDone(s, m) || !m.IsReached(s)) continue;
                s.MilestonesDone.Add(m.Id);
                s.StarFragments += m.StarReward;
                reached.Add(m);
            }
            return reached;
        }

        /// <summary>その惑星の目標の報酬の合計。</summary>
        public static int TotalReward(int planetIndex)
        {
            int n = 0;
            foreach (var m in For(planetIndex)) n += m.StarReward;
            return n;
        }

        /// <summary>残りの量 (切り上げ。届いていれば 0)。</summary>
        public static double Remaining(GameState s, Milestone m)
        {
            var (c, t) = m.Progress(s);
            return Math.Max(0, Math.Ceiling(t - c));
        }

        /// <summary>
        /// 次の目標の一行 (例: 「目標 1/7: 組立機の解放まで 部品あと 123 個  ★2」)。全部済みなら完了の一行。
        /// 鉱石の解放は買い物なので、足りない間は次の解放までのクレジット、買えるようになったら買う場所を出す。
        /// </summary>
        public static string NextLine(GameState s)
        {
            var list = For(s.PlanetIndex);
            var m = Next(s);
            if (m == null) return $"この惑星の目標 {list.Count}/{list.Count} 達成！";
            int index = 0;
            for (int i = 0; i < list.Count; i++) if (list[i] == m) index = i;
            if (m.Id == OresUnlock)
            {
                // 買い物なので、足りない間は次の解放までのクレジット、買えるなら買う場所を出す
                int target = OreTarget(s.PlanetIndex);
                var next = OreUnlock.Next(s);
                double lack = next == null ? 0 : Math.Ceiling(OreUnlock.NextCost(s) - s.Credits);
                string where = lack > 0 ? $"次の解放まで あと {NumFormat.Jp(lack)} Cr" : "アップグレードから";
                return $"目標 {index + 1}/{list.Count}: 鉱石を{target}種まで解放 ({where})  ★{m.StarReward}";
            }
            string rest = m.Unit == "%" ? $"{NumFormat.Jp(Remaining(s, m))}%" : $"{NumFormat.Jp(Remaining(s, m))} {m.Unit}";
            return $"目標 {index + 1}/{list.Count}: {m.Title}まで {m.Measure}あと {rest}  ★{m.StarReward}";
        }
    }

    /// <summary>
    /// 初めてそれが関係する瞬間に一度だけ出す短い案内 (その場ヒント。第7弾レビュー 2-2)。
    /// 判定だけを持ち、表示済みは GameState.SeenHints に残す (同じセーブでは二度と出ない)。
    /// 最初の装飾品の案内は装飾品の側 (GameState.OrnamentHintShown) で別に持つ。
    /// </summary>
    public static class OneTimeHints
    {
        public const string GaugeFull = "gauge_full";
        public const string StockPiling = "stock_piling";
        public const string FirstEscape = "first_escape";

        /// <summary>「在庫が溜まった」とみなす在庫数 (自動売却の残量の選択肢の最大と同じ)。在庫に上限は無いので、この数を目安にする。</summary>
        public const double StockPileThreshold = 1000;

        public static readonly IReadOnlyDictionary<string, string> Lines = new Dictionary<string, string>
        {
            { GaugeFull, "ごほうびゲージが満タン！右の「★ ごほうび」を押すと、動いている設備の1マスが5分間 2倍になる。" },
            { StockPiling, "在庫が溜まってきた。左の資源の「自動」を押すと、残量を残して余りを自動で売ってくれる。" },
            { FirstEscape, "脱出おめでとう！手に入れた開拓データは「アップグレード」の「開拓ツリー」のタブで恒久強化に使える。" },
        };

        public static bool Seen(GameState s, string id) => s.SeenHints.Contains(id);

        /// <summary>在庫が溜まっている資源があるか (製品は出荷されるので除く)。</summary>
        public static bool IsStockPiling(GameState s)
        {
            foreach (var kv in s.Inventory)
            {
                if (ResourceCatalog.All[kv.Key].Tier == ResourceTier.Product) continue;
                if (kv.Value >= StockPileThreshold) return true;
            }
            return false;
        }

        /// <summary>
        /// いま出すべき案内を1つ返し、表示済みにする (無ければ null)。
        /// 自動売却をすでに使っている人には「在庫」の案内は要らないので、黙って表示済みにする。
        /// </summary>
        public static string TakeDue(GameState s)
        {
            if (!Seen(s, StockPiling) && s.AutoSellKeep.Count > 0) s.SeenHints.Add(StockPiling);
            if (!Seen(s, FirstEscape) && s.PlanetIndex >= 1)
            {
                s.SeenHints.Add(FirstEscape);
                return FirstEscape;
            }
            if (!Seen(s, GaugeFull) && PlayBoost.GaugeFull(s))
            {
                s.SeenHints.Add(GaugeFull);
                return GaugeFull;
            }
            if (!Seen(s, StockPiling) && IsStockPiling(s))
            {
                s.SeenHints.Add(StockPiling);
                return StockPiling;
            }
            return null;
        }
    }
}

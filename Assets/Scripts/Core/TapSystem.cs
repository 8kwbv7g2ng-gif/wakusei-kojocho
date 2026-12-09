using System;

namespace WakuseiKojocho.Core
{
    public struct TapResult
    {
        public double Amount;
        public bool IsCritical;
        public bool GotStarFragment;
        /// <summary>このタップで見つけた装飾品 (無ければ null)。</summary>
        public Ornament? FoundOrnament;
    }

    /// <summary>
    /// 手動タップの仕組み。インフレしにくい要素を優先する:
    /// クリティカル (確率で跳ねる), マルチタップ (段階解放), 星のかけら (手動限定のレア素材)。
    /// フェーズ1: 自動化 (採掘機) を主力にし、タップは序盤の補助に位置づけ直したため、コンボは廃止した。
    /// </summary>
    public static class TapSystem
    {
        public const double CritChance = 0.05;
        public const double CritMultiplier = 10.0;
        public const double StarChance = 0.002; // 手動タップ限定の本当のレア (毎秒5タップで1時間に約36個)
        /// <summary>タップ強化 1段あたりのタップ量 (フェーズ1で +1 → +0.5)。</summary>
        public const double TapPowerPerLevel = 0.5;

        /// <summary>ゲーム内の抽選に使う共有の乱数 (テストは各関数に Random を渡して差し替える)。</summary>
        internal static readonly Random Rng = new Random();

        /// <summary>ピッケル強化の価格 (急カーブ。以前のタップ強化と同じ式)。</summary>
        public static double TapPowerCost(int level) => Math.Floor(30 * Math.Pow(3.0, level));

        // ---- ピッケル (フェーズ2) ----
        // タップ強化をピッケルに置き換えた: TapPowerLevel がピッケルの段階。1回の採掘量は従来のタップ強化と同じ式
        // (1 + 0.5 x 段階)、加えて振る速さ (ボタンを押しっぱなしにしたときの回数) が上がる。最終段階はドリル
        /// <summary>ピッケルの最終段階 (ドリル)。</summary>
        public const int PickaxeMaxLevel = 6;
        /// <summary>段階ごとの名前 (Lv0..6)。</summary>
        public static readonly string[] PickaxeNames =
            { "石のピッケル", "銅のピッケル", "鉄のピッケル", "鋼のピッケル", "チタンのピッケル", "合金のピッケル", "ドリル" };
        /// <summary>Lv0 の振る速さ (回/秒)。標準プレイヤーの連打の速さ (balance_sim.py の TAPS_PER_SEC) と同じ。</summary>
        public const double PickaxeBaseSwings = 2.0;
        /// <summary>1段ごとの振る速さの上がり幅 (回/秒)。</summary>
        public const double PickaxeSwingStep = 0.25;

        public static int PickaxeLevel(GameState s) => Math.Min(Math.Max(0, s.TapPowerLevel), PickaxeMaxLevel);
        public static string PickaxeName(int level) => PickaxeNames[Math.Min(Math.Max(0, level), PickaxeMaxLevel)];
        /// <summary>押しっぱなしで振る速さ (回/秒)。ドリルは 3.5 回/秒。</summary>
        public static double PickaxeSwingsPerSecond(int level) => PickaxeBaseSwings + PickaxeSwingStep * Math.Min(Math.Max(0, level), PickaxeMaxLevel);
        /// <summary>
        /// ピッケルのボタンの長押しの刻み (純粋ロジック)。押した瞬間に 1 回振り、そのあとは毎秒 PickaxeSwingsPerSecond 回。
        /// 連打は押すたびに 1 回 (ただし前の一振りから最短間隔 MinMashInterval は空ける: 指2本の高速連打で倍速にならないように)。
        /// </summary>
        public sealed class PickaxeSwing
        {
            /// <summary>連打の最短間隔 (秒)。長押しの間隔の半分なら、連打のほうが少し速く気持ちいい。</summary>
            public const double MinMashFactor = 0.5;
            private double _sinceSwing = 999;
            private double _holdAcc;
            private bool _held;

            /// <summary>押した。振るなら true。</summary>
            public bool Press(int level)
            {
                _held = true;
                _holdAcc = 0;
                double interval = 1.0 / PickaxeSwingsPerSecond(level);
                if (_sinceSwing < interval * MinMashFactor) return false;
                _sinceSwing = 0;
                return true;
            }

            public void Release() => _held = false;

            /// <summary>時間を進める。押しっぱなしの間に振る回数を返す。</summary>
            public int Tick(int level, double dt)
            {
                _sinceSwing += dt;
                if (!_held) return 0;
                double interval = 1.0 / PickaxeSwingsPerSecond(level);
                _holdAcc += dt;
                int n = 0;
                while (_holdAcc >= interval && n < 8)
                {
                    _holdAcc -= interval;
                    n++;
                }
                if (n > 0) _sinceSwing = 0;
                return n;
            }
        }

        public static bool CanUpgradePickaxe(GameState s) => s.TapPowerLevel < PickaxeMaxLevel;

        /// <summary>ピッケルを1段強化する (最終段階ならできない)。</summary>
        public static bool TryUpgradePickaxe(GameState s)
        {
            if (!CanUpgradePickaxe(s)) return false;
            double cost = TapPowerCost(s.TapPowerLevel);
            if (s.Credits < cost) return false;
            s.Credits -= cost;
            s.TapPowerLevel++;
            return true;
        }
        /// <summary>マルチタップの解放に必要な累計タップ数 (段階)。</summary>
        public static long MultiTapRequirement(int level) => level switch
        {
            0 => 0, 1 => 500, 2 => 2500, 3 => 10000, 4 => 40000, _ => long.MaxValue
        };
        public static double MultiTapCost(int level) => Math.Floor(250 * Math.Pow(6.0, level));

        public static int MultiTapCount(GameState s) => 1 + s.MultiTapLevel; // 最大 x5

        // 星のかけらの強化 (アップグレード画面)。効果の式はここだけに置き、画面の説明もここから作る
        public const string StarRateKey = "star_rate";
        public const string StarCritKey = "star_crit";
        public const string StarProductionKey = "star_production";
        /// <summary>星のかけら率アップ Lv での、鉱脈タップ1回で星のかけらが出る確率 (1段ごとに +50%)。</summary>
        public static double StarChanceAt(int level) => StarChance * (1 + 0.5 * level);
        /// <summary>クリティカル強化 Lv での、クリティカルの倍率 (1段ごとに +20%)。</summary>
        public static double CritMultiplierAt(int level) => CritMultiplier * (1 + 0.2 * level);
        /// <summary>全体生産アップの1段ごとの全設備の生産 (+6%)。FactorySim.GlobalBoost が使う。</summary>
        public const double StarProductionPerLevel = 0.06;

        public static int StarLevel(GameState s, string key) => s.StarUpgrades.TryGetValue(key, out var lv) ? lv : 0;

        public static double TapPower(GameState s)
        {
            double power = 1 + TapPowerPerLevel * PickaxeLevel(s); // 直線的な伸び (インフレ防止)
            if (s.FrontierUpgrades.TryGetValue("tap_drill", out var lv)) power *= 1 + 0.25 * lv;
            return power;
        }

        /// <summary>原料をタップで採掘する。鉱脈マスのタップが基本形。rng を省くと共有の乱数を使う。</summary>
        public static TapResult TapMine(GameState s, ResourceId raw, Random rng = null)
        {
            rng ??= Rng;
            var def = ResourceCatalog.All[raw];
            if (def.Tier != ResourceTier.Raw) throw new ArgumentException("TapMine only works for raw resources.");

            s.TotalTaps++;
            if (!s.ManualCounts.ContainsKey(raw)) s.ManualCounts[raw] = 0;
            s.ManualCounts[raw]++;

            bool crit = rng.NextDouble() < CritChance;
            bool star = rng.NextDouble() < StarChanceAt(StarLevel(s, StarRateKey));

            double amount = TapPower(s) * MultiTapCount(s);
            if (crit) amount *= CritMultiplierAt(StarLevel(s, StarCritKey));
            s.Add(raw, amount);
            if (star) s.StarFragments += 1;
            var ornament = OrnamentDrops.RollTap(s, rng); // 装飾品のレアドロップ (星のかけらの隣で抽選)

            return new TapResult
            {
                Amount = amount,
                IsCritical = crit,
                GotStarFragment = star,
                FoundOrnament = ornament
            };
        }

        /// <summary>
        /// 設備マスのタップ (選択・手伝い・整備) 1回ぶんの抽選。装飾品のレアドロップだけを引く
        /// (鉱脈タップは TapMine の中で引く)。見つけた品を返す (無ければ null)。
        /// </summary>
        public static Ornament? TapFacility(GameState s, Random rng = null) => OrnamentDrops.RollTap(s, rng ?? Rng);
    }

    /// <summary>オフライン進行 (上限は基本11時間。開拓ツリー「留守番」で1段ごとに +2時間)。</summary>
    public static class OfflineProgress
    {
        public sealed class Report
        {
            public double SecondsApplied;
            /// <summary>実際に離れていた秒数 (上限で切る前)。SecondsApplied より長ければ、その差の間は工場が止まっていた。</summary>
            public double AwaySeconds;
            /// <summary>オフライン進行の上限 (秒。そのときの開拓ツリー込み)。</summary>
            public double CapSeconds;
            /// <summary>船の完成度 (0..1) の不在前と不在後。</summary>
            public double DevelopmentBefore;
            public double DevelopmentAfter;
            public double CreditsEarned;
            /// <summary>不在中に生産された量 (資源ごと)。</summary>
            public System.Collections.Generic.Dictionary<ResourceId, double> Produced =
                new System.Collections.Generic.Dictionary<ResourceId, double>();
            /// <summary>整備のおかげで余分に生産できた推定量 (資源ごと)。</summary>
            // 整備の寄与: 船の部品 (ロケット部品+船体パネル+惑星専用部品) の生産差分 (反実仮想との差引き、マイナスも含む)
            public double MaintenanceShipParts;
            // 整備なし比 (%)。反実仮想側の船部品生産が 0 のときは 0
            public double MaintenanceShipPercent;
            public double RocketShipped;
            public double HullShipped;
            /// <summary>惑星専用部品の出荷数 (耐寒船体パネル・耐熱ロケット部品)。</summary>
            public double ColdHullShipped;
            public double HeatRocketShipped;
            /// <summary>長い不在 (8時間以上) から戻ったときに見つけた装飾品 (無ければ null)。</summary>
            public Ornament? FoundOrnament;
            /// <summary>不在中の自動出荷で見つけた装飾品 (無ければ空)。</summary>
            public System.Collections.Generic.List<Ornament> ShipOrnaments = new System.Collections.Generic.List<Ornament>();
        }

        /// <summary>不在ぶんを進める。8時間以上の不在なら装飾品の抽選もする (rng を省くと共有の乱数)。</summary>
        public static Report Apply(GameState s, double awaySeconds, Random rng = null)
        {
            double cap = FrontierTree.OfflineCapSeconds(s);
            double applied = Math.Min(Math.Max(awaySeconds, 0), cap);
            var report = new Report
            {
                SecondsApplied = applied,
                AwaySeconds = Math.Max(awaySeconds, 0),
                CapSeconds = cap,
                DevelopmentBefore = FactorySim.DevelopmentRate(s)
            };
            double creditsBefore = s.Credits;
            double rocketBefore = s.ShippedRocketParts;
            double hullBefore = s.ShippedHullPanels;
            double coldHullBefore = s.ShippedColdHullPanels;
            double heatRocketBefore = s.ShippedHeatRocketParts;
            const double step = 60.0; // 1分刻み (実時間)。効率は Tick 側の offlineMode で設備ごとに掛かる

            // 「整備の寄与分」は反実仮想で測る: 整備を全部切った複製でも同じ時間を回し、
            // 生産量の差を寄与とする (止まっている設備や配分の奪い合いを誤って数えない)
            var counterfactual = s.Clone();
            foreach (var kv in counterfactual.Facilities) kv.Value.MaintainedSecondsLeft = 0;
            var cfProduced = new System.Collections.Generic.Dictionary<ResourceId, double>();

            rng ??= TapSystem.Rng;
            int pendingBefore = s.PendingShipDrops.Count;
            double remaining = applied;
            while (remaining > 0)
            {
                double dt = Math.Min(step, remaining);
                FactorySim.Tick(s, dt, offlineMode: true, report.Produced, rng);
                FactorySim.Tick(counterfactual, dt, offlineMode: true, cfProduced);
                remaining -= dt;
            }
            // 寄与は船の部品だけを、段階またぎの合算やプラス分だけの切り取りなしで差引きする
            double ShipOf(System.Collections.Generic.Dictionary<ResourceId, double> d)
            {
                double sum = 0;
                foreach (var kv in d) if (FactorySim.IsShipPart(kv.Key)) sum += kv.Value;
                return sum;
            }
            double shipActual = ShipOf(report.Produced);
            double shipCf = ShipOf(cfProduced);
            report.MaintenanceShipParts = shipActual - shipCf;
            report.MaintenanceShipPercent = shipCf > 0 ? (shipActual - shipCf) / shipCf * 100.0 : 0;
            report.CreditsEarned = s.Credits - creditsBefore;
            report.RocketShipped = s.ShippedRocketParts - rocketBefore;
            report.HullShipped = s.ShippedHullPanels - hullBefore;
            report.ColdHullShipped = s.ShippedColdHullPanels - coldHullBefore;
            report.HeatRocketShipped = s.ShippedHeatRocketParts - heatRocketBefore;
            report.DevelopmentAfter = FactorySim.DevelopmentRate(s);
            // 抽選は不在の実時間で判定する (オフライン上限で切られた後の秒数ではない)
            // 不在中の出荷で見つけた分はレポートで知らせる (UI のバナーには回さない)
            for (int i = pendingBefore; i < s.PendingShipDrops.Count; i++) report.ShipOrnaments.Add(s.PendingShipDrops[i]);
            s.PendingShipDrops.RemoveRange(pendingBefore, s.PendingShipDrops.Count - pendingBefore);
            report.FoundOrnament = OrnamentDrops.RollOffline(s, awaySeconds, rng);
            return report;
        }
    }

    /// <summary>大きな数の表示 (英語圏 K/M/B/T と 日本語 万/億/兆 の両対応)。</summary>
    public static class NumFormat
    {
        private static readonly string[] EnSuffix = { "", "K", "M", "B", "T", "Qa", "Qi", "Sx", "Sp" };
        private static readonly string[] JpSuffix = { "", "万", "億", "兆", "京", "垓" };

        public static string En(double v)
        {
            if (v < 1000) return Math.Floor(v).ToString("0");
            int tier = (int)(Math.Log10(v) / 3);
            tier = Math.Min(tier, EnSuffix.Length - 1);
            double scaled = v / Math.Pow(1000, tier);
            return scaled.ToString("0.00") + EnSuffix[tier];
        }

        public static string Jp(double v)
        {
            if (v < 10000) return Math.Floor(v).ToString("0");
            int tier = (int)(Math.Log10(v) / 4);
            tier = Math.Min(tier, JpSuffix.Length - 1);
            double scaled = v / Math.Pow(10000, tier);
            return scaled.ToString("0.00") + JpSuffix[tier];
        }
    }
}

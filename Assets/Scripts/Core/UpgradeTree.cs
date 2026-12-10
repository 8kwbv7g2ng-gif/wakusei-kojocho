using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>ツリーの路線 (画面では路線ごとに色を分ける)。</summary>
    public enum TreeLine
    {
        Tap,        // タップ路線: ピッケル・マルチタップ・クリティカル・星のかけら
        Automation, // 自動化路線: 全体生産・採掘機の増速
        Grid,       // グリッドマス拡張路線: 鉱石の解放 (採掘場が広がる)
        Bonus,      // ボーナス増加路線: ごほうびゲージ・整備・留守中の効率
        Logistics,  // 収集・物流路線: 出荷ポート・収取場所・ベルト輸送
    }

    /// <summary>ノードの価格の通貨。</summary>
    public enum TreeCurrency { Credits, Stars }

    /// <summary>ノードの状態 (画面の色)。</summary>
    public enum TreeNodeState
    {
        Owned,        // 購入済み (段のあるノードは最大まで)
        Available,    // 購入可能 (前提を満たし、お金も足りる)
        TooExpensive, // 資金不足 (前提は満たしている。条件 (累計タップ・部品数) が足りないときもここ)
        Locked,       // ロック中 (前提のノードが未購入)
    }

    /// <summary>アップグレードツリーのノード。</summary>
    public sealed class TreeNode
    {
        public string Id;
        public string Name;
        public TreeLine Line;
        /// <summary>画面の並び (列・行)。列は全路線を通した通し番号、行は上から。</summary>
        public int Col, Row;
        /// <summary>段の上限。1 は買い切り、int.MaxValue は上限なし。</summary>
        public int MaxLevel = 1;
        /// <summary>惑星ごと (脱出で消える) か。false は次の惑星へ持ち越す。</summary>
        public bool PerPlanet;
        public TreeCurrency Currency = TreeCurrency.Credits;
        /// <summary>前提: このノードを買うには、ここに挙げたノードをその段まで買っていること。</summary>
        public (string Id, int Level)[] Requires = Array.Empty<(string, int)>();

        internal Func<GameState, int> GetLevel;
        internal Func<GameState, int, double> CostAt;      // lv → lv+1 の価格
        internal Func<GameState, bool> Apply;              // 代金を払って1段上げる (足りなければ false)
        internal Func<GameState, string> UnmetCondition;   // 前提ノード以外の条件が足りないときの説明 (足りていれば null)
        internal Func<GameState, int, string> EffectText;  // 段 lv の効果の説明 (「いま → 次」に使う)

        public bool Repeatable => MaxLevel > 1;
    }

    /// <summary>
    /// アップグレードのツリー (第4弾)。以前のアップグレードの一覧 (リスト) をすべてノードに移した。
    /// - 以前からあるアップグレードは、段数をこれまでどおり GameState の欄 (TapPowerLevel・MultiTapLevel・OresUnlocked・
    ///   PortLevel・BeltTransport・StarUpgrades) に持ち、ノードはそれを読む。セーブの持ち方が変わらないので、
    ///   買った効果が移行で消えることはない (旧 → 新の対応は <see cref="Nodes"/> と docs/design.md)
    /// - 第4弾で足したノード (採掘機の増速・ボーナス・収取場所の拡張) は GameState.PlanetTree に持つ (セーブ版11)
    /// - 前提: 前提のノードを買うと次が買えるようになる。前提を満たさない段を以前に買っていたら、そのノードは購入済みのまま
    /// 開拓ツリー (FrontierTree、開拓データで買う恒久強化) は別物。ここには入れない。
    /// </summary>
    public static class UpgradeTree
    {
        // ---- 第4弾で足したノードの効果量 (Tools/balance_sim.py の TREE_NEW と一致させること) ----
        /// <summary>採掘機の増速: 採掘機 (原料) の生産 +10%/段。</summary>
        public const double MinerRatePerLevel = 0.10;
        /// <summary>ごほうびゲージの加速: たまる速さ +25%/段 (満タンまで 20分 → 16分 → 13分20秒)。</summary>
        public const double GaugeSpeedPerLevel = 0.25;
        /// <summary>整備の質: 整備した設備の留守中の効率 +5%/段 (75% → 80% → 85%)。</summary>
        public const double MaintainedPerLevel = 0.05;
        /// <summary>留守番の工夫: 留守中の基本効率 +5% (50% → 55%。整備した設備も同じだけ上がる)。</summary>
        public const double OfflinePerLevel = 0.05;
        /// <summary>収取場所の拡張: 上限 +15分ぶん/段 (30分 → 45分 → 60分)。</summary>
        public const double StockCapSecondsPerLevel = 900;

        private static int Planet(GameState s, string id) => s.PlanetTree.TryGetValue(id, out var lv) ? lv : 0;

        private static Func<GameState, bool> BuyPlanetNode(string id, Func<GameState, double> cost)
            => s =>
            {
                double c = cost(s);
                if (s.Credits < c) return false;
                s.Credits -= c;
                s.PlanetTree[id] = Planet(s, id) + 1;
                return true;
            };

        public static readonly IReadOnlyList<TreeNode> Nodes = Build();

        private static IReadOnlyList<TreeNode> Build()
        {
            var list = new List<TreeNode>();

            // ======== タップ路線 (列 0〜2。持ち越し: 以前どおり脱出しても残る) ========
            for (int k = 1; k <= TapSystem.PickaxeMaxLevel; k++)
            {
                int lv = k;
                list.Add(new TreeNode
                {
                    Id = $"tap_pickaxe_{lv}", Name = TapSystem.PickaxeName(lv), Line = TreeLine.Tap, Col = 0, Row = lv - 1,
                    Requires = lv == 1 ? Array.Empty<(string, int)>() : new[] { ($"tap_pickaxe_{lv - 1}", 1) },
                    GetLevel = s => s.TapPowerLevel >= lv ? 1 : 0,
                    CostAt = (s, _) => TapSystem.TapPowerCost(lv - 1),
                    Apply = s => s.TapPowerLevel == lv - 1 && TapSystem.TryUpgradePickaxe(s),
                    EffectText = (s, _) =>
                        $"ピッケルを「{TapSystem.PickaxeName(lv)}」に。1振り {NumFormat.Jp(1 + TapSystem.TapPowerPerLevel * (lv - 1))} → {NumFormat.Jp(1 + TapSystem.TapPowerPerLevel * lv)} 個、" +
                        $"毎秒 {TapSystem.PickaxeSwingsPerSecond(lv - 1):0.##} → {TapSystem.PickaxeSwingsPerSecond(lv):0.##} 回",
                });
            }
            for (int k = 1; k <= 4; k++)
            {
                int lv = k;
                list.Add(new TreeNode
                {
                    Id = $"tap_multi_{lv}", Name = $"マルチタップ x{lv + 1}", Line = TreeLine.Tap, Col = 1, Row = lv,
                    Requires = lv == 1 ? new[] { ("tap_pickaxe_1", 1) } : new[] { ($"tap_multi_{lv - 1}", 1) },
                    GetLevel = s => s.MultiTapLevel >= lv ? 1 : 0,
                    CostAt = (s, _) => TapSystem.MultiTapCost(lv - 1),
                    UnmetCondition = s => s.TotalTaps >= TapSystem.MultiTapRequirement(lv)
                        ? null : $"累計タップ {NumFormat.Jp(s.TotalTaps)}/{NumFormat.Jp(TapSystem.MultiTapRequirement(lv))}",
                    Apply = s =>
                    {
                        double cost = TapSystem.MultiTapCost(lv - 1);
                        if (s.MultiTapLevel != lv - 1 || s.TotalTaps < TapSystem.MultiTapRequirement(lv) || s.Credits < cost) return false;
                        s.Credits -= cost;
                        s.MultiTapLevel = lv;
                        return true;
                    },
                    EffectText = (s, _) => $"1回のタップで鉱脈を {lv} → {lv + 1} 回掘る",
                });
            }
            list.Add(StarNode(TapSystem.StarRateKey, "星のかけら率アップ", 3, TreeLine.Tap, 2, 1, ("tap_pickaxe_1", 1),
                lv => $"鉱脈タップで星のかけらが出る確率 {TapSystem.StarChanceAt(lv) * 100:0.##}% → {TapSystem.StarChanceAt(lv + 1) * 100:0.##}%"));
            list.Add(StarNode(TapSystem.StarCritKey, "クリティカル強化", 5, TreeLine.Tap, 2, 2, ("tap_pickaxe_2", 1),
                lv => $"クリティカルの倍率 x{TapSystem.CritMultiplierAt(lv):0.#} → x{TapSystem.CritMultiplierAt(lv + 1):0.#}"));

            // ======== 自動化路線 (列 3〜4) ========
            list.Add(StarNode(TapSystem.StarProductionKey, "全体生産アップ", 8, TreeLine.Automation, 3, 0, null,
                lv => $"全設備の生産 +{TapSystem.StarProductionPerLevel * lv * 100:0}% → +{TapSystem.StarProductionPerLevel * (lv + 1) * 100:0}%"));
            AddPlanetChain(list, "auto_miner", "採掘機の増速", TreeLine.Automation, 4, 0, new[] { 2000.0, 12000.0 }, null,
                lv => $"採掘機の生産 +{MinerRatePerLevel * lv * 100:0}% → +{MinerRatePerLevel * (lv + 1) * 100:0}%");

            // ======== グリッドマス拡張路線 (列 5。惑星ごと: 鉱石の解放は惑星の初期値から) ========
            for (int k = 1; k < OreUnlock.Order.Length; k++)
            {
                int i = k; // OresUnlocked が i+1 以上なら購入済み (Order[i] の解放)
                var ore = OreUnlock.Order[i];
                list.Add(new TreeNode
                {
                    Id = $"grid_ore_{i}", Name = $"{ResourceCatalog.All[ore].Name}の解放", Line = TreeLine.Grid, Col = 5, Row = i - 1, PerPlanet = true,
                    Requires = i == 1 ? Array.Empty<(string, int)>() : new[] { ($"grid_ore_{i - 1}", 1) },
                    GetLevel = s => s.OresUnlocked >= i + 1 ? 1 : 0,
                    CostAt = (s, _) => OreUnlock.Costs[i - 1],
                    Apply = s => s.OresUnlocked == i && OreUnlock.TryUnlockNext(s),
                    EffectText = (s, _) =>
                    {
                        int size = Board.FieldSize(i), next = Board.FieldSize(i + 1);
                        return $"採掘場が {size}×{size} → {next}×{next} に広がり、外周に{ResourceCatalog.All[ore].Name}の鉱脈が {OreUnlock.VeinsPerUnlock} つ出る";
                    },
                });
            }

            // ======== ボーナス増加路線 (列 6〜7。惑星ごと) ========
            AddPlanetChain(list, "bonus_gauge", "ごほうびゲージ加速", TreeLine.Bonus, 6, 0, new[] { 1500.0, 9000.0 }, null,
                lv => $"ごほうびゲージが満タンになるまで {GaugeMinutes(lv)} → {GaugeMinutes(lv + 1)}");
            AddPlanetChain(list, "bonus_maintain", "整備の質", TreeLine.Bonus, 7, 1, new[] { 4000.0, 20000.0 }, ("bonus_gauge_1", 1),
                lv => $"整備した設備の留守中の効率 +{MaintainedPerLevel * lv * 100:0}% → +{MaintainedPerLevel * (lv + 1) * 100:0}%");
            AddPlanetChain(list, "bonus_offline", "留守番の工夫", TreeLine.Bonus, 6, 2, new[] { 15000.0 }, ("bonus_maintain_1", 1),
                lv => $"留守中の効率 +{OfflinePerLevel * lv * 100:0}% → +{OfflinePerLevel * (lv + 1) * 100:0}% (整備した設備も)");

            // ======== 収集・物流路線 (列 8〜9。惑星ごと) ========
            list.Add(new TreeNode
            {
                Id = "logi_port", Name = "出荷ポートの強化", Line = TreeLine.Logistics, Col = 8, Row = 0, PerPlanet = true, MaxLevel = int.MaxValue,
                GetLevel = s => s.PortLevel,
                CostAt = (s, lv) => FactorySim.PortUpgradeCost(lv),
                Apply = FactorySim.TryUpgradePort,
                EffectText = (s, lv) => $"出荷 毎秒 {0.5 * (lv + 1):0.##} → {0.5 * (lv + 2):0.##} 個",
            });
            list.Add(new TreeNode
            {
                Id = "logi_belt", Name = "ベルト輸送", Line = TreeLine.Logistics, Col = 8, Row = 1, PerPlanet = true,
                Requires = new[] { ("logi_port", 1) },
                GetLevel = s => s.BeltTransport ? 1 : 0,
                CostAt = (s, _) => Belts.UnlockCost,
                UnmetCondition = s => s.TotalPartsProduced >= Belts.RequiredParts
                    ? null : $"部品の累計生産 {NumFormat.Jp(s.TotalPartsProduced)}/{NumFormat.Jp(Belts.RequiredParts)}",
                Apply = Belts.TryUnlock,
                EffectText = (s, _) => "精錬・加工・組立のステージにベルトを置ける。外周につないだベルトの隣の設備は、作った物が自動で在庫に入る",
            });
            AddPlanetChain(list, "logi_stock", "収取場所の拡張", TreeLine.Logistics, 9, 1, new[] { 2500.0, 10000.0 }, ("logi_port", 1),
                lv => $"収取場所の上限 {StockMinutes(lv)}分 → {StockMinutes(lv + 1)}分ぶん");

            return list;
        }

        private static string GaugeMinutes(int lv)
        {
            double sec = PlayBoost.GaugeFullSeconds / (1 + GaugeSpeedPerLevel * lv);
            int m = (int)(sec / 60), r = (int)Math.Round(sec - m * 60);
            return r == 0 ? $"{m}分" : $"{m}分{r}秒";
        }

        private static int StockMinutes(int lv) => (int)Math.Round((Collection.CapSeconds + StockCapSecondsPerLevel * lv) / 60);

        private static TreeNode StarNode(string key, string name, double baseCost, TreeLine line, int col, int row,
            (string, int)? requires, Func<int, string> effect)
            => new TreeNode
            {
                Id = "star_" + key.Replace("star_", ""), Name = name, Line = line, Col = col, Row = row,
                MaxLevel = int.MaxValue, Currency = TreeCurrency.Stars,
                Requires = requires.HasValue ? new[] { requires.Value } : Array.Empty<(string, int)>(),
                GetLevel = s => TapSystem.StarLevel(s, key),
                CostAt = (s, lv) => baseCost * Math.Pow(2, lv),
                Apply = s =>
                {
                    int lv = TapSystem.StarLevel(s, key);
                    double cost = baseCost * Math.Pow(2, lv);
                    if (s.StarFragments < cost) return false;
                    s.StarFragments -= cost;
                    s.StarUpgrades[key] = lv + 1;
                    return true;
                },
                EffectText = (s, lv) => effect(lv),
            };

        /// <summary>第4弾で足した、惑星ごとの段付きノード (段ごとに1ノード、縦に並ぶ)。</summary>
        private static void AddPlanetChain(List<TreeNode> list, string idPrefix, string name, TreeLine line, int col, int row,
            double[] costs, (string, int)? requires, Func<int, string> effect)
        {
            for (int k = 1; k <= costs.Length; k++)
            {
                int lv = k;
                string id = $"{idPrefix}_{lv}";
                double cost = costs[lv - 1];
                var req = lv == 1
                    ? (requires.HasValue ? new[] { requires.Value } : Array.Empty<(string, int)>())
                    : new[] { ($"{idPrefix}_{lv - 1}", 1) };
                list.Add(new TreeNode
                {
                    Id = id, Name = costs.Length > 1 ? $"{name} {Roman(lv)}" : name, Line = line, Col = col, Row = row + lv - 1, PerPlanet = true,
                    Requires = req,
                    GetLevel = s => Planet(s, id) > 0 ? 1 : 0,
                    CostAt = (s, _) => cost,
                    Apply = BuyPlanetNode(id, _ => cost),
                    EffectText = (s, _) => effect(lv - 1),
                });
            }
        }

        private static string Roman(int n) => n switch { 1 => "I", 2 => "II", 3 => "III", 4 => "IV", _ => n.ToString() };

        public static TreeNode Find(string id)
        {
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }

        /// <summary>そのノードを何段買ったか (買い切りは 0/1)。</summary>
        public static int Level(GameState s, TreeNode n) => s == null || n == null ? 0 : Math.Max(0, n.GetLevel(s));
        public static int Level(GameState s, string id) => Level(s, Find(id));

        public static bool IsMaxed(GameState s, TreeNode n) => Level(s, n) >= n.MaxLevel;

        /// <summary>前提のノードを全部買っているか。以前に買った段があるノードは、前提が欠けていても買えたものとして扱う。</summary>
        public static bool PrerequisitesMet(GameState s, TreeNode n)
        {
            if (Level(s, n) > 0) return true;
            foreach (var (id, lv) in n.Requires)
                if (Level(s, id) < lv) return false;
            return true;
        }

        /// <summary>前提ノード以外の条件 (累計タップ・部品の累計生産) が足りないときの説明。足りていれば null。</summary>
        public static string UnmetCondition(GameState s, TreeNode n) => n.UnmetCondition?.Invoke(s);

        /// <summary>次の段の価格。最大なら -1。</summary>
        public static double NextCost(GameState s, TreeNode n) => IsMaxed(s, n) ? -1 : n.CostAt(s, Level(s, n));

        /// <summary>払える通貨の量。</summary>
        public static double Funds(GameState s, TreeNode n) => n.Currency == TreeCurrency.Stars ? s.StarFragments : s.Credits;

        public static TreeNodeState StateOf(GameState s, TreeNode n)
        {
            if (IsMaxed(s, n)) return TreeNodeState.Owned;
            if (!PrerequisitesMet(s, n)) return TreeNodeState.Locked;
            if (UnmetCondition(s, n) != null || Funds(s, n) < NextCost(s, n)) return TreeNodeState.TooExpensive;
            return TreeNodeState.Available;
        }

        /// <summary>1段買う。前提・条件・代金が足りなければ何もせず false。</summary>
        public static bool TryBuy(GameState s, string id)
        {
            var n = Find(id);
            if (s == null || n == null || StateOf(s, n) != TreeNodeState.Available) return false;
            return n.Apply(s);
        }

        /// <summary>効果の説明 (いまの段 → 次の段)。最大なら いまの段の説明。</summary>
        public static string EffectText(GameState s, TreeNode n) => n.EffectText(s, Math.Min(Level(s, n), n.MaxLevel - 1));

        /// <summary>前提の説明 (未購入のものだけ。無ければ空)。</summary>
        public static string MissingRequirementsText(GameState s, TreeNode n)
        {
            var parts = new List<string>();
            foreach (var (id, lv) in n.Requires)
            {
                if (Level(s, id) >= lv) continue;
                var r = Find(id);
                parts.Add(r.Repeatable ? $"{r.Name} Lv{lv}" : r.Name);
            }
            return string.Join("・", parts);
        }

        /// <summary>そのノードが先に買えるようにするノード (画面の線)。</summary>
        public static IEnumerable<TreeNode> Parents(TreeNode n)
        {
            foreach (var (id, _) in n.Requires)
            {
                var p = Find(id);
                if (p != null) yield return p;
            }
        }

        /// <summary>路線の名前。</summary>
        public static string LineName(TreeLine line) => line switch
        {
            TreeLine.Tap => "タップ",
            TreeLine.Automation => "自動化",
            TreeLine.Grid => "グリッド拡張",
            TreeLine.Bonus => "ボーナス",
            TreeLine.Logistics => "収集・物流",
            _ => line.ToString(),
        };

        /// <summary>
        /// セーブの移行 (版10以前 → 11)。以前のアップグレードの段はこれまでの欄のまま対応するノードが読むので、変換は要らない。
        /// 手で書き換えたセーブなどで段が負なら 0 にする (上限を超えた段は効果を減らさないよう、そのまま残す)。
        /// </summary>
        internal static void NormalizeLegacyLevels(GameState s)
        {
            s.TapPowerLevel = Math.Max(0, s.TapPowerLevel);
            s.MultiTapLevel = Math.Max(0, s.MultiTapLevel);
            s.PortLevel = Math.Max(0, s.PortLevel);
            s.OresUnlocked = Math.Min(Math.Max(1, s.OresUnlocked), OreUnlock.Order.Length);
            foreach (var key in new List<string>(s.StarUpgrades.Keys))
                if (s.StarUpgrades[key] < 0) s.StarUpgrades[key] = 0;
        }

        // ---- 第4弾で足したノードの効果 (効果の参照はここを通す) ----

        public static int PlanetLevels(GameState s, string idPrefix)
        {
            int n = 0;
            foreach (var kv in s.PlanetTree)
                if (kv.Value > 0 && kv.Key.StartsWith(idPrefix + "_", StringComparison.Ordinal)) n++;
            return n;
        }

        /// <summary>採掘機 (原料) の生産の倍率。</summary>
        public static double MinerRateMultiplier(GameState s) => 1.0 + MinerRatePerLevel * PlanetLevels(s, "auto_miner");

        /// <summary>ごほうびゲージのたまる速さの倍率。</summary>
        public static double GaugeSpeed(GameState s) => 1.0 + GaugeSpeedPerLevel * PlanetLevels(s, "bonus_gauge");

        /// <summary>留守中の基本効率 (開拓ツリー「自律制御」+ 留守番の工夫)。</summary>
        public static double OfflineBaseEfficiency(GameState s)
            => FrontierTree.OfflineBaseEfficiency(s) + OfflinePerLevel * PlanetLevels(s, "bonus_offline");

        /// <summary>整備した設備の留守中の効率 (基本 +25% + 整備の質。オンラインの 1.0 を超えない)。</summary>
        public static double MaintainedEfficiency(GameState s)
            => Math.Min(1.0, OfflineBaseEfficiency(s) + 0.25 + MaintainedPerLevel * PlanetLevels(s, "bonus_maintain"));

        /// <summary>収取場所の上限の秒数 (30分 + 収取場所の拡張)。</summary>
        public static double StockCapSeconds(GameState s)
            => Collection.CapSeconds + StockCapSecondsPerLevel * PlanetLevels(s, "logi_stock");
    }
}

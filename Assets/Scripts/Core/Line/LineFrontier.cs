using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>開拓ツリーの分類 (マップの区域: 左 立ち上げ・下 ライン・右 船と稼ぎ・上 イベント。Issue #87)。</summary>
    public enum LineFrontierGroup { Launch, Line, Ship, Event }

    /// <summary>
    /// マップのノードの見え方 (Issue #87 のモックの5つの状態 + データ不足)。
    /// 買った = 上げきった。前提待ち = 前のノードをまだ買っていない (名前は見える)。まだ見えない = その前も買っていない (「？」)。
    /// 追加予定 = まだ効き目が無い (買えない。ショップの品ぞろえ・レア・天候などの仕組みが入ったら開ける)。
    /// </summary>
    public enum LineFrontierLook { Bought, CanBuy, Poor, Waiting, Hidden, Planned }

    /// <summary>開拓ツリーのノード1つ。値段は段ごと (Costs[lv]) か、くり返し (BaseCost × Growth^lv)。</summary>
    public sealed class LineFrontierNode
    {
        public string Id;
        public string Name;
        public LineFrontierGroup Group;
        /// <summary>マップの位置 (開拓本部が 0,0。右が +X、下が +Y)。</summary>
        public int X, Y;
        /// <summary>前提のノード (これを1段買うと買える)。null なら開拓本部からすぐ。</summary>
        public string Requires;
        /// <summary>追加予定 (効き目がまだ無いので買えない)。</summary>
        public bool Planned;
        public int MaxLevel = 1;
        /// <summary>段ごとの値段 (開拓データ)。null ならくり返しの値段 (BaseCost × Growth^段)。</summary>
        public double[] Costs;
        public double BaseCost;
        public double Growth = 1;
        /// <summary>画面のアイコン (UiIcons の名前)。</summary>
        public string Icon;
        /// <summary>何が良くなるか (1行)。</summary>
        public string Summary;
        /// <summary>効き目の行の見出し (「始めのお金」など)。</summary>
        public string EffectLabel;
        /// <summary>段 lv のときの効き目の値 (「85 Cr」など)。</summary>
        public Func<int, string> EffectValue;
        public bool BuyOnce => MaxLevel == 1;
    }

    /// <summary>
    /// 開拓ツリー (Issue #77): 脱出・酸素切れでもらう開拓データで買う、惑星をまたいで残る強化。
    /// Issue #87 でマップにした: 開拓本部から4つの区域へ伸び、前のノードを1段買うと次が買える。
    /// 留守のノード (自律制御・留守番) は留守中の進行と一緒に無くした (Issue #91。買ってあった分のデータは読み込みで返す <see cref="Refund"/>)。
    /// Design の見直し案の新しいノード (酸素タンク・非常用ボンベ・ショップの品ぞろえ・レア探知機・気象シールド) は、
    /// ノードの中身が未承認なので「追加予定」で置くだけ (買えない)。
    /// 惑星ごとのスキルツリー (LineTree・クレジット) とは別で、脱出しても消えない。「はじめから」で消える (セーブごと消すので)。
    /// 旧核の開拓ツリー (FrontierTree) とは別。新核の経済・マージに合わせて作り直した (Issue #77 のコメント)。
    ///
    /// 2周目から船の目標 (Cr) が大きく伸びる (ShipNeed。工場を持っていくので)。開拓ツリーの「船体設計の最適化」で少し縮む。
    /// 値を変えたら Tools/line_sim.py も合わせる。
    /// </summary>
    public static class LineFrontier
    {
        // ---- ノードの Id ----
        public const string Credits = "fr_credits";
        public const string Discount = "fr_discount";
        /// <summary>無くしたノード (Issue #91)。セーブに残っていたら、その段の値段の合計を開拓データで返す。</summary>
        public const string AwayRate = "fr_away_rate";
        public const string AwayCap = "fr_away_cap";
        public static readonly IReadOnlyDictionary<string, double[]> Removed = new Dictionary<string, double[]>
        {
            { AwayRate, new[] { 3.0, 6, 10 } },
            { AwayCap, new[] { 3.0, 7 } },
        };
        // 追加予定 (買えない)
        public const string OxygenTank = "fr_oxygen_tank";
        public const string Cylinder = "fr_cylinder";
        public const string ShopStock = "fr_shop_stock";
        public const string RareFinder = "fr_rare_finder";
        public const string WeatherShield = "fr_weather_shield";
        public const string Speed = "fr_speed";
        public const string Sale = "fr_sale";
        public const string Hull = "fr_hull";
        public const string Slot = "fr_slot";

        // ---- 効き目 ----
        public const double CreditsPerLevel = 50;       // 着陸資金: 始めのお金 +50 Cr / 段
        public const double DiscountPerLevel = 0.05;    // 調達の伝手: 設備の値段 −5% / 段
        public const double SpeedPerLevel = 0.05;       // 生産ライン高速化: 全工程の速さ +5% / 段
        public const double SalePerLevel = 0.05;        // 出荷の値上げ: 売値 +5% / 段
        public const double HullPerLevel = 0.96;        // 船体設計の最適化: 船の目標 ×0.96 / 段
        public const int SlotBonusPerLevel = 1;         // 増設の設計図: 1工程に置ける台数 +1

        // ---- 2周目からの船の目標 ----
        /// <summary>1周 (4つの惑星) ごとに船の目標をいくつ増やすか。工場を持っていくので大きく: 2周目 ×8、3周目 ×15 (3周目は試算していない)。</summary>
        public const double LapStep = 7.0;

        public static readonly IReadOnlyList<LineFrontierNode> Nodes = new[]
        {
            // ---- 立ち上げ (左) ----
            new LineFrontierNode
            {
                Id = Credits, Name = "着陸資金", Group = LineFrontierGroup.Launch, X = -1, Y = 0, MaxLevel = 3, Costs = new[] { 1.0, 3, 6 },
                Icon = "credits", Summary = "惑星に着いたときのお金が増える", EffectLabel = "始めのお金",
                EffectValue = lv => $"{StartCreditsAt(lv):0} Cr"
            },
            new LineFrontierNode
            {
                Id = Discount, Name = "調達の伝手", Group = LineFrontierGroup.Launch, X = -2, Y = 0, Requires = Credits, MaxLevel = 3, Costs = new[] { 3.0, 6, 10 },
                Icon = "discount", Summary = "ショップの設備の値段が下がる", EffectLabel = "設備の値段",
                EffectValue = lv => lv == 0 ? "そのまま" : $"−{DiscountPerLevel * lv * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = OxygenTank, Name = "酸素タンク", Group = LineFrontierGroup.Launch, X = -1, Y = 1, Requires = Credits, Planned = true,
                Icon = "oxygen", Summary = "酸素の量が増える (追加予定)", EffectLabel = "酸素", EffectValue = lv => "—"
            },
            new LineFrontierNode
            {
                Id = Cylinder, Name = "非常用ボンベ", Group = LineFrontierGroup.Launch, X = -2, Y = 1, Requires = OxygenTank, Planned = true,
                Icon = "cylinder", Summary = "酸素が尽きたとき、1度だけ少し戻る (追加予定)", EffectLabel = "非常用の酸素", EffectValue = lv => "—"
            },
            // ---- ライン (下) ----
            new LineFrontierNode
            {
                Id = Speed, Name = "生産ライン高速化", Group = LineFrontierGroup.Line, X = 0, Y = 1, MaxLevel = 5, Costs = new[] { 3.0, 5, 8, 12, 18 },
                Icon = "speed", Summary = "全部の工程が速くなる", EffectLabel = "全工程の速さ",
                EffectValue = lv => lv == 0 ? "そのまま" : $"+{SpeedPerLevel * lv * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = Slot, Name = "増設の設計図", Group = LineFrontierGroup.Line, X = 0, Y = 2, Requires = Speed, MaxLevel = 1, Costs = new[] { 40.0 },
                Icon = "slot", Summary = "1工程に置ける台数が増える", EffectLabel = "1工程に置ける台数",
                EffectValue = lv => lv == 0 ? "そのまま" : $"+{SlotBonusPerLevel * lv} 台"
            },
            // ---- 船と稼ぎ (右) ----
            new LineFrontierNode
            {
                Id = Sale, Name = "出荷の値上げ", Group = LineFrontierGroup.Ship, X = 1, Y = 0, MaxLevel = 3, Costs = new[] { 2.0, 4, 7 },
                Icon = "sale", Summary = "出荷品の売値が上がる", EffectLabel = "出荷品の売値",
                EffectValue = lv => lv == 0 ? "そのまま" : $"+{SalePerLevel * lv * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = Hull, Name = "船体設計の最適化", Group = LineFrontierGroup.Ship, X = 2, Y = 0, Requires = Sale, MaxLevel = 10, BaseCost = 5, Growth = 1.5,
                Icon = "hull", Summary = "船の目標 (Cr) が減る (くり返し買える)", EffectLabel = "船の目標",
                EffectValue = lv => lv == 0 ? "そのまま" : $"−{(1 - HullMultiplierAt(lv)) * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = ShopStock, Name = "ショップの品ぞろえ", Group = LineFrontierGroup.Ship, X = 1, Y = 1, Requires = Sale, Planned = true,
                Icon = "shop", Summary = "ショップのカードが増える (追加予定。Issue #84)", EffectLabel = "カードの枚数", EffectValue = lv => "—"
            },
            new LineFrontierNode
            {
                Id = RareFinder, Name = "レア探知機", Group = LineFrontierGroup.Ship, X = 2, Y = 1, Requires = ShopStock, Planned = true,
                Icon = "rare", Summary = "レア設備が出やすくなる (追加予定。Issue #88)", EffectLabel = "レアの出やすさ", EffectValue = lv => "—"
            },
            // ---- イベント (上) ----
            new LineFrontierNode
            {
                Id = WeatherShield, Name = "気象シールド", Group = LineFrontierGroup.Event, X = 0, Y = -1, Planned = true,
                Icon = "shield", Summary = "悪い天候の効き目が弱まる (追加予定。Issue #82)", EffectLabel = "天候の効き目", EffectValue = lv => "—"
            },
        };

        public static LineFrontierNode Find(string id)
        {
            if (id == null) return null;
            foreach (var n in Nodes) if (n.Id == id) return n;
            return null;
        }

        public static string GroupName(LineFrontierGroup g) => g switch
        {
            LineFrontierGroup.Launch => "立ち上げ",
            LineFrontierGroup.Line => "ライン",
            LineFrontierGroup.Ship => "船と稼ぎ",
            _ => "イベント"
        };

        /// <summary>初めて脱出したら開ける (それまでは鍵付き)。</summary>
        public static bool Unlocked(LineState s) => s != null && (s.Escapes > 0 || s.FrontierEarned > 0);

        public static int Level(LineState s, string id)
            => s != null && id != null && s.FrontierTree.TryGetValue(id, out var v) ? Math.Max(0, v) : 0;

        /// <summary>次の段の値段 (整数)。上げきっていれば -1。</summary>
        public static double NextCost(LineState s, LineFrontierNode n)
        {
            if (n == null) return -1;
            int lv = Level(s, n.Id);
            if (lv >= n.MaxLevel) return -1;
            if (n.Costs != null) return n.Costs[Math.Min(lv, n.Costs.Length - 1)];
            return Math.Round(n.BaseCost * Math.Pow(n.Growth, lv));
        }

        public static bool Maxed(LineState s, LineFrontierNode n) => n != null && Level(s, n.Id) >= n.MaxLevel;

        /// <summary>前提を満たしているか (前のノードを1段以上買った。開拓本部から直ならいつでも)。</summary>
        public static bool RequirementMet(LineState s, LineFrontierNode n)
            => n != null && (n.Requires == null || Level(s, n.Requires) >= 1);

        /// <summary>マップでの見え方。</summary>
        public static LineFrontierLook LookOf(LineState s, LineFrontierNode n)
        {
            if (n.Planned) return LineFrontierLook.Planned;
            if (Maxed(s, n)) return LineFrontierLook.Bought;
            if (!RequirementMet(s, n))
                return RequirementMet(s, Find(n.Requires)) ? LineFrontierLook.Waiting : LineFrontierLook.Hidden;
            return s.Frontier >= NextCost(s, n) - 1e-9 ? LineFrontierLook.CanBuy : LineFrontierLook.Poor;
        }

        /// <summary>見つけたノードの数 (「？」と追加予定を除く) と、買った段の合計 (見出しの「見つけた 6 / 買った段 3」)。</summary>
        public static (int found, int levels) Progress(LineState s)
        {
            int f = 0, l = 0;
            foreach (var n in Nodes)
            {
                if (n.Planned) continue;
                if (LookOf(s, n) != LineFrontierLook.Hidden) f++;
                l += Level(s, n.Id);
            }
            return (f, l);
        }

        /// <summary>無くしたノードの段の値段の合計 (Issue #91。読み込みで開拓データとして返す)。知らない Id は 0。</summary>
        public static double Refund(string id, int level)
        {
            if (id == null || level <= 0 || !Removed.TryGetValue(id, out var costs)) return 0;
            double sum = 0;
            for (int i = 0; i < Math.Min(level, costs.Length); i++) sum += costs[i];
            return sum;
        }

        public static bool CanBuy(LineState s, string id)
        {
            var n = Find(id);
            if (!Unlocked(s) || n == null || n.Planned || !RequirementMet(s, n) || Maxed(s, n)) return false;
            return s.Frontier >= NextCost(s, n) - 1e-9;
        }

        public static bool TryBuy(LineState s, string id)
        {
            if (!CanBuy(s, id)) return false;
            var n = Find(id);
            s.Frontier -= NextCost(s, n);
            s.FrontierTree[id] = Level(s, id) + 1;
            return true;
        }

        /// <summary>いま買えるノードがあるか (入口のボタンのオレンジの点)。</summary>
        public static bool AnyAffordable(LineState s)
        {
            foreach (var n in Nodes) if (CanBuy(s, n.Id)) return true;
            return false;
        }

        /// <summary>買った段の合計と、全部の段の合計 (分類ごと。見出しの「1/3段」)。</summary>
        public static (int bought, int total) GroupLevels(LineState s, LineFrontierGroup g)
        {
            int b = 0, t = 0;
            foreach (var n in Nodes)
                if (n.Group == g && !n.Planned) { b += Level(s, n.Id); t += n.MaxLevel; }
            return (b, t);
        }

        // ---- 効き目 (段 lv のときの値) ----
        public static double StartCreditsAt(int lv) => LineDefs.StartCredits + CreditsPerLevel * lv;
        public static double HullMultiplierAt(int lv) => Math.Pow(HullPerLevel, lv);

        // ---- 効き目 (この状態で。LineSim・LineShop・LineEscape が使う) ----
        public static double StartCredits(LineState s) => StartCreditsAt(Level(s, Credits));
        public static double PriceMultiplier(LineState s) => Math.Max(0.1, 1.0 - DiscountPerLevel * Level(s, Discount));
        public static double SpeedMultiplier(LineState s) => 1.0 + SpeedPerLevel * Level(s, Speed);
        public static double SaleMultiplier(LineState s) => 1.0 + SalePerLevel * Level(s, Sale);
        public static double HullMultiplier(LineState s) => HullMultiplierAt(Level(s, Hull));
        public static int SlotBonus(LineState s) => SlotBonusPerLevel * Level(s, Slot);

        /// <summary>何周目か (惑星0〜3 が 0、惑星4〜7 が 1)。</summary>
        public static int Lap(int planet) => Math.Max(0, planet) / LineLayouts.PlanetOrder.Count;

        /// <summary>周回による船の目標の倍率 (1周目 ×1、2周目 ×8)。</summary>
        public static double LapMultiplier(int planet) => 1.0 + LapStep * Lap(planet);

        /// <summary>
        /// 船の目標 (Cr) = 工場の表の目標 × 周回の倍率 × 船体設計の最適化 (整数に丸める。1以上)。
        /// 開拓ツリーで買った分は、遊んでいる途中の惑星にもすぐ効く。
        /// </summary>
        public static double ShipNeed(LineState s)
        {
            if (s == null) return 0;
            double need = ShipNeedAt(s.Layout.ShipRequirement, s.Planet, Level(s, Hull));
            double m = LineProtocols.ShipNeedMultiplier(s); // 軽量船体 (Issue #132)
            return m >= 1.0 ? need : Math.Max(1, Math.Round(need * m));
        }

        public static double ShipNeedAt(double layoutNeed, int planet, int hullLevel)
            => Math.Max(1, Math.Round(layoutNeed * LapMultiplier(planet) * HullMultiplierAt(hullLevel)));

        // ---- 画面 (詳細の「今 → 買った後」) ----
        public static string EffectNow(LineState s, LineFrontierNode n) => n.EffectValue(Level(s, n.Id));
        public static string EffectAfter(LineState s, LineFrontierNode n) => n.EffectValue(Math.Min(n.MaxLevel, Level(s, n.Id) + 1));
    }
}

using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>開拓ツリーの分類 (画面で列に分ける単位。買う順番の縛りではない)。</summary>
    public enum LineFrontierGroup { Restart, Away, Production }

    /// <summary>開拓ツリーのノード1つ。値段は段ごと (Costs[lv]) か、くり返し (BaseCost × Growth^lv)。</summary>
    public sealed class LineFrontierNode
    {
        public string Id;
        public string Name;
        public LineFrontierGroup Group;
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
    /// 開拓ツリー (Issue #77): 脱出でもらう開拓データで買う、惑星をまたいで残る強化。
    /// 惑星ごとのスキルツリー (LineTree・クレジット) とは別で、脱出しても消えない。「はじめから」で消える (セーブごと消すので)。
    /// 旧核の開拓ツリー (FrontierTree) とは別。新核の経済・マージに合わせて作り直した (Issue #77 のコメント)。
    ///
    /// 2周目から船の必要数が伸びる (ShipNeed)。開拓ツリーの「船体設計の最適化」と「生産ライン高速化」で、それを打ち消せる量にした。
    /// 値を変えたら Tools/line_sim.py も合わせる。
    /// </summary>
    public static class LineFrontier
    {
        // ---- ノードの Id ----
        public const string Credits = "fr_credits";
        public const string Discount = "fr_discount";
        public const string AwayRate = "fr_away_rate";
        public const string AwayCap = "fr_away_cap";
        public const string Speed = "fr_speed";
        public const string Sale = "fr_sale";
        public const string Hull = "fr_hull";
        public const string Slot = "fr_slot";

        // ---- 効き目 ----
        public const double CreditsPerLevel = 50;       // 着陸資金: 始めのお金 +50 Cr / 段
        public const double DiscountPerLevel = 0.05;    // 調達の伝手: 設備の値段 −5% / 段
        public const double AwayRatePerLevel = 0.10;    // 自律制御: 留守中の速さ +10% / 段 (基本 50%)
        public const double AwayCapPerLevel = 2 * 3600; // 留守番: 留守中に進む上限 +2時間 / 段 (基本 11時間)
        public const double SpeedPerLevel = 0.05;       // 生産ライン高速化: 全工程の速さ +5% / 段
        public const double SalePerLevel = 0.05;        // 出荷の値上げ: 売値 +5% / 段
        public const double HullPerLevel = 0.96;        // 船体設計の最適化: 船の必要数 ×0.96 / 段
        public const int SlotBonusPerLevel = 1;         // 増設の設計図: 1工程に置ける台数 +1

        // ---- 2周目からの船の必要数 ----
        /// <summary>1周 (4つの惑星) ごとに船の必要数を何割増やすか。2周目 ×1.5、3周目 ×2.0。</summary>
        public const double LapStep = 0.5;

        public static readonly IReadOnlyList<LineFrontierNode> Nodes = new[]
        {
            new LineFrontierNode
            {
                Id = Credits, Name = "着陸資金", Group = LineFrontierGroup.Restart, MaxLevel = 3, Costs = new[] { 100.0, 250, 600 },
                Icon = "credits", Summary = "脱出したあと、始めのお金が増える", EffectLabel = "始めのお金",
                EffectValue = lv => $"{StartCreditsAt(lv):0} Cr"
            },
            new LineFrontierNode
            {
                Id = Discount, Name = "調達の伝手", Group = LineFrontierGroup.Restart, MaxLevel = 3, Costs = new[] { 120.0, 300, 700 },
                Icon = "discount", Summary = "設備の値段が下がる", EffectLabel = "設備の値段",
                EffectValue = lv => lv == 0 ? "そのまま" : $"−{DiscountPerLevel * lv * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = AwayRate, Name = "自律制御", Group = LineFrontierGroup.Away, MaxLevel = 3, Costs = new[] { 100.0, 250, 600 },
                Icon = "away_rate", Summary = "留守のあいだ、工場が速く動く", EffectLabel = "留守中の速さ",
                EffectValue = lv => $"{AwayRateAt(lv) * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = AwayCap, Name = "留守番", Group = LineFrontierGroup.Away, MaxLevel = 2, Costs = new[] { 100.0, 300 },
                Icon = "away_cap", Summary = "留守のあいだ、長く動き続ける", EffectLabel = "留守中に進む上限",
                EffectValue = lv => LineOffline.DurationText(AwayCapAt(lv))
            },
            new LineFrontierNode
            {
                Id = Speed, Name = "生産ライン高速化", Group = LineFrontierGroup.Production, MaxLevel = 5, Costs = new[] { 120.0, 250, 450, 750, 1200 },
                Icon = "speed", Summary = "全部の工程が速くなる", EffectLabel = "全工程の速さ",
                EffectValue = lv => lv == 0 ? "そのまま" : $"+{SpeedPerLevel * lv * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = Sale, Name = "出荷の値上げ", Group = LineFrontierGroup.Production, MaxLevel = 3, Costs = new[] { 100.0, 250, 600 },
                Icon = "sale", Summary = "出荷品の売値が上がる", EffectLabel = "出荷品の売値",
                EffectValue = lv => lv == 0 ? "そのまま" : $"+{SalePerLevel * lv * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = Hull, Name = "船体設計の最適化", Group = LineFrontierGroup.Production, MaxLevel = 10, BaseCost = 300, Growth = 1.6,
                Icon = "hull", Summary = "船の完成に要る数が減る (くり返し買える)", EffectLabel = "船の必要数",
                EffectValue = lv => lv == 0 ? "そのまま" : $"−{(1 - HullMultiplierAt(lv)) * 100:0}%"
            },
            new LineFrontierNode
            {
                Id = Slot, Name = "増設の設計図", Group = LineFrontierGroup.Production, MaxLevel = 1, Costs = new[] { 5000.0 },
                Icon = "slot", Summary = "1工程に置ける台数が増える", EffectLabel = "1工程に置ける台数",
                EffectValue = lv => lv == 0 ? "そのまま" : $"+{SlotBonusPerLevel * lv} 台"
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
            LineFrontierGroup.Restart => "再出発",
            LineFrontierGroup.Away => "留守のあいだ",
            _ => "生産と船"
        };

        public static string GroupNote(LineFrontierGroup g) => g switch
        {
            LineFrontierGroup.Restart => "脱出直後を楽にする",
            LineFrontierGroup.Away => "オフライン中の進み",
            _ => "生産の速さと船の大きさ"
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

        public static bool CanBuy(LineState s, string id)
        {
            var n = Find(id);
            if (!Unlocked(s) || n == null || Maxed(s, n)) return false;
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
                if (n.Group == g) { b += Level(s, n.Id); t += n.MaxLevel; }
            return (b, t);
        }

        // ---- 効き目 (段 lv のときの値) ----
        public static double StartCreditsAt(int lv) => LineDefs.StartCredits + CreditsPerLevel * lv;
        public static double AwayRateAt(int lv) => Math.Min(1.0, LineOffline.BaseEfficiency + AwayRatePerLevel * lv);
        public static double AwayCapAt(int lv) => LineOffline.BaseCapSeconds + AwayCapPerLevel * lv;
        public static double HullMultiplierAt(int lv) => Math.Pow(HullPerLevel, lv);

        // ---- 効き目 (この状態で。LineSim・LineShop・LineOffline・LineEscape が使う) ----
        public static double StartCredits(LineState s) => StartCreditsAt(Level(s, Credits));
        public static double PriceMultiplier(LineState s) => Math.Max(0.1, 1.0 - DiscountPerLevel * Level(s, Discount));
        public static double AwayEfficiency(LineState s) => AwayRateAt(Level(s, AwayRate));
        public static double AwayCapSeconds(LineState s) => AwayCapAt(Level(s, AwayCap));
        public static double SpeedMultiplier(LineState s) => 1.0 + SpeedPerLevel * Level(s, Speed);
        public static double SaleMultiplier(LineState s) => 1.0 + SalePerLevel * Level(s, Sale);
        public static double HullMultiplier(LineState s) => HullMultiplierAt(Level(s, Hull));
        public static int SlotBonus(LineState s) => SlotBonusPerLevel * Level(s, Slot);

        /// <summary>何周目か (惑星0〜3 が 0、惑星4〜7 が 1)。</summary>
        public static int Lap(int planet) => Math.Max(0, planet) / LineLayouts.PlanetOrder.Count;

        /// <summary>周回による船の必要数の倍率 (1周目 ×1、2周目 ×1.5)。</summary>
        public static double LapMultiplier(int planet) => 1.0 + LapStep * Lap(planet);

        /// <summary>
        /// 船の必要数 = 工場の表の必要数 × 周回の倍率 × 船体設計の最適化 (整数に丸める。1以上)。
        /// 開拓ツリーで買った分は、遊んでいる途中の惑星にもすぐ効く。
        /// </summary>
        public static double ShipNeed(LineState s)
            => s == null ? 0 : ShipNeedAt(s.Layout.ShipRequirement, s.Planet, Level(s, Hull));

        public static double ShipNeedAt(double layoutNeed, int planet, int hullLevel)
            => Math.Max(1, Math.Round(layoutNeed * LapMultiplier(planet) * HullMultiplierAt(hullLevel)));

        // ---- 画面 (詳細の「今 → 買った後」) ----
        public static string EffectNow(LineState s, LineFrontierNode n) => n.EffectValue(Level(s, n.Id));
        public static string EffectAfter(LineState s, LineFrontierNode n) => n.EffectValue(Math.Min(n.MaxLevel, Level(s, n.Id) + 1));
    }
}

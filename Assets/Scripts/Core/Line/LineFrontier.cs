using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 開拓ツリーの分類 (マップの区域。Issue #121 のモック Tools/design-mock-frontier-upgrades):
    /// 上 イベント・右上 ショップとアイテム・右 稼ぎと船・右下 マージと強化・下 ライン・左下 守り・左 立ち上げ・左上 レア。
    /// </summary>
    public enum LineFrontierGroup { Event, Shop, Ship, Merge, Line, Guard, Launch, Rare }

    /// <summary>
    /// マップのノードの見え方 (Issue #87 のモックの5つの状態 + データ不足)。
    /// 買った = 上げきった。前提待ち = 前のノードをまだ買っていない (名前は見える)。まだ見えない = その前も買っていない (「？」)。
    /// 追加予定 = まだ効き目が無い (買えない。特殊イベント・素材の強化などの仕組みが入ったら開ける)。
    /// </summary>
    public enum LineFrontierLook { Bought, CanBuy, Poor, Waiting, Hidden, Planned }

    /// <summary>開拓ツリーのノード1つ。値段は段ごと (Costs[lv])。</summary>
    public sealed class LineFrontierNode
    {
        public string Id;
        public string Name;
        public LineFrontierGroup Group;
        /// <summary>マップの位置 (開拓本部が 0,0。右が +X、下が +Y)。</summary>
        public int X, Y;
        /// <summary>前提のノード (これを1段買うと買える)。null なら開拓本部からすぐ。</summary>
        public string Requires;
        /// <summary>本部からの距離 (1〜6。大ノードは 7)。値段はこれで決まる (<see cref="LineFrontier.CostsFor"/>)。</summary>
        public int Distance = 1;
        /// <summary>分類のいちばん外の大ノード (手作りの特別な効き目。マップで大きく描く)。</summary>
        public bool Big;
        /// <summary>追加予定 (効き目がまだ無いので買えない)。前提としては通り抜けられる (その先のノードは買える)。</summary>
        public bool Planned;
        public int MaxLevel = 1;
        /// <summary>段ごとの値段 (開拓データ)。</summary>
        public double[] Costs;
        /// <summary>画面のアイコン (UiIcons の名前)。</summary>
        public string Icon;
        /// <summary>何が良くなるか (1行)。</summary>
        public string Summary;
        /// <summary>効き目の行の見出し (「始めのお金」など)。</summary>
        public string EffectLabel;
        /// <summary>段 lv のときの効き目の値 (「+50 Cr」など)。</summary>
        public Func<int, string> EffectValue;
        public bool BuyOnce => MaxLevel == 1;
    }

    /// <summary>
    /// 開拓ツリー (Issue #77 / #87 / #121): 脱出・酸素切れ・実績でもらう開拓データで買う、惑星をまたいで残る強化。
    /// Issue #121 のモック (127ノード・284段) の中身を入れた: 開拓本部から8つの区域へ伸び、前のノードを1段買うと次が買える。
    /// 値段は本部からの距離で決まる (距離1 = ◈1 から段ごとに +1 … 距離6 = ◈12 から +6、大ノード ◈20。船体設計の最適化だけ ◈3・4・5…12)。
    /// 今のゲームに仕組みが無いもの (特殊イベント・悪いイベント・Lv6 からの素材の強化・持ち込みアイテム・アイテム枠など) は
    /// 「追加予定」(買えない)。追加予定のノードは前提としては通り抜けられるので、その先の効くノードは買える。
    /// 惑星ごとのスキルツリー (LineTree・クレジット) とは別で、脱出しても消えない。「はじめから」で消える (セーブごと消すので)。
    /// 前の版のノード (fr_*) は読み込みで、払った開拓データを全部返す (<see cref="Refund"/>)。
    ///
    /// 2周目から船の目標 (Cr) が大きく伸びる (ShipNeed。工場を持っていくので)。開拓ツリーの「船体設計の最適化」「大航海の船」で縮む。
    /// 値を変えたら Tools/line_sim.py も合わせる。
    /// </summary>
    public static class LineFrontier
    {
        // ---- 無くしたノード (前の版。セーブに残っていたら、その段の値段の合計を開拓データで返す) ----
        public static readonly IReadOnlyDictionary<string, double[]> Removed = new Dictionary<string, double[]>
        {
            { "fr_away_rate", new[] { 3.0, 6, 10 } }, // Issue #91
            { "fr_away_cap", new[] { 3.0, 7 } },
            // Issue #121 で作り直す前のノード
            { "fr_credits", new[] { 1.0, 3, 6 } },
            { "fr_discount", new[] { 3.0, 6, 10 } },
            { "fr_speed", new[] { 3.0, 5, 8, 12, 18 } },
            { "fr_slot", new[] { 40.0 } },
            { "fr_sale", new[] { 2.0, 4, 7 } },
            { "fr_hull", new[] { 5.0, 8, 11, 17, 25, 38, 57, 85, 128, 192 } },
        };

        // ---- ノードの Id (効き目を引くもの) ----
        public const string Credits = "la_credits", Credits2 = "la_credits2";
        public const string Sale = "sp_sale", Sale2 = "sp_sale2", Bulk = "sp_bulk", Golden = "sp_golden";
        public const string Hull = "sp_hull", Voyage = "sp_voyage";
        public const string Discount = "sp_discount", Discount2 = "sp_discount2";
        public const string HeadStart = "sp_headstart", HeadStart2 = "sp_headstart2";
        public const string Record = "sp_record", Record2 = "sp_record2", Interest = "sp_interest";
        public const string Speed = "ln_speed", Speed2 = "ln_speed2";
        public const string Buffer = "ln_buffer", Buffer2 = "ln_buffer2";
        public const string Bottleneck = "ln_bottleneck", Perfect = "ln_perfect", HighLv = "ln_high";
        public const string ShopStock = "sh_stock", ShopEye = "sh_eye", Reroll = "sh_reroll", Reroll2 = "sh_reroll2", FreeReroll = "sh_free_reroll";
        public const string SkillDiscount = "sh_skill", ItemPrice = "sh_item_price", ItemTime = "sh_item_time", ItemTime2 = "sh_item_time2";
        public const string FirstItem = "sh_regular_first", Patron = "sh_patron";
        public const string MergeTech = "mg_tech", MergeRefund = "mg_refund", MergeRefund2 = "mg_refund2", Chain = "mg_chain";
        public const string Skip = "mg_skip", Skip2 = "mg_skip2", Prep = "mg_prep", Prep2 = "mg_prep2", Master = "mg_master";
        public const string FaultRate = "gd_fault", WeatherRate = "gd_weather", Repair = "gd_repair", IronWall = "gd_wall";
        public const string EarlyShop = "la_early_shop", Rush = "la_rush", Deft = "la_deft";
        public const string RareFinder = "rr_finder", Epic = "rr_epic", Epic2 = "rr_epic2", Legend = "rr_legend", Legend2 = "rr_legend2", Polish = "rr_polish", RareUpgrade = "rr_upgrade";
        /// <summary>職人の上限 I〜V (設備の最高 Lv を 5 → 30 へ +1／段)。</summary>
        public static readonly string[] TierCapNodes = { "mg_cap1", "mg_cap2", "mg_cap3", "mg_cap4", "mg_cap5" };

        // ---- 効き目の数 ----
        public const double CreditsPerLevel = 50, Credits2PerLevel = 150;
        public const double SalePerLevel = 0.03, BulkPerLevel = 1.0 / 20, GoldenPerLevel = 0.04;
        public const double HullPerLevel = 0.02, VoyageHull = 0.9;
        public const double DiscountPerLevel = 0.03;
        public const double HeadStartPerLevel = 0.02;
        public const double InterestPerLevel = 0.01, InterestSeconds = 30;
        public const double SpeedPerLevel = 0.03, StageSpeedPerLevel = 0.05, BufferPerLevel = 0.10;
        public const double BottleneckPerLevel = 0.04, PerfectBonus = 0.20, HighLvPerLevel = 0.05;
        public const int HighLvFrom = 10, MergeTechUpTo = 5;
        public const double MergeTechPerLevel = 0.1;
        public const double RerollPerLevel = 0.20, Reroll2PerLevel = 0.10, SkillDiscountPerLevel = 0.05;
        public const double ItemPricePerLevel = 0.05, ItemTimePerLevel = 0.10, FirstItemDiscount = 0.20;
        public const double MergeRefundPerLevel = 0.03, ChainPerLevel = 0.20, ChainSeconds = 5;
        public const double SkipPerLevel = 0.02, MasterSkip = 0.10, PrepPerLevel = 0.05;
        public const double FaultRatePerLevel = 0.25, WeatherRatePerLevel = 0.25;
        public const double EarlyShopPerLevel = 15, RushSeconds = 30;
        public const double RarePerLevel = 0.10, EpicPerLevel = 0.05, LegendPerLevel = 0.01, PolishPerLevel = 0.1;

        // ---- 2周目からの船の目標 ----
        /// <summary>
        /// 3周目からの船の目標を、前の周の何倍にするか (Issue #179。2周目は工場の表の <see cref="LineLayout.ShipRequirementLap2"/>)。
        /// 変更前は「1周ごとに +700%」(2周目 ×8・3周目 ×15)。試算 (line_sim.py --run --planets 15) で3周目が平均9分ほどになる値。
        /// </summary>
        public const double LapGrowth = 2.0;

        // ---- 効き目の表示 ----
        private static Func<int, string> Pct(double per, string sign) => lv => lv == 0 ? "そのまま" : $"{sign}{per * lv * 100:0.#}%";
        private static Func<int, string> Add(double per, string unit, string sign) => lv => lv == 0 ? "そのまま" : $"{sign}{per * lv:0.#}{unit}";
        private static Func<int, string> On(string text) => lv => lv == 0 ? "なし" : text;

        public static readonly IReadOnlyList<LineFrontierNode> Nodes = new[]
        {
            // ---- イベント ----
            new LineFrontierNode { Id = "ev_special", Name = "特殊イベント", Group = LineFrontierGroup.Event, X = 0, Y = -1, Requires = null, Distance = 1, MaxLevel = 3, Costs = new[] { 1.0, 2, 3 }, Icon = "event", Summary = "特殊イベントが来やすい +10%／段", EffectLabel = "来る確率", EffectValue = Pct(0.1, "+") },
            new LineFrontierNode { Id = "ev_whale", Name = "クジラの呼び声", Group = LineFrontierGroup.Event, X = 0, Y = -2, Requires = "ev_special", Distance = 2, MaxLevel = 2, Costs = new[] { 3.0, 5 }, Icon = "event", Summary = "宇宙クジラ #97 が来やすい +30%／段", EffectLabel = "来やすさ", EffectValue = Pct(0.3, "+") },
            new LineFrontierNode { Id = "ev_convoy", Name = "商船団の常連", Group = LineFrontierGroup.Event, X = 0, Y = -3, Requires = "ev_special", Distance = 2, MaxLevel = 2, Costs = new[] { 3.0, 5 }, Icon = "event", Summary = "商船団 #103 が来やすい +30%／段", EffectLabel = "来やすさ", EffectValue = Pct(0.3, "+") },
            new LineFrontierNode { Id = "ev_aurora", Name = "オーロラの気配", Group = LineFrontierGroup.Event, X = -1, Y = -3, Requires = "ev_whale", Distance = 3, MaxLevel = 2, Costs = new[] { 4.0, 6 }, Icon = "event", Summary = "オーロラ #98 が来やすい +30%／段", EffectLabel = "来やすさ", EffectValue = Pct(0.3, "+") },
            new LineFrontierNode { Id = "ev_eclipse", Name = "日食の暦", Group = LineFrontierGroup.Event, X = 1, Y = -3, Requires = "ev_whale", Distance = 3, MaxLevel = 2, Costs = new[] { 4.0, 6 }, Icon = "event", Summary = "日食・月食 #99 が来やすい +30%／段", EffectLabel = "来やすさ", EffectValue = Pct(0.3, "+") },
            new LineFrontierNode { Id = "ev_crystal", Name = "結晶の雲", Group = LineFrontierGroup.Event, X = 0, Y = -4, Requires = "ev_convoy", Distance = 3, MaxLevel = 2, Costs = new[] { 4.0, 6 }, Icon = "event", Summary = "結晶の雨 #105 が来やすい +30%／段", EffectLabel = "来やすさ", EffectValue = Pct(0.3, "+") },
            new LineFrontierNode { Id = "ev_whale_bubble", Name = "クジラの泡", Group = LineFrontierGroup.Event, X = -1, Y = -4, Requires = "ev_aurora", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "event", Summary = "宇宙クジラの泡の Cr +25%／段", EffectLabel = "泡の Cr", EffectValue = Pct(0.25, "+") },
            new LineFrontierNode { Id = "ev_eclipse_sale", Name = "日食の値上げ", Group = LineFrontierGroup.Event, X = 1, Y = -4, Requires = "ev_eclipse", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "event", Summary = "日食・月食の売値アップ +25%／段", EffectLabel = "日食の売値", EffectValue = lv => $"×{1.5 + 0.25 * lv:0.##}" },
            new LineFrontierNode { Id = "ev_warp", Name = "長いゆがみ", Group = LineFrontierGroup.Event, X = 0, Y = -5, Requires = "ev_crystal", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "clock", Summary = "時空のゆがみ #100 で進む時間 +15 秒／段", EffectLabel = "進む時間", EffectValue = lv => $"{60 + 15 * lv} 秒" },
            new LineFrontierNode { Id = "ev_treasure_map", Name = "宝の地図", Group = LineFrontierGroup.Event, X = 1, Y = -5, Requires = "ev_crystal", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "event", Summary = "海賊の落とし物 #101 が来やすい +30%／段", EffectLabel = "来やすさ", EffectValue = Pct(0.3, "+") },
            new LineFrontierNode { Id = "ev_signal", Name = "信号の解読", Group = LineFrontierGroup.Event, X = -1, Y = -5, Requires = "ev_whale_bubble", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "clock", Summary = "信号受信 #96 の制限時間 +2 秒／段", EffectLabel = "制限時間", EffectValue = lv => $"{8 + 2 * lv} 秒" },
            new LineFrontierNode { Id = "ev_crystal_net", Name = "結晶の網", Group = LineFrontierGroup.Event, X = -2, Y = -5, Requires = "ev_whale_bubble", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "event", Summary = "結晶の雨のキャッチの幅 +20%／段", EffectLabel = "受け皿の幅", EffectValue = Pct(0.2, "+") },
            new LineFrontierNode { Id = "ev_gamble", Name = "大きな賭け", Group = LineFrontierGroup.Event, X = 2, Y = -5, Requires = "ev_eclipse_sale", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "event", Summary = "宇宙人の賭博師 #102 の賭けの上限 半分 → 6 割", EffectLabel = "賭けの上限", EffectValue = lv => lv == 0 ? "持っている Cr の半分" : "持っている Cr の 6 割" },
            new LineFrontierNode { Id = "ev_tower", Name = "塔の共鳴", Group = LineFrontierGroup.Event, X = 0, Y = -6, Requires = "ev_warp", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "clock", Summary = "古代の信号塔 #106 のチャージ −10 秒／段", EffectLabel = "チャージ", EffectValue = lv => $"{60 - 10 * lv} 秒" },
            new LineFrontierNode { Id = "ev_song", Name = "惑星の合唱", Group = LineFrontierGroup.Event, X = -1, Y = -6, Requires = "ev_warp", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "event", Summary = "惑星の歌 #107 が来やすい +30%／段", EffectLabel = "来やすさ", EffectValue = Pct(0.3, "+") },
            new LineFrontierNode { Id = "ev_forecast", Name = "イベントの予報", Group = LineFrontierGroup.Event, X = 1, Y = -6, Requires = "ev_gamble", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "clock", Big = true, Summary = "次の特殊イベントが 30 秒前に分かる", EffectLabel = "予報", EffectValue = On("30 秒前に分かる") },
            new LineFrontierNode { Id = "ev_aurora_after", Name = "オーロラの余韻", Group = LineFrontierGroup.Event, X = 0, Y = -7, Requires = "ev_tower", Distance = 6, MaxLevel = 1, Costs = new[] { 12.0 }, Icon = "rare", Summary = "オーロラのレア率アップ +30% → +35%", EffectLabel = "オーロラ 1 回", EffectValue = lv => lv == 0 ? "+30%" : "+35%" },
            // ---- ショップとアイテム ----
            new LineFrontierNode { Id = "sh_stock", Name = "ショップの品ぞろえ", Group = LineFrontierGroup.Shop, X = 1, Y = -1, Requires = null, Distance = 1, MaxLevel = 1, Costs = new[] { 1.0 }, Icon = "shop", Summary = "スキルショップのカードが1枚増える", EffectLabel = "カードの枚数", EffectValue = Add(1, " 枚", "+") },
            new LineFrontierNode { Id = "sh_reroll", Name = "入れ替えの値引き", Group = LineFrontierGroup.Shop, X = 2, Y = -2, Requires = "sh_stock", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "discount", Summary = "スキルショップの入れ替えが安くなる", EffectLabel = "入れ替えの値段", EffectValue = Pct(0.2, "−") },
            new LineFrontierNode { Id = "sh_skill", Name = "スキルの値引き", Group = LineFrontierGroup.Shop, X = 1, Y = -2, Requires = "sh_stock", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "discount", Summary = "スキルショップのスキルのカードが安くなる", EffectLabel = "スキルのカードの値段", EffectValue = Pct(0.05, "−") },
            new LineFrontierNode { Id = "sh_free_reroll", Name = "入れ替え 1 回無料", Group = LineFrontierGroup.Shop, X = 3, Y = -3, Requires = "sh_reroll", Distance = 3, MaxLevel = 1, Costs = new[] { 4.0 }, Icon = "shop", Summary = "毎回のショップで、1回目の入れ替えが無料", EffectLabel = "入れ替え", EffectValue = On("1回目が無料") },
            new LineFrontierNode { Id = "sh_eye", Name = "目利き", Group = LineFrontierGroup.Shop, X = 2, Y = -3, Requires = "sh_reroll", Distance = 3, MaxLevel = 1, Costs = new[] { 4.0 }, Icon = "shop", Summary = "スキルショップのカードがもう1枚増える (合わせて +2)", EffectLabel = "カードの枚数", EffectValue = Add(1, " 枚", "+") },
            new LineFrontierNode { Id = "sh_item_price", Name = "品物の値引き", Group = LineFrontierGroup.Shop, X = 3, Y = -2, Requires = "sh_reroll", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "discount", Summary = "交易UFOの品物が安くなる", EffectLabel = "交易UFOの品の値段", EffectValue = Pct(0.05, "−") },
            new LineFrontierNode { Id = "sh_item_slot", Name = "アイテム枠の増設", Group = LineFrontierGroup.Shop, X = 4, Y = -4, Requires = "sh_free_reroll", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "box", Planned = true, Summary = "アイテム枠 +1（2×2 → 2×3 まで） (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "sh_item_time", Name = "効果の延長", Group = LineFrontierGroup.Shop, X = 3, Y = -4, Requires = "sh_free_reroll", Distance = 4, MaxLevel = 3, Costs = new[] { 6.0, 9, 12 }, Icon = "clock", Summary = "しばらく効くアイテムが長く効く", EffectLabel = "効果アイテムの時間", EffectValue = Pct(0.1, "+") },
            new LineFrontierNode { Id = "sh_hold", Name = "カードの取りおき", Group = LineFrontierGroup.Shop, X = 4, Y = -3, Requires = "sh_free_reroll", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "shop", Planned = true, Summary = "気に入ったカードを 1 枚、次のショップまで取っておける (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "sh_stack", Name = "重ねの上手", Group = LineFrontierGroup.Shop, X = 2, Y = -4, Requires = "sh_eye", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "box", Planned = true, Summary = "消費アイテムが 1 枠に重なる数 +2 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "sh_regular_first", Name = "お得意さま", Group = LineFrontierGroup.Shop, X = 5, Y = -5, Requires = "sh_item_slot", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "discount", Summary = "交易UFOで最初に買う品が2割引き", EffectLabel = "最初に買う品", EffectValue = On("−20%") },
            new LineFrontierNode { Id = "sh_wide", Name = "品ぞろえの幅", Group = LineFrontierGroup.Shop, X = 4, Y = -5, Requires = "sh_item_slot", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "shop", Planned = true, Summary = "店に並ぶ品 +1 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "sh_reroll2", Name = "入れ替えの値引き II", Group = LineFrontierGroup.Shop, X = 5, Y = -4, Requires = "sh_item_slot", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "discount", Summary = "スキルショップの入れ替えがさらに安くなる", EffectLabel = "入れ替えの値段", EffectValue = Pct(0.1, "−") },
            new LineFrontierNode { Id = "sh_item_time2", Name = "効果の延長 II", Group = LineFrontierGroup.Shop, X = 3, Y = -5, Requires = "sh_item_time", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "clock", Summary = "しばらく効くアイテムがさらに長く効く", EffectLabel = "効果アイテムの時間", EffectValue = Pct(0.1, "+") },
            new LineFrontierNode { Id = "sh_patron", Name = "ショップの常連", Group = LineFrontierGroup.Shop, X = 6, Y = -6, Requires = "sh_regular_first", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "shop", Big = true, Summary = "毎回のスキルショップで、最初に買うカード1枚が無料", EffectLabel = "無料のカード", EffectValue = On("毎回1枚") },
            // ---- 稼ぎと船 ----
            new LineFrontierNode { Id = "sp_sale", Name = "出荷の値上げ", Group = LineFrontierGroup.Ship, X = 1, Y = 0, Requires = null, Distance = 1, MaxLevel = 5, Costs = new[] { 1.0, 2, 3, 4, 5 }, Icon = "sale", Summary = "出荷品の売値が上がる", EffectLabel = "出荷品の売値", EffectValue = Pct(0.03, "+") },
            new LineFrontierNode { Id = "sp_hull", Name = "船体設計の最適化", Group = LineFrontierGroup.Ship, X = 2, Y = 0, Requires = "sp_sale", Distance = 2, MaxLevel = 10, Costs = new[] { 3.0, 4, 5, 6, 7, 8, 9, 10, 11, 12 }, Icon = "hull", Summary = "船の目標 (Cr) が減る", EffectLabel = "船の目標", EffectValue = Pct(0.02, "−") },
            new LineFrontierNode { Id = "sp_bulk", Name = "まとめ売り", Group = LineFrontierGroup.Ship, X = 3, Y = 0, Requires = "sp_sale", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "sale", Summary = "出荷20個ごとに、段の数だけ1個ぶんの Cr がおまけでつく", EffectLabel = "出荷のおまけ", EffectValue = lv => lv == 0 ? "なし" : $"20個ごとに {lv} 個" },
            new LineFrontierNode { Id = "sp_discount", Name = "値引き交渉", Group = LineFrontierGroup.Ship, X = 3, Y = -1, Requires = "sp_hull", Distance = 3, MaxLevel = 5, Costs = new[] { 4.0, 6, 8, 10, 12 }, Icon = "discount", Summary = "ショップの設備のカードが安くなる", EffectLabel = "設備の値段", EffectValue = Pct(0.03, "−") },
            new LineFrontierNode { Id = "sp_overflow", Name = "余った素材の売却", Group = LineFrontierGroup.Ship, X = 3, Y = 1, Requires = "sp_hull", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "sale", Planned = true, Summary = "置き場からあふれた素材を、売値の 20% で売る／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "sp_headstart", Name = "船の下準備", Group = LineFrontierGroup.Ship, X = 4, Y = 0, Requires = "sp_bulk", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "hull", Summary = "惑星に着いたとき、船の完成度が少し進んでいる", EffectLabel = "始めの船の完成度", EffectValue = Add(2, "%", "+") },
            new LineFrontierNode { Id = "sp_record", Name = "開拓の記録", Group = LineFrontierGroup.Ship, X = 4, Y = -1, Requires = "sp_discount", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "data", Summary = "惑星3より先で脱出すると、開拓データが1つ多い", EffectLabel = "脱出の開拓データ", EffectValue = On("惑星3から +1") },
            new LineFrontierNode { Id = "sp_sale2", Name = "出荷の値上げ II", Group = LineFrontierGroup.Ship, X = 4, Y = 1, Requires = "sp_overflow", Distance = 4, MaxLevel = 5, Costs = new[] { 6.0, 9, 12, 15, 18 }, Icon = "sale", Summary = "出荷品の売値がさらに上がる", EffectLabel = "出荷品の売値", EffectValue = Pct(0.03, "+") },
            new LineFrontierNode { Id = "sp_discount2", Name = "値引き交渉 II", Group = LineFrontierGroup.Ship, X = 5, Y = 0, Requires = "sp_headstart", Distance = 4, MaxLevel = 3, Costs = new[] { 6.0, 9, 12 }, Icon = "discount", Summary = "ショップの設備のカードがさらに安くなる", EffectLabel = "設備の値段", EffectValue = Pct(0.03, "−") },
            new LineFrontierNode { Id = "sp_golden", Name = "黄金の荷", Group = LineFrontierGroup.Ship, X = 5, Y = -1, Requires = "sp_headstart", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "sale", Summary = "出荷の 1% (段ごとに) が売値 ×5 になる (平均すると売値 +4%)", EffectLabel = "売値 (平均)", EffectValue = Pct(0.04, "+") },
            new LineFrontierNode { Id = "sp_headstart2", Name = "船の下準備 II", Group = LineFrontierGroup.Ship, X = 5, Y = 1, Requires = "sp_sale2", Distance = 5, MaxLevel = 3, Costs = new[] { 8.0, 12, 16 }, Icon = "hull", Summary = "惑星に着いたとき、船の完成度がさらに進んでいる", EffectLabel = "始めの船の完成度", EffectValue = Add(2, "%", "+") },
            new LineFrontierNode { Id = "sp_interest", Name = "利子", Group = LineFrontierGroup.Ship, X = 5, Y = -2, Requires = "sp_record", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "credits", Summary = "遊んでいる30秒ごとに、持っている Cr の 1% (段ごとに) が増える", EffectLabel = "利子 (30秒ごと)", EffectValue = Pct(0.01, "+") },
            new LineFrontierNode { Id = "sp_record2", Name = "開拓の記録 II", Group = LineFrontierGroup.Ship, X = 5, Y = 2, Requires = "sp_sale2", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "data", Summary = "惑星6より先で脱出すると、開拓データがもう1つ多い", EffectLabel = "脱出の開拓データ", EffectValue = On("惑星6から +1") },
            new LineFrontierNode { Id = "sp_voyage", Name = "大航海の船", Group = LineFrontierGroup.Ship, X = 6, Y = 0, Requires = "sp_discount2", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "hull", Big = true, Summary = "船の目標が1割減り、脱出のたびに開拓データが1つ多い", EffectLabel = "船の目標・開拓データ", EffectValue = On("−10%・脱出で +1") },
            // ---- マージと強化 ----
            new LineFrontierNode { Id = "mg_tech", Name = "合成の技術", Group = LineFrontierGroup.Merge, X = 1, Y = 1, Requires = null, Distance = 1, MaxLevel = 5, Costs = new[] { 1.0, 2, 3, 4, 5 }, Icon = "merge", Summary = "Lv5 までのマージで1段上がるときの速さの倍率が上がる", EffectLabel = "Lv5 までの1段の倍率", EffectValue = lv => lv == 0 ? "そのまま" : $"+{0.1 * lv:0.0}" },
            new LineFrontierNode { Id = "mg_cap1", Name = "職人の上限 I", Group = LineFrontierGroup.Merge, X = 2, Y = 2, Requires = "mg_tech", Distance = 2, MaxLevel = 5, Costs = new[] { 3.0, 5, 7, 9, 11 }, Icon = "merge", Summary = "設備の最高 Lv +1／段（5 → 10）", EffectLabel = "設備の最高 Lv", EffectValue = lv => $"Lv{5 + lv}" },
            new LineFrontierNode { Id = "mg_refund", Name = "マージ還元", Group = LineFrontierGroup.Merge, X = 1, Y = 2, Requires = "mg_tech", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "credits", Summary = "マージするたび、その工程の設備の値段の一部が Cr で戻る", EffectLabel = "マージで戻る額", EffectValue = lv => lv == 0 ? "なし" : $"設備の値段の {3 * lv}%" },
            new LineFrontierNode { Id = "mg_chain", Name = "連鎖の勢い", Group = LineFrontierGroup.Merge, X = 2, Y = 1, Requires = "mg_tech", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "speed", Summary = "マージした工程が5秒のあいだ速くなる", EffectLabel = "マージした工程 (5秒)", EffectValue = Pct(0.2, "+") },
            new LineFrontierNode { Id = "mg_cap2", Name = "職人の上限 II", Group = LineFrontierGroup.Merge, X = 3, Y = 3, Requires = "mg_cap1", Distance = 3, MaxLevel = 5, Costs = new[] { 4.0, 6, 8, 10, 12 }, Icon = "merge", Summary = "設備の最高 Lv +1／段（10 → 15）", EffectLabel = "設備の最高 Lv", EffectValue = lv => $"Lv{10 + lv}" },
            new LineFrontierNode { Id = "mg_skip", Name = "段飛ばしの勘", Group = LineFrontierGroup.Merge, X = 2, Y = 3, Requires = "mg_cap1", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "merge", Summary = "マージで、ときどき2段上がる", EffectLabel = "2段上がる確率", EffectValue = lv => lv == 0 ? "なし" : $"{2 * lv}%" },
            new LineFrontierNode { Id = "mg_prep", Name = "仕込み", Group = LineFrontierGroup.Merge, X = 3, Y = 2, Requires = "mg_cap1", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "merge", Summary = "ショップで買った設備が、ときどき1つ上の Lv で届く", EffectLabel = "買った設備が Lv+1", EffectValue = lv => lv == 0 ? "なし" : $"{5 * lv}% の確率" },
            new LineFrontierNode { Id = "mg_save", Name = "素材の節約", Group = LineFrontierGroup.Merge, X = 4, Y = 4, Requires = "mg_cap1", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "box", Planned = true, Summary = "強化に使う素材 −5%／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "mg_high", Name = "高 Lv の倍率", Group = LineFrontierGroup.Merge, X = 3, Y = 4, Requires = "mg_cap1", Distance = 3, MaxLevel = 5, Costs = new[] { 4.0, 6, 8, 10, 12 }, Icon = "merge", Planned = true, Summary = "Lv6 からの 1 段の倍率 +0.02／段（×1.20 → ×1.30） (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "mg_cap3", Name = "職人の上限 III", Group = LineFrontierGroup.Merge, X = 4, Y = 3, Requires = "mg_cap2", Distance = 4, MaxLevel = 5, Costs = new[] { 6.0, 9, 12, 15, 18 }, Icon = "merge", Summary = "設備の最高 Lv +1／段（15 → 20）", EffectLabel = "設備の最高 Lv", EffectValue = lv => $"Lv{15 + lv}" },
            new LineFrontierNode { Id = "mg_refund2", Name = "マージ還元 II", Group = LineFrontierGroup.Merge, X = 2, Y = 4, Requires = "mg_skip", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "credits", Summary = "マージで戻る Cr がさらに増える", EffectLabel = "マージで戻る額", EffectValue = lv => lv == 0 ? "なし" : $"設備の値段の {3 * lv}%" },
            new LineFrontierNode { Id = "mg_great", Name = "強化の大成功", Group = LineFrontierGroup.Merge, X = 4, Y = 2, Requires = "mg_prep", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "merge", Planned = true, Summary = "強化で 4% の確率で 2 段上がる／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "mg_skip2", Name = "段飛ばしの勘 II", Group = LineFrontierGroup.Merge, X = 5, Y = 5, Requires = "mg_save", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "merge", Summary = "マージで2段上がる確率がさらに上がる", EffectLabel = "2段上がる確率", EffectValue = lv => lv == 0 ? "なし" : $"{2 * lv}%" },
            new LineFrontierNode { Id = "mg_kit", Name = "合成キットの知恵", Group = LineFrontierGroup.Merge, X = 4, Y = 5, Requires = "mg_save", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "box", Planned = true, Summary = "合成キット C11 が 2 段上げる (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "mg_cap4", Name = "職人の上限 IV", Group = LineFrontierGroup.Merge, X = 5, Y = 4, Requires = "mg_cap3", Distance = 5, MaxLevel = 5, Costs = new[] { 8.0, 12, 16, 20, 24 }, Icon = "merge", Summary = "設備の最高 Lv +1／段（20 → 25）", EffectLabel = "設備の最高 Lv", EffectValue = lv => $"Lv{20 + lv}" },
            new LineFrontierNode { Id = "mg_prep2", Name = "仕込み II", Group = LineFrontierGroup.Merge, X = 3, Y = 5, Requires = "mg_refund2", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "merge", Summary = "買った設備が1つ上の Lv で届く確率がさらに上がる", EffectLabel = "買った設備が Lv+1", EffectValue = lv => lv == 0 ? "なし" : $"{5 * lv}% の確率" },
            new LineFrontierNode { Id = "mg_save2", Name = "素材の節約 II", Group = LineFrontierGroup.Merge, X = 5, Y = 3, Requires = "mg_cap3", Distance = 5, MaxLevel = 3, Costs = new[] { 8.0, 12, 16 }, Icon = "box", Planned = true, Summary = "強化に使う素材 −5%／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "mg_high2", Name = "高 Lv の倍率 II", Group = LineFrontierGroup.Merge, X = 6, Y = 6, Requires = "mg_skip2", Distance = 5, MaxLevel = 3, Costs = new[] { 8.0, 12, 16 }, Icon = "merge", Planned = true, Summary = "Lv6 からの 1 段の倍率 +0.02／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "mg_master", Name = "合成の極意", Group = LineFrontierGroup.Merge, X = 5, Y = 6, Requires = "mg_cap4", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "merge", Big = true, Summary = "マージで2段上がる確率に +10% (ほかの確率と足す)", EffectLabel = "2段上がる確率", EffectValue = On("+10%") },
            new LineFrontierNode { Id = "mg_cap5", Name = "職人の上限 V", Group = LineFrontierGroup.Merge, X = 7, Y = 7, Requires = "mg_high2", Distance = 6, MaxLevel = 5, Costs = new[] { 12.0, 18, 24, 30, 36 }, Icon = "merge", Summary = "設備の最高 Lv +1／段（25 → 30）", EffectLabel = "設備の最高 Lv", EffectValue = lv => $"Lv{25 + lv}" },
            // ---- ライン ----
            new LineFrontierNode { Id = "ln_speed", Name = "ライン高速化", Group = LineFrontierGroup.Line, X = 0, Y = 1, Requires = null, Distance = 1, MaxLevel = 5, Costs = new[] { 1.0, 2, 3, 4, 5 }, Icon = "speed", Summary = "全部の工程が速くなる", EffectLabel = "全工程の速さ", EffectValue = Pct(0.03, "+") },
            new LineFrontierNode { Id = "ln_mine", Name = "採掘の増速", Group = LineFrontierGroup.Line, X = 0, Y = 2, Requires = "ln_speed", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "speed", Summary = "採掘が速くなる", EffectLabel = "採掘の速さ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "ln_smelt", Name = "精錬の増速", Group = LineFrontierGroup.Line, X = 0, Y = 3, Requires = "ln_speed", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "speed", Summary = "精錬が速くなる", EffectLabel = "精錬の速さ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "ln_process", Name = "加工の増速", Group = LineFrontierGroup.Line, X = -1, Y = 3, Requires = "ln_mine", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "speed", Summary = "加工が速くなる", EffectLabel = "加工の速さ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "ln_assemble", Name = "組立の増速", Group = LineFrontierGroup.Line, X = 1, Y = 3, Requires = "ln_mine", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "speed", Summary = "組立が速くなる", EffectLabel = "組立の速さ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "ln_buffer", Name = "置き場の拡張", Group = LineFrontierGroup.Line, X = 0, Y = 4, Requires = "ln_smelt", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "box", Summary = "工程の間の置き場に多く置ける", EffectLabel = "置き場の上限", EffectValue = Pct(0.1, "+") },
            new LineFrontierNode { Id = "ln_ship", Name = "出荷の増速", Group = LineFrontierGroup.Line, X = -1, Y = 4, Requires = "ln_process", Distance = 4, MaxLevel = 3, Costs = new[] { 6.0, 9, 12 }, Icon = "speed", Summary = "出荷が速くなる", EffectLabel = "出荷の速さ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "ln_bottleneck", Name = "律速の手当て", Group = LineFrontierGroup.Line, X = 1, Y = 4, Requires = "ln_assemble", Distance = 4, MaxLevel = 3, Costs = new[] { 6.0, 9, 12 }, Icon = "speed", Summary = "いちばん遅い工程が速くなる", EffectLabel = "いちばん遅い工程", EffectValue = Pct(0.04, "+") },
            new LineFrontierNode { Id = "ln_slot_mine", Name = "採掘の増設", Group = LineFrontierGroup.Line, X = 0, Y = 5, Requires = "ln_buffer", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "slot", Summary = "採掘に置ける台数が増える", EffectLabel = "採掘に置ける台数", EffectValue = Add(1, " 台", "+") },
            new LineFrontierNode { Id = "ln_slot_smelt", Name = "精錬の増設", Group = LineFrontierGroup.Line, X = 1, Y = 5, Requires = "ln_buffer", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "slot", Summary = "精錬に置ける台数が増える", EffectLabel = "精錬に置ける台数", EffectValue = Add(1, " 台", "+") },
            new LineFrontierNode { Id = "ln_slot_process", Name = "加工の増設", Group = LineFrontierGroup.Line, X = -1, Y = 5, Requires = "ln_ship", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "slot", Summary = "加工に置ける台数が増える", EffectLabel = "加工に置ける台数", EffectValue = Add(1, " 台", "+") },
            new LineFrontierNode { Id = "ln_slot_assemble", Name = "組立の増設", Group = LineFrontierGroup.Line, X = -2, Y = 5, Requires = "ln_ship", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "slot", Summary = "組立に置ける台数が増える", EffectLabel = "組立に置ける台数", EffectValue = Add(1, " 台", "+") },
            new LineFrontierNode { Id = "ln_slot_ship", Name = "出荷の増設", Group = LineFrontierGroup.Line, X = 2, Y = 5, Requires = "ln_bottleneck", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "slot", Summary = "出荷に置ける台数が増える", EffectLabel = "出荷に置ける台数", EffectValue = Add(1, " 台", "+") },
            new LineFrontierNode { Id = "ln_high", Name = "高 Lv の手当て", Group = LineFrontierGroup.Line, X = 0, Y = 6, Requires = "ln_slot_mine", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "speed", Summary = "Lv10 以上の設備が速くなる", EffectLabel = "Lv10 以上の設備の速さ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "ln_buffer2", Name = "置き場の拡張 II", Group = LineFrontierGroup.Line, X = -1, Y = 6, Requires = "ln_slot_mine", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "box", Summary = "工程の間の置き場にさらに多く置ける", EffectLabel = "置き場の上限", EffectValue = Pct(0.1, "+") },
            new LineFrontierNode { Id = "ln_perfect", Name = "完全なライン", Group = LineFrontierGroup.Line, X = 1, Y = 6, Requires = "ln_slot_ship", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "speed", Big = true, Summary = "いちばん遅い工程がずっと速くなる", EffectLabel = "いちばん遅い工程", EffectValue = On("+20%") },
            new LineFrontierNode { Id = "ln_speed2", Name = "ライン高速化 II", Group = LineFrontierGroup.Line, X = 0, Y = 7, Requires = "ln_high", Distance = 6, MaxLevel = 5, Costs = new[] { 12.0, 18, 24, 30, 36 }, Icon = "speed", Summary = "全部の工程がさらに速くなる", EffectLabel = "全工程の速さ", EffectValue = Pct(0.03, "+") },
            // ---- 守り ----
            new LineFrontierNode { Id = "gd_fault", Name = "障害の頻度", Group = LineFrontierGroup.Guard, X = -1, Y = 1, Requires = null, Distance = 1, MaxLevel = 2, Costs = new[] { 1.0, 2 }, Icon = "shield", Summary = "設備の障害が起きにくくなる", EffectLabel = "障害の起きやすさ", EffectValue = Pct(0.25, "−") },
            new LineFrontierNode { Id = "gd_weather", Name = "天候の頻度", Group = LineFrontierGroup.Guard, X = -2, Y = 2, Requires = "gd_fault", Distance = 2, MaxLevel = 2, Costs = new[] { 3.0, 5 }, Icon = "shield", Summary = "悪い天気が来にくくなる (晴れが長く続く)", EffectLabel = "悪い天気の起きやすさ", EffectValue = Pct(0.25, "−") },
            new LineFrontierNode { Id = "gd_quake", Name = "耐震", Group = LineFrontierGroup.Guard, X = -2, Y = 1, Requires = "gd_fault", Distance = 2, MaxLevel = 2, Costs = new[] { 3.0, 5 }, Icon = "shield", Summary = "地震 #111 のあとの故障 −20%／段", EffectLabel = "地震のあとの故障", EffectValue = Pct(0.2, "−") },
            new LineFrontierNode { Id = "gd_power", Name = "予備電源", Group = LineFrontierGroup.Guard, X = -3, Y = 3, Requires = "gd_weather", Distance = 3, MaxLevel = 2, Costs = new[] { 4.0, 6 }, Icon = "shield", Summary = "停電 #110 の直すための連打 −20%／段", EffectLabel = "直すための連打", EffectValue = Pct(0.2, "−") },
            new LineFrontierNode { Id = "gd_freeze", Name = "凍結の防止", Group = LineFrontierGroup.Guard, X = -3, Y = 2, Requires = "gd_weather", Distance = 3, MaxLevel = 2, Costs = new[] { 4.0, 6 }, Icon = "shield", Summary = "凍結 #113 の時間 −20%／段", EffectLabel = "凍結の時間", EffectValue = lv => $"{30 * (1 - 0.2 * lv):0} 秒" },
            new LineFrontierNode { Id = "gd_anchor", Name = "重力アンカー", Group = LineFrontierGroup.Guard, X = -2, Y = 3, Requires = "gd_weather", Distance = 3, MaxLevel = 1, Costs = new[] { 4.0 }, Icon = "shield", Summary = "重力異常 #108 の遅さ −30% → −20%", EffectLabel = "重力異常の遅さ", EffectValue = lv => lv == 0 ? "−30%" : "−20%" },
            new LineFrontierNode { Id = "gd_cleaner", Name = "掃除ロボ", Group = LineFrontierGroup.Guard, X = -4, Y = 4, Requires = "gd_power", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "shield", Summary = "宇宙ゴミ #114 が消えるまで −5 秒／段", EffectLabel = "宇宙ゴミが消えるまで", EffectValue = lv => $"{30 - 5 * lv} 秒" },
            new LineFrontierNode { Id = "gd_aim", Name = "迎撃の照準", Group = LineFrontierGroup.Guard, X = -4, Y = 3, Requires = "gd_power", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "shield", Summary = "宇宙海賊団襲来 #109 のミニゲームが少しやさしい", EffectLabel = "すり抜けたときのシールドの減り", EffectValue = Pct(0.2, "−") },
            new LineFrontierNode { Id = "gd_tether", Name = "重力の綱", Group = LineFrontierGroup.Guard, X = -3, Y = 4, Requires = "gd_power", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "shield", Summary = "ブラックホール #112 の引っぱり合いが少しやさしい", EffectLabel = "ブラックホールの引っぱり", EffectValue = Pct(0.15, "−") },
            new LineFrontierNode { Id = "gd_toll", Name = "略奪の値切り", Group = LineFrontierGroup.Guard, X = -4, Y = 2, Requires = "gd_freeze", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "discount", Summary = "海賊団に破られたときに取られる Cr −25%", EffectLabel = "破られたときに取られる Cr", EffectValue = lv => lv == 0 ? "持っている Cr の 25%" : "持っている Cr の 18.75%" },
            new LineFrontierNode { Id = "gd_repair", Name = "自己修復", Group = LineFrontierGroup.Guard, X = -5, Y = 5, Requires = "gd_cleaner", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "shield", Summary = "設備の障害が早く直る", EffectLabel = "障害が直るまで", EffectValue = lv => lv == 0 ? $"{LineEvents.FaultNaturalSeconds:0}秒" : $"{RepairSecondsAt(lv):0}秒" },
            new LineFrontierNode { Id = "gd_pirate", Name = "海賊よけ", Group = LineFrontierGroup.Guard, X = -4, Y = 5, Requires = "gd_cleaner", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "shield", Summary = "宇宙海賊団襲来が来にくい −25%", EffectLabel = "宇宙海賊団の来やすさ", EffectValue = lv => lv == 0 ? "そのまま" : "−25%" },
            new LineFrontierNode { Id = "gd_hole", Name = "重力の観測", Group = LineFrontierGroup.Guard, X = -5, Y = 4, Requires = "gd_cleaner", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "shield", Summary = "ブラックホールが来にくい −25%", EffectLabel = "ブラックホールの来やすさ", EffectValue = lv => lv == 0 ? "そのまま" : "−25%" },
            new LineFrontierNode { Id = "gd_wall", Name = "鉄壁", Group = LineFrontierGroup.Guard, X = -6, Y = 6, Requires = "gd_repair", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "shield", Big = true, Summary = "惑星ごとに、最初の悪い天気か障害を1回だけ防ぐ", EffectLabel = "悪いイベント", EffectValue = On("惑星ごとに1回防ぐ") },
            // ---- 立ち上げ ----
            new LineFrontierNode { Id = "la_credits", Name = "着陸資金", Group = LineFrontierGroup.Launch, X = -1, Y = 0, Requires = null, Distance = 1, MaxLevel = 3, Costs = new[] { 1.0, 2, 3 }, Icon = "credits", Summary = "惑星に着いたときのお金が増える", EffectLabel = "始めのお金", EffectValue = Add(50, " Cr", "+") },
            new LineFrontierNode { Id = "la_vet_mine", Name = "熟練工・採掘", Group = LineFrontierGroup.Launch, X = -2, Y = 0, Requires = "la_credits", Distance = 2, MaxLevel = 1, Costs = new[] { 3.0 }, Icon = "slot", Summary = "惑星に着いたとき、採掘に Lv2 の設備が1台増える (空きがあれば)", EffectLabel = "着いたとき", EffectValue = On("採掘に Lv2 を1台") },
            new LineFrontierNode { Id = "la_vet_smelt", Name = "熟練工・精錬", Group = LineFrontierGroup.Launch, X = -3, Y = 0, Requires = "la_credits", Distance = 2, MaxLevel = 1, Costs = new[] { 3.0 }, Icon = "slot", Summary = "惑星に着いたとき、精錬に Lv2 の設備が1台増える (空きがあれば)", EffectLabel = "着いたとき", EffectValue = On("精錬に Lv2 を1台") },
            new LineFrontierNode { Id = "la_vet_process", Name = "熟練工・加工", Group = LineFrontierGroup.Launch, X = -3, Y = -1, Requires = "la_vet_mine", Distance = 3, MaxLevel = 1, Costs = new[] { 4.0 }, Icon = "slot", Summary = "惑星に着いたとき、加工に Lv2 の設備が1台増える (空きがあれば)", EffectLabel = "着いたとき", EffectValue = On("加工に Lv2 を1台") },
            new LineFrontierNode { Id = "la_vet_assemble", Name = "熟練工・組立", Group = LineFrontierGroup.Launch, X = -3, Y = 1, Requires = "la_vet_mine", Distance = 3, MaxLevel = 1, Costs = new[] { 4.0 }, Icon = "slot", Summary = "惑星に着いたとき、組立に Lv2 の設備が1台増える (空きがあれば)", EffectLabel = "着いたとき", EffectValue = On("組立に Lv2 を1台") },
            new LineFrontierNode { Id = "la_vet_ship", Name = "熟練工・出荷", Group = LineFrontierGroup.Launch, X = -4, Y = 0, Requires = "la_vet_smelt", Distance = 3, MaxLevel = 1, Costs = new[] { 4.0 }, Icon = "slot", Summary = "惑星に着いたとき、出荷に Lv2 の設備が1台増える (空きがあれば)", EffectLabel = "着いたとき", EffectValue = On("出荷に Lv2 を1台") },
            new LineFrontierNode { Id = "la_kit_repair", Name = "修理キット持参", Group = LineFrontierGroup.Launch, X = -4, Y = -1, Requires = "la_vet_process", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "box", Planned = true, Summary = "ランの始めに応急修理キット C02 を 1 つ持っている (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "la_kit_box", Name = "設備の箱持参", Group = LineFrontierGroup.Launch, X = -4, Y = 1, Requires = "la_vet_assemble", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "box", Planned = true, Summary = "ランの始めに設備の箱 C04 を 1 つ持っている (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "la_early_shop", Name = "早い初回ショップ", Group = LineFrontierGroup.Launch, X = -5, Y = 0, Requires = "la_vet_ship", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "clock", Summary = "惑星に着いて最初のスキルショップが早く開く", EffectLabel = "最初のショップ", EffectValue = lv => lv == 0 ? "着いて1分後" : $"{60 - EarlyShopPerLevel * lv:0}秒後" },
            new LineFrontierNode { Id = "la_credits2", Name = "着陸資金 II", Group = LineFrontierGroup.Launch, X = -5, Y = -1, Requires = "la_vet_ship", Distance = 4, MaxLevel = 3, Costs = new[] { 6.0, 9, 12 }, Icon = "credits", Summary = "惑星に着いたときのお金がさらに増える", EffectLabel = "始めのお金", EffectValue = Add(150, " Cr", "+") },
            new LineFrontierNode { Id = "la_master_mine", Name = "名工・採掘", Group = LineFrontierGroup.Launch, X = -5, Y = 1, Requires = "la_kit_box", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "slot", Summary = "惑星に着いたとき、採掘に Lv3 の設備が1台増える (熟練工の代わり)", EffectLabel = "着いたとき", EffectValue = On("採掘に Lv3 を1台") },
            new LineFrontierNode { Id = "la_master_smelt", Name = "名工・精錬", Group = LineFrontierGroup.Launch, X = -5, Y = -2, Requires = "la_kit_repair", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "slot", Summary = "惑星に着いたとき、精錬に Lv3 の設備が1台増える (熟練工の代わり)", EffectLabel = "着いたとき", EffectValue = On("精錬に Lv3 を1台") },
            new LineFrontierNode { Id = "la_rush", Name = "出だしの勢い", Group = LineFrontierGroup.Launch, X = -5, Y = 2, Requires = "la_kit_box", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "speed", Summary = "惑星に着いたとき、アイテム「ライン ×2」が30秒効く", EffectLabel = "着いたとき", EffectValue = On("ライン ×2 を30秒") },
            new LineFrontierNode { Id = "la_kit_merge", Name = "合成キット持参", Group = LineFrontierGroup.Launch, X = -6, Y = 0, Requires = "la_early_shop", Distance = 5, MaxLevel = 1, Costs = new[] { 8.0 }, Icon = "box", Planned = true, Summary = "ランの始めに合成キット C11 を 1 つ持っている (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "la_deft", Name = "着陸の手際", Group = LineFrontierGroup.Launch, X = -6, Y = -1, Requires = "la_master_smelt", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "slot", Big = true, Summary = "惑星に着いたとき、全部の工程に Lv3 の設備が1台ずつ増える", EffectLabel = "着いたとき", EffectValue = On("全工程に Lv3 を1台") },
            new LineFrontierNode { Id = "la_master_process", Name = "名工・加工", Group = LineFrontierGroup.Launch, X = -7, Y = 0, Requires = "la_kit_merge", Distance = 6, MaxLevel = 1, Costs = new[] { 12.0 }, Icon = "slot", Summary = "惑星に着いたとき、加工に Lv3 の設備が1台増える (熟練工の代わり)", EffectLabel = "着いたとき", EffectValue = On("加工に Lv3 を1台") },
            // ---- レア ----
            new LineFrontierNode { Id = "rr_finder", Name = "レア探知機", Group = LineFrontierGroup.Rare, X = -1, Y = -1, Requires = null, Distance = 1, MaxLevel = 3, Costs = new[] { 1.0, 2, 3 }, Icon = "rare", Summary = "ショップにレア設備が出やすくなる", EffectLabel = "レアの出やすさ", EffectValue = Pct(0.1, "+") },
            new LineFrontierNode { Id = "rr_epic", Name = "エピックの気配", Group = LineFrontierGroup.Rare, X = -2, Y = -2, Requires = "rr_finder", Distance = 2, MaxLevel = 3, Costs = new[] { 3.0, 5, 7 }, Icon = "rare", Summary = "エピック・伝説の設備が出やすくなる", EffectLabel = "エピック以上の出やすさ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "rr_chest", Name = "宝箱の鍵", Group = LineFrontierGroup.Rare, X = -2, Y = -1, Requires = "rr_finder", Distance = 2, MaxLevel = 2, Costs = new[] { 3.0, 5 }, Icon = "rare", Summary = "海賊の落とし物の中身がレア以上 +15%／段", EffectLabel = "宝箱からレア設備", EffectValue = Pct(0.15, "+") },
            new LineFrontierNode { Id = "rr_polish", Name = "レア設備の磨き", Group = LineFrontierGroup.Rare, X = -3, Y = -3, Requires = "rr_epic", Distance = 3, MaxLevel = 3, Costs = new[] { 4.0, 6, 8 }, Icon = "rare", Summary = "レア設備の速さの倍率が上がる (×1.5 → ×1.6 など)", EffectLabel = "レア設備の倍率", EffectValue = lv => lv == 0 ? "そのまま" : $"+{0.1 * lv:0.0}" },
            new LineFrontierNode { Id = "rr_shop", Name = "レアショップの常連", Group = LineFrontierGroup.Rare, X = -3, Y = -2, Requires = "rr_epic", Distance = 3, MaxLevel = 2, Costs = new[] { 4.0, 6 }, Icon = "discount", Planned = true, Summary = "レア設備ショップ #104 の値段 −10%／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "rr_legend", Name = "伝説の噂", Group = LineFrontierGroup.Rare, X = -2, Y = -3, Requires = "rr_epic", Distance = 3, MaxLevel = 2, Costs = new[] { 4.0, 6 }, Icon = "rare", Summary = "ショップに伝説の設備が出る確率が増える (0.5% → 1.5%)", EffectLabel = "伝説の出る確率", EffectValue = lv => lv == 0 ? "そのまま" : $"+{lv}%" },
            new LineFrontierNode { Id = "rr_upgrade", Name = "レア設備の強化", Group = LineFrontierGroup.Rare, X = -4, Y = -4, Requires = "rr_polish", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "rare", Summary = "レア設備も Lv5 から先を素材で強化できる（取るまでは、レア設備は強化できない）", EffectLabel = "レア設備の強化", EffectValue = lv => lv > 0 ? "できる" : "できない" },
            new LineFrontierNode { Id = "rr_demerit", Name = "デメリットの緩和", Group = LineFrontierGroup.Rare, X = -4, Y = -3, Requires = "rr_polish", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "shield", Planned = true, Summary = "デメリット設備の困るところ −20%／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "rr_lift", Name = "底上げ", Group = LineFrontierGroup.Rare, X = -3, Y = -4, Requires = "rr_polish", Distance = 4, MaxLevel = 2, Costs = new[] { 6.0, 9 }, Icon = "rare", Planned = true, Summary = "コモンのアイテムが 10% でレアになる／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "rr_key", Name = "レアの鍵の名手", Group = LineFrontierGroup.Rare, X = -4, Y = -2, Requires = "rr_shop", Distance = 4, MaxLevel = 1, Costs = new[] { 6.0 }, Icon = "rare", Planned = true, Summary = "レアの鍵 C12 でエピックになる (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "rr_upgrade_cost", Name = "レアの強化割引", Group = LineFrontierGroup.Rare, X = -5, Y = -5, Requires = "rr_upgrade", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "discount", Planned = true, Summary = "レア設備の強化に使う素材 −10%／段 (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
            new LineFrontierNode { Id = "rr_epic2", Name = "エピックの気配 II", Group = LineFrontierGroup.Rare, X = -4, Y = -5, Requires = "rr_upgrade", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "rare", Summary = "エピック・伝説の設備がさらに出やすくなる", EffectLabel = "エピック以上の出やすさ", EffectValue = Pct(0.05, "+") },
            new LineFrontierNode { Id = "rr_legend2", Name = "伝説の噂 II", Group = LineFrontierGroup.Rare, X = -5, Y = -4, Requires = "rr_upgrade", Distance = 5, MaxLevel = 2, Costs = new[] { 8.0, 12 }, Icon = "rare", Summary = "ショップに伝説の設備が出る確率がさらに増える", EffectLabel = "伝説の出る確率", EffectValue = lv => lv == 0 ? "そのまま" : $"+{lv}%" },
            new LineFrontierNode { Id = "rr_forge", Name = "伝説の工房", Group = LineFrontierGroup.Rare, X = -6, Y = -6, Requires = "rr_upgrade_cost", Distance = 7, MaxLevel = 1, Costs = new[] { 20.0 }, Icon = "rare", Big = true, Planned = true, Summary = "1 回のランで 1 回だけ、選んだ設備を伝説にできる (追加予定)", EffectLabel = "効き目", EffectValue = lv => "—" },
        };

        private static Dictionary<string, LineFrontierNode> _byId;

        public static LineFrontierNode Find(string id)
        {
            if (id == null) return null;
            if (_byId == null)
            {
                var d = new Dictionary<string, LineFrontierNode>();
                foreach (var n in Nodes) d[n.Id] = n;
                _byId = d;
            }
            return _byId.TryGetValue(id, out var x) ? x : null;
        }

        public static string GroupName(LineFrontierGroup g) => g switch
        {
            LineFrontierGroup.Event => "イベント",
            LineFrontierGroup.Shop => "ショップとアイテム",
            LineFrontierGroup.Ship => "稼ぎと船",
            LineFrontierGroup.Merge => "マージと強化",
            LineFrontierGroup.Line => "ライン",
            LineFrontierGroup.Guard => "守り",
            LineFrontierGroup.Launch => "立ち上げ",
            _ => "レア"
        };

        /// <summary>距離 distance (大ノードは 7) で maxLevel 段のノードの値段 (段ごと)。</summary>
        public static double[] CostsFor(int distance, int maxLevel)
        {
            if (distance >= 7) return new[] { 20.0 };
            (double first, double step) = distance switch { 1 => (1.0, 1.0), 2 => (3.0, 2.0), 3 => (4.0, 2.0), 4 => (6.0, 3.0), 5 => (8.0, 4.0), _ => (12.0, 6.0) };
            var c = new double[Math.Max(1, maxLevel)];
            for (int i = 0; i < c.Length; i++) c[i] = first + step * i;
            return c;
        }

        /// <summary>初めて脱出するか酸素が切れたら開ける (それまでは鍵付き。実績の開拓データは先に貯まる)。</summary>
        public static bool Unlocked(LineState s) => s != null && (s.Escapes > 0 || s.Retries > 0);

        public static int Level(LineState s, string id)
            => s != null && id != null && s.FrontierTree.TryGetValue(id, out var v) ? Math.Max(0, v) : 0;

        private static bool Has(LineState s, string id) => Level(s, id) > 0;

        /// <summary>次の段の値段 (整数)。上げきっていれば -1。</summary>
        public static double NextCost(LineState s, LineFrontierNode n)
        {
            if (n == null) return -1;
            int lv = Level(s, n.Id);
            if (lv >= n.MaxLevel) return -1;
            return n.Costs[Math.Min(lv, n.Costs.Length - 1)];
        }

        public static bool Maxed(LineState s, LineFrontierNode n) => n != null && Level(s, n.Id) >= n.MaxLevel;

        /// <summary>
        /// 前提を満たしているか (前のノードを1段以上買った。開拓本部から直ならいつでも)。
        /// 前のノードが追加予定なら、その前提を満たしていれば通り抜けられる。
        /// </summary>
        public static bool RequirementMet(LineState s, LineFrontierNode n)
        {
            for (int guard = 0; n != null && guard < 32; guard++)
            {
                if (n.Requires == null) return true;
                var req = Find(n.Requires);
                if (req == null) return true;
                if (Level(s, req.Id) >= 1) return true;
                if (!req.Planned) return false;
                n = req;
            }
            return false;
        }

        /// <summary>マップでの見え方。</summary>
        public static LineFrontierLook LookOf(LineState s, LineFrontierNode n)
        {
            if (!RequirementMet(s, n))
                return RequirementMet(s, Find(n.Requires)) ? LineFrontierLook.Waiting : LineFrontierLook.Hidden;
            if (n.Planned) return LineFrontierLook.Planned;
            if (Maxed(s, n)) return LineFrontierLook.Bought;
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

        /// <summary>買った段の合計 (実績に使う)。</summary>
        public static int LevelsBought(LineState s) => Progress(s).levels;

        /// <summary>無くしたノードの段の値段の合計 (読み込みで開拓データとして返す)。知らない Id は 0。</summary>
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

        /// <summary>買った段の合計と、全部の段の合計 (分類ごと。追加予定は除く)。</summary>
        public static (int bought, int total) GroupLevels(LineState s, LineFrontierGroup g)
        {
            int b = 0, t = 0;
            foreach (var n in Nodes)
                if (n.Group == g && !n.Planned) { b += Level(s, n.Id); t += n.MaxLevel; }
            return (b, t);
        }

        // ================= 効き目 =================

        // ---- 立ち上げ ----
        public static double StartCreditsAt(int lv, int lv2 = 0) => LineDefs.StartCredits + CreditsPerLevel * lv + Credits2PerLevel * lv2;
        public static double StartCredits(LineState s) => StartCreditsAt(Level(s, Credits), Level(s, Credits2));

        /// <summary>最初のスキルショップを早める秒数 (早い初回ショップ)。</summary>
        public static double EarlyShopSeconds(LineState s) => EarlyShopPerLevel * Level(s, EarlyShop);

        // ---- マージと強化 (Lv30 化) ----
        /// <summary>
        /// 設備の最高 Lv。はじめは Lv5 (マージで届くところ) で、職人の上限 I〜V の段の合計だけ上がる (最高 Lv30)。
        /// 強化 (LineShop.TryUpgrade) とボトルネック強化のアイテムはこれより上に上げない。上限より上の設備はそのまま残る。
        /// </summary>
        public static int TierCap(LineState s)
        {
            int cap = LineDefs.MergeMaxTier;
            foreach (var id in TierCapNodes) cap += Level(s, id);
            return Math.Min(LineDefs.MaxTier, cap);
        }

        /// <summary>レア設備を強化できるか (レア設備の強化 R41。取るまではふつうの設備だけ強化できる)。</summary>
        public static bool CanUpgradeRare(LineState s) => Has(s, RareUpgrade);

        /// <summary>着いたときに置く設備の段位 (熟練工 Lv2・名工と着陸の手際 Lv3。無ければ 0)。種類は工程の設備の種類。</summary>
        public static int LandingTier(LineState s, FacilityKind kind)
        {
            if (Has(s, Deft)) return 3;
            string k = KindKey(kind);
            if (k == null) return 0;
            if (Has(s, "la_master_" + k)) return 3;
            return Has(s, "la_vet_" + k) ? 2 : 0;
        }

        private static string KindKey(FacilityKind kind) => kind switch
        {
            FacilityKind.Miner => "mine",
            FacilityKind.Smelter => "smelt",
            FacilityKind.Processor => "process",
            FacilityKind.Assembler => "assemble",
            FacilityKind.Port => "ship",
            _ => null,
        };

        /// <summary>
        /// 惑星に着いたとき (脱出のあと、着いたときの形を覚える前) に呼ぶ: 熟練工・名工・着陸の手際の設備を置く (空きがあれば1台ずつ)。
        /// 酸素切れのやり直しでは、着いたときの形 (これを置いた後) に戻すので呼ばない。
        /// </summary>
        public static void Land(LineState n)
        {
            if (n?.Layout == null) return;
            n.EnsureShape();
            foreach (var def in n.Layout.Stages)
            {
                int tier = LandingTier(n, LineScreen.Machine(def));
                if (tier <= 0 || !LineShop.HasFreeSlot(n, def.Id)) continue;
                n.Units[def.Id].Add(LineUnit.Make(tier, 0));
                LineUnit.SortDesc(n.Units[def.Id]);
                n.BestTier = Math.Max(n.BestTier, tier);
            }
        }

        /// <summary>
        /// 惑星に着いたとき・酸素切れでやり直したときの最後に呼ぶ: 船の下準備 (船の完成度が少し進んだ状態 = 稼いだ額を目標の数% に) と、
        /// 出だしの勢い (「ライン ×2」が30秒効く)。
        /// </summary>
        public static void Arrive(LineState n)
        {
            if (n == null || n.FrontierTree.Count == 0) return;
            double head = HeadStartOf(n);
            if (head > 0) n.Earned = Math.Max(n.Earned, Math.Floor(n.ShipNeed * head));
            if (Has(n, Rush)) n.Boosts[LineItems.LineBoost] = Math.Max(LineItems.BoostLeft(n, LineItems.LineBoost), RushSeconds);
        }

        // ---- 稼ぎと船 ----
        public static double PriceMultiplier(LineState s) => Math.Max(0.1, 1.0 - DiscountPerLevel * (Level(s, Discount) + Level(s, Discount2)));

        /// <summary>出荷品の売値の倍率 (出荷の値上げ I・II、まとめ売り、黄金の荷 (平均))。</summary>
        public static double SaleMultiplier(LineState s)
            => (1.0 + SalePerLevel * (Level(s, Sale) + Level(s, Sale2))) * (1.0 + BulkPerLevel * Level(s, Bulk)) * (1.0 + GoldenPerLevel * Level(s, Golden));

        public static double HullMultiplierAt(int lv, bool voyage = false) => Math.Max(0.1, 1.0 - HullPerLevel * lv) * (voyage ? VoyageHull : 1.0);
        public static double HullMultiplier(LineState s) => HullMultiplierAt(Level(s, Hull), Has(s, Voyage));

        /// <summary>着いたときの船の完成度 (船の下準備 I・II。0..1)。</summary>
        public static double HeadStartOf(LineState s) => HeadStartPerLevel * (Level(s, HeadStart) + Level(s, HeadStart2));

        /// <summary>利子: InterestSeconds 秒ごとに持っている Cr に掛ける割合。</summary>
        public static double InterestRate(LineState s) => InterestPerLevel * Level(s, Interest);

        /// <summary>脱出でもらう開拓データの上乗せ (開拓の記録 I・II、大航海の船)。行の名前と数。</summary>
        public static List<(string label, double points)> EscapeBonuses(LineState s)
        {
            var list = new List<(string, double)>();
            if (s == null) return list;
            if (Has(s, Record) && s.Planet >= 3) list.Add(("開拓の記録", 1));
            if (Has(s, Record2) && s.Planet >= 6) list.Add(("開拓の記録 II", 1));
            if (Has(s, Voyage)) list.Add(("大航海の船", 1));
            return list;
        }

        // ---- ライン ----
        /// <summary>全工程の速さ (ライン高速化 I・II)。</summary>
        public static double SpeedMultiplier(LineState s) => 1.0 + SpeedPerLevel * (Level(s, Speed) + Level(s, Speed2));

        /// <summary>その工程の速さ (全工程 × 工程の種類ごとの増速)。</summary>
        public static double StageSpeedMultiplier(LineState s, string stage)
        {
            double m = SpeedMultiplier(s);
            var def = s?.Layout?.Get(stage);
            string k = def == null ? null : KindKey(LineScreen.Machine(def));
            return k == null ? m : m * (1.0 + StageSpeedPerLevel * Level(s, "ln_" + k));
        }

        /// <summary>その工程に置ける台数の上乗せ (採掘の増設 など)。</summary>
        public static int StageSlotBonus(LineState s, string stage)
        {
            var def = s?.Layout?.Get(stage);
            string k = def == null ? null : KindKey(LineScreen.Machine(def));
            return k == null ? 0 : Level(s, "ln_slot_" + k);
        }

        /// <summary>置き場の上限の倍率 (置き場の拡張 I・II)。</summary>
        public static double BufferMultiplier(LineState s) => 1.0 + BufferPerLevel * (Level(s, Buffer) + Level(s, Buffer2));

        /// <summary>いちばん遅い工程に掛ける倍率 (律速の手当て・完全なライン)。</summary>
        public static double BottleneckMultiplier(LineState s)
            => (1.0 + BottleneckPerLevel * Level(s, Bottleneck)) * (Has(s, Perfect) ? 1.0 + PerfectBonus : 1.0);

        /// <summary>
        /// 設備1台の速さに掛ける倍率 (合成の技術: Lv5 までの1段の倍率 +0.1/段、高Lvの手当て: Lv10 以上 +5%/段、レア設備の磨き: レアの倍率 +0.1/段)。
        /// mergeMultiplier は今のマージの倍率 (LineTree.MergeMultiplier)。
        /// </summary>
        public static double UnitFactor(LineState s, int unit, double mergeMultiplier)
        {
            if (s == null || s.FrontierTree.Count == 0) return 1.0;
            int tier = LineUnit.Tier(unit), rarity = LineUnit.Rarity(unit);
            double f = 1.0;
            int tech = Level(s, MergeTech);
            if (tech > 0 && tier > 1)
                f *= Math.Pow((mergeMultiplier + MergeTechPerLevel * tech) / mergeMultiplier, Math.Min(tier, MergeTechUpTo) - 1);
            int high = Level(s, HighLv);
            if (high > 0 && tier >= HighLvFrom) f *= 1.0 + HighLvPerLevel * high;
            int polish = Level(s, Polish);
            if (polish > 0 && rarity > 0)
            {
                double r = LineUnit.RareMultiplier(rarity);
                f *= (r + PolishPerLevel * polish) / r;
            }
            return f;
        }

        // ---- マージと強化 ----
        /// <summary>マージで戻る割合 (その工程の次の1台の値段に掛ける)。</summary>
        public static double MergeRefundRate(LineState s) => MergeRefundPerLevel * (Level(s, MergeRefund) + Level(s, MergeRefund2));
        /// <summary>マージで2段上がる確率の上乗せ (段飛ばしの勘 I・II、合成の極意)。</summary>
        public static double SkipChance(LineState s) => SkipPerLevel * (Level(s, Skip) + Level(s, Skip2)) + (Has(s, Master) ? MasterSkip : 0);
        /// <summary>ショップで買った設備が1つ上の Lv で届く確率 (仕込み I・II)。</summary>
        public static double PrepChance(LineState s) => PrepPerLevel * (Level(s, Prep) + Level(s, Prep2));

        /// <summary>連鎖の勢い: マージした工程のしばらくの速さ (s.Boosts に "chain:工程" で秒数を持つ)。</summary>
        public static string ChainKey(string stage) => "chain:" + stage;
        public static double ChainMultiplier(LineState s, string stage)
        {
            int lv = Level(s, Chain);
            return lv > 0 && stage != null && LineItems.BoostLeft(s, ChainKey(stage)) > 0 ? 1.0 + ChainPerLevel * lv : 1.0;
        }

        /// <summary>マージしたときに呼ぶ (LineShop.TryMerge): マージ還元と連鎖の勢い。</summary>
        public static void OnMerge(LineState s, string stage)
        {
            if (s == null || s.FrontierTree.Count == 0) return;
            double r = MergeRefundRate(s);
            if (r > 0)
            {
                double back = Math.Round(LineShop.Price(s, stage) * r);
                s.Credits += back;
            }
            if (Has(s, Chain)) s.Boosts[ChainKey(stage)] = ChainSeconds;
        }

        // ---- ショップとアイテム ----
        public static int CardBonus(LineState s) => Level(s, ShopStock) + Level(s, ShopEye);
        public static double RerollMultiplier(LineState s) => Math.Max(0, 1.0 - RerollPerLevel * Level(s, Reroll) - Reroll2PerLevel * Level(s, Reroll2));
        public static int FreeRerolls(LineState s) => Level(s, FreeReroll);
        public static double SkillPriceMultiplier(LineState s) => Math.Max(0.1, 1.0 - SkillDiscountPerLevel * Level(s, SkillDiscount));
        public static bool FreeCard(LineState s) => Has(s, Patron);
        public static double ItemSecondsMultiplier(LineState s) => 1.0 + ItemTimePerLevel * (Level(s, ItemTime) + Level(s, ItemTime2));
        /// <summary>交易UFOの品の値段の倍率 (品物の値引き。お得意さまは、この惑星でまだ何も買っていなければ2割引き)。</summary>
        public static double ItemPriceMultiplier(LineState s)
        {
            double m = Math.Max(0.1, 1.0 - ItemPricePerLevel * Level(s, ItemPrice));
            if (Has(s, FirstItem) && s.UfoSold.Count == 0) m *= 1.0 - FirstItemDiscount;
            return m;
        }

        // ---- 守り ----
        /// <summary>障害の起きやすさの倍率 (障害の頻度: −25%/段)。障害と障害の間は、これで割る。</summary>
        public static double FaultRateMultiplier(LineState s) => Math.Max(0.25, 1.0 - FaultRatePerLevel * Level(s, FaultRate));
        /// <summary>悪い天気の起きやすさの倍率 (天候の頻度)。晴れの長さは、これで割る。</summary>
        public static double WeatherRateMultiplier(LineState s) => Math.Max(0.25, 1.0 - WeatherRatePerLevel * Level(s, WeatherRate));
        /// <summary>自己修復: 障害が直るまでの秒数 (1段 20秒、2段 10秒。買っていなければ自然に直る 45秒)。</summary>
        public static double RepairSecondsAt(int lv) => lv <= 0 ? LineEvents.FaultNaturalSeconds : lv == 1 ? 20 : 10;
        public static double RepairSeconds(LineState s) => RepairSecondsAt(Level(s, Repair));
        public static bool HasIronWall(LineState s) => Has(s, IronWall);

        // ---- レア ----
        /// <summary>ショップの設備のカードがそのレア度になる割合への倍率 (レア探知機・エピックの気配 I・II)。</summary>
        public static double RareWeightMultiplier(LineState s, int rarity)
        {
            double m = 1.0 + RarePerLevel * Level(s, RareFinder);
            if (rarity >= 2) m *= 1.0 + EpicPerLevel * (Level(s, Epic) + Level(s, Epic2));
            return m;
        }
        /// <summary>伝説の出る確率に足す割合 (伝説の噂 I・II: +1%/段)。</summary>
        public static double LegendBonus(LineState s) => LegendPerLevel * (Level(s, Legend) + Level(s, Legend2));

        // ================= 船の目標 =================

        /// <summary>何周目か (惑星0〜3 が 0、惑星4〜7 が 1)。</summary>
        public static int Lap(int planet) => Math.Max(0, planet) / LineLayouts.PlanetOrder.Count;

        /// <summary>
        /// 周回でどれだけ大きくなったか (1周目 ×1)。周の締めくくりのエリュシオンの目標で比べる
        /// (残ったクレジットを開拓ポイントにするときの、1点あたりの Cr に使う)。
        /// </summary>
        public static double LapMultiplier(int planet)
        {
            var last = LineLayouts.PlanetOrder[LineLayouts.PlanetOrder.Count - 1];
            return BaseNeed(last, Lap(planet)) / last.ShipRequirement;
        }

        /// <summary>周回 lap (0 = 1周目) の、工場 l の船の目標 (開拓ツリーなどの割引の前)。</summary>
        public static double BaseNeed(LineLayout l, int lap)
        {
            if (l == null) return 0;
            if (lap <= 0) return l.ShipRequirement;
            return l.ShipRequirementLap2 * Math.Pow(LapGrowth, lap - 1);
        }

        /// <summary>
        /// 船の目標 (Cr) = 周回ごとの工場の目標 (<see cref="BaseNeed"/>) × 船体設計の最適化・大航海の船 (整数に丸める。1以上)。
        /// 開拓ツリーで買った分は、遊んでいる途中の惑星にもすぐ効く。
        /// </summary>
        public static double ShipNeed(LineState s)
        {
            if (s == null) return 0;
            double need = ShipNeedAt(s.Layout, s.Planet, HullMultiplier(s));
            double m = LineProtocols.ShipNeedMultiplier(s); // 軽量船体 (Issue #132)
            return m >= 1.0 ? need : Math.Max(1, Math.Round(need * m));
        }

        public static double ShipNeedAt(LineLayout l, int planet, double hullMultiplier = 1.0)
            => Math.Max(1, Math.Round(BaseNeed(l, Lap(planet)) * hullMultiplier));

        // ---- 画面 (詳細の「今 → 買った後」) ----
        public static string EffectNow(LineState s, LineFrontierNode n) => n.EffectValue(Level(s, n.Id));
        public static string EffectAfter(LineState s, LineFrontierNode n) => n.EffectValue(Math.Min(n.MaxLevel, Level(s, n.Id) + 1));
    }
}

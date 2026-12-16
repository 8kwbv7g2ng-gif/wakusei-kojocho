using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>着陸プロトコルの分類 (カードの右上の札)。</summary>
    public enum LineProtocolGroup { Line, Merge, Money, Shop, OxygenShip, Event, Cost }

    /// <summary>着陸プロトコル1種類 (Issue #132)。段 1〜3 (I・II・III) で効き目が強くなる。重ねられないものは段 1 だけ。</summary>
    public sealed class LineProtocolDef
    {
        public string Id;
        public string Name;
        /// <summary>1 レア / 2 エピック / 3 伝説 (LineUnit のレア度と同じ数え方)。</summary>
        public int Rarity;
        public LineProtocolGroup Group;
        /// <summary>アイコンの右下の小さな札 (×1.5 など)。</summary>
        public string Badge;
        /// <summary>段ごとの効き目 (1〜3段。重ねられないものは1つ)。</summary>
        public string[] Effects;
        /// <summary>段ごとの短い値 (「重ねると ×2 → ×3 → ×4」の並び)。重ねられないものは null。</summary>
        public string[] Steps;
        /// <summary>代償 (無ければ null)。重ねても変わらない。</summary>
        public string Cost;
        /// <summary>引きに出さない理由 (仕組みがまだ無いもの。null なら出る)。</summary>
        public string NotReady;

        public int MaxLevel => Effects.Length;
        public bool Stackable => MaxLevel > 1;
        public bool Ready => NotReady == null;
        public string EffectAt(int level) => Effects[Math.Max(1, Math.Min(MaxLevel, level)) - 1];
        public string StackText => !Stackable ? "重ねられない"
            : string.Join(" → ", Steps) + (Cost != null ? "（代償はそのまま）" : "");
    }

    /// <summary>
    /// 着陸プロトコル (Issue #132。モック Tools/design-mock-landing-protocol)。
    /// - 惑星に着いたとき (はじめから・脱出) に3枚から1つ、無料で選ぶ。入れ替えは無い。選んでいる間は酸素も工場も止まる
    /// - 選んだものはラン (はじめからの1回の遊び) が終わるまで効き、惑星ごとにたまる。同じものを選ぶと II・III と強くなる
    /// - 引きは レア 60% / エピック 32% / 伝説 8% (<see cref="RarityWeights"/>)。上げきったもの・重ねられないもので持っているものは出ない
    /// - 酸素切れのやり直しでは選び直さない (着いたときに選んだものはそのまま)
    /// 30種のうち、仕組みがまだ無い2種 (Lv6 からの素材・Lv6 からの倍率) は引きに出さない (<see cref="LineProtocolDef.NotReady"/>)。
    /// 数はモックの仮の値。モックに重ねたときの値が無いものは、ここで決めた仮の値。
    /// Issue #180: 倍率系 (×2・×3 など) は強すぎた (5 惑星ぶん掛け合わさり、試算でエリュシオンが平均 1.4 分で終わった) ので
    /// 1 段で ×1.2〜×1.5 ほどに下げた。変更前の値は各所の (変更前 …) に残す。
    /// </summary>
    public static class LineProtocols
    {
        public const int Choices = 3;
        public static readonly (int Rarity, double Weight)[] RarityWeights = { (1, 0.60), (2, 0.32), (3, 0.08) };

        public const string FullThrottle = "P01", BottleneckFix = "P02", DoubleMine = "P03", DirectBelt = "P04", ExtraSlot = "P05",
            StartBoost = "P06", FullSync = "P07", RankWind = "P08", AutoMerge = "P09", LuckyMerge = "P10", BornLv3 = "P11",
            Alchemy = "P12", HighResonance = "P13", HighPrice = "P14", HalfPrice = "P15", Compound = "P16", GoldenRule = "P17",
            WideShop = "P18", LongItems = "P19", BigCargo = "P20", RareGuide = "P21", SaveAir = "P22", LightHull = "P23",
            LuckyStars = "P24", EventAmp = "P25", LastStand = "P26", FocusMine = "P27", Loan = "P28", GlassCannon = "P29", Gamble = "P30";

        private static LineProtocolDef D(string id, string name, int rarity, LineProtocolGroup g, string badge, string[] effects,
            string[] steps = null, string cost = null, string notReady = null)
            => new LineProtocolDef { Id = id, Name = name, Rarity = rarity, Group = g, Badge = badge, Effects = effects, Steps = steps, Cost = cost, NotReady = notReady };

        private static string[] E(params string[] a) => a;

        public static readonly IReadOnlyList<LineProtocolDef> All = new[]
        {
            D(FullThrottle, "全開運転", 2, LineProtocolGroup.Line, "×1.2", E("全工程の速さ ×1.2", "全工程の速さ ×1.35", "全工程の速さ ×1.5"), E("×1.2", "×1.35", "×1.5")),
            D(BottleneckFix, "律速の自動補正", 3, LineProtocolGroup.Line, "×1.3", E("いちばん遅い工程は、いつも速さ ×1.3", "いちばん遅い工程は、いつも速さ ×1.45", "いちばん遅い工程は、いつも速さ ×1.6"), E("×1.3", "×1.45", "×1.6")),
            D(DoubleMine, "二重採掘", 1, LineProtocolGroup.Line, "×1.5", E("採掘で出る数 ×1.5", "採掘で出る数 ×2", "採掘で出る数 ×2.5"), E("×1.5", "×2", "×2.5")),
            D(DirectBelt, "直結コンベア", 2, LineProtocolGroup.Line, "∞", E("工程の間の置き場の上限なし。満杯で止まらない")),
            D(ExtraSlot, "増設許可", 2, LineProtocolGroup.Line, "+1", E("盤の行か列を +1 (6×7 → 7×7)", "盤の行か列を合わせて +2", "盤の行か列を合わせて +3"), E("+1", "+2", "+3")),
            D(StartBoost, "始動ブースト", 1, LineProtocolGroup.Line, "×2", E("各惑星の最初の 2 分、全工程の速さ ×2", "各惑星の最初の 3 分、全工程の速さ ×2", "各惑星の最初の 4 分、全工程の速さ ×2"), E("2分", "3分", "4分")),
            D(FullSync, "フルライン同調", 1, LineProtocolGroup.Line, "5秒", E("フルラインになるまで 10 秒 → 5 秒、ごほうび +10% → +30%", "フルラインになるまで 4 秒、ごほうび +40%", "フルラインになるまで 3 秒、ごほうび +50%"), E("5秒・+30%", "4秒・+40%", "3秒・+50%")),
            D(RankWind, "段位の追い風", 1, LineProtocolGroup.Line, "×1.5", E("速さの段位が上がるたび、30 秒間 全工程 ×1.5", "速さの段位が上がるたび、45 秒間 全工程 ×1.5", "速さの段位が上がるたび、60 秒間 全工程 ×1.5"), E("30秒", "45秒", "60秒")),
            D(AutoMerge, "マージの手間賃", 1, LineProtocolGroup.Merge, "20%", E("マージするたび、その工程の設備の買値の 20% の Cr が戻る")), // (変更前 「自動マージ」: Issue #198 で自動マージが最初から入ったので差し替え)
            D(LuckyMerge, "大当たりマージ", 2, LineProtocolGroup.Merge, "25%", E("マージで 25% の確率で 2 段上がる", "マージで 40% の確率で 2 段上がる", "マージで 55% の確率で 2 段上がる"), E("25%", "40%", "55%")),
            D(BornLv3, "生まれつき Lv3", 2, LineProtocolGroup.Merge, "Lv3", E("買った設備が Lv3 から始まる")),
            D(Alchemy, "素材の錬成", 2, LineProtocolGroup.Merge, "½", E("Lv6 からの強化に使う素材が半分"), notReady: "Lv6 からの強化 (素材) がまだ無い"),
            D(HighResonance, "高 Lv の共鳴", 3, LineProtocolGroup.Merge, "↑", E("Lv6 からの 1 段の倍率 ×1.2 → ×1.35"), notReady: "Lv6 から倍率が変わる仕組みがまだ無い"),
            D(HighPrice, "高値の専売", 2, LineProtocolGroup.Money, "×1.3", E("出荷の売値 ×1.3", "出荷の売値 ×1.45", "出荷の売値 ×1.6"), E("×1.3", "×1.45", "×1.6")),
            D(HalfPrice, "設備の値引き", 2, LineProtocolGroup.Money, "−30", E("設備の値段 −30%", "設備の値段 −40%", "設備の値段 −50%"), E("−30%", "−40%", "−50%")),
            D(Compound, "複利の口座", 1, LineProtocolGroup.Money, "1%", E("10 秒ごとに、持っている Cr の +1%", "10 秒ごとに、持っている Cr の +1.5%", "10 秒ごとに、持っている Cr の +2%"), E("1%", "1.5%", "2%")),
            D(GoldenRule, "黄金律", 1, LineProtocolGroup.Money, "×4", E("出荷 10 個に 1 個、その売値 ×4", "出荷 10 個に 1 個、その売値 ×5.5", "出荷 10 個に 1 個、その売値 ×7"), E("×4", "×5.5", "×7")),
            D(WideShop, "品ぞろえの特権", 1, LineProtocolGroup.Shop, "+2", E("スキルショップのカード +2 枚、毎回 1 回目の入れ替えが無料", "スキルショップのカード +2 枚、毎回 2 回目まで入れ替えが無料", "スキルショップのカード +3 枚、毎回 3 回目まで入れ替えが無料"), E("+2枚", "+2枚・2回", "+3枚・3回")),
            D(LongItems, "効果の持続", 2, LineProtocolGroup.Shop, "×2", E("効果アイテムの時間 ×2", "効果アイテムの時間 ×2.5", "効果アイテムの時間 ×3"), E("×2", "×2.5", "×3")),
            D(BigCargo, "大きな荷台", 1, LineProtocolGroup.Shop, "+2", E("交易UFOで買った品が 2 個になる", "交易UFOで買った品が 3 個になる", "交易UFOで買った品が 4 個になる"), E("2個", "3個", "4個")),
            D(RareGuide, "レアの導き", 2, LineProtocolGroup.Shop, "×2", E("ショップでレア以上が出る確率 ×2", "ショップでレア以上が出る確率 ×3", "ショップでレア以上が出る確率 ×4"), E("×2", "×3", "×4")),
            D(SaveAir, "節約呼吸", 2, LineProtocolGroup.OxygenShip, "−20", E("酸素の減り −20%", "酸素の減り −30%", "酸素の減り −40%"), E("−20%", "−30%", "−40%")),
            D(LightHull, "軽量船体", 3, LineProtocolGroup.OxygenShip, "−20", E("船の目標の Cr −20%", "船の目標の Cr −30%", "船の目標の Cr −40%"), E("−20%", "−30%", "−40%")),
            D(LuckyStars, "幸運の星図", 3, LineProtocolGroup.Event, "◎", E("悪い天気と設備の障害が来なくなり、交易UFOが必ず来る")),
            D(EventAmp, "イベント増幅", 2, LineProtocolGroup.Event, "×2", E("よい特殊イベントの効き目 ×2")),
            D(LastStand, "背水の陣", 2, LineProtocolGroup.Cost, "×1.5", E("全工程の速さ ×1.5", "全工程の速さ ×1.7", "全工程の速さ ×1.9"), E("×1.5", "×1.7", "×1.9"), "酸素の減り +30%"),
            D(FocusMine, "一点集中", 1, LineProtocolGroup.Cost, "×2", E("採掘の速さ ×2、出荷の売値 ×1.2", "採掘の速さ ×2.5、出荷の売値 ×1.2", "採掘の速さ ×3、出荷の売値 ×1.2"), E("×2", "×2.5", "×3"), "盤の外周 1 周が使えなくなる"),
            D(Loan, "高利貸し", 1, LineProtocolGroup.Cost, "Cr", E("各惑星に着いたとき、5 分ぶんの売上の Cr をもらう", "各惑星に着いたとき、7 分ぶんの売上の Cr をもらう", "各惑星に着いたとき、9 分ぶんの売上の Cr をもらう"), E("5分", "7分", "9分"), "出荷の売値 −20%"),
            D(GlassCannon, "ガラスの大砲", 3, LineProtocolGroup.Cost, "×1.5", E("全工程の速さ ×1.5", "全工程の速さ ×1.7", "全工程の速さ ×1.9"), E("×1.5", "×1.7", "×1.9"), "故障しやすさ ×3"),
            D(Gamble, "黒字の賭け", 2, LineProtocolGroup.Cost, "×1.5", E("出荷の売値 ×1.5", "出荷の売値 ×1.7", "出荷の売値 ×1.9"), E("×1.5", "×1.7", "×1.9"), "スキルショップのカード −1 枚"),
        };

        public static LineProtocolDef Find(string id)
        {
            foreach (var d in All) if (d.Id == id) return d;
            return null;
        }

        public static string GroupName(LineProtocolGroup g) => g switch
        {
            LineProtocolGroup.Line => "ライン",
            LineProtocolGroup.Merge => "マージと強化",
            LineProtocolGroup.Money => "お金",
            LineProtocolGroup.Shop => "ショップ・アイテム",
            LineProtocolGroup.OxygenShip => "酸素・船",
            LineProtocolGroup.Event => "イベント",
            _ => "代償つき",
        };

        /// <summary>段の印 (1段は空、2段は II、3段は III)。</summary>
        public static string Roman(int level) => level >= 3 ? "III" : level == 2 ? "II" : "";

        // ---------------- 持っているもの ----------------

        public static int Level(LineState s, string id) => s != null && id != null && s.Protocols.TryGetValue(id, out var v) ? v : 0;
        public static bool Has(LineState s, string id) => Level(s, id) > 0;

        /// <summary>持っているプロトコル (手に入れた順)。</summary>
        public static List<LineProtocolDef> Owned(LineState s)
        {
            var list = new List<LineProtocolDef>();
            if (s == null) return list;
            foreach (var id in s.ProtocolOrder)
            {
                var d = Find(id);
                if (d != null && Has(s, id)) list.Add(d);
            }
            return list;
        }

        /// <summary>選んでいる途中か (カードが並んでいる間は酸素も工場も止める)。</summary>
        public static bool IsPicking(LineState s) => s != null && s.ProtocolOffer.Count > 0;

        /// <summary>引きに出せるか (仕組みがあり、上げきっていない)。</summary>
        public static bool CanOffer(LineState s, LineProtocolDef d) => d != null && d.Ready && Level(s, d.Id) < d.MaxLevel;

        // ---------------- 引き・選ぶ ----------------

        /// <summary>はじめから: ランの種を決め、惑星0 で選ぶ3枚を並べる。</summary>
        public static void StartRun(LineState s, int seed)
        {
            if (s == null) return;
            s.RunSeed = seed;
            Deal(s);
        }

        /// <summary>3枚並べる (着いたとき。並べ直すと同じ引きになる)。出せるものが無ければ並べない。</summary>
        public static void Deal(LineState s)
        {
            if (s == null) return;
            s.ProtocolOffer.Clear();
            var rng = new Random(Seed(s));
            var pool = new List<LineProtocolDef>();
            foreach (var d in All) if (CanOffer(s, d)) pool.Add(d);
            for (int k = 0; k < Choices && pool.Count > 0; k++)
            {
                int rarity = RarityFor(rng.NextDouble());
                var same = pool.FindAll(d => d.Rarity == rarity);
                // そのレア度が残っていなければ、近いレア度から (伝説 → エピック → レア の順に下げ、無ければ上げる)
                for (int r = rarity - 1; same.Count == 0 && r >= 1; r--) { int rr = r; same = pool.FindAll(d => d.Rarity == rr); }
                for (int r = rarity + 1; same.Count == 0 && r <= 3; r++) { int rr = r; same = pool.FindAll(d => d.Rarity == rr); }
                var pick = same[rng.Next(same.Count)];
                pool.Remove(pick);
                s.ProtocolOffer.Add(pick.Id);
            }
        }

        public static int RarityFor(double r)
        {
            foreach (var (rarity, w) in RarityWeights)
            {
                if (r < w) return rarity;
                r -= w;
            }
            return 1;
        }

        /// <summary>i 枚目を選ぶ。段が1つ上がり、カードは消え、この惑星の始まりの効き目 (<see cref="Land"/>) が出る。選べたら true。</summary>
        public static bool Pick(LineState s, int index)
        {
            if (!IsPicking(s) || index < 0 || index >= s.ProtocolOffer.Count) return false;
            var d = Find(s.ProtocolOffer[index]);
            if (d == null || !CanOffer(s, d)) return false;
            s.Protocols[d.Id] = Level(s, d.Id) + 1;
            if (!s.ProtocolOrder.Contains(d.Id)) s.ProtocolOrder.Add(d.Id);
            s.ProtocolOffer.Clear();
            Land(s);
            LineBoardOps.SyncSize(s); // 増設許可・一点集中は盤の大きさ・外周に効く (Issue #291)
            return true;
        }

        /// <summary>
        /// 惑星で工場が動き出すとき (選んだあと・酸素切れのやり直し) の効き目: 高利貸しの Cr。
        /// 交易UFO・天気・障害の予定も、持っているプロトコルで決め直す (着いたばかりで、まだ何も起きていない)。
        /// </summary>
        public static void Land(LineState s)
        {
            if (s == null) return;
            int loan = Level(s, Loan);
            if (loan > 0) s.Credits += LoanCredits(s, loan);
            LineUfo.Plan(s);
            LineEvents.Plan(s);
            LineSpecial.Plan(s); // 特殊イベント (Issue #94〜#117)
        }

        /// <summary>高利貸しでもらう Cr (今の工場の速さで、その分数ぶん出荷した売上。代償の −20% も入った売値)。</summary>
        public static double LoanCredits(LineState s, int level)
        {
            double minutes = level >= 3 ? 9 : level == 2 ? 7 : 5;
            return Math.Round(LineSim.LineProductsPerSecond(s, false) * LineSim.SalePrice(s) * minutes * 60);
        }

        private static int Seed(LineState s)
        {
            unchecked
            {
                int h = 104729;
                h = h * 31 + s.RunSeed;
                h = h * 31 + s.Planet;
                h = h * 31 + s.Escapes;
                h = h * 31 + s.ProtocolOrder.Count;
                return h;
            }
        }

        // ---------------- 効き目 ----------------

        private static double V(LineState s, string id, double a, double b, double c)
        {
            int lv = Level(s, id);
            return lv <= 0 ? 0 : lv == 1 ? a : lv == 2 ? b : c;
        }

        /// <summary>採掘の工程 (材料を使わない工程) か。</summary>
        public static bool IsMine(LineState s, string stage)
        {
            var def = s?.Layout?.Get(stage);
            return def != null && def.Inputs.Count == 0;
        }

        /// <summary>ずっと効く全工程の速さ (全開運転・背水の陣・ガラスの大砲)。</summary>
        public static double SpeedMultiplier(LineState s)
        {
            if (s == null || s.Protocols.Count == 0) return 1.0;
            double m = 1.0;
            if (Has(s, FullThrottle)) m *= V(s, FullThrottle, 1.2, 1.35, 1.5); // (変更前 1.5 / 1.8 / 2.1)
            if (Has(s, LastStand)) m *= V(s, LastStand, 1.5, 1.7, 1.9);      // (変更前 2.5 / 3.0 / 3.5)
            if (Has(s, GlassCannon)) m *= V(s, GlassCannon, 1.5, 1.7, 1.9);  // (変更前 3.0 / 3.5 / 4.0)
            return m;
        }

        /// <summary>ずっと効く工程ごとの速さ (二重採掘・一点集中は採掘だけ)。</summary>
        public static double StageMultiplier(LineState s, string stage)
        {
            if (s == null || s.Protocols.Count == 0 || !IsMine(s, stage)) return 1.0;
            double m = 1.0;
            if (Has(s, DoubleMine)) m *= V(s, DoubleMine, 1.5, 2, 2.5); // (変更前 2 / 3 / 4)
            if (Has(s, FocusMine)) m *= V(s, FocusMine, 2, 2.5, 3);     // (変更前 3 / 4 / 5)
            return m;
        }

        /// <summary>しばらくだけ効く全工程の速さ (始動ブースト・段位の追い風)。</summary>
        public static double MomentaryMultiplier(LineState s)
        {
            if (s == null || s.Protocols.Count == 0) return 1.0;
            double m = 1.0;
            if (StartBoostLeft(s) > 0) m *= StartBoostMultiplier;
            if (s.TailwindLeft > 0) m *= TailwindMultiplier;
            return m;
        }

        /// <summary>始動ブーストの間の全工程の速さ (変更前 ×3)。</summary>
        public const double StartBoostMultiplier = 2.0;
        /// <summary>段位の追い風の間の全工程の速さ (変更前 ×2)。</summary>
        public const double TailwindMultiplier = 1.5;
        /// <summary>一点集中の売値 (変更前 ×1.5)。</summary>
        public const double FocusMineSale = 1.2;

        /// <summary>始動ブーストの残り秒数 (この惑星で遊んだ秒数で数える。持っていなければ 0)。</summary>
        public static double StartBoostLeft(LineState s)
        {
            if (!Has(s, StartBoost)) return 0;
            return Math.Max(0, V(s, StartBoost, 120, 180, 240) - s.PlaySeconds);
        }

        /// <summary>律速の自動補正: いちばん遅い工程に掛ける倍率 (持っていなければ 1)。
        /// Issue #172: ×2/×2.5/×3 だとライン全体で平均 ×1.76 (段1) になり、全開運転 (×1.5) より明らかに強かったので下げた。
        /// Issue #180: 全開運転を ×1.2 に下げたのに合わせ、同じくらいの比で下げた (変更前 1.75 / 2.1 / 2.5)。</summary>
        public static double BottleneckMultiplier(LineState s) => Has(s, BottleneckFix) ? V(s, BottleneckFix, 1.3, 1.45, 1.6) : 1.0;

        /// <summary>段位の追い風の秒数 (持っていなければ 0)。</summary>
        public static double TailwindSeconds(LineState s) => V(s, RankWind, 30, 45, 60);

        /// <summary>出荷の売値 (高値の専売・黄金律 (10個に1個 ×10 をならした値)・一点集中・高利貸しの代償・黒字の賭け)。</summary>
        public static double SaleMultiplier(LineState s)
        {
            if (s == null || s.Protocols.Count == 0) return 1.0;
            double m = 1.0;
            if (Has(s, HighPrice)) m *= V(s, HighPrice, 1.3, 1.45, 1.6);           // (変更前 2.0 / 2.5 / 3.0)
            if (Has(s, GoldenRule)) m *= 0.9 + V(s, GoldenRule, 4, 5.5, 7) / 10.0; // (変更前 10 / 15 / 20)
            if (Has(s, FocusMine)) m *= FocusMineSale;
            if (Has(s, Loan)) m *= 0.8;
            if (Has(s, Gamble)) m *= V(s, Gamble, 1.5, 1.7, 1.9);                  // (変更前 3.0 / 3.5 / 4.0)
            return m;
        }

        /// <summary>設備の値段 (設備の値引き。変更前は「半額の設備」0.5 / 0.4 / 0.3 で、買える量が 2〜3 倍になっていた)。</summary>
        public static double PriceMultiplier(LineState s) => Has(s, HalfPrice) ? V(s, HalfPrice, 0.7, 0.6, 0.5) : 1.0;

        /// <summary>盤に足す行・列の数 (増設許可。1 / 2 / 3。Issue #291。変更前: 全工程に置ける台数 +1 / +2 / +3)。</summary>
        public static int BoardExpansion(LineState s)
            => s == null || s.Protocols.Count == 0 ? 0 : (int)V(s, ExtraSlot, 1, 2, 3);

        /// <summary>一点集中の代償: 盤の外周 1 周を使えなくするか (Issue #291。変更前: 採掘のほかの工程に置ける台数 −1)。</summary>
        public static bool FocusRing(LineState s) => s != null && s.Protocols.Count > 0 && Has(s, FocusMine);

        /// <summary>置き場の上限を無くすか (直結コンベア)。</summary>
        public static bool UnlimitedBuffer(LineState s) => Has(s, DirectBelt);

        /// <summary>酸素の減り (節約呼吸 −、背水の陣 +30%)。</summary>
        public static double OxygenDrain(LineState s)
        {
            if (s == null || s.Protocols.Count == 0) return 1.0;
            double m = 1.0 - V(s, SaveAir, 0.2, 0.3, 0.4);
            if (Has(s, LastStand)) m *= 1.3;
            return m;
        }

        /// <summary>船の目標の Cr (軽量船体)。</summary>
        public static double ShipNeedMultiplier(LineState s) => Has(s, LightHull) ? 1.0 - V(s, LightHull, 0.2, 0.3, 0.4) : 1.0;

        /// <summary>効果アイテムの時間 (効果の持続)。</summary>
        public static double ItemSecondsMultiplier(LineState s) => Has(s, LongItems) ? V(s, LongItems, 2.0, 2.5, 3.0) : 1.0;

        /// <summary>交易UFOで1回買ったときにもらう数 (大きな荷台)。</summary>
        public static int CargoCount(LineState s) => Has(s, BigCargo) ? (int)V(s, BigCargo, 2, 3, 4) : 1;

        /// <summary>ショップでレア以上が出る確率の倍率 (レアの導き)。</summary>
        public static double RareMultiplier(LineState s) => Has(s, RareGuide) ? V(s, RareGuide, 2, 3, 4) : 1.0;

        /// <summary>ショップのカードの枚数の増減 (品ぞろえの特権 +、黒字の賭け −1)。</summary>
        public static int CardBonus(LineState s)
        {
            if (s == null || s.Protocols.Count == 0) return 0;
            return (int)V(s, WideShop, 2, 2, 3) - (Has(s, Gamble) ? 1 : 0);
        }

        /// <summary>1回のショップで無料の入れ替えの回数 (品ぞろえの特権)。</summary>
        public static int FreeRerolls(LineState s) => (int)V(s, WideShop, 1, 2, 3);

        /// <summary>悪い天気・障害が来ない (幸運の星図)。</summary>
        public static bool NoBadEvents(LineState s) => Has(s, LuckyStars);

        /// <summary>交易UFOが来る確率の倍率 (幸運の星図で2倍。1 を超えた分は必ず来る)。</summary>
        public static double UfoChanceMultiplier(LineState s) => Has(s, LuckyStars) ? 2.0 : 1.0;

        /// <summary>障害の起きやすさ (ガラスの大砲の代償で ×3 = 間が 1/3)。</summary>
        public static double FaultRate(LineState s) => Has(s, GlassCannon) ? 3.0 : 1.0;

        /// <summary>マージで2段上がる確率 (大当たりマージ)。</summary>
        public static double LuckyMergeChance(LineState s) => V(s, LuckyMerge, 0.25, 0.40, 0.55);

        /// <summary>ショップの設備のカードの段位の下限 (生まれつき Lv3 で 3。無ければ 1)。</summary>
        /// <summary>マージの手間賃 (P09): マージ 1 回ごとに戻る Cr の割合 (その工程の設備の買値に対して)。</summary>
        public const double MergeFeeRate = 0.2;

        /// <summary>マージのたびに呼ぶ。マージの手間賃 (P09) の Cr を返す。</summary>
        public static void OnMerge(LineState s, string stage)
        {
            if (s != null && Has(s, AutoMerge)) s.Credits += Math.Round(LineShop.Price(s, stage) * MergeFeeRate);
        }

        public static int MinShopTier(LineState s) => Has(s, BornLv3) ? 3 : 1;

        // ---------------- 毎フレーム ----------------

        /// <summary>
        /// 遊んでいる間 (工場が動いた後) に呼ぶ: 複利の口座 (10秒ごと)・自動マージ・段位の追い風の残り時間。
        /// 自動マージした回数を返す (演出用)。
        /// </summary>
        public static int Tick(LineState s, double dt)
        {
            if (s == null || dt <= 0) return 0;
            if (s.TailwindLeft > 0) s.TailwindLeft = Math.Max(0, s.TailwindLeft - dt);
            if (Has(s, Compound))
            {
                // LineSim.Tick が PlaySeconds を進めた後に呼ぶ: 10秒の区切りをまたいだ回数だけ増やす
                int before = (int)Math.Floor((s.PlaySeconds - dt) / 10.0 + 1e-9), after = (int)Math.Floor(s.PlaySeconds / 10.0 + 1e-9);
                double rate = V(s, Compound, 0.01, 0.015, 0.02); // (変更前 3% / 4% / 5%。持っているだけで 10 分で約 6 倍に増えた)
                for (int k = before; k < after; k++) s.Credits += Math.Max(0, s.Credits) * rate;
            }
            return s.AutoMergeOn ? AutoMergeAll(s) : 0;
        }

        /// <summary>
        /// 自動マージ (Issue #198・#284): 全部の工程で、同じ形の2台 (Lv が違ってもよい) がそろっていたらマージする。最初は切で、ボタンで入にできる (AutoMergeOn。変更前は入が既定で AutoMergeOff)。
        /// レア設備は手動に任せ、レア以外だけマージする。どの2台かは <see cref="LineBoardOps.TryFindMergePair"/> の優先順位 (低い Lv の組から。段位の高いほうの位置に残る) で決まり、同じ盤なら同じ結果。
        /// 1工程につき1回の Tick で 16 回まで (無限ループを避ける)。凍結中は止まる。
        /// マージした回数を返す。
        /// </summary>
        public static int AutoMergeAll(LineState s)
        {
            if (s == null || s.Layout == null) return 0;
            const bool plainOnly = true; // 着陸プロトコル P09 の効果を差し替えたので、レアはいつも手動 (変更前は P09 でレアも対象)
            int merged = 0;
            foreach (var def in s.Layout.Stages)
                for (int guard = 0; guard < 16; guard++)
                {
                    if (LineShop.TryMerge(s, def.Id, 0, plainOnly) <= 0) break; // 凍結中・組が無いときは 0
                    merged++;
                }
            return merged;
        }
    }
}
using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>特殊イベントの段階。</summary>
    public enum LineSpecialPhase
    {
        None = 0,
        /// <summary>
        /// 前兆 (Issue #234。日食)。「来た」の知らせ (札・ポップアップ) より前の、静かな数秒。空に兆しが見えるだけで、工場も酸素も止めない。
        /// 値は 4 (0〜3 は既存のセーブが使っているので変えない)。前兆を持たないイベントは通らない。
        /// </summary>
        Omen = 4,
        /// <summary>来た・前ぶれ。Offer のイベントはプレイヤーが「集めに行く」などを選ぶまで (窓の秒数で去る)。それ以外は数秒で Active へ。</summary>
        Notice = 1,
        /// <summary>効いている (時間つき)・クジラの泡・塔のエネルギー・停電など。</summary>
        Active = 2,
        /// <summary>店・ミニゲームを開いている (画面が工場と酸素を止める)。</summary>
        Open = 3,
    }

    /// <summary>何をするイベントか (画面の出し方)。</summary>
    public enum LineSpecialKind
    {
        /// <summary>しばらく効く (前ぶれ → 効いている → 終わり)。</summary>
        Timed,
        /// <summary>前ぶれのあと、すぐ効いて終わる (時空のゆがみ・オーロラ・惑星の歌)。</summary>
        Instant,
        /// <summary>来たときに選ぶ → ミニゲーム (信号・結晶・賭博師・海賊団・ブラックホール)。</summary>
        Game,
        /// <summary>来たときに選ぶ → 店 (商船団・レア設備・怪しい宇宙人・怪しい商船団・闇市)。</summary>
        Shop,
        /// <summary>来ている間にタップする (宇宙クジラの泡・海賊の宝箱・停電の予備電源)。</summary>
        Tap,
    }

    /// <summary>特殊イベント1種類 (Issue #94〜#117)。</summary>
    public sealed class LineSpecialDef
    {
        public string Id;
        public string Name;
        public int Issue;
        public bool Plus;
        public LineSpecialKind Kind;
        /// <summary>前兆の秒数 (0 = 前兆なし。日食 (Issue #234)・闇市 (Issue #271) が 6 秒)。前兆 → 前ぶれ (Notice) → 効いている (Active) の順に進む。</summary>
        public double Omen;
        /// <summary>前ぶれ (Timed / Instant)、または選ぶまで待つ秒数 (Game / Shop / Tap)。</summary>
        public double Notice;
        /// <summary>効いている秒数 (Timed・Tap)。</summary>
        public double Active;
        /// <summary>来たときの説明 (1行)。</summary>
        public string Summary;
        /// <summary>出やすさ (重み)。</summary>
        public double Weight = 1;
    }

    /// <summary>店に並ぶ品 (商船団・怪しい宇宙人・怪しい商船団・闇市・レア設備ショップ)。</summary>
    public sealed class LineSpecialGood
    {
        public string Id;
        public string Name;
        /// <summary>良い効果 (水色)。</summary>
        public string Plus;
        /// <summary>副作用・困りごと (赤。無ければ null)。</summary>
        public string Minus;
        /// <summary>副作用が来るとき (「同時に」「そのあと」。無ければ null)。</summary>
        public string MinusWhen;
        /// <summary>値段 = 船の目標の Cr × この割合 (10 Cr 単位)。</summary>
        public double PriceRate;
        /// <summary>闇市: 困りごとの種類 (逆手で数える)。</summary>
        public string Tag;
        /// <summary>レア設備ショップ: 工程とレア度。</summary>
        public string Stage;
        public int Rarity;
    }

    /// <summary>
    /// 特殊イベント (Issue #94〜#117。プラス 14・マイナス 10)。1度に1つだけ。来る時刻は酸素の残りで決める (惑星・やり直し・回数で決まる)。
    /// 数値はモック (Tools/design-mock-*) の仮置きのまま。Cr の量は船の目標の割合にして、どの惑星でも同じくらいの重さにした。
    /// 段階: (Omen 前兆。日食・闇市と、共通の前兆の4つ。Issue #234・#384) → Notice (来た・前ぶれ) → Active (効いている) / Open (店・ミニゲーム。画面が工場と酸素を止める) → 終わり。
    /// しばらく効く品 (商船団など) の残り時間は s.Boosts (遊んだ秒数で減る) に入れる。
    /// </summary>
    public static class LineSpecial
    {
        // ---- 来かた (酸素の残りの秒。1 秒ごとに確率で来る) ----
        /// <summary>
        /// 酸素 1 秒ごとに来る確率 (開拓ツリー「特殊イベント」で +10%／段)。Issue #189「来なさすぎる」で倍にした (変更前 1/60)。
        /// 来ない秒数とあわせて、1 惑星 (10 分) でおよそ 6〜7 回 (変更前 3〜4 回。イベント1回 25 秒とした試し)。
        /// </summary>
        public const double ChancePerSecond = 1.0 / 30;
        /// <summary>着陸の直後と、特殊イベントが終わったあとの、来ない秒数 (Issue #189。変更前 40)。</summary>
        public const double Cooldown = 25;
        /// <summary>開拓ツリー「イベントの予報」で前もって分かる秒数。</summary>
        public const double ForecastSeconds = 30;
        /// <summary>酸素の残りがこれより少ないときは来ない。</summary>
        public const double LatestLeft = 45;
        /// <summary>惑星1 からマイナス系が混ざる割合。</summary>
        public const double MinusShare = 0.35;

        // ---- 効き目 (仮) ----
        /// <summary>日食の前兆の秒数 (Issue #234。モック Tools/design-mock-eclipse-fx の仮置き。決めるのはマックス)。</summary>
        public const double EclipseOmen = 6;
        /// <summary>共通の前兆の秒数 (Issue #384 の3。オーロラ・時空のゆがみ・地震・凍結。モック Tools/design-mock-event-fx/spec.md の案 6 秒。2026-12-21 ユーザーが対象を #238〜#241 の4つと決定。秒数は仮)。</summary>
        public const double CommonOmen = 6;
        public const double MeteorMergeBonus = 1, CometSpeed = 1.5, EclipseSale = 1.5, GravitySpeed = 0.7;
        public const double AuroraPerStack = 0.3, AuroraPerStackAfter = 0.35, WarpSeconds = 60, WarpPerLevel = 15;
        public const double SignalSeconds = 8, SignalPerLevel = 2, CrystalNetPerLevel = 0.2, EclipseSalePerLevel = 0.25;
        public const double WeightPerLevel = 0.3, BubblePerLevel = 0.25, ChancePerLevel = 0.1, TowerChargeCut = 10;
        public const double GambleShare = 0.5, GambleShareBig = 0.6;
        // ---- 開拓ツリー「守り」方向・宝箱の鍵 ----
        public const double GuardPerLevel = 0.2, CleanerPerLevel = 5, TollCut = 0.25, AvoidShare = 0.75;
        public const double BlackoutTap = 0.07, RaidShieldHit = 0.15, ChestRarePerLevel = 0.15;
        /// <summary>惑星の歌の前兆 (秒)。専用演出 (Issue #264) の長さに合わせる。変更前 0 (前兆なしですぐ効いた)。</summary>
        public const double SongNoticeSeconds = 6;
        public const int SignalCards = 2, ShadyCardLoss = 2;
        public const double WhaleBubbleRate = 0.004, WhaleBigTimes = 5;
        public const int WhaleBubbles = 8;
        public const double CrystalRate = 0.0012; // 小 1 つ = 船の目標 × この割合 (中 ×3・大 ×10)
        public const double TowerGoalFactor = 1.2;
        public const double RaidTollShare = 0.25, RaidDropRate = 0.03;
        public const double DebrisRate = 0.003; // ゴミ 1 つを片付けた Cr = 船の目標 × この割合 (Issue #114 の答え)
        public const double QuakeFaultGap = 20, ChestSpeed = 1.3;

        public static readonly IReadOnlyList<LineSpecialDef> All = new[]
        {
            // ---- プラス系 (#94〜#107) ----
            D("meteor", "流星群", 94, true, LineSpecialKind.Timed, 0, 30, "30 秒のあいだ、マージ倍率 +1"),
            D("comet", "彗星接近", 95, true, LineSpecialKind.Timed, 5, 30, "まもなく 30 秒のあいだ 全工程の速さ +50%"),
            D("signal", "信号受信", 96, true, LineSpecialKind.Game, 18, 0, "解読すると、次のスキルショップのカードが 2 枚ふえる"),
            D("whale", "宇宙クジラ", 97, true, LineSpecialKind.Tap, 3, 15, "クジラが出す光の泡をタップすると Cr がもらえる"),
            D("aurora", "オーロラ", 98, true, LineSpecialKind.Instant, 0, 0, "このランが終わるまで、レア設備が出やすい (+30%)", 0.6, omen: CommonOmen),
            D("eclipse", "日食", 99, true, LineSpecialKind.Timed, 5, 40, "皆既のあいだ 40 秒、出荷の売値 ×1.5", 1, EclipseOmen),
            D("warp", "時空のゆがみ", 100, true, LineSpecialKind.Instant, 3, 0, "生産が 60 秒ぶん、一瞬で進む (酸素は減らない)", omen: CommonOmen),
            D("pirate", "海賊の落とし物", 101, true, LineSpecialKind.Tap, 12, 0, "海賊船が宝箱を落としていった。タップで開けよう"),
            D("gamble", "宇宙人の賭博師", 102, true, LineSpecialKind.Game, 20, 0, "コインを投げて、賭けた Cr が 2 倍か 0。1 回だけ勝負できる", 0.7),
            D("convoy", "商船団", 103, true, LineSpecialKind.Shop, 30, 0, "効果アイテム (すぐ効く・時間つき) を売っている", omen: ConvoyOmenSeconds),
            D("rareshop", "レア設備ショップ", 104, true, LineSpecialKind.Shop, 30, 0, "レア設備だけを並べた専門店。選んで買える", 0.7),
            D("crystal", "結晶の雨", 105, true, LineSpecialKind.Game, 20, 0, "受け皿を動かして結晶を集めると Cr になる (10 秒)"),
            D("tower", "古代の信号塔", 106, true, LineSpecialKind.Timed, 0, 60, "出荷するたびに塔にエネルギーがたまる。60 秒で開拓データ +1〜3", 0.6),
            D("song", "惑星の歌", 107, true, LineSpecialKind.Instant, SongNoticeSeconds, 0, "次のスキルショップの設備カードが全部レアになる (入れ替えると通常)", 0.7),
            // ---- マイナス系 (#108〜#117) ----
            D("gravity", "重力異常", 108, false, LineSpecialKind.Timed, 5, 30, "まもなく 30 秒のあいだ、全工程の速さ −30%"),
            D("raid", "宇宙海賊団襲来", 109, false, LineSpecialKind.Game, 8, 0, "ミニゲームで迎え撃つ。破られると持っている Cr の 25% を持っていかれる"),
            D("blackout", "停電", 110, false, LineSpecialKind.Tap, 0, 20, "全工程が止まった。予備電源をつなげば早く復旧できる"),
            D("quake", "地震", 111, false, LineSpecialKind.Timed, 0, 60, "揺れのあと 60 秒、設備が故障しやすい", omen: CommonOmen),
            D("blackhole", "ブラックホール", 112, false, LineSpecialKind.Game, 5, 0, "設備が引き寄せられている。守れなかったら吸い込まれる"),
            D("freeze", "凍結", 113, false, LineSpecialKind.Timed, 0, 30, "設備が凍った。30 秒のあいだマージできない (生産はそのまま)", omen: CommonOmen),
            D("debris", "宇宙ゴミ", 114, false, LineSpecialKind.Timed, 0, 30, "盤のマスがゴミで使えなくなる。片付けると Cr になる (残りは 30 秒で流れていく)"),
            D("shady", "怪しい宇宙人", 115, false, LineSpecialKind.Shop, 25, 0, "強いけど副作用のある消費アイテムを売っている"),
            D("shadyfleet", "怪しい商船団", 116, false, LineSpecialKind.Shop, 30, 0, "よく効く効果アイテム。ただし副作用つき"),
            D("blackmarket", "闇市", 117, false, LineSpecialKind.Shop, 24, 0, "困りもの (デメリット付き) の設備。そろえると逆手でプラスに", omen: BlackmarketOmen),
        };

        /// <summary>闇市の前兆 (秒。Issue #271 の決定 11。前ぶれ 24 秒の前に 6 秒。ブラックホールの前ぶれ 5 秒 (#275) と同じく、画面の演出の頭出しに使う)。</summary>
        public const double BlackmarketOmen = 6;
        /// <summary>商船団の前兆 (秒。Issue #266)。専用演出の長さに合わせる。変更前 0 (前兆なしで、すぐ「来た」ポップアップが出た)。前兆の段階は日食・闇市と同じ仕組み (<c>Omen</c>)。</summary>
        public const double ConvoyOmenSeconds = 6;

        private static LineSpecialDef D(string id, string name, int issue, bool plus, LineSpecialKind kind, double notice, double active, string summary, double weight = 1, double omen = 0)
            => new LineSpecialDef { Id = id, Name = name, Issue = issue, Plus = plus, Kind = kind, Notice = notice, Active = active, Summary = summary, Weight = weight, Omen = omen };

        public static LineSpecialDef Find(string id)
        {
            if (id == null) return null;
            foreach (var d in All) if (d.Id == id) return d;
            return null;
        }

        public static LineSpecialDef Current(LineState s) => s == null || s.SpecialPhase == LineSpecialPhase.None ? null : Find(s.SpecialId);
        public static bool IsActive(LineState s, string id) => s != null && s.SpecialId == id && s.SpecialPhase == LineSpecialPhase.Active;
        public static bool IsOpen(LineState s) => s != null && s.SpecialPhase == LineSpecialPhase.Open;
        /// <summary>前兆の最中か (Issue #234)。まだ「来た」前なので、札は出さず、効き目も無い。</summary>
        public static bool IsOmen(LineState s) => s != null && s.SpecialPhase == LineSpecialPhase.Omen;
        /// <summary>指定の種類の前兆の最中か (商船団など。Issue #266)。</summary>
        public static bool IsOmen(LineState s, string id) => s != null && s.SpecialId == id && s.SpecialPhase == LineSpecialPhase.Omen;

        // ================= 予定 =================

        /// <summary>惑星で工場が動き出すとき: 最初の特殊イベントの時刻を決め、この惑星だけの記録を消す。</summary>
        public static void Plan(LineState s)
        {
            if (s == null) return;
            s.SpecialId = null;
            s.SpecialPhase = LineSpecialPhase.None;
            s.SpecialLeft = 0;
            s.SpecialCount = 0;
            LineAbilities.Plan(s); // キャラクターの能力: この惑星だけの記録 (Issue #350)
            s.TowerDone = false;
            s.Debris.Clear();
            s.Black.Clear();
            s.BlackStage = null;
            s.BlackPaid = 0;
            double calm = Cooldown;
            if (s.Planet == 0 && s.Escapes == 0) calm = Math.Max(calm, LineEvents.TutorialCalm + 20); // 最初の惑星の案内のあいだは来ない
            s.SpecialNextAt = Math.Round(LineOxygen.Full - calm);
        }

        /// <summary>酸素 1 秒ごとに来る確率。</summary>
        public static double Chance(LineState s) => ChancePerSecond * (1 + ChancePerLevel * LineFrontier.Level(s, "ev_special")) * LineAbilities.EventChanceMultiplier(s); // キャラクターの能力 1・12

        /// <summary>酸素の残りがこの秒 (切り捨て) のとき、ここで来てよいか (来ない時間・遅すぎ・船の完成)。</summary>
        private static bool CanCome(LineState s, int slot)
            => s.SpecialNextAt > 0 && slot <= s.SpecialNextAt && slot > LatestLeft && !s.ShipComplete;

        /// <summary>この秒に来るか。秒と回数で決まるので、同じ秒に何度聞いても同じ答え (止めている間に何度も振らない)。</summary>
        private static bool Roll(LineState s, int slot)
        {
            int h;
            unchecked { h = Seed(s, 7) * 486187739 ^ slot * 0x2C1B3C6D; }
            return new Random(h).NextDouble() < Chance(s);
        }

        /// <summary>
        /// イベントの予報 (開拓ツリー): この先 30 秒で来る特殊イベントと、あと何秒か。来ないときは null。
        /// 酸素がふつうに減ったときの見込み (持っている Cr などで種類が変わることがある)。
        /// </summary>
        public static (LineSpecialDef def, double seconds)? Forecast(LineState s)
        {
            if (s == null || LineFrontier.Level(s, "ev_forecast") <= 0 || s.SpecialPhase != LineSpecialPhase.None) return null;
            int now = (int)Math.Floor(s.OxygenLeft);
            double drain = Math.Max(0.01, OxygenDrain(s));
            for (int slot = now; slot >= now - (int)ForecastSeconds; slot--)
            {
                if (!CanCome(s, slot) || !Roll(s, slot)) continue;
                var d = Pick(s);
                if (d == null) return null;
                return (d, Math.Max(0, (s.OxygenLeft - (slot + 1)) / drain));
            }
            return null;
        }

        /// <summary>開拓ツリーで来やすくした種類の重み。</summary>
        public static double WeightOf(LineState s, LineSpecialDef d)
        {
            string node = d.Id switch
            {
                "whale" => "ev_whale", "convoy" => "ev_convoy", "aurora" => "ev_aurora", "eclipse" => "ev_eclipse",
                "crystal" => "ev_crystal", "pirate" => "ev_treasure_map", "song" => "ev_song", _ => null,
            };
            double w = d.Weight * (1 + WeightPerLevel * LineFrontier.Level(s, node)) * LineAbilities.EventWeightMultiplier(s, d); // キャラクターの能力 4・15
            if (d.Id == "raid" && LineFrontier.Level(s, "gd_pirate") > 0) w *= AvoidShare;      // 海賊よけ
            return w;
        }

        // ---- 開拓ツリー「イベント」方向の効き目 ----
        public static double AuroraPer(LineState s) => LineFrontier.Level(s, "ev_aurora_after") > 0 ? AuroraPerStackAfter : AuroraPerStack;
        /// <summary>日食の売値 (日食の値上げ・イベント増幅は上乗せ分を 2 倍)。</summary>
        public static double EclipseSaleOf(LineState s) => 1 + (EclipseSale - 1 + EclipseSalePerLevel * LineFrontier.Level(s, "ev_eclipse_sale")) * Amp(s);
        public static int WarpSecondsOf(LineState s) => (int)((WarpSeconds + WarpPerLevel * LineFrontier.Level(s, "ev_warp")) * Amp(s));

        // ---- 着陸プロトコル P25「イベント増幅」: よい特殊イベントの効き目 ×2 ----
        public static bool Amplified(LineState s) => LineProtocols.Has(s, LineProtocols.EventAmp);
        /// <summary>イベント増幅なら 2、ふだんは 1。</summary>
        public static int Amp(LineState s) => Amplified(s) ? 2 : 1;
        public static double CometSpeedOf(LineState s) => 1 + (CometSpeed - 1) * Amp(s);
        public static int SignalCardsOf(LineState s) => SignalCards * Amp(s);
        /// <summary>惑星の歌の設備カードの一番低いレア度 (ふだんはレア、イベント増幅ならエピック)。</summary>
        public static int SongMinRarity(LineState s) => Amplified(s) ? 2 : 1;

        // ---- 開拓ツリー「守り」方向 (対マイナス系) ----
        /// <summary>効いている秒数 (凍結の防止 −20%／段・掃除ロボ −5 秒／段)。</summary>
        public static double ActiveOf(LineState s, LineSpecialDef d)
        {
            if (d == null) return 0;
            switch (d.Id)
            {
                case "freeze": return Math.Round(d.Active * (1 - GuardPerLevel * LineFrontier.Level(s, "gd_freeze")));
                case "debris": return Math.Max(5, d.Active - CleanerPerLevel * LineFrontier.Level(s, "gd_cleaner"));
                default: return d.Active * LineAbilities.EventDurationMultiplier(s, d); // キャラクターの能力 12: 良いイベントは効果時間 2 倍
            }
        }
        public static double GravitySpeedOf(LineState s) => GravitySpeed;
        /// <summary>地震のあいだ、障害が直ってから次までの秒数 (耐震で故障 −20%／段 = 間が 1/(1−0.2×段))。</summary>
        public static double QuakeGapOf(LineState s) => QuakeFaultGap / (1 - GuardPerLevel * LineFrontier.Level(s, "gd_quake"));
        /// <summary>停電の予備電源 1 回でたまる分 (予備電源で連打 −20%／段)。</summary>
        public static double BlackoutTapOf(LineState s) => BlackoutTap / (1 - GuardPerLevel * LineFrontier.Level(s, "gd_power"));
        /// <summary>海賊船 1 隻に通り抜けられたときのシールドの減り (迎撃の照準 −20%／段)。</summary>
        public static double RaidShieldHitOf(LineState s) => RaidShieldHit;
        /// <summary>ブラックホールの引っぱりの強さの倍率 (重力の綱 −15%／段)。</summary>
        public static double BlackholePullOf(LineState s) => 1.0;
        /// <summary>海賊の宝箱からレア設備が出る確率 (宝箱の鍵 +15%／段)。</summary>
        public static double ChestRareChance(LineState s) => ChestRarePerLevel * LineFrontier.Level(s, "rr_chest");
        /// <summary>信号受信のミニゲームの制限時間 (秒)。</summary>
        public static double SignalTime(LineState s) => SignalSeconds + SignalPerLevel * LineFrontier.Level(s, "ev_signal");
        /// <summary>結晶の雨の受け皿の幅の倍率。</summary>
        public static double CrystalNet(LineState s) => 1 + CrystalNetPerLevel * LineFrontier.Level(s, "ev_crystal_net");
        /// <summary>信号塔のチャージにかかる生産の秒数。</summary>
        public static double TowerCharge(LineState s, LineSpecialDef d) => Math.Max(10, d.Active - TowerChargeCut * LineFrontier.Level(s, "ev_tower"));

        /// <summary>知らせに出す説明 (開拓ツリーで変わる数字を入れる)。</summary>
        public static string SummaryOf(LineState s, LineSpecialDef d)
        {
            if (d == null) return "";
            switch (d.Id)
            {
                case "aurora": return d.Summary.Replace("+30%", $"+{AuroraPer(s) * Amp(s) * 100:0}%");
                case "eclipse": return d.Summary.Replace("×1.5", $"×{EclipseSaleOf(s):0.##}");
                case "warp": return d.Summary.Replace("60 秒ぶん", $"{WarpSecondsOf(s)} 秒ぶん");
                case "meteor": return d.Summary.Replace("+1", $"+{MeteorMergeBonus * Amp(s):0}");
                case "comet": return d.Summary.Replace("+50%", $"+{(CometSpeedOf(s) - 1) * 100:0}%");
                case "signal": return d.Summary.Replace("2 枚", $"{SignalCardsOf(s)} 枚");
                case "tower": return Amplified(s) ? d.Summary.Replace("+1〜3", "+2〜6") : d.Summary;
                case "song": return Amplified(s) ? d.Summary.Replace("全部レアになる", "全部エピック以上になる") : d.Summary;
                case "gamble": return Amplified(s) ? d.Summary.Replace("2 倍か 0", "当たれば 3 倍、はずれたら 0") : d.Summary;
                case "rareshop": return Amplified(s) ? d.Summary + " (半額)" : d.Summary;
                case "convoy": return Amplified(s) ? d.Summary + " (効く時間 2 倍)" : d.Summary;
                case "whale": case "crystal": return Amplified(s) ? d.Summary + " (Cr 2 倍)" : d.Summary;
                case "pirate": return Amplified(s) ? d.Summary.Replace("宝箱を落としていった", "宝箱を 2 つ落としていった") : d.Summary;
                case "gravity": return d.Summary.Replace("−30%", $"−{(1 - GravitySpeedOf(s)) * 100:0}%");
                case "freeze": case "debris": return d.Summary.Replace("30 秒", $"{ActiveOf(s, d):0} 秒");
                default: return d.Summary;
            }
        }

        /// <summary>次に来る種類 (いま来ている惑星・やり直し・回数で決まる。来られないものは除く)。</summary>
        public static LineSpecialDef Pick(LineState s)
        {
            var rng = new Random(Seed(s, 1));
            bool minus = s.Planet >= 1 && !LineProtocols.NoBadEvents(s) && rng.NextDouble() < LineAbilities.MinusShare(s, MinusShare); // キャラクターの能力 12・16: 悪いイベントも出やすい
            var pool = new List<LineSpecialDef>();
            double total = 0;
            foreach (var d in All)
            {
                if (d.Plus == minus || !Allowed(s, d)) continue;
                pool.Add(d);
                total += WeightOf(s, d);
            }
            if (pool.Count == 0) return null;
            double r = rng.NextDouble() * total;
            foreach (var d in pool) { double w = WeightOf(s, d); if (r < w) return d; r -= w; }
            return pool[pool.Count - 1];
        }

        private static bool Allowed(LineState s, LineSpecialDef d)
        {
            switch (d.Id)
            {
                case "tower": return !s.TowerDone;
                case "song": return !s.SongNext;
                case "signal": return s.ShopCardBonus <= 0;
                case "blackhole": return BlackholeTarget(s) != null;
                case "debris": return FreeSlots(s) > 0;
                case "freeze": return true;
                case "gamble": return s.Credits >= 100;
                case "quake": return !LineFrontier.HasIronWall(s) || true;
                default: return true;
            }
        }

        /// <summary>
        /// 遊んでいる間 (工場が動いている間) に呼ぶ: 来る時刻になったら始め、段階の秒数を進める。段階が変わったら true。
        /// 店・ミニゲームを開いている間 (Open) は呼ばない (画面が工場と酸素を止める)。
        /// </summary>
        public static bool Advance(LineState s, double dt)
        {
            if (s == null || dt < 0) return false;
            if (s.SpecialPhase == LineSpecialPhase.None)
            {
                int slot = (int)Math.Floor(s.OxygenLeft);
                if (!CanCome(s, slot) || !Roll(s, slot)) return false;
                var d = Pick(s);
                s.SpecialCount++;
                if (d == null) { s.SpecialNextAt = slot - Cooldown; return false; }
                Start(s, d.Id);
                return true;
            }
            if (s.SpecialPhase == LineSpecialPhase.Open) return false;
            var def = Current(s);
            if (def == null) { End(s); return true; }
            if (IsActive(s, "tower")) TowerTick(s);
            s.SpecialLeft -= dt;
            if (s.SpecialLeft > 1e-9) return false;
            if (s.SpecialPhase == LineSpecialPhase.Omen)
            {
                BeginNotice(s, def); // 前兆が終わったら「来た」(前ぶれ) へ。工場も酸素も、前兆のあいだ止めていない
                return true;
            }
            if (s.SpecialPhase == LineSpecialPhase.Notice)
            {
                switch (def.Kind)
                {
                    case LineSpecialKind.Timed: Activate(s, def); return true;
                    case LineSpecialKind.Instant: ApplyInstant(s, def); End(s); return true;
                    case LineSpecialKind.Tap when def.Active > 0: Activate(s, def); return true;
                    default:
                        // 選ばずに窓が閉じた: 海賊団はそのまま迎え撃つ (いつもミニゲームで戦う。Issue #109 の答え)。ブラックホールは下で札の操作を待つ
                        if (def.Id == "raid") { Accept(s); return true; }
                        // ブラックホールは前ぶれ (5 秒) のあと、札で「設備を守る」が押されるまで待つ (Issue #272。変更前は窓が閉じると自動で守れなかったことになった)
                        if (def.Id == "blackhole") { s.SpecialLeft = 0; return false; }
                        End(s);
                        return true;
                }
            }
            End(s); // Active の時間が切れた
            return true;
        }

        /// <summary>始める (確かめ用にいつでも呼べる)。前兆は挟まず、すぐ前ぶれから始める。</summary>
        public static void Start(LineState s, string id)
        {
            var d = Find(id);
            if (s == null || d == null) return;
            s.SpecialId = d.Id;
            s.LastResult = null;
            s.SpecialScore = 0;
            if (d.Omen > 0) { s.SpecialPhase = LineSpecialPhase.Omen; s.SpecialLeft = d.Omen; } // 前兆 (日食 #234・闇市 #271) → 前ぶれ → 効いている
            else BeginNotice(s, d);
        }

        /// <summary>前ぶれ (来た) を始める。前ぶれの秒数が無いものは、そのまま効かせる・結果を出して終える。</summary>
        private static void BeginNotice(LineState s, LineSpecialDef d)
        {
            if (d.Notice > 0) { s.SpecialPhase = LineSpecialPhase.Notice; s.SpecialLeft = d.Notice; }
            else if (d.Kind == LineSpecialKind.Instant) { ApplyInstant(s, d); End(s); }
            else Activate(s, d);
        }

        private static void Activate(LineState s, LineSpecialDef d)
        {
            s.SpecialPhase = LineSpecialPhase.Active;
            s.SpecialLeft = ActiveOf(s, d);
            switch (d.Id)
            {
                case "tower":
                    s.TowerDone = true;
                    s.TowerStart = s.Shipped;
                    s.TowerTier = 0;
                    s.TowerGoal = Math.Max(5, Math.Round(LineSim.LineProductsPerSecond(s) * TowerCharge(s, d) * TowerGoalFactor));
                    break;
                case "debris":
                    s.Debris.Clear();
                    s.SpecialTotal = 0;
                    // ゴミは盤の空きマスを使えなくする (#280。変更前: 工程ごとの空き枠を最大5つ埋めた)。数は空きマスの数まで、工程にはならべて割り当てる
                    int left = Math.Min(5, s.Board.EmptyCount()), si = 0;
                    var stages = s.Layout.Stages;
                    for (; left > 0 && stages.Count > 0; left--, si++)
                    {
                        string sid = stages[si % stages.Count].Id;
                        s.Debris[sid] = (s.Debris.TryGetValue(sid, out var dn) ? dn : 0) + 1;
                    }
                    LineBoardOps.SyncDebris(s);
                    break;
                case "quake":
                    if (!LineEvents.HasFault(s)) StartFaultNow(s, 11);
                    break;
                case "whale":
                    s.SpecialScore = 0;
                    break;
            }
        }

        /// <summary>終わらせる (結果の文 LastResult は残す)。</summary>
        public static void End(LineState s)
        {
            if (s == null) return;
            if (s.SpecialId == "debris") s.Debris.Clear();
            s.SpecialPhase = LineSpecialPhase.None;
            s.SpecialLeft = 0;
            LineBoardOps.SyncDebris(s); // ゴミで使えなかったマスを戻す
            if (s.SpecialNextAt > 0) s.SpecialNextAt = Math.Floor(s.OxygenLeft) - Cooldown; // 終わってからしばらくは来ない
        }

        /// <summary>店・ミニゲームを開く (Game / Shop の「集めに行く」「品物を見る」など)。</summary>
        public static bool Accept(LineState s)
        {
            var d = Current(s);
            if (d == null || s.SpecialPhase != LineSpecialPhase.Notice || (d.Kind != LineSpecialKind.Game && d.Kind != LineSpecialKind.Shop)) return false;
            s.SpecialPhase = LineSpecialPhase.Open;
            if (d.Id == "rareshop") DealRareShop(s);
            s.SpecialSold.Clear();
            return true;
        }

        /// <summary>店を閉じる・「あとで」(選ばずに去る)。</summary>
        public static void Dismiss(LineState s)
        {
            var d = Current(s);
            if (d == null) return;
            if (d.Id == "raid" && s.SpecialPhase == LineSpecialPhase.Notice) { Accept(s); return; } // 海賊団は通行料で逃げられない (いつも迎え撃つ)
            End(s);
        }

        private static void ApplyInstant(LineState s, LineSpecialDef d)
        {
            switch (d.Id)
            {
                case "aurora":
                    s.Aurora += Amp(s);
                    s.LastResult = $"レア設備が出やすい +{AuroraPer(s) * s.Aurora * 100:0}% (このランが終わるまで)";
                    break;
                case "song":
                    s.SongNext = true;
                    s.LastResult = "次のスキルショップの設備カードが全部レア";
                    break;
                case "warp":
                {
                    double shipped = s.Shipped, cr = s.Credits, play = s.PlaySeconds;
                    var boosts = new Dictionary<string, double>(s.Boosts);
                    for (int i = 0, n = WarpSecondsOf(s); i < n; i++) LineSim.Tick(s, 1.0);
                    s.PlaySeconds = play; // 時間は進めない (しばらく効く品・利子もそのまま)
                    s.Boosts.Clear();
                    foreach (var kv in boosts) s.Boosts[kv.Key] = kv.Value;
                    s.SpecialScore = s.Credits - cr;
                    s.LastResult = $"生産が 60 秒ぶん進んだ　出荷 +{Math.Floor(s.Shipped - shipped):0} 個・+{Math.Floor(s.Credits - cr):0} Cr";
                    break;
                }
            }
        }

        // ================= 効き目 (LineSim などが使う) =================

        /// <summary>工程の速さに掛ける倍率 (彗星・重力異常・停電・宝箱・商船団・怪しい品・闇市)。</summary>
        public static double SpeedMultiplier(LineState s, string stage)
        {
            if (s == null) return 1.0;
            double m = 1.0;
            if (IsActive(s, "comet")) m *= CometSpeedOf(s);
            if (IsActive(s, "gravity")) m *= GravitySpeedOf(s);
            if (IsActive(s, "blackout")) return 0;
            if (s.Boosts.Count > 0)
            {
                if (Left(s, "chest") > 0) m *= ChestSpeed;
                if (Left(s, "cv_boost") > 0) m *= 1.3;
                double sm = Left(s, "sf_smuggle");
                if (sm > 30) m *= 1.6; else if (sm > 0) m *= 0.7;
                double oil = Left(s, "sh_oil");
                if (oil > 20) m *= 2.0; else if (oil > 0) return 0;
                if (Left(s, "sf_fuel") > 0) return 0;
                if (Left(s, "bm_fix:" + stage) > 0) m *= HasReversal(s, "故障", 2) ? 2.0 : 1.0;
            }
            if (s.Black.Count > 0) m *= BlackSpeed(s, stage);
            return m;
        }

        /// <summary>出荷の売値に掛ける倍率 (日食・商船団・裏取引・闇市)。</summary>
        public static double SaleMultiplier(LineState s)
        {
            if (s == null) return 1.0;
            double m = 1.0;
            if (IsActive(s, "eclipse")) m *= EclipseSaleOf(s);
            if (Left(s, "cv_sale") > 0) m *= 1.5;
            if (Left(s, "sf_contract") > 0) m *= 2.0;
            if (s.Black.Count > 0)
            {
                m *= Math.Pow(1.4, BlackCount(s, "bm_compass")) * Math.Pow(0.8, BlackCount(s, "bm_vault")); // 重ねると重なる
                if (HasReversal(s, "悪運", 2) && BadTime(s)) m *= HasReversal(s, "悪運", 3) ? 2.5 : 2.0;
            }
            return m;
        }

        /// <summary>マージ倍率に足す分 (流星群・合成の触媒・改造触媒)。</summary>
        public static double MergeBonus(LineState s)
        {
            if (s == null) return 0;
            double b = 0;
            if (IsActive(s, "meteor")) b += MeteorMergeBonus * Amp(s);
            if (Left(s, "cv_catalyst") > 0) b += 1;
            if (Left(s, "sf_catalyst") > 0) b += 2;
            return b;
        }

        /// <summary>凍結でマージできない。</summary>
        public static bool MergeBlocked(LineState s) => IsActive(s, "freeze");

        /// <summary>宇宙ゴミで埋まっている枠の数。</summary>
        public static int DebrisIn(LineState s, string stage) => s != null && stage != null && IsActive(s, "debris") && s.Debris.TryGetValue(stage, out var n) ? n : 0;

        /// <summary>残っている宇宙ゴミの数 (全工程)。</summary>
        public static int DebrisLeft(LineState s)
        {
            if (!IsActive(s, "debris")) return 0;
            int n = 0;
            foreach (var kv in s.Debris) n += Math.Max(0, kv.Value);
            return n;
        }

        /// <summary>宇宙ゴミ 1 つを片付けた Cr (船の目標の 0.3%。10 Cr 単位)。</summary>
        public static double DebrisCredits(LineState s) => s == null ? 0 : Math.Max(10, Math.Round(s.ShipNeed * DebrisRate / 10) * 10);

        /// <summary>
        /// 宇宙ゴミを 1 つ片付ける (Issue #114 の答え: 片付けたら Cr)。stage を省くと、律速の工程から (無ければ前から) 片付ける。
        /// 枠が 1 つ空き、Cr がもらえる。もらった Cr (片付けられなければ 0)。全部片付けたらイベントは終わる。
        /// </summary>
        public static double DebrisClear(LineState s, string stage = null)
        {
            if (!IsActive(s, "debris")) return 0;
            if (stage == null || DebrisIn(s, stage) <= 0)
            {
                stage = null;
                string b = LineAnalysis.Bottleneck(s);
                if (DebrisIn(s, b) > 0) stage = b;
                else foreach (var st in s.Layout.Stages) if (DebrisIn(s, st.Id) > 0) { stage = st.Id; break; }
            }
            if (stage == null) return 0;
            int left = s.Debris[stage] - 1;
            if (left > 0) s.Debris[stage] = left; else s.Debris.Remove(stage);
            LineBoardOps.SyncDebris(s); // 盤のマスが 1 つ使えるようになる
            double cr = DebrisCredits(s);
            s.Credits += cr;
            s.SpecialTotal += cr;
            if (DebrisLeft(s) <= 0)
            {
                s.LastResult = $"ゴミを全部片付けた　+{s.SpecialTotal:0} Cr";
                End(s);
            }
            return cr;
        }

        /// <summary>このミニゲームのあいだも工場を動かすか (信号の解読。Issue #96 の答え: 生産は止めない。酸素は止まる)。</summary>
        public static bool FactoryRunsDuringGame(string id) => id == "signal";

        /// <summary>レア設備の出やすさに掛ける倍率 (オーロラ。重なる)。</summary>
        public static double RareMultiplier(LineState s) => s == null ? 1.0 : 1.0 + AuroraPer(s) * Math.Max(0, s.Aurora);

        /// <summary>酸素の減りに掛ける倍率 (裏取引 ×1.5・盗品の燃料 0・酸素吸いのファン ×1.15)。</summary>
        public static double OxygenDrain(LineState s)
        {
            if (s == null) return 1.0;
            if (Left(s, "sf_fuel") > 0) return 0;
            double m = 1.0;
            if (Left(s, "sf_contract") > 0) m *= 1.5;
            m *= 1.0 + 0.15 * BlackCount(s, "bm_fan");
            return m;
        }

        /// <summary>障害が起きない (商船団の障害よけ)。</summary>
        public static bool NoFaults(LineState s) => Left(s, "cv_guard") > 0;

        /// <summary>障害が直ったあと次の障害までの秒数を縮める (地震 20 秒・改造触媒 40・あやしい金貨 25・闇市の故障/悪運 60)。0 なら縮めない。</summary>
        public static double FaultGap(LineState s)
        {
            if (s == null) return 0;
            if (IsActive(s, "quake")) return QuakeGapOf(s);
            if (Left(s, "sh_coin") > 0) return 25;
            if (Left(s, "sf_catalyst") > 0) return 40;
            if (HasBlack(s, "bm_crane") || HasBlack(s, "bm_compass")) return 60;
            return 0;
        }

        /// <summary>障害が直ったとき (LineEvents が呼ぶ): 闇市の逆手「修理の熱」。</summary>
        public static void OnFaultEnd(LineState s, string stage)
        {
            if (s == null || stage == null || !HasReversal(s, "故障", 2)) return;
            s.Boosts["bm_fix:" + stage] = 10;
            if (HasReversal(s, "故障", 3)) { double cr = Math.Floor(LineSim.LineProductsPerSecond(s) * 10 * LineSim.SalePrice(s)); s.Credits += cr; }
        }

        /// <summary>船ができたとき: 闇市の逆手「利払いの見返り」(闇市で払った Cr の 2 倍・3 倍)。返した Cr。</summary>
        public static double OnShipComplete(LineState s)
        {
            if (s == null || s.BlackPaid <= 0 || !HasReversal(s, "負債", 2)) return 0;
            double back = s.BlackPaid * (HasReversal(s, "負債", 3) ? 3 : 2);
            s.Credits += back;
            s.BlackPaid = 0;
            return back;
        }

        /// <summary>マージで2段上がる確率に足す分 (闇市: 不安定な合成機・逆手「勝負師の血」)。</summary>
        public static double LuckyBonus(LineState s, double baseChance)
        {
            if (s == null || s.Black.Count == 0) return 0;
            double b = 0.2 * BlackCount(s, "bm_lottery");
            if (HasReversal(s, "博打", 2)) b += (baseChance + b) * 0.5;
            return b;
        }

        /// <summary>カードの枚数に足す分 (信号の解読 +2・借りた酸素 −2・闇市の封印 −1)。開いているショップのぶん。</summary>
        public static int CardBonus(LineState s)
            => s == null ? 0 : s.ShopCardsNow - (HasBlack(s, "bm_seal") && !HasReversal(s, "封印", 3) ? 1 : 0);

        private static double Left(LineState s, string key) => s != null && s.Boosts.TryGetValue(key, out var v) ? v : 0;

        private static void StartFaultNow(LineState s, int salt)
        {
            if (s.Layout == null || LineFrontier.HasIronWall(s) && s.FaultCount == 0) return;
            var rng = new Random(Seed(s, salt));
            var stages = s.Layout.Stages;
            var st = stages[rng.Next(stages.Count)];
            if (LineShop.Count(s, st.Id) == 0) return;
            LineEvents.StartFault(s, st.Id, (LineFaultKind)(1 + rng.Next(3)));
        }

        // ================= タップ・ミニゲームの結果 =================

        /// <summary>宇宙クジラの泡の Cr (大きな泡は ×5)。</summary>
        public static double BubbleCredits(LineState s, bool big)
            => Math.Max(10, Math.Round(s.ShipNeed * WhaleBubbleRate / 10) * 10) * (big ? WhaleBigTimes : 1) * (1 + BubblePerLevel * LineFrontier.Level(s, "ev_whale_bubble")) * Amp(s);

        /// <summary>泡を1つタップした。もらった Cr。</summary>
        public static double WhaleTap(LineState s, bool big)
        {
            if (!IsActive(s, "whale") || s.SpecialScore >= WhaleBubbles) return 0;
            double cr = BubbleCredits(s, big);
            s.Credits += cr;
            s.SpecialScore++;
            s.SpecialTotal += cr;
            return cr;
        }

        /// <summary>
        /// 海賊の宝箱を開ける: 効果アイテム (全工程 +30% 60 秒) と入手アイテム (消費アイテム。アイテム枠へ) を両方もらえる (Issue #101 の答え)。
        /// 宝箱の鍵があれば、さらにレア設備が入っていることがある。
        /// </summary>
        public static string PirateOpen(LineState s)
        {
            if (s == null || s.SpecialId != "pirate" || s.SpecialPhase != LineSpecialPhase.Notice) return null;
            var rng = new Random(Seed(s, 3));
            var got = new List<string>();
            for (int i = 0; i < Amp(s); i++) got.Add(OpenChest(s, rng)); // イベント増幅なら 2 つ
            s.LastResult = string.Join("\n", got);
            End(s);
            return s.LastResult;
        }

        private static string OpenChest(LineState s, Random rng)
        {
            var got = new List<string>();
            // 宝箱の鍵: レア設備 (律速の工程。盤に置ける場所があれば置き、無ければ手持ちへ)
            if (rng.NextDouble() < ChestRareChance(s))
            {
                string stage = ChestStage(s);
                if (stage != null)
                {
                    int rar = rng.NextDouble() < 0.2 ? 2 : 1;
                    var to = LineBoardOps.GrantTo(s, stage, LineBoardOps.ShapeFor(s, 3, s.Merges, rar), LineUnit.Make(1, rar)); // 置ける場所があれば盤へ、無ければ手持ちへ、手持ちも満杯なら Cr に換える (#280・#292)
                    LineCodex.Register(s, stage, rar);
                    string where = to == LineBoardOps.GrantResult.Hand ? "・手持ちへ" : to == LineBoardOps.GrantResult.Credits ? "・置き場が無いので Cr に換えた" : "";
                    got.Add($"レア設備: {s.Layout.Get(stage)?.Name ?? stage} ({(rar == 2 ? "エピック" : "レア")}{where})");
                }
            }
            s.Boosts["chest"] = Left(s, "chest") + 60;
            got.Add("効果アイテム: 全工程の速さ +30% (60 秒)");
            var item = LineItems.All[rng.Next(LineItems.All.Count)];
            LineItems.Add(s, item.Id);
            got.Add($"入手アイテム: {item.Name} (アイテム枠へ)");
            return string.Join("　", got);
        }

        /// <summary>宝箱のレア設備の工程 (律速の工程。置き場が無ければ手持ちに入る)。</summary>
        private static string ChestStage(LineState s)
        {
            if (s?.Layout == null) return null;
            string b = LineAnalysis.Bottleneck(s);
            return b != null && s.Layout.HasStage(b) ? b : s.Layout.Stages.Count > 0 ? s.Layout.Stages[0].Id : null;
        }

        /// <summary>信号の解読の結果 (成功で次のショップのカード +2。失敗しても損はない)。</summary>
        public static void SignalResult(LineState s, bool ok)
        {
            if (s == null || s.SpecialId != "signal") return;
            LineAbilities.OnMinigame(s, ok); // キャラクターの能力 11
            if (ok) s.ShopCardBonus += SignalCardsOf(s);
            s.LastResult = ok ? $"解読成功！ 次のスキルショップのカード +{SignalCardsOf(s)} 枚" : "信号を見失った。次のショップはいつもどおり";
            End(s);
        }

        /// <summary>結晶の雨の結果 (小・中・大の数)。もらった Cr。</summary>
        public static double CrystalResult(LineState s, int small, int mid, int big)
        {
            if (s == null || s.SpecialId != "crystal") return 0;
            double unit = CrystalUnit(s);
            double cr = unit * (Math.Max(0, small) + 3 * Math.Max(0, mid) + 10 * Math.Max(0, big));
            s.Credits += cr;
            s.LastResult = $"集めた結晶　小 ×{small}・中 ×{mid}・大 ×{big}　+{cr:0} Cr";
            End(s);
            return cr;
        }

        /// <summary>結晶 1 つ (小) の Cr。</summary>
        public static double CrystalUnit(LineState s) => s == null ? 0 : Math.Max(5, Math.Round(s.ShipNeed * CrystalRate)) * Amp(s);

        /// <summary>賭博師に賭けられる上限 (持っている Cr の半分)。</summary>
        public static double GambleMax(LineState s) => s == null ? 0 : Math.Floor(s.Credits * (LineFrontier.Level(s, "ev_gamble") > 0 ? GambleShareBig : GambleShare));

        /// <summary>コイントス (heads = 表)。当たれば賭けた Cr が 2 倍、はずれなら 0。当たったら true。</summary>
        public static bool GambleFlip(LineState s, double bet, bool heads)
        {
            if (s == null || s.SpecialId != "gamble") return false;
            bet = Math.Max(0, Math.Min(Math.Floor(bet), GambleMax(s)));
            bool win, coin;
            if (LineAbilities.Has(s, LineAbility.Gambler))
            {
                win = new Random(Seed(s, 4)).NextDouble() < LineAbilities.CoinWinChance(s); // キャラクターの能力 4: 運が上がる
                coin = win == heads;
            }
            else
            {
                coin = new Random(Seed(s, 4)).NextDouble() < 0.5; // 表が出た
                win = coin == heads;
            }
            double gain = bet * Amp(s); // イベント増幅: 当たりの払い戻し 2 倍
            s.Credits += win ? gain : -bet;
            s.SpecialScore = win ? 1 : 0;
            s.LastResult = (coin ? "表" : "裏") + (win ? $"が出た　当たり！ +{gain:0} Cr" : $"が出た　はずれ…… −{bet:0} Cr");
            End(s);
            return win;
        }

        /// <summary>海賊団にシールドを破られたときに取られる Cr (持っている Cr の 25%。通行料と呼んでいた額)。</summary>
        public static double RaidToll(LineState s) => s == null ? 0 : Math.Floor(s.Credits * RaidTollShare * (LineFrontier.Level(s, "gd_toll") > 0 ? 1 - TollCut : 1)); // 略奪の値切り

        /// <summary>迎え撃った結果 (撃墜した数 / 12)。追い払えば落とし物 +Cr。</summary>
        public static void RaidResult(LineState s, bool win, int downed = 0)
        {
            if (s == null || s.SpecialId != "raid") return;
            LineAbilities.OnMinigame(s, win); // キャラクターの能力 11
            if (win)
            {
                double drop = Math.Max(10, Math.Round(s.ShipNeed * RaidDropRate / 10) * 10);
                s.Credits += drop;
                s.LastResult = $"撃退！ 海賊船 {downed} 隻を撃墜。落とし物 +{drop:0} Cr";
                End(s);
            }
            else RaidLose(s);
        }

        private static void RaidLose(LineState s)
        {
            double toll = RaidToll(s);
            s.Credits -= toll;
            s.LastResult = $"シールドが破られた。海賊団に −{toll:0} Cr 持っていかれた (設備はこわれない)";
            End(s);
        }

        /// <summary>停電の予備電源 (0..1 をためる)。100% で復旧して true。</summary>
        public static bool BlackoutCharge(LineState s, double add)
        {
            if (!IsActive(s, "blackout")) return false;
            s.SpecialScore = Math.Min(1.0, s.SpecialScore + Math.Max(0, add));
            if (s.SpecialScore < 1.0 - 1e-9) return false;
            var d = Find("blackout");
            s.LastResult = $"電気が戻った (予備電源で {Math.Max(0, s.SpecialLeft):0} 秒はやく復旧)";
            End(s);
            return true;
        }

        /// <summary>ブラックホールに吸われる設備のある工程 (2 台以上ある工程のうち一番台数が多いもの。無ければ null)。</summary>
        public static string BlackholeTarget(LineState s)
        {
            if (s?.Layout == null) return null;
            string best = null;
            int n = 1;
            foreach (var st in s.Layout.Stages)
            {
                int c = LineShop.Count(s, st.Id);
                if (c > n) { n = c; best = st.Id; }
            }
            return best;
        }

        /// <summary>
        /// ブラックホールに吸われる設備 1 台 (盤の設備) を決める (Issue #272・#292)。優先順:
        /// 1. pieceId: ミニゲームで吸われた台の Id (盤にあればそれ。変更前は工程と Lv で探していたので、同じ Lv の台は見分けがつかなかった)
        /// 2. stage・tier: 吸われた台の工程と Lv だけ分かるとき。その工程で Lv が一番近い台 (同じだけ離れていたら低い Lv、同じ Lv ならレア度の低い台)。tier が 0 以下ならその工程の一番低い台
        /// 3. どちらも分からない (吸われた台を知らせないとき・読み直しなど): 盤の核 (中心) に一番近い台 (変更前は前ぶれの目印 <see cref="BlackholeTarget"/> の工程の一番低い台)
        /// 核からの近さは、設備の占めるマスのうち中心に一番近いマスで測る。同じなら Lv の低い台・レア度の低い台・Id の小さい台。
        /// 吸われる台が無ければ null。盤は変えない。
        /// </summary>
        public static LinePiece BlackholeVictimPiece(LineState s, int pieceId = 0, string stage = null, int tier = 0)
        {
            if (s?.Layout == null) return null;
            LineBoardOps.Reconcile(s);
            var board = s.Board;
            var byId = pieceId > 0 ? board.Find(pieceId) : null;
            if (byId != null) return byId;
            var def = string.IsNullOrEmpty(stage) ? null : s.Layout.Get(stage);
            if (def != null)
            {
                LinePiece best = null;
                int bestGap = int.MaxValue;
                foreach (var p in board.Pieces)
                {
                    if (p.Equipment.Kind != def.Kind) continue;
                    int gap = tier > 0 ? Math.Abs(p.Equipment.Tier - tier) : 0;
                    if (best == null || gap < bestGap || (gap == bestGap && LowerThan(p, best))) { best = p; bestGap = gap; }
                }
                if (best != null) return best;
            }
            LinePiece core = null;
            double coreDist = double.MaxValue;
            foreach (var p in board.Pieces)
            {
                double d = CoreDistance(board, p);
                if (core == null || d < coreDist - 1e-9 || (Math.Abs(d - coreDist) <= 1e-9 && LowerThan(p, core))) { core = p; coreDist = d; }
            }
            return core;
        }

        // 同じ近さのときの順: Lv の低い台 → レア度の低い台 → Id の小さい台
        private static bool LowerThan(LinePiece a, LinePiece b)
        {
            if (a.Equipment.Tier != b.Equipment.Tier) return a.Equipment.Tier < b.Equipment.Tier;
            if (a.Equipment.Rarity != b.Equipment.Rarity) return a.Equipment.Rarity < b.Equipment.Rarity;
            return a.Id < b.Id;
        }

        /// <summary>盤の核 (中心) から、設備の占めるマスのうち一番近いマスまでの距離 (マス単位)。</summary>
        public static double CoreDistance(LineBoard board, LinePiece piece)
        {
            double cx = (board.Cols - 1) / 2.0, cy = (board.Rows - 1) / 2.0, best = double.MaxValue;
            foreach (var c in piece.Cells())
            {
                double d = Math.Sqrt((c.X - cx) * (c.X - cx) + (c.Y - cy) * (c.Y - cy));
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>
        /// <see cref="BlackholeVictimPiece"/> が選ぶ台の工程と値 (画面の演出用。無ければ false)。
        /// </summary>
        public static bool BlackholeVictim(LineState s, int pieceId, string stage, int tier, out string victimStage, out int unit)
        {
            victimStage = null;
            unit = -1;
            var piece = BlackholeVictimPiece(s, pieceId, stage, tier);
            if (piece == null) return false;
            foreach (var st in s.Layout.Stages)
                if (st.Kind == piece.Equipment.Kind) { victimStage = st.Id; break; }
            unit = piece.Equipment.Unit;
            return victimStage != null;
        }

        /// <summary>工程と Lv だけ分かるとき (Id を知らせないとき) の <see cref="BlackholeVictim(LineState,int,string,int,out string,out int)"/>。</summary>
        public static bool BlackholeVictim(LineState s, string stage, int tier, out string victimStage, out int unit)
            => BlackholeVictim(s, 0, stage, tier, out victimStage, out unit);

        /// <summary>
        /// 守った結果 (Issue #272)。失敗するとミニゲームで吸われた 1 台 (Id は lostPieceId。分からなければ lostStage・lostTier。<see cref="BlackholeVictimPiece"/>) をうしなう。
        /// 吸われた台を知らせないときは、盤の核に一番近い台。
        /// うしなった設備の値 (無ければ -1)。画面が結果の演出に使えるよう、SpecialScore にもうしなった値 (うしなわなければ 0) を残す。
        /// うしなう設備が施設ブーストの対象なら、ブーストも終わる (盤から無くなるため。<see cref="LineFacilityBoost.Tick"/>)。
        /// </summary>
        public static int BlackholeResult(LineState s, bool ok, string lostStage = null, int lostTier = 0, int lostPieceId = 0)
        {
            if (s == null || s.SpecialId != "blackhole") return -1;
            LineAbilities.OnMinigame(s, ok); // キャラクターの能力 11
            int lost = -1;
            var victim = ok ? null : BlackholeVictimPiece(s, lostPieceId, lostStage, lostTier);
            if (victim != null && LineBoardOps.Destroy(s, victim.Id, out string stage, out int unit))
            {
                lost = unit;
                var name = s.Layout.Get(stage)?.Name ?? stage;
                s.LastResult = $"吸い込まれた…… {name}の Lv{LineUnit.Tier(lost)} をうしなった (盤のマスが空いた)";
            }
            else s.LastResult = "逃げ切った！ ブラックホールは消えていった";
            s.SpecialScore = Math.Max(0, lost);
            End(s);
            return lost;
        }

        // ================= 塔 =================

        /// <summary>塔のエネルギー (0..1)。</summary>
        public static double TowerEnergy(LineState s) => s == null || s.TowerGoal <= 0 ? 0 : Math.Min(1.0, (s.Shipped - s.TowerStart) / s.TowerGoal);

        private static void TowerTick(LineState s)
        {
            int tier = (int)Math.Floor(TowerEnergy(s) * 3 + 1e-9);
            while (s.TowerTier < tier && s.TowerTier < 3)
            {
                s.TowerTier++;
                s.Frontier += Amp(s); // 届いた段の分はすぐ足す (途中で終わってももらえる。イベント増幅なら 2 ずつ)
                s.FrontierEarned += Amp(s);
            }
            s.LastResult = $"信号塔が宇宙へ信号を送った　開拓データ +{s.TowerTier * Amp(s)} (エネルギー {TowerEnergy(s) * 100:0}%)";
        }

        // ================= 店 =================

        public static readonly IReadOnlyList<LineSpecialGood> ConvoyGoods = new[]
        {
            new LineSpecialGood { Id = "cv_boost", Name = "全工程ブースト", Plus = "全工程の速さ +30%　60 秒", PriceRate = 0.05 },
            new LineSpecialGood { Id = "cv_sale", Name = "高値の契約", Plus = "出荷の売値 ×1.5　60 秒", PriceRate = 0.06 },
            new LineSpecialGood { Id = "cv_catalyst", Name = "合成の触媒", Plus = "マージ倍率 +1　45 秒", PriceRate = 0.065 },
            new LineSpecialGood { Id = "cv_guard", Name = "障害よけ", Plus = "障害が起きない　3 分", PriceRate = 0.04 },
        };

        /// <summary>商船団の品が効く秒数 (スキルショップの品のカードも同じ。Issue #187)。</summary>
        public static double ConvoySeconds(string id) => id == "cv_guard" ? 180 : id == "cv_catalyst" ? 45 : 60;

        /// <summary>商船団の品を探す (無ければ null)。</summary>
        public static LineSpecialGood FindConvoyGood(string id)
        {
            foreach (var g in ConvoyGoods) if (g.Id == id) return g;
            return null;
        }

        public static readonly IReadOnlyList<LineSpecialGood> ShadyGoods = new[]
        {
            new LineSpecialGood { Id = "sh_oil", Name = "暴走オイル", Plus = "全工程の速さ ×2 (60 秒)", Minus = "全工程 停止 (20 秒)", MinusWhen = "そのあと", PriceRate = 0.05 },
            new LineSpecialGood { Id = "sh_o2", Name = "借りた酸素", Plus = "酸素 +2 分", Minus = "次のスキルショップのカードが 2 枚へる", MinusWhen = "そのあと", PriceRate = 0.06 },
            new LineSpecialGood { Id = "sh_coin", Name = "あやしい金貨", Plus = "すぐに Cr (船の目標の 10%)", Minus = "障害が 2 回 起きる (60 秒のうち)", MinusWhen = "同時に", PriceRate = 0.02 },
        };

        public static readonly IReadOnlyList<LineSpecialGood> FleetGoods = new[]
        {
            new LineSpecialGood { Id = "sf_smuggle", Name = "密輸ブースター", Plus = "全工程の速さ +60%　60 秒", Minus = "全工程の速さ −30%　30 秒", MinusWhen = "そのあと", PriceRate = 0.035 },
            new LineSpecialGood { Id = "sf_contract", Name = "裏取引の契約", Plus = "出荷の売値 ×2　45 秒", Minus = "酸素の減りが 1.5 倍", MinusWhen = "同時に", PriceRate = 0.04 },
            new LineSpecialGood { Id = "sf_catalyst", Name = "改造触媒", Plus = "マージ倍率 +2　45 秒", Minus = "障害が起きやすい ×3", MinusWhen = "同時に", PriceRate = 0.042 },
            new LineSpecialGood { Id = "sf_fuel", Name = "盗品の燃料", Plus = "酸素が減らない　20 秒", Minus = "全工程 停止 (20 秒)", MinusWhen = "同時に", PriceRate = 0.12 },
        };

        /// <summary>闇市の品 (困りごと 8 種 × 1)。逆手: 同じ困りごとを 2 つで I、3 つで II。</summary>
        public static readonly IReadOnlyList<LineSpecialGood> BlackGoods = new[]
        {
            new LineSpecialGood { Id = "bm_crane", Name = "錆びたクレーン", Tag = "故障", Plus = "全工程の速さ +20%", Minus = "障害が来やすい", PriceRate = 0.02 },
            new LineSpecialGood { Id = "bm_lottery", Name = "くじ引き炉", Tag = "博打", Plus = "マージで 2 段上がる確率 +20%", Minus = "律速の工程が 10 秒ごとに 20% で止まる", PriceRate = 0.07 },
            new LineSpecialGood { Id = "bm_fan", Name = "酸素吸いのファン", Tag = "酸素", Plus = "全工程の速さ +20%", Minus = "酸素の減り +15%", PriceRate = 0.03 },
            new LineSpecialGood { Id = "bm_compass", Name = "呪いの羅針盤", Tag = "悪運", Plus = "出荷の売値 +40%", Minus = "障害が来やすい", PriceRate = 0.03 },
            new LineSpecialGood { Id = "bm_press", Name = "重い装甲プレス", Tag = "圧迫", Plus = "律速の工程 ×1.5", Minus = "律速の前の工程 −30%", PriceRate = 0.04 },
            new LineSpecialGood { Id = "bm_vault", Name = "借金の金庫", Tag = "負債", Plus = "すぐに Cr (船の目標の 15%)", Minus = "出荷の売値 −20%", PriceRate = 0.01 },
            new LineSpecialGood { Id = "bm_seal", Name = "封印の箱", Tag = "封印", Plus = "全工程の速さ +30%", Minus = "スキルショップのカード −1", PriceRate = 0.06 },
            new LineSpecialGood { Id = "bm_drill", Name = "暴走ドリル", Tag = "停止", Plus = "律速の工程 ×2.5", Minus = "律速の工程が 10 秒ごとに 20% で止まる", PriceRate = 0.05 },
        };

        /// <summary>逆手の説明 (困りごと → I と II)。</summary>
        public static string ReversalText(string tag, int level) => (tag, level) switch
        {
            ("故障", 2) => "設備が直るたび、その工程の速さ ×2 (10 秒)",
            ("故障", 3) => "直るたび、さらに 10 秒ぶんの売上の Cr",
            ("博打", 2) => "2 段上がる確率 ×1.5",
            ("博打", 3) => "止まる確率が 0 に",
            ("酸素", 2) => "酸素が 1 分を切ると、全工程の速さ ×1.5",
            ("酸素", 3) => "残り 1 分で ×2、30 秒で ×3",
            ("悪運", 2) => "悪い天気・障害・悪いイベントの間、出荷の売値 ×2",
            ("悪運", 3) => "その間の売値 ×2.5",
            ("圧迫", 2) => "下げられている工程も ×1 に戻る",
            ("圧迫", 3) => "下げられていた工程 +30%",
            ("負債", 2) => "闇市で払った Cr の 2 倍を、船ができたときに受け取る",
            ("負債", 3) => "3 倍になる",
            ("封印", 2) => "封印の品 1 つごとに、全工程の速さ +15%",
            ("封印", 3) => "+30% になり、カード −1 が効かなくなる",
            ("停止", 2) => "止まっていた工程が動き出すと ×3 (8 秒)",
            ("停止", 3) => "×4・12 秒になる",
            _ => "",
        };

        /// <summary>
        /// キャラクターの能力 15 でだけ、店のイベントの品に 1 つ足される品 (Issue #350。すぐ効く品で、時間つきの効果や持ち物の仕組みには入れない。数字は仮)。
        /// 闇市とレア設備ショップは、並びの数を 1 つ増やす (BlackFor・DealRareShop)。
        /// </summary>
        public static readonly IReadOnlyList<LineSpecialGood> BonusGoods = new[]
        {
            new LineSpecialGood { Id = "cv_o2", Name = "酸素の補給", Plus = "酸素 +1 分 (すぐ)", PriceRate = 0.05 },
            new LineSpecialGood { Id = "sh_cash", Name = "あやしい小切手", Plus = "すぐに Cr (船の目標の 5%)", Minus = "障害が 1 回 起きる", MinusWhen = "同時に", PriceRate = 0.03 },
            new LineSpecialGood { Id = "sf_ration", Name = "横流しの酸素", Plus = "酸素 +90 秒 (すぐ)", Minus = "障害が 1 回 起きる", MinusWhen = "同時に", PriceRate = 0.04 },
        };

        private static LineSpecialGood BonusFor(string eventId)
        {
            string id = eventId == "convoy" ? "cv_o2" : eventId == "shady" ? "sh_cash" : "sf_ration";
            foreach (var g in BonusGoods) if (g.Id == id) return g;
            return null;
        }

        private static IReadOnlyList<LineSpecialGood> WithBonus(LineState s, IReadOnlyList<LineSpecialGood> goods)
        {
            if (LineAbilities.ShopEventGoodsBonus(s) <= 0) return goods;
            var list = new List<LineSpecialGood>(goods);
            list.Add(BonusFor(s.SpecialId)); // キャラクターの能力 15: 品が 1 つ増える
            return list;
        }

        public static IReadOnlyList<LineSpecialGood> GoodsOf(LineState s)
        {
            switch (s?.SpecialId)
            {
                case "convoy": return WithBonus(s, ConvoyGoods);
                case "shady": return WithBonus(s, ShadyGoods);
                case "shadyfleet": return WithBonus(s, FleetGoods);
                case "blackmarket": return BlackFor(s);
                case "rareshop": return s.RareGoods;
                default: return Array.Empty<LineSpecialGood>();
            }
        }

        /// <summary>闇市に並ぶ 4 品 (来るたびに変わる)。</summary>
        private static List<LineSpecialGood> BlackFor(LineState s)
        {
            var rng = new Random(Seed(s, 5));
            var pool = new List<LineSpecialGood>(BlackGoods);
            var list = new List<LineSpecialGood>();
            for (int i = 0; i < 4 + LineAbilities.ShopEventGoodsBonus(s) && pool.Count > 0; i++) { int k = rng.Next(pool.Count); list.Add(pool[k]); pool.RemoveAt(k); }
            return list;
        }

        public static LineSpecialGood FindGood(LineState s, string id)
        {
            foreach (var g in GoodsOf(s)) if (g.Id == id) return g;
            return null;
        }

        /// <summary>店の値段 (船の目標 × 割合。10 Cr 単位)。レア設備はショップの値段 × 1.5。</summary>
        public static double PriceOf(LineState s, LineSpecialGood g)
        {
            if (s == null || g == null) return double.PositiveInfinity;
            if (g.Stage != null) return Math.Round(LineStore.PriceOf(s, g.Stage, 1, g.Rarity, LineBoardOps.GoodShape(s, g.Id)) * 1.5 / Amp(s) / 10) * 10; // 形の係数つき (#287)。イベント増幅で半額
            return Math.Max(10, Math.Round(s.ShipNeed * g.PriceRate / 10) * 10);
        }

        public static bool CanBuy(LineState s, LineSpecialGood g)
        {
            if (!IsOpen(s) || g == null || s.Credits < PriceOf(s, g) - 1e-9) return false;
            if (g.Stage != null) return !s.SpecialSold.Contains(g.Id) && LineBoardOps.CanStore(s, LineBoardOps.GoodShape(s, g.Id));
            if (s.SpecialId == "blackmarket" || s.SpecialId == "shady" || g.Id == "cv_o2" || g.Id == "sf_ration") return !s.SpecialSold.Contains(g.Id);
            return true; // 商船団の品は重ねて買える (時間がのびる)
        }

        /// <summary>店で買う。買えたら true。</summary>
        public static bool Buy(LineState s, string id)
        {
            var g = FindGood(s, id);
            if (!CanBuy(s, g)) return false;
            double price = PriceOf(s, g);
            s.Credits -= price;
            s.SpecialSold.Add(g.Id);
            if (g.Id == "cv_o2" || g.Id == "sh_cash" || g.Id == "sf_ration") { BuyBonus(s, g.Id); return true; } // 能力 15 の足される品
            switch (s.SpecialId)
            {
                case "convoy": s.Boosts[g.Id] = Left(s, g.Id) + ConvoySeconds(g.Id) * Amp(s); break; // イベント増幅で時間 2 倍
                case "shadyfleet": BuyFleet(s, g.Id); break;
                case "shady": s.Items[g.Id] = (s.Items.TryGetValue(g.Id, out var n) ? n : 0) + 1; break; // 消費アイテム (アイテム枠へ)
                case "blackmarket":
                    PlaceBlack(s);
                    s.Black.Add(g.Id);
                    s.BlackPaid += price;
                    if (g.Id == "bm_vault") s.Credits += Math.Round(s.ShipNeed * 0.15 / 10) * 10;
                    break;
                case "rareshop":
                    LineBoardOps.AddToHand(s, g.Stage, LineBoardOps.GoodShape(s, g.Id), LineUnit.Make(1, g.Rarity)); // 買うと手持ちへ (#280)
                    LineCodex.Register(s, g.Stage, g.Rarity);
                    break;
            }
            return true;
        }

        private static void BuyBonus(LineState s, string id)
        {
            switch (id)
            {
                case "cv_o2": s.OxygenLeft = Math.Min(LineOxygen.Full, s.OxygenLeft + 60); break;
                case "sh_cash": s.Credits += Math.Round(s.ShipNeed * 0.05 / 10) * 10; if (!LineEvents.HasFault(s)) StartFaultNow(s, 13); break;
                case "sf_ration": s.OxygenLeft = Math.Min(LineOxygen.Full, s.OxygenLeft + 90); if (!LineEvents.HasFault(s)) StartFaultNow(s, 14); break;
            }
        }

        private static void BuyFleet(LineState s, string id)
        {
            switch (id)
            {
                case "sf_smuggle":
                    // 重ねて買うと効果の時間だけのびる (副作用は 1 回分)
                    double left = Left(s, id);
                    s.Boosts[id] = left > 30 ? left + 60 : 90;
                    break;
                case "sf_contract": s.Boosts[id] = Left(s, id) + 45; break;
                case "sf_catalyst": s.Boosts[id] = Left(s, id) + 45; break;
                case "sf_fuel": s.Boosts[id] = Left(s, id) + 20; break;
            }
        }

        /// <summary>怪しい宇宙人の品を持っている数。</summary>
        public static int ShadyCount(LineState s, string id) => s != null && s.Items.TryGetValue(id, out var n) ? n : 0;

        /// <summary>怪しい宇宙人の品を使う。使えたら true。</summary>
        public static bool UseShady(LineState s, string id)
        {
            if (ShadyCount(s, id) <= 0) return false;
            switch (id)
            {
                case "sh_oil": s.Boosts[id] = 80; break; // 60 秒 ×2 → 20 秒 停止
                case "sh_o2":
                    s.OxygenLeft = Math.Min(LineOxygen.Full, s.OxygenLeft + 120);
                    s.ShopCardBonus -= ShadyCardLoss;
                    break;
                case "sh_coin":
                    s.Credits += Math.Round(s.ShipNeed * 0.1 / 10) * 10;
                    s.Boosts[id] = 60;
                    if (!LineEvents.HasFault(s)) StartFaultNow(s, 12);
                    break;
                default: return false;
            }
            s.Items[id] = ShadyCount(s, id) - 1;
            if (s.Items[id] <= 0) s.Items.Remove(id);
            return true;
        }

        /// <summary>レア設備ショップの 4 品 (レア・エピック・エピック・伝説。工程はばらばら)。</summary>
        private static void DealRareShop(LineState s)
        {
            s.RareGoods.Clear();
            var rng = new Random(Seed(s, 6));
            var stages = new List<LineStageDef>(s.Layout.Stages);
            int[] rar = LineAbilities.ShopEventGoodsBonus(s) > 0 ? new[] { 1, 2, 2, 3, 2 } : new[] { 1, 2, 2, 3 }; // 能力 15: 1 つ増える
            for (int i = 0; i < rar.Length && s.Layout.Stages.Count > 0; i++)
            {
                if (stages.Count == 0) stages.AddRange(s.Layout.Stages); // 工程の数より品が多いとき (能力 15 の 5 品目) は、2 周目の工程から選ぶ
                var st = stages[rng.Next(stages.Count)];
                stages.Remove(st);
                s.RareGoods.Add(new LineSpecialGood { Id = "rs_" + i, Name = st.Name, Stage = st.Id, Rarity = rar[i], Plus = $"速さ ×{LineUnit.RareMultiplier(rar[i]):0.#}" });
            }
        }

        // ================= 闇市の効き目 =================

        public static bool HasBlack(LineState s, string id) => s != null && s.Black.Contains(id);
        public static int BlackCount(LineState s, string id) { int n = 0; if (s != null) foreach (var b in s.Black) if (b == id) n++; return n; }

        /// <summary>この困りごとの品を持っている数。</summary>
        public static int TagCount(LineState s, string tag)
        {
            int n = 0;
            if (s == null) return 0;
            foreach (var id in s.Black)
                foreach (var g in BlackGoods)
                    if (g.Id == id && g.Tag == tag) n++;
            return n;
        }

        /// <summary>逆手が発動しているか (同じ困りごとを need 個以上)。</summary>
        public static bool HasReversal(LineState s, string tag, int need) => TagCount(s, tag) >= need;

        /// <summary>
        /// 買った品 (先頭から count 個) で、いちばん多くそろった困りごとの数から決まる逆手の段: 0 = なし、1 = I (同じ困りごと 2 つ)、2 = II (3 つ以上)。
        /// 画面の演出 (Issue #271) 用。品の効き目は <see cref="HasReversal"/> が決めるので、ここは表示の段だけ。count が長さより大きければ全部。
        /// </summary>
        public static int ReversalLevel(IReadOnlyList<string> black, int count = int.MaxValue)
        {
            if (black == null) return 0;
            var counts = new Dictionary<string, int>();
            int best = 0;
            for (int i = 0; i < black.Count && i < count; i++)
            {
                string tag = null;
                foreach (var g in BlackGoods) if (g.Id == black[i]) { tag = g.Tag; break; }
                if (tag == null) continue;
                counts.TryGetValue(tag, out int n);
                counts[tag] = ++n;
                if (n > best) best = n;
            }
            return best >= 3 ? 2 : best >= 2 ? 1 : 0;
        }

        /// <summary>いま持っている闇市の品の逆手の段 (0 / 1 = I / 2 = II)。</summary>
        public static int ReversalLevel(LineState s) => s == null ? 0 : ReversalLevel(s.Black);

        /// <summary>
        /// 「止まる」(暴走ドリル・くじ引き炉。律速の工程が 10 秒ごとに 20% で止まる) の、いま止まっている残り秒 (Issue #271)。
        /// 止まっていない・止まる品がない・逆手 (博打 3 つ) で止まらないときは 0。画面の「▲止まる 0:10」の秒読み用。
        /// </summary>
        public static double BlackStopLeft(LineState s)
        {
            if (s == null || s.BlackStage == null || !StopsBlackStage(s)) return 0;
            long slot = (long)Math.Floor(s.PlaySeconds / 10);
            return Stopped(s, slot) ? Math.Max(0, (slot + 1) * 10 - s.PlaySeconds) : 0;
        }

        /// <summary>
        /// 停止の逆手 (止まっていた工程が動き出すと ×3 (8 秒)・II で ×4 (12 秒)) が効いている残り秒。効いていなければ 0 (Issue #271)。
        /// 画面の「◆×3 0:08」の秒読み用。
        /// </summary>
        public static double BlackBoostLeft(LineState s)
        {
            if (s == null || s.BlackStage == null || !StopsBlackStage(s) || !HasReversal(s, "停止", 2)) return 0;
            long slot = (long)Math.Floor(s.PlaySeconds / 10);
            if (!Stopped(s, slot - 1) || Stopped(s, slot)) return 0;
            double window = HasReversal(s, "停止", 3) ? 12 : 8;
            return Math.Max(0, window - (s.PlaySeconds - slot * 10));
        }

        /// <summary>止まる品 (暴走ドリル・くじ引き炉) があり、止まりが逆手 (博打 3 つ) で消えていない = 置いた工程が止まることがある。</summary>
        private static bool StopsBlackStage(LineState s)
            => BlackCount(s, "bm_drill") + BlackCount(s, "bm_lottery") > 0 && !HasReversal(s, "博打", 3);

        /// <summary>悪い天気・障害・マイナス系のイベントの間か。</summary>
        public static bool BadTime(LineState s)
        {
            var d = Current(s);
            return LineEvents.HasFault(s) || LineEvents.Weather(s) != LineWeather.Clear || d != null && !d.Plus;
        }

        private static double BlackSpeed(LineState s, string stage)
        {
            double m = 1.0;
            m *= 1.0 + 0.2 * BlackCount(s, "bm_crane") + 0.2 * BlackCount(s, "bm_fan");
            int seals = BlackCount(s, "bm_seal");
            m *= 1.0 + 0.3 * seals + (HasReversal(s, "封印", 3) ? 0.3 : HasReversal(s, "封印", 2) ? 0.15 : 0) * seals;
            if (HasReversal(s, "酸素", 2))
            {
                if (HasReversal(s, "酸素", 3)) m *= s.OxygenLeft < 30 ? 3.0 : s.OxygenLeft < 60 ? 2.0 : 1.0;
                else if (s.OxygenLeft < 60) m *= 1.5;
            }
            string slow = s.BlackStage;
            if (slow == null) return m;
            if (stage == slow)
            {
                m *= Math.Pow(1.5, BlackCount(s, "bm_press")) * Math.Pow(2.5, BlackCount(s, "bm_drill"));
                if (BlackCount(s, "bm_drill") + BlackCount(s, "bm_lottery") > 0 && !HasReversal(s, "博打", 3))
                {
                    long slot = (long)Math.Floor(s.PlaySeconds / 10);
                    if (Stopped(s, slot)) return 0;
                    if (Stopped(s, slot - 1) && HasReversal(s, "停止", 2) && s.PlaySeconds - slot * 10 < (HasReversal(s, "停止", 3) ? 12 : 8))
                        m *= HasReversal(s, "停止", 3) ? 4.0 : 3.0;
                }
            }
            else if (BlackCount(s, "bm_press") > 0 && IsBefore(s, stage, slow) && !HasReversal(s, "圧迫", 2)) m *= 0.7;
            else if (BlackCount(s, "bm_press") > 0 && IsBefore(s, stage, slow) && HasReversal(s, "圧迫", 3)) m *= 1.3;
            return m;
        }

        private static bool Stopped(LineState s, long slot)
        {
            unchecked { return new Random((int)(slot * 7919 + s.RunSeed * 31 + s.Planet)).NextDouble() < 0.2; }
        }

        private static bool IsBefore(LineState s, string stage, string slow)
        {
            var list = s.Layout.Stages;
            for (int i = 1; i < list.Count; i++) if (list[i].Id == slow) return list[i - 1].Id == stage;
            return false;
        }

        /// <summary>闇市の品を置く工程 (買ったときの律速)。</summary>
        public static void PlaceBlack(LineState s)
        {
            if (s != null && s.BlackStage == null) s.BlackStage = LineAnalysis.Bottleneck(s);
        }

        // ================= その他 =================

        /// <summary>盤の空きマスの数 (変更前: 工程ごとの空き枠の合計)。</summary>
        public static int FreeSlots(LineState s) => s == null ? 0 : s.Board.EmptyCount();

        /// <summary>脱出で次の惑星へ持っていくもの (オーロラ・次のショップの増減・惑星の歌)。酸素切れのやり直し (ゲームオーバー) ではオーロラは消える。</summary>
        public static void Carry(LineState from, LineState to, bool gameOver)
        {
            if (from == null || to == null) return;
            to.Aurora = gameOver ? 0 : from.Aurora;
            to.ShopCardBonus = from.ShopCardBonus;
            to.SongNext = from.SongNext;
        }

        /// <summary>保存してよい残り秒数のキー (特殊イベントの効き目)。</summary>
        public static bool IsBoostKey(string k)
        {
            if (string.IsNullOrEmpty(k)) return false;
            if (k == "chest" || k.StartsWith("bm_fix:", StringComparison.Ordinal)) return true;
            foreach (var g in ConvoyGoods) if (g.Id == k) return true;
            foreach (var g in ShadyGoods) if (g.Id == k) return true;
            foreach (var g in FleetGoods) if (g.Id == k) return true;
            return false;
        }

        public static LineSpecialGood FindShady(string id)
        {
            foreach (var g in ShadyGoods) if (g.Id == id) return g;
            return null;
        }

        /// <summary>手持ちにしてよい品 (怪しい宇宙人の品)。</summary>
        public static bool IsShadyItem(string id)
        {
            foreach (var g in ShadyGoods) if (g.Id == id) return true;
            return false;
        }

        private static int Seed(LineState s, int salt)
        {
            unchecked { return (((104729 * 31 + s.RunSeed) * 31 + s.Planet) * 31 + s.PlanetRetries) * 131 + s.SpecialCount * 17 + salt; }
        }
    }
}

using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>ショップのカードの種類。</summary>
    public enum LineOfferKind { Unit = 0, Skill = 1, Item = 2 }

    /// <summary>ショップのカード1枚 (設備1台、スキル1段、または品物1つ)。値段はカードが出たときに決まる。</summary>
    public sealed class LineOffer
    {
        public LineOfferKind Kind;
        /// <summary>設備のカード: 置く工程。</summary>
        public string Stage;
        /// <summary>設備のカード: 段位 (Lv1..3。高いほど出にくい)。</summary>
        public int Tier = 1;
        /// <summary>設備のカード: レア度 (0 ふつう / 1 レア / 2 エピック / 3 伝説。Issue #88)。</summary>
        public int Rarity;
        /// <summary>スキルのカード: スキルツリーのノードの Id (Issue #84)。</summary>
        public string Node;
        /// <summary>品物のカード: 消費アイテム (LineItems) か効果アイテム (商船団の品 cv_*) の Id (Issue #187)。</summary>
        public string Item;
        public double Price;
        /// <summary>このショップで買ったか。</summary>
        public bool Sold;

        public bool IsSkill => Kind == LineOfferKind.Skill;
        public bool IsItem => Kind == LineOfferKind.Item;
        /// <summary>設備のカード (スキルでも品物でもない)。</summary>
        public bool IsUnit => Kind == LineOfferKind.Unit;
        /// <summary>設備のカードの1台の値 (LineUnit)。</summary>
        public int Unit => LineUnit.Make(Tier, Rarity);

        public LineOffer Copy() => new LineOffer { Kind = Kind, Stage = Stage, Tier = Tier, Rarity = Rarity, Node = Node, Item = Item, Price = Price, Sold = Sold };
    }

    /// <summary>
    /// カードを買えない理由 (画面の表示)。Locked はスキルの前提が足りない・上げきった。
    /// NoRoom は設備の形を置く場所が盤に無く、手持ちも満杯 (Issue #287。変更前の名前は Full ＝ 台数の上限)。
    /// </summary>
    public enum LineOfferState { CanBuy, Poor, NoRoom, Sold, Locked }

    /// <summary>
    /// ラウンドごとのスキルショップ (Issue #84 / #89。モック Tools/design-mock-skillshop)。Lv2 から上の設備・レア設備はここでだけ手に入る
    /// (Lv1 は空き枠から割高で直接買える。LineShop.TryBuyDirect)。
    /// - 酸素 (10分) の1分ごとを1ラウンドとみなす (<see cref="Rounds"/> ラウンド)。ラウンドの終わり (酸素の残り 9:00, 8:00 … 1:00) に開く。
    ///   開いている間は酸素も止まるので、ラウンドの区切りは酸素の目盛りといつも同じ。最初のショップは着いて1分後
    /// - カードは <see cref="Cards"/> 枚。スキルのカードが <see cref="SkillCards"/> 枚まで (今買えるノードから。Issue #84)、残りは設備1台
    ///   (工程はなるべく重ならない)。スキルは常時のアップグレードをやめ、ここでだけ買う。惑星に着いて最初のショップは設備だけ
    /// - 設備の段位は高いほど出にくい (<see cref="TierWeights"/>: Lv1 78% / Lv2 18% / Lv3 4%)。
    ///   値段は直接購入の値段 (LineShop.Price) の式で、Lv1 の何台分かだけ続けて買った合計 (Lv2 = 2台分、Lv3 = 4台分) × 形の係数 (LineDefs.ShapePriceFactor。仮。Issue #287)
    /// - 盤にすでに同じ形・同じ種類の設備があるカードには「マージできる」印を出す (<see cref="CanMergeOnBoard(LineState, LineOffer)"/>)
    /// - 設備のカードは低い確率でレア設備になる (<see cref="RareWeights"/>。Issue #88)。値段は速さの倍率 (×1.5 / ×2 / ×3) だけ高い
    /// - スキルのカードの値段はスキルツリーの次の段の値段
    /// - 買える分だけ何枚でも買える。その形の置ける場所が盤に無く、手持ちも満杯なら、そのカードは買えない (NoRoom)
    /// - 「入れ替え」(<see cref="RerollCost"/> Cr。1回ごとに倍) で、買っていないカードを引き直す
    /// - 閉じると残りのカードは消える
    /// - どのショップにも (最初のショップにも。変更前は2回目から)、別枠で品物のカードが <see cref="ItemCards"/> 枚つく (Issue #187)。消費アイテム (交易UFOの品) か
    ///   効果アイテム (商船団の品。買うとすぐ効く) を半々で1つ。値段はそれぞれの店の <see cref="ItemMarkup"/> 倍
    ///   (交易UFO・商船団は全部の品を定価で並べる。ショップはいつでも1つ買えるが割高、という分け方)
    /// 引きは惑星番号・何回目のショップか・入れ替え回数・やり直し回数から決める (乱数の状態はセーブしない)。
    /// 値を変えたら Tools/line_sim.py の --shop も合わせる。
    /// </summary>
    public static class LineStore
    {
        /// <summary>1ラウンドの秒数 (酸素の目盛り1つ)。</summary>
        public const double RoundSeconds = LineOxygen.Full / Rounds;
        /// <summary>1惑星のラウンド数 (酸素 10分 ÷ 1分)。</summary>
        public const int Rounds = 10;
        /// <summary>1回のショップのカードの枚数 (設備4枚 + スキル2枚。スキルが出せなければ設備で埋める)。</summary>
        public const int Cards = 6;
        public const int SkillCards = 2;
        /// <summary>カードの枚数の上限・下限 (着陸プロトコルの品ぞろえの特権・黒字の賭けで増減する)。品物のカードは入れない。</summary>
        public const int MaxCards = 9, MinCards = 3;
        /// <summary>品物のカードの枚数 (設備・スキルとは別枠。Issue #187)。仮の値。</summary>
        public const int ItemCards = 1;
        /// <summary>並ぶカードの最大 (設備・スキル + 品物)。</summary>
        public const int MaxOffers = MaxCards + ItemCards;
        /// <summary>品物のカードが効果アイテムになる割合 (残りは消費アイテム)。仮の値。</summary>
        public const double ItemEffectChance = 0.5;
        /// <summary>品物のカードの値段: 交易UFO・商船団の値段の何倍か (いつでも買えるぶん割高)。仮の値。</summary>
        public const double ItemMarkup = 1.25;

        /// <summary>このショップで並べるカードの枚数 (6 + 着陸プロトコルの増減)。</summary>
        public static int CardCount(LineState s) => Math.Max(MinCards, Math.Min(MaxCards, Cards + LineProtocols.CardBonus(s) + LineFrontier.CardBonus(s) + LineSpecial.CardBonus(s) + LineAbilities.ShopCardBonus(s))); // 信号の解読・借りた酸素・封印 (特殊イベント)

        /// <summary>この設備のカードを買ったときの段位 (生まれつき Lv3 (プロトコル) で Lv3 から)。</summary>
        public static int TierOnBuy(LineState s, LineOffer o) => o == null ? 1 : Math.Max(o.Tier, LineProtocols.MinShopTier(s));
        /// <summary>設備の段位ごとの出やすさ (段位, 割合)。合計 1。</summary>
        public static readonly (int Tier, double Weight)[] TierWeights = { (1, 0.78), (2, 0.18), (3, 0.04) };
        /// <summary>設備のカードがレア設備になる割合 (レア度, 割合)。残りはふつう。仮の値。</summary>
        public static readonly (int Rarity, double Weight)[] RareWeights = { (1, 0.06), (2, 0.02), (3, 0.005) };
        public const double RerollBase = 20;

        public static bool IsOpen(LineState s) => s != null && s.Offers.Count > 0;

        /// <summary>いまのラウンド (1..Rounds)。酸素の減り方で決まる。</summary>
        public static int Round(LineState s)
            => s == null ? 1 : Math.Min(Rounds, Elapsed(s) + 1);

        /// <summary>
        /// もう終わったラウンドの区切りのうち、ショップを開く分 (0..Rounds-1。最後のラウンドの後は酸素切れなので開かない)。
        /// 開拓ツリー「早い初回ショップ」なら、最初のショップだけ早く開く。
        /// </summary>
        public static int ShopsDue(LineState s)
        {
            if (s == null) return 0;
            int due = Math.Min(Rounds - 1, Elapsed(s));
            if (due == 0 && s.ShopVisits == 0 && s.OxygenLeft <= FirstShopLeft(s) + 1e-6) due = 1;
            return due;
        }

        /// <summary>最初のショップが開く酸素の残り (ふつうは 9:00。早い初回ショップで早まる)。</summary>
        public static double FirstShopLeft(LineState s) => LineOxygen.Full - RoundSeconds + LineFrontier.EarlyShopSeconds(s);

        private static int Elapsed(LineState s)
            => Math.Max(0, (int)Math.Floor((LineOxygen.Full - s.OxygenLeft) / RoundSeconds + 1e-6));

        /// <summary>次のショップまでの秒数 (開いている間は 0。最後のラウンドで、もう来ないなら -1)。</summary>
        public static double SecondsLeft(LineState s)
        {
            if (s == null || IsOpen(s)) return 0;
            if (s.ShopVisits == 0 && s.OxygenLeft > FirstShopLeft(s) + 1e-6) return s.OxygenLeft - FirstShopLeft(s);
            double next = Math.Floor((s.OxygenLeft - 1e-6) / RoundSeconds) * RoundSeconds;
            return next <= 0 ? -1 : s.OxygenLeft - next;
        }

        /// <summary>ラウンドの区切りを過ぎていたら開く (酸素を減らしたあとに呼ぶ)。開いたら true。</summary>
        public static bool Advance(LineState s)
        {
            if (s == null || IsOpen(s) || s.ShipComplete || s.OxygenLeft <= 0) return false;
            if (s.ShopVisits >= ShopsDue(s)) return false;
            Open(s);
            return true;
        }

        /// <summary>ショップを開いてカードを並べる (確かめ用にいつでも開ける)。</summary>
        public static void Open(LineState s)
        {
            if (s == null) return;
            s.ShopVisits = Math.Max(s.ShopVisits + 1, ShopsDue(s)); // 区切りをいくつか飛ばしても1回だけ開く
            s.Rerolls = 0;
            s.ShopCardsNow = s.ShopCardBonus; // 信号の解読 +2・借りた酸素 −2 (特殊イベント) はこの回だけ
            s.ShopCardBonus = 0;
            s.SongNow = s.SongNext; // 惑星の歌: この回の設備カードは全部レア (入れ替えると通常)
            s.SongNext = false;
            s.Offers.Clear();
            Deal(s, CardCount(s));
            DealItem(s);
        }

        /// <summary>閉じる。残りのカードは消え、次はラウンドの区切りで開く。</summary>
        public static void Close(LineState s)
        {
            if (s == null) return;
            s.Offers.Clear();
            s.Rerolls = 0;
            s.ShopCardsNow = 0;
            s.SongNow = false;
        }

        /// <summary>
        /// 入れ替えの値段 (1回ごとに倍。品ぞろえの特権 (プロトコル)・入れ替え1回無料 (開拓ツリー) の回数までは無料。無料の分は倍にしない)。
        /// 開拓ツリー「入れ替えの値引き」で安くなる。
        /// </summary>
        public static double RerollCost(LineState s)
        {
            if (s == null) return RerollBase;
            int free = LineProtocols.FreeRerolls(s) + LineFrontier.FreeRerolls(s);
            return s.Rerolls < free ? 0 : Math.Round(RerollBase * Math.Pow(2, s.Rerolls - free) * LineFrontier.RerollMultiplier(s));
        }

        /// <summary>
        /// このカードをいま買う値段。開拓ツリー「ショップの常連」なら、このショップで最初に買う1枚は無料
        /// (入れ替えても買ったカードは残るので、買ったカードがあるかで分かる)。
        /// </summary>
        public static double PriceFor(LineState s, LineOffer o)
        {
            if (o == null) return 0;
            if (!o.Sold && s != null && LineFrontier.FreeCard(s) && !s.Offers.Exists(x => x.Sold)) return 0;
            if (o.IsItem && o.Item == LineAbilities.ExchangeId) return 0; // 酸素で払う (キャラクターの能力 18)
            return Math.Round(o.Price * LineAbilities.ShopPriceMultiplier(s)); // キャラクターの能力 19: ショップの金額が増える
        }

        public static bool CanReroll(LineState s) => IsOpen(s) && s.Credits >= RerollCost(s) - 1e-9 && s.Offers.Exists(o => !o.Sold);

        /// <summary>買っていないカードを引き直す。</summary>
        public static bool TryReroll(LineState s)
        {
            if (!CanReroll(s)) return false;
            s.Credits -= RerollCost(s);
            s.Rerolls++;
            s.SongNow = false; // 惑星の歌は入れ替えると終わる
            int keep = 0;
            var kept = new List<LineOffer>();
            foreach (var o in s.Offers) if (o.Sold) { kept.Add(o); if (!o.IsItem) keep++; }
            // 入れ替えで、スキルは今買えるものから引き直す (買ったスキルのカードは残る)
            s.Offers.Clear();
            s.Offers.AddRange(kept);
            Deal(s, CardCount(s) - keep);
            DealItem(s); // 品物のカードも、買っていなければ引き直す
            return true;
        }

        public static LineOfferState StateOf(LineState s, LineOffer o)
        {
            if (o.Sold) return LineOfferState.Sold;
            if (o.IsItem)
            {
                if (!IsShopItem(o.Item)) return LineOfferState.Locked;
                if (o.Item == LineAbilities.ExchangeId) return LineAbilities.CanExchange(s) ? LineOfferState.CanBuy : LineOfferState.Poor; // 酸素が足りない (能力 18)
                if (!IsEffectItem(o.Item) && !LineItems.HasRoom(s)) return LineOfferState.NoRoom; // アイテムスロットが満杯 (キャラクターの能力 13・14)
            }
            else if (o.IsSkill)
            {
                var n = LineTree.Find(s.Layout, o.Node);
                if (n == null || LineTree.StateOf(s, n) != LineTreeNodeState.Available) return LineOfferState.Locked;
            }
            else if (!LineBoardOps.CanStore(s, LineBoardOps.OfferShape(s, o))) return LineOfferState.NoRoom; // その形を置ける場所も手持ちの空きも無い (#280・#287。変更前: 工程の台数が上限 = Full)
            return s.Credits >= PriceFor(s, o) - 1e-9 ? LineOfferState.CanBuy : LineOfferState.Poor;
        }

        /// <summary>i 枚目のカードを買う。設備は手持ちに入り (盤に置くのは LineBoardOps)、スキルは1段上がる。レア設備は図鑑に載る。</summary>
        public static bool TryBuy(LineState s, int index)
        {
            if (!IsOpen(s) || index < 0 || index >= s.Offers.Count) return false;
            var o = s.Offers[index];
            if (StateOf(s, o) != LineOfferState.CanBuy) return false;
            if (o.IsItem && o.Item == LineAbilities.ExchangeId) { if (!LineAbilities.TryExchange(s)) return false; o.Sold = true; return true; } // 酸素 → Cr (能力 18)
            s.Credits -= PriceFor(s, o);
            if (o.IsItem) GiveItem(s, o.Item);
            else if (o.IsSkill) { s.Tree[o.Node] = LineTree.Level(s, o.Node) + 1; LineBoardOps.SyncSize(s); } // 「増設」は盤を広げる (Issue #291)
            else
            {
                int tier = TierOnBuy(s, o); // 値段の伸びはカードの段位のまま
                if (PrepHit(s, index)) tier++; // 仕込み (開拓ツリー): ときどき1つ上の Lv で届く
                LastBuyTier = tier;
                LineBoardOps.AddToHand(s, o.Stage, LineBoardOps.OfferShape(s, o), LineUnit.Make(tier, o.Rarity)); // 買うと手持ちへ (#280)
                s.Bought[o.Stage] = (s.Bought.TryGetValue(o.Stage, out var b0) ? b0 : 0) + UnitsOf(o.Tier);
                LineCodex.Register(s, o.Stage, o.Rarity);
            }
            o.Sold = true;
            return true;
        }

        /// <summary>最後に買った設備の段位 (仕込みで上がったかを画面で見る。セーブしない)。</summary>
        public static int LastBuyTier;

        /// <summary>仕込み (開拓ツリー) が当たるか (惑星・ショップの回数・入れ替え・カードの番号で決まる)。</summary>
        private static bool PrepHit(LineState s, int index)
        {
            double p = LineFrontier.PrepChance(s);
            if (p <= 0) return false;
            unchecked { return new Random(((Seed(s) * 31 + index) * 31 + 4099) * 31 + s.Merges).NextDouble() < p; }
        }

        /// <summary>段位 tier の1台が Lv1 の何台分か (Lv1 = 1、Lv2 = 2、Lv3 = 4)。買うと、その分だけ値段が上がる。</summary>
        public static int UnitsOf(int tier) => 1 << (Math.Max(1, tier) - 1);

        /// <summary>
        /// 設備のカードの値段: 直接購入の値段 (LineShop.Price) で、Lv1 を <see cref="UnitsOf"/> 台続けて買った合計
        /// × 形の係数 (<see cref="LineDefs.ShapePriceFactor"/>。大きい形ほど高い。仮。Issue #287)。
        /// レア設備は速さの倍率だけ高い (Cr 単位で丸め)。形を省くとドミノ (係数 1.0)。
        /// 値の伸び (買った台数での ×1.25) は形に関わらず工程ごとに数える (買った台数は段位の台数分 = <see cref="UnitsOf"/> で増える)。
        /// </summary>
        public static double PriceOf(LineState s, string stage, int tier, int rarity = 0, LineShape shape = LineShape.Domino)
        {
            int b0 = s.Bought.TryGetValue(stage ?? "", out var b) ? b : 0;
            double p = 0;
            for (int k = 0; k < UnitsOf(tier); k++) p += LineShop.PriceAt(s, stage, b0 + k);
            double factor = LineDefs.ShapePriceFactor(shape);
            if (rarity > 0) return Math.Round(p * LineUnit.RareMultiplier(rarity) * factor);
            return factor == 1.0 ? p : Math.Round(p * factor);
        }

        /// <summary>設備のカードの形 (盤に置く形。カードの番号・ショップの回数から決まる)。</summary>
        public static LineShape ShapeOf(LineState s, LineOffer o) => LineBoardOps.OfferShape(s, o);

        /// <summary>
        /// 設備のカードの値段を、形つきで決め直す (形はカードの並びの番号から決まるので、並びが決まってから呼ぶ)。
        /// 買ったカード (Sold) は変えない。
        /// </summary>
        private static void PriceUnitOffers(LineState s)
        {
            foreach (var o in s.Offers)
                if (o.IsUnit && !o.Sold) o.Price = PriceOf(s, o.Stage, o.Tier, o.Rarity, ShapeOf(s, o));
        }

        /// <summary>
        /// 設備のカードに「マージできる」印を出すか (Issue #287): 盤にすでに、同じ形 (回しただけの向き違いはよい)・同じ種類 (工程) の設備があるか。
        /// レベル・レア度は問わない。ただし Lv5 の台はマージの相手にならない (強化は別の操作) ので数えない。凍結中は false。
        /// 盤に置いてある台だけ (手持ちは数えない。マージは盤の上の台どうし)。設備のカード以外は false。
        /// </summary>
        public static bool CanMergeOnBoard(LineState s, LineOffer o)
        {
            if (s == null || o == null || !o.IsUnit || o.Sold) return false;
            return CanMergeOnBoard(s, o.Stage, ShapeOf(s, o));
        }

        /// <summary>同上を工程と形から (レア設備ショップの品など、カード (LineOffer) でない商品用)。</summary>
        public static bool CanMergeOnBoard(LineState s, string stage, LineShape shape)
        {
            if (s == null || LineSpecial.MergeBlocked(s)) return false;
            return LineBoardOps.TryKindOf(s, stage, out var kind) && LineBoardOps.HasMergePartner(s, kind, shape);
        }

        /// <summary>0..1 の値から段位を決める (TierWeights の順に区切る)。</summary>
        public static int TierFor(double r)
        {
            foreach (var (tier, w) in TierWeights)
            {
                if (r < w) return tier;
                r -= w;
            }
            return TierWeights[TierWeights.Length - 1].Tier;
        }

        /// <summary>
        /// この状態での、レア度ごとの出やすさ (レアの導き (プロトコル)・レア探知機・エピックの気配・伝説の噂 (開拓ツリー))。
        /// </summary>
        public static (int Rarity, double Weight)[] RareWeightsFor(LineState s)
        {
            double pm = LineProtocols.RareMultiplier(s) * LineSpecial.RareMultiplier(s) * LineAbilities.RareMultiplier(s); // オーロラ (特殊イベント #98)・キャラクターの能力 5
            var w = new (int, double)[RareWeights.Length];
            for (int i = 0; i < RareWeights.Length; i++)
            {
                var (r, x) = RareWeights[i];
                double v = x * pm * LineFrontier.RareWeightMultiplier(s, r);
                if (r == LineUnit.MaxRarity) v += LineFrontier.LegendBonus(s);
                w[i] = (r, v);
            }
            return w;
        }

        /// <summary>0..1 の値から、重みの表 weights でレア度を決める (順に区切り、残りは 0 = ふつう)。</summary>
        public static int RarityFor(double r, (int Rarity, double Weight)[] weights)
        {
            foreach (var (rarity, w) in weights)
            {
                if (r < w) return rarity;
                r -= w;
            }
            return 0;
        }

        /// <summary>0..1 の値からレア度を決める (RareWeights の順に区切り、残りは 0 = ふつう)。</summary>
        public static int RarityFor(double r, double rareMultiplier = 1.0)
        {
            foreach (var (rarity, w) in RareWeights)
            {
                if (r < w * rareMultiplier) return rarity;
                r -= w * rareMultiplier;
            }
            return 0;
        }

        /// <summary>今ショップに出せるスキル (前提を満たしていて、上げきっていない)。</summary>
        public static List<LineTreeNode> SkillPool(LineState s)
        {
            var list = new List<LineTreeNode>();
            if (s?.Layout == null) return list;
            foreach (var n in LineTree.Nodes(s))
                if (LineTree.StateOf(s, n) == LineTreeNodeState.Available) list.Add(n);
            return list;
        }

        private static void Deal(LineState s, int count)
        {
            if (count <= 0 || s.Layout == null) return;
            var rng = new Random(Seed(s));
            var pool = new List<string>();
            foreach (var def in s.Layout.Stages) pool.Add(def.Id);
            var used = new HashSet<string>();
            var usedNodes = new HashSet<string>();
            int skillsHeld = 0;
            foreach (var o in s.Offers)
            {
                if (o.IsSkill) { usedNodes.Add(o.Node); skillsHeld++; }
                else if (o.IsUnit) used.Add(o.Stage);
            }
            // 惑星に着いて最初のショップは設備だけ。案内 (手順1) の工程を必ず1枚入れる
            bool first = s.ShopVisits <= 1;
            if (first && s.Rerolls == 0)
            {
                string target = LineTutorial.TargetStage(s);
                if (target != null && !used.Contains(target)) { s.Offers.Add(MakeUnit(s, target, 1, s.SongNow ? LineSpecial.SongMinRarity(s) : 0)); used.Add(target); count--; }
            }
            // スキルのカード (今買えるノードから、重ならないように SkillCards 枚まで)
            var skills = first ? new List<LineTreeNode>() : SkillPool(s).FindAll(n => !usedNodes.Contains(n.Id));
            int wantSkills = Math.Min(Math.Min(count, SkillCards - skillsHeld), skills.Count);
            var newSkills = new List<LineOffer>();
            for (int i = 0; i < wantSkills; i++)
            {
                var n = skills[rng.Next(skills.Count)];
                skills.Remove(n);
                newSkills.Add(new LineOffer { Kind = LineOfferKind.Skill, Node = n.Id, Price = Math.Round(LineTree.NextCost(s, n) * LineFrontier.SkillPriceMultiplier(s)) }); // スキルの値引き (開拓ツリー)
            }
            count -= newSkills.Count;
            for (int i = 0; i < count; i++)
            {
                var free = pool.FindAll(id => !used.Contains(id));
                if (free.Count == 0) free = pool;
                string stage = free[rng.Next(free.Count)];
                used.Add(stage);
                int tier = TierFor(rng.NextDouble());
                int rarity = RarityFor(rng.NextDouble(), RareWeightsFor(s)); // レアの導き (プロトコル)・レア探知機など (開拓ツリー)
                if (s.SongNow) rarity = Math.Max(rarity, Math.Max(LineSpecial.SongMinRarity(s), rng.NextDouble() < 0.15 ? 3 : rng.NextDouble() < 0.35 ? 2 : 1)); // 惑星の歌 (イベント増幅ならエピック以上)
                s.Offers.Add(MakeUnit(s, stage, tier, rarity));
            }
            s.Offers.AddRange(newSkills); // 設備のカードの後ろに並べる
            PriceUnitOffers(s); // 形は並びの番号から決まるので、並びが決まってから形つきの値段にする (#287)
        }

        /// <summary>
        /// 品物のカードを1枚つける (Issue #187)。最初のショップにも出す (変更前は出さなかった)。
        /// もう品物のカードがあれば (買ったものが入れ替えで残っていれば) 足さない。引きは設備のカードと別の乱数なので、設備の並びは変わらない。
        /// </summary>
        private static void DealItem(LineState s)
        {
            DealExchange(s); // キャラクターの能力 18: 酸素 → Cr のカード (ふつうの品物のカードとは別)
            if (ItemCards <= 0 || s.Offers.Exists(o => o.IsItem && o.Item != LineAbilities.ExchangeId)) return;
            var rng = new Random(unchecked(Seed(s) * 31 + 7919));
            string id;
            if (rng.NextDouble() < ItemEffectChance)
                id = LineSpecial.ConvoyGoods[rng.Next(LineSpecial.ConvoyGoods.Count)].Id;
            else
                id = LineItems.All[rng.Next(LineItems.All.Count)].Id;
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = id, Price = ItemPrice(s, id) });
        }

        private static void DealExchange(LineState s)
        {
            if (!LineAbilities.HasExchange(s) || s.Offers.Exists(o => o.IsItem && o.Item == LineAbilities.ExchangeId)) return;
            s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = LineAbilities.ExchangeId, Price = 0 });
        }

        /// <summary>ショップで売る品か (消費アイテムか、商船団の効果アイテム)。</summary>
        public static bool IsShopItem(string id) => LineItems.Find(id) != null || LineSpecial.FindConvoyGood(id) != null || id == LineAbilities.ExchangeId;

        /// <summary>品物のカードの名前 (消費アイテム・効果アイテム・酸素の交換)。分からなければ Id。</summary>
        public static string ItemName(string id)
            => id == LineAbilities.ExchangeId ? "酸素を Cr に換える" : LineSpecial.FindConvoyGood(id)?.Name ?? LineItems.Find(id)?.Name ?? id;

        /// <summary>効果アイテム (買うとすぐ効く) か。false なら消費アイテム (アイテム枠に入る)。</summary>
        public static bool IsEffectItem(string id) => LineSpecial.FindConvoyGood(id) != null;

        /// <summary>品物のカードの値段: 交易UFO・商船団の値段 × <see cref="ItemMarkup"/> (10 Cr 単位)。</summary>
        public static double ItemPrice(LineState s, string id)
        {
            if (s == null) return double.PositiveInfinity;
            var g = LineSpecial.FindConvoyGood(id);
            double basePrice = g != null ? Math.Max(10, Math.Round(s.ShipNeed * g.PriceRate / 10) * 10) : LineItems.PriceOf(s, id);
            return double.IsInfinity(basePrice) ? basePrice : Math.Max(10, Math.Round(basePrice * ItemMarkup / 10) * 10);
        }

        /// <summary>買った品物を渡す: 効果アイテムはすぐ効き (重ねると時間がのびる)、消費アイテムはアイテム枠へ。</summary>
        private static void GiveItem(LineState s, string id)
        {
            if (IsEffectItem(id)) s.Boosts[id] = (s.Boosts.TryGetValue(id, out var left) ? left : 0) + LineSpecial.ConvoySeconds(id);
            else LineItems.Add(s, id);
        }

        private static LineOffer MakeUnit(LineState s, string stage, int tier, int rarity)
            => new LineOffer { Stage = stage, Tier = tier, Rarity = rarity, Price = PriceOf(s, stage, tier, rarity) };

        private static int Seed(LineState s)
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + s.Planet;
                h = h * 31 + s.ShopVisits;
                h = h * 31 + s.Rerolls;
                h = h * 31 + s.Retries;
                return h;
            }
        }
    }
}

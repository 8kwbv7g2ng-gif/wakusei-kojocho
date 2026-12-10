using System;
using System.Collections.Generic;
using System.Globalization;

namespace WakuseiKojocho.Core
{
    /// <summary>依頼の種類 (セーブには int で残るので値を動かさない)。</summary>
    public enum QuestKind
    {
        /// <summary>納品: 指定の資源を指定数、在庫から一括で渡す。</summary>
        Deliver = 0,
        /// <summary>生産: 受注してから指定の資源を指定数作る (受注前の生産は数えない)。</summary>
        Produce = 1
    }

    /// <summary>依頼ボードの依頼1件 (第5弾)。報酬は受注した時点で決まる。</summary>
    public sealed class Quest
    {
        public QuestKind Kind;
        public ResourceId Target;
        /// <summary>必要数。</summary>
        public double Amount;
        /// <summary>生産の依頼の進み (受注してから作った数)。納品の依頼では使わない (在庫を見る)。</summary>
        public double Progress;
        /// <summary>報酬のクレジット。</summary>
        public double RewardCredits;
        /// <summary>報酬の装飾品 (Ornament.Code)。-1 なら無し。</summary>
        public int RewardOrnament = -1;
        /// <summary>報酬のごほうびゲージ (秒)。0 なら無し。</summary>
        public double RewardGaugeSeconds;

        public Quest Clone() => (Quest)MemberwiseClone();
    }

    /// <summary>
    /// 依頼 (第5弾、Issue #44)。発注元は「司令部」。依頼ボードに同時に最大3件を出す。
    ///
    /// 生成のきまり:
    /// - 対象: いま手に入る資源 (ResourceAvailability.IsObtainable)。納品は原料・素材だけ (部品は船の部品のラインの材料なので渡しすぎるとラインが細る。製品は自動で出荷されて在庫に残らない)、
    ///   生産は素材・部品・製品 (原料は採掘機を置くだけで済むので出さない)。ボードに同じ依頼 (種類と資源が同じ) は2つ並べない
    /// - 数: 進行度 <see cref="Level"/> から決まる「依頼の値打ち」<see cref="ValueBudget"/> を、資源の売値で割って切りのよい数にする。
    ///   序盤 (進行度 0) は 120 Cr ぶん = 鉄 30 個・鉄板 15 個くらい。進行度が1上がるごとに 1.45 倍 (上限は進行度 12)
    /// - 報酬: 対象の売値の総額 x 1.5〜2.5 倍 (10 Cr 単位に丸める)。12% で装飾品 (ノーマル 80%・レア 20%)、
    ///   装飾品が付かなかった依頼の 25% でごほうびゲージ +20% (4分ぶん)
    /// - 完了したらその枠に新しい依頼を1件補充する。「見送る」でも入れ替えられるが、10分に1回まで (クールタイム)
    /// 依頼は惑星ごと: 脱出で消え、新しい惑星の進行度で作り直す。チュートリアルが終わるまでは出さない。
    /// 乱数は GameState.QuestSerial から作る (同じセーブなら同じ依頼が出る。テストできるように)。
    /// </summary>
    public static class Quests
    {
        public const string Issuer = "司令部";
        public const int BoardSize = 3;
        /// <summary>「見送る」のクールタイム (秒)。オフラインの間も減る。</summary>
        public const double RerollCooldownSeconds = 600;

        public const double BaseValue = 120;
        public const double ValueGrowth = 1.45;
        public const int MaxLevel = 12;
        public const double RewardMinFactor = 1.5;
        public const double RewardMaxFactor = 2.5;
        public const double OrnamentChance = 0.12;
        public const double OrnamentRareShare = 0.2;
        public const double GaugeChance = 0.25;
        /// <summary>ゲージのボーナス: 満タンの 20%。</summary>
        public const double GaugeBonusShare = 0.2;

        /// <summary>依頼ボードが開いているか (チュートリアルが終わってから)。</summary>
        public static bool IsOpen(GameState s)
            => s != null && (s.PlanetIndex > 0 || s.TutorialStep == TutorialStep.Done || s.TutorialStep == TutorialStep.EscapeReady);

        /// <summary>
        /// 進行度 0..MaxLevel = 惑星番号 + (解放した鉱石 - 1) + 組立機を置ける 2 + ベルト輸送 1。
        /// 惑星0 は 0 から始まって終盤で 8 前後、惑星1 は 8 から、惑星2 以降は 11 前後から。
        /// </summary>
        public static int Level(GameState s)
        {
            int l = s.PlanetIndex + Math.Max(0, s.OresUnlocked - 1)
                + (FactorySim.CanPlace(s, FacilityKind.Assembler) ? 2 : 0) + (s.BeltTransport ? 1 : 0);
            return Math.Max(0, Math.Min(MaxLevel, l));
        }

        /// <summary>依頼の値打ち (対象の売値の総額の目安。Cr)。</summary>
        public static double ValueBudget(int level) => BaseValue * Math.Pow(ValueGrowth, Math.Max(0, Math.Min(MaxLevel, level)));

        /// <summary>切りのよい数にする (10 以下は 1 刻み、50 以下は 5、200 以下は 10、それより上は 50 刻み)。</summary>
        public static double NiceAmount(double raw, double min)
        {
            double v = Math.Max(min, raw);
            double step = v <= 10 ? 1 : v <= 50 ? 5 : v <= 200 ? 10 : 50;
            return Math.Max(min, Math.Round(v / step) * step);
        }

        /// <summary>その種類の依頼に出せる資源か (資源の段で決まる)。</summary>
        public static bool KindAllows(QuestKind kind, ResourceTier tier)
            => kind == QuestKind.Deliver ? (tier == ResourceTier.Raw || tier == ResourceTier.Material) : tier != ResourceTier.Raw;

        /// <summary>その種類の依頼の候補 (カタログ順)。ボードにある同じ依頼は除く。</summary>
        public static List<ResourceId> Candidates(GameState s, QuestKind kind)
        {
            var list = new List<ResourceId>();
            foreach (var kv in ResourceCatalog.All)
            {
                if (!KindAllows(kind, kv.Value.Tier) || !ResourceAvailability.IsObtainable(s, kv.Key)) continue;
                bool dup = false;
                foreach (var q in s.Quests) if (q.Kind == kind && q.Target == kv.Key) dup = true;
                if (!dup) list.Add(kv.Key);
            }
            return list;
        }

        private static Random NextRng(GameState s)
        {
            int seed = unchecked(s.QuestSerial * 7919 + s.PlanetIndex * 104729 + 17);
            s.QuestSerial++;
            return new Random(seed);
        }

        /// <summary>
        /// 新しい依頼を1件作る (ボードには入れない)。出せる資源が1つも無ければ null。
        /// 乱数は Kind → 対象 → 報酬倍率 → 装飾品 → ゲージ の順に引く。
        /// </summary>
        public static Quest Generate(GameState s, Random rng)
        {
            var kind = rng.NextDouble() < 0.5 ? QuestKind.Deliver : QuestKind.Produce;
            var cands = Candidates(s, kind);
            if (cands.Count == 0)
            {
                kind = kind == QuestKind.Deliver ? QuestKind.Produce : QuestKind.Deliver;
                cands = Candidates(s, kind);
            }
            if (cands.Count == 0) return null;
            var target = cands[Math.Min(cands.Count - 1, (int)(rng.NextDouble() * cands.Count))];
            var def = ResourceCatalog.All[target];
            double min = def.Tier == ResourceTier.Product ? 1 : 5;
            double amount = NiceAmount(ValueBudget(Level(s)) / def.SellPrice, min);
            double factor = RewardMinFactor + (RewardMaxFactor - RewardMinFactor) * rng.NextDouble();
            var q = new Quest
            {
                Kind = kind,
                Target = target,
                Amount = amount,
                RewardCredits = Math.Max(10, Math.Round(def.SellPrice * amount * factor / 10) * 10)
            };
            double uOrn = rng.NextDouble(), uRare = rng.NextDouble(), uSpec = rng.NextDouble(), uTarget = rng.NextDouble();
            double uGauge = rng.NextDouble();
            if (uOrn < OrnamentChance)
            {
                var rarity = uRare < OrnamentRareShare ? OrnamentRarity.Rare : OrnamentRarity.Normal;
                q.RewardOrnament = PickOrnament(rarity, uSpec, uTarget).Code;
            }
            else if (uGauge < GaugeChance)
            {
                q.RewardGaugeSeconds = PlayBoost.GaugeFullSeconds * GaugeBonusShare;
            }
            return q;
        }

        /// <summary>レア度を決めた装飾品の中身 (専用/汎用は半々、専用品の対象は4種均等。OrnamentDrops.Pick と同じ分け方)。</summary>
        internal static Ornament PickOrnament(OrnamentRarity rarity, double uSpecialist, double uTarget)
        {
            if (uSpecialist >= OrnamentDrops.SpecialistShare) return new Ornament(rarity);
            int t = Math.Min(Ornament.Targets.Length - 1, Math.Max(0, (int)(uTarget * Ornament.Targets.Length)));
            return new Ornament(rarity, Ornament.Targets[t]);
        }

        /// <summary>ボードが開いていれば、空いている枠を新しい依頼で埋める。足した数を返す。</summary>
        public static int EnsureBoard(GameState s)
        {
            if (!IsOpen(s)) return 0;
            int added = 0;
            while (s.Quests.Count < BoardSize)
            {
                var q = Generate(s, NextRng(s));
                if (q == null) break;
                s.Quests.Add(q);
                added++;
            }
            return added;
        }

        /// <summary>生産を数える (FactorySim.Tick から)。受注済みの生産の依頼だけが進む。</summary>
        public static void OnProduced(GameState s, ResourceId id, double amount)
        {
            if (amount <= 0) return;
            foreach (var q in s.Quests)
                if (q.Kind == QuestKind.Produce && q.Target == id && q.Progress < q.Amount)
                    q.Progress = Math.Min(q.Amount, q.Progress + amount);
        }

        /// <summary>時間を進める (「見送る」のクールタイム。FactorySim.Tick から。オフラインでも減る)。</summary>
        public static void Advance(GameState s, double dt)
        {
            if (dt > 0 && s.QuestRerollCooldown > 0) s.QuestRerollCooldown = Math.Max(0, s.QuestRerollCooldown - dt);
        }

        /// <summary>いまの数 (生産は受注後に作った数、納品は在庫)。</summary>
        public static double Current(GameState s, Quest q)
            => q.Kind == QuestKind.Produce ? q.Progress : s.Get(q.Target);

        /// <summary>進み具合 0..1。</summary>
        public static double Ratio(GameState s, Quest q)
            => q.Amount <= 0 ? 1 : Math.Max(0, Math.Min(1, Current(s, q) / q.Amount));

        /// <summary>納品に足りない数 (切り上げ。足りていれば 0)。</summary>
        public static double Shortfall(GameState s, Quest q)
            => q.Kind != QuestKind.Deliver ? 0 : Math.Max(0, Math.Ceiling(q.Amount - s.Get(q.Target) - 1e-9));

        public static bool CanDeliver(GameState s, int index)
            => index >= 0 && index < s.Quests.Count && s.Quests[index].Kind == QuestKind.Deliver
               && s.Get(s.Quests[index].Target) >= s.Quests[index].Amount - 1e-9;

        /// <summary>報酬を渡す (クレジット・装飾品・ゲージ)。完了数も数える。</summary>
        public static void GrantReward(GameState s, Quest q)
        {
            s.Credits += q.RewardCredits;
            if (q.RewardOrnament >= 0 && Ornament.TryFromCode(q.RewardOrnament, out var o))
            {
                Ornaments.AddToInventory(s, o);
                s.HasFoundOrnament = true;
            }
            if (q.RewardGaugeSeconds > 0)
                s.RewardGaugeSeconds = Math.Min(PlayBoost.GaugeFullSeconds, s.RewardGaugeSeconds + q.RewardGaugeSeconds);
            s.QuestsCompleted++;
        }

        /// <summary>完了した枠に新しい依頼を入れる (出せる物が無ければ枠を空ける)。</summary>
        private static void Replace(GameState s, int index)
        {
            s.Quests.RemoveAt(index);
            var q = Generate(s, NextRng(s));
            if (q != null) s.Quests.Insert(index, q);
        }

        /// <summary>納品する (在庫から一括で渡して報酬を受け取り、新しい依頼を補充する)。納品した依頼を返す (できなければ null)。</summary>
        public static Quest TryDeliver(GameState s, int index)
        {
            if (!CanDeliver(s, index)) return null;
            var q = s.Quests[index];
            s.Add(q.Target, -q.Amount);
            GrantReward(s, q);
            Replace(s, index);
            return q;
        }

        /// <summary>生産の依頼のうち、必要数に届いたものを完了にして報酬を渡し、補充する。完了した依頼を返す。</summary>
        public static List<Quest> CompleteReady(GameState s)
        {
            var done = new List<Quest>();
            for (int i = 0; i < s.Quests.Count; i++)
            {
                var q = s.Quests[i];
                if (q.Kind != QuestKind.Produce || q.Progress < q.Amount - 1e-9) continue;
                GrantReward(s, q);
                Replace(s, i);
                done.Add(q);
            }
            return done;
        }

        /// <summary>「見送る」ができるか (クールタイムが明けているか)。</summary>
        public static bool CanReroll(GameState s) => s.QuestRerollCooldown <= 0;

        /// <summary>依頼を見送って入れ替える (クールタイムが始まる)。できたら true。</summary>
        public static bool TryReroll(GameState s, int index)
        {
            if (!CanReroll(s) || index < 0 || index >= s.Quests.Count) return false;
            var old = s.Quests[index];
            s.Quests.RemoveAt(index);
            var q = Generate(s, NextRng(s));
            if (q == null) { s.Quests.Insert(index, old); return false; }
            s.Quests.Insert(index, q);
            s.QuestRerollCooldown = RerollCooldownSeconds;
            return true;
        }

        /// <summary>脱出: 依頼を捨てて、新しい惑星の進行度で作り直す (クールタイムも戻す)。</summary>
        public static void ResetForNewPlanet(GameState s)
        {
            s.Quests.Clear();
            s.QuestRerollCooldown = 0;
            EnsureBoard(s);
        }

        /// <summary>いちばん進んでいる依頼 (右カラムのミニ表示用。無ければ null)。同じなら上の枠。</summary>
        public static Quest MostAdvanced(GameState s)
        {
            Quest best = null;
            double bestRatio = -1;
            foreach (var q in s.Quests)
            {
                double r = Ratio(s, q);
                if (r > bestRatio + 1e-9) { best = q; bestRatio = r; }
            }
            return best;
        }

        // ---- 表示の文言 ----

        internal static string Count(double v) => Math.Floor(Math.Max(0, v) + 1e-9).ToString("#,0", CultureInfo.InvariantCulture);

        /// <summary>依頼の題名 (例: 「鉄を 30 個納品」「鉄板を 15 個生産」)。</summary>
        public static string Title(Quest q)
            => $"{ResourceCatalog.All[q.Target].Name}を {Count(q.Amount)} 個{(q.Kind == QuestKind.Deliver ? "納品" : "生産")}";

        /// <summary>進み具合 (例: 「12 / 30」)。</summary>
        public static string ProgressText(GameState s, Quest q) => $"{Count(Math.Min(Current(s, q), q.Amount))} / {Count(q.Amount)}";

        /// <summary>報酬 (例: 「+1,200 Cr ・ ゲージ +20%」)。</summary>
        public static string RewardText(Quest q)
        {
            var parts = new List<string> { $"+{Count(q.RewardCredits)} Cr" };
            if (q.RewardOrnament >= 0 && Ornament.TryFromCode(q.RewardOrnament, out var o)) parts.Add($"{o.RarityName}の装飾品");
            if (q.RewardGaugeSeconds > 0) parts.Add($"ゲージ +{q.RewardGaugeSeconds / PlayBoost.GaugeFullSeconds * 100:0}%");
            return string.Join(" ・ ", parts);
        }

        /// <summary>完了のバナー (例: 「依頼達成！「鉄を 30 個納品」 +1,200 Cr」)。</summary>
        public static string BannerText(IReadOnlyList<Quest> done)
        {
            if (done == null || done.Count == 0) return "";
            var sb = new System.Text.StringBuilder("依頼達成！");
            for (int i = 0; i < done.Count && i < 2; i++) sb.Append('「').Append(Title(done[i])).Append('」');
            if (done.Count > 2) sb.Append($" ほか{done.Count - 2}件");
            double cr = 0;
            foreach (var q in done) cr += q.RewardCredits;
            sb.Append($"  +{Count(cr)} Cr");
            return sb.ToString();
        }

        /// <summary>クールタイムの残り (例: 「9:59」)。</summary>
        public static string CooldownText(GameState s)
        {
            int sec = (int)Math.Ceiling(Math.Max(0, s.QuestRerollCooldown));
            return $"{sec / 60}:{sec % 60:00}";
        }
    }

    /// <summary>到達チャレンジ1件の定義 (一回きり。達成したら依頼ボードで報酬を受け取る)。</summary>
    public sealed class Challenge
    {
        /// <summary>セーブに残る Id。変えると達成・受取が外れるので変えない。</summary>
        public readonly string Id;
        public readonly string Name;
        /// <summary>進み具合の見出しと単位 (例: 「出荷した製品」「個」)。</summary>
        public readonly string Measure;
        public readonly string Unit;
        public readonly double Target;
        internal readonly Func<GameState, double> Value;
        public readonly double RewardCredits;
        /// <summary>報酬の装飾品のレア度 (null なら無し。中身は受け取るときに決まる)。</summary>
        public readonly OrnamentRarity? RewardOrnament;
        /// <summary>報酬: ごほうびゲージを満タンにする。</summary>
        public readonly bool RewardFillGauge;
        /// <summary>報酬の開拓データ (節目だけ少量)。</summary>
        public readonly double RewardFrontier;

        internal Challenge(string id, string name, string measure, string unit, double target, Func<GameState, double> value,
            double credits, OrnamentRarity? ornament = null, bool fillGauge = false, double frontier = 0)
        {
            Id = id; Name = name; Measure = measure; Unit = unit; Target = target; Value = value;
            RewardCredits = credits; RewardOrnament = ornament; RewardFillGauge = fillGauge; RewardFrontier = frontier;
        }
    }

    /// <summary>
    /// 到達チャレンジ (第5弾、Issue #44)。報酬つきの一回きりのミッション。
    /// 中間目標 (Milestones) は惑星ごとの脱出までの道しるべ (自動で星のかけら)、実績 (Achievements) は自動で解除される記録で、
    /// チャレンジは「達成したら自分で受け取る」報酬つきの目標。
    /// 達成・受取はデータ (スロット) ごとに持ち、脱出しても消えない (惑星をまたいで保持)。
    /// 完成度のチャレンジはどの惑星で届いても達成 (届いた時点で達成済みに固定する)。
    /// </summary>
    public static class Challenges
    {
        public const string Ship25 = "ch_ship_25";
        public const string Ship50 = "ch_ship_50";
        public const string Ship75 = "ch_ship_75";
        public const string Products100 = "ch_products_100";
        public const string Products1K = "ch_products_1k";
        public const string Products10K = "ch_products_10k";
        public const string Collect10 = "ch_collect_10";
        public const string Collect100 = "ch_collect_100";
        public const string BeltFirst = "ch_belt_first";
        public const string Taps1K = "ch_taps_1k";
        public const string Taps10K = "ch_taps_10k";
        public const string Ornaments3 = "ch_ornaments_3";
        public const string Ornaments10 = "ch_ornaments_10";
        public const string Quests10 = "ch_quests_10";
        public const string Quests50 = "ch_quests_50";

        private static double ShipPercent(GameState s) => FactorySim.DevelopmentRate(s) * 100.0;

        /// <summary>全15件 (表示もこの順)。</summary>
        public static readonly IReadOnlyList<Challenge> All = new[]
        {
            new Challenge(Collect10, "収取場所から10回受け取る", "受け取り", "回", 10, s => s.CollectCount, 500),
            new Challenge(Taps1K, "累計タップ 1,000回", "累計タップ", "回", 1000, s => s.TotalTaps, 1000),
            new Challenge(Products100, "製品を累計100個出荷", "出荷した製品", "個", 100, s => s.ShippedProductsAllTime, 1500),
            new Challenge(Quests10, "依頼を10件達成", "達成した依頼", "件", 10, s => s.QuestsCompleted, 3000, OrnamentRarity.Rare),
            new Challenge(Ornaments3, "装飾品を3個集める", "集めた装飾品", "個", 3, s => Ornaments.TotalOwned(s), 2000, fillGauge: true),
            new Challenge(BeltFirst, "ベルト輸送で初出荷", "ベルトで運んだ", "回", 1, s => s.BeltDelivered ? 1 : 0, 3000, fillGauge: true),
            new Challenge(Collect100, "収取場所から100回受け取る", "受け取り", "回", 100, s => s.CollectCount, 3000, OrnamentRarity.Rare),
            new Challenge(Products1K, "製品を累計1,000個出荷", "出荷した製品", "個", 1000, s => s.ShippedProductsAllTime, 5000, fillGauge: true),
            new Challenge(Taps10K, "累計タップ 10,000回", "累計タップ", "回", 10000, s => s.TotalTaps, 5000, OrnamentRarity.Rare),
            new Challenge(Ship25, "船の完成度25%", "船の完成度", "%", 25, ShipPercent, 3000, fillGauge: true),
            new Challenge(Ship50, "船の完成度50%", "船の完成度", "%", 50, ShipPercent, 8000, OrnamentRarity.Rare),
            new Challenge(Ship75, "船の完成度75%", "船の完成度", "%", 75, ShipPercent, 20000, frontier: 5),
            new Challenge(Ornaments10, "装飾品を10個集める", "集めた装飾品", "個", 10, s => Ornaments.TotalOwned(s), 0, OrnamentRarity.Epic),
            new Challenge(Quests50, "依頼を50件達成", "達成した依頼", "件", 50, s => s.QuestsCompleted, 15000, OrnamentRarity.Epic),
            new Challenge(Products10K, "製品を累計10,000個出荷", "出荷した製品", "個", 10000, s => s.ShippedProductsAllTime, 30000, OrnamentRarity.Epic, frontier: 5),
        };

        public static Challenge Find(string id)
        {
            foreach (var c in All) if (c.Id == id) return c;
            return null;
        }

        public static bool IsReached(GameState s, Challenge c) => s.ChallengesReached.Contains(c.Id);
        public static bool IsClaimed(GameState s, Challenge c) => s.ChallengesClaimed.Contains(c.Id);
        public static bool CanClaim(GameState s, Challenge c) => c != null && IsReached(s, c) && !IsClaimed(s, c);

        public static double Current(GameState s, Challenge c) => c.Value(s);

        /// <summary>新しく条件を満たしたチャレンジを達成済みに固定して返す (報酬はまだ渡さない)。</summary>
        public static List<Challenge> Check(GameState s)
        {
            var list = new List<Challenge>();
            foreach (var c in All)
            {
                if (IsReached(s, c) || c.Value(s) < c.Target - 1e-9) continue;
                s.ChallengesReached.Add(c.Id);
                list.Add(c);
            }
            return list;
        }

        /// <summary>受け取れる数 (ボタンの印に使う)。</summary>
        public static int ClaimableCount(GameState s)
        {
            int n = 0;
            foreach (var c in All) if (CanClaim(s, c)) n++;
            return n;
        }

        /// <summary>報酬を受け取る。受け取れたら、もらった装飾品 (無ければ null) とともに true。</summary>
        public static bool TryClaim(GameState s, string id, out Ornament? ornament)
        {
            ornament = null;
            var c = Find(id);
            if (!CanClaim(s, c)) return false;
            s.ChallengesClaimed.Add(c.Id);
            s.Credits += c.RewardCredits;
            s.FrontierData += c.RewardFrontier;
            if (c.RewardFillGauge) s.RewardGaugeSeconds = Math.Max(s.RewardGaugeSeconds, PlayBoost.GaugeFullSeconds);
            if (c.RewardOrnament.HasValue)
            {
                var rng = new Random(unchecked(s.QuestSerial * 7919 + 31));
                s.QuestSerial++;
                var o = Quests.PickOrnament(c.RewardOrnament.Value, rng.NextDouble(), rng.NextDouble());
                Ornaments.AddToInventory(s, o);
                s.HasFoundOrnament = true;
                ornament = o;
            }
            return true;
        }

        /// <summary>報酬の文言 (例: 「+3,000 Cr ・ レアの装飾品」)。</summary>
        public static string RewardText(Challenge c)
        {
            var parts = new List<string>();
            if (c.RewardCredits > 0) parts.Add($"+{Quests.Count(c.RewardCredits)} Cr");
            if (c.RewardOrnament.HasValue) parts.Add($"{new Ornament(c.RewardOrnament.Value).RarityName}の装飾品");
            if (c.RewardFillGauge) parts.Add("ゲージ満タン");
            if (c.RewardFrontier > 0) parts.Add($"開拓データ +{Quests.Count(c.RewardFrontier)}");
            return string.Join(" ・ ", parts);
        }

        /// <summary>進み具合 (例: 「出荷した製品 320 / 1,000 個」)。</summary>
        public static string ProgressText(GameState s, Challenge c)
        {
            double cur = IsReached(s, c) ? c.Target : Math.Max(0, Math.Min(c.Target, Current(s, c)));
            return $"{c.Measure} {Quests.Count(cur)} / {Quests.Count(c.Target)} {c.Unit}";
        }

        /// <summary>達成のバナー (例: 「チャレンジ達成：「…」 依頼ボードで受け取れる」)。</summary>
        public static string BannerText(IReadOnlyList<Challenge> reached)
        {
            if (reached == null || reached.Count == 0) return "";
            var sb = new System.Text.StringBuilder("チャレンジ達成：");
            for (int i = 0; i < reached.Count && i < 2; i++) sb.Append('「').Append(reached[i].Name).Append('」');
            if (reached.Count > 2) sb.Append($" ほか{reached.Count - 2}件");
            sb.Append(" 依頼ボードで受け取れる");
            return sb.ToString();
        }

        /// <summary>
        /// 版11以前のセーブの移行: いまの累計値で判定できるものを達成済み (未受取) にする。
        /// 脱出したことがあるデータ (惑星1以降) は船を完成させているので、完成度のチャレンジも達成済みにする。
        /// ベルトで運んだことは記録が無いので、ベルトで搬出口につながった設備があれば運んだとみなす。
        /// 収取場所の受け取り回数と依頼の達成数は 0 から数える。
        /// </summary>
        public static void MigrateFromLegacy(GameState s)
        {
            if (s.BeltTransport && Belts.ConnectedFacilities(s).Count > 0) s.BeltDelivered = true;
            if (s.PlanetIndex >= 1 || s.EscapeCount >= 1)
            {
                s.ChallengesReached.Add(Ship25);
                s.ChallengesReached.Add(Ship50);
                s.ChallengesReached.Add(Ship75);
            }
            Check(s);
        }
    }
}

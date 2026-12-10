using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>装飾品のレア度。</summary>
    public enum OrnamentRarity { Normal = 0, Rare = 1, Epic = 2 }

    /// <summary>
    /// 装飾品の種類 = レア度 x 対象 (汎用 / 採掘機用 / 精錬炉用 / 加工機用 / 組立機用)。全15種。
    /// グリッドの1マスに1個まで装着でき、そのマスの設備の生産レートに (1 + 効果量) を掛ける
    /// (フェーズ2で隣接ボーナスは廃止)。セーブには Code (0..14) で持つ。
    /// </summary>
    public readonly struct Ornament : IEquatable<Ornament>
    {
        /// <summary>専用品の対象になる設備 (この順で Code に入る)。</summary>
        public static readonly FacilityKind[] Targets =
            { FacilityKind.Miner, FacilityKind.Smelter, FacilityKind.Processor, FacilityKind.Assembler };

        public const int KindsPerRarity = 5; // 汎用 + 専用4種
        public const int CodeCount = 15;

        public readonly OrnamentRarity Rarity;
        /// <summary>専用品の対象設備。null なら汎用品。</summary>
        public readonly FacilityKind? Target;

        public Ornament(OrnamentRarity rarity, FacilityKind? target = null)
        {
            if (target.HasValue && Array.IndexOf(Targets, target.Value) < 0)
                throw new ArgumentException("装飾品の対象は採掘機・精錬炉・加工機・組立機だけ", nameof(target));
            Rarity = rarity;
            Target = target;
        }

        public bool IsSpecialist => Target.HasValue;

        public int Code => (int)Rarity * KindsPerRarity + (Target.HasValue ? Array.IndexOf(Targets, Target.Value) + 1 : 0);

        public static bool TryFromCode(int code, out Ornament ornament)
        {
            ornament = default;
            if (code < 0 || code >= CodeCount) return false;
            int t = code % KindsPerRarity;
            ornament = new Ornament((OrnamentRarity)(code / KindsPerRarity), t == 0 ? (FacilityKind?)null : Targets[t - 1]);
            return true;
        }

        public static Ornament FromCode(int code)
            => TryFromCode(code, out var o) ? o : throw new ArgumentOutOfRangeException(nameof(code));

        /// <summary>全15種 (Code の順)。</summary>
        public static IEnumerable<Ornament> All
        {
            get { for (int c = 0; c < CodeCount; c++) yield return FromCode(c); }
        }

        /// <summary>レア度だけで決まる効果量 (汎用品の効果量)。</summary>
        public double BaseBonus => Rarity switch
        {
            OrnamentRarity.Normal => Ornaments.NormalBonus,
            OrnamentRarity.Rare => Ornaments.RareBonus,
            _ => Ornaments.EpicBonus
        };

        /// <summary>その設備に付けられるか: 生産設備 (採掘機〜組立機) で、専用品なら対象の設備だけ。</summary>
        public bool CanAttachTo(FacilityKind kind)
            => Array.IndexOf(Targets, kind) >= 0 && (!Target.HasValue || Target.Value == kind);

        /// <summary>その設備に付けたときの効果量 (付けられなければ 0)。専用品は対象に付けると +20% 上乗せ。</summary>
        public double BonusFor(FacilityKind kind)
            => !CanAttachTo(kind) ? 0 : BaseBonus + (Target.HasValue ? Ornaments.SpecialistExtra : 0);

        /// <summary>装着先の設備を問わない「この品の効果量」(汎用品はそのまま、専用品は対象に付けたとき)。</summary>
        public double DisplayBonus => BaseBonus + (Target.HasValue ? Ornaments.SpecialistExtra : 0);

        public string RarityName => Rarity switch
        {
            OrnamentRarity.Normal => "ノーマル",
            OrnamentRarity.Rare => "レア",
            _ => "エピック"
        };

        public string TargetName => Target switch
        {
            FacilityKind.Miner => "採掘機用",
            FacilityKind.Smelter => "精錬炉用",
            FacilityKind.Processor => "加工機用",
            FacilityKind.Assembler => "組立機用",
            _ => "汎用"
        };

        /// <summary>表示名 (例: 「レアの飾り・採掘機用 +70%」)。</summary>
        public string Name => $"{RarityName}の飾り・{TargetName} +{DisplayBonus * 100:0}%";

        public bool Equals(Ornament other) => Rarity == other.Rarity && Target == other.Target;
        public override bool Equals(object obj) => obj is Ornament o && Equals(o);
        public override int GetHashCode() => Code;
        public static bool operator ==(Ornament a, Ornament b) => a.Equals(b);
        public static bool operator !=(Ornament a, Ornament b) => !a.Equals(b);
        public override string ToString() => Name;
    }

    /// <summary>
    /// 装飾品の所持と装着。所持品は GameState.OrnamentInventory (Code -> 個数)、
    /// 装着は GameState.CellOrnaments (セル -> Code)。付け替え・取り外しは自由で、外した品は手持ちに戻る。
    /// </summary>
    public static class Ornaments
    {
        public const double NormalBonus = 0.30;
        public const double RareBonus = 0.50;
        public const double EpicBonus = 0.80;
        /// <summary>専用品を対象の設備に付けたときの上乗せ。</summary>
        public const double SpecialistExtra = 0.20;

        public static int Count(GameState s, Ornament o) => s.OrnamentInventory.TryGetValue(o.Code, out var n) ? n : 0;

        public static int TotalOwned(GameState s)
        {
            int n = s.CellOrnaments.Count;
            foreach (var kv in s.OrnamentInventory) n += kv.Value;
            return n;
        }

        /// <summary>そのレア度の品を持っているか (手持ち・装着のどちらでも)。s が null なら false。</summary>
        public static bool HasRarity(GameState s, OrnamentRarity rarity)
        {
            if (s == null) return false;
            foreach (var kv in s.OrnamentInventory)
                if (kv.Value > 0 && Ornament.TryFromCode(kv.Key, out var o) && o.Rarity == rarity) return true;
            foreach (var code in s.CellOrnaments.Values)
                if (Ornament.TryFromCode(code, out var o) && o.Rarity == rarity) return true;
            return false;
        }

        public static void AddToInventory(GameState s, Ornament o, int count = 1)
        {
            if (count <= 0) return;
            s.OrnamentInventory[o.Code] = Count(s, o) + count;
        }

        private static bool TakeFromInventory(GameState s, Ornament o)
        {
            int n = Count(s, o);
            if (n <= 0) return false;
            if (n == 1) s.OrnamentInventory.Remove(o.Code);
            else s.OrnamentInventory[o.Code] = n - 1;
            return true;
        }

        public static Ornament? AttachedAt(GameState s, int cell)
            => s.CellOrnaments.TryGetValue(cell, out var code) && Ornament.TryFromCode(code, out var o) ? o : (Ornament?)null;

        /// <summary>そのマスに付けられるか: 生産設備があり、品が対象に合う (専用品は対象外の設備に付けられない)。</summary>
        public static bool CanAttach(GameState s, int cell, Ornament o)
            => s.Facilities.TryGetValue(cell, out var f) && f.Recipe.HasValue && o.CanAttachTo(f.Kind);

        /// <summary>
        /// 手持ちの品をマスに付ける。すでに別の品が付いていれば、それは手持ちに戻す (付け替え)。
        /// 手持ちに無い・付けられないマスなら何もせず false。
        /// </summary>
        public static bool TryAttach(GameState s, int cell, Ornament o)
        {
            if (!CanAttach(s, cell, o) || Count(s, o) <= 0) return false;
            Detach(s, cell);
            TakeFromInventory(s, o);
            s.CellOrnaments[cell] = o.Code;
            return true;
        }

        /// <summary>マスの品を外して手持ちに戻す。付いていなければ false。</summary>
        public static bool Detach(GameState s, int cell)
        {
            if (!s.CellOrnaments.TryGetValue(cell, out var code)) return false;
            s.CellOrnaments.Remove(cell);
            if (Ornament.TryFromCode(code, out var o)) AddToInventory(s, o);
            return true;
        }

        /// <summary>
        /// 設備を撤去したマスの後始末: 装飾品は手持ちに戻し、そのマスのブーストは終える
        /// (同じマスに別の設備を置き直しても、前の設備の飾り・ブーストは引き継がない)。
        /// </summary>
        public static void ReleaseCell(GameState s, int cell)
        {
            Detach(s, cell);
            if (s.BoostCell == cell) PlayBoost.Clear(s);
        }

        /// <summary>全部のマスから外して手持ちに戻す (脱出でグリッドが消えるとき)。</summary>
        public static void ReturnAll(GameState s)
        {
            foreach (var cell in new List<int>(s.CellOrnaments.Keys)) Detach(s, cell);
        }

        /// <summary>
        /// そのマスの装飾品の効果量 (0 = 効果なし)。設備が無い・品が設備に合わない (レシピ切替後など) ときは 0。
        /// </summary>
        public static double Bonus(GameState s, int cell)
        {
            var o = AttachedAt(s, cell);
            if (!o.HasValue || !s.Facilities.TryGetValue(cell, out var f) || !f.Recipe.HasValue) return 0;
            return o.Value.BonusFor(f.Kind);
        }

        /// <summary>生産レートに掛ける倍率 (1 + 効果量)。</summary>
        public static double Multiplier(GameState s, int cell) => 1.0 + Bonus(s, cell);
    }

    /// <summary>
    /// 装飾品のドロップ (レアドロップ)。乱数は呼び出し側から渡す (テストでシードや固定値を入れられる)。
    /// 判定は 0..1 の一様乱数 u を受け取る純粋な関数と、Random を受け取る薄い包みに分けてある。
    /// </summary>
    public static class OrnamentDrops
    {
        /// <summary>
        /// 手動タップ (鉱脈・設備・手伝い) 1回あたりのドロップ率。
        /// 2026-12-08 に 0.1% から下げた (0.1% だと惑星0の脱出までに約19個入り、惑星1の途中で全設備に行き渡るため)。
        /// </summary>
        public const double TapChance = 0.0002;
        /// <summary>
        /// 自動出荷 (船の部品・製品) 1個あたりのドロップ率。放置中心でも装飾品に触れられるようにする経路。
        /// 惑星0全体の出荷は約4.6万個 (balance_sim) なので、期待値は約1.4個。
        /// </summary>
        public const double ShipChance = 0.00003;
        /// <summary>まだ1個も見つけていなければ、手動タップがこの回数に届いたタップで確定ドロップする。</summary>
        public const long GuaranteedTapCount = 300;
        /// <summary>確定ドロップの中身: ノーマルの汎用品 (どの生産設備にも付けられる)。</summary>
        public static readonly Ornament FirstOrnament = new Ornament(OrnamentRarity.Normal);
        /// <summary>長い不在から戻ったときのドロップ率。</summary>
        public const double OfflineChance = 0.30;
        /// <summary>この秒数以上の不在で、復帰時の抽選が起きる (8時間)。</summary>
        public const double OfflineMinSeconds = 8 * 3600;
        /// <summary>レア度の重み: ノーマル 70% / レア 25% / エピック 5%。</summary>
        public const double NormalWeight = 0.70, RareWeight = 0.25, EpicWeight = 0.05;
        /// <summary>専用品の割合 (残りは汎用品)。</summary>
        public const double SpecialistShare = 0.5;

        public static bool TapHits(double u) => u < TapChance;

        /// <summary>この手動タップ (数え終わった後の累計 tapCount) で確定ドロップするか。</summary>
        public static bool GuaranteedDue(GameState s) => !s.HasFoundOrnament && s.OrnamentTaps >= GuaranteedTapCount;

        /// <summary>n 個出荷したときに1個以上当たる確率 (1個ずつ独立に ShipChance で抽選したのと同じ)。</summary>
        public static double ShipHitChance(double shipped) => shipped <= 0 ? 0 : 1 - Math.Pow(1 - ShipChance, shipped);

        /// <summary>ドロップした品を手持ちに加え、「見つけたことがある」を記録する。</summary>
        private static Ornament Give(GameState s, Ornament o)
        {
            Ornaments.AddToInventory(s, o);
            s.HasFoundOrnament = true;
            return o;
        }

        public static bool OfflineHits(double awaySeconds, double u) => awaySeconds >= OfflineMinSeconds && u < OfflineChance;

        public static OrnamentRarity PickRarity(double u)
            => u < NormalWeight ? OrnamentRarity.Normal
             : u < NormalWeight + RareWeight ? OrnamentRarity.Rare
             : OrnamentRarity.Epic;

        /// <summary>当たったときの中身: uRarity でレア度、uSpecialist で専用/汎用、uTarget で専用品の対象 (4種均等)。</summary>
        public static Ornament Pick(double uRarity, double uSpecialist, double uTarget)
        {
            var rarity = PickRarity(uRarity);
            if (uSpecialist >= SpecialistShare) return new Ornament(rarity);
            int t = Math.Min(Ornament.Targets.Length - 1, Math.Max(0, (int)(uTarget * Ornament.Targets.Length)));
            return new Ornament(rarity, Ornament.Targets[t]);
        }

        /// <summary>
        /// 手動タップ1回ぶんの抽選。タップを数え、まだ1個も見つけていなくて累計が 300 回に届いていれば
        /// 確定でノーマルの汎用品を渡す。それ以外は通常の抽選 (乱数は1つ、当たりなら +3つ)。
        /// 当たれば手持ちに加えて返す (外れは null)。
        /// </summary>
        public static Ornament? RollTap(GameState s, Random rng)
        {
            s.OrnamentTaps++;
            if (GuaranteedDue(s)) return Give(s, FirstOrnament);
            if (!TapHits(rng.NextDouble())) return null;
            return Give(s, Pick(rng.NextDouble(), rng.NextDouble(), rng.NextDouble()));
        }

        /// <summary>
        /// 自動出荷ぶんの抽選 (Tick から呼ぶ)。shipped 個を1個ずつ ShipChance で引いたのと同じ確率で、
        /// 1回の呼び出しにつき最大1個。当たれば手持ちに加えて返す。
        /// </summary>
        public static Ornament? RollShipment(GameState s, double shipped, Random rng)
        {
            if (shipped <= 0) return null;
            if (rng.NextDouble() >= ShipHitChance(shipped)) return null;
            return Give(s, Pick(rng.NextDouble(), rng.NextDouble(), rng.NextDouble()));
        }

        /// <summary>復帰時の抽選 (8時間以上の不在のときだけ)。当たれば手持ちに加えて返す。</summary>
        public static Ornament? RollOffline(GameState s, double awaySeconds, Random rng)
        {
            if (awaySeconds < OfflineMinSeconds) return null;
            if (!OfflineHits(awaySeconds, rng.NextDouble())) return null;
            return Give(s, Pick(rng.NextDouble(), rng.NextDouble(), rng.NextDouble()));
        }
    }

    /// <summary>
    /// プレイ時間ブースト: アプリが前面にある時間で「ごほうびゲージ」が溜まり (20分で満タン、1回分まで)、
    /// 満タンで発動すると、稼働中の設備があるマスからランダムに1マスが5分間 x2 になる。
    /// </summary>
    public static class PlayBoost
    {
        public const double GaugeFullSeconds = 20 * 60;
        public const double DurationSeconds = 5 * 60;
        public const double BoostMultiplier = 2.0;

        /// <summary>
        /// 前面にいた時間を足す (満タンで止まる = 溜めすぎない)。
        /// アップグレードツリー「ごほうびゲージ加速」を買っていると、その倍率で速くたまる。
        /// </summary>
        public static void AddPlayTime(GameState s, double dt)
        {
            if (dt <= 0) return;
            s.RewardGaugeSeconds = Math.Min(GaugeFullSeconds, s.RewardGaugeSeconds + dt * UpgradeTree.GaugeSpeed(s));
        }

        /// <summary>満タンまでの残りの実時間 (秒。ゲージ加速込み)。</summary>
        public static double SecondsToFull(GameState s)
            => Math.Max(0, GaugeFullSeconds - s.RewardGaugeSeconds) / UpgradeTree.GaugeSpeed(s);

        public static double GaugeProgress(GameState s) => Math.Min(1.0, Math.Max(0, s.RewardGaugeSeconds / GaugeFullSeconds));

        public static bool GaugeFull(GameState s) => s.RewardGaugeSeconds >= GaugeFullSeconds;

        public static bool IsActive(GameState s) => s.BoostCell >= 0 && s.BoostSecondsLeft > 0;

        /// <summary>
        /// 対象になれるマス (セル番号の昇順): 生産設備があり、鉱脈も合い、稼働率が 0 より大きい。
        /// </summary>
        public static List<int> Candidates(GameState s)
        {
            var list = new List<int>();
            foreach (var kv in s.Facilities)
            {
                var f = kv.Value;
                if (!f.Recipe.HasValue) continue;
                if (f.Stall == StallReason.WrongVein) continue;
                if (f.Utilization <= 0) continue;
                list.Add(kv.Key);
            }
            list.Sort();
            return list;
        }

        /// <summary>押せるか: ゲージ満タン・発動中でない・対象のマスがある。</summary>
        public static bool CanActivate(GameState s) => GaugeFull(s) && !IsActive(s) && Candidates(s).Count > 0;

        /// <summary>発動: u (0..1) で対象マスを選び、ゲージを空にする。押せないときは -1。</summary>
        public static int Activate(GameState s, double u)
        {
            if (!GaugeFull(s) || IsActive(s)) return -1;
            var candidates = Candidates(s);
            if (candidates.Count == 0) return -1;
            int i = Math.Min(candidates.Count - 1, Math.Max(0, (int)(u * candidates.Count)));
            s.BoostCell = candidates[i];
            s.BoostSecondsLeft = DurationSeconds;
            s.RewardGaugeSeconds = 0;
            s.BoostActivations++; // 発動回数 (実績・生涯統計用)
            return s.BoostCell;
        }

        public static int Activate(GameState s, Random rng) => Activate(s, rng.NextDouble());

        /// <summary>そのマスの生産に掛ける倍率 (発動中の対象マスだけ x2)。</summary>
        public static double Multiplier(GameState s, int cell) => IsActive(s) && s.BoostCell == cell ? BoostMultiplier : 1.0;

        /// <summary>残り時間を進める (Tick の最後に呼ぶ。オフライン中も実時間で減る)。切れたら対象を外す。</summary>
        public static void Advance(GameState s, double dt)
        {
            if (s.BoostCell < 0) return;
            s.BoostSecondsLeft = Math.Max(0, s.BoostSecondsLeft - Math.Max(0, dt));
            if (s.BoostSecondsLeft <= 0) s.BoostCell = -1;
        }

        public static void Clear(GameState s)
        {
            s.BoostCell = -1;
            s.BoostSecondsLeft = 0;
        }
    }
}

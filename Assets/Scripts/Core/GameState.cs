using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core
{
    /// <summary>設備が止まっている理由 (稼働率API)。</summary>
    public enum StallReason
    {
        None,           // 順調 (または生産設備でない)
        InputShortage,  // 材料不足 (MissingInput が不足している資源)
        WrongVein,      // 採掘機が鉱脈の上にない / 鉱脈の種類と合っていない
        StockFull       // 収取場所が満杯 (受け取るまで止まる。第3弾)
    }

    /// <summary>グリッドに置かれた設備1つ分。</summary>
    public sealed class PlacedFacility
    {
        public FacilityKind Kind;
        /// <summary>この設備が生産する資源 (Belt/Port では null)。</summary>
        public ResourceId? Recipe;
        public int Level = 1;
        /// <summary>設置時に実際に払った額。撤去の返金はこの50% (レシピ切替で返金が増える抜け道を塞ぐ)。</summary>
        public double PaidAmount;

        // --- 稼働率API (Tick が毎回更新する実行時情報。セーブ対象外) ---
        /// <summary>稼働率 0..1 (実際の生産サイクル / 希望サイクル)。</summary>
        public double Utilization = 1.0;
        /// <summary>止まっている理由。</summary>
        public StallReason Stall = StallReason.None;
        /// <summary>Stall が InputShortage のとき、不足している資源。</summary>
        public ResourceId? MissingInput;
        /// <summary>「手伝い」ブーストの残り秒数。0より大きい間、この設備は高速で動く。</summary>
        public double HelpSecondsLeft;
        /// <summary>「整備」の残り秒数 (セーブ対象)。0より大きい間、オフラインでも高効率で動く。</summary>
        public double MaintainedSecondsLeft;
        /// <summary>
        /// 収取場所に貯まっている成果物の数 (セーブ対象。版10で追加)。精錬炉・加工機・組立機だけが使う。
        /// 中身はいまのレシピの資源。受け取りは Collection.Collect、上限は Collection.Cap。
        /// </summary>
        public double Stock;
    }

    /// <summary>
    /// ゲーム全体の状態。UnityEngine に依存しない純粋なデータ。
    /// セーブ/ロードは Unity 側で JSON 化する想定。
    /// </summary>
    public sealed class GameState
    {
        public Dictionary<ResourceId, double> Inventory = new Dictionary<ResourceId, double>();
        public double Credits;
        /// <summary>転生通貨「開拓データ」。</summary>
        public double FrontierData;
        /// <summary>手動タップ限定のレア素材「星のかけら」。</summary>
        public double StarFragments;

        // 盤面 (フェーズ2): ステージごとのマス。セル番号は Board.Cell(stage, x, y) (ステージ x 1024 + x + y x 32)。
        // 採掘ステージは鉱脈のフィールド (最大 29x29、中央に出荷ポート)。精錬・加工・組立は 8x8 の専用面
        /// <summary>設備 (セル番号 -> 設備)。ステージはセル番号から分かる (Board.StageOf)。</summary>
        public Dictionary<int, PlacedFacility> Facilities = new Dictionary<int, PlacedFacility>();
        /// <summary>鉱脈があるセル (採掘ステージ) -> 採れる原料。採掘機はこの上に置き、レシピは鉱脈の種類で決まる。</summary>
        public Dictionary<int, ResourceId> Veins = new Dictionary<int, ResourceId>();
        /// <summary>解放済みの鉱石の種類数 (OreUnlock.Order の先頭から)。1 = 鉄鉱石だけ。フィールドの広さもこれで決まる。版9で追加。</summary>
        public int OresUnlocked = 1;
        /// <summary>出荷ポートの強化段数 (ポートは中央に1つ固定。出荷は毎秒 0.5 x (1 + 段数))。版9で追加。</summary>
        public int PortLevel;
        /// <summary>ベルト輸送を解放したか (精錬・加工・組立のステージにベルトを置ける。惑星ごと。版10で追加)。</summary>
        public bool BeltTransport;

        // タップ強化
        public int TapPowerLevel;       // タップ強化
        public int MultiTapLevel;       // マルチタップ (段階解放)
        public Dictionary<string, int> StarUpgrades = new Dictionary<string, int>();   // 星のかけら強化
        public Dictionary<string, int> FrontierUpgrades = new Dictionary<string, int>(); // 開拓データ恒久強化
        /// <summary>
        /// アップグレードツリー (UpgradeTree) のうち、第4弾で足したノードの段数 (ノードの Id -> 段)。惑星ごと: 脱出で空になる。
        /// 以前からあるアップグレード (ピッケル・マルチタップ・鉱石の解放・ポート・ベルト・★) はこれまでの欄に持つ。版11で追加。
        /// </summary>
        public Dictionary<string, int> PlanetTree = new Dictionary<string, int>();

        // 進行
        public int PlanetIndex;         // 0 = 最初の惑星
        public double ShippedRocketParts; // 開拓率の分子 (ロケット部品の出荷数)
        public double ShippedHullPanels;  // 開拓率の分子 (船体パネルの出荷数)
        public double ShippedColdHullPanels;  // 開拓率の分子 (耐寒船体パネルの出荷数。惑星専用部品)
        public double ShippedHeatRocketParts; // 開拓率の分子 (耐熱ロケット部品の出荷数。惑星専用部品)
        /// <summary>
        /// この惑星を始めた時点で確定した船の必要数の基準 (ロケット側・船体側それぞれ。開拓ツリーの割引の前)。
        /// バランス調整で計算式を変えても、途中の惑星にはさかのぼって効かせない (版6)。0 以下なら未確定 = 現行の式で求める。
        /// </summary>
        public double PlanetShipBase;
        /// <summary>この惑星を始めた時点で確定した、惑星専用部品が受け持つ割合 (版6)。0 以下なら未確定 = 現行の値。</summary>
        public double PlanetExclusiveShare;
        public double TotalPartsProduced; // 部品の累計生産数 (組立機の解放条件に使う)
        public long TotalTaps;
        public Dictionary<ResourceId, long> ManualCounts = new Dictionary<ResourceId, long>();
        public double TotalShippedProducts;

        // チュートリアル
        public TutorialStep TutorialStep = TutorialStep.Welcome;
        public bool TutorialAcknowledged;
        public bool EscapeExplained;

        // 自動売却: 資源 -> 残す個数 (キーがあれば有効)。手動売却と同じ買取率で余剰を売る
        public Dictionary<ResourceId, double> AutoSellKeep = new Dictionary<ResourceId, double>();
        /// <summary>自動売却の残量 (全資源共通の既定値)。</summary>
        public double AutoSellKeepDefault = 100;
        /// <summary>設計図の持ち越し: 次の惑星で無料で置ける生産設備の残り数。</summary>
        public int FreePlacements = 0;

        // 装飾品 (Ornaments.cs)。所持品: 種類 (Ornament.Code) -> 個数。装着: セル -> 種類。脱出しても手持ちに戻って残る
        public Dictionary<int, int> OrnamentInventory = new Dictionary<int, int>();
        public Dictionary<int, int> CellOrnaments = new Dictionary<int, int>();
        /// <summary>装飾品の抽選に数える手動タップの累計 (鉱脈・設備・手伝い)。確定ドロップの判定に使う。版4で追加。</summary>
        public long OrnamentTaps;
        /// <summary>装飾品を1個でも見つけたことがあるか (確定ドロップ・最初の案内の判定)。版4で追加。</summary>
        public bool HasFoundOrnament;
        /// <summary>最初の装飾品の案内 (装飾品ボタンから付けられる) を出したか。版4で追加。</summary>
        public bool OrnamentHintShown;
        /// <summary>この惑星で達成した中間目標 (Milestones の Id)。脱出で空になる。版5で追加。</summary>
        public HashSet<string> MilestonesDone = new HashSet<string>();
        /// <summary>表示済みの一度だけの案内 (OneTimeHints の Id)。脱出しても残る。版5で追加。</summary>
        public HashSet<string> SeenHints = new HashSet<string>();
        /// <summary>自動出荷で見つけた装飾品のうち、まだ UI が知らせていないもの (セーブ対象外)。</summary>
        [NonSerialized] public List<Ornament> PendingShipDrops = new List<Ornament>();

        // プレイ時間ブースト (PlayBoost)。ゲージは前面にいた秒数 (満タンで止まる)、対象マスと残り秒数
        public double RewardGaugeSeconds;
        public int BoostCell = -1;
        public double BoostSecondsLeft;

        // 版7: このデータ (スロット) の通算。脱出しても減らない。実績と生涯統計 (Profile) の集計に使う
        /// <summary>このデータで脱出した回数。版6以前は惑星番号から求める (惑星を進めるのは脱出だけ)。</summary>
        public int EscapeCount;
        /// <summary>製品の出荷の通算 (TotalShippedProducts は惑星ごとで、脱出で 0 に戻る)。版6以前はこの惑星の出荷数から始める。</summary>
        public double ShippedProductsAllTime;
        /// <summary>ごほうびゲージを発動した回数。版6以前は 0 (発動中のセーブだけ 1)。</summary>
        public int BoostActivations;

        /// <summary>
        /// プレイヤーが付けた惑星の名前 (惑星番号 → 名前)。無い惑星は既定の名前 (PlanetSetup.DisplayName(int))。
        /// 脱出しても残る (惑星ごとに持つ)。書き換えは PlanetSetup.SetCustomName から。版8で追加。
        /// </summary>
        public Dictionary<int, string> CustomPlanetNames = new Dictionary<int, string>();

        // 版12: 依頼とチャレンジ (Quests.cs、第5弾)
        /// <summary>依頼ボードの依頼 (最大 Quests.BoardSize 件。惑星ごと: 脱出で作り直す)。</summary>
        public List<Quest> Quests = new List<Quest>();
        /// <summary>「見送る」のクールタイムの残り秒数 (0 なら見送れる)。</summary>
        public double QuestRerollCooldown;
        /// <summary>依頼を作った回数 (依頼の乱数の種。脱出しても戻さない)。</summary>
        public int QuestSerial;
        /// <summary>達成した依頼の通算 (脱出しても減らない。チャレンジ用)。</summary>
        public long QuestsCompleted;
        /// <summary>収取場所から受け取った回数の通算 (脱出しても減らない。チャレンジ用)。</summary>
        public long CollectCount;
        /// <summary>ベルトで搬出口につながった設備の物が在庫に入ったことがあるか (チャレンジ用)。</summary>
        public bool BeltDelivered;
        /// <summary>達成したチャレンジ (Challenges の Id。脱出しても残る)。</summary>
        public HashSet<string> ChallengesReached = new HashSet<string>();
        /// <summary>報酬を受け取ったチャレンジ。</summary>
        public HashSet<string> ChallengesClaimed = new HashSet<string>();

        // 資源ごとの純増減レート (個/秒、Tick が平滑化して更新する実行時情報。±/秒表示用)
        [NonSerialized] public Dictionary<ResourceId, double> NetRates = new Dictionary<ResourceId, double>();

        public double Get(ResourceId id) => Inventory.TryGetValue(id, out var v) ? v : 0;
        public void Add(ResourceId id, double amount) => Inventory[id] = Get(id) + amount;
        public bool TryConsume(ResourceId id, double amount)
        {
            if (Get(id) < amount) return false;
            Inventory[id] = Get(id) - amount;
            return true;
        }

        /// <summary>船の部品の出荷数 (開拓率の分子)。船の部品でなければ 0。</summary>
        public double ShippedOf(ResourceId id) => id switch
        {
            ResourceId.RocketPart => ShippedRocketParts,
            ResourceId.HullPanel => ShippedHullPanels,
            ResourceId.ColdHullPanel => ShippedColdHullPanels,
            ResourceId.HeatRocketPart => ShippedHeatRocketParts,
            _ => 0
        };

        /// <summary>船の部品の出荷数に加える。船の部品でなければ何もしない。</summary>
        public void AddShipped(ResourceId id, double amount)
        {
            switch (id)
            {
                case ResourceId.RocketPart: ShippedRocketParts += amount; break;
                case ResourceId.HullPanel: ShippedHullPanels += amount; break;
                case ResourceId.ColdHullPanel: ShippedColdHullPanels += amount; break;
                case ResourceId.HeatRocketPart: ShippedHeatRocketParts += amount; break;
            }
        }

        /// <summary>採掘ステージのセル番号 (Board.Cell(Stage.Mining, x, y) の略)。</summary>
        public int CellIndex(int x, int y) => Board.Cell(Stage.Mining, x, y);
        /// <summary>セル番号のステージ内の座標。</summary>
        public static (int x, int y) CellXY(int index) => Board.XY(index);

        /// <summary>深いコピー (不在中レポートの反実仮想計算などに使う)。</summary>
        public GameState Clone()
        {
            var c = new GameState
            {
                Credits = Credits,
                FrontierData = FrontierData,
                StarFragments = StarFragments,
                OresUnlocked = OresUnlocked,
                PortLevel = PortLevel,
                BeltTransport = BeltTransport,
                TapPowerLevel = TapPowerLevel,
                MultiTapLevel = MultiTapLevel,
                PlanetIndex = PlanetIndex,
                ShippedRocketParts = ShippedRocketParts,
                ShippedHullPanels = ShippedHullPanels,
                ShippedColdHullPanels = ShippedColdHullPanels,
                ShippedHeatRocketParts = ShippedHeatRocketParts,
                PlanetShipBase = PlanetShipBase,
                PlanetExclusiveShare = PlanetExclusiveShare,
                TotalPartsProduced = TotalPartsProduced,
                TotalTaps = TotalTaps,
                TotalShippedProducts = TotalShippedProducts,
                TutorialStep = TutorialStep,
                TutorialAcknowledged = TutorialAcknowledged,
                EscapeExplained = EscapeExplained,
                AutoSellKeepDefault = AutoSellKeepDefault,
                FreePlacements = FreePlacements,
                RewardGaugeSeconds = RewardGaugeSeconds,
                OrnamentTaps = OrnamentTaps,
                HasFoundOrnament = HasFoundOrnament,
                OrnamentHintShown = OrnamentHintShown,
                MilestonesDone = new HashSet<string>(MilestonesDone),
                SeenHints = new HashSet<string>(SeenHints),
                BoostCell = BoostCell,
                BoostSecondsLeft = BoostSecondsLeft,
                EscapeCount = EscapeCount,
                ShippedProductsAllTime = ShippedProductsAllTime,
                BoostActivations = BoostActivations,
                QuestRerollCooldown = QuestRerollCooldown,
                QuestSerial = QuestSerial,
                QuestsCompleted = QuestsCompleted,
                CollectCount = CollectCount,
                BeltDelivered = BeltDelivered,
                ChallengesReached = new HashSet<string>(ChallengesReached),
                ChallengesClaimed = new HashSet<string>(ChallengesClaimed)
            };
            foreach (var q in Quests) c.Quests.Add(q.Clone());
            foreach (var kv in Inventory) c.Inventory[kv.Key] = kv.Value;
            foreach (var kv in Veins) c.Veins[kv.Key] = kv.Value;
            foreach (var kv in StarUpgrades) c.StarUpgrades[kv.Key] = kv.Value;
            foreach (var kv in FrontierUpgrades) c.FrontierUpgrades[kv.Key] = kv.Value;
            foreach (var kv in PlanetTree) c.PlanetTree[kv.Key] = kv.Value;
            foreach (var kv in ManualCounts) c.ManualCounts[kv.Key] = kv.Value;
            foreach (var kv in CustomPlanetNames) c.CustomPlanetNames[kv.Key] = kv.Value;
            foreach (var kv in AutoSellKeep) c.AutoSellKeep[kv.Key] = kv.Value;
            foreach (var kv in NetRates) c.NetRates[kv.Key] = kv.Value;
            foreach (var kv in OrnamentInventory) c.OrnamentInventory[kv.Key] = kv.Value;
            foreach (var kv in CellOrnaments) c.CellOrnaments[kv.Key] = kv.Value;
            foreach (var kv in Facilities)
            {
                var f = kv.Value;
                c.Facilities[kv.Key] = new PlacedFacility
                {
                    Kind = f.Kind,
                    Recipe = f.Recipe,
                    Level = f.Level,
                    PaidAmount = f.PaidAmount,
                    Utilization = f.Utilization,
                    Stall = f.Stall,
                    MissingInput = f.MissingInput,
                    HelpSecondsLeft = f.HelpSecondsLeft,
                    MaintainedSecondsLeft = f.MaintainedSecondsLeft,
                    Stock = f.Stock
                };
            }
            return c;
        }
    }
}

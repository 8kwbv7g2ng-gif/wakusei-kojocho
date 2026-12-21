using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    [Serializable]
    public sealed class LineStageEntry
    {
        public string stage;
        public int[] tiers = Array.Empty<int>();
        public int bought;
    }

    /// <summary>版7から: この惑星に着いたときの工場 (LineCarry。酸素切れのやり直しで戻す形)。</summary>
    [Serializable]
    public sealed class LineLandingData
    {
        public bool has;
        public double credits;
        public List<LineStageEntry> stages = new List<LineStageEntry>();
        public List<LineAmountEntry> buffer = new List<LineAmountEntry>();
        public List<LineTreeEntry> tree = new List<LineTreeEntry>();
        /// <summary>版8から: 持っていた消費アイテム (id と数)。</summary>
        public List<LineTreeEntry> items = new List<LineTreeEntry>();
        /// <summary>版10から: 着いたときの盤 (大きさ・設備の位置と向き・次のId) と手持ち。無ければ (cols 0) 版9までなので並べ直す。</summary>
        public int boardCols, boardRows, boardNextId;
        public List<LinePieceEntry> pieces = new List<LinePieceEntry>();
        public List<LineHandEntry> hand = new List<LineHandEntry>();
    }

    [Serializable]
    public sealed class LineAmountEntry
    {
        public string id;
        public double amount;
    }

    /// <summary>版10から (Issue #280): 盤に置いてある設備1台 (種類 LineKind・形 LineShape の整数・設備の値 LineUnit・左上のマス・向き)。</summary>
    [Serializable]
    public sealed class LinePieceEntry
    {
        public int kind, shape, unit, x, y, rot;
        /// <summary>設備のId (LinePiece.Id。施設ブーストが指す)。版10の最初の保存から。無ければ 0 (読み込みで付け直す)。</summary>
        public int id;
    }

    /// <summary>版10から (Issue #280): 手持ち (置き待ち) の設備1台。</summary>
    [Serializable]
    public sealed class LineHandEntry
    {
        public int kind, shape, unit;
    }

    /// <summary>ショップのカード1枚 (版6から。Issue #89)。</summary>
    [Serializable]
    public sealed class LineOfferEntry
    {
        public string stage;
        public int tier;
        public double price;
        public bool sold;
        /// <summary>版8から: 0 設備 / 1 スキル (Issue #84)、スキルのノード、設備のレア度 (Issue #88)。</summary>
        public int kind;
        public string node;
        public int rarity;
        /// <summary>版9から: 品物のカード (kind 2) の品の Id (Issue #187)。</summary>
        public string item;
    }

    [Serializable]
    public sealed class LineTreeEntry
    {
        public string id;
        public int level;
    }

    /// <summary>
    /// 新核のセーブ (JsonUtility で書く形)。旧核のセーブ (SaveData・save_slotN.json) とは別のファイル (core2_slot1.json) に書くので、
    /// 古いビルドがこのファイルを読むことはない。版は旧核と別に数える。
    /// </summary>
    [Serializable]
    public sealed class LineSaveData
    {
        public int version = LineSave.CurrentVersion;
        public int planet;
        public double credits;
        public double shipped;
        public double earned;
        public double playSeconds;
        public int merges;
        /// <summary>保存した時刻 (Unix 秒)。版2から。セーブの一覧の日時に使う (留守中の進行は Issue #91 で無くした)。</summary>
        public long savedUnix;
        /// <summary>版3から (脱出。Issue #76): 持っている開拓データ・その合計・脱出回数・前の惑星までの遊んだ秒数と出荷数。版2以前は 0。</summary>
        public double frontier;
        public double frontierEarned;
        public int escapes;
        public double pastPlaySeconds;
        public double pastShipped;
        public double oxygenLeft;
        public int bestTier;
        public int retries;
        /// <summary>自動マージを入れているか (Issue #198。版は上げない。無ければ false = 切)。</summary>
        public bool autoMergeOn;
        /// <summary>版6から (ショップ。Issue #89): この惑星で開いた回数・入れ替えた回数・開いているショップのカード。次がいつかは酸素の残りで決まる。</summary>
        public int shopVisits;
        public int rerolls;
        public List<LineOfferEntry> offers = new List<LineOfferEntry>();
        public List<LineStageEntry> stages = new List<LineStageEntry>();
        public List<LineAmountEntry> buffer = new List<LineAmountEntry>();
        public List<LineTreeEntry> tree = new List<LineTreeEntry>();
        /// <summary>版4から (開拓ツリー。Issue #77): ノードの Id と段。版3以前は空。</summary>
        public List<LineTreeEntry> frontierTree = new List<LineTreeEntry>();
        /// <summary>版10から (Issue #280): 盤の大きさ (0 なら盤なし = 版9まで)・置いてある設備・手持ち。</summary>
        public int boardCols, boardRows;
        /// <summary>版10から (Issue #289): 盤の設備の次のId・施設ブーストしている設備のId (0 なら無し。古い形の boostUnit からも戻せる)。</summary>
        public int boardNextId, boostPieceId;
        public List<LinePieceEntry> pieces = new List<LinePieceEntry>();
        public List<LineHandEntry> hand = new List<LineHandEntry>();
        /// <summary>版7から: 着いたときの工場。</summary>
        public LineLandingData landing = new LineLandingData();
        /// <summary>版8から (Issue #88): 埋まった図鑑の枠。</summary>
        public List<string> codex = new List<string>();
        /// <summary>版8から (Issue #81): 持っている消費アイテム・しばらく効く品の残り秒数・交易UFO。</summary>
        public List<LineTreeEntry> items = new List<LineTreeEntry>();
        public List<LineAmountEntry> boosts = new List<LineAmountEntry>();
        public double ufoAt = -1;
        public int ufoState;
        public bool ufoTrading;
        // 天気と障害 (Issue #82 / #83)
        public int weatherSeen;
        public string faultStage;
        public int faultKind;
        public double faultLeft;
        public double faultNextAt = -1;
        public int faultCount;
        public List<string> ufoSold = new List<string>();
        // 速さの段位とフルライン (Issue #129)
        public double rankBase;
        public int rankBest;
        public double fullCalm;
        public double fullLeft;
        public int fullCount;
        // 着陸プロトコル (Issue #132): 持っているもの (手に入れた順に id と段)・選んでいるカード・ランの種・段位の追い風の残り
        public List<LineTreeEntry> protocols = new List<LineTreeEntry>();
        public List<string> protocolOffer = new List<string>();
        public int runSeed;
        public double tailwindLeft;
        // 施設ブースト: 挑戦したラウンド・前のミニゲーム・ブーストしている設備と残り (挑戦中のミニゲームは保存しない)
        public int boostRoundUsed;
        public string boostLastGame;
        /// <summary>船が完成したときの酸素 (Issue #185)。無ければ -1。セーブの版は上げない (無いときは -1 として読める)。</summary>
        public double completeOxygen = -1;
        public string boostStage;
        public int boostUnit;
        public double boostLeft;
        // 実績 (新核): 達成した Id・通算のマージ回数 (前の惑星まで)・この惑星でやり直した回数
        public List<string> achievements = new List<string>();
        public int pastMerges;
        public int planetRetries;
        // いちばん遠くまで行った惑星 (設定の「記録」。ランが終わっても残る)
        public int bestPlanet;
        // 設定の「いまのランをやめる」で終えたラン (続きからは遊べない)
        public bool runOver;
        // 特殊イベント (Issue #94〜#117): いま起きているもの・次の時刻・持ち越し・信号塔・宇宙ゴミ・闇市
        public string specialId;
        public int specialPhase;
        public double specialLeft;
        public double specialNextAt = -1;
        public int specialCount;
        public double specialScore;
        public double specialTotal;
        public int aurora;
        public int shopCardBonus;
        public int shopCardsNow;
        public bool songNext;
        public bool songNow;
        public bool towerDone;
        public double towerStart;
        public double towerGoal;
        public int towerTier;
        public List<LineTreeEntry> debris = new List<LineTreeEntry>();
        public List<string> black = new List<string>();
        public string blackStage;
        public double blackPaid;
    }

    public static class LineSave
    {
        /// <summary>
        /// 版2: 保存した時刻 (savedUnix) を足した (段3・留守中の進行)。
        /// 版3: 脱出で引き継ぐもの (開拓データ・脱出回数・記録) を足した (Issue #76)。版1・2のセーブはそのまま読める (足した項目は 0)。
        /// 版4: 開拓ツリー (frontierTree) を足した (Issue #77)。版3以前のセーブはそのまま読める (開拓ツリーは空)。
        /// 版5: 酸素 (残り・最高の段位・やり直した回数) を足した (Issue #80)。版4までのセーブは、酸素を満タン (10分) から始める。
        /// 版5 で開拓データを小さな整数にした (前の 1/<see cref="OldFrontierScale"/>)。版4までの開拓データは割って切り上げる。
        /// 版6: ショップ (回数・カード) を足した (Issue #89)。ショップは酸素のラウンドの区切りで開くので、版5の途中のセーブは次の区切りを待たずに1回開く。
        /// 版7: 脱出で工場 (設備・台数・スキルツリー・在庫・クレジット) を持っていくようにした。今の工場に無い工程・物・ノードも保存し、着いたときの工場 (landing) も保存する。版6までのやり直しは、まっさらから。
        /// 版8: スキルショップ・レア設備・図鑑・消費アイテム・交易UFO (Issue #81 #84 #88)。設備の段位にレア度を足した値 (LineUnit) を tiers に書く
        /// (ふつうの設備は段位のまま)。ショップのカードに種類・ノード・レア度。版7までのセーブは、交易UFOが来るかをその場で決める。
        /// 留守のノード (自律制御・留守番) は無くした (Issue #91): 残っていたら、その段の値段の合計を開拓データで返す。
        /// 版9: ショップのカードに品物 (kind 2・item) を足した (Issue #187)。版8までのセーブはそのまま読める (品物のカードは無い)。
        /// 版10: 盤 (大きさ・置いてある設備の形・位置・向き) と手持ちを足した (Issue #280)。版9までのセーブは盤が無いので、読み込むとき工程ごとの台を
        /// 空いている一番前へ自動で並べる (形は買った台数などから決める。LineBoardOps.Reconcile)。手持ちは空。
        /// 版10 (Issue #289 で仕上げ。版は #280 で上げた 10 のまま、版10に入れる変更をここへまとめる): ①設備に Id (LinePieceEntry.id・盤の次の Id) を保存し、施設ブーストは
        /// 設備の Id (boostPieceId) で指す (変更前: 工程と設備の値で書いて読むとき探した)。②着いたときの工場 (landing) にも盤と手持ちを保存する。
        /// ③旧セーブ (版9まで) の読み替え (LineLegacy): 旧の工程 Id (Plate・Pipe・MineIce・Alloy・Charge など) を4種 (Mine・Smelt・Process・Assemble) へ集めて台数を足し、
        /// 買った台数 (値段の伸び) も足す。旧「出荷」設備は買値の100%を Cr で返す。盤が無いので、工程の順に段位の高い台から、つながる場所を優先して並べ、置けない台は手持ちへ
        /// (上限を超えてよい)。旧版の図鑑 Port:* は捨てる (実績はそのまま)。ショップのカード・故障・闇市・宇宙ゴミの工程も同じ対応表で読み替える。
        /// 宇宙ゴミ・闇市は工程単位 (設備の Id では指さない) なので、保存の形は変えない。
        /// 版10 のまま (Issue #234): 特殊イベントの段階 specialPhase に「前兆 (Omen = 4)」を足した。項目は増えず、取りうる値が 1 つ増えただけで、版9以前・
        /// 前兆より前の版10のセーブ (0〜3) は今までどおり読める。版は、ほかの保存の変更とまとめて上げる決まり (最重要ルール 4) なので、ここでは上げない。
        /// 前兆を知らない古いアプリが 4 を読むと「イベントなし」になる (新しい版を古いアプリで読むのは、もともと分かる項目だけ読む扱い)。
        /// </summary>
        public const int CurrentVersion = 10;
        /// <summary>1工程に読み込む台数・段位の上限 (壊れたファイルで巨大な値を読まないため)。</summary>
        public const int MaxUnitsPerStage = 32;
        public const int MaxTier = LineDefs.MaxTier; // Lv30 (読み込むときにこれより上は切り詰める)

        /// <summary>版10の盤と手持ちを読む。範囲外・重なり・知らない種類や形の項目は捨てる (置けなかった台は Reconcile が置き直す)。</summary>
        private static void ReadBoard(LineSaveData d, LineState s)
        {
            if (d.version < 10 || d.boardCols <= 0 || d.boardRows <= 0) return;
            s.Board = ReadPieces(d.boardCols, d.boardRows, d.boardNextId, d.pieces, d.hand, s.Hand);
        }

        private static LineBoard ReadPieces(int cols, int rows, int nextId, List<LinePieceEntry> pieces, List<LineHandEntry> handEntries, List<LineEquipment> hand)
        {
            var board = new LineBoard(Math.Min(cols, 32), Math.Min(rows, 32));
            if (pieces != null)
                foreach (var e in pieces)
                    if (e != null && TryEquipment(e.kind, e.shape, e.unit, out var eq))
                        board.PlaceWithId(eq, e.x, e.y, e.rot, e.id);
            board.RaiseNextId(nextId);
            if (handEntries != null)
                foreach (var e in handEntries)
                    if (e != null && hand.Count < MaxHand && TryEquipment(e.kind, e.shape, e.unit, out var eq)) hand.Add(eq);
            return board;
        }

        private static void WritePieces(LineBoard board, IEnumerable<LineEquipment> hand, List<LinePieceEntry> pieces, List<LineHandEntry> handEntries)
        {
            foreach (var p in board.Pieces)
                pieces.Add(new LinePieceEntry { id = p.Id, kind = (int)p.Equipment.Kind, shape = (int)p.Equipment.Shape, unit = p.Equipment.Unit, x = p.X, y = p.Y, rot = p.Rotation });
            foreach (var eq in hand)
                handEntries.Add(new LineHandEntry { kind = (int)eq.Kind, shape = (int)eq.Shape, unit = eq.Unit });
        }

        /// <summary>手持ちとして読む数の上限 (壊れたファイルで巨大な値を読まないため)。</summary>
        public const int MaxHand = 32;

        private static bool TryEquipment(int kind, int shape, int unit, out LineEquipment eq)
        {
            eq = default;
            if (kind < 0 || kind >= LineKinds.All.Length || !Enum.IsDefined(typeof(LineShape), shape) || unit < 1) return false;
            eq = LineEquipment.FromUnit((LineKind)kind, (LineShape)shape, LineUnit.Make(Math.Min(LineUnit.Tier(unit), MaxTier), LineUnit.Rarity(unit)));
            return true;
        }

        /// <summary>保存する形にする。savedUnix は保存する時刻 (Unix 秒。セーブの一覧の日時)。</summary>
        public static LineSaveData ToData(LineState s, long savedUnix = 0)
        {
            var d = new LineSaveData
            {
                planet = s.Planet, credits = s.Credits, shipped = s.Shipped, earned = s.Earned,
                playSeconds = s.PlaySeconds, merges = s.Merges, savedUnix = Math.Max(0, savedUnix),
                frontier = s.Frontier, frontierEarned = s.FrontierEarned, escapes = s.Escapes,
                pastPlaySeconds = s.PastPlaySeconds, pastShipped = s.PastShipped,
                oxygenLeft = s.OxygenLeft, bestTier = s.BestTier, retries = s.Retries, autoMergeOn = s.AutoMergeOn,
                shopVisits = s.ShopVisits, rerolls = s.Rerolls
            };
            foreach (var o in s.Offers)
                d.offers.Add(new LineOfferEntry { kind = (int)o.Kind, stage = o.Stage, tier = o.Tier, rarity = o.Rarity, node = o.Node, item = o.Item, price = o.Price, sold = o.Sold });
            var codex = new List<string>(s.Codex);
            codex.Sort(StringComparer.Ordinal);
            d.codex.AddRange(codex);
            WriteItems(s.Items, d.items);
            var boosts = new List<string>(s.Boosts.Keys);
            boosts.Sort(StringComparer.Ordinal);
            foreach (var k in boosts) d.boosts.Add(new LineAmountEntry { id = k, amount = s.Boosts[k] });
            d.ufoAt = s.UfoAt;
            d.ufoState = (int)s.UfoState;
            d.ufoTrading = s.UfoTrading;
            var sold = new List<string>(s.UfoSold);
            sold.Sort(StringComparer.Ordinal);
            d.ufoSold.AddRange(sold);
            d.weatherSeen = s.WeatherSeen;
            d.faultStage = s.FaultStage ?? "";
            d.faultKind = (int)s.FaultKind;
            d.faultLeft = s.FaultLeft;
            d.faultNextAt = s.FaultNextAt;
            d.faultCount = s.FaultCount;
            d.rankBase = s.RankBase;
            d.rankBest = s.RankBest;
            d.fullCalm = s.FullCalm;
            d.fullLeft = s.FullLeft;
            d.fullCount = s.FullCount;
            foreach (var id in s.ProtocolOrder)
                if (s.Protocols.TryGetValue(id, out var lv) && lv > 0) d.protocols.Add(new LineTreeEntry { id = id, level = lv });
            d.protocolOffer.AddRange(s.ProtocolOffer);
            d.runSeed = s.RunSeed;
            d.tailwindLeft = s.TailwindLeft;
            d.boostRoundUsed = s.BoostRoundUsed;
            d.boostLastGame = s.BoostLastGame ?? "";
            d.completeOxygen = s.CompleteOxygen;
            d.boostStage = LineFacilityBoost.Active(s) ? s.BoostStage : "";
            d.boostUnit = LineFacilityBoost.Active(s) ? s.Board.Find(s.BoostPieceId)?.Equipment.Unit ?? 0 : 0; // 保存の形は変えない (Id は #289 の版上げで保存する。Issue #292): 設備の値で書き、読むとき盤の設備へ戻す
            d.boostLeft = LineFacilityBoost.Active(s) ? s.BoostLeft : 0;
            foreach (var a in LineAchievements.All) if (s.Achievements.Contains(a.Id)) d.achievements.Add(a.Id);
            d.pastMerges = s.PastMerges;
            d.planetRetries = s.PlanetRetries;
            d.bestPlanet = LineRun.Farthest(s);
            d.runOver = s.RunOver;
            d.specialId = s.SpecialId ?? "";
            d.specialPhase = (int)s.SpecialPhase;
            d.specialLeft = s.SpecialLeft;
            d.specialNextAt = s.SpecialNextAt;
            d.specialCount = s.SpecialCount;
            d.specialScore = s.SpecialScore;
            d.specialTotal = s.SpecialTotal;
            d.aurora = s.Aurora;
            d.shopCardBonus = s.ShopCardBonus;
            d.shopCardsNow = s.ShopCardsNow;
            d.songNext = s.SongNext;
            d.songNow = s.SongNow;
            d.towerDone = s.TowerDone;
            d.towerStart = s.TowerStart;
            d.towerGoal = s.TowerGoal;
            d.towerTier = s.TowerTier;
            WriteItems(s.Debris, d.debris);
            d.black.AddRange(s.Black);
            d.blackStage = s.BlackStage ?? "";
            d.blackPaid = s.BlackPaid;
            // 版7: 前の惑星から持ってきた、今の工場に無い工程・物・ノードも残す
            WriteFactory(s.Units, s.Bought, s.Buffer, s.Tree, d.stages, d.buffer, d.tree);
            // 版10: 盤と手持ち (Issue #280)。使えないマス (宇宙ゴミ) はイベントの状態から読み込み後に合わせるので書かない
            d.boardCols = s.Board.Cols; d.boardRows = s.Board.Rows;
            d.boardNextId = s.Board.NextId;
            WritePieces(s.Board, s.Hand, d.pieces, d.hand);
            d.boostPieceId = LineFacilityBoost.Active(s) ? s.BoostPieceId : 0;
            if (s.Landing != null)
            {
                d.landing.has = true;
                d.landing.credits = s.Landing.Credits;
                WriteFactory(s.Landing.Units, s.Landing.Bought, s.Landing.Buffer, s.Landing.Tree, d.landing.stages, d.landing.buffer, d.landing.tree);
                WriteItems(s.Landing.Items, d.landing.items);
                if (s.Landing.Board != null)
                {
                    d.landing.boardCols = s.Landing.Board.Cols; d.landing.boardRows = s.Landing.Board.Rows; d.landing.boardNextId = s.Landing.Board.NextId;
                    WritePieces(s.Landing.Board, s.Landing.Hand, d.landing.pieces, d.landing.hand);
                }
            }
            foreach (var n in LineFrontier.Nodes)
            {
                int lv = LineFrontier.Level(s, n.Id);
                if (lv > 0) d.frontierTree.Add(new LineTreeEntry { id = n.Id, level = lv });
            }
            return d;
        }

        /// <summary>
        /// 読み込んだデータから状態を作る。工場の表は惑星番号から決める (セーブには残さない)。
        /// その工場に無い工程・物・ノードは読み捨て、数は有限で 0 以上に、段位・台数は上限で切る。
        /// d が null なら null。
        /// </summary>
        public static LineState FromData(LineSaveData d)
        {
            if (d == null) return null;
            var s = new LineState
            {
                Planet = Math.Max(0, d.planet),
                Credits = Finite(d.credits), Shipped = Finite(d.shipped), Earned = Finite(d.earned),
                PlaySeconds = Finite(d.playSeconds), Merges = Math.Max(0, d.merges),
                SavedUnix = Math.Max(0, d.savedUnix),
                Frontier = OldFrontier(d, d.frontier), FrontierEarned = OldFrontier(d, d.frontierEarned), Escapes = Math.Max(0, d.escapes),
                PastPlaySeconds = Finite(d.pastPlaySeconds), PastShipped = Finite(d.pastShipped),
                OxygenLeft = d.version < 5 ? LineOxygen.Full : Math.Min(LineOxygen.Full, Finite(d.oxygenLeft)),
                BestTier = Math.Max(1, Math.Min(MaxTier, d.bestTier)), Retries = Math.Max(0, d.retries), AutoMergeOn = d.autoMergeOn,
                ShopVisits = Math.Max(0, d.shopVisits), Rerolls = Math.Max(0, Math.Min(16, d.rerolls))
            };
            s.Layout = LineLayouts.ForPlanet(s.Planet);
            s.EnsureShape();
            bool legacy = d.version < 10;
            var refund = new double[1];
            ReadFactory(d.stages, d.buffer, d.tree, s.Units, s.Bought, s.Buffer, s.Tree, true, legacy ? d.planet : -1, refund);
            s.Credits += refund[0]; // 旧「出荷」設備の払い戻し (Issue #289)
            s.EnsureShape();
            foreach (var def in s.Layout.Stages)
                foreach (int u in s.Units[def.Id]) s.BestTier = Math.Max(s.BestTier, LineUnit.Tier(u));
            if (d.version >= 7 && d.landing != null && d.landing.has)
            {
                var c = new LineCarry { Credits = Finite(d.landing.credits) };
                var landRefund = new double[1];
                ReadFactory(d.landing.stages, d.landing.buffer, d.landing.tree, c.Units, c.Bought, c.Buffer, c.Tree, false, legacy ? d.planet : -1, landRefund);
                c.Credits += landRefund[0];
                ReadItems(d.landing.items, c.Items);
                if (!legacy && d.landing.boardCols > 0 && d.landing.boardRows > 0)
                    c.Board = ReadPieces(d.landing.boardCols, d.landing.boardRows, d.landing.boardNextId, d.landing.pieces, d.landing.hand, c.Hand);
                else if (legacy) LineLegacy.PlaceCarry(c, s.Planet, null); // 版9まで: 盤が無いので並べる。版10で盤が無い持ち越しは、渡すとき Reconcile が置く
                s.Landing = c;
            }
            if (d.version >= 8)
            {
                if (d.codex != null) foreach (var k in d.codex) if (LineCodex.IsKnownKey(k)) s.Codex.Add(k);
                ReadItems(d.items, s.Items);
                if (d.boosts != null)
                    foreach (var e in d.boosts)
                        if (e != null && (LineItems.Find(e.id) != null || LineSpecial.IsBoostKey(e.id)) && Finite(e.amount) > 0)
                            s.Boosts[e.id] = Math.Min(LineItems.BoostSeconds * 16, Finite(e.amount));
                s.UfoAt = double.IsNaN(d.ufoAt) || double.IsInfinity(d.ufoAt) ? -1 : Math.Min(LineOxygen.Full, d.ufoAt);
                s.UfoState = d.ufoState >= 0 && d.ufoState <= 2 ? (LineUfoState)d.ufoState : LineUfoState.Gone;
                s.UfoTrading = d.ufoTrading && s.UfoState == LineUfoState.Here;
                if (d.ufoSold != null) foreach (var k in d.ufoSold) if (LineItems.Find(k) != null) s.UfoSold.Add(k);
                s.WeatherSeen = Math.Max(0, d.weatherSeen);
                string faultStage = Stage(d, d.faultStage);
                bool fault = !string.IsNullOrEmpty(faultStage) && s.Layout.Get(faultStage) != null
                             && d.faultKind >= 1 && d.faultKind <= 3;
                s.FaultStage = fault ? faultStage : null;
                s.FaultKind = fault ? (LineFaultKind)d.faultKind : LineFaultKind.None;
                s.FaultLeft = fault ? Math.Min(LineEvents.FaultNaturalSeconds, Math.Max(1, Finite(d.faultLeft))) : 0; // 自己修復の秒数は、これより短い
                s.FaultNextAt = double.IsNaN(d.faultNextAt) || double.IsInfinity(d.faultNextAt) ? -1 : Math.Min(LineOxygen.Full, d.faultNextAt);
                s.FaultCount = Math.Max(0, d.faultCount);
                s.RankBase = Finite(d.rankBase);
                s.RankBest = Math.Max(0, Math.Min(LineRank.Ranks.Count - 1, d.rankBest));
                s.FullCalm = Math.Min(LineRank.CalmSeconds, Finite(d.fullCalm));
                s.FullLeft = Math.Min(LineRank.BonusSeconds, Finite(d.fullLeft));
                s.FullCount = Math.Max(0, d.fullCount);
                if (d.protocols != null)
                    foreach (var e in d.protocols)
                    {
                        var p = e == null ? null : LineProtocols.Find(e.id);
                        if (p == null || e.level <= 0 || s.Protocols.ContainsKey(p.Id)) continue;
                        s.Protocols[p.Id] = Math.Min(p.MaxLevel, e.level);
                        s.ProtocolOrder.Add(p.Id);
                    }
                if (d.protocolOffer != null)
                    foreach (var id in d.protocolOffer)
                    {
                        var p = LineProtocols.Find(id);
                        if (p != null && LineProtocols.CanOffer(s, p) && !s.ProtocolOffer.Contains(id) && s.ProtocolOffer.Count < LineProtocols.Choices)
                            s.ProtocolOffer.Add(id);
                    }
                s.RunSeed = d.runSeed;
                s.TailwindLeft = Math.Min(60, Finite(d.tailwindLeft));
                s.BoostRoundUsed = Math.Max(0, Math.Min(10000, d.boostRoundUsed));
                s.BoostLastGame = LineFacilityBoost.IsGame(d.boostLastGame) ? d.boostLastGame : null;
                s.CompleteOxygen = double.IsNaN(d.completeOxygen) || double.IsInfinity(d.completeOxygen) || d.completeOxygen < 0 ? -1 : Math.Min(LineOxygen.Full, d.completeOxygen);
                if (d.achievements != null) foreach (var id in d.achievements) if (LineAchievements.Find(id) != null) s.Achievements.Add(id);
                s.PastMerges = Math.Max(0, d.pastMerges);
                s.PlanetRetries = Math.Max(0, d.planetRetries);
                s.BestPlanet = Math.Max(0, Math.Min(LineRun.MaxPlanetRecord, d.bestPlanet));
                s.RunOver = d.runOver;
                ReadSpecial(d, s);
            }
            else
            {
                LineUfo.Plan(s);
                if (s.UfoAt > 0 && s.OxygenLeft < s.UfoAt) s.UfoState = LineUfoState.Gone; // もう過ぎた時刻なら、この惑星には来ない
                LineEvents.Plan(s); // 天気と障害 (Issue #82 / #83)
                s.WeatherSeen = LineEvents.SpanIndex(s); // 読んだ時点の天気は知らせない
                if (s.FaultNextAt > s.OxygenLeft) s.FaultNextAt = Math.Round(s.OxygenLeft - 60);
            }
            if (d.frontierTree != null)
                foreach (var e in d.frontierTree)
                {
                    if (e == null) continue;
                    var n = LineFrontier.Find(e.id);
                    if (n != null && !n.Planned && e.level > 0) s.FrontierTree[n.Id] = Math.Min(e.level, n.MaxLevel);
                    else s.Frontier += LineFrontier.Refund(e.id, e.level); // 無くしたノードは返す (Issue #91)
                }
            if (d.offers != null)
                foreach (var e in d.offers)
                {
                    if (e == null || s.Offers.Count >= LineStore.MaxOffers) continue;
                    if (e.kind == (int)LineOfferKind.Item)
                    {
                        if (!LineStore.IsShopItem(e.item)) continue;
                        s.Offers.Add(new LineOffer { Kind = LineOfferKind.Item, Item = e.item, Price = Finite(e.price), Sold = e.sold });
                        continue;
                    }
                    if (e.kind == (int)LineOfferKind.Skill)
                    {
                        if (LineTree.Find(s.Layout, e.node) == null) continue;
                        s.Offers.Add(new LineOffer { Kind = LineOfferKind.Skill, Node = e.node, Price = Finite(e.price), Sold = e.sold });
                        continue;
                    }
                    string offerStage = Stage(d, e.stage);
                    if (offerStage == null || !s.Layout.HasStage(offerStage)) continue;
                    s.Offers.Add(new LineOffer
                    {
                        Stage = offerStage, Tier = Math.Max(1, Math.Min(LineStore.TierWeights.Length, e.tier)),
                        Rarity = Math.Max(0, Math.Min(LineUnit.MaxRarity, e.rarity)), Price = Finite(e.price), Sold = e.sold
                    });
                }
            if (legacy || d.boardCols <= 0 || d.boardRows <= 0)
            {
                LineBoardOps.SyncSize(s); // 盤が無い (版9まで): 拡張に合わせた大きさにしてから、工程の順に並べ、置けない台は手持ちへ (Issue #289)
                LineLegacy.PlaceAll(s);
            }
            else
            {
                ReadBoard(d, s); // 版10: 盤と手持ち
                LineBoardOps.SyncSize(s); // 拡張を持っているのに盤が小さいセーブ (拡張が効かなかった頃の版10) は広げる (Issue #291。版は上げない)
            }
            LineBoardOps.Reconcile(s);
            ReadBoost(d, s);
            return s;
        }

        /// <summary>
        /// 施設ブーストの対象を盤の設備へ戻す (Issue #292)。保存には工程と設備の値を書いてあるので、盤の設備のうち同じ工程・同じ値の台 (稼働している台を先に) を対象にする。
        /// 盤の設備の Id は読み込みで付け直されるため。Id を保存するのは #289 (版上げ) で。
        /// </summary>
        private static void ReadBoost(LineSaveData d, LineState s)
        {
            string boostStage = Stage(d, d.boostStage);
            if (d.version >= 10 && d.boostPieceId > 0 && !string.IsNullOrEmpty(boostStage) && Finite(d.boostLeft) > 0
                && s.Board.Find(d.boostPieceId) is LinePiece bp && LineBoardOps.TryKindOf(s, boostStage, out var bk) && bp.Equipment.Kind == bk)
            {
                s.BoostStage = boostStage;
                s.BoostPieceId = bp.Id;
                s.BoostLeft = Math.Min(LineFacilityBoost.Seconds, Finite(d.boostLeft));
                return;
            }
            d.boostStage = boostStage; // 旧の工程 Id は4種へ読み替えてから、設備の値で探す (版9まで・Id が無いとき)
            if (string.IsNullOrEmpty(d.boostStage) || !s.Units.TryGetValue(d.boostStage, out var units) || !units.Contains(d.boostUnit) || Finite(d.boostLeft) <= 0) return;
            int index = units.IndexOf(d.boostUnit);
            int id = LineFacilityBoost.PieceIdAt(s, d.boostStage, index);
            if (id <= 0) return;
            s.BoostStage = d.boostStage;
            s.BoostPieceId = id;
            s.BoostLeft = Math.Min(LineFacilityBoost.Seconds, Finite(d.boostLeft));
        }

        /// <summary>版4までの開拓データ (惑星0 の脱出で 312) を、版5 の尺度 (同じく 4) に直す割る数。</summary>
        public const double OldFrontierScale = 78;

        private static double OldFrontier(LineSaveData d, double v)
            => d.version < 5 ? Math.Ceiling(Finite(v) / OldFrontierScale - 1e-9) : Finite(v);

        private static void WriteFactory(Dictionary<string, List<int>> units, Dictionary<string, int> bought, Dictionary<string, double> buffer,
            Dictionary<string, int> tree, List<LineStageEntry> stages, List<LineAmountEntry> amounts, List<LineTreeEntry> nodes)
        {
            var ids = new List<string>(units.Keys);
            foreach (var k in bought.Keys) if (!units.ContainsKey(k)) ids.Add(k);
            ids.Sort(StringComparer.Ordinal);
            foreach (var id in ids)
                stages.Add(new LineStageEntry
                {
                    stage = id, tiers = units.TryGetValue(id, out var u) ? u.ToArray() : Array.Empty<int>(),
                    bought = bought.TryGetValue(id, out var b) ? b : 0
                });
            var items = new List<string>(buffer.Keys);
            items.Sort(StringComparer.Ordinal);
            foreach (var r in items) amounts.Add(new LineAmountEntry { id = r, amount = buffer[r] });
            var keys = new List<string>(tree.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (var k in keys) if (tree[k] > 0) nodes.Add(new LineTreeEntry { id = k, level = tree[k] });
        }

        /// <summary>
        /// 工程・物・ノードを読む。どの工場にも無い Id は読み捨てる (前の惑星から持ってきた、今の工場に無いものは残す)。
        /// emptyStagesToo: 台数 0 の工程も入れ物を作る (今の状態のとき。着いたときの形では作らない)。
        /// </summary>
        private static void ReadFactory(List<LineStageEntry> stages, List<LineAmountEntry> amounts, List<LineTreeEntry> nodes,
            Dictionary<string, List<int>> units, Dictionary<string, int> bought, Dictionary<string, double> buffer, Dictionary<string, int> tree,
            bool emptyStagesToo, int legacyPlanet = -1, double[] refund = null)
        {
            // legacyPlanet >= 0: 版9までのセーブ。旧の工程 Id を4種へ読み替えて足し合わせ、旧「出荷」設備は払い戻す (LineLegacy。Issue #289)
            bool legacy = legacyPlanet >= 0;
            if (stages != null)
                foreach (var e in stages)
                {
                    if (e == null) continue;
                    string stageId = e.stage;
                    if (legacy)
                    {
                        if (LineLegacy.IsShip(stageId))
                        {
                            if (e.tiers != null && refund != null)
                                foreach (int su in e.tiers) if (su >= 1) refund[0] += LineLegacy.ShipRefund(legacyPlanet, su);
                            continue;
                        }
                        stageId = LineLegacy.Map(stageId) ?? stageId;
                    }
                    if (!KnownStage(stageId)) continue;
                    var list = legacy && units.TryGetValue(stageId, out var merged) ? merged : new List<int>();
                    if (e.tiers != null)
                        foreach (int u in e.tiers)
                        {
                            if (u < 1 || list.Count >= MaxUnitsPerStage) continue;
                            // レア度の範囲を超える値は壊れた段位として上限で切る (版7までと同じ)
                            if (u / LineUnit.RareStep > LineUnit.MaxRarity || u % LineUnit.RareStep < 1) list.Add(Math.Min(u, MaxTier));
                            else list.Add(LineUnit.Make(Math.Min(LineUnit.Tier(u), MaxTier), LineUnit.Rarity(u)));
                        }
                    LineUnit.SortDesc(list);
                    if (list.Count > 0 || emptyStagesToo) units[stageId] = list;
                    // 旧の工程が同じ種類に集まったら、買った台数も足す (台数と値段の伸びを合わせる)
                    if (e.bought > 0 || emptyStagesToo) bought[stageId] = Math.Max(0, e.bought) + (legacy && bought.TryGetValue(stageId, out var b0) ? b0 : 0);
                }
            if (amounts != null)
                foreach (var e in amounts)
                    if (e != null && KnownItem(e.id)) buffer[e.id] = Finite(e.amount);
            if (nodes != null)
                foreach (var e in nodes)
                {
                    var n = e == null ? null : FindTreeNode(e.id);
                    if (n != null && e.level > 0) tree[n.Id] = Math.Min(e.level, n.MaxLevel);
                }
        }

        /// <summary>保存の工程 Id を今の工程 Id にする (版9までは旧の工程 Id を読み替える。出荷・知らない Id は null)。</summary>
        private static string Stage(LineSaveData d, string id)
        {
            if (string.IsNullOrEmpty(id)) return id;
            return d.version < 10 ? LineLegacy.Map(id) : id;
        }

        private static void WriteItems(Dictionary<string, int> items, List<LineTreeEntry> into)
        {
            var keys = new List<string>(items.Keys);
            keys.Sort(StringComparer.Ordinal);
            foreach (var k in keys) if (items[k] > 0) into.Add(new LineTreeEntry { id = k, level = items[k] });
        }

        private static void ReadItems(List<LineTreeEntry> from, Dictionary<string, int> items)
        {
            if (from == null) return;
            foreach (var e in from)
                if (e != null && (LineItems.Find(e.id) != null || LineSpecial.IsShadyItem(e.id)) && e.level > 0) items[e.id] = Math.Min(99, e.level);
        }

        /// <summary>特殊イベントの状態を読む (版8 のまま足した項目。無ければ Plan のまま)。</summary>
        private static void ReadSpecial(LineSaveData d, LineState s)
        {
            var def = LineSpecial.Find(d.specialId);
            var phase = d.specialPhase >= 0 && d.specialPhase <= (int)LineSpecialPhase.Omen ? (LineSpecialPhase)d.specialPhase : LineSpecialPhase.None;
            if (def != null && phase != LineSpecialPhase.None)
            {
                s.SpecialId = def.Id;
                // 開いていた画面 (ミニゲーム・店) は、読み直したら知らせの状態に戻す (途中から再開しない)
                s.SpecialPhase = phase == LineSpecialPhase.Open ? LineSpecialPhase.Notice : phase;
                // 前兆 (Issue #234。値 4。形は変えない: 既存の specialPhase の取りうる値が 1 つ増えただけ) は、前兆を持つイベントだけ。
                // 持たないイベントに 4 が書いてあったら (壊れたデータ) 知らせの状態へ。前兆の残りが 0 なら前兆の秒数に戻す (Notice と同じ扱い)
                if (s.SpecialPhase == LineSpecialPhase.Omen && def.Omen <= 0) s.SpecialPhase = LineSpecialPhase.Notice;
                s.SpecialLeft = Math.Max(0, Math.Min(600, Finite(d.specialLeft)));
                if (s.SpecialPhase == LineSpecialPhase.Omen && (s.SpecialLeft <= 0 || s.SpecialLeft > def.Omen)) s.SpecialLeft = def.Omen; // 長すぎる残りも前兆の秒数へ (壊れたデータ。Issue #266)
                if (s.SpecialPhase == LineSpecialPhase.Notice && s.SpecialLeft <= 0 && def.Id != "blackhole") s.SpecialLeft = Math.Max(5, def.Notice);
            }
            else { s.SpecialId = null; s.SpecialPhase = LineSpecialPhase.None; s.SpecialLeft = 0; }
            if (d.specialCount > 0 || def != null || d.specialNextAt > 0)
                s.SpecialNextAt = double.IsNaN(d.specialNextAt) || double.IsInfinity(d.specialNextAt) ? -1 : Math.Min(LineOxygen.Full, d.specialNextAt);
            else
            {
                LineSpecial.Plan(s); // 特殊イベントより前のセーブ: 今の酸素から予定を立て直す
                if (s.SpecialNextAt > s.OxygenLeft) s.SpecialNextAt = Math.Round(s.OxygenLeft - LineSpecial.Cooldown);
            }
            s.SpecialCount = Math.Max(0, d.specialCount);
            s.SpecialScore = Math.Max(0, Finite(d.specialScore));
            s.SpecialTotal = Math.Max(0, Finite(d.specialTotal));
            s.Aurora = Math.Max(0, Math.Min(10, d.aurora));
            s.ShopCardBonus = Math.Max(-3, Math.Min(4, d.shopCardBonus));
            s.ShopCardsNow = Math.Max(-3, Math.Min(4, d.shopCardsNow));
            s.SongNext = d.songNext;
            s.SongNow = d.songNow;
            s.TowerDone = d.towerDone;
            s.TowerStart = Math.Max(0, Finite(d.towerStart));
            s.TowerGoal = Math.Max(0, Finite(d.towerGoal));
            s.TowerTier = Math.Max(0, Math.Min(3, d.towerTier));
            s.Debris.Clear();
            if (d.debris != null)
                foreach (var e in d.debris)
                {
                    string ds = e == null ? null : Stage(d, e.id);
                    if (ds != null && s.Layout?.Get(ds) != null && e.level > 0) s.Debris[ds] = Math.Min(5, (s.Debris.TryGetValue(ds, out var dn) ? dn : 0) + e.level);
                }
            s.Black.Clear();
            if (d.black != null) foreach (var id in d.black) if (IsBlackGood(id)) s.Black.Add(id);
            string blackStage = Stage(d, d.blackStage);
            s.BlackStage = string.IsNullOrEmpty(blackStage) || s.Layout?.Get(blackStage) == null ? null : blackStage;
            s.BlackPaid = Math.Max(0, Finite(d.blackPaid));
        }

        private static bool IsBlackGood(string id)
        {
            foreach (var g in LineSpecial.BlackGoods) if (g.Id == id) return true;
            return false;
        }

        private static bool KnownStage(string id)
        {
            if (id == null) return false;
            foreach (var l in LineLayouts.All) if (l.HasStage(id)) return true;
            return false;
        }

        private static bool KnownItem(string id)
        {
            if (id == null) return false;
            foreach (var l in LineLayouts.All) foreach (var r in l.BufferItems) if (r == id) return true;
            return false;
        }

        private static LineTreeNode FindTreeNode(string id)
        {
            foreach (var l in LineLayouts.All)
            {
                var n = LineTree.Find(l, id);
                if (n != null) return n;
            }
            return null;
        }

        private static double Finite(double v) => double.IsNaN(v) || double.IsInfinity(v) || v < 0 ? 0 : v;
    }

    /// <summary>確かめ用の途中の状態 (URL に core2demo=1。プローブの撮影に使う。保存はしない)。惑星0 の鉄ライン。</summary>
    public static class LineDemo
    {
        /// <summary>
        /// 確かめ用の途中の状態 (プローブの撮影用。保存しない)。惑星0 は前からの決まった形。
        /// ほかの惑星は、各工程に段位2と1を1台ずつ置き、少し回した形。
        /// </summary>
        public static LineState MidGame(int planet = 0)
        {
            if (planet > 0) return MidGameOther(planet);
            var s = LineState.NewGame();
            s.Units["Mine"] = new List<int> { 1, 1 };
            s.Units["Smelt"] = new List<int> { 2, 1 };
            s.Units["Process"] = new List<int> { 2, 1, 1 };
            s.Units["Assemble"] = new List<int> { 2, 1 };
            s.Bought["Mine"] = 1; s.Bought["Smelt"] = 2; s.Bought["Process"] = 3; s.Bought["Assemble"] = 2;
            s.AssumeConnected = true; // 撮影用の台数あわせ: 盤の位置は見ず全部動かす (Issue #281)
            LineBoardOps.Reconcile(s);
            s.Credits = 420;
            s.Shipped = 96;
            s.Earned = Math.Min(96 * s.Layout.ProductPrice, s.ShipNeed * 0.4); // 目標が Cr になってから、そのままでは完成してしまっていた
            s.Tree[LineTree.SpeedSmelt] = 1;
            for (int i = 0; i < 240; i++) LineSim.Tick(s, 0.5);
            return s;
        }

        private static LineState MidGameOther(int planet)
        {
            var s = LineState.NewGame(planet);
            foreach (var def in s.Layout.Stages)
            {
                s.Units[def.Id] = new List<int> { 2, 1 };
                s.Bought[def.Id] = 2;
            }
            s.AssumeConnected = true; // 撮影用の台数あわせ: 盤の位置は見ず全部動かす (Issue #281)
            LineBoardOps.Reconcile(s);
            s.Credits = 420;
            s.Earned = Math.Floor(s.Layout.ShipRequirement * 0.3);
            s.Shipped = Math.Floor(s.Earned / s.Layout.ProductPrice);
            for (int i = 0; i < 240; i++) LineSim.Tick(s, 0.5);
            return s;
        }
    }
}

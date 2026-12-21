using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>工程1つの実行時の様子 (Tick が更新する。セーブしない)。表示とボトルネックの判定に使う。</summary>
    public sealed class LineStageStatus
    {
        /// <summary>実際に回った速さ (サイクル/秒、平滑化)。</summary>
        public double Flow;
        /// <summary>材料が足りずに待っていた割合 0..1 (平滑化)。</summary>
        public double Starved;
        /// <summary>置き場が満杯で止まっていた割合 0..1 (平滑化)。</summary>
        public double Blocked;
        /// <summary>
        /// 「完成まで」の見込みに使う、ゆっくりならした速さ (サイクル/秒。Issue #166)。Flow は 0.5 秒ほどでならすので、
        /// 障害や災害・品の効き目で見込みが跳ねる。こちらは LineSim.EtaSmoothingSeconds ほどでならす。
        /// </summary>
        public double EtaFlow;
    }

    /// <summary>
    /// 新核のゲーム全体の状態。UnityEngine に依存しない。保存は LineSave (旧核のセーブとは別のファイル)。
    /// 工程・置き場の Id は工場の表 (Layout) の文字列。
    /// </summary>
    public sealed class LineState
    {
        /// <summary>惑星番号。工場の表と、1工程の台数の上限が惑星ごとに決まる。</summary>
        public int Planet;
        /// <summary>この惑星の工場の表 (セーブしない。惑星番号から決まる。試算・テストでは見本の表も使える)。</summary>
        [NonSerialized] public LineLayout Layout = LineLayouts.Iron;
        /// <summary>設備を置く盤 (Issue #280。置いてある設備の位置と向き・使えないマス。Units の台はすべてここに置いてある)。セーブはまだしない (#289)。</summary>
        [NonSerialized] public LineBoard Board = new LineBoard();
        /// <summary>設備のつながりの判定の結果 (Issue #281。盤や Units が変わったときだけ LineAdjacency が作り直す。セーブしない)。</summary>
        [NonSerialized] public LineAdjacencyMap AdjacencyCache;
        /// <summary>
        /// 試算・照合用: 盤の位置を見ず、Units にある設備は全部つながっている (稼働する) ものとして数える (Issue #281)。
        /// Tools/line_sim.py の遊び手は「最適に置く」前提で台数だけを数えるので、その照合 (LineParityTests) と、位置と関係ない計算の試験が使う。
        /// 遊ぶときは false のまま (セーブしない)。
        /// </summary>
        [NonSerialized] public bool AssumeConnected;
        /// <summary>手持ち: 買ったあとの置き待ちの設備 (盤に置くまで動かない。Units には入らない。Issue #280)。外した設備もここへ戻る。セーブはまだしない (#289)。</summary>
        [NonSerialized] public List<LineEquipment> Hand = new List<LineEquipment>();
        /// <summary>
        /// 買う・もらう設備の形を決め打ちにする (試験・照合用。null なら <see cref="LineBoardOps.ShapeFor"/> の擬似乱数)。
        /// マージは同じ形どうしだけなので、形がばらばらだと試験の手順どおりにマージできない。セーブしない。
        /// </summary>
        [NonSerialized] public LineShape? ShapeOverride;
        /// <summary>
        /// 最初の案内 (Issue #294) のショップが開いているあいだだけ、買う設備の形を盤にある案内の設備と同じ形にそろえる (仮。docs/shared-decisions.md「パズル配置式」(i))。
        /// なぜ: マージは同じ形どうしだけなので、ランダムな形のカードを買うと案内の「同じ形の 2 台」で詰まるため。
        /// ショップが閉じていれば効かない (LineGen.ShapeAt が見る)。LineTutorial.OpenShop が入れ、ShopClosed が消す。セーブしない。
        /// </summary>
        [NonSerialized] public LineShape? TutorialShape;
        /// <summary>工程ごとの設備 (段位のリスト。段位1が買ったまま、マージで1つ上がる)。盤に置いてある台だけ (手持ちは Hand)。</summary>
        public Dictionary<string, List<int>> Units = new Dictionary<string, List<int>>();
        /// <summary>工程ごとに買った台数 (値段の伸びに使う。マージで減らない)。</summary>
        public Dictionary<string, int> Bought = new Dictionary<string, int>();
        /// <summary>工程の間の置き場 (物の Id → 個数)。</summary>
        public Dictionary<string, double> Buffer = new Dictionary<string, double>();
        public double Credits;
        /// <summary>出荷した出荷品の数 (船の完成度の分子)。</summary>
        public double Shipped;
        /// <summary>出荷で得たクレジットの合計。</summary>
        public double Earned;
        /// <summary>スキルツリー (ノードの Id → 段)。</summary>
        public Dictionary<string, int> Tree = new Dictionary<string, int>();
        /// <summary>遊んだ秒数 (Tick で進めた秒数)。</summary>
        public double PlaySeconds;
        /// <summary>マージした回数 (表示と確かめ用)。</summary>
        public int Merges;

        /// <summary>この惑星に着いたときの工場 (前の惑星から持ってきたもの)。(変更前: 酸素切れのやり直しでこれに戻した。今は戻さない)。惑星0 の始めは null。</summary>
        public LineCarry Landing;

        // ---- 脱出しても引き継ぐもの (Issue #76。LineEscape) ----
        /// <summary>持っている開拓データ (脱出でもらう。開拓ツリーで使う予定)。</summary>
        public double Frontier;
        /// <summary>これまでにもらった開拓データの合計 (記録)。</summary>
        public double FrontierEarned;
        /// <summary>脱出した回数 (記録)。</summary>
        public int Escapes;
        /// <summary>前の惑星までに遊んだ秒数の合計 (記録。今の惑星の分は PlaySeconds)。</summary>
        public double PastPlaySeconds;
        /// <summary>前の惑星までに出荷した数の合計 (記録。今の惑星の分は Shipped)。</summary>
        public double PastShipped;
        /// <summary>開拓ツリー (ノードの Id → 段。Issue #77。LineFrontier)。</summary>
        public Dictionary<string, int> FrontierTree = new Dictionary<string, int>();
        /// <summary>残りの酸素 (秒。Issue #80)。惑星に着くたびに LineOxygen.Full。</summary>
        public double OxygenLeft = LineOxygen.Full;
        /// <summary>船が完成したときの酸素の残り (秒)。まだ完成していない・古いセーブは -1。実績「ぎりぎりの脱出」はこれで見る (Issue #185)。</summary>
        public double CompleteOxygen = -1;
        /// <summary>この惑星で作った最高の段位 (開拓データの「最高のマージ」)。</summary>
        public int BestTier = 1;
        /// <summary>酸素切れでやり直した回数 (記録)。</summary>
        public int Retries;
        /// <summary>
        /// 自動マージを入れているか (Issue #198)。最初は切 (false)。ボタンで入にでき、惑星をまたいで引き継ぐ。
        /// (変更前は入が既定で、切った状態を AutoMergeOff = true で持っていた。まだ出していないので移行はなし)
        /// </summary>
        public bool AutoMergeOn;

        // ---- ラウンドごとのショップ (Issue #84 / #89。LineStore。次がいつかは酸素の残りで決まる) ----
        /// <summary>この惑星で開いたショップの回数 (= 済んだラウンドの区切り。カードの引きにも使う)。</summary>
        public int ShopVisits;
        /// <summary>いま開いているショップで入れ替えた回数。</summary>
        public int Rerolls;
        /// <summary>いま開いているショップのカード (空なら閉じている)。</summary>
        public List<LineOffer> Offers = new List<LineOffer>();

        // ---- レア設備の図鑑 (Issue #88。LineCodex。脱出・やり直しでも消えない) ----
        /// <summary>埋まった図鑑の枠 ("Miner:1" のように 設備の種類:レア度)。</summary>
        public HashSet<string> Codex = new HashSet<string>();

        // ---- 消費アイテムと交易UFO (Issue #81。LineItems / LineUfo) ----
        /// <summary>持っている消費アイテム (品の Id → 数)。脱出で次の惑星へ持っていく。</summary>
        public Dictionary<string, int> Items = new Dictionary<string, int>();
        /// <summary>しばらく効く品の残り秒数 (品の Id → 秒)。</summary>
        public Dictionary<string, double> Boosts = new Dictionary<string, double>();
        /// <summary>交易UFOが来る酸素の残り (秒)。この惑星に来ないなら -1。</summary>
        public double UfoAt = -1;
        public LineUfoState UfoState;
        /// <summary>交易の画面を開いているか (開いている間は工場も酸素も止まる)。</summary>
        public bool UfoTrading;
        /// <summary>この惑星の交易UFOで買った品。</summary>
        public HashSet<string> UfoSold = new HashSet<string>();

        // ---- 天気と障害 (Issue #82 / #83。LineEvents) ----
        /// <summary>最後に知らせた天気の区間の番号。</summary>
        public int WeatherSeen;
        /// <summary>案内で見せる見本の天気 (Clear なら無し。セーブしない・写さない。LineTutorial.ShowWeather)。</summary>
        public LineWeather WeatherSample;
        /// <summary>障害の起きている工程 (無ければ null)・種類・自然に直るまでの秒数。</summary>
        public string FaultStage;
        public LineFaultKind FaultKind;
        public double FaultLeft;
        /// <summary>次の障害が起きる酸素の残り (秒。起きなければ -1)・この惑星で起きた数。</summary>
        public double FaultNextAt = -1;
        public int FaultCount;

        // ---- 速さの段位とフルライン (Issue #129。LineRank。惑星ごと) ----
        /// <summary>この惑星で工場が動き出したときのラインの速さ (出荷品/秒。0 ならまだ覚えていない)。</summary>
        public double RankBase;
        /// <summary>この惑星で届いた一番上の段位 (LineRank.Ranks の番号)。</summary>
        public int RankBest;
        /// <summary>全工程が材料待ちなしで続いた秒数・フルラインのごほうびの残り秒数・この惑星でフルラインになった回数。</summary>
        public double FullCalm;
        public double FullLeft;
        public int FullCount;

        // ---- 着陸プロトコル (Issue #132。LineProtocols。ランが終わるまで持っている) ----
        /// <summary>持っているプロトコル (Id → 段 1〜3)。</summary>
        public Dictionary<string, int> Protocols = new Dictionary<string, int>();
        /// <summary>手に入れた順 (表示の並び)。</summary>
        public List<string> ProtocolOrder = new List<string>();
        /// <summary>いま選んでいるカード (空なら選んでいない)。</summary>
        public List<string> ProtocolOffer = new List<string>();
        /// <summary>このランの引きの種 (はじめからで決める)。</summary>
        public int RunSeed;
        /// <summary>段位の追い風の残り秒数 (惑星ごと)。</summary>
        public double TailwindLeft;

        // ---- 施設ブースト (LineFacilityBoost) ----
        /// <summary>挑戦したラウンドの印 (ショップを開いた回数 + 1。0 ならまだ)。</summary>
        public int BoostRoundUsed;
        /// <summary>前に出たミニゲーム (同じものを続けて出さない)。</summary>
        public string BoostLastGame;
        /// <summary>挑戦中の設備 (ミニゲームの結果を待っている)。盤の設備の Id (LinePiece.Id。Issue #292。変更前は工程と設備の値)。</summary>
        public string BoostPickStage;
        public int BoostPickPieceId;
        /// <summary>
        /// ブーストしている設備 (盤の設備の Id と、その工程) と残り秒数 (Issue #292。変更前は工程と設備の値)。
        /// Id は動かす・回す・マージ・強化でも変わらないので、ブーストは対象の設備について行く。盤から外れた設備の Id は Tick で終わる。
        /// </summary>
        public string BoostStage;
        public int BoostPieceId;
        public double BoostLeft;

        // ---- 実績 (LineAchievements) ----
        /// <summary>達成した実績の Id。</summary>
        public HashSet<string> Achievements = new HashSet<string>();
        /// <summary>前の惑星・前のやり直しまでのマージ回数の合計 (記録。今の分は Merges)。</summary>
        public int PastMerges;
        /// <summary>この惑星で酸素切れでやり直した回数 (脱出で 0 に戻る)。やり直しは Issue #225 で無くしたので、今は増えない (古いセーブとの互換のため残す)。</summary>
        public int PlanetRetries;
        /// <summary>いちばん遠くまで行った惑星 (記録。ランが終わっても残る。いまの惑星は入っていないこともある: <see cref="LineRun.Farthest"/>)。</summary>
        public int BestPlanet;
        /// <summary>設定の「いまのランをやめる」で終えた (タイトルは「発進」を出し、入るとき <see cref="LineRun.Abandon"/> で新しいランにする)。</summary>
        public bool RunOver;

        // ---- 特殊イベント (LineSpecial。Issue #94〜#117) ----
        /// <summary>いま来ている特殊イベントの Id (段階が None なら終わったもの)。</summary>
        public string SpecialId;
        public LineSpecialPhase SpecialPhase;
        /// <summary>いまの段階の残り秒 (遊んでいる間だけ減る)。</summary>
        public double SpecialLeft;
        /// <summary>次の特殊イベントが来る酸素の残り (-1 なら来ない)。</summary>
        public double SpecialNextAt = -1;
        /// <summary>この惑星で来た回数。</summary>
        public int SpecialCount;
        /// <summary>イベントごとの数 (クジラの泡の数・停電の予備電源 0..1・賭けの当たりなど)。</summary>
        public double SpecialScore;
        /// <summary>イベントでもらった Cr の合計 (クジラ)。</summary>
        public double SpecialTotal;
        /// <summary>終わったイベントの結果の文 (画面のお知らせ用。セーブしない)。</summary>
        [NonSerialized] public string LastResult;
        /// <summary>この店で買った品 (セーブしない)。</summary>
        [NonSerialized] public HashSet<string> SpecialSold = new HashSet<string>();
        /// <summary>レア設備ショップの品 (開いたときに並べる。セーブしない)。</summary>
        [NonSerialized] public List<LineSpecialGood> RareGoods = new List<LineSpecialGood>();
        /// <summary>オーロラの重なり (このランが終わるまで。脱出で持っていき、酸素切れで消える)。</summary>
        public int Aurora;
        /// <summary>次のスキルショップのカードの増減 (信号の解読 +2・借りた酸素 −2)。開いたら ShopCardsNow へ移す。</summary>
        public int ShopCardBonus;
        /// <summary>開いているショップのカードの増減。</summary>
        public int ShopCardsNow;
        /// <summary>惑星の歌: 次のショップの設備カードが全部レア / 開いているショップがそう。</summary>
        public bool SongNext, SongNow;
        /// <summary>古代の信号塔 (1 惑星 1 回)。</summary>
        public bool TowerDone;
        public double TowerStart, TowerGoal;
        public int TowerTier;
        /// <summary>宇宙ゴミの数 (工程ごと。盤の使えないマス = LineBoardOps.DebrisTag と数を合わせる。Issue #280)。</summary>
        public Dictionary<string, int> Debris = new Dictionary<string, int>();
        /// <summary>闇市で買った品 (この惑星だけ)。置いた工程と、払った Cr の合計。</summary>
        public List<string> Black = new List<string>();
        public string BlackStage;
        public double BlackPaid;

        // ---- キャラクターの能力 (Issue #350。LineAbilities。選び方・セーブは別 Issue (#329 など) なのでセーブしない) ----
        /// <summary>選んでいるキャラクターの Id (LineCharacters。null なら能力なし)。</summary>
        [NonSerialized] public string Character;
        /// <summary>この惑星で使った能力の回数 (2: 形を変える・20: 巻き戻し)。</summary>
        [NonSerialized] public int AbilityUsed;
        /// <summary>ミニゲームを失敗せずに成功した連続の数 (11)。</summary>
        [NonSerialized] public int MiniStreak;
        /// <summary>巻き戻し用の記録 (20。古い順。Clone には入れない)。</summary>
        [NonSerialized] public List<LineState> Snapshots = new List<LineState>();

        /// <summary>読み込んだセーブの保存時刻 (Unix 秒、無ければ 0)。セーブの一覧の日時に使う (留守中の進行は Issue #91 で無くした)。</summary>
        [NonSerialized] public long SavedUnix;

        [NonSerialized] public Dictionary<string, LineStageStatus> Status = new Dictionary<string, LineStageStatus>();

        /// <summary>新しいゲーム: 各工程に段位1の設備を1台ずつ (無料)。所持金 0。layout を省くと惑星番号の工場。</summary>
        public static LineState NewGame(int planet = 0, LineLayout layout = null)
        {
            var s = new LineState { Planet = Math.Max(0, planet) };
            s.Layout = layout ?? LineLayouts.ForPlanet(s.Planet);
            s.EnsureShape();
            foreach (var def in s.Layout.Stages) s.Units[def.Id].Add(1);
            LineBoardOps.Reconcile(s); // 最初の4台を盤に置く
            s.Credits = LineDefs.StartCredits; // 最初の案内で待たずに2台買える (Issue #72)
            LineUfo.Plan(s);
            LineEvents.Plan(s);
            LineSpecial.Plan(s);
            return s;
        }

        /// <summary>辞書に全工程・全置き場の入れ物があるようにする (読み込み直後にも呼ぶ)。</summary>
        public void EnsureShape()
        {
            Layout ??= LineLayouts.ForPlanet(Planet);
            foreach (var def in Layout.Stages)
            {
                if (!Units.ContainsKey(def.Id)) Units[def.Id] = new List<int>();
                if (!Bought.ContainsKey(def.Id)) Bought[def.Id] = 0;
                if (!Status.ContainsKey(def.Id)) Status[def.Id] = new LineStageStatus();
            }
            foreach (var r in Layout.BufferItems)
                if (!Buffer.ContainsKey(r)) Buffer[r] = 0;
        }

        public double Stock(string item) => item != null && Buffer.TryGetValue(item, out var v) ? v : 0;
        public double Stock(ResourceId item) => Stock(item.ToString());
        public int TreeLevel(string id) => Tree.TryGetValue(id, out var v) ? v : 0;

        /// <summary>船の目標の Cr (工場の表 × 2周目からの倍率 × 開拓ツリー。LineFrontier.ShipNeed)。</summary>
        public double ShipNeed => LineFrontier.ShipNeed(this);
        /// <summary>船の完成度 0..1。</summary>
        /// <summary>船の完成度 (その惑星で出荷して稼いだ額 ÷ 目標の Cr)。ショップで使っても減らない。</summary>
        public double Completion => Math.Min(1.0, Earned / ShipNeed);
        public bool ShipComplete => Earned >= ShipNeed - 1e-9;

        public LineState Clone()
        {
            var c = new LineState
            {
                Planet = Planet, Layout = Layout, Credits = Credits, Shipped = Shipped, Earned = Earned,
                PlaySeconds = PlaySeconds, Merges = Merges, SavedUnix = SavedUnix,
                Frontier = Frontier, FrontierEarned = FrontierEarned, Escapes = Escapes,
                PastPlaySeconds = PastPlaySeconds, PastShipped = PastShipped,
                OxygenLeft = OxygenLeft, CompleteOxygen = CompleteOxygen, BestTier = BestTier, Retries = Retries, AutoMergeOn = AutoMergeOn,
                ShopVisits = ShopVisits, Rerolls = Rerolls, Landing = Landing,
                UfoAt = UfoAt, UfoState = UfoState, UfoTrading = UfoTrading
            };
            foreach (var o in Offers) c.Offers.Add(o.Copy());
            c.Codex.UnionWith(Codex);
            c.UfoSold.UnionWith(UfoSold);
            c.WeatherSeen = WeatherSeen;
            c.FaultStage = FaultStage; c.FaultKind = FaultKind; c.FaultLeft = FaultLeft;
            c.FaultNextAt = FaultNextAt; c.FaultCount = FaultCount;
            c.RankBase = RankBase; c.RankBest = RankBest; c.FullCalm = FullCalm; c.FullLeft = FullLeft; c.FullCount = FullCount;
            c.RunSeed = RunSeed; c.TailwindLeft = TailwindLeft;
            c.BoostRoundUsed = BoostRoundUsed; c.BoostLastGame = BoostLastGame; c.BoostPickStage = BoostPickStage; c.BoostPickPieceId = BoostPickPieceId;
            c.BoostStage = BoostStage; c.BoostPieceId = BoostPieceId; c.BoostLeft = BoostLeft;
            c.Achievements.UnionWith(Achievements);
            c.PastMerges = PastMerges; c.PlanetRetries = PlanetRetries; c.BestPlanet = BestPlanet; c.RunOver = RunOver;
            c.SpecialId = SpecialId; c.SpecialPhase = SpecialPhase; c.SpecialLeft = SpecialLeft; c.SpecialNextAt = SpecialNextAt;
            c.SpecialCount = SpecialCount; c.SpecialScore = SpecialScore; c.SpecialTotal = SpecialTotal; c.LastResult = LastResult;
            c.Aurora = Aurora; c.ShopCardBonus = ShopCardBonus; c.ShopCardsNow = ShopCardsNow; c.SongNext = SongNext; c.SongNow = SongNow;
            c.TowerDone = TowerDone; c.TowerStart = TowerStart; c.TowerGoal = TowerGoal; c.TowerTier = TowerTier;
            foreach (var kv in Debris) c.Debris[kv.Key] = kv.Value;
            c.Black.AddRange(Black); c.BlackStage = BlackStage; c.BlackPaid = BlackPaid;
            c.SpecialSold.UnionWith(SpecialSold); c.RareGoods.AddRange(RareGoods);
            foreach (var kv in Protocols) c.Protocols[kv.Key] = kv.Value;
            c.ProtocolOrder.AddRange(ProtocolOrder);
            c.ProtocolOffer.AddRange(ProtocolOffer);
            foreach (var kv in Items) c.Items[kv.Key] = kv.Value;
            foreach (var kv in Boosts) c.Boosts[kv.Key] = kv.Value;
            foreach (var kv in Units) c.Units[kv.Key] = new List<int>(kv.Value);
            foreach (var kv in Bought) c.Bought[kv.Key] = kv.Value;
            foreach (var kv in Buffer) c.Buffer[kv.Key] = kv.Value;
            foreach (var kv in Tree) c.Tree[kv.Key] = kv.Value;
            foreach (var kv in FrontierTree) c.FrontierTree[kv.Key] = kv.Value;
            foreach (var kv in Status)
                c.Status[kv.Key] = new LineStageStatus { Flow = kv.Value.Flow, Starved = kv.Value.Starved, Blocked = kv.Value.Blocked, EtaFlow = kv.Value.EtaFlow };
            c.ShapeOverride = ShapeOverride;
            c.TutorialShape = TutorialShape;
            c.Character = Character; c.AbilityUsed = AbilityUsed; c.MiniStreak = MiniStreak;
            c.AssumeConnected = AssumeConnected;
            c.Board = Board.Clone();
            c.Hand.AddRange(Hand);
            c.EnsureShape();
            return c;
        }
    }
}

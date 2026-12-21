using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>施設ブーストのミニゲームの難しさ (1種類・1段階ぶん)。モック Tools/design-mock-facility-boost の表のまま (仮)。</summary>
    public sealed class LineBoostGameParams
    {
        public string Game;
        public int Level;
        /// <summary>制限時間 (秒)。</summary>
        public double Time;
        // ---- タイミング溶接 ----
        /// <summary>続けて成功する回数。</summary>
        public int Hits;
        /// <summary>緑の幅 (0..1)。</summary>
        public double Zone;
        /// <summary>印の速さ (1 で端から端まで 1 秒)。</summary>
        public double Speed;
        /// <summary>緑が動く。</summary>
        public bool Move;
        // ---- 配線つなぎ ----
        public int Pairs;
        /// <summary>右の端子が入れかわる間 (秒。0 なら入れかわらない)。</summary>
        public double Shuffle;
        // ---- 圧力調整 ----
        public int Bands;
        /// <summary>帯の幅 (0..1)。</summary>
        public double Width;
        /// <summary>押しているあいだ上がる速さ (1 で 0.45/秒)。</summary>
        public double Fill;
        /// <summary>針がゆれる。</summary>
        public bool Wobble;
        // ---- 順番起動 ----
        public int Steps;
        public int Keys;
        /// <summary>1つ光る間 (秒)。</summary>
        public double Flash;
        // ---- 部品えらび ----
        public int Need;
        /// <summary>ちがう部品の種類。</summary>
        public int Decoys;
    }

    /// <summary>
    /// 施設ブースト (モック Tools/design-mock-facility-boost。数値は仮)。
    /// - 1 ラウンド (酸素の 1 分。ショップとショップのあいだ) に 1 回だけ、設備を 1 台選んでミニゲームに挑戦できる。
    /// - クリアすると、その設備の速さ ×<see cref="Multiplier"/> (<see cref="Seconds"/> 秒。遊んだ秒数で減る)。失敗するとブーストなしで、そのラウンドのチャンスは終わり。
    /// - ミニゲームは 5 種類 (<see cref="Games"/>)。選んだ設備の種類で決まる (<see cref="GameFor"/>。Issue #188:
    ///   採掘機 = 鉱石えらび、精錬炉 = 炉の温度調整、加工機 = タイミング溶接、組立機 = 配線つなぎ、出荷ポート = 発送の手順)。
    ///   (変更前: 5 種からランダム。同じものが 2 回続かない) 難しさ Lv1〜5 は惑星で決まる (<see cref="LevelOf"/>)。
    /// - ブーストしている設備は盤の設備の Id (LinePiece.Id) で覚える (Issue #292。変更前は「工程・設備の値」で、同じ値の設備は見分けがつかなかった)。
    ///   動かす・回す・マージ (残る台) ・強化のあとも Id は変わらず同じ設備に効く。マージで消える台・強化の素材だった場合は残る台・強化した台に移る
    ///   (<see cref="Handover"/>)。盤から外れた (売る・手持ちへ戻す・ブラックホールに吸われる) ら終わる。外して置き直すと別の Id になるので終わる。
    /// - ブーストは 1 台だけ。次のラウンドで別の設備をブーストしたら、前のブーストは終わる。
    /// </summary>
    public static class LineFacilityBoost
    {
        public const double Multiplier = 3.0;
        public const double Seconds = 30;

        public const string Weld = "weld", Wire = "wire", Press = "press", Seq = "seq", Catch = "catch";
        public static readonly IReadOnlyList<string> Games = new[] { Weld, Wire, Press, Seq, Catch };

        public static bool IsGame(string id) => id == Weld || id == Wire || id == Press || id == Seq || id == Catch;

        /// <summary>ミニゲームの名前。設備に合わせた呼び名 (Issue #188。変更前 圧力調整・順番起動・部品えらび)。</summary>
        public static string GameName(string id) => id switch
        {
            Weld => "タイミング溶接",
            Wire => "配線つなぎ",
            Press => "炉の温度調整",
            Seq => "発送の手順",
            Catch => "鉱石えらび",
            _ => "",
        };

        public static string GameHowTo(string id) => id switch
        {
            Weld => "動く印が緑に入った瞬間に押す。はずすと最初から",
            Wire => "左と右の同じ色・形の端子をつなぐ",
            Press => "押しているあいだ炉の温度が上がる。帯の中で離す",
            Seq => "発送の手順が光る。光った順にスイッチを押す",
            Catch => "流れてくる石から、指定の鉱石だけ押す",
            _ => "",
        };

        /// <summary>
        /// 設備の種類に合ったミニゲーム (Issue #188)。採掘機は鉱石をえらび、精錬炉は温度を合わせ、加工機は溶接し、
        /// 組立機は配線し、出荷ポートは発送の手順を踏む。
        /// </summary>
        public static string GameFor(FacilityKind kind) => kind switch
        {
            FacilityKind.Miner => Catch,
            FacilityKind.Smelter => Press,
            FacilityKind.Processor => Weld,
            FacilityKind.Assembler => Wire,
            FacilityKind.Port => Seq,
            _ => Weld,
        };

        /// <summary>この工程の設備で出るミニゲーム (工程が無ければ null)。</summary>
        public static string GameForStage(LineState s, string stage)
        {
            var def = s?.Layout?.Get(stage);
            return def == null ? null : GameFor(LineScreen.Machine(def));
        }

        /// <summary>難しさ (惑星 0・1 = Lv1、2・3 = Lv2、4・5 = Lv3、6・7 = Lv4、8〜 = Lv5)。</summary>
        public static int LevelOf(int planet) => Math.Max(1, Math.Min(5, planet / 2 + 1));
        public static int Level(LineState s) => s == null ? 1 : LevelOf(s.Planet);

        // 表 (Lv1..5)。Issue #188「簡単すぎる」で全体に難しくした (変更前の値をコメントに残す。仮の値)。
        // 目安: 前の Lv2〜3 くらいを Lv1 にし、上の段はさらに締める。
        private static readonly int[] WeldHits = { 2, 3, 3, 4, 4 };                         // (変更前 1, 2, 2, 3, 3)
        private static readonly double[] WeldZone = { 0.16, 0.12, 0.10, 0.08, 0.06 };      // (変更前 0.30, 0.20, 0.14, 0.10, 0.07)
        private static readonly double[] WeldSpeed = { 0.9, 1.1, 1.3, 1.6, 1.9 };          // (変更前 0.6, 0.8, 1.0, 1.3, 1.6)
        private static readonly double[] WeldTime = { 6, 7, 7, 7, 7 };                     // (変更前 6, 6, 6, 7, 7)
        /// <summary>タイミング溶接で緑が動く Lv (変更前 Lv4 から)。</summary>
        private const int WeldMoveFrom = 3;
        private static readonly int[] WirePairs = { 4, 5, 6, 6, 7 };                       // (変更前 3, 4, 5, 5, 6)
        private static readonly double[] WireTime = { 7, 7, 7, 7, 7 };                     // (変更前 8, 8, 8, 7, 7)
        private static readonly double[] WireShuffle = { 0, 4, 3, 2.5, 2 };                // (変更前 0, 0, 0, 3, 2)
        private static readonly int[] PressBands = { 2, 2, 3, 3, 4 };                      // (変更前 1, 2, 2, 3, 3)
        private static readonly double[] PressWidth = { 0.14, 0.11, 0.09, 0.08, 0.06 };    // (変更前 0.22, 0.16, 0.12, 0.10, 0.08)
        private static readonly double[] PressFill = { 1.3, 1.5, 1.7, 1.9, 2.2 };          // (変更前 1.0, 1.2, 1.4, 1.6, 1.9)
        private static readonly double[] PressTime = { 7, 7, 8, 8, 9 };                    // (変更前 8, 8, 8, 9, 9)
        /// <summary>炉の温度調整で針がゆれる Lv (変更前 Lv3 から)。</summary>
        private const int PressWobbleFrom = 2;
        private static readonly int[] SeqSteps = { 4, 5, 6, 7, 8 };                        // (変更前 3, 4, 5, 6, 7)
        private static readonly int[] SeqKeys = { 6, 6, 9, 9, 9 };                         // (変更前 4, 4, 6, 9, 9。画面は 4・6・9 個の並びだけ)
        private static readonly double[] SeqFlash = { 0.5, 0.45, 0.4, 0.35, 0.3 };         // (変更前 0.6, 0.55, 0.5, 0.42, 0.35)
        private static readonly double[] SeqTime = { 6, 7, 7, 8, 8 };                      // (変更前 6, 6, 7, 8, 8)
        private static readonly int[] CatchNeed = { 7, 8, 9, 10, 12 };                     // (変更前 5, 6, 7, 8, 10)
        private static readonly double[] CatchSpeed = { 1.3, 1.5, 1.8, 2.1, 2.5 };         // (変更前 1.0, 1.2, 1.5, 1.8, 2.2)
        private static readonly int[] CatchDecoys = { 2, 2, 3, 3, 3 };                     // (変更前 1, 1, 2, 2, 3。画面の石は 4 種なので 3 まで)
        private static readonly double[] CatchTime = { 8, 8, 8, 9, 9 };                    // (変更前 8, 8, 8, 8, 9)

        /// <summary>ミニゲームの難しさの数値。</summary>
        public static LineBoostGameParams ParamsOf(string game, int level)
        {
            int i = Math.Max(1, Math.Min(5, level)) - 1;
            var p = new LineBoostGameParams { Game = game, Level = i + 1 };
            switch (game)
            {
                case Weld: p.Hits = WeldHits[i]; p.Zone = WeldZone[i]; p.Speed = WeldSpeed[i]; p.Move = i + 1 >= WeldMoveFrom; p.Time = WeldTime[i]; break;
                case Wire: p.Pairs = WirePairs[i]; p.Time = WireTime[i]; p.Shuffle = WireShuffle[i]; break;
                case Press: p.Bands = PressBands[i]; p.Width = PressWidth[i]; p.Fill = PressFill[i]; p.Wobble = i + 1 >= PressWobbleFrom; p.Time = PressTime[i]; break;
                case Seq: p.Steps = SeqSteps[i]; p.Keys = SeqKeys[i]; p.Flash = SeqFlash[i]; p.Time = SeqTime[i]; break;
                case Catch: p.Need = CatchNeed[i]; p.Speed = CatchSpeed[i]; p.Decoys = CatchDecoys[i]; p.Time = CatchTime[i]; break;
                default: return null;
            }
            return p;
        }

        /// <summary>難しさの短い説明 (挑戦する前の画面・ミニゲームの下)。</summary>
        public static string ParamsText(LineBoostGameParams p)
        {
            if (p == null) return "";
            switch (p.Game)
            {
                case Weld: return $"緑 {p.Zone * 100:0}%　{p.Hits} 回連続で成功" + (p.Move ? "　緑が動く" : "");
                case Wire: return $"{p.Pairs} 組つなぐ" + (p.Shuffle > 0 ? $"　右が {p.Shuffle:0} 秒ごとに入れかわる" : "") + "　まちがえると −1 秒";
                case Press: return $"温度の帯 {p.Bands} つを順に　幅 {p.Width * 100:0}%" + (p.Wobble ? "　針がゆれる" : "") + "　(押しっぱなしで上がる)";
                case Seq: return $"{p.Steps} 手を覚えて押す　スイッチ {p.Keys}　まちがえると失敗";
                case Catch: return $"指定の鉱石を {p.Need} 個　ちがう石を押すと −1 秒";
                default: return "";
            }
        }

        // ================= ラウンド =================

        /// <summary>このラウンドの印 (ショップを開いた回数 + 1。ショップのたびに次のラウンド)。</summary>
        private static int RoundMark(LineState s) => s.ShopVisits + 1;

        /// <summary>このラウンドでもう挑戦したか。</summary>
        public static bool UsedThisRound(LineState s) => s != null && s.BoostRoundUsed == RoundMark(s);

        /// <summary>いま挑戦できるか (このラウンドでまだ挑戦していない・船が未完成・酸素がある)。</summary>
        public static bool CanStart(LineState s)
            => s != null && !UsedThisRound(s) && !s.ShipComplete && s.OxygenLeft > 0 && !LineStore.IsOpen(s);

        /// <summary>
        /// 工程の設備の並び (LineState.Units の位置 index) に対応する盤の設備の Id (無ければ 0)。画面が「並びの位置」で台を選ぶときの入口。
        /// 同じ値の設備が複数あるときは、稼働している台を先に数える (ActiveFlags が前から順に稼働を割り当てるのと同じ扱い)。
        /// </summary>
        public static int PieceIdAt(LineState s, string stage, int index)
        {
            if (s?.Layout == null || stage == null || !s.Units.TryGetValue(stage, out var units) || index < 0 || index >= units.Count) return 0;
            var def = s.Layout.Get(stage);
            if (def == null) return 0;
            LineBoardOps.Reconcile(s);
            int value = units[index], nth = 0;
            for (int i = 0; i < index; i++) if (units[i] == value) nth++;
            var same = new List<LinePiece>();
            foreach (var p in s.Board.Pieces) if (p.Equipment.Kind == def.Kind && p.Equipment.Unit == value && LineAdjacency.IsActive(s, p)) same.Add(p); // 稼働している台が先
            foreach (var p in s.Board.Pieces) if (p.Equipment.Kind == def.Kind && p.Equipment.Unit == value && !LineAdjacency.IsActive(s, p)) same.Add(p);
            return nth < same.Count ? same[nth].Id : 0;
        }

        /// <summary>この設備 (盤の設備の Id) を選べるか。つながっていない (稼働していない) 設備は選べない: ブーストは稼働している設備にしか効かない (Issue #281)。</summary>
        public static bool CanPick(LineState s, int pieceId)
        {
            if (!CanStart(s) || pieceId <= 0) return false;
            var piece = s.Board.Find(pieceId);
            return piece != null && LineAdjacency.IsActive(s, piece);
        }

        /// <summary>この設備を選べるか (工程の設備の並びの位置で指す入口。<see cref="PieceIdAt"/> で Id にして調べる)。</summary>
        public static bool CanPick(LineState s, string stage, int index) => CanPick(s, PieceIdAt(s, stage, index));

        /// <summary>挑戦を始める (ミニゲームを始めたところで、このラウンドのチャンスを使う)。出たミニゲームを返す (選べなければ null)。</summary>
        public static string Begin(LineState s, int pieceId)
        {
            if (!CanPick(s, pieceId)) return null;
            var piece = s.Board.Find(pieceId);
            string stage = StageOf(s, piece);
            if (stage == null) return null;
            string game = GameForStage(s, stage) ?? Weld; // 設備に合ったミニゲーム (Issue #188)
            s.BoostRoundUsed = RoundMark(s);
            s.BoostLastGame = game;
            s.BoostPickStage = stage;
            s.BoostPickPieceId = pieceId;
            return game;
        }

        public static string Begin(LineState s, string stage, int index) => Begin(s, PieceIdAt(s, stage, index));

        private static string StageOf(LineState s, LinePiece piece)
        {
            if (s?.Layout == null || piece == null) return null;
            foreach (var def in s.Layout.Stages) if (def.Kind == piece.Equipment.Kind) return def.Id;
            return null;
        }

        /// <summary>ミニゲームの結果。クリアなら選んだ設備を ×3 にする (前のブーストは終わる)。</summary>
        public static bool Finish(LineState s, bool cleared)
        {
            if (s == null || s.BoostPickStage == null) return false;
            LineAbilities.OnMinigame(s, cleared); // キャラクターの能力 11
            string stage = s.BoostPickStage;
            int id = s.BoostPickPieceId;
            s.BoostPickStage = null;
            s.BoostPickPieceId = 0;
            // ミニゲーム中に外された (売った・手持ちへ戻した・ブラックホールに吸われた)・つながりが切れた設備には効かない (Issue #281)
            var piece = s.Board.Find(id);
            if (!cleared || piece == null || !LineAdjacency.IsActive(s, piece)) return false;
            s.BoostStage = stage;
            s.BoostPieceId = id;
            s.BoostLeft = Seconds;
            return true;
        }

        // ================= 効き目 =================

        /// <summary>ブーストが効いているか。</summary>
        public static bool Active(LineState s) => s != null && s.BoostLeft > 0 && s.BoostStage != null && s.BoostPieceId > 0;

        /// <summary>ブーストしている設備の並びの位置 (工程の設備の並び。効いていなければ -1)。</summary>
        public static int ActiveIndex(LineState s, string stage)
        {
            if (!Active(s) || stage != s.BoostStage || !s.Units.TryGetValue(stage, out var units)) return -1;
            var piece = s.Board.Find(s.BoostPieceId);
            return piece == null ? -1 : units.IndexOf(piece.Equipment.Unit);
        }

        /// <summary>遊んだ秒数ぶん減らす (LineSim.Tick)。対象の設備が盤から無くなっていたら (売った・外した・吸われた) 終わる。</summary>
        public static void Tick(LineState s, double dt)
        {
            if (s == null || s.BoostLeft <= 0) return;
            s.BoostLeft = Math.Max(0, s.BoostLeft - dt);
            if (s.BoostLeft <= 1e-9 || s.BoostStage == null || s.Board.Find(s.BoostPieceId) == null)
                Clear(s);
        }

        /// <summary>
        /// 設備 pieceId が盤から消えるとき、ブーストを引き継ぐ設備 (マージで消える台 → 残る台、強化の素材 → 強化した台)。
        /// 対象でなければ何もしない。残る台の Id が変わらないので、動かす・回す・マージのあとも同じ設備に効き続ける (Issue #292)。
        /// </summary>
        public static void Handover(LineState s, int fromPieceId, int toPieceId)
        {
            if (Active(s) && s.BoostPieceId == fromPieceId && toPieceId > 0) s.BoostPieceId = toPieceId;
        }

        public static void Clear(LineState s)
        {
            s.BoostStage = null;
            s.BoostPieceId = 0;
            s.BoostLeft = 0;
        }
    }
}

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
    /// - ミニゲームは 5 種類 (<see cref="Games"/>)。どれが出るかは毎回ランダム (同じものが 2 回続かない)。難しさ Lv1〜5 は惑星で決まる (<see cref="LevelOf"/>)。
    /// - ブーストしている設備は「工程・設備の値 (LineUnit)」で覚える。同じ値の設備が何台あっても、効くのは 1 台ぶんだけ。
    ///   その値の設備をマージしたら、できた 1 台に移る。設備が無くなったら終わる。
    /// - ブーストは 1 台だけ。次のラウンドで別の設備をブーストしたら、前のブーストは終わる。
    /// </summary>
    public static class LineFacilityBoost
    {
        public const double Multiplier = 3.0;
        public const double Seconds = 30;

        public const string Weld = "weld", Wire = "wire", Press = "press", Seq = "seq", Catch = "catch";
        public static readonly IReadOnlyList<string> Games = new[] { Weld, Wire, Press, Seq, Catch };

        public static bool IsGame(string id) => id == Weld || id == Wire || id == Press || id == Seq || id == Catch;

        public static string GameName(string id) => id switch
        {
            Weld => "タイミング溶接",
            Wire => "配線つなぎ",
            Press => "圧力調整",
            Seq => "順番起動",
            Catch => "部品えらび",
            _ => "",
        };

        public static string GameHowTo(string id) => id switch
        {
            Weld => "動く印が緑に入った瞬間に押す",
            Wire => "左と右の同じ色・形の端子をつなぐ",
            Press => "押しているあいだ圧力が上がる。帯の中で離す",
            Seq => "光った順にスイッチを押す",
            Catch => "流れてくる部品から、指定の部品だけ押す",
            _ => "",
        };

        /// <summary>難しさ (惑星 0・1 = Lv1、2・3 = Lv2、4・5 = Lv3、6・7 = Lv4、8〜 = Lv5)。</summary>
        public static int LevelOf(int planet) => Math.Max(1, Math.Min(5, planet / 2 + 1));
        public static int Level(LineState s) => s == null ? 1 : LevelOf(s.Planet);

        // 表 (Lv1..5)
        private static readonly int[] WeldHits = { 1, 2, 2, 3, 3 };
        private static readonly double[] WeldZone = { 0.30, 0.20, 0.14, 0.10, 0.07 };
        private static readonly double[] WeldSpeed = { 0.6, 0.8, 1.0, 1.3, 1.6 };
        private static readonly double[] WeldTime = { 6, 6, 6, 7, 7 };
        private static readonly int[] WirePairs = { 3, 4, 5, 5, 6 };
        private static readonly double[] WireTime = { 8, 8, 8, 7, 7 };
        private static readonly double[] WireShuffle = { 0, 0, 0, 3, 2 };
        private static readonly int[] PressBands = { 1, 2, 2, 3, 3 };
        private static readonly double[] PressWidth = { 0.22, 0.16, 0.12, 0.10, 0.08 };
        private static readonly double[] PressFill = { 1.0, 1.2, 1.4, 1.6, 1.9 };
        private static readonly double[] PressTime = { 8, 8, 8, 9, 9 };
        private static readonly int[] SeqSteps = { 3, 4, 5, 6, 7 };
        private static readonly int[] SeqKeys = { 4, 4, 6, 9, 9 };
        private static readonly double[] SeqFlash = { 0.6, 0.55, 0.5, 0.42, 0.35 };
        private static readonly double[] SeqTime = { 6, 6, 7, 8, 8 };
        private static readonly int[] CatchNeed = { 5, 6, 7, 8, 10 };
        private static readonly double[] CatchSpeed = { 1.0, 1.2, 1.5, 1.8, 2.2 };
        private static readonly int[] CatchDecoys = { 1, 1, 2, 2, 3 };
        private static readonly double[] CatchTime = { 8, 8, 8, 8, 9 };

        /// <summary>ミニゲームの難しさの数値。</summary>
        public static LineBoostGameParams ParamsOf(string game, int level)
        {
            int i = Math.Max(1, Math.Min(5, level)) - 1;
            var p = new LineBoostGameParams { Game = game, Level = i + 1 };
            switch (game)
            {
                case Weld: p.Hits = WeldHits[i]; p.Zone = WeldZone[i]; p.Speed = WeldSpeed[i]; p.Move = i >= 3; p.Time = WeldTime[i]; break;
                case Wire: p.Pairs = WirePairs[i]; p.Time = WireTime[i]; p.Shuffle = WireShuffle[i]; break;
                case Press: p.Bands = PressBands[i]; p.Width = PressWidth[i]; p.Fill = PressFill[i]; p.Wobble = i >= 2; p.Time = PressTime[i]; break;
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
                case Press: return $"帯 {p.Bands} つを順に　幅 {p.Width * 100:0}%" + (p.Wobble ? "　針がゆれる" : "") + "　(押しっぱなしで上がる)";
                case Seq: return $"{p.Steps} 手を覚えて押す　スイッチ {p.Keys}";
                case Catch: return $"指定の部品を {p.Need} 個　ちがう部品を押すと −1 秒";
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

        /// <summary>この設備を選べるか。</summary>
        public static bool CanPick(LineState s, string stage, int index)
            => CanStart(s) && stage != null && s.Units.TryGetValue(stage, out var units) && index >= 0 && index < units.Count;

        /// <summary>次に出るミニゲーム (惑星・ラウンド・やり直し・ランの種で決まる。前と同じものは出ない)。</summary>
        public static string NextGame(LineState s)
        {
            if (s == null) return Games[0];
            int seed;
            unchecked { seed = (((19349663 * 31 + s.RunSeed) * 31 + s.Planet) * 31 + s.ShopVisits) * 31 + s.Retries * 7 + s.PlanetRetries; }
            var rng = new Random(seed);
            var pool = new List<string>();
            foreach (var g in Games) if (g != s.BoostLastGame) pool.Add(g);
            return pool[rng.Next(pool.Count)];
        }

        /// <summary>挑戦を始める (ミニゲームを始めたところで、このラウンドのチャンスを使う)。出たミニゲームを返す (選べなければ null)。</summary>
        public static string Begin(LineState s, string stage, int index)
        {
            if (!CanPick(s, stage, index)) return null;
            string game = NextGame(s);
            s.BoostRoundUsed = RoundMark(s);
            s.BoostLastGame = game;
            s.BoostPickStage = stage;
            s.BoostPickUnit = s.Units[stage][index];
            return game;
        }

        /// <summary>ミニゲームの結果。クリアなら選んだ設備を ×3 にする (前のブーストは終わる)。</summary>
        public static bool Finish(LineState s, bool cleared)
        {
            if (s == null || s.BoostPickStage == null) return false;
            string stage = s.BoostPickStage;
            int unit = s.BoostPickUnit;
            s.BoostPickStage = null;
            s.BoostPickUnit = 0;
            if (!cleared || !s.Units.TryGetValue(stage, out var units) || !units.Contains(unit)) return false;
            s.BoostStage = stage;
            s.BoostUnit = unit;
            s.BoostLeft = Seconds;
            return true;
        }

        // ================= 効き目 =================

        /// <summary>ブーストが効いているか。</summary>
        public static bool Active(LineState s) => s != null && s.BoostLeft > 0 && s.BoostStage != null;

        /// <summary>ブーストしている設備の並びの位置 (工程の設備の並び。効いていなければ -1)。</summary>
        public static int ActiveIndex(LineState s, string stage)
        {
            if (!Active(s) || stage != s.BoostStage || !s.Units.TryGetValue(stage, out var units)) return -1;
            return units.IndexOf(s.BoostUnit);
        }

        /// <summary>遊んだ秒数ぶん減らす (LineSim.Tick)。設備が無くなっていたら終わる。</summary>
        public static void Tick(LineState s, double dt)
        {
            if (s == null || s.BoostLeft <= 0) return;
            s.BoostLeft = Math.Max(0, s.BoostLeft - dt);
            if (s.BoostLeft <= 1e-9 || s.BoostStage == null || !s.Units.TryGetValue(s.BoostStage, out var units) || !units.Contains(s.BoostUnit))
                Clear(s);
        }

        /// <summary>マージしたとき (LineShop.TryMerge): ブーストしている値の設備を合わせたら、できた 1 台に移す。</summary>
        public static void OnMerge(LineState s, string stage, int a, int b, int made)
        {
            if (!Active(s) || stage != s.BoostStage) return;
            if (a != s.BoostUnit && b != s.BoostUnit) return;
            // 同じ段位・レア度の設備が残っていれば、そちらが続けてブーストされている (見分けがつかないため)
            if (s.Units.TryGetValue(stage, out var units) && units.Contains(s.BoostUnit) && made != s.BoostUnit) return;
            s.BoostUnit = made;
        }

        public static void Clear(LineState s)
        {
            s.BoostStage = null;
            s.BoostUnit = 0;
            s.BoostLeft = 0;
        }
    }
}

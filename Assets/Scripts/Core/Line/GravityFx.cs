using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>重力異常の演出の段階 (画面だけの区分。Core の <see cref="LineSpecialPhase"/> は変えない)。</summary>
    public enum GravityFxStage
    {
        /// <summary>演出なし。</summary>
        None,
        /// <summary>前兆 (今の前ぶれ <c>Notice</c> の 5 秒に重ねる。新しい段階は足さない)。</summary>
        Omen,
        /// <summary>来た → 効いている → 終わり (今の <c>Active</c> の 30 秒)。</summary>
        Active,
    }

    /// <summary>動かす部品の種類 (幅と傾きが違う)。</summary>
    public enum GravityPartKind
    {
        /// <summary>盤の設備ブロック (7)。</summary>
        Block,
        /// <summary>ブロックどうしの橋。</summary>
        Bridge,
        /// <summary>右のパネル (4)。</summary>
        Panel,
        /// <summary>工程の帯の名前・台数・速さの数字・状態の札 (各 4)。</summary>
        Text,
        /// <summary>手持ちの枠 (3)。</summary>
        Slot,
        /// <summary>アイテムのボタン (2)。</summary>
        Item,
    }

    /// <summary>
    /// 重力異常の演出の数値 (Issue #236。仕様 Tools/design-mock-gravity/spec.md)。
    /// モックの「数値は仮」のまま定数にしただけで、ここで確定した数ではない。決めるのはマックス (PR 本文に一覧)。
    /// 秒は前兆・本編それぞれの始まりから。px は 1920×1080 の基準の大きさ。
    /// </summary>
    public static class GravityFxDefs
    {
        // ---- 未決の選び方 (spec「決めてほしいこと」。決まるまではモックの既定。変えるときはここだけ) ----
        /// <summary>前ぶれの頭のポップアップ (閉じるまで時間が止まる) を出すか。モックの既定 = 出さない (未決 3)。</summary>
        public static readonly bool ShowIntroPopup = false;
        /// <summary>Active の頭のお知らせ (トースト 2.6 秒) を出すか。モックの既定 = 出さない (未決 4。帯と同じ内容で帯を隠すため)。</summary>
        public static readonly bool ShowArriveToast = false;
        /// <summary>画面のゆれの強さ (<c>MotionPrefs.ShakeScale</c>) を層 1 の沈みに掛けるか。モックの案 = 掛ける (未決 8)。</summary>
        public static readonly bool ChainSagFollowsShake = true;

        // ---- 時間割 (時計は 1 本。秒) ----
        /// <summary>前兆の長さ (= 今の前ぶれ <c>Notice</c>)。</summary>
        public const double OmenSeconds = 5;
        /// <summary>来た → 効いている → 終わりの長さ (= 今の <c>Active</c>)。</summary>
        public const double ActiveSeconds = 30;
        /// <summary>BGM の 1 小節 (テンポ 64。画面の「ずん」の周期)。</summary>
        public const double BarSeconds = 3.75;
        /// <summary>この秒から、沈みと浮きが元に戻る (BGM の昇る音と同じ時刻)。</summary>
        public const double ReleaseFrom = 28.8;
        /// <summary>来た演出の長さ (共通の入場・∨ の筋・重さの線が終わるまで)。</summary>
        public const double ArriveSeconds = 3;
        /// <summary>前兆の「ずん」の時刻 (間がつまる)。</summary>
        public static readonly double[] OmenBeats = { 1.6, 2.8, 3.7, 4.3, 4.7 };
        /// <summary>前兆の「ずん」ごとの層 1 の沈み (px。最後の 2 回は 2px)。</summary>
        public static readonly int[] OmenBeatSag = { 1, 1, 1, 2, 2 };
        public const double OmenSagDown = 0.12, OmenSagBack = 0.38;
        /// <summary>本編の小節の数 (30 ÷ 3.75)。</summary>
        public const int Bars = 8;

        // ---- 層 1 (工場) の沈み ----
        /// <summary>本編の沈み (px)。0〜3 の段で動く。</summary>
        public const int ChainSagMax = 3;
        /// <summary>小節の頭ですばやく沈む秒と、ゆっくり戻る秒。</summary>
        public const double SlamDown = 0.12, SlamBack = 3.2;

        // ---- 下の沈み (赤黒。画面の下 40%・12px ごとの段) ----
        public const float FloorStep = 12f;
        public const float FloorFraction = 0.40f;
        /// <summary>本編の沈みの高さ (1080 × 0.40)。</summary>
        public const float FloorHeightActive = 432f;
        public const float OmenFloorFrom = 70f, OmenFloorTo = 240f;
        public const float OmenFloorAlpha = 0.26f, OmenFloorLastFrom = 4.4f, OmenFloorLastAdd = 0.06f;
        /// <summary>来たとき、高さと濃さが本編の値へ広がる秒。</summary>
        public const double FloorGrowSeconds = 0.5;
        /// <summary>濃さ (標準。弱 0.32・強 0.56 はモックの見くらべ用。決めてほしいこと 7)。</summary>
        public const float FloorDensity = 0.44f;
        /// <summary>小節の頭に足す濃さと、その立ち上がり・引く秒。</summary>
        public const float FloorHeadAdd = 0.08f;
        public const double FloorHeadRise = 0.12, FloorHeadFall = 1.6;
        /// <summary>小節の中ほどに向けて引く量と、その秒の範囲。</summary>
        public const float FloorSway = 0.06f;
        public const double FloorSwayFrom = 1.0, FloorSwayTo = 3.5;

        // ---- 全面の覆い ----
        public const float OmenVeil = 0.06f, ActiveVeil = 0.10f, VeilHeadAdd = 0.04f;

        // ---- 動きを減らす (動かない絵だけ) ----
        public const float ReducedOmenFloorHeight = 140f, ReducedOmenFloorAlpha = 0.12f, ReducedOmenVeil = 0.04f;
        public const float ReducedActiveFloorAlpha = 0.20f, ReducedLAlpha = 0.45f, ReducedEdgeAlpha = 0.06f;

        // ---- 前兆の絵 ----
        public const int OmenDust = 16;
        public const float OmenDustFrom = 0.2f, OmenDustTo = 3.2f;
        public const float LArmFrom = 44f, LArmTo = 120f, LThick = 3f, LAlpha = 0.7f, LFrom = 0.6f;
        /// <summary>前兆の「重さの縁」(赤い細い線が y600 から下の縁へ落ちる)。</summary>
        public const float EdgeStartY = 600f, EdgeThick = 2f, EdgeSeconds = 0.55f, EdgeAlphaFrom = 0.30f, EdgeAlphaTo = 0.58f;

        // ---- ∨ の波・重さの線・▼ ----
        public const float WaveWidth = 1400f;
        public const float StreakWidth = 1400f, StreakSeconds = 1.15f;
        public static readonly float[] StreakStart = { 0f, 0.25f, 0.5f };
        public static readonly float[] StreakThick = { 8f, 6f, 4f };
        public const float StreakAlpha = 0.5f;
        public const int HeavyLines = 5, HeavyMarks = 8;
        public const float HeavyGap = 24f, HeavySeconds = 1.3f;
        public const int ArriveGrains = 22;

        // ---- 砂ぼこりの縦線 (本編) ----
        public const double DustEvery = 0.3;
        public const double DustSlowFrom = 25, DustSlowTo = 29, DustSlowFactor = 3;
        public const int DustHeadExtra = 7;
        /// <summary>縦線が出る範囲 (工程の枠。x は画面の左端から、y は上から下の止まる位置 = ひとことの上)。</summary>
        public const float DustMinX = 40f, DustMaxX = 1490f, DustStopY = 976f;
        public const int DustMax = 40;

        // ---- 重力の井戸・力線・衝撃の輪・降り積もる砂 ----
        public const int WellRings = 7, ForceLines = 9, ShockMax = 9, SandMaxRows = 4;
        /// <summary>井戸・力線・砂ぼこりの縦線を描く箱 (工程の枠)。上 y100・下はひとこと (y976 = 下から 104)・右はステータスの手前 (右から 420)。</summary>
        public const float BoxTop = 100f, BoxBottom = 104f, BoxRight = 420f;
        /// <summary>井戸の中心 (箱の左から 750px・箱の上から 990px = 画面の外の下)。輪の大きさ (横の半径)・濃さ。</summary>
        public const float WellX = 750f, WellYFromBoxTop = 990f, WellRadius = 900f, WellAlpha = 0.40f;
        /// <summary>力線 (太さ 2px の破線。秒速 90px で下へ。濃さ 0.13、小節の頭に +0.10)。</summary>
        public const float ForceThick = 2f, ForceSpeed = 90f, ForceAlpha = 0.13f, ForceHeadAdd = 0.10f;
        /// <summary>衝撃の輪 (画面の下の中央から広がる。小節の頭ごと 0.7 秒。来たときは大きい 2 重)。</summary>
        public const float ShockSeconds = 0.7f, ShockRadius = 1100f, ShockAlpha = 0.55f;
        public const float ArriveShockSeconds = 0.9f, ArriveShockAlpha1 = 0.8f, ArriveShockAlpha2 = 0.5f;
        /// <summary>前兆の「ずん」ごとの小さい輪 (半径 420〜660・濃さ 0.16〜0.36) と ∨ の波 (濃さ 0.18 から)。</summary>
        public const float OmenRingFrom = 420f, OmenRingTo = 660f, OmenRingAlphaFrom = 0.16f, OmenRingAlphaTo = 0.36f, OmenWaveAlpha = 0.18f, OmenWaveStep = 0.07f;
        public const float WaveSeconds = 0.9f;
        /// <summary>動きを減らすときの静止した ∨ の線 (頂点は画面の下から 220px・濃さ 0.20)。</summary>
        public const float ReducedWaveApexY = 220f, ReducedWaveAlpha = 0.20f;
        /// <summary>終わり: ∨ の波が中心へ縮む秒と、終わりのティールの ∧ (幅 1040px・太さ 3px・濃さ 0.34・1 秒)。</summary>
        public const float ShrinkSeconds = 0.9f, ShrinkAlpha = 0.40f, UpWidth = 1040f, UpThick = 3f, UpAlpha = 0.34f, UpSeconds = 1f;
        public const double SandRowEvery = 8;
        public const float SandRowHeight = 6f, SandCellWidth = 22f, SandMaxHeight = 24f;
        public const double SandOmenFrom = 2.8;

        // ---- 左右の縁の暗がり ----
        public const float EdgeShadeWidth = 220f, EdgeShadeAlpha = 0.20f, EdgeShadeHeadScale = 0.35f;

        // ---- 部品の浮き沈み ----
        /// <summary>前兆の終わりに、本編の浮き幅の何割まで上がるか。</summary>
        public const double OmenLiftRatio = 0.75;
        /// <summary>種類ごとの本編の浮き幅 (px)。前兆はこの 0.75 倍 (ブロック 18〜33・数字 8〜16・パネル 6〜10)。</summary>
        public static void LiftRange(GravityPartKind k, out double min, out double max)
        {
            switch (k)
            {
                case GravityPartKind.Block:
                case GravityPartKind.Bridge: min = 24; max = 44; break;
                case GravityPartKind.Text: min = 10; max = 22; break;
                default: min = 8; max = 13; break;
            }
        }
        /// <summary>前兆で浮きはじめる秒の範囲 (部品ごと)。</summary>
        public const double OmenLiftStartMin = 0.4, OmenLiftStartMax = 2.0;
        /// <summary>前兆の上下のゆらぎと、「ずん」のたびのカタッ (px)。</summary>
        public const double OmenWobble = 2, OmenBeatJolt = 2;
        /// <summary>叩きつけの深さ (px)。</summary>
        public const double SinkMin = 3, SinkMax = 6;
        /// <summary>叩きつける順のずれ (秒。0〜0.4)。来たときの落ちる遅れは 0〜0.2。</summary>
        public const double SlamSpread = 0.4, ArriveSpread = 0.2;
        public const double PartFall = 0.16, PartBack = 0.34, ArriveFall = 0.28;
        /// <summary>来たときの着地: 沈む秒と、跳ねる 2 回 (浮き幅の割合と秒)。</summary>
        public const double LandDown = 0.12, Bounce1 = 0.2, Bounce1Seconds = 0.3, Bounce2 = 0.07, Bounce2Seconds = 0.2;
        public const double BlockTilt = 1.8, BridgeTilt = 1.4;
        /// <summary>ブロックの叩きつけで出る砂ぼこりの粒の数 (来たとき・小節の頭)。</summary>
        public const int LandPuffs = 6;
    }

    /// <summary>1 つの部品の動きの個性 (種は固定。毎回同じ動き)。</summary>
    public readonly struct GravityPart
    {
        public readonly GravityPartKind Kind;
        /// <summary>本編の浮き幅 (px)。</summary>
        public readonly double Lift;
        /// <summary>前兆で浮きはじめる秒。</summary>
        public readonly double OmenStart;
        /// <summary>叩きつける順のずれ・来たときの落ちる遅れ (秒)。</summary>
        public readonly double SlamDelay, ArriveDelay;
        /// <summary>叩きつけの深さ (px)。</summary>
        public readonly double Sink;
        /// <summary>傾きの向きと大きさ (度。符号つき)。</summary>
        public readonly double Tilt;
        /// <summary>ゆらぎの位相。</summary>
        public readonly double Phase;

        public GravityPart(GravityPartKind kind, int index)
        {
            Kind = kind;
            GravityFxDefs.LiftRange(kind, out double lo, out double hi);
            Lift = lo + (hi - lo) * Hash(kind, index, 1);
            OmenStart = GravityFxDefs.OmenLiftStartMin + (GravityFxDefs.OmenLiftStartMax - GravityFxDefs.OmenLiftStartMin) * Hash(kind, index, 2);
            SlamDelay = GravityFxDefs.SlamSpread * Hash(kind, index, 3);
            ArriveDelay = GravityFxDefs.ArriveSpread * Hash(kind, index, 4);
            Sink = GravityFxDefs.SinkMin + (GravityFxDefs.SinkMax - GravityFxDefs.SinkMin) * Hash(kind, index, 5);
            double tiltMax = kind == GravityPartKind.Block ? GravityFxDefs.BlockTilt : kind == GravityPartKind.Bridge ? GravityFxDefs.BridgeTilt : 0;
            Tilt = tiltMax * (Hash(kind, index, 6) < 0.5 ? -1 : 1) * (0.5 + 0.5 * Hash(kind, index, 7));
            Phase = Math.PI * 2 * Hash(kind, index, 8);
        }

        /// <summary>0〜1 の疑似乱数 (種類・番号・用途で決まる。System.Random を使わず、どの環境でも同じ値)。</summary>
        private static double Hash(GravityPartKind kind, int index, int salt)
        {
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)kind) * 16777619u;
                h = (h ^ (uint)index) * 16777619u;
                h = (h ^ (uint)salt) * 16777619u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
                return (h & 0xFFFFFF) / (double)0x1000000;
            }
        }
    }

    /// <summary>
    /// 重力異常の演出の時計と曲線 (Issue #236)。画面 (Unity 側) はここで出した値を絵にするだけ。
    /// 時計は 1 本: 前兆 5 秒 (今の Notice) → 来た → 効いている 30 秒 (今の Active) → 終わり (28.8 秒から)。
    /// どれも「経過秒」だけで決まるので、前ぶれの途中で閉じて読み直しても、残りから続きを描ける。
    /// </summary>
    public static class GravityFx
    {
        /// <summary>今のイベントの状態から演出の段階を決める (重力異常以外・ミニゲーム中などは None)。</summary>
        public static GravityFxStage StageOf(LineSpecialPhase phase)
            => phase == LineSpecialPhase.Notice ? GravityFxStage.Omen : phase == LineSpecialPhase.Active ? GravityFxStage.Active : GravityFxStage.None;

        /// <summary>前兆の経過秒 (残り → 経過。0〜5)。</summary>
        public static double OmenElapsed(double left) => Clamp(GravityFxDefs.OmenSeconds - left, 0, GravityFxDefs.OmenSeconds);

        /// <summary>本編の経過秒 (残り → 経過。0〜30)。</summary>
        public static double ActiveElapsed(double left) => Clamp(GravityFxDefs.ActiveSeconds - left, 0, GravityFxDefs.ActiveSeconds);

        /// <summary>小節の番号 (0〜7)。</summary>
        public static int BarIndex(double t) => (int)Math.Min(GravityFxDefs.Bars - 1, Math.Max(0, Math.Floor(t / GravityFxDefs.BarSeconds)));

        /// <summary>小節の頭からの秒 (0〜3.75)。</summary>
        public static double BarTime(double t)
        {
            double b = t - BarIndex(t) * GravityFxDefs.BarSeconds;
            return Clamp(b, 0, GravityFxDefs.BarSeconds);
        }

        /// <summary>28.8 秒から 30 秒へ、沈みと浮きが抜けていく度合い (0 = まだ、1 = 抜けた)。</summary>
        public static double Release(double t)
            => Clamp((t - GravityFxDefs.ReleaseFrom) / (GravityFxDefs.ActiveSeconds - GravityFxDefs.ReleaseFrom), 0, 1);

        /// <summary>小節の頭のパルス (0〜1。rise 秒で立ち上がり、fall 秒で引く)。</summary>
        public static double Head(double barT, double rise, double fall)
        {
            if (barT < 0) return 0;
            if (barT < rise) return barT / rise;
            return Clamp(1 - (barT - rise) / fall, 0, 1);
        }

        /// <summary>小節の頭にすばやく沈み、ゆっくり戻る形 (0〜1)。</summary>
        public static double Slam(double barT)
        {
            if (barT < GravityFxDefs.SlamDown) return Clamp(barT / GravityFxDefs.SlamDown, 0, 1);
            double u = (barT - GravityFxDefs.SlamDown) / GravityFxDefs.SlamBack;
            return u >= 1 ? 0 : 1 - Smooth(u);
        }

        /// <summary>層 1 (工場) の沈み (px。整数に丸める = ドット絵のまま)。前兆は 1〜2px、本編は 0〜3px。</summary>
        public static int ChainSag(GravityFxStage stage, double t)
        {
            switch (stage)
            {
                case GravityFxStage.Omen:
                    double best = 0;
                    for (int i = 0; i < GravityFxDefs.OmenBeats.Length; i++)
                    {
                        double d = t - GravityFxDefs.OmenBeats[i];
                        double k;
                        if (d < 0 || d >= GravityFxDefs.OmenSagDown + GravityFxDefs.OmenSagBack) continue;
                        k = d < GravityFxDefs.OmenSagDown ? d / GravityFxDefs.OmenSagDown : 1 - (d - GravityFxDefs.OmenSagDown) / GravityFxDefs.OmenSagBack;
                        best = Math.Max(best, GravityFxDefs.OmenBeatSag[i] * k);
                    }
                    return (int)Math.Round(best);
                case GravityFxStage.Active:
                    return (int)Math.Round(GravityFxDefs.ChainSagMax * Slam(BarTime(t)) * (1 - Release(t)));
                default:
                    return 0;
            }
        }

        /// <summary>下の沈みの高さ (px)。前兆は 70 → 240、来たとき 240 → 432 (0.5 秒)、本編は 432。終わりで引く。</summary>
        public static float FloorHeight(GravityFxStage stage, double t)
        {
            if (stage == GravityFxStage.Omen)
                return Lerp(GravityFxDefs.OmenFloorFrom, GravityFxDefs.OmenFloorTo, (float)Ease(t / GravityFxDefs.OmenSeconds));
            if (stage != GravityFxStage.Active) return 0;
            float g = (float)Ease(t / GravityFxDefs.FloorGrowSeconds);
            return Lerp(GravityFxDefs.OmenFloorTo, GravityFxDefs.FloorHeightActive, g) * (1f - (float)Release(t));
        }

        /// <summary>下の沈みの濃さ。本編は 0.44 ± 0.08 (小節の頭 +0.08、中ほどへ −0.06)。flash = 光の点滅の設定 (頭の +0.08 に掛ける)。</summary>
        public static float FloorAlpha(GravityFxStage stage, double t, float flash = 1f)
        {
            if (stage == GravityFxStage.Omen)
            {
                float a = GravityFxDefs.OmenFloorAlpha * (float)Ease(t / GravityFxDefs.OmenSeconds);
                if (t > GravityFxDefs.OmenFloorLastFrom)
                    a += GravityFxDefs.OmenFloorLastAdd * (float)Clamp((t - GravityFxDefs.OmenFloorLastFrom) / (GravityFxDefs.OmenSeconds - GravityFxDefs.OmenFloorLastFrom), 0, 1);
                return a;
            }
            if (stage != GravityFxStage.Active) return 0f;
            double bt = BarTime(t);
            float body = GravityFxDefs.FloorDensity
                         + GravityFxDefs.FloorHeadAdd * flash * (float)Head(bt, GravityFxDefs.FloorHeadRise, GravityFxDefs.FloorHeadFall)
                         - GravityFxDefs.FloorSway * (float)Smooth((bt - GravityFxDefs.FloorSwayFrom) / (GravityFxDefs.FloorSwayTo - GravityFxDefs.FloorSwayFrom));
            float grow = (float)Ease(t / GravityFxDefs.FloorGrowSeconds);
            return Lerp(GravityFxDefs.OmenFloorAlpha, body, grow) * (1f - (float)Release(t));
        }

        /// <summary>全面の覆い (赤黒)。前兆は 0 → 0.06、本編は 0.10 (小節の頭に +0.04)。</summary>
        public static float VeilAlpha(GravityFxStage stage, double t)
        {
            if (stage == GravityFxStage.Omen) return GravityFxDefs.OmenVeil * (float)Ease(t / GravityFxDefs.OmenSeconds);
            if (stage != GravityFxStage.Active) return 0f;
            float a = GravityFxDefs.ActiveVeil + GravityFxDefs.VeilHeadAdd * (float)Head(BarTime(t), GravityFxDefs.FloorHeadRise, GravityFxDefs.FloorHeadFall);
            return a * (1f - (float)Release(t));
        }

        /// <summary>砂ぼこりの縦線の間隔 (秒)。25 秒から伸びて、29 秒には 3 倍。</summary>
        public static double DustInterval(double t)
        {
            double k = Clamp((t - GravityFxDefs.DustSlowFrom) / (GravityFxDefs.DustSlowTo - GravityFxDefs.DustSlowFrom), 0, 1);
            return GravityFxDefs.DustEvery * (1 + (GravityFxDefs.DustSlowFactor - 1) * k);
        }

        /// <summary>画面の下の縁に積もる砂の段の数 (前兆は 2.8 秒から低く 1 段まで、本編は 8 秒ごとにふえて最大 4)。小数 = 育ちかけ。</summary>
        public static double SandRows(GravityFxStage stage, double t)
        {
            if (stage == GravityFxStage.Omen)
                return Clamp((t - GravityFxDefs.SandOmenFrom) / (GravityFxDefs.OmenSeconds - GravityFxDefs.SandOmenFrom), 0, 1);
            if (stage != GravityFxStage.Active) return 0;
            return Math.Min(GravityFxDefs.SandMaxRows, 1 + Math.Floor(t / GravityFxDefs.SandRowEvery)) * (1 - Release(t));
        }

        /// <summary>
        /// 部品の動き。lift = 上へ浮いている高さ (px。負 = 叩きつけられて下へ。整数に丸める)、tilt = 傾き (度。0.01 刻み)。
        /// 前兆 = ふわっと浮きはじめる → 来た = 部品ごとの遅れでいっせいに落ちて着地 → 本編 = 小節の頭で叩きつけられ、元へ戻り、次の頭までゆっくり浮く
        /// → 終わり = 28.8 秒から浮いたまま／叩きつけられたまま元の位置へ。
        /// </summary>
        public static void PartMotion(in GravityPart p, GravityFxStage stage, double t, out int lift, out double tilt)
        {
            double y = 0;
            if (stage == GravityFxStage.Omen) y = OmenLift(p, t);
            else if (stage == GravityFxStage.Active) y = ActiveLift(p, t) * (1 - Release(t));
            lift = (int)Math.Round(y);
            double basis = Math.Max(1, p.Lift);
            tilt = p.Tilt == 0 ? 0 : Math.Round(p.Tilt * Clamp(y / basis, 0, 1) * 100) / 100;
        }

        private static double OmenLift(in GravityPart p, double t)
        {
            double span = Math.Max(0.01, GravityFxDefs.OmenSeconds - p.OmenStart);
            double u = Clamp((t - p.OmenStart) / span, 0, 1);
            double y = p.Lift * GravityFxDefs.OmenLiftRatio * Ease(u);
            y += GravityFxDefs.OmenWobble * Math.Sin(t * 1.7 + p.Phase) * u;
            // 「ずん」のたびに少しだけカタッと下へ
            for (int i = 0; i < GravityFxDefs.OmenBeats.Length; i++)
            {
                double d = t - GravityFxDefs.OmenBeats[i];
                if (d < 0 || d >= GravityFxDefs.OmenSagDown + GravityFxDefs.OmenSagBack) continue;
                double k = d < GravityFxDefs.OmenSagDown ? d / GravityFxDefs.OmenSagDown : 1 - (d - GravityFxDefs.OmenSagDown) / GravityFxDefs.OmenSagBack;
                y -= GravityFxDefs.OmenBeatJolt * k * u;
            }
            return y;
        }

        private static double ActiveLift(in GravityPart p, double t)
        {
            int bar = BarIndex(t);
            double local = BarTime(t) - p.SlamDelay;
            bool wrapped = false;
            if (local < 0) { local += GravityFxDefs.BarSeconds; wrapped = true; }
            double omenTop = p.Lift * GravityFxDefs.OmenLiftRatio;

            // 来たとき (最初の小節の頭): 前兆で浮いていた部品が、部品ごとの遅れでいっせいに落ちて着地する
            if (bar == 0)
            {
                if (wrapped) return omenTop; // まだ落ちはじめていない (遅れのあいだ)
                double a = t - p.ArriveDelay;
                if (a < 0) return omenTop;
                if (a < GravityFxDefs.ArriveFall)
                {
                    double u = a / GravityFxDefs.ArriveFall;
                    return omenTop * (1 - u * u); // 加速して落ちる
                }
                double L = a - GravityFxDefs.ArriveFall;
                if (L < GravityFxDefs.LandDown) return -p.Sink * Ease(L / GravityFxDefs.LandDown);
                L -= GravityFxDefs.LandDown;
                double settle = 0.1; // 沈みから戻る
                if (L < settle) return -p.Sink * (1 - Ease(L / settle));
                L -= settle;
                if (L < GravityFxDefs.Bounce1Seconds) return Arc(L / GravityFxDefs.Bounce1Seconds) * GravityFxDefs.Bounce1 * omenTop;
                L -= GravityFxDefs.Bounce1Seconds;
                if (L < GravityFxDefs.Bounce2Seconds) return Arc(L / GravityFxDefs.Bounce2Seconds) * GravityFxDefs.Bounce2 * omenTop;
                // 次の頭へ向けて、ゆっくり浮く
                return Float(p, a);
            }

            // 小節の頭: 浮いている高さから 0.16 秒で下へ叩きつけられ、0.34 秒で元の位置へ戻り、次の頭までゆっくり浮く
            if (local < GravityFxDefs.PartFall)
            {
                double u = local / GravityFxDefs.PartFall;
                return p.Lift + (-p.Sink - p.Lift) * u * u;
            }
            if (local < GravityFxDefs.PartFall + GravityFxDefs.PartBack)
            {
                double u = (local - GravityFxDefs.PartFall) / GravityFxDefs.PartBack;
                return -p.Sink * (1 - Ease(u));
            }
            double floatFrom = GravityFxDefs.PartFall + GravityFxDefs.PartBack;
            double f = (local - floatFrom) / Math.Max(0.01, GravityFxDefs.BarSeconds - floatFrom);
            return p.Lift * f * f; // 始めは遅く、あとで上がる
        }

        /// <summary>最初の小節の、着地のあとの浮き (0.9 秒から次の頭までゆっくり)。</summary>
        private static double Float(in GravityPart p, double sinceArrive)
        {
            double from = GravityFxDefs.ArriveFall + GravityFxDefs.LandDown + 0.1 + GravityFxDefs.Bounce1Seconds + GravityFxDefs.Bounce2Seconds;
            double span = Math.Max(0.01, GravityFxDefs.BarSeconds - p.ArriveDelay - from);
            double f = Clamp((sinceArrive - from) / span, 0, 1);
            return p.Lift * f * f;
        }

        // ---- 小さな曲線 ----
        private static double Arc(double u) => 4 * u * (1 - u);
        private static double Smooth(double u) { u = Clamp(u, 0, 1); return u * u * (3 - 2 * u); }
        /// <summary>なめらかな 0 → 1 (ease)。</summary>
        public static double Ease(double u) => Smooth(u);
        private static float Lerp(float a, float b, float k) => a + (b - a) * k;
        private static double Clamp(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;
    }

    /// <summary>
    /// 重力異常の曲 2 つ (Issue #236。Design の Tools/bgm-proto/make_bgm_gravity.py の音。時刻は画面の演出と同じ)。
    /// Resources/Sounds に WAV (.bytes。ブラックホールの音と同じ置き場・読み込み方) で置く。Design の gravity_omen.ogg・gravity_main.ogg を
    /// <c>ffmpeg -i X.ogg -ac 1 -ar 22050 -c:a pcm_s16le X.wav</c> で変換したもの (ブラックホールの音と同じモノラル 22050Hz)。
    /// BGM の優先順位は決まっていない (spec の「決めてほしいこと」9) ので、今ある扱い (前兆の頭でふだんの曲を 1.5 秒で消して専用の曲、
    /// 終わったら 1.5 秒で戻す) に合わせた仮。ほかのイベントの専用の曲はまだ無く、特殊イベントは同時に 1 つしか来ないので、重なる場面は無い。
    /// </summary>
    public static class GravitySound
    {
        public const string Omen = "gravity_omen", Main = "gravity_main";

        /// <summary>鳴らす音の名前の全部 (先に読んでおく)。</summary>
        public static readonly string[] All = { Omen, Main };

        /// <summary>前兆の曲は 5.0 秒 + 余韻 1.2 秒 (余韻は本編の頭に重ねる)。本編は 30.0 秒。</summary>
        public const double OmenSeconds = 5.0, OmenTailSeconds = 1.2, MainSeconds = 30.0;

        /// <summary>前兆の頭で、ふだんの曲を小さくする秒と、終わって戻す秒 (spec: どちらも 1.5 秒)。小さくしたときの大きさ (仮。0 = 消す)。</summary>
        public const float DuckSeconds = 1.5f, RestoreSeconds = 1.5f, DuckLevel = 0f;

        /// <summary>
        /// 音ごとの大きさ (0〜1。BGM の音量と MusicLevel に掛ける)。Design の曲は最大 前兆 0.46・本編 0.78 で作ってあり、
        /// ふだんの曲 (最大 0.82) と同じ尺度なので、そのまま 1。
        /// </summary>
        public static float Level(string cue) => cue == Omen || cue == Main ? 1f : 0f;

        /// <summary>前兆の曲を鳴らす位置 (秒)。前兆の経過 (0〜5) のあと、本編の頭の 1.2 秒は余韻 (5.0〜6.2)。鳴らさないとき -1。</summary>
        public static double OmenPosition(GravityFxStage stage, double t)
        {
            if (stage == GravityFxStage.Omen) return t >= 0 && t < OmenSeconds ? t : -1;
            if (stage == GravityFxStage.Active) return t >= 0 && t < OmenTailSeconds ? OmenSeconds + t : -1;
            return -1;
        }

        /// <summary>本編の曲を鳴らす位置 (秒)。本編の経過と同じ (30 秒で終わり)。鳴らさないとき -1。画面の「ずん」と同じ時刻に聞こえる。</summary>
        public static double MainPosition(GravityFxStage stage, double t)
            => stage == GravityFxStage.Active && t >= 0 && t < MainSeconds ? t : -1;
    }
}

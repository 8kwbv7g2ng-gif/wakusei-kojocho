using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 日食の専用演出 (Issue #234「日食（金のコロナ）」) の数値と色。出どころは Claude Design のモック
    /// Tools/design-mock-eclipse-fx/index.html (見た目・動き・数値の正) で、数値はモックのまま。すべて仮で、決めるのはマックス。
    /// 処理の途中に数値を直接書かず、ここにまとめる (CLAUDE.md)。
    ///
    /// 色: UI の枠・帯・札はティールのまま (UiSkin / ConsoleSkin の色)。金は日食の空気 (太陽・コロナ・粒・ロックの角) だけに使う。
    /// 暗い茶は「画面効果だけの色」で、UiSkin / ConsoleSkin には足していない (マックスの確認待ち。足すまではここの定数にとどめる)。
    /// 時間の長さ (前兆 6 秒・前ぶれ 5 秒・効いている 40 秒) は Core (LineSpecial) が持つので、ここには書かない。
    /// </summary>
    public static class EclipseFxDefs
    {
        // ---- 時間 ----
        /// <summary>終わりの見せる秒 (Core には終わりの段階が無いので、画面だけで数える)。</summary>
        public const float EndSeconds = 2.4f;
        /// <summary>コロナの脈の周期 (秒)。今の実装 (#218) と同じ。</summary>
        public const float PulseSeconds = 1.6f;
        /// <summary>脈の 1 周期を並べるドット絵のフレーム数 (毎フレーム描かず、使い回す)。</summary>
        public const int PulseFrames = 16;
        /// <summary>効いている間の終わりの何秒前からコロナが縮むか。</summary>
        public const float ThinSeconds = 3f;
        /// <summary>前兆の何秒で金のロック (角ブラケット) が太陽をかこむか。</summary>
        public const float LockAt = 2.6f;
        public const float LockShrinkSeconds = 0.35f;
        /// <summary>前兆の何秒で月が太陽にふれるか (初接触)。</summary>
        public const float FirstContact = 5.0f;
        /// <summary>前兆の太陽が淡く現れる区間 (前兆の頭からの秒)。</summary>
        public const float SunFadeFrom = 0.8f, SunFadeSeconds = 1.6f;
        /// <summary>星が出てくる区間 (前兆の頭からの秒)。</summary>
        public const float StarsFrom = 1.4f, StarsSeconds = 3.2f;
        /// <summary>来たの終わりのこの秒より前から、縁の粒 (ベイリービーズ) がまたたく (前兆の頭からの秒)。</summary>
        public const float BeadsFrom = 10.35f;
        /// <summary>皆既のコロナが開く秒。</summary>
        public const float CoronaOpenSeconds = 0.6f;

        // ---- ドット絵 (画面の 1/4 の細かさ → 4 倍・Point フィルタ) ----
        public const int DotPx = 4;
        /// <summary>太陽 (月) の円板の半径 (ドット。40 ドット = 160px)。</summary>
        public const float SunRadius = 40f;
        /// <summary>月の半径は太陽の何倍か。</summary>
        public const float MoonScale = 1.04f;
        /// <summary>コロナの外径は太陽の半径の何倍か (約 590px)。</summary>
        public const float CoronaOuter = 3.7f;
        /// <summary>月が来る向き (ドット座標。左が負・下が正。左下から右上へ抜ける)。</summary>
        public const float MoonDirX = -0.8f, MoonDirY = 0.6f;
        /// <summary>月の中心が太陽の中心から離れている距離 (太陽の半径の何倍か。前兆の初接触の位置)。</summary>
        public const float MoonStartOffset = 2.04f;
        /// <summary>前兆の初め (月がまだ遠い) の離れ。</summary>
        public const float MoonFarOffset = 2.7f;
        /// <summary>動きを減らすとき、前兆の月は遠く (3.2)、来たの月は半分かけた位置 (1.0)、終わりは遠く (-2.3) に止める。</summary>
        public const float ReducedOmenOffset = 3.2f, ReducedArriveOffset = 1.0f, EndOffset = -2.3f;
        /// <summary>コロナの外がわの縁の太陽の絵の大きさ (ドット。太陽の半径 × 1.75 + 余白)。</summary>
        public const int SunTexSize = 142;
        /// <summary>コロナ 1 枚の大きさ (ドット。半径 3.7 × 1.05 + 余白)。</summary>
        public const int CoronaTexSize = 318;
        /// <summary>月の円板の絵の大きさ (ドット)。</summary>
        public const int MoonTexSize = 86;
        /// <summary>月の黒い円板 (加算では黒が出ないので、不透明に近い黒を別の層に描く。α 238 / 255 = 0.93)。</summary>
        public static readonly Color32 MoonDisc = new Color32(3, 5, 8, 238);

        // ---- 太陽の位置 (1920×1080 の基準座標 → 盤と帯の範囲の中の割合に換算する) ----
        public const float SunRefX = 1250f, SunRefY = 650f;
        public const float RefChainLeft = 32f, RefChainRight = 1500f, RefChainTop = 120f, RefChainBottom = 956f;

        // ---- 色 (モックの CO・TEAL・GOLD・WHITE のまま。金とティールと白は ConsoleSkin の色) ----
        public static Color32 SunWhite => new Color32(255, 248, 222, 255);
        public static Color32 SunYellow => new Color32(255, 224, 138, 255);
        public static Color32 SunOrange => new Color32(255, 194, 77, 255);
        public static Color32 CoronaWhite => new Color32(255, 243, 196, 255);
        public static Color32 CoronaGold => new Color32(255, 211, 107, 255);
        public static Color32 CoronaAmber => new Color32(224, 165, 58, 255);
        public static Color32 CoronaBrown => new Color32(180, 120, 31, 255);
        public static Color32 CoronaDark => new Color32(96, 62, 18, 255);
        public static Color32 MoonLit => new Color32(120, 84, 28, 255);
        /// <summary>全画面の覆い #281400 (暗い茶。変更前は紫黒 0.42)。</summary>
        public static readonly Color ToneColor = new Color(40 / 255f, 20 / 255f, 0f, 1f);
        /// <summary>前兆の半影 (左下の影の三角) の色 rgb(20,10,0)。</summary>
        public static readonly Color PenumbraColor = new Color(20 / 255f, 10 / 255f, 0f, 1f);
        /// <summary>影の筋の色 rgb(255,236,190)。</summary>
        public static readonly Color BandColor = new Color(255 / 255f, 236 / 255f, 190 / 255f, 1f);

        // ---- 全画面の覆い (_spTint) ----
        /// <summary>皆既のあいだの覆いの濃さ (変更前 0.42 の紫黒 → 暗い茶 0.16)。</summary>
        public const float ToneMax = 0.16f;
        public const float ToneOmen = 0.05f, ToneOmenLate = 0.03f, ToneArriveStart = 0.08f;
        /// <summary>動きを減らすときの覆い (前兆・来た・効いている。終わりは 0)。</summary>
        public const float ToneReducedOmen = 0.05f, ToneReducedArrive = 0.12f;

        // ---- 前兆の半影 (左下から差す影の三角) ----
        public const float PenumbraOmenMax = 0.30f, PenumbraArriveStart = 0.30f;
        public const float PenumbraReducedOmen = 0.10f, PenumbraReducedArrive = 0.06f;
        public const float PenumbraBase = 300f, PenumbraGrow = 800f;

        // ---- 金のロック・ブラケット ----
        public const float LockArm = 22f, LockThick = 3f, LockSunBox = SunRadius * DotPx * 2.7f;
        public const float PortArm = 36f, PortThick = 3f;

        // ---- 皆既の瞬間 ----
        public const float GoldFlashArrive = 0.14f, GoldFlashActive = 0.5f, GoldFlashEnd = 0.10f;
        public const float WhiteFlash = 0.35f, WhiteFlashSeconds = 0.25f;
        public const float GlintRing = 420f, GlintWide = 1300f;
        public const float ShockSeconds = 1.6f, ShockRadius = 1500f;
        public const int ShockCount = 120, EmberCount = 96, MoteCount = 16;
        public const int RayCount = 24;
        public const float RayAlphaArrive = 0.12f, RayAlphaActive = 0.18f, RayAlphaEnd = 0.10f, RayAlphaReduced = 0.06f;
        public const float ShakeSeconds = 0.6f, ShakeX = 10f, ShakeY = 8f;

        // ---- 影の筋 (来たの 2.6〜4.6 秒に左から右へ走る細い明るい帯) ----
        public const float BandFrom = 2.6f, BandSeconds = 2.0f;
        public const int BandCount = 6;

        // ---- 前兆の札 (ヒント欄の右。300×56) ----
        public const float OmenChipW = 300f, OmenChipH = 56f;
        /// <summary>前兆の札を出すか (未決: マックスの確認待ち。まず「あり」で作る。切り替えはここだけ)。</summary>
        public const bool OmenChipOn = true;

        // ---- 札 (860×206) の日食の小さな絵 (296×124 = 74×31 ドット) ----
        public const int ArtW = 74, ArtH = 31;
        public const float ArtRadius = 6f, ArtCorona = 2.4f;

        // ---- ヒント欄 ----
        public const string HintOmen0 = "空が少しずつ暗くなっていく……";
        public const string HintOmen1 = "空に太陽が見える。何かが近づいている……";
        public const string HintOmen2 = "月が太陽にふれた。日食が来る！";
        public const string HintArrive0 = "日食がはじまった。月が太陽に重なっていく";
        public const string HintArrive1 = "空がどんどん暗くなる。もうすぐ皆既。出荷の売値が上がる";
        public const string HintArrive2 = "影の筋が走っている。皆既まであと少し……";
        /// <summary>{0} = 出荷の売値の倍率 (開拓ツリーで変わる)。</summary>
        public const string HintActive = "皆既日食。金のコロナが輝いている。出荷の売値 ×{0}";
        public const string HintActiveThin = "コロナが細くなっていく。もうすぐ売値がもとにもどる";
        public const string HintEnd = "日食が終わった。空が明るくもどっていく";
    }
}

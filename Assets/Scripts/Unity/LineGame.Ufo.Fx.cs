using System;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 交易UFOの専用演出の数値 (Issue #268。仕様 Tools/design-mock-event-fx/spec.md の「交易UFO」、モック index.html の TU・UF)。
    /// 時刻の表 (前兆の輪・止まる・柱・ピポ・拍) は BGM (Tools/bgm-proto/make_bgm_tradeufo.js の TU) と同じ値: 画面と音を合わせるため。
    /// 秒は場面の始まりから。px は 1920×1080 の基準の大きさ。数値はモックの仮置きのまま (決めるのはマックス)。
    /// </summary>
    internal static class TradeUfoFxDefs
    {
        // ---- 時刻の表 (BGM と同じ。BGM の曲 11・12 の長さ・ループ点は BgmCatalog) ----
        public const float Beat = 60f / 96f, Bar = Beat * 4f, Intro = Bar, Loop = Bar * 4f; // テンポ 96
        public static readonly float[] Pings = { 1.6f, 3.0f, 4.0f, 4.8f, 5.4f };           // 前兆: 四角い信号の輪とピポ
        public const float Omen = 6f;                                                       // 前兆の長さ
        public const float Stop = 1.0f, Beam = 1.1f, BeamOpen = 0.5f;                       // 来た: 止まる・光の柱が開く・開ききるまで
        /// <summary>ループの中の「ピポ」(小節, 拍)。船体の灯りが同じ時刻に白く光る。</summary>
        public static readonly float[][] Beeps = { new[] { 1f, 3.0f }, new[] { 1f, 3.25f }, new[] { 3f, 3.0f }, new[] { 3f, 3.25f }, new[] { 3f, 3.5f } };
        public const float BeepSeconds = 0.12f;
        public const float ShimmerFrom = Beam, ShimmerEvery = 0.1f;                        // 光の柱が開くときの鈴 (十字のきらめき 6 つ)

        // ---- 場面 ----
        /// <summary>来たときの札を出すまでの秒数。今の実装は来た瞬間 (0)。Design の案は 2.4 秒 (飛んできて「どん」と止まるのを先に見せる)。決めるのはマックス。</summary>
        public const float BannerDelay = 0f;
        public const float BannerIn = 0.3f, BannerDrop = 20f, BannerScaleY = 0.92f;        // 札の登場
        public const float Soon = 10f;                                                      // 去る前 (残り秒)
        public const float Leave = 1.4f, LeaveFold = 0.35f, LeaveReduced = 0.5f;            // 去る: 柱をたたむ → 飛び去る
        public const float ReducedAppear = 0.4f;
        public const float StayBlink = 0.09f;                                               // 去るときの灯りの点滅の間隔 (バイバイ)

        // ---- 置き場所 ----
        /// <summary>止まる位置: 出荷の枠の中央から左へ 81px (モックは中央 x1381 に対して x1300)、上から 470px。</summary>
        public const float HoverFromPortCenter = -81f, HoverY = 470f;
        /// <summary>前兆の信号 A → B (画面の右端から・上から。モックは 1800,60 → 1640,190)。</summary>
        public static readonly Vector2 OmenA = new Vector2(120f, 60f), OmenB = new Vector2(280f, 190f);
        /// <summary>去る出口 (右端より外・上の外。モックは 2000,-80)。</summary>
        public static readonly Vector2 Exit = new Vector2(-80f, -80f);

        // ---- 船体 ----
        public const float ShipScale = 1.9f;                // 設計 224 幅 × 1.9 ≒ 426px
        public const string HullSprite = "Ufo/tradeufo_hull";
        public const float HullPx = 3.75f, HullTexW = 1024f, HullTexH = 512f, HullOriginX = 512f, HullOriginY = 330f; // 絵の 1 設計単位 = 3.75px。原点 = 船の中心
        public const float HullBottom = 41f;                // 光の柱の口 (設計単位)
        public const float Bob = 3f;                        // 上下 (px)。1 小節で 1 往復
        public const int OrbitCount = 6;

        // ---- 光の柱 ----
        public const float BeamTopHalf = 38f, BeamPortInset = 10f, BeamPortBottomGap = 8f, BeamPool = 150f, BeamCore = 0.4f;
        public const int BeamEdgeBits = 8;

        // ---- 暗い覆い (黒の濃さ) ----
        public const float ToneOmen = 0.05f, ToneOmenReduced = 0.04f;

        // ---- 止まった衝撃 ----
        public const float ShakePx = 10f, ShakeSeconds = 0.45f, ShakeFreq = 60f;
        public const float FlashPeak = 0.22f, FlashSeconds = 0.3f;

        // ---- 札 (来たとき 820×300 の中) ----
        public const float WellX = 24f, WellY = 24f, WellW = 150f, WellH = 252f;
        public const float BarX = 196f, BarY = 282f, BarW = 600f, BarH = 6f;
        public const float ChipBracketPulse = 1.6f;
    }

    /// <summary>
    /// 交易UFOの専用演出 (Issue #268。モック Tools/design-mock-event-fx の「交易UFO」。ルールは Core の LineUfo のまま、画面だけ)。
    ///
    /// 場面: 前兆 (6 秒。来る時刻 UfoAt と酸素の残りの差が 6 秒以下になったら) → ① 来た (飛んできて止まる「どん」・光の柱) →
    ///       ② いる間 (90 秒) → ②′ 去る前 (残り 10 秒) → ③ 去る (時間切れ／交易を終える)。新しい状態もセーブの形も足さない。
    /// 時計: 画面と BGM (GameAudio.TradeUfo.cs) を合わせるため、前兆・来た・いる間・去るは「実時間」の自分の時計で進める
    ///       (倍速でも BGM の拍とずれない。工場・酸素が止まっている間は時計も止める)。来る・去るの判定は LineUfo の状態のまま。
    /// 層: 演出は層 3 (_fxLayer の中。raycastTarget = false で、押せる物には触らない)。画面のゆれは層 1 (_chain) だけ (_tuChainOffset)。
    ///     札 (来たとき・「あとで」のあと・前兆) は層 4 で演出の上。
    /// 描き方: 動く線・光の柱・輪は VectorGraphic 2 枚 (船体より下の _tuBack・上の _tuFront)。船体は 1 枚の PNG (Resources/Ufo/tradeufo_hull.png) に
    ///         灯りの四角 7 つとアンテナの菱形を Image で重ねる。粒 (菱形・四角・きらめき) は同時に 60 個まで (実際は 30 個ほど)。
    /// 「動きを減らす」: 筋・輪・走査線・品物・上下・点滅は出さない。信号は止まった菱形と角、来たら 0.4 秒で現れる。光の柱は薄く止める。
    ///                   灯りは真ん中だけ点けたまま。去るときは 0.5 秒で消える。「光の点滅」(0/50/100%) は閃光・信号・混信・灯り・きらめき・札のブラケット・ちらつきに掛ける。
    /// 画面ゆれは設定「画面のゆれ」の強さに従う。交易の画面を開いている間は演出も時計も止める (工場も酸素も止まるので)。
    /// </summary>
    public sealed partial class LineGame
    {
        private enum TuPhase { None, Omen, Here, Leaving }

        /// <summary>船体の絵 (1 枚の絵 + 灯り 7 つ + アンテナの菱形)。設計単位 (1 単位 = 1px) で作り、localScale で大きさを変える。</summary>
        private sealed class TuHull
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Image Body, Antenna;
            public readonly Image[] Lights = new Image[7];
        }

        private RectTransform _tuRoot;
        private Image _tuTone;
        private VectorGraphic _tuBack, _tuFront;
        private TuHull _tuHull;
        private GameObject _tuOmenChip;
        private TextMeshProUGUI _tuOmenLabel;
        private string _tuOmenLabelText;

        // 来たときの札の中 (絵の枠・残り時間の棒・登場)
        private VectorGraphic _tuIcon;
        private TuHull _tuIconHull;
        private RectTransform _tuBarFill;
        private CanvasGroup _tuBannerGroup;
        private float _tuBannerT = -1f;
        private bool _tuBannerWas;

        private TuPhase _tuPhase;
        private float _tuT, _tuE, _tuLeave, _tuChipT;
        private bool _tuLeaveByTrade, _tuArrived, _tuLeaveReduced;
        /// <summary>ヒントバーに出す UFO のひとこと (null なら出さない)。LineGame.Chain.cs の Refresh が読む。</summary>
        private string _tuHint;
        /// <summary>工場 (層 1) に掛ける、止まった瞬間のゆれ (LineGame.Fx.cs の AnimateFx が足す)。</summary>
        private Vector2 _tuChainOffset;
        private readonly Vector3[] _tuCorners = new Vector3[4];
        private int _tuMarks; // 確かめ用: 今のフレームに描いた粒の数

        private static float TuEase(float u) { u = Mathf.Clamp01(u); return u * u * (3f - 2f * u); }

        // ================= 作る =================

        private void BuildTradeUfoFx()
        {
            if (_audio != null) _audio.StopUfoBgm(0f); // 画面を作り直したとき (やり直し・次の惑星) に、前の画面の曲を残さない

            _tuRoot = S.Rect(_fxLayer, "TradeUfoFx");
            S.Stretch(_tuRoot);
            _tuTone = S.Image(_tuRoot, "Tone", null, new Color(0, 0, 0, 0), false);
            S.Stretch(_tuTone.rectTransform);
            _tuBack = NewTuGraphic("Back");
            _tuHull = NewTuHull(_tuRoot, "Hull");
            _tuFront = NewTuGraphic("Front");
            _tuRoot.gameObject.SetActive(false);

            // 前兆の札「◆ 前兆 0:NN」: ヒントバーの右端 (惑星の歌と同じ)
            var chip = S.Image(_hintRt, "UfoOmenChip", S.Cut(6), S.Hex(0x0B1F27));
            var crt = chip.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 0.5f);
            crt.anchoredPosition = new Vector2(-32, 0);
            crt.sizeDelta = new Vector2(300, 56);
            var edge = S.Image(crt, "Edge", S.CutRing(6, 2), S.Teal);
            S.Stretch(edge.rectTransform);
            _tuOmenLabel = L(crt, "Label", "", 24, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_tuOmenLabel.rectTransform, 6, 2, 6, 2);
            S.Fit(_tuOmenLabel, 14);
            _tuOmenLabel.raycastTarget = false;
            _tuOmenChip = chip.gameObject;
            _tuOmenChip.SetActive(false);
        }

        private VectorGraphic NewTuGraphic(string name)
        {
            var g = new GameObject(name, typeof(RectTransform)).AddComponent<VectorGraphic>();
            g.transform.SetParent(_tuRoot, false);
            S.Place(g.rectTransform, 0, 0, 1920, 1080);
            g.raycastTarget = false;
            return g;
        }

        /// <summary>
        /// 船体。絵が読めないとき (Resources に無い) は、金の縁の四角い船体で代わりにする (灯り・アンテナは同じ)。
        /// 絵は PNG にした: 船体は線と面の組み合わせが細かく (ドームのファセット・継ぎ目・縁取り)、毎フレーム頂点を作り直すより 1 枚の Image のほうが軽く、
        /// 大きさ違い (演出・札・前兆) でも同じ絵を縮めて使えるため。灯りとアンテナだけ色が動くので別の Image にした。
        /// </summary>
        private TuHull NewTuHull(Transform parent, string name)
        {
            float pivotY = 1f - TradeUfoFxDefs.HullOriginY / TradeUfoFxDefs.HullTexH;
            var h = new TuHull();
            var rt = S.Rect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, pivotY);
            rt.sizeDelta = new Vector2(TradeUfoFxDefs.HullTexW / TradeUfoFxDefs.HullPx, TradeUfoFxDefs.HullTexH / TradeUfoFxDefs.HullPx);
            h.Root = rt;
            h.Group = rt.gameObject.AddComponent<CanvasGroup>();
            h.Group.blocksRaycasts = false;
            h.Group.interactable = false;
            var sprite = IconLibrary.LoadSprite(TradeUfoFxDefs.HullSprite);
            if (sprite != null)
            {
                h.Body = S.Image(rt, "Body", sprite, Color.white, false);
                S.Stretch(h.Body.rectTransform);
            }
            else
            {
                h.Body = S.Image(rt, "Body", S.Cut(10), S.Hex(0x0F2A33), true);
                TuAt(h.Body.rectTransform, pivotY, 0, -7.5f, 224, 23);
                var rim = S.Image(h.Body.transform, "Rim", S.CutRing(10, 3), S.Gold);
                S.Stretch(rim.rectTransform);
            }
            h.Body.raycastTarget = false;
            for (int i = 0; i < h.Lights.Length; i++)
            {
                h.Lights[i] = S.Image(rt, "Light" + i, null, Color.clear, false);
                TuAt(h.Lights[i].rectTransform, pivotY, (i - 3) * 28f, -8f, 10, 8); // 縁の窓 7 つ (設計: x = i×28、y 4〜12)
            }
            h.Antenna = S.Image(rt, "Antenna", null, Color.clear, false);
            TuAt(h.Antenna.rectTransform, pivotY, 40f, 77f, 7.07f, 7.07f); // アンテナの先の菱形 (正方形を 45° 回す)
            h.Antenna.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
            return h;
        }

        /// <summary>船体の絵の原点 (船の中心) から (x, y) の位置に、中心を合わせて w×h で置く (y は上が +)。</summary>
        private static void TuAt(RectTransform rt, float pivotY, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, pivotY);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        // ================= 来たときの札の作り直し (BuildUfoLayers から) =================

        /// <summary>札の下地: 走査線の地模様と、上の薄い金のぼかし (テキストより後ろ)。</summary>
        private void BuildUfoBannerBack(Transform b)
        {
            var scan = S.Image(b, "Scan", TuScanSprite(), Color.white, false);
            scan.type = Image.Type.Tiled;
            S.Stretch(scan.rectTransform, 3, 3, 3, 3);
            var head = S.Image(b, "Glow", S.VerticalGradient(Alpha(S.Gold, 0.16f), Alpha(S.Gold, 0f)), Color.white, false);
            S.Place(head.rectTransform, 3, 3, 814, 56);
        }

        /// <summary>札の前: 左の絵の枠 (150×252)・四隅の金のブラケット・見出しの下の線・下の縁の残り時間の棒。</summary>
        private void BuildUfoBannerFront(RectTransform banner)
        {
            var b = banner.transform;
            _tuBannerGroup = banner.gameObject.AddComponent<CanvasGroup>();

            // 絵の枠: 暗い下地 + 縁 → 中は切り抜き (RectMask2D) の中に、地模様・柱・品物 (VectorGraphic) と船体
            var well = S.Image(b, "Well", S.Cut(8), S.Well);
            S.Place(well.rectTransform, TradeUfoFxDefs.WellX, TradeUfoFxDefs.WellY, TradeUfoFxDefs.WellW, TradeUfoFxDefs.WellH);
            var clip = S.Rect(well.transform, "Clip");
            S.Stretch(clip);
            clip.gameObject.AddComponent<RectMask2D>();
            var bg = S.Image(clip, "Bg", S.VerticalGradient(S.Hex(0x0F2A33), S.Hex(0x08181F)), Color.white, false);
            S.Stretch(bg.rectTransform);
            _tuIcon = new GameObject("Icon", typeof(RectTransform)).AddComponent<VectorGraphic>();
            _tuIcon.transform.SetParent(clip, false);
            S.Place(_tuIcon.rectTransform, 0, 0, TradeUfoFxDefs.WellW, TradeUfoFxDefs.WellH);
            _tuIcon.raycastTarget = false;
            _tuIconHull = NewTuHull(clip, "Hull");
            var wedge = S.Image(well.transform, "Edge", S.CutRing(8, 2), S.Line);
            S.Stretch(wedge.rectTransform);
            var count = L(well.transform, "Count", $"品 {LineUfo.Stock.Count}種類", 24, S.Gold, TextAlignmentOptions.Center);
            S.Place(count.rectTransform, 0, TradeUfoFxDefs.WellH - 36, TradeUfoFxDefs.WellW, 30);
            S.Fit(count, 14);
            count.raycastTarget = false;

            // 四隅の金のブラケット (腕 22・太さ 3・内側 8)
            TuBracketImages(b, "Corner", 8, 8, 820 - 16, 300 - 16, 22, 3, S.Gold);

            // 見出し (「交易UFOが来た！」) の下の線: 金の短い線 72 + ティールの細い線
            var l1 = S.Image(b, "TitleLine1", null, S.Gold, false);
            S.Place(l1.rectTransform, TradeUfoFxDefs.BarX, 118, 72, 2);
            var l2 = S.Image(b, "TitleLine2", null, S.Line, false);
            S.Place(l2.rectTransform, TradeUfoFxDefs.BarX + 72, 118, TradeUfoFxDefs.BarW - 72, 2);

            // 下の縁の残り時間の棒 (90 秒で減る。Design の案で、いままでの実装には無かった)
            var track = S.Image(b, "BarTrack", null, S.Hex(0x173038), false);
            S.Place(track.rectTransform, TradeUfoFxDefs.BarX, TradeUfoFxDefs.BarY, TradeUfoFxDefs.BarW, TradeUfoFxDefs.BarH);
            var fill = S.Image(track.transform, "BarFill", null, S.Gold, false);
            S.Place(fill.rectTransform, 0, 0, TradeUfoFxDefs.BarW, TradeUfoFxDefs.BarH);
            _tuBarFill = fill.rectTransform;
        }

        /// <summary>四隅の角ブラケットを Image 8 本で置く (x・y は親の左上から)。</summary>
        private static void TuBracketImages(Transform parent, string name, float x, float y, float w, float h, float arm, float th, Color col)
        {
            void Bar(float bx, float by, float bw, float bh)
            {
                var im = S.Image(parent, name, null, col, false);
                S.Place(im.rectTransform, bx, by, bw, bh);
            }
            Bar(x, y, arm, th); Bar(x, y, th, arm);
            Bar(x + w - arm, y, arm, th); Bar(x + w - th, y, th, arm);
            Bar(x, y + h - th, arm, th); Bar(x, y + h - arm, th, arm);
            Bar(x + w - arm, y + h - th, arm, th); Bar(x + w - th, y + h - arm, th, arm);
        }

        /// <summary>地模様の走査線 (横に 2px のティールのうすい線が 4px ごと。タイル貼り)。</summary>
        private static Sprite TuScanSprite()
        {
            if (s_tuScan != null) return s_tuScan;
            var px = new Color32[4];
            var line = (Color32)Alpha(S.Teal, 0.035f);
            px[0] = line; px[1] = line; px[2] = new Color32(0, 0, 0, 0); px[3] = new Color32(0, 0, 0, 0);
            s_tuScan = S.Make(px, 1, 4, Vector4.zero, FilterMode.Point, TextureWrapMode.Repeat);
            return s_tuScan;
        }

        private static Sprite s_tuScan;

        // ================= 毎フレーム =================

        /// <summary>来たとき (LineUfo.Advance が true を返したフレーム) に呼ぶ。次のフレームから ① 来た。</summary>
        private void TradeUfoArrived() => _tuArrived = true;

        /// <summary>
        /// 毎フレーム (UpdateUfo の最後から): 場面を進めて描く。
        /// running = 工場と酸素が動いている (動いていないときは時計を止める)。
        /// </summary>
        private void UpdateTradeUfoFx(bool running)
        {
            if (_tuRoot == null || _s == null) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            bool reduced = MotionPrefs.Reduced;
            bool blocked = EscapeOpen || LineOxygen.Out(_s);
            bool trading = UfoTradeOpen;
            var st = _s.UfoState;
            bool here = st == LineUfoState.Here;
            bool tick = running && !OxygenPaused;

            // ---- 場面の切り替え ----
            if (here && _tuPhase != TuPhase.Here && _tuPhase != TuPhase.Leaving) BeginTuHere(_tuArrived);
            _tuArrived = false;
            if (_tuPhase == TuPhase.Here && !here)
            {
                if (st == LineUfoState.Gone && !blocked) BeginTuLeave(reduced);
                else EndTuFx(0f); // やり直し・次の惑星・酸素切れで消えた
            }
            double diff = _s.OxygenLeft - _s.UfoAt;
            bool omenWindow = st == LineUfoState.Waiting && _s.UfoAt > 0 && !_s.ShipComplete && _s.OxygenLeft > 0 && diff > 0 && diff <= TradeUfoFxDefs.Omen + 1e-6;
            if (_tuPhase == TuPhase.None && omenWindow && !blocked && TradeUfoFxDefs.Omen - diff <= 1.5)
            {
                _tuPhase = TuPhase.Omen;
                _tuT = (float)Math.Max(0, TradeUfoFxDefs.Omen - diff);
                if (_audio != null) _audio.StartUfoOmenBgm();
            }
            else if (_tuPhase == TuPhase.Omen && (st != LineUfoState.Waiting || diff > TradeUfoFxDefs.Omen + 0.5 || _s.UfoAt <= 0))
            {
                // 来る時刻が後ろへずれた (酸素 +1分・ショップの前後を避けた) → 前兆はここまで
                if (st == LineUfoState.Waiting) EndTuFx(0.5f);
                else _tuPhase = TuPhase.None;
            }

            // ---- 時計 ----
            if (!blocked && !trading)
            {
                if (_tuPhase == TuPhase.Omen && tick) _tuT += dt;
                else if (_tuPhase == TuPhase.Here && tick) _tuE += dt;
                else if (_tuPhase == TuPhase.Leaving)
                {
                    _tuLeave += dt;
                    _tuE += dt;
                    float len = _tuLeaveReduced ? TradeUfoFxDefs.LeaveReduced : TradeUfoFxDefs.Leave;
                    if (_tuLeave >= len) EndTuFx(-1f);
                }
            }

            // ---- 札・ヒント ----
            bool show = _tuPhase != TuPhase.None && !blocked && !trading;
            if (_tuRoot.gameObject.activeSelf != show) _tuRoot.gameObject.SetActive(show);
            bool omenChip = show && _tuPhase == TuPhase.Omen && _tuT < TradeUfoFxDefs.Omen;
            if (_tuOmenChip.activeSelf != omenChip) _tuOmenChip.SetActive(omenChip);
            if (omenChip)
            {
                string text = "◆ 前兆　" + TuClock(TradeUfoFxDefs.Omen - _tuT);
                if (text != _tuOmenLabelText) { _tuOmenLabelText = text; _tuOmenLabel.text = text; }
            }
            _tuHint = TuHintText();
            UpdateTuBanner(reduced);

            if (_tuPhase == TuPhase.Here && _ufoChip != null && _ufoChip.gameObject.activeSelf) _tuChipT += dt; else _tuChipT = 0f;

            // ---- 画面のゆれ (層 1 だけ) ----
            _tuChainOffset = Vector2.zero;
            if (!reduced && show && (_tuPhase == TuPhase.Here || _tuPhase == TuPhase.Leaving))
            {
                float tb = _tuE - TradeUfoFxDefs.Stop;
                if (tb >= 0f && tb < TradeUfoFxDefs.ShakeSeconds)
                {
                    float k = 1f - tb / TradeUfoFxDefs.ShakeSeconds;
                    _tuChainOffset = new Vector2(0f, TradeUfoFxDefs.ShakePx * k * k * Mathf.Sin(tb * TradeUfoFxDefs.ShakeFreq) * MotionPrefs.ShakeScale);
                }
            }

            _tuMarks = 0;
            if (show) DrawTradeUfo(reduced);
            else if (_tuBack != null) { _tuBack.Begin(); _tuBack.End(); _tuFront.Begin(); _tuFront.End(); }
            if (_ufoBanner != null && _ufoBanner.gameObject.activeSelf) DrawUfoBannerIcon(reduced);
        }

        private void BeginTuHere(bool fresh)
        {
            _tuPhase = TuPhase.Here;
            _tuLeaveByTrade = false;
            // 来た瞬間: ① の頭から。読み込み・確かめで「もういる」ときは、いる間の途中から (来たの音と衝撃は出さない)
            _tuE = fresh ? 0f : Mathf.Max(TradeUfoFxDefs.Intro + 1f, (float)(LineUfo.StaySeconds - LineUfo.SecondsLeft(_s)));
            _tuBannerT = -1f;
            if (_audio != null) _audio.StartUfoMainBgm(!fresh);
        }

        private void BeginTuLeave(bool reduced)
        {
            _tuPhase = TuPhase.Leaving;
            _tuLeave = 0f;
            _tuLeaveReduced = reduced;
            if (_audio != null) _audio.StopUfoBgm(GameAudio.UfoBgmOutSeconds); // 去ったら 1.0 秒で消して、ふだんの曲へ
        }

        /// <summary>演出を終える。fadeSeconds = 曲を消す秒数 (負ならもう消し始めているので触らない)。</summary>
        private void EndTuFx(float fadeSeconds)
        {
            _tuPhase = TuPhase.None;
            _tuT = _tuE = _tuLeave = 0f;
            _tuBannerT = -1f;
            if (fadeSeconds >= 0f && _audio != null) _audio.StopUfoBgm(fadeSeconds);
        }

        /// <summary>OnUfoClose (交易を終える) から: 去り方を「交易を終えた」にする。</summary>
        private void TradeUfoClosedByPlayer() => _tuLeaveByTrade = true;

        /// <summary>来たときの札を出してよいか (来てから BannerDelay 秒たった。今は 0 = 来た瞬間)。</summary>
        private bool TradeUfoBannerReady => _tuPhase != TuPhase.Here || _tuE >= TradeUfoFxDefs.BannerDelay;

        private static string TuClock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds - 1e-4f));
            return $"{s / 60}:{s % 60:00}";
        }

        /// <summary>ヒントバーの UFO のひとこと (Design の案どおり)。</summary>
        private string TuHintText()
        {
            switch (_tuPhase)
            {
                case TuPhase.Omen:
                    return _tuT < TradeUfoFxDefs.Omen ? (_tuT < 3f ? "上空に未確認の信号。何かが近づいてくる……" : "信号が強くなる。まもなく交易UFOが来る") : null;
                case TuPhase.Here:
                    if (_tuE < TradeUfoFxDefs.BannerDelay + 0.001f && TradeUfoFxDefs.BannerDelay > 0f) return "交易UFOが来た！";
                    if (!_ufoLater) return "交易UFOが来た。札から交易できる（工場は動いたまま）";
                    return LineUfo.SecondsLeft(_s) <= TradeUfoFxDefs.Soon ? "交易UFOがまもなく去る" : "交易UFOが出荷の上で待っている。右上の札から交易できる";
                case TuPhase.Leaving:
                    return _tuLeaveByTrade ? "交易を終えた。UFO が帰っていく" : "交易UFOは去った";
            }
            return null;
        }

        /// <summary>来たときの札の登場 (0.3 秒で上から 20px 沈み込みながら現れる。動きを減らすときは出さない) と、残り時間の棒。</summary>
        private void UpdateTuBanner(bool reduced)
        {
            if (_ufoBanner == null || _tuBannerGroup == null) return;
            bool on = _ufoBanner.gameObject.activeSelf;
            if (on && !_tuBannerWas) _tuBannerT = 0f;
            _tuBannerWas = on;
            if (!on) return;
            if (_tuBannerT >= 0f) _tuBannerT += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float u = reduced || _tuBannerT < 0f ? 1f : Mathf.Clamp01(_tuBannerT / TradeUfoFxDefs.BannerIn);
            float e = EaseOut(u);
            _tuBannerGroup.alpha = reduced ? 1f : e;
            _ufoBanner.anchoredPosition = new Vector2(0, -(ColumnTop + 24) + TradeUfoFxDefs.BannerDrop * (1f - e));
            _ufoBanner.localScale = new Vector3(1f, reduced ? 1f : Mathf.Lerp(TradeUfoFxDefs.BannerScaleY, 1f, e), 1f);
            if (_tuBarFill != null)
                _tuBarFill.sizeDelta = new Vector2(TradeUfoFxDefs.BarW * Mathf.Clamp01((float)(LineUfo.SecondsLeft(_s) / LineUfo.StaySeconds)), TradeUfoFxDefs.BarH);
        }

        // ================= 位置 =================

        /// <summary>部品の位置を、演出の層の左上を原点とする px の四角で返す (ゆれの分は戻す)。</summary>
        private bool TuRectOf(RectTransform rt, out Rect r, bool undoChipShake = false)
        {
            r = default;
            if (rt == null || _tuRoot == null) return false;
            rt.GetWorldCorners(_tuCorners);
            Vector2 a = _tuRoot.InverseTransformPoint(_tuCorners[1]);
            Vector2 b = _tuRoot.InverseTransformPoint(_tuCorners[3]);
            var rr = _tuRoot.rect;
            r = new Rect(a.x - rr.xMin, rr.yMax - a.y, b.x - a.x, a.y - b.y);
            if (undoChipShake && _chain != null) { r.x -= _chain.anchoredPosition.x; r.y += _chain.anchoredPosition.y; }
            return true;
        }

        /// <summary>出荷の枠 (光の柱の下の端)。いちばん右の工程。</summary>
        private Rect TuPortRect(float w, float h)
        {
            var stages = _s.Layout.Stages;
            if (stages != null && stages.Count > 0 && _blocks.TryGetValue(stages[stages.Count - 1].Id, out var v) && v.Root != null
                && TuRectOf(v.Root, out var r, true) && r.width > 1f) return r;
            return new Rect(w - ChainR - 238f, BlockTop, 238f, h - BlockTop - BlockBottom);
        }

        // ================= 描く =================

        private static float Flash => MotionPrefs.FlashScale;

        private void DrawTradeUfo(bool reduced)
        {
            var size = _tuRoot.rect.size;
            float w = size.x, h = size.y;
            if (_tuBack.rectTransform.sizeDelta.x != w || _tuBack.rectTransform.sizeDelta.y != h)
            {
                S.Place(_tuBack.rectTransform, 0, 0, w, h);
                S.Place(_tuFront.rectTransform, 0, 0, w, h);
            }
            _tuBack.Begin();
            _tuFront.Begin();
            float flash = reduced ? 0f : Flash;
            Color black = Color.black;

            if (_tuPhase == TuPhase.Omen)
            {
                float t = Mathf.Clamp(_tuT, 0f, TradeUfoFxDefs.Omen);
                _tuTone.color = Alpha(black, reduced ? TradeUfoFxDefs.ToneOmenReduced : TradeUfoFxDefs.ToneOmen * TuEase(t / TradeUfoFxDefs.Omen));
                if (_tuT < TradeUfoFxDefs.Omen) DrawTuOmen(t, w, reduced, flash);
                else HideTuHull(_tuHull);
            }
            else
            {
                float e = _tuE;
                float ee = _tuPhase == TuPhase.Leaving ? _tuLeave : -1f;
                _tuTone.color = Alpha(black, reduced || e >= 1f ? 0f : TradeUfoFxDefs.ToneOmen * (1f - e));
                DrawTuHere(e, ee, w, h, reduced, flash);
            }
            _tuBack.End();
            _tuFront.End();
        }

        // ---- 前兆 ----

        private void DrawTuOmen(float t, float w, bool reduced, float flash)
        {
            var d = TradeUfoFxDefs.OmenA;
            var a = new Vector2(w - d.x, d.y);
            var bpt = new Vector2(w - TradeUfoFxDefs.OmenB.x, TradeUfoFxDefs.OmenB.y);
            float p = Mathf.Clamp01(t / TradeUfoFxDefs.Omen), pe = TuEase(p);
            var pos = Vector2.Lerp(a, bpt, pe);
            var g = _tuFront;
            HideTuHull(_tuHull);
            if (reduced)
            {
                // 止まった菱形と角だけ
                g.Diamond(pos, 7f, Alpha(S.Gold, 0.6f)); _tuMarks++;
                TuCorners(g, pos, 26f, 12f, 2f, Alpha(S.Teal, 0.5f));
                return;
            }
            // 信号 (金の菱形): 輪が出た直後だけ明るい
            float since = 99f;
            foreach (float t0 in TradeUfoFxDefs.Pings) if (t >= t0) since = Mathf.Min(since, t - t0);
            float ba = (0.35f + 0.55f * Mathf.Exp(-since * 3f) * (0.4f + 0.6f * flash)) * TuEase(t / 0.8f) + 0.2f * Mathf.Clamp01((t - 5.4f) / 0.6f);
            // 遠くの船影 (小さく薄く、だんだん見えてくる)
            float shipA = TuEase((t - 2.5f) / 3f) * 0.8f;
            if (shipA > 0.004f)
            {
                PlaceTuHull(_tuHull, pos, 0.12f + 0.08f * pe, shipA);
                SetTuLights(_tuHull, 0.3f, 0.3f, 0.3f, t, reduced, flash, shipA);
            }
            g.Diamond(new Vector2(Mathf.Round(pos.x), Mathf.Round(pos.y)), 5f + 3f * pe, Alpha(S.Gold, Mathf.Min(1f, ba))); _tuMarks++;
            // 狙いの角 (ティール。だんだん寄って、しっかり捕まえる)
            float r = Mathf.Lerp(40f, 22f, pe), la = 0.6f * TuEase((t - 1f) / 2f);
            TuCorners(g, pos, r, 12f, 2f, Alpha(S.Teal, la));
            // 四角い信号の輪 (ピポと同じ時刻。間がつまる) と、上のほうに走る混信の線
            for (int k = 0; k < TradeUfoFxDefs.Pings.Length; k++)
            {
                float t0 = TradeUfoFxDefs.Pings[k];
                TuPing(g, pos, t0, t, 1.0f, 12f, 90f + 14f * k, S.Gold, 0.55f + 0.08f * k);
                TuPing(g, pos, t0 + 0.12f, t, 0.9f, 10f, 60f + 10f * k, S.Teal, 0.35f);
                float u = (t - t0) / 0.3f;
                if (u >= 0f && u <= 1f)
                    for (int j = 0; j < 3; j++)
                        g.Rect(0, Mathf.Round(110 + ((k * 97 + j * 131) % 260)), w, 2, Alpha(S.Teal, 0.22f * (1f - u) * (0.5f + 0.5f * flash)));
            }
        }

        // ---- 来た・いる間・去る ----

        private void DrawTuHere(float e, float ee, float w, float h, bool reduced, float flash)
        {
            var port = TuPortRect(w, h);
            var hov = new Vector2(port.center.x + TradeUfoFxDefs.HoverFromPortCenter, TradeUfoFxDefs.HoverY);
            var omenB = new Vector2(w - TradeUfoFxDefs.OmenB.x, TradeUfoFxDefs.OmenB.y);
            var exit = new Vector2(w - TradeUfoFxDefs.Exit.x, TradeUfoFxDefs.Exit.y);
            bool soon = ee < 0f && _s != null && LineUfo.SecondsLeft(_s) <= TradeUfoFxDefs.Soon && LineUfo.IsHere(_s);
            float us = TradeUfoFxDefs.ShipScale;
            var back = _tuBack;
            var front = _tuFront;

            // ---- 船の位置 ----
            Vector2 pos; float s = 1f, fu = 0f; bool flying = false, leaving = false;
            if (ee >= TradeUfoFxDefs.LeaveFold && !reduced)
            {
                fu = Mathf.Clamp01((ee - TradeUfoFxDefs.LeaveFold) / (TradeUfoFxDefs.Leave - TradeUfoFxDefs.LeaveFold));
                pos = Vector2.Lerp(hov, exit, fu * fu);
                s = 1f - 0.6f * fu;
                leaving = true;
            }
            else if (e < TradeUfoFxDefs.Stop && !reduced)
            {
                fu = e / TradeUfoFxDefs.Stop;
                float v = 1f - Mathf.Pow(1f - fu, 3f);
                pos = Vector2.Lerp(omenB, hov, v);
                s = 0.1f + 0.9f * v;
                flying = true;
            }
            else
            {
                float bob = reduced ? 0f : TradeUfoFxDefs.Bob * Mathf.Sin(6.283f * (e - TradeUfoFxDefs.Stop) / TradeUfoFxDefs.Bar);
                pos = new Vector2(hov.x, hov.y + bob);
            }

            if (reduced)
            {
                // 動きを減らす: 0.4 秒で止まる位置に現れる。柱は薄く止める。灯りは真ん中だけ。去るときは 0.5 秒で消える
                float gone = ee >= 0f ? Mathf.Clamp01(ee / TradeUfoFxDefs.LeaveReduced) : 0f;
                float ra = ee >= 0f ? 1f - gone : TuEase(e / TradeUfoFxDefs.ReducedAppear);
                if (e > TradeUfoFxDefs.Beam) DrawTuBeam(back, port, hov, pos.y + TradeUfoFxDefs.HullBottom * us, 1f, 0.5f * ra, e, false, flash);
                PlaceTuHull(_tuHull, pos, us, ra);
                SetTuLights(_tuHull, 0.3f, 0.9f, 0.3f, e, true, 0f, ra);
                return;
            }

            // ---- 光の柱: 開く (Beam から 0.5 秒) → いる間 → 去る前はちらつく → 去るときはたたむ (0.35 秒) ----
            float open = ee >= 0f ? 1f - Mathf.Clamp01(ee / TradeUfoFxDefs.LeaveFold) : 1f - Mathf.Pow(1f - Mathf.Clamp01((e - TradeUfoFxDefs.Beam) / TradeUfoFxDefs.BeamOpen), 3f);
            float flick = soon ? 0.75f + 0.25f * flash * (Mathf.Sin(e * 19f) * Mathf.Sin(e * 5.3f) + 0.6f > 0f ? 1f : -1f) : 1f;
            bool settled = e > TradeUfoFxDefs.Beam + TradeUfoFxDefs.BeamOpen && ee < 0f;
            float beamTop = pos.y + TradeUfoFxDefs.HullBottom * s * us;
            if (!leaving) DrawTuBeam(back, port, new Vector2(hov.x, pos.y), beamTop, open, flick, e, settled, flash);
            if (settled) DrawTuCargo(back, port, hov.x, beamTop, e);
            if (flying) TuTrail(back, pos, omenB, s, 620f * (1f - 0.4f * fu), 1f - fu * 0.3f);
            if (leaving && fu > 0f) TuTrail(back, pos, hov, s, 520f, 1f - fu * 0.5f);

            // ---- 船体 ----
            bool bye = ee >= 0f && ee < TradeUfoFxDefs.LeaveFold && Mathf.FloorToInt(ee / TradeUfoFxDefs.StayBlink) % 2 == 0;
            PlaceTuHull(_tuHull, pos, us * s, 1f);
            if (bye) SetTuLights(_tuHull, 1f, 1f, 1f, e, false, flash, 1f);
            else TuLights(_tuHull, e, soon, flash);

            if (ee < 0f && e > TradeUfoFxDefs.Stop) TuOrbit(front, pos, s, e);
            if (ee < 0f) DrawTuArrive(front, port, hov, e, w, h, flash);
            if (ee < 0f && _tuChipT > 0f && _ufoChip != null && TuRectOf((RectTransform)_ufoChip.transform, out var chip))
            {
                // 「あとで」のあとの札の金の角ブラケット (1.6 秒周期で脈打つ。右の欄を畳んで札の位置が変わっても追う)
                float a = (0.6f + 0.3f * flash * Mathf.Sin(6.283f * _tuChipT / TradeUfoFxDefs.ChipBracketPulse)) * TuEase(_tuChipT / 0.3f);
                front.Bracket(chip.x - 8, chip.y - 8, chip.width + 16, chip.height + 16, 16, 3, Alpha(S.Gold, a));
            }
        }

        /// <summary>光の柱: 船の底の口から出荷の枠まで斜めに広がる台形。open 0〜1 で下へ伸びる。top = 船の底の y。</summary>
        private void DrawTuBeam(VectorGraphic g, Rect port, Vector2 hov, float top, float open, float a, float e, bool scan, float flash)
        {
            if (open <= 0.01f || a <= 0.004f) return;
            float bottomFull = port.yMax - TradeUfoFxDefs.BeamPortBottomGap;
            float span = Mathf.Max(1f, bottomFull - top);
            float yb = top + (bottomFull - top) * open;
            float XL(float y) => Mathf.Lerp(hov.x - TradeUfoFxDefs.BeamTopHalf, port.x + TradeUfoFxDefs.BeamPortInset, (y - top) / span);
            float XR(float y) => Mathf.Lerp(hov.x + TradeUfoFxDefs.BeamTopHalf, port.xMax - TradeUfoFxDefs.BeamPortInset, (y - top) / span);
            var teal = S.Teal;
            g.Quad(new Vector2(XL(top), top), new Vector2(XR(top), top), new Vector2(XR(yb), yb), new Vector2(XL(yb), yb),
                Alpha(teal, 0.22f * a), Alpha(teal, 0.22f * a), Alpha(teal, 0.05f * a), Alpha(teal, 0.05f * a));
            g.Ribbon(new Vector2(XL(top), top), new Vector2(XL(yb), yb), 2f, Alpha(teal, 0.45f * a), Alpha(teal, 0.45f * a));
            g.Ribbon(new Vector2(XR(top), top), new Vector2(XR(yb), yb), 2f, Alpha(teal, 0.45f * a), Alpha(teal, 0.45f * a));
            // 中心の芯 (濃い)
            float k = TradeUfoFxDefs.BeamCore;
            float CL(float y) => hov.x + (XL(y) - hov.x) * k;
            float CR(float y) => hov.x + (XR(y) - hov.x) * k;
            g.Quad(new Vector2(CL(top), top), new Vector2(CR(top), top), new Vector2(CR(yb), yb), new Vector2(CL(yb), yb), Alpha(teal, 0.07f * a));
            // 下の光の溜まり
            float py = yb - TradeUfoFxDefs.BeamPool;
            if (py > top)
                g.Quad(new Vector2(XL(py), py), new Vector2(XR(py), py), new Vector2(XR(yb), yb), new Vector2(XL(yb), yb),
                    Alpha(teal, 0f), Alpha(teal, 0f), Alpha(teal, 0.16f * a * open), Alpha(teal, 0.16f * a * open));
            if (!scan) return;
            // 両端を走る四角 (8 組)
            for (int q = 0; q < 8; q++)
            {
                float uu = (e * 0.8f + q / 8f) % 1f;
                float yy = Mathf.Lerp(top + 6f, yb, uu);
                float al = 0.8f * a * Mathf.Min(1f, uu / 0.08f) * Mathf.Min(1f, (1f - uu) / 0.1f);
                g.Rect(Mathf.Round(XL(yy) - 1), Mathf.Round(yy - 3), 6, 6, Alpha(teal, al));
                g.Rect(Mathf.Round(XR(yy) - 5), Mathf.Round(yy - 3), 6, 6, Alpha(teal, al));
                _tuMarks += 2;
            }
            // 走査線: 1 拍ごとに 1 本、柱の中を上から下へ (BGM の拍と同じ)
            int k1 = Mathf.FloorToInt(e / TradeUfoFxDefs.Beat);
            for (int kk = k1 - 1; kk <= k1; kk++)
            {
                float u = (e - kk * TradeUfoFxDefs.Beat) / (TradeUfoFxDefs.Beat * 1.6f);
                if (u < 0f || u > 1f) continue;
                float y = Mathf.Lerp(top + 8f, yb, u);
                if (y > yb) continue;
                g.Rect(Mathf.Round(XL(y) + 2), Mathf.Round(y), Mathf.Round(XR(y) - XL(y) - 4f), 3, Alpha(teal, 0.5f * a * (1f - u)));
            }
        }

        /// <summary>品物の行き来: 小節の頭に金の菱形 (Cr) が上へ、小節の半ばにティールの四角 (品物) が下へ。柱の中だけ。</summary>
        private void DrawTuCargo(VectorGraphic g, Rect port, float x, float top, float e)
        {
            float yb = port.yMax - 40f;
            int k1 = Mathf.FloorToInt(e / TradeUfoFxDefs.Bar);
            for (int k = k1 - 1; k <= k1; k++)
            {
                float u = (e - k * TradeUfoFxDefs.Bar) / 1.4f;
                if (u >= 0f && u <= 1f)
                {
                    float y = Mathf.Lerp(yb, top + 24f, TuEase(u));
                    g.Diamond(new Vector2(x, Mathf.Round(y)), 11f, Alpha(S.Gold, 0.8f * Mathf.Min(1f, u / 0.1f) * Mathf.Min(1f, (1f - u) / 0.15f))); _tuMarks++;
                }
                float v = (e - k * TradeUfoFxDefs.Bar - TradeUfoFxDefs.Bar / 2f) / 1.4f;
                if (v >= 0f && v <= 1f)
                {
                    float y2 = Mathf.Lerp(top + 24f, yb, TuEase(v));
                    float q = 18f, al = 0.8f * Mathf.Min(1f, v / 0.1f) * Mathf.Min(1f, (1f - v) / 0.15f);
                    g.Rect(x - q / 2f, Mathf.Round(y2 - q / 2f), q, q, Alpha(S.Teal, al * 0.35f));
                    g.Bracket(x - q / 2f, Mathf.Round(y2 - q / 2f), q, q, 4, 2, Alpha(S.Teal, al)); _tuMarks++;
                }
            }
        }

        /// <summary>船の底のまわりを左右にまわる金の菱形 6 つ (奥は暗く小さい)。</summary>
        private void TuOrbit(VectorGraphic g, Vector2 pos, float s, float e)
        {
            for (int k = 0; k < TradeUfoFxDefs.OrbitCount; k++)
            {
                float ph = e * 1.6f + k / (float)TradeUfoFxDefs.OrbitCount * 6.283f;
                float sn = Mathf.Sin(ph), cs = Mathf.Cos(ph);
                g.Diamond(new Vector2(Mathf.Round(pos.x + cs * 170f * s), Mathf.Round(pos.y + (36f + sn * 12f) * s * TradeUfoFxDefs.ShipScale)), sn > 0f ? 5f : 3f, Alpha(S.Gold, sn > 0f ? 0.85f : 0.35f));
                _tuMarks++;
            }
        }

        /// <summary>進む向きの逆に金の筋 5 本 (飛んでくる・飛び去る)。</summary>
        private void TuTrail(VectorGraphic g, Vector2 p, Vector2 from, float s, float len, float a)
        {
            Vector2 dv = p - from;
            float dl = dv.magnitude;
            if (dl < 0.5f) return;
            Vector2 n = dv / dl;
            float[][] q = { new[] { 0f, 8f, 1f }, new[] { 30f, 4f, 0.6f }, new[] { -30f, 4f, 0.6f }, new[] { 60f, 2f, 0.4f }, new[] { -60f, 2f, 0.4f } };
            foreach (var l in q)
            {
                Vector2 off = new Vector2(-n.y, n.x) * l[0] * s;
                Vector2 start = p + off - n * 90f * s;
                g.Ribbon(start, start - n * len, l[1], Alpha(S.Gold, 0.75f * a * l[2]), Alpha(S.Gold, 0f));
            }
        }

        /// <summary>来た: 光の柱の鈴のきらめき・止まった衝撃 (ブレーキの筋・角ブラケット・四角い輪 3 つ・白い閃光)・入場の共通演出・出荷の枠のブラケット。</summary>
        private void DrawTuArrive(VectorGraphic g, Rect port, Vector2 hov, float e, float w, float h, float flash)
        {
            // 入場の共通演出 (ティール): 全面の薄い閃光・四隅の角が外へ・走査線が上から下へ
            float u0 = Mathf.Clamp01(e / 1.1f);
            if (flash > 0f) g.Rect(0, 0, w, h, Alpha(S.Teal, TradeUfoFxDefs.FlashPeak * flash * Mathf.Pow(1f - Mathf.Clamp01(e / 0.7f), 2f)));
            if (u0 < 1f) g.Bracket(12, 12, w - 24, h - 24, 120f + 60f * u0, 4, Alpha(S.Teal, 0.9f * (1f - u0)));
            float v0 = e / 0.8f;
            if (v0 >= 0f && v0 <= 1f)
            {
                float y = v0 * h;
                g.Rect(0, y - 1, w, 2, Alpha(S.Teal, 0.8f));
                g.Quad(new Vector2(0, y - 60), new Vector2(w, y - 60), new Vector2(w, y), new Vector2(0, y), Alpha(S.Teal, 0f), Alpha(S.Teal, 0f), Alpha(S.Teal, 0.28f), Alpha(S.Teal, 0.28f));
            }
            // 光の柱が開くときの鈴: 柱の中に十字のきらめき 6 つ
            for (int k = 0; k < 6; k++)
            {
                float age = e - (TradeUfoFxDefs.ShimmerFrom + TradeUfoFxDefs.ShimmerEvery * k);
                if (age < 0f || age > 0.7f) continue;
                float a = 0.85f * Mathf.Pow(1f - age / 0.7f, 1.4f) * (0.5f + 0.5f * flash);
                float side = k % 2 == 0 ? -1f : 1f, jx = (k * 37) % 14, dy = 70f + k * 62f;
                float gx = hov.x + side * (24f + jx + k * 6f), gy = hov.y + dy, gs = 8f + k;
                g.Rect(Mathf.Round(gx - 1), Mathf.Round(gy - gs), 2, gs * 2, Alpha(S.Text, a));
                g.Rect(Mathf.Round(gx - gs), Mathf.Round(gy - 1), gs * 2, 2, Alpha(S.Text, a));
                _tuMarks++;
            }
            // 止まった瞬間: 左右へ金のブレーキの筋・船のまわりに角ブラケット
            float b = e - TradeUfoFxDefs.Stop;
            if (b >= 0f && b < 0.6f)
            {
                float u = b / 0.6f, len = 420f * (1f - Mathf.Pow(1f - Mathf.Clamp01(b / 0.35f), 3f)), a = 0.85f * (1f - u);
                g.Rect(hov.x - 225f - len, hov.y + 6f, len, 5, Alpha(S.Gold, a));
                g.Rect(hov.x + 225f, hov.y + 6f, len, 5, Alpha(S.Gold, a));
                g.Rect(hov.x - 200f - len * 0.7f, hov.y - 30f, len * 0.7f, 3, Alpha(S.Gold, a * 0.6f));
                g.Rect(hov.x + 200f, hov.y - 30f, len * 0.7f, 3, Alpha(S.Gold, a * 0.6f));
                g.Bracket(hov.x - 250f, hov.y - 140f, 500, 200, 32, 4, Alpha(S.Gold, 0.95f * (1f - u)));
            }
            // 衝撃: 四角い輪が 3 つ、船の位置から画面いっぱいへ (金・ティール・白)。全面の白い閃光 (光の点滅の設定にしたがう)
            TuPing(g, hov, TradeUfoFxDefs.Stop, e, 0.9f, 80f, 900f, S.Gold, 0.75f);
            TuPing(g, hov, TradeUfoFxDefs.Stop + 0.08f, e, 0.85f, 60f, 700f, S.Teal, 0.55f);
            TuPing(g, hov, TradeUfoFxDefs.Stop + 0.16f, e, 0.8f, 40f, 500f, S.Text, 0.4f);
            if (b >= 0f && b < TradeUfoFxDefs.FlashSeconds)
                g.Rect(0, 0, w, h, Alpha(S.Text, TradeUfoFxDefs.FlashPeak * flash * Mathf.Pow(1f - b / TradeUfoFxDefs.FlashSeconds, 2f)));
            // 柱が下まで届いたら、出荷の枠にティールの角ブラケット (ここで交易する)
            float pb = e - (TradeUfoFxDefs.Beam + TradeUfoFxDefs.BeamOpen);
            if (pb >= 0f && pb < 0.9f)
                g.Bracket(port.x - 6, port.y - 6, port.width + 12, port.height + 12, 40, 3, Alpha(S.Teal, 0.8f * (1f - pb / 0.9f)));
        }

        /// <summary>四角い信号の輪 (丸い波紋の代わりに、角ブラケットで描く)。</summary>
        private static void TuPing(VectorGraphic g, Vector2 c, float t0, float t, float dur, float s0, float s1, Color col, float a0)
        {
            float u = (t - t0) / dur;
            if (u < 0f || u > 1f) return;
            float s = Mathf.Lerp(s0, s1, 1f - Mathf.Pow(1f - u, 3f));
            float a = a0 * Mathf.Pow(1f - u, 1.3f) * Mathf.Min(1f, u / 0.05f);
            g.Bracket(Mathf.Round(c.x - s), Mathf.Round(c.y - s), Mathf.Round(s * 2f), Mathf.Round(s * 2f), Mathf.Max(6f, Mathf.Round(s * 0.4f)), s > 150f ? 3f : 2f, Alpha(col, a));
        }

        /// <summary>狙いの角 (四隅の L 字)。</summary>
        private static void TuCorners(VectorGraphic g, Vector2 c, float r, float arm, float th, Color col)
        {
            if (col.a <= 0.004f) return;
            g.Bracket(c.x - r, c.y - r, r * 2f, r * 2f, arm, th, col);
        }

        // ---- 船体の置き方・灯り ----

        private void PlaceTuHull(TuHull h, Vector2 pos, float scale, float alpha)
        {
            if (h == null) return;
            if (!h.Root.gameObject.activeSelf) h.Root.gameObject.SetActive(true);
            h.Root.anchoredPosition = new Vector2(Mathf.Round(pos.x), -Mathf.Round(pos.y));
            h.Root.localScale = new Vector3(scale, scale, 1f);
            h.Group.alpha = alpha;
        }

        private static void HideTuHull(TuHull h)
        {
            if (h != null && h.Root.gameObject.activeSelf) h.Root.gameObject.SetActive(false);
        }

        /// <summary>灯り 3 組 (7 つの窓は 左→右 に 0・1・2・0・1・2・0 の組) とアンテナの先の菱形の色。</summary>
        private void SetTuLights(TuHull h, float l0, float l1, float l2, float t, bool reduced, float flash, float alpha)
        {
            if (h == null) return;
            for (int i = 0; i < h.Lights.Length; i++)
            {
                int grp = i % 3; // 左から 7 つの窓 → 組 0,1,2,0,1,2,0 (モックの lit[(i+3)%3] と同じ)
                float l = grp == 0 ? l0 : grp == 1 ? l1 : l2;
                var c = l > 0.8f ? S.Text : S.Gold;
                c.a = 0.25f + 0.75f * l;
                h.Lights[i].color = c;
            }
            // アンテナの先: 1 秒ごとに光る。光の点滅 0% / 動きを減らすときは点滅せず中くらいで止める
            float bl = reduced ? 0.7f : Mathf.Lerp(0.7f, Mathf.Sin(6.283f * t) > 0.3f ? 1f : 0.35f, flash);
            var ac = bl > 0.9f ? S.Text : S.Gold;
            ac.a = 0.9f * bl;
            h.Antenna.color = ac;
        }

        /// <summary>灯り: 8 分音符ごとに左→右へ順に光る (去る前は倍の速さ)。ピポ (BGM の BEEPS・止まった瞬間の 2 回) で 3 つとも白く光る。</summary>
        private void TuLights(TuHull h, float e, bool fast, float flash)
        {
            int st = Mathf.FloorToInt(e / (TradeUfoFxDefs.Beat / (fast ? 4f : 2f))) % 3;
            float[] l = { 0.2f, 0.2f, 0.2f };
            l[st] = 0.9f;
            bool beep = false;
            float lp = e - TradeUfoFxDefs.Intro;
            if (lp >= TradeUfoFxDefs.Stop) // モックと同じく、来たの 1 小節 + 止まるまでの分を過ぎてから
            {
                lp %= TradeUfoFxDefs.Loop;
                foreach (var bp in TradeUfoFxDefs.Beeps)
                {
                    float t = bp[0] * TradeUfoFxDefs.Bar + bp[1] * TradeUfoFxDefs.Beat;
                    if (lp >= t && lp < t + TradeUfoFxDefs.BeepSeconds) beep = true;
                }
            }
            float sb = e - TradeUfoFxDefs.Stop; // 止まった瞬間のあいさつ「ピポ」2 回
            if ((sb >= 0f && sb < TradeUfoFxDefs.BeepSeconds) || (sb >= 0.25f && sb < 0.25f + TradeUfoFxDefs.BeepSeconds)) beep = true;
            if (beep) { l[0] = l[1] = l[2] = 1f; }
            if (flash < 1f) for (int i = 0; i < 3; i++) l[i] = 0.3f + (l[i] - 0.3f) * (0.4f + 0.6f * flash);
            SetTuLights(h, l[0], l[1], l[2], e, false, flash, 1f);
        }

        // ================= 来たときの札の絵の枠 =================

        /// <summary>札の左の絵の枠 (150×252): 暗い下地・格子・星 (四角)・光の柱・品物の行き来・船体 (演出と同じ絵を小さく)。</summary>
        private void DrawUfoBannerIcon(bool reduced)
        {
            if (_tuIcon == null) return;
            float e = _tuPhase == TuPhase.None ? 0f : _tuE;
            const float wc = 150f, hc = 252f, cx = 75f, hy = 64f;
            float by = hy + 27f, fl = hc - 40f, hw0 = 18f, hw1 = 64f;
            var g = _tuIcon;
            g.Begin();
            var teal = S.Teal;
            for (int x = 15; x < wc; x += 15) g.Rect(x, 0, 1, hc, Alpha(teal, 0.07f));
            for (int y = 14; y < hc; y += 14) g.Rect(0, y, wc, 1, Alpha(teal, 0.07f));
            // 星 (四角): 16 個。ゆっくり瞬く
            for (int i = 0; i < 16; i++)
            {
                float rx = Hash01(i * 3 + 1), ry = Hash01(i * 3 + 2), rp = Hash01(i * 3 + 3);
                float per = 1.2f + rx * 1.6f, ph = rp * 6.28f;
                float a = reduced ? 0.5f : 0.25f + 0.6f * (0.5f + 0.5f * Mathf.Sin(6.283f * e / per + ph));
                g.Rect(Mathf.Round(rx * 148f), Mathf.Round(ry * 88f), rp < 0.3f ? 3 : 2, rp < 0.3f ? 3 : 2, Alpha(rp < 0.3f ? S.Text : S.Gold, a));
            }
            // 光の柱 (船の底から下の台へ広がる)
            float Edge(float yy, float sd) => cx + sd * (hw0 + (hw1 - hw0) * (yy - by) / (fl - by));
            g.Quad(new Vector2(Edge(by, -1), by), new Vector2(Edge(by, 1), by), new Vector2(Edge(fl, 1), fl), new Vector2(Edge(fl, -1), fl),
                Alpha(teal, 0.34f), Alpha(teal, 0.34f), Alpha(teal, 0.06f), Alpha(teal, 0.06f));
            g.Ribbon(new Vector2(Edge(by, -1), by), new Vector2(Edge(fl, -1), fl), 1f, Alpha(teal, 0.6f), Alpha(teal, 0.6f));
            g.Ribbon(new Vector2(Edge(by, 1), by), new Vector2(Edge(fl, 1), fl), 1f, Alpha(teal, 0.6f), Alpha(teal, 0.6f));
            g.Rect(cx - hw1, fl, hw1 * 2f, 2, Alpha(teal, 0.7f));
            for (int k = -3; k <= 3; k++) g.Rect(cx + k * 20f - 1f, fl, 2, 6, Alpha(teal, 0.7f));
            // 品物: 金の菱形 (Cr) が上へ、ティールの四角 (品物) が下へ
            if (!reduced)
            {
                float u1 = (e * 0.7f) % 1f, u2 = (e * 0.7f + 0.5f) % 1f;
                float FA(float u) => Mathf.Min(1f, u / 0.1f) * Mathf.Min(1f, (1f - u) / 0.15f);
                g.Diamond(new Vector2(cx - 10f, Mathf.Round(fl - 4f - (fl - by - 20f) * u1)), 5f, Alpha(S.Gold, 0.9f * FA(u1)));
                float yy = by + 10f + (fl - by - 20f) * u2;
                g.Rect(cx + 10f - 4f, Mathf.Round(yy - 4f), 8, 8, Alpha(teal, 0.4f * FA(u2)));
                g.Bracket(cx + 10f - 4f, Mathf.Round(yy - 4f), 8, 8, 3, 1, Alpha(teal, 0.9f * FA(u2)));
            }
            g.End();
            float bob = reduced ? 0f : 2f * Mathf.Sin(6.283f * e / TradeUfoFxDefs.Bar);
            PlaceTuHull(_tuIconHull, new Vector2(cx, hy + bob), 0.52f, 1f);
            TuLights(_tuIconHull, e, false, reduced ? 0f : Flash);
            if (reduced) SetTuLights(_tuIconHull, 0.3f, 0.9f, 0.3f, e, true, 0f, 1f);
        }

        /// <summary>0〜1 のはんぱな値 (番号ごとに毎回同じ。星の並びを決める)。</summary>
        private static float Hash01(int n)
        {
            unchecked
            {
                uint x = (uint)n * 2654435761u;
                x ^= x >> 15; x *= 2246822519u; x ^= x >> 13;
                return (x & 0xFFFF) / 65535f;
            }
        }

        // ================= 確かめ用 =================

        /// <summary>ufo:fx:omen[:秒] / here[:秒] / soon / leave[:time|trade[:秒]] — 演出の場面と時計を指定する (確かめ・UI プローブ用)。</summary>
        private void ProbeUfoFx(string[] p)
        {
            string a = p.Length > 2 ? p[2] : "";
            float v = p.Length > 3 && float.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float f) ? f : -1f;
            switch (a)
            {
                case "omen":
                    // 来る時刻を「酸素の残り - 6 秒」にして前兆の窓に入れる (来たら交易UFO の確かめと同じ)
                    _s.UfoState = LineUfoState.Waiting;
                    _s.UfoAt = _s.OxygenLeft - TradeUfoFxDefs.Omen + 0.01;
                    _ufoLater = false;
                    UpdateTradeUfoFx(false);
                    if (v >= 0f) _tuT = Mathf.Min(v, TradeUfoFxDefs.Omen - 0.01f);
                    break;
                case "here":
                    LineUfo.ArriveNow(_s);
                    _ufoLater = false;
                    TradeUfoArrived();
                    UpdateTradeUfoFx(false);
                    if (v >= 0f) _tuE = v;
                    break;
                case "soon":
                    _s.UfoState = LineUfoState.Here;
                    _s.UfoAt = _s.OxygenLeft - (LineUfo.StaySeconds - 9.0);
                    if (_tuPhase != TuPhase.Here) { _tuArrived = false; UpdateTradeUfoFx(false); }
                    _tuE = (float)(LineUfo.StaySeconds - 9.0) + (v >= 0f ? v : 0f);
                    break;
                case "leave":
                    if (!LineUfo.IsHere(_s)) { LineUfo.ArriveNow(_s); _tuArrived = true; UpdateTradeUfoFx(false); }
                    _tuE = 8f;
                    if (p.Length > 3 && p[3] == "trade") _tuLeaveByTrade = true;
                    _s.UfoState = LineUfoState.Gone;
                    UpdateTradeUfoFx(false);
                    float lv = p.Length > 4 && float.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float f2) ? f2 : -1f;
                    if (lv >= 0f) _tuLeave = lv;
                    break;
            }
        }

        private void AppendTradeUfoFxJson(StringBuilder sb)
        {
            string inv(float x) => x.ToString("0.###", CultureInfo.InvariantCulture);
            sb.Append(",\"ufoFx\":{\"phase\":\"").Append(_tuPhase.ToString()).Append('"')
              .Append(",\"t\":").Append(inv(_tuT)).Append(",\"e\":").Append(inv(_tuE)).Append(",\"leave\":").Append(inv(_tuLeave))
              .Append(",\"shake\":").Append(inv(_tuChainOffset.y)).Append(",\"marks\":").Append(_tuMarks)
              .Append(",\"visible\":").Append(_tuRoot != null && _tuRoot.gameObject.activeSelf ? "true" : "false")
              .Append(",\"omenChip\":").Append(_tuOmenChip != null && _tuOmenChip.activeSelf ? "true" : "false")
              .Append(",\"hint\":\"").Append(_tuHint == null ? "" : _tuHint.Replace("\"", "'")).Append('"')
              .Append(",\"bgm\":\"").Append(_audio != null ? _audio.UfoBgmNow : "none").Append("\"}");
        }
    }
}

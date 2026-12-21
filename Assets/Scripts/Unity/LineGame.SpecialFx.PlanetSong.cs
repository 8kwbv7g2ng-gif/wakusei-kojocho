using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Bgm;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>惑星の歌の専用演出の数値 (Issue #264・#358)。Claude Design のモック Tools/design-mock-event-fx/index.html の「惑星の歌」と同じ値 (単位 px・秒)。</summary>
    public static class PlanetSongFxDefs
    {
        // 時間 (BGM と同じ時刻)
        public const float OmenSeconds = 6f;
        public const float BarSeconds = 3.2f, LoopSeconds = 12.8f; // 来た 1 小節 / ループ 4 小節
        public static readonly float[] OmenPulses = { 2.0f, 3.4f, 4.4f, 5.1f, 5.6f };
        public static readonly float[] ArriveWaves = { 0f, 0.45f, 0.9f };
        public static readonly float[] Harp = { 1.2f, 1.42f, 1.64f, 1.86f, 2.08f, 2.3f, 2.52f, 2.74f };
        /// <summary>前兆の旋律の頭 (時刻, MIDI)。D5 F#5 A5 B5。</summary>
        public static readonly float[,] OmenNotes = { { 1.2f, 74 }, { 2.6f, 78 }, { 3.8f, 81 }, { 4.9f, 83 } };
        /// <summary>旋律 12 音 (開始, MIDI, 長さ)。モックと Tools/bgm-proto/make_bgm_planetsong.py の表と同じ。</summary>
        public static readonly float[,] Melody =
        {
            { 0, 74, .8f }, { .8f, 78, .8f }, { 1.6f, 81, 1.4f }, { 3.2f, 83, .8f }, { 4, 81, .8f }, { 4.8f, 78, 1.4f },
            { 6.4f, 76, .8f }, { 7.2f, 78, .8f }, { 8, 81, .8f }, { 8.8f, 83, .8f }, { 9.6f, 86, 1.4f }, { 11.2f, 81, 1.4f },
        };

        // 画面の座標 (1920x1080。左上が原点・下向きが +y。モックと同じ)
        public const float RefW = 1920f, RefH = 1080f;
        public const float WaveX = 960f, WaveY = 1100f; // 山形の波の中心 (画面の下の外。上半分だけ見える)
        public const float NoteX0 = 220f, NoteDx = 215f;

        // 前兆
        public const int Twinkles = 22;
        public const float GlowW = 1280f, GlowH = 640f, GlowAlpha = 0.26f;
        public const float ToneMax = 0.06f;
        public const float CornerDx = 250f, CornerFromBottom = 14f;
        public const float PulseSeconds = 2.2f;

        // 来たとき
        public const float StaffSeconds = 1.3f;
        public const int Particles = 14;
        public const float EntranceFlash = 0.22f, EntranceBracketSeconds = 1.1f, EntranceScanSeconds = 0.8f;

        // 効いている間
        public const float AmbientFrom = 2.0f, AmbientRamp = 1.2f, ShopBracketFrom = 0.25f, ShopBracketPulse = 1.6f;
        // 終わり
        public const float EndSeconds = 1.0f, EndWaveSeconds = 0.9f, EndBracketSeconds = 0.6f, EndHintSeconds = 4f;
    }

    /// <summary>
    /// 惑星の歌の専用演出 (Issue #358。仕様 Tools/design-mock-event-fx/spec.md の「惑星の歌」)。
    /// 前兆 (6 秒) → ① 来たとき → ② 効いている間 (次のスキルショップが開くまで) → ③ 終わり (ショップが開いた)。
    /// 時計は Core の状態から決める: 前兆は SpecialLeft、来たときは「来た」ポップアップを閉じた時刻、効いている間は SongNext、終わりは SongNext が SongNow に変わった瞬間。
    /// 絵は金 (レアの色) と、入場の共通部分のティール。筋・角ブラケット・走査線・四角と菱形の粒だけ。画面はいつも触れる (raycastTarget = false)。
    /// 「動きを減らす」: 波と音符は止め、金の山形 3 本と金ブラケットを静止で出す。光の点滅は MotionPrefs.FlashScale で弱める。
    /// </summary>
    public sealed partial class LineGame
    {
        private sealed class PsWave { public Image A, B; }
        private sealed class PsNote { public Image Head, Stem; }
        private sealed class PsTwinkle { public float X, Y, Per, Ph, Tin, Vy; public bool Cross; public Image Img; }

        private RectTransform _psRoot, _psTagRt;
        private Image _psTone, _psGlow, _psFloor, _psBand, _psTagBack;
        private TextMeshProUGUI _psTag;
        private readonly Image[] _psCornerBars = new Image[4];
        private readonly Image[] _psStaff = new Image[5];
        private readonly Image[] _psPart = new Image[PlanetSongFxDefs.Particles];
        private readonly float[,] _psPartInfo = new float[PlanetSongFxDefs.Particles, 8]; // 出る時刻, x, vx, vy, 大きさ, 菱形, 寿命, 白
        private PsWave[] _psWaves;
        private PsNote[] _psNotes;
        private PsTwinkle[] _psTw;
        private BhBracket _psShopBk;
        private int _psWaveN, _psNoteN;
        private static Sprite _psTriangle;

        // 状態
        private bool _psOmenOn;       // 前兆の曲と絵を出している
        private bool _psWaitArrive;   // 前兆が終わって「来た」ポップアップを閉じるのを待っている
        private bool _psArrived;      // 来た〜効いている (SongNext が立っている間)
        private float _psE0;          // 来た時刻 (unscaledTime)
        private float _psEndAt = -1f; // ショップが開いた時刻
        private float _psEndHintUntil;
        private int _psHintKey;

        private static float PsCl(float u) => Mathf.Clamp01(u);
        private static float PsEase(float u) { u = PsCl(u); return u * u * (3 - 2 * u); }
        private static float PsEo(float u) { u = PsCl(u); return 1 - (1 - u) * (1 - u) * (1 - u); }

        /// <summary>モックの座標 (1920x1080・左上原点) → 演出の層の座標 (中央原点。下と左右中央を基準にし、21:9 でも下の中央に出る)。</summary>
        private Vector2 PsP(float x, float y) => new Vector2(x - PlanetSongFxDefs.RefW * 0.5f, (PlanetSongFxDefs.RefH - y) - FxHalf.y);

        private Image PsImage(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var img = S.Image(parent, name, sprite, color, false);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            return img;
        }

        private static Sprite PsTriangleSprite()
        {
            if (_psTriangle != null) return _psTriangle;
            // 頂点が上の三角。下が濃く、上へ薄くなる (丸い光にはしない)
            const int w = 128, h = 64;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float v = (y + 0.5f) / h; // 0 = 下
                float half = (1 - v) * 0.5f;
                float d = Mathf.Abs((x + 0.5f) / w - 0.5f);
                float edge = Mathf.Clamp01((half - d) * w * 0.5f); // 縁を少しなめらかに
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * (1 - v) * edge));
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            _psTriangle = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return _psTriangle;
        }

        // ================= 作る =================

        private void BuildPlanetSongFx()
        {
            _psRoot = S.Rect(_spFxRoot, "PlanetSong");
            S.Stretch(_psRoot);
            _psTone = PsImage(_psRoot, "Tone", new Color(0, 0, 0, 0));
            S.Stretch(_psTone.rectTransform);
            _psGlow = PsImage(_psRoot, "OmenGlow", Alpha(S.Gold, 0f), PsTriangleSprite());
            _psFloor = PsImage(_psRoot, "ArriveFloor", Alpha(S.Gold, 0f), S.VerticalGradient(new Color(1, 1, 1, 0), Color.white));
            _psBand = PsImage(_psRoot, "PulseBand", Alpha(S.Gold, 0f), S.VerticalGradient(new Color(1, 1, 1, 0), Color.white));
            for (int i = 0; i < _psCornerBars.Length; i++) _psCornerBars[i] = PsImage(_psRoot, "Corner" + i, Color.clear);
            for (int i = 0; i < _psStaff.Length; i++) _psStaff[i] = PsImage(_psRoot, "Staff" + i, Color.clear);
            _psWaves = new PsWave[22];
            for (int i = 0; i < _psWaves.Length; i++)
                _psWaves[i] = new PsWave { A = PsImage(_psRoot, "WaveL", Color.clear), B = PsImage(_psRoot, "WaveR", Color.clear) };
            _psNotes = new PsNote[24];
            for (int i = 0; i < _psNotes.Length; i++)
            {
                var n = new PsNote { Head = PsImage(_psRoot, "NoteHead", Color.clear), Stem = PsImage(_psRoot, "NoteStem", Color.clear) };
                n.Head.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f); // 菱形
                _psNotes[i] = n;
            }
            for (int i = 0; i < _psPart.Length; i++) _psPart[i] = PsImage(_psRoot, "Part", Color.clear);
            // 前兆の小さな四角 (またたく)。位置はモックと同じ乱数の種 (264) で決める
            var rng = new System.Random(264);
            _psTw = new PsTwinkle[PlanetSongFxDefs.Twinkles];
            for (int i = 0; i < _psTw.Length; i++)
            {
                _psTw[i] = new PsTwinkle
                {
                    X = Mathf.Round(220 + (float)rng.NextDouble() * 1480), Y = Mathf.Round(520 + (float)rng.NextDouble() * 530),
                    Per = 1.4f + (float)rng.NextDouble() * 1.2f, Ph = (float)rng.NextDouble() * 6.28f, Tin = 0.2f + (float)rng.NextDouble() * 4.8f,
                    Vy = 5 + (float)rng.NextDouble() * 5, Cross = i % 4 == 0,
                };
                _psTw[i].Img = PsImage(_psRoot, "Twinkle", Color.clear);
            }
            // 来たときの金の粒 14 個 (3 つの波に分けて出す)
            for (int i = 0; i < _psPart.Length; i++)
            {
                float t0 = PlanetSongFxDefs.ArriveWaves[i % 3] + (i % 5) * 0.03f;
                _psPartInfo[i, 0] = t0;
                _psPartInfo[i, 1] = PlanetSongFxDefs.WaveX + ((float)rng.NextDouble() * 2 - 1) * 420f;
                _psPartInfo[i, 2] = ((float)rng.NextDouble() * 2 - 1) * 140f;
                _psPartInfo[i, 3] = -(520 + (float)rng.NextDouble() * 520);
                _psPartInfo[i, 4] = rng.NextDouble() < 0.5 ? 4 : 6;
                _psPartInfo[i, 5] = rng.NextDouble() < 0.4 ? 1 : 0;
                _psPartInfo[i, 6] = 0.9f + (float)rng.NextDouble() * 0.6f;
                _psPartInfo[i, 7] = rng.NextDouble() < 0.2 ? 1 : 0;
            }
            _psShopBk = new BhBracket();
            for (int i = 0; i < _psShopBk.Bars.Length; i++) _psShopBk.Bars[i] = PsImage(_psRoot, "ShopBar", Color.clear);
        }

        /// <summary>ヒントバーの右端の前兆の札 (モック #omenchip。幅 300・高さ 56)。右の札 (フルライン・施設ブースト・プロトコル) の上に重ねる。</summary>
        private void BuildPlanetSongTag(RectTransform hint)
        {
            _psTagBack = S.Image(hint, "PlanetSongTag", S.Cut(6), S.Hex(0x0B1F27));
            _psTagRt = _psTagBack.rectTransform;
            _psTagRt.anchorMin = _psTagRt.anchorMax = _psTagRt.pivot = new Vector2(1, 0.5f);
            _psTagRt.anchoredPosition = new Vector2(-8, 0);
            _psTagRt.sizeDelta = new Vector2(300, 56);
            var edge = S.Image(_psTagRt, "Edge", S.CutRing(6, 2), S.Teal);
            S.Stretch(edge.rectTransform);
            _psTag = L(_psTagRt, "Text", "", 24, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_psTag.rectTransform, 8, 2, 8, 2);
            _psTagRt.gameObject.SetActive(false);
        }

        // ================= 毎フレームの絵の部品 =================

        private void PsBar(Image img, Vector2 center, float len, float th, float angle, Color c)
        {
            if (c.a <= 0.004f) { if (img.gameObject.activeSelf) img.gameObject.SetActive(false); return; }
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            var rt = img.rectTransform;
            rt.anchoredPosition = center;
            rt.sizeDelta = new Vector2(len, th);
            rt.localRotation = Quaternion.Euler(0, 0, angle);
            img.color = c;
        }

        /// <summary>山形の波 1 本 (中心 (WaveX, WaveY) の菱形の上半分 = 「^」)。直線と斜めだけ。</summary>
        private void PsWave_(float r, float th, Color col, float a)
        {
            if (a <= 0.004f || r <= 0 || _psWaveN >= _psWaves.Length) return;
            var w = _psWaves[_psWaveN++];
            float len = r * 1.41421f + th * 0.5f;
            var c = Alpha(col, a);
            PsBar(w.A, PsP(PlanetSongFxDefs.WaveX - r * 0.5f, PlanetSongFxDefs.WaveY - r * 0.5f), len, th, 45f, c);
            PsBar(w.B, PsP(PlanetSongFxDefs.WaveX + r * 0.5f, PlanetSongFxDefs.WaveY - r * 0.5f), len, th, -45f, c);
        }

        /// <summary>脈・波紋 1 つ (時刻 t0 から dur 秒。半径 r0→r1・太さ th0→th1)。echo = 内側にティールの細い縁。</summary>
        private void PsRip(float t0, float t, float dur, float r0, float r1, float th0, float th1, float a0, Color col, bool echo)
        {
            float u = (t - t0) / dur;
            if (u < 0 || u > 1) return;
            float r = r0 + (r1 - r0) * PsEo(u);
            float a = a0 * Mathf.Pow(1 - u, 1.4f) * Mathf.Min(1f, u / 0.06f);
            float th = th0 + (th1 - th0) * u;
            PsWave_(r, th, col, a);
            if (echo) PsWave_(r - 24, Mathf.Max(1f, th * 0.5f), S.Teal, a * 0.5f);
        }

        /// <summary>音符 (菱形の頭 + 縦の筋)。</summary>
        private void PsNote_(float x, float y, float a, float sz)
        {
            if (a <= 0.004f || _psNoteN >= _psNotes.Length) return;
            var n = _psNotes[_psNoteN++];
            var c = Alpha(S.Gold, a);
            float d = sz * 1.41421f * 1.0f;
            PsBar(n.Head, PsP(Mathf.Round(x), Mathf.Round(y)), d, d, 45f, c);
            PsBar(n.Stem, PsP(Mathf.Round(x + sz - 1), Mathf.Round(y - sz - 22) + (sz + 22) * 0.5f), 2f, sz + 22f, 0f, Alpha(S.Gold, a * 0.9f));
        }

        private static float PsPx(float m, int i) => Mathf.Round(960f + (m - 80f) * 54f + ((i * 37) % 11 - 5) * 5f);
        private static float PsStep(float m) => m < 75 ? 24 : m < 77 ? 12 : m < 79 ? 0 : m < 82 ? -24 : m < 84 ? -36 : -60; // 五線の中の高さ (上の線 = F5 を 0、1 段 12px)

        /// <summary>L 字の角 (下の中央の左右の目印)。</summary>
        private void PsCorner(Image h, Image v, float x, float y, float sx, float sy, float arm, float th, Color c)
        {
            // (x, y) = 角の点 (モックの座標)。sx / sy = 腕の向き (+1 右・下 / −1 左・上)
            PsBar(h, PsP(x + sx * arm * 0.5f, y + sy * th * 0.5f), arm, th, 0f, c);
            PsBar(v, PsP(x + sx * th * 0.5f, y + sy * arm * 0.5f), th, arm, 0f, c);
        }

        // ================= 状態の動き (NoticeSpecialChange から) =================

        /// <summary>前兆のはじまり (6 秒)。札・絵・前兆の曲は UpdatePlanetSongFx が Core の状態から出す。</summary>
        private void PlanetSongOmenStarted()
        {
            _psEndAt = -1f;
        }

        /// <summary>前兆が終わって効いた (ApplyInstant 済み)。「来た」ポップアップを閉じるまで時間は止まっているので、閉じたとき PlanetSongArrived を呼ぶ。</summary>
        private void PlanetSongArriving() { _psWaitArrive = true; }

        /// <summary>「来た」ポップアップを閉じた: ① 来たときの絵と本編の曲を始める。</summary>
        private void PlanetSongArrived()
        {
            _psWaitArrive = false;
            _psArrived = true;
            _psE0 = Time.unscaledTime;
            _psEndAt = -1f;
            if (_audio != null) _audio.PlayPlanetSongMain(0f);
        }

        // ================= 毎フレーム (UpdateSpecial から) =================

        private void UpdatePlanetSongFx(bool canShow)
        {
            if (_psRoot == null || _s == null) return;
            float now = Time.unscaledTime;
            bool reduced = MotionPrefs.Reduced;
            float flash = MotionPrefs.FlashScale;
            var def = LineSpecial.Find("song");
            float omenLen = def != null ? (float)def.Notice : PlanetSongFxDefs.OmenSeconds;
            bool inNotice = _s.SpecialPhase == LineSpecialPhase.Notice && _s.SpecialId == "song" && !EscapeOpen && !LineOxygen.Out(_s);
            bool next = _s.SongNext;

            // ---- 状態の切り替わり (画面を開いていても進める。音と時計がずれないように) ----
            if (inNotice && !_psOmenOn)
            {
                _psOmenOn = true;
                if (_audio != null) _audio.PlayPlanetSongOmen(Mathf.Clamp(omenLen - (float)_s.SpecialLeft, 0f, omenLen)); // 読み直しは前兆の残りから
            }
            else if (!inNotice && _psOmenOn)
            {
                _psOmenOn = false;
                if (!next && !_psWaitArrive && _audio != null) _audio.StopPlanetSong((float)PlanetSongBgm.CutFadeSeconds); // 前兆の途中でやめた (脱出・酸素切れ)
            }
            if (next && !_psArrived && !_psWaitArrive && !inNotice)
            {
                // 読み直しなどで、来たあとから入った: ループの途中から、絵は効いている間だけ
                _psArrived = true;
                _psE0 = now - 10f;
                if (_audio != null) _audio.PlayPlanetSongMain(10f);
            }
            if (_psArrived && !next)
            {
                _psArrived = false;
                if (_s.SongNow)
                {
                    // ③ ショップが開いた: 歌がショップに届いた
                    _psEndAt = now;
                    _psEndHintUntil = now + PlanetSongFxDefs.EndHintSeconds;
                    if (_audio != null) _audio.StopPlanetSong((float)PlanetSongBgm.EndFadeSeconds);
                }
                else if (_audio != null) _audio.StopPlanetSong((float)PlanetSongBgm.CutFadeSeconds); // 次の惑星へ・やり直しなどで消えた
            }
            if (_psEndAt >= 0f && ShopOpen) _psEndHintUntil = Mathf.Max(_psEndHintUntil, now + PlanetSongFxDefs.EndHintSeconds); // 閉じてから読めるように
            if (_psEndAt >= 0f && now - _psEndAt > PlanetSongFxDefs.EndSeconds + 0.5f) _psEndAt = -1f;

            // ---- 札・ヒント ----
            bool tag = inNotice && canShow;
            if (_psTagRt != null)
            {
                if (_psTagRt.gameObject.activeSelf != tag) { _psTagRt.gameObject.SetActive(tag); if (tag) _psTagRt.SetAsLastSibling(); }
                if (tag) _psTag.text = "◆ 前兆　" + ShopClock(Math.Max(0, _s.SpecialLeft));
            }
            int hintKey = PlanetSongHintKey(inNotice, omenLen, now);
            if (hintKey != _psHintKey) { _psHintKey = hintKey; RefreshBottom(); }

            // ---- 絵 ----
            _psWaveN = 0;
            _psNoteN = 0;
            bool draw = canShow || _psEndAt >= 0f;
            float toneA = 0f;
            float glowA = 0f, floorA = 0f, bandA = 0f;
            int twN = 0;
            float cornerArm = 0, cornerA = 0, twFade = 1f, twT = 0f;
            float staffTop = 0, staffA = 0;
            bool shopBk = false; float shopA = 0f;

            if (draw)
            {
                float E = _psArrived || _psWaitArrive ? (_psWaitArrive ? -1f : now - _psE0) : -1f;
                float Ee = _psEndAt >= 0f ? now - _psEndAt : -1f;
                if (inNotice)
                {
                    float t = Mathf.Clamp(omenLen - (float)_s.SpecialLeft, 0f, omenLen);
                    float p = PsCl(t / omenLen), pe = PsEase(p);
                    toneA = reduced ? 0.04f : PlanetSongFxDefs.ToneMax * pe;
                    glowA = reduced ? 0.14f : PlanetSongFxDefs.GlowAlpha * pe + 0.08f * PsCl((t - 5.4f) / 0.6f);
                    twN = reduced ? 8 : _psTw.Length; twT = t; twFade = 1f;
                    if (reduced) PsWave_(520, 3, S.Gold, 0.16f);
                    else
                    {
                        cornerArm = 44 + 56 * pe;
                        cornerA = 0.55f * PsEase((t - 1.2f) / 2.5f);
                        for (int k = 0; k < PlanetSongFxDefs.OmenPulses.Length; k++)
                            PsRip(PlanetSongFxDefs.OmenPulses[k], t, PlanetSongFxDefs.PulseSeconds, 60, 900, 4, 2, 0.16f + 0.05f * k, S.Gold, false);
                        for (int k = 0; k < PlanetSongFxDefs.OmenNotes.GetLength(0); k++)
                        {
                            float age = t - PlanetSongFxDefs.OmenNotes[k, 0];
                            if (age < 0 || age > 1.8f) continue;
                            float u = age / 1.8f;
                            PsNote_(PsPx(PlanetSongFxDefs.OmenNotes[k, 1], k), 1030 - 90 * PsEo(u), (0.45f + 0.1f * k) * Mathf.Pow(1 - u, 1.2f) * Mathf.Min(1f, age / 0.1f), 6);
                        }
                    }
                }
                else if (E >= 0f || Ee >= 0f)
                {
                    if (E >= 0f && E < 1.2f && !reduced) { twN = _psTw.Length; twT = PlanetSongFxDefs.OmenSeconds + E; twFade = 1f - PsCl(E / 1.2f); toneA = PlanetSongFxDefs.ToneMax * (1 - PsCl(E)); }
                    float endMul = Ee < 0f ? 1f : 1f - PsEase(Ee / 1.0f);
                    float Eamb = E >= 0f ? E : now - _psE0; // 終わりのときは来てからの時間をそのまま進める (波が縮む間も旋律の位置は続く)
                    float amb = PsEase((Eamb - PlanetSongFxDefs.AmbientFrom) / PlanetSongFxDefs.AmbientRamp) * endMul;
                    if (Ee < 0f)
                    {
                        // ① 来たとき (動きを減らすときは金の山形を静止で)
                        if (!reduced)
                        {
                            for (int k = 0; k < PlanetSongFxDefs.ArriveWaves.Length; k++)
                                PsRip(PlanetSongFxDefs.ArriveWaves[k], E, PlanetSongFxDefs.PulseSeconds, 60, 1500, 8 - k, 2, 0.65f - 0.1f * k, S.Gold, true);
                            float uf = PsCl(E / 0.9f);
                            if (uf < 1f) floorA = 0.20f * flash * Mathf.Pow(1 - uf, 1.5f);
                            ArriveParticles(E);
                            staffTop = -170f + (FxHalf.y * 2f + 280f) * (E / PlanetSongFxDefs.StaffSeconds);
                            staffA = E < PlanetSongFxDefs.StaffSeconds ? 0.55f * Mathf.Min(1f, E / 0.08f) * (1 - PsEase((E / PlanetSongFxDefs.StaffSeconds - 0.7f) / 0.3f)) : 0f;
                            for (int k = 0; k < PlanetSongFxDefs.Harp.Length; k++)
                            {
                                float age = E - PlanetSongFxDefs.Harp[k];
                                if (age < 0 || age > 1.6f) continue;
                                float v = age / 1.6f;
                                PsNote_(360 + k * 170, 1040 - 150 * PsEo(v), 0.6f * Mathf.Pow(1 - v, 1.2f) * Mathf.Min(1f, age / 0.08f), 6);
                            }
                        }
                        else if (E > 0.4f && E < 3.2f) PsWave_(560, 3, S.Gold, 0.2f);
                    }
                    AmbientFx(Eamb, amb, reduced, ref bandA);
                    // ショップの札を囲む金ブラケット
                    if (Ee >= 0f) { shopBk = Ee < PlanetSongFxDefs.EndBracketSeconds; shopA = 1f - Ee / PlanetSongFxDefs.EndBracketSeconds; }
                    else if (Eamb >= PlanetSongFxDefs.ShopBracketFrom)
                    {
                        shopBk = true;
                        shopA = (reduced ? 0.7f : 0.72f + 0.28f * flash * Mathf.Sin(6.283f * (Eamb - PlanetSongFxDefs.ShopBracketFrom) / PlanetSongFxDefs.ShopBracketPulse)) * PsEase((Eamb - PlanetSongFxDefs.ShopBracketFrom) / 0.3f);
                    }
                    // ③ 終わり: 山形の波が中心へ縮む
                    if (Ee >= 0f && !reduced && Ee <= PlanetSongFxDefs.EndSeconds + 0.2f)
                    {
                        float u = Ee / PlanetSongFxDefs.EndWaveSeconds;
                        if (u <= 1f)
                        {
                            PsWave_(900 * (1 - PsEo(u)) + 40, 3, S.Gold, 0.55f * (1 - u * 0.4f));
                            PsWave_(900 * (1 - PsEo(u)) + 16, 1.5f, S.Teal, 0.3f);
                        }
                    }
                }
            }

            // ---- 部品へ反映 ----
            _psTone.color = new Color(0, 0, 0, toneA);
            var hx = FxHalf;
            PsPlace(_psGlow, new Vector2(0, -hx.y + PlanetSongFxDefs.GlowH * 0.5f), new Vector2(PlanetSongFxDefs.GlowW, PlanetSongFxDefs.GlowH), Alpha(S.Gold, glowA));
            PsPlace(_psFloor, new Vector2(0, -hx.y + 210f), new Vector2(hx.x * 2f, 420f), Alpha(S.Gold, floorA));
            PsPlace(_psBand, new Vector2(0, -hx.y + 85f), new Vector2(hx.x * 2f, 170f), Alpha(S.Gold, bandA));
            // L 字の角 (下の中央の左右)
            float cy = PlanetSongFxDefs.RefH - PlanetSongFxDefs.CornerFromBottom;
            var cc = Alpha(S.Teal, cornerA);
            PsCorner(_psCornerBars[0], _psCornerBars[1], PlanetSongFxDefs.WaveX - PlanetSongFxDefs.CornerDx, cy, 1, -1, cornerArm, 3, cc);
            PsCorner(_psCornerBars[2], _psCornerBars[3], PlanetSongFxDefs.WaveX + PlanetSongFxDefs.CornerDx, cy, -1, -1, cornerArm, 3, cc);
            // 五線 (走査線の仲間) と楽譜
            for (int k = 0; k < _psStaff.Length; k++)
                PsBar(_psStaff[k], new Vector2(0, hx.y - staffTop - 24f * k), hx.x * 2f, 2f, 0f, Alpha(S.Gold, staffA));
            if (staffA > 0.004f)
                for (int i = 0; i < 8; i++) PsNote_(PlanetSongFxDefs.NoteX0 + i * PlanetSongFxDefs.NoteDx, staffTop + PsStep(PlanetSongFxDefs.Melody[i, 1]), staffA * 1.25f, 9);
            // 前兆の小さな粒
            for (int i = 0; i < _psTw.Length; i++)
            {
                var w = _psTw[i];
                float a = 0f, y = w.Y;
                if (i < twN)
                {
                    float env = reduced ? 1f : PsEase((twT - w.Tin) / 0.6f);
                    if (env > 0f)
                    {
                        float boost = 1f + 0.5f * PsCl((twT - 5.4f) / 0.4f);
                        a = reduced ? 0.5f : (0.45f + 0.35f * flash * (0.5f + 0.5f * Mathf.Sin(6.283f * twT / w.Per + w.Ph))) * env * boost;
                        a = Mathf.Min(a * twFade, 0.9f);
                        y = reduced ? w.Y : w.Y - w.Vy * Mathf.Max(0f, twT - w.Tin);
                    }
                }
                float q = w.Cross ? 6f : 4f;
                PsBar(w.Img, PsP(w.X, Mathf.Round(y)), q, q, 0f, Alpha(S.Gold, a));
            }
            // ショップの札の金ブラケット
            if (shopBk && _hdrShopBox != null)
            {
                var box = _hdrShopBox.rectTransform;
                var local = (Vector2)_psRoot.InverseTransformPoint(box.TransformPoint(box.rect.center));
                float k = box.lossyScale.x / Mathf.Max(0.0001f, _psRoot.lossyScale.x);
                _psShopBk.Set(local, box.rect.size * k + new Vector2(16, 16), 16, 3, Alpha(S.Gold, shopA));
            }
            else _psShopBk.Show(false);
            // 使わなかった波・音符を隠す
            for (int i = _psWaveN; i < _psWaves.Length; i++) { _psWaves[i].A.gameObject.SetActive(false); _psWaves[i].B.gameObject.SetActive(false); }
            for (int i = _psNoteN; i < _psNotes.Length; i++) { _psNotes[i].Head.gameObject.SetActive(false); _psNotes[i].Stem.gameObject.SetActive(false); }
        }

        private void PsPlace(Image img, Vector2 at, Vector2 size, Color c)
        {
            bool on = c.a > 0.004f;
            if (img.gameObject.activeSelf != on) img.gameObject.SetActive(on);
            if (!on) return;
            img.rectTransform.anchoredPosition = at;
            img.rectTransform.sizeDelta = size;
            img.color = c;
        }

        private void ArriveParticles(float E)
        {
            for (int i = 0; i < _psPart.Length; i++)
            {
                float age = E - _psPartInfo[i, 0], life = _psPartInfo[i, 6];
                if (age < 0 || age > life) { if (_psPart[i].gameObject.activeSelf) _psPart[i].gameObject.SetActive(false); continue; }
                float f = 1 - age / life, sz = _psPartInfo[i, 4];
                float x = _psPartInfo[i, 1] + _psPartInfo[i, 2] * age;
                float y = 1090 + _psPartInfo[i, 3] * age + 0.5f * 620f * age * age;
                float a = 0.85f * f * f * (0.7f + 0.3f * Mathf.Sin(age * 40f + _psPartInfo[i, 1]));
                bool dia = _psPartInfo[i, 5] > 0.5f;
                float d = dia ? sz * 0.9f * 1.41421f : sz;
                PsBar(_psPart[i], PsP(Mathf.Round(x), Mathf.Round(y)), d, d, dia ? 45f : 0f, Alpha(_psPartInfo[i, 7] > 0.5f ? S.Text : S.Gold, a));
            }
        }

        /// <summary>② 効いている間: 小節ごとの薄い山形の波・旋律の音符・下の脈の帯 (E = 来てからの秒数。amb = 強さ 0〜1)。</summary>
        private void AmbientFx(float E, float amb, bool reduced, ref float bandA)
        {
            if (amb <= 0.01f) return;
            if (reduced)
            {
                PsWave_(420, 3, S.Gold, 0.16f * amb); PsWave_(700, 3, S.Gold, 0.13f * amb); PsWave_(980, 3, S.Gold, 0.10f * amb);
                return;
            }
            const float intro = PlanetSongFxDefs.BarSeconds, bar = PlanetSongFxDefs.BarSeconds, loops = PlanetSongFxDefs.LoopSeconds;
            int k0 = Mathf.Max(0, Mathf.FloorToInt((E - intro - 3.0f) / bar)), k1 = Mathf.FloorToInt((E - intro) / bar);
            for (int k = k0; k <= k1; k++)
                if (k >= 0) PsRip(intro + k * bar, E, 3.0f, 70, 1250, 5, 1.6f, 0.34f * amb, S.Gold, true);
            int kk = Mathf.FloorToInt((E - intro) / bar);
            if (kk >= 0)
            {
                float age = E - (intro + kk * bar);
                bandA = 0.11f * amb * Mathf.Pow(1 - PsCl(age / 1.2f), 2f);
            }
            int i0 = Mathf.Max(0, Mathf.FloorToInt((E - intro - 2.0f) / loops)), i1 = Mathf.FloorToInt((E - intro) / loops);
            for (int it = i0; it <= i1; it++)
                for (int i = 0; i < PlanetSongFxDefs.Melody.GetLength(0); i++)
                {
                    float age = E - (intro + it * loops + PlanetSongFxDefs.Melody[i, 0]);
                    if (age < 0 || age > 2.0f) continue;
                    float u = age / 2.0f;
                    PsNote_(PsPx(PlanetSongFxDefs.Melody[i, 1], i), 1040 - 170 * PsEo(u), 0.70f * amb * Mathf.Pow(1 - u, 1.3f) * Mathf.Min(1f, age / 0.08f), PlanetSongFxDefs.Melody[i, 2] > 1f ? 8 : 6);
                }
        }

        // ================= ① 来たときの共通の入場 =================

        /// <summary>入場の共通演出 (ティールの角ブラケットと走査線。閃光は SpecialEntranceFx の共通部分)。金の波・音符・粒は UpdatePlanetSongFx が出す。</summary>
        private void PlanetSongEntranceFx()
        {
            if (MotionPrefs.Reduced) return;
            var half = FxHalf;
            var frame = S.Rect(_spFxRoot, "PsEntranceBracket");
            S.Stretch(frame);
            var bk = new BhBracket();
            for (int i = 0; i < bk.Bars.Length; i++)
            {
                bk.Bars[i] = S.Image(frame, "Bar", null, Color.clear, false);
                bk.Bars[i].raycastTarget = false;
                var rt = bk.Bars[i].rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            }
            AddFx(frame, PlanetSongFxDefs.EntranceBracketSeconds, u =>
            {
                float a = 0.9f * (1 - u);
                bk.Set(Vector2.zero, half * 2f - new Vector2(24, 24), 120 + 60 * u, 4, Alpha(S.Teal, a));
            });
            var scan = S.Rect(_spFxRoot, "PsEntranceScan");
            scan.anchorMin = scan.anchorMax = scan.pivot = new Vector2(0.5f, 0.5f);
            scan.sizeDelta = new Vector2(half.x * 2f, 62);
            var glow = S.Image(scan, "Glow", S.VerticalGradient(Alpha(S.Teal, 0f), Alpha(S.Teal, 1f)), Color.white, false);
            S.Stretch(glow.rectTransform, 0, 0, 0, 2);
            glow.raycastTarget = false;
            var line = S.Image(scan, "Line", null, S.Teal, false);
            line.rectTransform.anchorMin = new Vector2(0, 0);
            line.rectTransform.anchorMax = new Vector2(1, 0);
            line.rectTransform.pivot = new Vector2(0.5f, 0);
            line.rectTransform.sizeDelta = new Vector2(0, 2);
            line.raycastTarget = false;
            AddFx(scan, PlanetSongFxDefs.EntranceScanSeconds, u =>
            {
                scan.anchoredPosition = new Vector2(0, half.y - u * half.y * 2f + 30f);
                glow.color = new Color(1, 1, 1, 0.28f * (1 - u));
                line.color = Alpha(S.Teal, 0.8f * (1 - u));
            });
        }

        // ================= ヒント =================

        /// <summary>ヒントバーの文 (0 = 出さない)。変わったときだけ RefreshBottom する。</summary>
        private int PlanetSongHintKey(bool inNotice, float omenLen, float now)
        {
            if (inNotice) return omenLen - (float)_s.SpecialLeft < 3f ? 1 : 2;
            if (_psWaitArrive) return 3;
            if (_psArrived) return now - _psE0 < 2.4f ? 3 : 4;
            if (_psEndAt >= 0f || now < _psEndHintUntil) return 5;
            return 0;
        }

        /// <summary>ヒントバーに出す惑星の歌の文 (無ければ null)。</summary>
        private string PlanetSongHintText()
        {
            string rare = _s != null && LineSpecial.SongMinRarity(_s) >= 2 ? "エピック以上" : "レア";
            switch (_psHintKey)
            {
                case 1: return "どこからか、歌のような音が聞こえる……";
                case 2: return "歌が近づいてくる。まもなく惑星が歌いはじめる";
                case 3: return $"惑星の歌が聞こえる！　次のスキルショップは、設備カードが全部{rare}";
                case 4: return $"惑星が歌っている。次のスキルショップは、設備カードが全部{rare}（入れ替えると通常）";
                case 5: return $"歌がショップに届いた。設備カードが全部{rare}で並んでいる";
                default: return null;
            }
        }
    }
}

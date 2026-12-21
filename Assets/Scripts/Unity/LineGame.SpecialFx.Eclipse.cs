using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;
using EcD = WakuseiKojocho.UnitySide.EclipseFxDefs;
using EcArt = WakuseiKojocho.UnitySide.EclipseFxArt;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 日食の専用演出「金のコロナ」と前兆 (Issue #234。モック Tools/design-mock-eclipse-fx)。#194 の共通の入場 (閃光) に重ねる、日食だけの画面の演出。
    ///
    /// 流れ (Core の LineSpecial の段階に合わせる): 前兆 6 秒 (Omen) → 来た・前ぶれ 5 秒 (Notice) → 効いている 40 秒 (Active) → 終わり 2.4 秒 (画面だけ)。
    /// - 前兆: 太陽が淡く現れる → 金のロック → 空が一段暗くなる → 左下から影の三角 → 5 秒に月が初接触。札は出さず、工場も酸素も止めない
    /// - 来た: 月が一定の速さで太陽に重なる。札に日食の小さな絵。影の筋・縁の粒 (ベイリービーズ)・出荷の工程にティールの角ブラケット
    /// - 効いている: 皆既の閃光・ダイヤモンドリング・コロナの開き・1.6 秒周期の脈・金の粒・光条・四角の輪・火の粉・UI のふるえ
    /// - 終わり: 月が右上へ抜ける
    ///
    /// 絵の作り (画面の 1/4 の細かさのドット絵 → 4 倍・Point フィルタ):
    /// - 空の絵 (太陽・コロナ・星・光条) は加算 (Additive) のマテリアルで重ねる。月の黒い円板は、加算では黒が出ないので別の層に不透明に近い黒で描く
    /// - コロナは脈 1.6 秒ぶんを 16 枚のフレームにして使い回す (毎フレーム描かない。描き方は EclipseFxArt)
    /// - すべて raycastTarget = false。工場も酸素も止めない。数値は EclipseFxDefs
    /// - 設定「動きを減らす」: 閃光・ブラケットの縮み・影の筋・月の動き・脈・粒・ふるえを止め、静止した絵だけ。設定「光の点滅」(100/50/0%) は
    ///   閃光・光条・火の粉・輪・ふるえの強さに掛かる
    ///
    /// 盤と帯の画面 (#290) はモックの 5 本の列とちがうので、モックの座標は盤と帯の範囲 (_chainArea) の中の割合に換算して置く。
    /// モックの「出荷の列」は、いまの画面では最後の工程の帯 (組立) に当てている (売値が上がるのは出荷だが、出荷の枠が無い)。
    /// </summary>
    public sealed partial class LineGame
    {
        private enum EcStage { None, Omen, Arrive, Active, End }

        /// <summary>角ブラケット (8 本の線)。</summary>
        private sealed class EcBracket
        {
            public readonly Image[] Bars = new Image[8];
        }

        private RectTransform _ecRoot, _ecLane;
        private Material _ecAdd;
        private bool _ecAddTried;

        // 層ごとの入れ物 (下から: 半影 → 月 → 空 (加算) → 上に重ねる光)
        private RectTransform _ecSky, _ecOver;
        private RawImage _ecPenumbra, _ecMoon, _ecSunRaw, _ecCoronaRaw, _ecRingRaw;
        private Image _ecGold, _ecWhite;
        private readonly Image[] _ecStarMain = new Image[34];
        private readonly Image[] _ecStarArm = new Image[34 * 2];
        private RawImage[] _ecRays;
        private Image[] _ecBands;
        private RawImage _ecGlintHa, _ecGlintVa, _ecGlintHb, _ecGlintVb;
        private EcBracket _ecLock, _ecPort;
        private Image[] _ecShock, _ecEmber, _ecMote;

        // テクスチャ
        private Texture2D _ecTexStreak, _ecTexRay, _ecTexPen, _ecTexMoon, _ecTexSun, _ecTexRing;
        private Texture2D[] _ecTexCorona;
        private Color32[] _ecPxSun, _ecPxRing, _ecPxCorona;
        private int _ecCoronaBuilt;
        private int _ecSunKey = int.MinValue, _ecRingKey = int.MinValue;

        // 札の絵
        private RectTransform _ecArtBox;
        private RawImage _ecArtRaw;
        private Texture2D _ecArtTex;
        private Color32[] _ecArtPx;
        private int _ecArtKey = int.MinValue;

        // 前兆の札
        private RectTransform _ecChip;
        private TextMeshProUGUI _ecChipLabel;
        private int _ecChipKey = int.MinValue;

        // 状態
        private EcStage _ecLastStage = EcStage.None;
        private float _ecEndStart = -1f;
        private int _ecHintStep = -1;
        private Vector2 _ecSun;
        private float _ecW = 1920f, _ecH = 1080f;
        private Vector2 _ecChainOffset; // UI のふるえ (AnimateFx が _chain の位置に足す)

        // ================= 作る =================

        private void BuildEclipseFx()
        {
            _ecRoot = S.Rect(_spFxRoot, "EclipseFx");
            S.Stretch(_ecRoot);
            _ecRoot.gameObject.SetActive(false); // 日食のあいだだけ使う (まわりの演出と同じく、タップは素通し)

            // ---- 前兆の札 (ヒント欄の右はしは他の札で埋まっているので、ヒント欄の上の右はしに出す。位置は仮) ----
            var chip = S.Image(_root, "EclipseOmenChip", S.Cut(6), S.Cell);
            _ecChip = chip.rectTransform;
            _ecChip.anchorMin = _ecChip.anchorMax = new Vector2(1, 0);
            _ecChip.pivot = new Vector2(1, 0);
            _ecChip.sizeDelta = new Vector2(EcD.OmenChipW, EcD.OmenChipH);
            var edge = S.Image(_ecChip, "Edge", S.CutRing(6, 2), S.Teal);
            S.Stretch(edge.rectTransform);
            _ecChipLabel = L(_ecChip, "Label", "", 24, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_ecChipLabel.rectTransform, 8, 2, 8, 2);
            S.Fit(_ecChipLabel, 18);
            _ecChipLabel.raycastTarget = false;
            chip.gameObject.SetActive(false);
        }

        /// <summary>日食のときに初めて、絵の部品とテクスチャを作る (ふだんは何も持たない)。</summary>
        private void EnsureEclipseParts()
        {
            if (_ecSky != null) return;
            EcLoadAdditive();

            _ecTexStreak = EcTex(32, 1, FilterMode.Bilinear, px => EcArt.FillStreak(px, 32));
            _ecTexRay = EcTex(64, 16, FilterMode.Bilinear, px => EcArt.FillRay(px, 64, 16));
            _ecTexPen = EcTex(64, 64, FilterMode.Bilinear, px => EcArt.FillPenumbra(px, 64));
            _ecTexMoon = EcTex(EcD.MoonTexSize, EcD.MoonTexSize, FilterMode.Point, px => EcArt.FillMoon(px, EcD.MoonTexSize));
            _ecPxSun = new Color32[EcD.SunTexSize * EcD.SunTexSize];
            _ecTexSun = EcTex(EcD.SunTexSize, EcD.SunTexSize, FilterMode.Point, null);
            _ecPxRing = new Color32[21 * 21];
            _ecTexRing = EcTex(21, 21, FilterMode.Point, null);
            _ecPxCorona = new Color32[EcD.CoronaTexSize * EcD.CoronaTexSize];
            _ecTexCorona = new Texture2D[EcD.PulseFrames];
            _ecCoronaBuilt = 0;

            // ---- 下から: 半影 → 月 (不透明に近い黒) → 空 (加算) → 上に重ねる光 ----
            _ecPenumbra = EcRaw(_ecRoot, "Penumbra", _ecTexPen, false);
            _ecPenumbra.rectTransform.anchorMin = _ecPenumbra.rectTransform.anchorMax = Vector2.zero;
            _ecPenumbra.rectTransform.pivot = Vector2.zero;
            _ecPenumbra.color = EcD.PenumbraColor;
            _ecMoon = EcRaw(_ecRoot, "Moon", _ecTexMoon, false);

            _ecSky = S.Rect(_ecRoot, "Sky");
            S.Stretch(_ecSky);
            for (int i = 0; i < _ecStarMain.Length; i++)
            {
                _ecStarMain[i] = EcRect(_ecSky, "Star", true);
                if (i % 5 == 0)
                {
                    _ecStarArm[i * 2] = EcRect(_ecSky, "StarH", true);
                    _ecStarArm[i * 2 + 1] = EcRect(_ecSky, "StarV", true);
                }
            }
            _ecSunRaw = EcRaw(_ecSky, "Sun", _ecTexSun, true);
            _ecCoronaRaw = EcRaw(_ecSky, "Corona", null, true);
            _ecRingRaw = EcRaw(_ecSky, "DiamondRing", _ecTexRing, true);
            _ecRays = new RawImage[EcD.RayCount];
            for (int i = 0; i < _ecRays.Length; i++) _ecRays[i] = EcRaw(_ecSky, "Ray", _ecTexRay, true);

            // 影の筋 (盤と帯の範囲の外へははみ出させない)
            _ecLane = S.Rect(_ecRoot, "Lane");
            _ecLane.anchorMin = _ecLane.anchorMax = _ecLane.pivot = new Vector2(0.5f, 0.5f);
            _ecLane.gameObject.AddComponent<RectMask2D>();
            _ecBands = new Image[EcD.BandCount];
            for (int i = 0; i < _ecBands.Length; i++) _ecBands[i] = EcRect(_ecLane, "ShadowBand", true);

            _ecOver = S.Rect(_ecRoot, "Over");
            S.Stretch(_ecOver);
            _ecGold = EcRect(_ecOver, "GoldFlash", false);
            S.Stretch(_ecGold.rectTransform);
            _ecWhite = EcRect(_ecOver, "WhiteFlash", false);
            S.Stretch(_ecWhite.rectTransform);
            _ecGlintHa = EcRaw(_ecOver, "GlintHa", _ecTexStreak, false); _ecGlintVa = EcRaw(_ecOver, "GlintVa", _ecTexStreak, false);
            _ecGlintHb = EcRaw(_ecOver, "GlintHb", _ecTexStreak, false); _ecGlintVb = EcRaw(_ecOver, "GlintVb", _ecTexStreak, false);
            _ecLock = EcMakeBracket(_ecOver, "SunLock");
            _ecPort = EcMakeBracket(_ecOver, "PortBracket");
            _ecShock = EcMakeQuads(_ecOver, "Shock", EcD.ShockCount);
            _ecEmber = EcMakeQuads(_ecOver, "Ember", EcD.EmberCount);
            _ecMote = EcMakeQuads(_ecOver, "Mote", EcD.MoteCount * 2);
        }

        private void EcLoadAdditive()
        {
            if (_ecAddTried) return;
            _ecAddTried = true;
            var sh = Resources.Load<Shader>("Shaders/EclipseAdditive");
            if (sh != null && sh.isSupported) _ecAdd = new Material(sh);
            else Debug.LogWarning("日食の加算シェーダー (Resources/Shaders/EclipseAdditive) が読めない。通常の混ぜ方で出す");
        }

        private Texture2D EcTex(int w, int h, FilterMode filter, Action<Color32[]> fill)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = filter, wrapMode = TextureWrapMode.Clamp };
            if (fill != null)
            {
                var px = new Color32[w * h];
                fill(px);
                tex.SetPixels32(px);
            }
            tex.Apply(false);
            return tex;
        }

        private RawImage EcRaw(Transform parent, string name, Texture tex, bool additive)
        {
            var rt = S.Rect(parent, name);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            var raw = rt.gameObject.AddComponent<RawImage>();
            raw.texture = tex;
            raw.raycastTarget = false;
            raw.color = Color.white;
            if (additive && _ecAdd != null) raw.material = _ecAdd;
            raw.gameObject.SetActive(false);
            return raw;
        }

        private Image EcRect(Transform parent, string name, bool additive)
        {
            var img = S.Image(parent, name, null, Color.white, false);
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            img.raycastTarget = false;
            if (additive && _ecAdd != null) img.material = _ecAdd;
            img.gameObject.SetActive(false);
            return img;
        }

        private Image[] EcMakeQuads(Transform parent, string name, int n)
        {
            var a = new Image[n];
            for (int i = 0; i < n; i++) a[i] = EcRect(parent, name, false);
            return a;
        }

        private EcBracket EcMakeBracket(Transform parent, string name)
        {
            var b = new EcBracket();
            for (int i = 0; i < b.Bars.Length; i++) b.Bars[i] = EcRect(parent, name, false);
            return b;
        }

        // ================= 小さな道具 =================

        private static void EcPlace(RectTransform rt, float cx, float cy, float w, float h)
        {
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>色と不透明度を入れる。ほぼ見えないときは外す (動かさない部品は SetActive を毎フレーム変えない)。</summary>
        private static void EcTint(Graphic g, Color c, float a)
        {
            bool on = a > 0.004f;
            if (g.gameObject.activeSelf != on) g.gameObject.SetActive(on);
            if (on) g.color = Alpha(c, Mathf.Clamp01(a));
        }

        private static void EcHide(Graphic g)
        {
            if (g != null && g.gameObject.activeSelf) g.gameObject.SetActive(false);
        }

        /// <summary>ドットの格子 (4px) に合わせる。(ox, oy) は格子の原点。</summary>
        private static float EcSnap(float v, float origin) => origin + Mathf.Round((v - origin) / EcD.DotPx) * EcD.DotPx;

        /// <summary>角ブラケット。(cx, cy) 中心・w×h・arm 長さ・th 太さ。モックの bracket と同じ 8 本の線。</summary>
        private static void EcSetBracket(EcBracket b, float cx, float cy, float w, float h, float arm, float th, Color col, float a)
        {
            bool on = a > 0.004f;
            for (int i = 0; i < b.Bars.Length; i++) if (b.Bars[i].gameObject.activeSelf != on) b.Bars[i].gameObject.SetActive(on);
            if (!on) return;
            float x0 = cx - w * 0.5f, x1 = cx + w * 0.5f, yb = cy - h * 0.5f, yt = cy + h * 0.5f;
            var c = Alpha(col, Mathf.Clamp01(a));
            EcBar(b.Bars[0], x0 + arm * 0.5f, yt - th * 0.5f, arm, th, c);
            EcBar(b.Bars[1], x0 + th * 0.5f, yt - arm * 0.5f, th, arm, c);
            EcBar(b.Bars[2], x1 - arm * 0.5f, yt - th * 0.5f, arm, th, c);
            EcBar(b.Bars[3], x1 - th * 0.5f, yt - arm * 0.5f, th, arm, c);
            EcBar(b.Bars[4], x0 + arm * 0.5f, yb + th * 0.5f, arm, th, c);
            EcBar(b.Bars[5], x0 + th * 0.5f, yb + arm * 0.5f, th, arm, c);
            EcBar(b.Bars[6], x1 - arm * 0.5f, yb + th * 0.5f, arm, th, c);
            EcBar(b.Bars[7], x1 - th * 0.5f, yb + arm * 0.5f, th, arm, c);
        }

        private static void EcBar(Image img, float cx, float cy, float w, float h, Color c)
        {
            EcPlace(img.rectTransform, cx, cy, w, h);
            img.color = c;
        }

        /// <summary>光の十字 (横と縦の細い光の筋)。len は横の半分の長さ、縦は 0.7 倍。</summary>
        private static void EcSetGlint(RawImage h, RawImage v, Vector2 at, float len, float th, Color col, float a)
        {
            bool on = a > 0.004f && len > 1f;
            if (h.gameObject.activeSelf != on) { h.gameObject.SetActive(on); v.gameObject.SetActive(on); }
            if (!on) return;
            var c = Alpha(col, Mathf.Clamp01(a));
            h.color = c; v.color = c;
            EcPlace(h.rectTransform, at.x, at.y, len * 2f, th);
            v.rectTransform.localRotation = Quaternion.Euler(0, 0, 90f);
            EcPlace(v.rectTransform, at.x, at.y, len * 1.4f, th);
        }

        // ================= 時計 =================

        /// <summary>
        /// いまの日食の段階と時刻。前兆・来た・効いている は Core の段階と残り秒から (止まっている間は絵も止まる)。
        /// 終わりは Core に段階が無いので、効いている が終わった瞬間から画面だけで 2.4 秒数える。
        /// </summary>
        private EcStage EcClock(LineSpecialDef def, bool allow, out float t, out float g, out float left)
        {
            t = g = left = 0f;
            var stage = EcStage.None;
            float now = Time.unscaledTime;
            if (allow && def != null && def.Id == "eclipse")
            {
                double l = Math.Max(0, _s.SpecialLeft);
                switch (_s.SpecialPhase)
                {
                    case LineSpecialPhase.Omen:
                        stage = EcStage.Omen; t = (float)Math.Max(0, def.Omen - l); g = t; break;
                    case LineSpecialPhase.Notice:
                        stage = EcStage.Arrive; t = (float)Math.Max(0, def.Notice - l); g = (float)def.Omen + t; break;
                    case LineSpecialPhase.Active:
                        stage = EcStage.Active; t = (float)Math.Max(0, LineSpecial.ActiveOf(_s, def) - l); left = (float)l; g = (float)(def.Omen + def.Notice) + t; break;
                }
            }
            else if (allow && _ecLastStage == EcStage.Active) _ecEndStart = now; // 効いている → 終わった
            if (stage == EcStage.None && allow && _ecEndStart >= 0f)
            {
                float e = now - _ecEndStart;
                if (e < EcD.EndSeconds) { stage = EcStage.End; t = e; }
                else _ecEndStart = -1f;
            }
            if (stage != EcStage.End && stage != EcStage.None) _ecEndStart = -1f;
            _ecLastStage = stage;
            return stage;
        }

        /// <summary>日食の状態 (空・札の絵・半影・覆いで同じものを使う。モックの eclState)。</summary>
        private EcArt.State EcState(EcStage stage, float t, float g, float left, bool reduced)
        {
            var d = LineSpecial.Find("eclipse");
            float omen = (float)d.Omen, notice = (float)d.Notice, lastContact = omen + notice;
            float off = 0f, sunA = 1f, cor = 0f, ring = 0f, ringAng = -Mathf.PI / 4f, cscale = 1f, pulse = 0f;
            switch (stage)
            {
                case EcStage.Omen:
                    sunA = EcArt.Ease((g - EcD.SunFadeFrom) / EcD.SunFadeSeconds);
                    off = reduced ? EcD.ReducedOmenOffset
                        : g < EcD.FirstContact ? EcD.MoonStartOffset + (EcD.FirstContact - g) * 0.5f
                        : EcD.MoonStartOffset * (1f - (g - EcD.FirstContact) / (lastContact - EcD.FirstContact));
                    break;
                case EcStage.Arrive:
                    off = reduced ? EcD.ReducedArriveOffset : EcD.MoonStartOffset * (1f - (g - EcD.FirstContact) / (lastContact - EcD.FirstContact));
                    cor = reduced ? 0f : 0.2f * EcArt.Ease(g - (lastContact - 1f));
                    if (!reduced && g > EcD.BeadsFrom)
                    {
                        ring = 0.35f + 0.25f * Mathf.Sin(g * 40f); // 皆既に入る直前の、細い三日月のビーズ (ベイリービーズ)
                        ringAng = -Mathf.PI / 4f + 0.5f * Mathf.Sin(g * 9f);
                    }
                    break;
                case EcStage.Active:
                {
                    float open = EcArt.Ease(t / EcD.CoronaOpenSeconds);
                    cor = reduced ? 1f : open * (0.18f + 0.82f * open);
                    if (left < EcD.ThinSeconds)
                    {
                        float k = EcArt.Clamp01(left / EcD.ThinSeconds);
                        cscale = 0.72f + 0.28f * k;
                        cor *= 0.6f + 0.4f * k;
                    }
                    if (!reduced)
                    {
                        pulse = Mathf.Cos(2f * Mathf.PI * t / EcD.PulseSeconds);
                        ring = Mathf.Max(0f, 1f - t / EcD.CoronaOpenSeconds);
                    }
                    break;
                }
                case EcStage.End:
                    off = reduced ? EcD.EndOffset : EcD.EndOffset * EcArt.Ease(t / EcD.EndSeconds);
                    cor = reduced ? 0f : Mathf.Max(0f, 1f - t / 0.7f);
                    sunA = reduced ? 1f - EcArt.Ease(t / EcD.EndSeconds) : 1f - EcArt.Ease((t - 1.5f) / 0.9f);
                    if (!reduced) { ring = Mathf.Max(0f, 1f - t / 0.6f); ringAng = Mathf.PI * 0.75f; }
                    break;
            }
            return new EcArt.State
            {
                Off = off, SunA = EcArt.Clamp01(sunA), Cor = cor, Ring = ring, RingAng = ringAng, CScale = cscale, Pulse = pulse,
                Rot = 0f, MoonOn = off < EcD.MoonFarOffset && off > -EcD.MoonFarOffset, MoonSolid = false,
            };
        }

        // ================= 毎フレーム =================

        /// <summary>
        /// 毎フレーム (UpdateSpecial から): 日食の演出。allow = 画面を閉じていない・脱出中でない (ポップアップや店を開いている間も、空は止まって出し続ける)。
        /// 日食でないときは何もしない (部品を持たない)。
        /// </summary>
        private void UpdateEclipseFx(LineSpecialDef def, bool allow)
        {
            if (_ecRoot == null) return;
            var stage = EcClock(def, allow, out float t, out float g, out float left);
            bool on = stage != EcStage.None;
            if (_ecRoot.gameObject.activeSelf != on)
            {
                _ecRoot.gameObject.SetActive(on);
                if (!on) EcReset();
            }
            if (!on)
            {
                _ecChainOffset = Vector2.zero;
                UpdateEclipseTint(0f);
                EcUpdateChip(false, 0f);
                EcUpdateBannerArt(false, default, 0f, false);
                return;
            }
            EnsureEclipseParts();
            EcBuildCorona();
            if (!EcLayout()) return;

            bool reduced = MotionPrefs.Reduced;
            float flash = reduced ? 0f : MotionPrefs.FlashScale; // 動きを減らすと光の点滅も出さない
            var st = EcState(stage, t, g, left, reduced);

            EcMoonAndSun(st);
            EcCorona(stage, st, t, left, reduced);
            EcStars(stage, t, g, flash, reduced);
            EcPenumbraFx(stage, t, reduced);
            EcOverlay(stage, st, t, g, left, reduced, flash);
            UpdateEclipseTint(EcTone(stage, t, g, left, reduced));
            EcUpdateChip(stage == EcStage.Omen, (float)(LineSpecial.Find("eclipse").Omen - g));
            EcUpdateBannerArt(stage == EcStage.Arrive, st, g, reduced);
            EcHint(stage, t, left);
        }

        private void EcReset()
        {
            _ecSunKey = _ecRingKey = int.MinValue;
            _ecHintStep = -1;
            _ecChainOffset = Vector2.zero;
        }

        /// <summary>太陽の位置 (1920×1080 の基準座標 → 盤と帯の範囲の中の割合に換算して、4px の格子に合わせる) と、影の筋を走らせる範囲。</summary>
        private bool EcLayout()
        {
            if (_chainArea == null || !TileRect(_chainArea, out var c, out var sz) || sz.x < 10f || sz.y < 10f) return false;
            var r = _ecRoot.rect;
            _ecW = r.width; _ecH = r.height;
            float left = c.x - sz.x * 0.5f, top = c.y + sz.y * 0.5f;
            float u = (EcD.SunRefX - EcD.RefChainLeft) / (EcD.RefChainRight - EcD.RefChainLeft);
            float v = (EcD.SunRefY - EcD.RefChainTop) / (EcD.RefChainBottom - EcD.RefChainTop);
            float ox = -_ecW * 0.5f, oy = _ecH * 0.5f;
            float x = EcSnap(left + u * sz.x, ox);
            float y = oy - Mathf.Round((oy - (top - v * sz.y)) / EcD.DotPx) * EcD.DotPx;
            _ecSun = new Vector2(x, y);
            EcPlace(_ecLane, c.x, c.y, sz.x, sz.y);
            return true;
        }

        private void EcBuildCorona()
        {
            // コロナの 16 枚は、1 フレームに 2 枚ずつ作る (まず皆既のはじめに使う 0 枚目と、来たの終わりに使う 4 枚目)。前兆の 6 秒で十分間に合う
            int[] order = { 4, 0, 8, 12, 2, 6, 10, 14, 1, 3, 5, 7, 9, 11, 13, 15 };
            for (int k = 0; k < 2 && _ecCoronaBuilt < order.Length; k++)
            {
                int f = order[_ecCoronaBuilt++];
                EcArt.FillCoronaFrame(_ecPxCorona, EcD.CoronaTexSize, f);
                var tex = new Texture2D(EcD.CoronaTexSize, EcD.CoronaTexSize, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels32(_ecPxCorona);
                tex.Apply(false);
                _ecTexCorona[f] = tex;
            }
        }

        private Texture2D EcCoronaFrame(int want)
        {
            for (int i = 0; i < _ecTexCorona.Length; i++)
            {
                var tex = _ecTexCorona[(want - i + _ecTexCorona.Length) % _ecTexCorona.Length];
                if (tex != null) return tex; // まだ作っていない枠は、ひとつ前の絵で代わりにする
            }
            return null;
        }

        /// <summary>太陽の絵と、月の黒い円板。月は太陽の円板の上を一定の速さで通る (向きは左下 → 右上)。</summary>
        private void EcMoonAndSun(EcArt.State st)
        {
            float dot = EcD.DotPx;
            // 太陽: 月がずれる・太陽が現れるたびに描き直す小さな絵 (0.5 ドット・1/64 の刻み)
            int key = Mathf.RoundToInt(st.Off * EcD.SunRadius * 2f) * 4096 + Mathf.RoundToInt(st.SunA * 64f) + (st.MoonOn ? 1 << 20 : 0);
            if (key != _ecSunKey)
            {
                _ecSunKey = key;
                EcArt.FillSun(_ecPxSun, EcD.SunTexSize, st.MoonOn ? st.Off : 99f, st.SunA);
                _ecTexSun.SetPixels32(_ecPxSun);
                _ecTexSun.Apply(false);
            }
            bool sunOn = st.SunA > 0.02f;
            if (_ecSunRaw.gameObject.activeSelf != sunOn) _ecSunRaw.gameObject.SetActive(sunOn);
            EcPlace(_ecSunRaw.rectTransform, _ecSun.x, _ecSun.y, EcD.SunTexSize * dot, EcD.SunTexSize * dot);

            // 月: 太陽の中心から off × 半径 だけ、左下 (正) / 右上 (負) へ。ドットの格子に合わせる
            if (_ecMoon.gameObject.activeSelf != st.MoonOn) _ecMoon.gameObject.SetActive(st.MoonOn);
            if (st.MoonOn)
            {
                float mx = _ecSun.x + st.Off * EcD.SunRadius * EcD.MoonDirX * dot;
                float my = _ecSun.y - st.Off * EcD.SunRadius * EcD.MoonDirY * dot;
                var r = _ecRoot.rect;
                mx = EcSnap(mx, -r.width * 0.5f);
                my = r.height * 0.5f - Mathf.Round((r.height * 0.5f - my) / dot) * dot;
                EcPlace(_ecMoon.rectTransform, mx, my, EcD.MoonTexSize * dot, EcD.MoonTexSize * dot);
            }
        }

        /// <summary>コロナ (16 枚のフレームを使い回す。脈は 1.6 秒周期)・ダイヤモンドリング。</summary>
        private void EcCorona(EcStage stage, EcArt.State st, float t, float left, bool reduced)
        {
            float dot = EcD.DotPx;
            // フレーム: 効いている間は脈の位相。それ以外は脈が 0 の 4 枚目
            int frame = 4;
            if (stage == EcStage.Active && !reduced)
            {
                float ph = (t / EcD.PulseSeconds) % 1f;
                frame = Mathf.Clamp((int)Mathf.Floor(ph * EcD.PulseFrames), 0, EcD.PulseFrames - 1);
            }
            else if (stage == EcStage.Active) frame = 0;
            var tex = EcCoronaFrame(frame);
            bool coronaOn = tex != null && st.Cor > 0.01f;
            if (coronaOn)
            {
                if (_ecCoronaRaw.texture != tex) _ecCoronaRaw.texture = tex;
                EcPlace(_ecCoronaRaw.rectTransform, _ecSun.x, _ecSun.y, EcD.CoronaTexSize * dot, EcD.CoronaTexSize * dot);
                _ecCoronaRaw.rectTransform.localScale = new Vector3(st.CScale, st.CScale, 1f);
            }
            EcTint(_ecCoronaRaw, Color.white, coronaOn ? Mathf.Clamp01(st.Cor) : 0f);

            // ダイヤモンドリング: 月のふちの 1 点
            float ringA = st.Ring;
            if (ringA > 0.02f)
            {
                int key = Mathf.RoundToInt(2f + 7f * ringA);
                if (key != _ecRingKey)
                {
                    _ecRingKey = key;
                    EcArt.FillRing(_ecPxRing, 21, ringA);
                    _ecTexRing.SetPixels32(_ecPxRing);
                    _ecTexRing.Apply(false);
                }
                float rm = EcD.SunRadius * EcD.MoonScale * dot;
                float mx = _ecSun.x + st.Off * EcD.SunRadius * EcD.MoonDirX * dot, my = _ecSun.y - st.Off * EcD.SunRadius * EcD.MoonDirY * dot;
                var p = new Vector2(mx + Mathf.Cos(st.RingAng) * rm, my - Mathf.Sin(st.RingAng) * rm); // 角度は上が 0・下が正のドット座標
                EcPlace(_ecRingRaw.rectTransform, p.x, p.y, 21 * dot, 21 * dot);
            }
            EcTint(_ecRingRaw, Color.white, ringA > 0.02f ? 1f : 0f);
        }

        /// <summary>星 (空が暗くなるにつれ出てくる。盤と帯の範囲の中。太陽のまわりには出さない)。</summary>
        private void EcStars(EcStage stage, float t, float g, float flash, bool reduced)
        {
            float sa = stage == EcStage.Omen ? 0.6f * EcArt.Ease((g - EcD.StarsFrom) / EcD.StarsSeconds)
                : stage == EcStage.Arrive ? 0.6f + 0.4f * EcArt.Ease((g - 6f) / 5f)
                : stage == EcStage.Active ? 1f
                : 1f - EcArt.Ease(t / (EcD.EndSeconds * 0.9f));
            var lane = _ecLane;
            float lx = lane.anchoredPosition.x - lane.sizeDelta.x * 0.5f, ty = lane.anchoredPosition.y + lane.sizeDelta.y * 0.5f;
            var r = _ecRoot.rect;
            float ox = -r.width * 0.5f, oy = r.height * 0.5f;
            float clearR = EcD.CoronaOuter * EcD.SunRadius * EcD.DotPx;
            int n = reduced ? 10 : _ecStarMain.Length;
            for (int i = 0; i < _ecStarMain.Length; i++)
            {
                var main = _ecStarMain[i];
                float x = lx + Mathf.Floor(EcArt.Hash(i, 1f) * 364f) / 364f * lane.sizeDelta.x;
                float y = ty - (Mathf.Floor(EcArt.Hash(i, 2f) * 232f)) / 232f * lane.sizeDelta.y;
                x = EcSnap(x, ox);
                y = oy - Mathf.Round((oy - y) / EcD.DotPx) * EcD.DotPx;
                float per = 1.4f + EcArt.Hash(i, 3f) * 1.6f, ph = EcArt.Hash(i, 4f) * 6.28f, tin = EcArt.Hash(i, 5f);
                float env = reduced ? 1f : EcArt.Ease(sa * 1.3f - tin * 0.8f);
                float a = reduced ? 0.55f : (0.4f + 0.35f * flash * (0.5f + 0.5f * Mathf.Sin(6.283f * g / per + ph))) * env;
                a = Mathf.Min(0.85f, a) * Mathf.Max(0.35f, sa);
                float dx = x - _ecSun.x, dy = y - _ecSun.y;
                bool show = i < n && env > 0f && dx * dx + dy * dy >= clearR * clearR;
                var white = S.Text;
                EcTint(main, white, show ? a : 0f);
                if (show) EcPlace(main.rectTransform, x, y, EcD.DotPx, EcD.DotPx);
                if (i % 5 == 0)
                {
                    var h = _ecStarArm[i * 2]; var v = _ecStarArm[i * 2 + 1];
                    EcTint(h, white, show ? a : 0f); EcTint(v, white, show ? a : 0f);
                    if (show) { EcPlace(h.rectTransform, x, y, EcD.DotPx * 3, EcD.DotPx); EcPlace(v.rectTransform, x, y, EcD.DotPx, EcD.DotPx * 3); }
                }
            }
        }

        /// <summary>前兆の半影 (左下の角から差す影の三角)。丸い光にしない。</summary>
        private void EcPenumbraFx(EcStage stage, float t, bool reduced)
        {
            float a = 0f, sz = 0f;
            if (stage == EcStage.Omen)
            {
                float p = EcArt.Ease(t / (float)LineSpecial.Find("eclipse").Omen);
                a = reduced ? EcD.PenumbraReducedOmen : EcD.PenumbraOmenMax * p;
            }
            else if (stage == EcStage.Arrive) a = reduced ? EcD.PenumbraReducedArrive : EcD.PenumbraArriveStart * (1f - EcArt.Ease(t / 3f));
            sz = EcD.PenumbraBase + EcD.PenumbraGrow * Mathf.Min(1f, a / 0.2f);
            EcTint(_ecPenumbra, EcD.PenumbraColor, a);
            if (a > 0.004f)
            {
                _ecPenumbra.rectTransform.anchoredPosition = Vector2.zero;
                _ecPenumbra.rectTransform.sizeDelta = new Vector2(sz, sz);
            }
        }

        /// <summary>全画面の覆いの濃さ (暗い茶。変更前は紫黒 0.42)。</summary>
        private float EcTone(EcStage stage, float t, float g, float left, bool reduced)
        {
            switch (stage)
            {
                case EcStage.Omen:
                    return reduced ? EcD.ToneReducedOmen : EcD.ToneOmen * EcArt.Ease(g / (float)LineSpecial.Find("eclipse").Omen) + EcD.ToneOmenLate * EcArt.Ease((g - 4f) / 0.5f);
                case EcStage.Arrive:
                    return reduced ? EcD.ToneReducedArrive : EcD.ToneArriveStart + (EcD.ToneMax - EcD.ToneArriveStart) * EcArt.Ease(t / (float)LineSpecial.Find("eclipse").Notice);
                case EcStage.Active:
                    return EcD.ToneMax * (left < EcD.ThinSeconds && !reduced ? 0.8f + 0.2f * EcArt.Clamp01(left / EcD.ThinSeconds) : 1f);
                case EcStage.End:
                    return reduced ? 0f : EcD.ToneMax * (1f - EcArt.Ease(t / EcD.EndSeconds));
                default: return 0f;
            }
        }

        /// <summary>全画面の覆い _spTint を茶にして濃さを入れる (変更前は紫黒 0.42 を、効いている間だけ一定で)。</summary>
        private void UpdateEclipseTint(float amount)
        {
            if (_spTint == null) return;
            bool on = amount > 0.002f;
            if (_spTint.gameObject.activeSelf != on) _spTint.gameObject.SetActive(on);
            if (on) _spTint.color = Alpha(EcD.ToneColor, amount);
        }

        // ================= 上に重ねる光 =================

        private void EcOverlay(EcStage stage, EcArt.State st, float t, float g, float left, bool reduced, float flash)
        {
            float dot = EcD.DotPx;
            var gold = S.Gold; var white = S.Text; var teal = S.Teal;
            var sun = _ecSun;
            float sunBox = EcD.LockSunBox;
            float flashGold = 0f, flashWhite = 0f;
            float rayA = 0f, rayRot = 0f;

            // 光条 (長い金の光条。来たの後半から育ちはじめ、皆既で全開、終わりの 3 秒で細る)
            // 金の閃光・白い閃光は光の点滅の設定 (flash) に従う。0% では出さない
            Vector2 contact = new Vector2(sun.x + EcD.MoonDirX * EcD.SunRadius * dot * 1.02f, sun.y - EcD.MoonDirY * EcD.SunRadius * dot * 1.02f);
            var glintA = (len: 0f, a: 0f, at: Vector2.zero, th: 3f, col: white);
            var glintB = (len: 0f, a: 0f, at: Vector2.zero, th: 8f, col: gold);
            float lockA = 0f, lockScale = 1f;
            float portA = 0f, portPl = 1f;
            float pulseCos = stage == EcStage.Active && !reduced ? Mathf.Cos(2f * Mathf.PI * t / EcD.PulseSeconds) : 0f;

            switch (stage)
            {
                case EcStage.Omen:
                {
                    float lockAt = EcD.LockAt;
                    if (t >= lockAt)
                    {
                        float u = EcArt.Clamp01((t - lockAt) / EcD.LockShrinkSeconds);
                        lockScale = reduced ? 1f : 1f + 0.5f * (1f - EcArt.EaseOut(u));
                        float pl = reduced ? 0.8f : 0.55f + 0.35f * Mathf.Abs(Mathf.Sin(t * 2.2f));
                        lockA = pl * (reduced ? 1f : EcArt.EaseOut(u));
                    }
                    if (!reduced && t >= EcD.FirstContact && t < EcD.FirstContact + 0.7f) // 初接触: 月がふれたところに小さな十字の光
                    {
                        float u2 = (t - EcD.FirstContact) / 0.7f;
                        glintA = (40f * EcArt.EaseOut(u2), 0.8f * (1f - u2) * Mathf.Max(flash, 0.4f), contact, 3f, white);
                    }
                    break;
                }
                case EcStage.Arrive:
                {
                    flashGold = EcD.GoldFlashArrive * Mathf.Pow(1f - EcArt.Clamp01(t / 0.9f), 2f);
                    if (t < 5f)
                    {
                        float pl = reduced ? 0.8f : 0.55f + 0.35f * Mathf.Abs(Mathf.Sin(g * 2.2f));
                        lockA = pl * (1f - EcArt.Ease((t - 4.2f) / 0.8f));
                    }
                    portA = EcArt.Ease((t - 1f) / 0.6f);
                    portPl = reduced ? 0.5f : 0.5f + 0.2f * Mathf.Sin(t * 2.6f);
                    if (!reduced) { rayA = EcD.RayAlphaArrive * EcArt.Ease((t - 2f) / 3f) * flash; rayRot = t * 0.04f; }
                    break;
                }
                case EcStage.Active:
                {
                    flashGold = EcD.GoldFlashActive * Mathf.Pow(1f - EcArt.Clamp01(t / 0.8f), 2f);
                    if (!reduced && flash > 0f && t < EcD.WhiteFlashSeconds) flashWhite = EcD.WhiteFlash * (1f - t / EcD.WhiteFlashSeconds);
                    if (!reduced && t < 1f)
                    {
                        float u = t;
                        glintA = (EcD.GlintRing * EcArt.EaseOut(u), 0.95f * (1f - u) * Mathf.Max(flash, 0.4f),
                            new Vector2(sun.x + Mathf.Cos(-Mathf.PI / 4f) * EcD.SunRadius * dot * EcD.MoonScale, sun.y - Mathf.Sin(-Mathf.PI / 4f) * EcD.SunRadius * dot * EcD.MoonScale), 6f, white);
                    }
                    if (!reduced && t < 2f)
                    {
                        float u3 = t / 2f;
                        glintB = (EcD.GlintWide * EcArt.EaseOut(u3), 0.9f * (1f - u3) * Mathf.Max(flash, 0.4f), sun, 8f, gold);
                    }
                    float thin = left < EcD.ThinSeconds ? EcArt.Clamp01(left / EcD.ThinSeconds) : 1f;
                    rayA = reduced ? EcD.RayAlphaReduced : EcD.RayAlphaActive * EcArt.Ease(t / 1f) * thin * (0.75f + 0.25f * pulseCos) * flash;
                    rayRot = reduced ? 0f : t * 0.05f;
                    if (t < 0.4f) { lockA = 0.8f * (1f - t / 0.4f); lockScale = 1f + 0.3f * EcArt.EaseOut(t / 0.4f); } // 太陽のロックは皆既でほどける
                    float tl = left < 1f ? EcArt.Clamp01(left) : 1f;
                    portA = tl;
                    portPl = reduced ? 0.55f : 0.5f + 0.2f * pulseCos;
                    break;
                }
                case EcStage.End:
                {
                    flashGold = EcD.GoldFlashEnd * Mathf.Pow(1f - EcArt.Clamp01(t / 0.5f), 2f);
                    if (!reduced && t < 0.7f)
                    {
                        float u2 = t / 0.7f;
                        glintA = (80f * EcArt.EaseOut(u2), 0.8f * (1f - u2) * Mathf.Max(flash, 0.4f),
                            new Vector2(sun.x + Mathf.Cos(Mathf.PI * 0.75f) * EcD.SunRadius * dot * EcD.MoonScale, sun.y - Mathf.Sin(Mathf.PI * 0.75f) * EcD.SunRadius * dot * EcD.MoonScale), 3f, white);
                    }
                    portA = 1f - EcArt.Ease(t / 0.6f);
                    portPl = 0.5f;
                    if (!reduced) rayA = EcD.RayAlphaEnd * (1f - EcArt.Ease(t / 1.2f)) * flash;
                    rayRot = 2f + t * 0.05f;
                    break;
                }
            }

            // ---- UI のふるえ (皆既のはじめの 0.6 秒で収まる。光の点滅と画面のゆれの設定に従う) ----
            float shake = stage == EcStage.Active && !reduced && t < EcD.ShakeSeconds ? (1f - t / EcD.ShakeSeconds) * flash * MotionPrefs.ShakeScale : 0f;
            _ecChainOffset = shake > 0.01f
                ? new Vector2(Mathf.Round(Mathf.Sin(t * 60f * 1.7f) * EcD.ShakeX * shake), Mathf.Round(Mathf.Cos(t * 60f * 2.3f) * EcD.ShakeY * shake))
                : Vector2.zero;

            // ---- 閃光 ----
            EcTint(_ecGold, gold, reduced ? 0f : flashGold * flash);
            EcTint(_ecWhite, white, flashWhite);

            // ---- 光条 ----
            for (int i = 0; i < _ecRays.Length; i++)
            {
                var ray = _ecRays[i];
                float h1 = EcArt.Hash(i, 41f), h2 = EcArt.Hash(i, 42f), h3 = EcArt.Hash(i, 43f);
                float len = 1100f + 900f * h1, w = 22f + 34f * h2, r0 = EcD.SunRadius * dot * 1.05f;
                float a = rayA * (0.55f + 0.45f * h3);
                EcTint(ray, gold, a);
                if (a <= 0.002f) continue;
                float ang = rayRot + i * Mathf.PI * 2f / _ecRays.Length;
                var rt = ray.rectTransform;
                float length = len - r0;
                rt.pivot = new Vector2(-r0 / length, 0.5f);
                rt.anchoredPosition = sun;
                rt.sizeDelta = new Vector2(length, w * 2f);
                rt.localRotation = Quaternion.Euler(0f, 0f, -ang * Mathf.Rad2Deg); // 角度は上が 0・下が正のドット座標の向き
            }

            // ---- 光の十字 ----
            EcSetGlint(_ecGlintHa, _ecGlintVa, glintA.at, glintA.len, glintA.th, glintA.col, glintA.a);
            EcSetGlint(_ecGlintHb, _ecGlintVb, glintB.at, glintB.len, glintB.th, glintB.col, glintB.a);

            // ---- 金のロック ----
            EcSetBracket(_ecLock, sun.x, sun.y, sunBox * lockScale, sunBox * lockScale, EcD.LockArm, EcD.LockThick, gold, lockA);

            // ---- 出荷の工程 (いまの画面では最後の工程の帯) のティールの角ブラケットと、金の粒 ----
            Vector2 pc = Vector2.zero, ps = Vector2.zero;
            bool havePort = EcPortRect(out pc, out ps);
            EcSetBracket(_ecPort, pc.x, pc.y, ps.x + 8f, ps.y + 8f, EcD.PortArm, EcD.PortThick, teal, havePort ? portA * portPl : 0f);

            EcShadowBands(stage, t, reduced, flash);
            EcShockAndEmbers(stage, t, reduced, flash, havePort, pc, ps);
        }

        private bool EcPortRect(out Vector2 center, out Vector2 size)
        {
            center = size = Vector2.zero;
            var stages = _s.Layout.Stages;
            if (stages.Count == 0 || !_blocks.TryGetValue(stages[stages.Count - 1].Id, out var v) || v.Root == null) return false;
            return TileRect(v.Root, out center, out size);
        }

        /// <summary>来たの 2.6〜4.6 秒に、細い明るい帯が左から右へ走る (影の筋)。斜めの細長い帯を 6 本、間をあけて。</summary>
        private void EcShadowBands(EcStage stage, float t, bool reduced, float flash)
        {
            float u = stage == EcStage.Arrive && !reduced ? EcArt.Clamp01((t - EcD.BandFrom) / EcD.BandSeconds) : 0f;
            bool on = u > 0f && u < 1f && flash > 0f;
            float env = on ? Mathf.Sin(Mathf.PI * u) : 0f;
            float laneW = _ecLane.sizeDelta.x, laneH = _ecLane.sizeDelta.y;
            float lead = -300f + (laneW + 420f) * u;
            for (int i = 0; i < _ecBands.Length; i++)
            {
                float x = lead - i * 120f - laneW * 0.5f;
                float w = 24f - i * 2f;
                var img = _ecBands[i];
                EcTint(img, EcD.BandColor, on ? 0.07f * env * flash * (1f - i * 0.1f) : 0f);
                if (!on) continue;
                var rt = img.rectTransform;
                rt.localRotation = Quaternion.Euler(0f, 0f, 8.9f); // 下ほど左へ傾く (上のはしより下のはしが 150px 左)
                EcPlace(rt, x, 0f, w, laneH + 160f);
            }
        }

        /// <summary>皆既の瞬間の四角の輪・画面ぜんたいの火の粉・出荷の工程から昇る金の粒。粒はドットの格子に合わせた四角と菱形。</summary>
        private void EcShockAndEmbers(EcStage stage, float t, bool reduced, float flash, bool havePort, Vector2 pc, Vector2 ps)
        {
            var gold = S.Gold; var white = S.Text;
            var r = _ecRoot.rect;
            float ox = -r.width * 0.5f, oy = r.height * 0.5f;
            bool active = stage == EcStage.Active;
            float sx = r.width / 1920f, sy = r.height / 1080f;

            // 四角の輪 (金と白。太陽から画面の外へ。1.6 秒)
            bool shockOn = active && !reduced && flash > 0f && t < EcD.ShockSeconds;
            float us = shockOn ? t / EcD.ShockSeconds : 0f;
            float radius = 80f + EcD.ShockRadius * EcArt.EaseOut(us);
            for (int i = 0; i < _ecShock.Length; i++)
            {
                var q = _ecShock[i];
                if (!shockOn) { EcHide(q); continue; }
                float an = i * Mathf.PI * 2f / _ecShock.Length + 0.03f * Mathf.Sin(i * 5f);
                float size = i % 3 != 0 ? 8f : 12f;
                float x = _ecSun.x + Mathf.Cos(an) * radius, y = _ecSun.y + Mathf.Sin(an) * radius * 0.8f;
                if (x < -r.width * 0.5f - 20f || x > r.width * 0.5f + 20f || y < -r.height * 0.5f - 20f || y > r.height * 0.5f + 20f) { EcHide(q); continue; }
                EcTint(q, i % 2 == 0 ? gold : white, 0.85f * (1f - us) * flash);
                EcPlace(q.rectTransform, EcSnap(x, ox), oy - Mathf.Round((oy - y) / EcD.DotPx) * EcD.DotPx, size, size);
            }

            // 火の粉 (金と白。画面ぜんたいで昇る。0〜1.2 秒でふえていく)
            bool emberOn = active && !reduced && flash > 0f;
            float fade = emberOn ? EcArt.Ease(t / 1.2f) : 0f;
            for (int i = 0; i < _ecEmber.Length; i++)
            {
                var q = _ecEmber[i];
                if (!emberOn) { EcHide(q); continue; }
                float speed = 50f + 120f * EcArt.Hash(i, 51f);
                float rise = ((t * speed + EcArt.Hash(i, 52f) * 1000f) % 1000f) * 1.05f * sy;
                float x = (-960f + 40f + EcArt.Hash(i, 53f) * 1840f) * sx + 24f * Mathf.Sin(t * 1.3f + i);
                float y = -r.height * 0.5f + 24f * sy + rise;
                float tw = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(t * (2f + EcArt.Hash(i, 54f) * 3f) + i));
                float size = i % 4 == 0 ? 8f : 4f;
                EcTint(q, i % 3 != 0 ? gold : white, 0.55f * tw * flash * fade);
                EcPlace(q.rectTransform, EcSnap(x, ox), oy - Mathf.Round((oy - y) / EcD.DotPx) * EcD.DotPx, size, size);
            }

            // 金の粒 (脈と同じ時刻に、出荷の工程の帯から昇る。売値 ×1.5 が出荷にかかる印)
            bool moteOn = active && !reduced && flash > 0f && havePort;
            int k1 = moteOn ? (int)Mathf.Floor(t / EcD.PulseSeconds) : 0;
            for (int slot = 0; slot < 2; slot++)
            {
                int k = k1 - slot;
                float age = t - k * EcD.PulseSeconds;
                bool live = moteOn && k >= 0 && age >= 0f && age <= 1.5f;
                float u = live ? age / 1.5f : 0f;
                for (int i = 0; i < EcD.MoteCount; i++)
                {
                    var q = _ecMote[slot * EcD.MoteCount + i];
                    if (!live) { EcHide(q); continue; }
                    float hx = EcArt.Hash(k * 7 + i, 3f), hy = EcArt.Hash(k * 7 + i, 4f);
                    float x = pc.x - ps.x * 0.5f + 20f + hx * Mathf.Max(10f, ps.x - 40f);
                    float y = pc.y - ps.y * 0.5f + 16f + (160f + 560f * hy) * EcArt.EaseOut(u) * sy + i * 14f * u;
                    float size = i % 2 == 1 ? 8f : 4f;
                    float a = 0.8f * (1f - u) * Mathf.Min(1f, u / 0.1f) * flash;
                    EcTint(q, gold, a);
                    EcPlace(q.rectTransform, EcSnap(x, ox), oy - Mathf.Round((oy - y) / EcD.DotPx) * EcD.DotPx, size, size);
                    q.rectTransform.localRotation = i % 2 == 1 ? Quaternion.Euler(0f, 0f, 45f) : Quaternion.identity; // 菱形と四角
                }
            }
        }

        // ================= 前兆の札・ヒント欄・札の絵 =================

        private void EcUpdateChip(bool omen, float secondsLeft)
        {
            bool on = omen && EcD.OmenChipOn;
            if (_ecChip.gameObject.activeSelf != on) _ecChip.gameObject.SetActive(on);
            if (!on) { _ecChipKey = int.MinValue; return; }
            _ecChip.anchoredPosition = new Vector2(-(ChainR + 12f), SideX + BottomH + 8f);
            int sec = Mathf.Max(0, Mathf.CeilToInt(secondsLeft - 1e-4f));
            if (sec == _ecChipKey) return;
            _ecChipKey = sec;
            _ecChipLabel.text = $"◆ 前兆　{sec / 60}:{sec % 60:00}";
        }

        /// <summary>ヒント欄の一言 (場面が変わったときに出す。ほかの一言に置き換わっていなければ、6 秒で消えるたびに出し直す)。</summary>
        private void EcHint(EcStage stage, float t, float left)
        {
            int step; string text;
            switch (stage)
            {
                case EcStage.Omen: step = t < EcD.LockAt ? 0 : t < EcD.FirstContact ? 1 : 2; text = step == 0 ? EcD.HintOmen0 : step == 1 ? EcD.HintOmen1 : EcD.HintOmen2; break;
                case EcStage.Arrive: step = t < 2.4f ? 3 : t < 4.2f ? 4 : 5; text = step == 3 ? EcD.HintArrive0 : step == 4 ? EcD.HintArrive1 : EcD.HintArrive2; break;
                case EcStage.Active:
                    step = left > EcD.ThinSeconds ? 6 : 7;
                    text = step == 6 ? string.Format(EcD.HintActive, LineSpecial.EclipseSaleOf(_s).ToString("0.##")) : EcD.HintActiveThin;
                    break;
                default: step = 8; text = EcD.HintEnd; break;
            }
            if (step != _ecHintStep) { _ecHintStep = step; Say(text); }
            else if (_message == text && _messageUntil - Time.unscaledTime < 1.5f) Say(text);
        }

        /// <summary>札 (860×206) に日食の小さな絵 (296×124)。来たの札を作るとき (SetupSpecialBanner) に部品を用意する。</summary>
        private void SetupEclipseBanner(LineSpecialDef d)
        {
            if (_ecArtBox == null)
            {
                var box = S.Image(_spBanner, "EclipseArt", S.Cut(8), S.TealDeep);
                _ecArtBox = box.rectTransform;
                S.Place(_ecArtBox, 528, 66, 300, 128);
                _ecArtTex = new Texture2D(EcD.ArtW, EcD.ArtH, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                _ecArtPx = new Color32[EcD.ArtW * EcD.ArtH];
                var rt = S.Rect(_ecArtBox, "Art");
                S.Stretch(rt, 2, 2, 2, 2);
                _ecArtRaw = rt.gameObject.AddComponent<RawImage>();
                _ecArtRaw.texture = _ecArtTex;
                _ecArtRaw.raycastTarget = false;
            }
            bool eclipse = d != null && d.Id == "eclipse";
            _ecArtBox.gameObject.SetActive(eclipse);
            _ecArtKey = int.MinValue;
            // 絵を置くぶん、説明の文字を左に寄せる (モックの 468px)
            S.Place(_spBody.rectTransform, 32, 120, eclipse ? 468 : 796, 70);
        }

        private void EcUpdateBannerArt(bool arrive, EcArt.State st, float g, bool reduced)
        {
            if (_ecArtBox == null || !_ecArtBox.gameObject.activeInHierarchy) return;
            if (!arrive) return;
            float tw = reduced ? 0f : g;
            int key = Mathf.RoundToInt(st.Off * 32f) * 1000 + Mathf.RoundToInt(st.Ring * 8f) * 7 + (int)(tw * 6f) * 13 + (int)(st.Cor * 8f);
            if (key == _ecArtKey) return;
            _ecArtKey = key;
            var art = st;
            art.MoonSolid = true;
            art.MoonOn = true;
            art.Cor = Mathf.Max(art.Cor, 0f);
            EcArt.FillBannerArt(_ecArtPx, EcD.ArtW, EcD.ArtH, art, tw, reduced);
            _ecArtTex.SetPixels32(_ecArtPx);
            _ecArtTex.Apply(false);
        }
    }
}

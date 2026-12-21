using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 商船団の専用演出の数値 (Issue #266)。Claude Design のモック Tools/design-mock-event-fx/index.html の「商船団」と同じ値 (単位 px・秒)。
    /// 時刻のうち曲と同じもの (汽笛・航路の灯・旋律・船の位置) は Core の <see cref="ConvoyShow"/> にある。ここは見た目の数値だけ。
    /// </summary>
    public static class ConvoyFxDefs
    {
        // ---- 画面の座標 (1920x1080。左上が原点・下向きが +y。モックと同じ) ----
        // 右にそろえるもの (航路・船・汽笛) は右の状態列の手前 (LaneClip) を、下にそろえるものは画面の下を基準にして、21:9 でも 16:10 でも同じ場所に出す
        public const float RefW = 1920f, RefH = 1080f;
        public const float LaneY = 966f, LaneX0 = 1500f, LaneClip = 1504f, LaneLeft = 40f, ShipBottom = 908f;
        public const float BeaconX0 = 1460f, BeaconDx = 150f, BeaconHalf = 5f;
        public const int Beacons = 10;
        public const float LaneDashLen = 12f, LaneDashPeriod = 24f, LaneAlpha = 0.34f;
        public const float HornY = 850f;

        // ---- 前兆 ----
        public const float LaneGrowSeconds = 5.8f;
        public const float BeaconRipple = 0.7f, BeaconRippleR0 = 6f, BeaconRippleR1 = 70f, BeaconRippleStep = 4f, BeaconRippleAlpha = 0.55f;
        public const float RumbleFrom = 4.2f, RumbleRamp = 1.8f, RumbleAmp = 3.2f;
        public const float SpeedFrom = 5.2f, SpeedSeconds = 0.8f;
        public const float FlashFrom = 5.85f, FlashRamp = 0.15f, FlashAlpha = 0.20f;
        public const float PeekFrom = 4f, PeekRamp = 0.8f;
        public static readonly float[,] Peek = { { 1484, 846 }, { 1492, 858 }, { 1478, 866 } }; // 右の陰にのぞく先頭の船の灯り (四角 3 つ)

        // ---- 揺れ (「画面のゆれ」の設定と、地震と同じ _chain への足し込み)。強さの調整はここ ----
        /// <summary>揺れの振れの上限 (px)。揺れすぎなら下げる (仕様の決めてほしいこと 3)。</summary>
        public const float ShakeMax = 16f;
        /// <summary>揺れ全体に掛ける倍率 (1 = モックどおり)。</summary>
        public const float ShakeGain = 1f;
        public const float HornShakeOmenBase = 3f, HornShakeOmenPer = 4f, HornShakeSeconds = 0.5f;
        public static readonly float[] ArriveShake = { 16f, 12f };
        public const float ArriveShakeSeconds = 0.7f, DepartShake = 9f, DepartShakeSeconds = 0.8f, DealShake = 13f, DealShakeSeconds = 0.6f;
        public const float BeatPulse = 2.2f, BeatPulseSeconds = 0.16f, BarPulse = 2.5f, BarPulseSeconds = 0.3f;

        // ---- 来た ----
        public const float ArriveFlash = 0.55f, ArriveFlashSeconds = 0.35f, ArriveFlash2 = 0.35f;
        public const float ArriveBracketSeconds = 0.35f, ArriveBracketFade = 1.0f;
        public const float HornShockAlpha = 0.5f;

        // ---- 船 ----
        public const float ShipGap = 36f;
        public const float FlameMax = 420f, FlameBase = 24f, FlameGain = 0.26f;
        public const float WindowBase = 0.72f, WindowBar = 0.28f;
        public const float UnderGlowH = 46f, UnderGlowAlpha = 0.16f;

        // ---- 取引成立 ----
        public const int DealBoxes = 12;
        public const float DealFlash = 0.6f, DealRingSeconds = 1.0f, DealTextFrom = 1.2f, DealSeconds = 2.0f;
        public const float FxBoxX = 1706f, FxBoxY = 608f; // 「効いている効果」の欄の中心 (実際の欄が取れないときだけ使う)

        // ---- 品物が効いている間の絵 ----
        public const float ItemBracketArm = 20f, ItemBracketPop = 40f, ItemBracketAlpha = 0.30f, ItemPulseSeconds = 1.6f;

        // ---- 粒の上限 (同時) ----
        public const int ParticleMax = 60;
        public const int PoolMax = 700;

        // ---- 文字 ----
        public const float DealTextSize = 24f;
    }

    /// <summary>
    /// 商船団の専用演出 (Issue #266。仕様 Tools/design-mock-event-fx/spec.md の「商船団」)。
    /// 前兆 (6 秒。Core の Omen 段階) → ① 来た → ② 通りかかる (札の 30 秒) → ③ 買って店を出た (取引成立 → 1 秒後に出発) / ④ 買わずに去る。
    /// 時計は Core の状態から出す: 前兆は SpecialLeft、来てからの経過 E は 30 − SpecialLeft (読み直しても同じ位置。ポップアップを閉じた瞬間が 0 秒)。
    /// 店を出たあと (Core は終わっている) は、出た瞬間の E を覚えて実時間で進める。
    /// 色はティール (情報) と白 (灯りの芯) だけ。形は筋・角ブラケット・四角と菱形の粒。丸い光は出さない。FX はぜんぶ raycastTarget = false。
    /// 「動きを減らす」: 船は止まる・灯りは一定・揺れ/輪/粒/フラッシュ/速度の筋/火花は出さない・出発は 1 秒で消える。
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>同じ種類の部品を使い回す入れもの (毎フレーム、使った分だけ出して残りは隠す。並び順 = 重なり順)。</summary>
        private sealed class CvLayer
        {
            public RectTransform Parent;
            public readonly List<Image> Items = new List<Image>();
            public int N;
        }

        private sealed class CvShipView
        {
            public RectTransform Root;
            public Image Body, Lights, Glow;
            public CvLayer Bars;
            public ConvoyShipArt.Ship Art;
            public float Ox, W, H, Y;
        }

        private RectTransform _cvRoot, _cvTagRt;
        private CvLayer _cvBack, _cvFront;
        private RawImage _cvLane;
        private RectMask2D _cvClipMask;
        private CvShipView[] _cvShips;
        private Image _cvTagBack;
        private TextMeshProUGUI _cvTag, _cvDealText;
        private static Texture2D s_cvDashTex;
        private static Sprite s_cvGradient;

        // ---- 状態 ----
        private bool _cvOmenOn;          // 前兆の曲を鳴らしている
        private bool _cvMainOn;          // 本編の曲を鳴らしている
        private bool _cvMainFaded;       // 27 秒の出発で本編を小さくし始めた
        private float _cvLastE = -1f;    // 通りかかる間の直近の E (店を出た瞬間の E に使う)
        private bool _cvDepart;          // 出発の動き (店を出た・「あとで」・時間切れのあと)
        private float _cvDepT0, _cvDepE0, _cvLeaveE;
        private bool _cvBought;          // 取引成立 (買って店を出た)
        private float _cvDealT0;
        private bool _cvDismissBought;   // 店を出るボタンを押したとき、買った品があった
        private string _cvLastBoughtName;
        private int _cvHintKey;
        private double _cvPrevClock = -1;
        private int _cvStall;
        private int _cvPartLeft;
        private Vector2 _cvChainOffset;
        private readonly Dictionary<string, float> _cvItemT0 = new Dictionary<string, float>();

        // 1 フレームのあいだ使う値 (UpdateConvoyFx が決める)
        private Vector2 _cvHalf;
        private float _cvClipX;
        private bool _cvReduced;
        private float _cvFlash;

        // ================= 座標 (モックの座標 → 演出の層の座標。中央が原点・上向きが +y) =================

        private float CvRx(float mx) => _cvClipX + (mx - ConvoyFxDefs.LaneClip);      // 右 (状態列の手前) にそろえる
        private float CvLx(float mx) => -_cvHalf.x + mx;                               // 左にそろえる
        private float CvTy(float my) => -_cvHalf.y + (ConvoyFxDefs.RefH - my);         // 下にそろえる
        private float CvScreenY(float my) => _cvHalf.y - my / ConvoyFxDefs.RefH * _cvHalf.y * 2f; // 画面の高さに比例 (速度の筋)

        private static float CvCl(float u) => Mathf.Clamp01(u);
        private static float CvEase(float u) { u = CvCl(u); return u * u * (3 - 2 * u); }
        private static float CvEo(float u) { u = CvCl(u); return 1 - (1 - u) * (1 - u) * (1 - u); }
        private static float CvShk(float t, float t0, float amp, float dur)
        {
            float a = t - t0;
            if (a < 0 || a > dur) return 0;
            float k = 1 - a / dur;
            return amp * k * k;
        }

        // ================= 作る =================

        private void BuildConvoyFx()
        {
            _cvRoot = S.Rect(_spFxRoot, "Convoy");
            S.Stretch(_cvRoot);
            // 航路の点線 (24px の絵を横に並べる。右の端から 12px の線・12px の空き)
            var lane = S.Rect(_cvRoot, "Lane");
            lane.anchorMin = lane.anchorMax = lane.pivot = new Vector2(0.5f, 0.5f);
            _cvLane = lane.gameObject.AddComponent<RawImage>();
            _cvLane.texture = ConvoyDashTexture();
            _cvLane.raycastTarget = false;
            _cvLane.color = Color.clear;
            _cvBack = new CvLayer { Parent = S.Rect(_cvRoot, "Back") };
            S.Stretch(_cvBack.Parent);
            // 船・炎・火花は、右の状態列の手前で切る
            var clip = S.Rect(_cvRoot, "ShipClip");
            S.Stretch(clip);
            _cvClipMask = clip.gameObject.AddComponent<RectMask2D>();
            var fleet = ConvoyShipArt.Fleet();
            _cvShips = new CvShipView[fleet.Length];
            float ox = 0f;
            for (int i = 0; i < fleet.Length; i++)
            {
                _cvShips[i] = new CvShipView { Art = fleet[i], Ox = ox, W = fleet[i].W, H = fleet[i].H };
                _cvShips[i].Y = ConvoyFxDefs.ShipBottom - _cvShips[i].H;
                ox += _cvShips[i].W + ConvoyFxDefs.ShipGap;
            }
            for (int i = fleet.Length - 1; i >= 0; i--)
            {
                var v = _cvShips[i];
                v.Root = S.Rect(clip, "Ship" + i);
                v.Root.anchorMin = v.Root.anchorMax = v.Root.pivot = new Vector2(0.5f, 0.5f);
                v.Root.sizeDelta = Vector2.zero;
                v.Body = CvShipImage(v.Root, "Body", v.Art.Body, v.W, v.H);
                v.Lights = CvShipImage(v.Root, "Lights", v.Art.Lights, v.W, v.H);
                v.Glow = CvShipImage(v.Root, "UnderGlow", CvGradientSprite(), v.W - 12f, ConvoyFxDefs.UnderGlowH);
                v.Bars = new CvLayer { Parent = v.Root };
                v.Root.gameObject.SetActive(false);
            }
            _cvFront = new CvLayer { Parent = S.Rect(_cvRoot, "Front") };
            S.Stretch(_cvFront.Parent);
            _cvDealText = L(_cvRoot, "DealText", "", ConvoyFxDefs.DealTextSize, S.Teal, TextAlignmentOptions.Center);
            _cvDealText.raycastTarget = false;
            _cvDealText.rectTransform.sizeDelta = new Vector2(640, 40);
            _cvDealText.gameObject.SetActive(false);
            _cvRoot.gameObject.SetActive(false);
        }

        private Image CvShipImage(Transform parent, string name, Sprite sprite, float w, float h)
        {
            var img = S.Image(parent, name, sprite, Color.white, false);
            img.raycastTarget = false;
            img.preserveAspect = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            return img;
        }

        private static Texture2D ConvoyDashTexture()
        {
            if (s_cvDashTex != null) return s_cvDashTex;
            int w = (int)ConvoyFxDefs.LaneDashPeriod, dash = (int)ConvoyFxDefs.LaneDashLen;
            var px = new Color32[w * 2];
            for (int y = 0; y < 2; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = x >= w - dash ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0); // 右の半分が線
            s_cvDashTex = new Texture2D(w, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat, name = "ConvoyDash" };
            s_cvDashTex.SetPixels32(px);
            s_cvDashTex.Apply(false, false);
            return s_cvDashTex;
        }

        /// <summary>上が濃く、下へ消える白い帯 (向きを回して、汽笛の筋・枠のフラッシュ・船底の光に使う)。</summary>
        private static Sprite CvGradientSprite()
        {
            if (s_cvGradient == null) s_cvGradient = S.VerticalGradient(new Color(1, 1, 1, 1), new Color(1, 1, 1, 0));
            return s_cvGradient;
        }

        /// <summary>ヒントバーの右端の前兆の札 (惑星の歌と同じ場所・同じ作り。幅 300・高さ 56)。右の札の上に重ねる。</summary>
        private void BuildConvoyTag(RectTransform hint)
        {
            _cvTagBack = S.Image(hint, "ConvoyTag", S.Cut(6), S.Hex(0x0B1F27));
            _cvTagRt = _cvTagBack.rectTransform;
            _cvTagRt.anchorMin = _cvTagRt.anchorMax = _cvTagRt.pivot = new Vector2(1, 0.5f);
            _cvTagRt.anchoredPosition = new Vector2(-8, 0);
            _cvTagRt.sizeDelta = new Vector2(300, 56);
            var edge = S.Image(_cvTagRt, "Edge", S.CutRing(6, 2), S.Teal);
            S.Stretch(edge.rectTransform);
            _cvTag = L(_cvTagRt, "Text", "", 24, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_cvTag.rectTransform, 8, 2, 8, 2);
            _cvTagRt.gameObject.SetActive(false);
        }

        // ================= 部品 (毎フレーム。並び順 = 重なり順) =================

        private void CvBegin(CvLayer l) { l.N = 0; }

        private void CvEnd(CvLayer l)
        {
            for (int i = l.N; i < l.Items.Count; i++)
                if (l.Items[i].gameObject.activeSelf) l.Items[i].gameObject.SetActive(false);
        }

        private Image CvImg(CvLayer l)
        {
            if (l.N >= l.Items.Count)
            {
                if (l.Items.Count >= ConvoyFxDefs.PoolMax) return null;
                var img = S.Image(l.Parent, "B", null, Color.clear, false);
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                l.Items.Add(img);
            }
            var it = l.Items[l.N++];
            if (!it.gameObject.activeSelf) it.gameObject.SetActive(true);
            return it;
        }

        /// <summary>棒・四角 (中心 c・長さ w・太さ h・角度 ang)。sp があれば帯の絵 (上が濃く下へ消える。回して向きを決める)。</summary>
        private void CvBar(CvLayer l, Vector2 c, float w, float h, float ang, Color col, Sprite sp = null)
        {
            if (col.a <= 0.004f || w <= 0f || h <= 0f) return;
            var img = CvImg(l);
            if (img == null) return;
            img.sprite = sp;
            var rt = img.rectTransform;
            rt.anchoredPosition = c;
            rt.sizeDelta = new Vector2(w, h);
            rt.localRotation = Mathf.Approximately(ang, 0f) ? Quaternion.identity : Quaternion.Euler(0, 0, ang);
            img.color = col;
        }

        /// <summary>モックの rect(x, y, w, h) と同じ (x・y は左上。右にそろえるなら CvRx を通した x を渡す)。</summary>
        private void CvRect(CvLayer l, float x, float topY, float w, float h, Color col)
            => CvBar(l, new Vector2(x + w * 0.5f, topY - h * 0.5f), w, h, 0f, col);

        /// <summary>菱形 (中心から角までが s)。</summary>
        private void CvDia(CvLayer l, float x, float y, float s, Color col)
            => CvBar(l, new Vector2(x, y), s * 1.41421f, s * 1.41421f, 45f, col);

        /// <summary>十字のきらめき (中心から先までが s)。</summary>
        private void CvGlint(CvLayer l, float x, float y, float s, Color col)
        {
            CvBar(l, new Vector2(Mathf.Round(x), Mathf.Round(y)), 2f, s * 2f, 0f, col);
            CvBar(l, new Vector2(Mathf.Round(x), Mathf.Round(y)), s * 2f, 2f, 0f, col);
        }

        /// <summary>衝撃波の菱形の輪 (横 r・縦 0.6r の菱形の縁)。age が 0〜dur のあいだ出す。動きを減らすときは出さない。</summary>
        private void CvRing(CvLayer l, float x, float y, float age, float dur, float r0, float r1, Color col, float al, float w)
        {
            if (age < 0 || age > dur || _cvReduced) return;
            float u = age / dur, r = r0 + (r1 - r0) * CvEo(u);
            var c = Alpha(col, al * (1 - u));
            float len = Mathf.Sqrt(r * r + (0.6f * r) * (0.6f * r)) + w;
            float ang = Mathf.Atan2(0.6f, 1f) * Mathf.Rad2Deg;
            CvBar(l, new Vector2(x - r * 0.5f, y + r * 0.3f), len, w, ang, c);
            CvBar(l, new Vector2(x + r * 0.5f, y + r * 0.3f), len, w, -ang, c);
            CvBar(l, new Vector2(x - r * 0.5f, y - r * 0.3f), len, w, -ang, c);
            CvBar(l, new Vector2(x + r * 0.5f, y - r * 0.3f), len, w, ang, c);
        }

        /// <summary>角ブラケット (中心 c・大きさ size の四隅に、腕の長さ arm・太さ th の L 字)。</summary>
        private void CvBracket(CvLayer l, Vector2 c, Vector2 size, float arm, float th, Color col)
        {
            if (col.a <= 0.004f) return;
            for (int sx = -1; sx <= 1; sx += 2)
            for (int sy = -1; sy <= 1; sy += 2)
            {
                var corner = c + new Vector2(sx * size.x * 0.5f, sy * size.y * 0.5f);
                CvBar(l, corner + new Vector2(-sx * arm * 0.5f, -sy * th * 0.5f), arm, th, 0f, col);
                CvBar(l, corner + new Vector2(-sx * th * 0.5f, -sy * arm * 0.5f), th, arm, 0f, col);
            }
        }

        /// <summary>枠のフラッシュ: 画面の四辺から内へ消える光 (幅 150) と、全体の薄い白。動きを減らすときは出さない。</summary>
        private void CvFrameFlash(float a, Color col)
        {
            if (a <= 0.01f || _cvReduced) return;
            const float d = 150f;
            float w = _cvHalf.x * 2f, h = _cvHalf.y * 2f;
            var c = Alpha(col, a);
            var g = CvGradientSprite();
            CvBar(_cvFront, new Vector2(0, _cvHalf.y - d * 0.5f), w, d, 0f, c, g);          // 上: 縁が濃い
            CvBar(_cvFront, new Vector2(0, -_cvHalf.y + d * 0.5f), w, d, 180f, c, g);       // 下
            CvBar(_cvFront, new Vector2(-_cvHalf.x + d * 0.5f, 0), h, d, 90f, c, g);        // 左 (回すので、長さと太さを入れ替えて渡す)
            CvBar(_cvFront, new Vector2(_cvHalf.x - d * 0.5f, 0), h, d, -90f, c, g);        // 右
            CvBar(_cvFront, Vector2.zero, w, h, 0f, Alpha(Color.white, a * 0.28f));
        }

        /// <summary>速度の筋: 右から左へ流れる細い横線 (t0 から dur 秒)。</summary>
        private void CvSpeedLines(float t, float t0, float dur, int n, float al)
        {
            float a = t - t0;
            if (a < 0 || a > dur || _cvReduced) return;
            float f = Mathf.Sin(Mathf.PI * a / dur);
            float w = _cvHalf.x * 2f;
            for (int i = 0; i < n; i++)
            {
                float r = (i * 7919 % 1000) / 1000f;
                float y = 70f + (i * 104729 % 940);
                float v = 1500f + 1500f * r, len = 180f + 360f * r;
                float x = (1f - ((a * v / 1700f + r * 3f) % 1f)) * (w + 40f + len) - len;
                CvRect(_cvFront, Mathf.Round(-_cvHalf.x + x), CvScreenY(y), Mathf.Round(len), i % 4 != 0 ? 2f : 4f, Alpha(i % 5 != 0 ? S.Teal : Color.white, al * f * (0.35f + 0.65f * r)));
            }
        }

        // ================= 状態の切り替え (NoticeSpecialChange・店のボタンから) =================

        /// <summary>
        /// 商船団の段階が変わった (NoticeSpecialChange から)。戻り値 true なら、あとの共通の処理 (ポップアップ・お知らせ) は要らない。
        /// 前兆のはじまり → 前兆の曲と絵・札 (UpdateConvoyFx)。前兆の終わり (または読み直し) → 「来た」ポップアップ → 閉じたら ① 来た。
        /// 店を出た・「あとで」・時間切れ → 出発の動き。
        /// </summary>
        private bool ConvoyNoticeChange(LineSpecialDef def, string id, LineSpecialPhase phase, LineSpecialPhase wasPhase)
        {
            if (id != null && phase == LineSpecialPhase.Omen && wasPhase != LineSpecialPhase.Omen)
            {
                ClearSelectionQuiet();
                _cvDepart = false;
                _cvBought = false;
                _cvOmenOn = false;
                _cvMainOn = false;
                _cvMainFaded = false;
                _cvLastE = -1f;
                if (_audio != null) _audio.PrepareConvoy();
                Save();
                Refresh();
                return true;
            }
            if (id != null && phase == LineSpecialPhase.Notice && wasPhase != LineSpecialPhase.Notice && wasPhase != LineSpecialPhase.Open)
            {
                ClearSelectionQuiet();
                _cvDepart = false;
                _cvBought = false;
                _cvMainOn = false;
                _cvMainFaded = false;
                Sound(Sfx.Star);
                OpenSpecialIntro(def, () => SpecialEntranceFx(def)); // 閉じたら共通の入場 (ティールの閃光・角・走査線)。船と汽笛は UpdateConvoyFx が E から出す
                Save();
                Refresh();
                return true;
            }
            if (id == null && wasPhase != LineSpecialPhase.None) ConvoyEnded();
            return false;
        }

        /// <summary>Core の商船団が終わった (店を出た・「あとで」・時間切れ・前兆の途中でやめた)。出発の動きを始める。</summary>
        private void ConvoyEnded()
        {
            bool bought = _cvDismissBought;
            _cvDismissBought = false;
            if (_cvLastE < 0f || EscapeOpen || LineOxygen.Out(_s))
            {
                if (_audio != null) _audio.StopConvoy(ConvoyBgmCutFade());
                _cvOmenOn = _cvMainOn = false;
                _cvLastE = -1f;
                return;
            }
            float now = Time.unscaledTime;
            _cvDepart = true;
            _cvDepT0 = now;
            _cvDepE0 = _cvLastE;
            _cvLeaveE = (float)ConvoyShow.LeaveAtOnDismiss(_cvLastE, bought);
            _cvBought = bought;
            _cvDealT0 = now;
            _cvLastE = -1f;
            if (_audio != null)
            {
                if (bought) _audio.PlayConvoyDeal(); // 取引成立の曲を 1 回。同時に本編を 3 秒で小さくする
                else if (!_cvMainFaded) _audio.FadeConvoyMain(ConvoyBgmFade());
            }
            _cvMainFaded = true;
        }

        private static float ConvoyBgmFade() => (float)WakuseiKojocho.Core.Bgm.ConvoyBgm.DealMainFadeSeconds;
        private static float ConvoyBgmCutFade() => (float)WakuseiKojocho.Core.Bgm.ConvoyBgm.CutFadeSeconds;

        /// <summary>「店を出る」を押した (OnSpecialShopClose から。Dismiss の前)。買った品があれば取引成立、無ければ買わずに去る。</summary>
        private void ConvoyOnShopClose()
        {
            var d = LineSpecial.Current(_s);
            _cvDismissBought = d != null && d.Id == "convoy" && _s.SpecialSold.Count > 0;
        }

        /// <summary>「あとで」を押した (OnSpecialLater から。Dismiss の前)。</summary>
        private void ConvoyOnLater()
        {
            _cvDismissBought = false;
        }

        /// <summary>店で品物を買った (名前を取引成立の文字に使う)。</summary>
        private void ConvoyOnBought(string goodName)
        {
            if (_s != null && _s.SpecialId == "convoy") _cvLastBoughtName = goodName;
        }

        // ================= 毎フレーム (UpdateSpecial から) =================

        private void UpdateConvoyFx(bool canShow)
        {
            if (_cvRoot == null || _s == null) return;
            float now = Time.unscaledTime;
            _cvReduced = MotionPrefs.Reduced;
            _cvFlash = MotionPrefs.FlashScale;
            bool blocked = EscapeOpen || LineOxygen.Out(_s);
            bool isCv = _s.SpecialId == "convoy";
            double omenG = ConvoyShow.OmenElapsed(_s);
            double passE = ConvoyShow.Elapsed(_s);
            bool shopOpen = isCv && _s.SpecialPhase == LineSpecialPhase.Open;

            // ---- 時計 ----
            int mode = 0; // 0 なし / 1 前兆 / 2 通りかかる / 3 出発のあと
            float G = 0f, E = -1f;
            if (omenG >= 0) { mode = 1; G = (float)omenG; }
            else if (passE >= 0) { mode = 2; E = (float)passE; _cvLastE = E; }
            else if (_cvDepart)
            {
                mode = 3;
                E = _cvDepE0 + (now - _cvDepT0);
                float end = _cvReduced ? _cvLeaveE + 1.2f : _cvLeaveE + (float)ConvoyShow.DepartSeconds + 0.6f;
                if (blocked || E > end) { _cvDepart = false; mode = 0; _cvEndHintUntil = now + 4f; }
            }
            if (blocked && mode != 0) { mode = 0; _cvDepart = false; }

            // ---- 曲 (画面を開いていても進める。音と時計がずれないように) ----
            ConvoyAudio(mode, G, E, canShow && !blocked, shopOpen, blocked);

            // ---- 揺れ・札・ヒント・絵 ----
            _cvChainOffset = Vector2.zero;
            bool tag = mode == 1 && canShow;
            if (_cvTagRt != null)
            {
                if (_cvTagRt.gameObject.activeSelf != tag) { _cvTagRt.gameObject.SetActive(tag); if (tag) _cvTagRt.SetAsLastSibling(); }
                if (tag) _cvTag.text = "◆ 前兆　" + ShopClock(Math.Max(0, _s.SpecialLeft));
            }
            int hintKey = ConvoyHintKey(mode, G, E, now);
            if (hintKey != _cvHintKey) { _cvHintKey = hintKey; RefreshBottom(); }
            ConvoyBanner(mode, E);

            var items = ConvoyShow.ActiveItems(_s);
            bool anyItem = items.Count > 0;
            bool draw = canShow && !blocked && (mode != 0 || anyItem);
            if (_cvRoot.gameObject.activeSelf != draw) _cvRoot.gameObject.SetActive(draw);
            if (!draw)
            {
                if (!anyItem) _cvItemT0.Clear();
                return;
            }

            _cvHalf = FxHalf;
            if (_cvHalf.x < 100f || _cvHalf.y < 100f) return;
            _cvClipX = ConvoyClipX();
            _cvClipMask.padding = new Vector4(0, 0, Mathf.Max(0f, _cvHalf.x - _cvClipX), 0);
            _cvPartLeft = ConvoyFxDefs.ParticleMax;

            CvBegin(_cvBack);
            CvBegin(_cvFront);
            foreach (var v in _cvShips) CvBegin(v.Bars);

            float dealGb = _cvBought ? now - _cvDealT0 : -1f;
            float leaveE = mode == 3 ? _cvLeaveE : mode == 2 ? (float)ConvoyShow.DepartAt : (float)ConvoyShow.DepartAt;
            if (mode == 2 || mode == 3)
            {
                CvLane(0f, E, leaveE, mode);
                CvShips(E, leaveE);
                if (mode == 2 && E < leaveE) CvCargo(E, leaveE);
                CvHorn(_cvFront, leaveE, E, 0.6f);
                CvArrive(E);
                CvSpeedLines(E, leaveE, 1.6f, 22, 0.4f);
                if (E >= leaveE) CvFrameFlash(0.28f * Mathf.Pow(1 - CvCl((E - leaveE) / 0.4f), 2), S.Teal);
                if (E >= ConvoyShow.Intro && E < leaveE)
                {
                    float bq = (float)((E - ConvoyShow.Intro) % ConvoyShow.Beat);
                    CvRing(_cvFront, CvRx(ConvoyFxDefs.LaneClip - 60f), CvTy(ConvoyFxDefs.LaneY), bq, 0.4f, 6f, 90f, S.Teal, 0.35f, 2f);
                }
            }
            else if (mode == 1)
            {
                CvLane(G, -1f, -1f, 1);
                CvOmen(G);
            }
            else CvLane(0f, -1f, -1f, 0);
            if (_cvBought && dealGb >= 0f) CvDeal(dealGb, E, leaveE);
            else if (_cvDealText.gameObject.activeSelf) _cvDealText.gameObject.SetActive(false);
            CvItems(items, now);
            CvEnd(_cvBack);
            CvEnd(_cvFront);
            foreach (var v in _cvShips) CvEnd(v.Bars);

            // ---- 揺れ (「画面のゆれ」の設定の強さ。地震と同じ _chain への足し込み) ----
            _cvChainOffset = ConvoyShake(mode, G, E, leaveE, dealGb, now);
            if (_cvBought && dealGb > ConvoyFxDefs.DealSeconds + 0.1f && mode != 3) _cvBought = false;
        }

        /// <summary>右の状態列 (畳んでいるときは細い帯) の左の端。船・航路はここで切る・ここにそろえる。</summary>
        private float ConvoyClipX()
        {
            var rt = _sidesCollapsed && _railR != null ? _railR : _statusPanel;
            if (rt != null && TileRect(rt, out var c, out var size) && size.x > 1f) return c.x - size.x * 0.5f;
            return _cvHalf.x - (ConvoyFxDefs.RefW - ConvoyFxDefs.LaneClip);
        }

        // ================= 曲 =================

        private void ConvoyAudio(int mode, float G, float E, bool visible, bool shopOpen, bool blocked)
        {
            if (_audio == null) return;
            if (blocked)
            {
                if (_cvOmenOn || _cvMainOn) _audio.StopConvoy(ConvoyBgmCutFade());
                _cvOmenOn = _cvMainOn = false;
                return;
            }
            if (mode == 1)
            {
                if (!_cvOmenOn)
                {
                    _cvOmenOn = true;
                    _audio.PlayConvoyOmen(Mathf.Clamp(G, 0f, (float)ConvoyShow.OmenSeconds)); // 読み直しは前兆の残りから
                }
            }
            else if (_cvOmenOn) _cvOmenOn = false; // 前兆が終わった: 曲の余韻 (1.2 秒) は止めずに本編へ重ねる
            if (mode == 2 && visible && !_cvMainOn)
            {
                _cvMainOn = true;
                _audio.PlayConvoyMain(E); // ポップアップを閉じてから。読み直しは途中から
            }
            if (mode == 2 && E >= ConvoyShow.DepartAt && !_cvMainFaded)
            {
                _cvMainFaded = true;
                _audio.FadeConvoyMain(ConvoyBgmFade()); // 選ばないまま 27 秒: 船の出発に合わせて小さくする
            }
            // 時間が止まっている (店・メニューを開いている) あいだ・倍速のあいだは曲も止める。経過の進み方を見て決める (列挙しなくてよい)
            double clock = mode == 1 ? G : mode == 2 ? E : -1.0;
            bool running = true;
            if (clock >= 0)
            {
                if (_cvPrevClock >= 0)
                {
                    double dtr = Math.Max(0.0001, Time.deltaTime), dc = clock - _cvPrevClock;
                    running = dc > dtr * 0.5 && dc < dtr * 1.6;
                }
                _cvPrevClock = clock;
                _cvStall = running ? 0 : _cvStall + 1;
            }
            else { _cvPrevClock = -1; _cvStall = 0; }
            bool run = !shopOpen && _cvStall < 3;
            _audio.TickConvoy(mode == 2 && _cvMainOn ? E : -1f, run);
        }

        // ================= 前兆 =================

        private void CvOmen(float G)
        {
            var back = _cvBack;
            for (int h = 0; h < ConvoyShow.OmenHornTimes.Length; h++)
                CvHorn(back, (float)ConvoyShow.OmenHornTimes[h], G, (float)ConvoyShow.OmenHornPower[h]);
            for (int k = 0; k < ConvoyShow.OmenBeacons.Length; k++)
                CvRing(back, CvRx(BeaconX(k)), CvTy(ConvoyFxDefs.LaneY), G - (float)ConvoyShow.OmenBeacons[k], ConvoyFxDefs.BeaconRipple, ConvoyFxDefs.BeaconRippleR0,
                    ConvoyFxDefs.BeaconRippleR1 + ConvoyFxDefs.BeaconRippleStep * k, k > 6 ? Color.white : S.Teal, ConvoyFxDefs.BeaconRippleAlpha, 2f);
            CvSpeedLines(G, ConvoyFxDefs.SpeedFrom, ConvoyFxDefs.SpeedSeconds, 10, 0.16f + 0.1f * (G - ConvoyFxDefs.SpeedFrom));
            if (G > ConvoyFxDefs.FlashFrom) CvFrameFlash(ConvoyFxDefs.FlashAlpha * CvCl((G - ConvoyFxDefs.FlashFrom) / ConvoyFxDefs.FlashRamp), S.Teal); // 来る直前の予告フラッシュ
            // 4 秒から、右の陰に先頭の船の灯り (四角 3 つ) がのぞく
            float na = CvEase((G - ConvoyFxDefs.PeekFrom) / ConvoyFxDefs.PeekRamp);
            if (na > 0f)
                for (int j = 0; j < 3; j++)
                {
                    float bl = _cvReduced ? 1f : 0.7f + 0.3f * _cvFlash * Mathf.Sin(G * 6.283f / 1.2f + j);
                    var col = j == 0 ? Color.white : S.Teal;
                    CvRect(back, CvRx(ConvoyFxDefs.Peek[j, 0]), CvTy(ConvoyFxDefs.Peek[j, 1]), 6f, 6f, Alpha(col, 0.8f * na * bl));
                }
        }

        private static float BeaconX(int k) => ConvoyFxDefs.BeaconX0 - ConvoyFxDefs.BeaconDx * k;

        /// <summary>汽笛の筋: 右の陰から左へ伸びる 2 本の横の筋 (音が届く向き) と菱形の輪。s = 強さ。</summary>
        private void CvHorn(CvLayer l, float t0, float t, float s)
        {
            float a = t - t0;
            if (a < 0 || a > 1.5f || _cvReduced) return;
            float len = (380f + 620f * s) * CvEo(a / 0.35f);
            float al = 0.55f * s * (1 - CvCl((a - 0.3f) / 1.2f));
            float x1 = _cvClipX;
            var g = CvGradientSprite();
            // 右 (根もと) が濃く、左へ消える: 上が濃い絵を、上を右へ向けて回す
            float y0 = CvTy(832f), y1 = CvTy(850f);
            CvBar(l, new Vector2(x1 - len * 0.5f, y0 - 3f), len, 6f, -90f, Alpha(S.Teal, al), g, true);
            CvBar(l, new Vector2(x1 - len * 0.5f, y1 - 1.5f), len, 3f, -90f, Alpha(Color.white, al), g, true);
            CvRect(l, x1 - len * 0.6f, CvTy(806f), len * 0.6f, 76f, Alpha(S.Teal, 0.07f * s * (1 - CvCl(a / 1.2f))));
            float cy = CvTy(ConvoyFxDefs.HornY);
            CvRing(l, x1, cy, a, 1.1f, 30f, 560f + 700f * s, s > 0.7f ? Color.white : S.Teal, 0.5f * s, s > 0.7f ? 5f : 3f);
            if (s > 0.7f) CvRing(l, x1, cy, a - 0.12f, 1.1f, 30f, 420f + 500f * s, S.Teal, 0.4f * s, 3f);
        }

        /// <summary>帯の絵を横向きに使う (長さ len が横・太さ th が縦)。ang = −90 で上の濃い側が右になる。</summary>
        private void CvBar(CvLayer l, Vector2 c, float len, float th, float ang, Color col, Sprite sp, bool alongX)
        {
            // 回す前の幅 = 太さ、高さ = 長さ
            CvBar(l, c, th, len, ang, col, sp);
        }

        // ================= 航路 =================

        /// <summary>
        /// 航路: 工程の枠の下の細い点線と、菱形の灯 10 個 (右から左へ)。mode 1 = 前兆 (G)、2・3 = 来た以降 (E・leaveE)。
        /// 前兆では 5.8 秒かけて点線が左へ伸び、灯が時刻どおりにともる。
        /// </summary>
        private void CvLane(float G, float E, float leaveE, int mode)
        {
            bool omen = mode == 1;
            bool arrived = mode >= 2;
            float f = omen ? CvEase(G / ConvoyFxDefs.LaneGrowSeconds) : 1f;
            float xr = CvRx(ConvoyFxDefs.LaneX0), xl = Mathf.Lerp(xr, CvLx(ConvoyFxDefs.LaneLeft), f);
            float off = arrived && E > leaveE ? CvCl((E - leaveE - 0.2f) / 2.2f) : 0f;
            float la = ConvoyFxDefs.LaneAlpha * (1 - off);
            float len = Mathf.Max(0f, xr - xl);
            if (la > 0.01f && len > 2f && (omen || arrived || false))
            {
                var rt = _cvLane.rectTransform;
                rt.anchoredPosition = new Vector2((xr + xl) * 0.5f, CvTy(ConvoyFxDefs.LaneY));
                rt.sizeDelta = new Vector2(len, 2f);
                float w = len / ConvoyFxDefs.LaneDashPeriod;
                _cvLane.uvRect = new Rect(-w, 0f, w, 1f); // 右の端が線の終わりにそろう
                _cvLane.color = Alpha(S.Teal, la);
            }
            else _cvLane.color = Color.clear;
            if (!omen && !arrived) return;

            var back = _cvBack;
            for (int k = 0; k < ConvoyFxDefs.Beacons; k++)
            {
                float bx = BeaconX(k), I;
                if (omen)
                {
                    float t0 = (float)ConvoyShow.OmenBeacons[k];
                    if (G < t0) continue;
                    I = 0.5f + 0.5f * Mathf.Pow(1 - CvCl((G - t0) / 0.45f), 2);
                }
                else
                {
                    I = 0.5f;
                    if (!_cvReduced)
                    {
                        for (int h = 0; h < ConvoyShow.ArriveHorns.Length; h++)
                        {
                            float u = (E - (float)ConvoyShow.ArriveHorns[h]) / 0.6f;
                            if (u >= 0 && u <= 1.4f)
                            {
                                float xh = ConvoyFxDefs.LaneX0 - 1600f * u;
                                I = Mathf.Max(I, 0.5f + 0.5f * Mathf.Exp(-Mathf.Pow((bx - xh) / 110f, 2)));
                            }
                        }
                        if (E >= ConvoyShow.Intro && E < leaveE)
                        {
                            float ph = (float)(((E - ConvoyShow.Intro) % ConvoyShow.Beat) / ConvoyShow.Beat), xh2 = ConvoyFxDefs.LaneX0 - 1560f * ph;
                            I += 0.38f * _cvFlash * Mathf.Exp(-Mathf.Pow((bx - xh2) / 120f, 2)); // 1 拍ごとに右から左へ流れる
                        }
                    }
                    float ko = leaveE + 0.2f + 0.18f * k;
                    if (E > ko) I *= 1 - CvCl((E - ko) / 0.4f); // 出発で、右の灯から順に消える
                }
                if (_cvReduced) I = Mathf.Min(I, 0.6f);
                if (I <= 0.01f) continue;
                CvDia(back, CvRx(bx), CvTy(ConvoyFxDefs.LaneY), ConvoyFxDefs.BeaconHalf, Alpha(S.Teal, Mathf.Min(1f, I)));
                if (I > 0.85f && !_cvReduced) CvGlint(back, CvRx(bx), CvTy(ConvoyFxDefs.LaneY), 12f, Alpha(Color.white, (I - 0.85f) * 5f));
            }
        }

        // ================= 来た =================

        private void CvArrive(float E)
        {
            if (E < 0f) return;
            for (int h = 0; h < ConvoyShow.ArriveHorns.Length; h++)
                CvHorn(_cvFront, (float)ConvoyShow.ArriveHorns[h], E, h == 0 ? 0.85f : 1f);
            if (_cvReduced) return;
            CvFrameFlash(ConvoyFxDefs.ArriveFlash * Mathf.Pow(1 - CvCl(E / ConvoyFxDefs.ArriveFlashSeconds), 2), Color.white);
            if (E > 0.75f) CvFrameFlash(ConvoyFxDefs.ArriveFlash2 * Mathf.Pow(1 - CvCl((E - 0.75f) / 0.35f), 2), S.Teal);
            CvSpeedLines(E, 0f, 1.6f, 26, 0.5f);
            // 航路を囲む角ブラケットが外から閉まる
            float bu = CvCl(E / ConvoyFxDefs.ArriveBracketSeconds), bo = Mathf.Round(140f * (1 - CvEo(bu)));
            float ba = 0.9f * (1 - CvCl((E - 0.5f) / ConvoyFxDefs.ArriveBracketFade));
            float bl = CvLx(24f) - bo, br = _cvClipX + bo, bt = CvTy(690f) + bo, bb = CvTy(990f) - bo;
            CvBracket(_cvFront, new Vector2((bl + br) * 0.5f, (bt + bb) * 0.5f), new Vector2(br - bl, bt - bb), 60f, 5f, Alpha(S.Teal, ba));
            // 2 回目の汽笛で、旗艦のまわりに四角の粒が少し舞う
            for (int i = 0; i < 10; i++)
            {
                float age = E - 0.75f - i * 0.03f;
                if (age < 0 || age > 1.1f || _cvPartLeft <= 0) continue;
                _cvPartLeft--;
                var p = CvShipTop(2, E, 0.3f + 0.05f * i, (float)ConvoyShow.DepartAt);
                float u = age / 1.1f;
                float sz = i % 3 != 0 ? 5f : 7f;
                CvRect(_cvFront, Mathf.Round(p.x + (i - 5) * 14f * u), Mathf.Round(p.y + 120f * CvEo(u)), sz, sz, Alpha(i % 4 != 0 ? S.Teal : Color.white, 0.8f * (1 - u)));
            }
        }

        // ================= 船 =================

        private float CvShipX(int i, float P, float leaveE)
        {
            var v = _cvShips[i];
            if (_cvReduced) return CvLx(ConvoyFxDefs.LaneLeft) + v.Ox;
            return Mathf.Round(CvRx(ConvoyFxDefs.LaneClip) - (float)ConvoyShow.Distance(P, leaveE) + v.Ox);
        }

        private float CvShipY(int i, float P) // 船の上端 (モックの y。下向き +)
        {
            var v = _cvShips[i];
            return _cvReduced ? v.Y : Mathf.Round(v.Y + 2f * Mathf.Sin(P * 1.1f + i * 1.7f));
        }

        /// <summary>荷の粒が昇り始める点 (船の上。層の座標)。fr = 船の長さの何割目か。</summary>
        private Vector2 CvShipTop(int i, float P, float fr, float leaveE)
        {
            var v = _cvShips[i];
            float x = CvShipX(i, P, leaveE) + v.W * fr;
            float myTop = CvShipY(i, P) + (float)(v.Art.Top - 8) * ConvoyShipArt.Scale;
            return new Vector2(x, CvTy(myTop));
        }

        private void CvShips(float P, float leaveE)
        {
            float barP = P < ConvoyShow.Intro ? 1f : (float)(((P - ConvoyShow.Intro) % ConvoyShow.Bar) / ConvoyShow.Bar);
            int beat = (int)Math.Floor(P / ConvoyShow.Beat);
            float wa = _cvReduced ? 0.8f : ConvoyFxDefs.WindowBase + ConvoyFxDefs.WindowBar * _cvFlash * Mathf.Pow(1 - CvCl(barP / 0.18f), 2);
            for (int i = _cvShips.Length - 1; i >= 0; i--)
            {
                var v = _cvShips[i];
                float x = CvShipX(i, P, leaveE), y = CvShipY(i, P);
                float alpha = _cvReduced && P > leaveE ? 1 - CvCl((P - leaveE) / 1f) : 1f;
                bool out_ = x > _cvClipX + 2f || x + v.W < -_cvHalf.x - 20f || alpha <= 0f;
                if (out_) { if (v.Root.gameObject.activeSelf) v.Root.gameObject.SetActive(false); continue; }
                if (!v.Root.gameObject.activeSelf) v.Root.gameObject.SetActive(true);
                v.Root.anchoredPosition = Vector2.zero;
                var center = new Vector2(x + v.W * 0.5f, CvTy(y) - v.H * 0.5f);
                v.Body.rectTransform.anchoredPosition = center;
                v.Body.color = Alpha(Color.white, alpha);
                v.Lights.rectTransform.anchoredPosition = center;
                v.Lights.color = Alpha(v.Art.WhiteWindows ? Color.white : S.Teal, wa * alpha);
                bool glow = !_cvReduced;
                if (v.Glow.gameObject.activeSelf != glow) v.Glow.gameObject.SetActive(glow);
                if (glow)
                {
                    v.Glow.rectTransform.anchoredPosition = new Vector2(x + 6f + (v.W - 12f) * 0.5f, CvTy(ConvoyFxDefs.ShipBottom - 2f) - ConvoyFxDefs.UnderGlowH * 0.5f);
                    v.Glow.color = Alpha(S.Teal, ConvoyFxDefs.UnderGlowAlpha * alpha);
                }
                // 先頭の灯り: 1 拍ごとに前から後ろへ順に光る (BGM の拍と同じ)
                bool on = beat % _cvShips.Length == i && P >= ConvoyShow.Intro && P < leaveE;
                float I = _cvReduced ? 0.6f : 0.55f + (on ? 0.45f : 0f) * _cvFlash;
                if (P >= leaveE && !_cvReduced) I = 1f;
                var lt = v.Art.WhiteBeacon ? Color.white : S.Teal;
                float bx = x + v.Art.BeaconX, by = y + v.Art.BeaconY;
                CvRect(v.Bars, bx - 2f, CvTy(by - 2f), 6f, 6f, Alpha(lt, (0.35f + 0.65f * I) * alpha));
                if (I > 0.9f && !_cvReduced)
                {
                    CvRect(v.Bars, bx - 6f, CvTy(by - 2f), 4f, 6f, Alpha(lt, 0.8f));
                    CvRect(v.Bars, bx + 4f, CvTy(by - 2f), 4f, 6f, Alpha(lt, 0.8f));
                    CvRect(v.Bars, bx - 2f, CvTy(by - 6f), 6f, 4f, Alpha(lt, 0.8f));
                    CvRect(v.Bars, bx - 2f, CvTy(by + 4f), 6f, 4f, Alpha(lt, 0.8f));
                }
                if (!_cvReduced) CvFlames(v, i, x, y, P, leaveE);
            }
        }

        /// <summary>噴射の炎 (最長 420px) と、エンジンの後ろの四角の火花 (1 本 5 粒。粒の上限の残りだけ)。</summary>
        private void CvFlames(CvShipView v, int i, float x, float y, float P, float leaveE)
        {
            float v0 = (float)((ConvoyShow.Distance(P, leaveE) - ConvoyShow.Distance(Mathf.Max(0f, P - 0.04f), leaveE)) / 0.04);
            float fl = Mathf.Min(ConvoyFxDefs.FlameMax, ConvoyFxDefs.FlameBase + v0 * ConvoyFxDefs.FlameGain);
            for (int ei = 0; ei < v.Art.Engines.Count; ei++)
            {
                var e = v.Art.Engines[ei];
                float ex = x + e.x, ey = y + e.y;
                float len = Mathf.Max(0f, Mathf.Round(fl * (0.85f + 0.15f * Mathf.Sin(P * 40f + e.y)) / 2f) * 2f);
                if (len >= 2f)
                {
                    const float u2 = 2f;
                    CvRect(v.Bars, ex, CvTy(ey - u2 * 3f), len, u2 * 7f, Alpha(S.Teal, 0.35f));
                    CvRect(v.Bars, ex, CvTy(ey - u2 * 2f), len * 0.8f, u2 * 5f, Alpha(S.Teal, 0.8f));
                    CvRect(v.Bars, ex, CvTy(ey - u2), len * 0.5f, u2 * 3f, Alpha(Color.white, 0.95f));
                }
                for (int k = 0; k < 5; k++)
                {
                    if (_cvPartLeft <= 0) return;
                    float u = (P * 1.7f + k * 0.2f + i * 0.37f + ei * 0.11f) % 1f;
                    float sx = Mathf.Round(ex + fl * (0.5f + 1.1f * u));
                    float sy = Mathf.Round(ey + (((k * 37 + i * 11 + ei * 7) % 17) - 8) * (1 + u) * 1.2f);
                    float sz = k % 2 != 0 ? 4f : 6f;
                    _cvPartLeft--;
                    CvRect(v.Bars, sx, CvTy(sy), sz, sz, Alpha(k % 3 != 0 ? S.Teal : Color.white, 0.9f * (1 - u)));
                }
            }
        }

        /// <summary>通りかかる間: 旋律の音に合わせて、コンテナ船から荷の粒 (四角・菱形) が 1 つずつ昇る。</summary>
        private void CvCargo(float E, float leaveE)
        {
            if (_cvReduced || E < ConvoyShow.Intro) return;
            int i0 = Mathf.Max(0, (int)Math.Floor((E - ConvoyShow.Intro - 1.4) / ConvoyShow.LoopSeconds));
            int i1 = (int)Math.Floor((E - ConvoyShow.Intro) / ConvoyShow.LoopSeconds);
            for (int it = i0; it <= i1; it++)
            for (int i = 0; i < ConvoyShow.MelodyBeats.Length; i++)
            {
                float on = (float)ConvoyShow.MelodyTime(it, i), age = E - on;
                if (age < 0 || age > 1.4f || on > leaveE || _cvPartLeft <= 0) continue;
                int sh = new[] { 1, 2, 4, 3 }[i % 4];
                var p = CvShipTop(sh, on, 0.25f + 0.5f * ((i * 0.37f) % 1f), leaveE);
                float u = age / 1.4f, a = 0.8f * Mathf.Pow(1 - u, 1.2f) * Mathf.Min(1f, age / 0.06f);
                float x = Mathf.Round(p.x - (float)(ConvoyShow.Distance(E, leaveE) - ConvoyShow.Distance(on, leaveE)));
                float y = Mathf.Round(p.y + 110f * CvEo(u));
                _cvPartLeft--;
                if (i % 5 == 0) CvDia(_cvFront, x, y, 6f, Alpha(S.Teal, a));
                else CvRect(_cvFront, x - 3f, y + 3f, 6f, 6f, Alpha(i % 7 == 0 ? Color.white : S.Teal, a));
            }
        }

        // ================= 取引成立 =================

        private void CvDeal(float Gb, float E, float leaveE)
        {
            if (Gb < 0f || Gb > ConvoyFxDefs.DealSeconds) { if (_cvDealText.gameObject.activeSelf) _cvDealText.gameObject.SetActive(false); return; }
            float eBuy = _cvDepE0;
            var p = CvShipTop(2, eBuy, 0.45f, (float)ConvoyShow.DepartAt + 100f); // 買った瞬間の旗艦の位置 (出発の加速はまだ無い)
            CvFrameFlash(ConvoyFxDefs.DealFlash * _cvFlash * Mathf.Pow(1 - CvCl(Gb / 0.5f), 2), Color.white);
            if (!_cvReduced)
            {
                float u = Gb / ConvoyFxDefs.DealRingSeconds;
                if (u <= 1f)
                {
                    float r = 40f + 660f * CvEo(u);
                    CvRing(_cvFront, p.x, p.y, u, 1f, r, r, S.Teal, 0.5f, 3f); // 大きな菱形 (動かない 1 つ)
                }
                for (int rk = 1; rk < 3; rk++)
                    CvRing(_cvFront, p.x, p.y, Gb - 0.14f * rk, 1.0f, 30f, 520f + 260f * rk, rk > 1 ? Color.white : S.Teal, 0.45f, 3f);
                // 荷の箱 12 個が弧をえがいて「効いている効果」の欄へ飛ぶ
                var box = ConvoyFxBox();
                for (int i = 0; i < ConvoyFxDefs.DealBoxes; i++)
                {
                    float a = (Gb - 0.1f - i * 0.045f) / 0.8f;
                    if (a < 0 || a > 1.15f || _cvPartLeft <= 0) continue;
                    _cvPartLeft--;
                    float q = CvEo(Mathf.Min(1f, a));
                    float cx = (p.x + box.x) * 0.5f, cy = Mathf.Max(p.y, box.y) + 260f + i * 12f;
                    float x = (1 - q) * (1 - q) * p.x + 2 * (1 - q) * q * cx + q * q * box.x;
                    float y = (1 - q) * (1 - q) * p.y + 2 * (1 - q) * q * cy + q * q * box.y;
                    float al = a > 1f ? 1 - (a - 1f) / 0.15f : 1f;
                    CvRect(_cvFront, Mathf.Round(x - 5f), Mathf.Round(y + 5f), 10f, 10f, Alpha(S.Teal, 0.9f * al));
                    CvRect(_cvFront, Mathf.Round(x - 2f), Mathf.Round(y + 2f), 4f, 4f, Alpha(Color.white, al));
                }
            }
            float ta = 1 - CvCl((Gb - ConvoyFxDefs.DealTextFrom) / 0.6f);
            bool text = ta > 0f && !string.IsNullOrEmpty(_cvLastBoughtName);
            if (_cvDealText.gameObject.activeSelf != text) _cvDealText.gameObject.SetActive(text);
            if (text)
            {
                _cvDealText.text = "買った　" + _cvLastBoughtName;
                _cvDealText.color = Alpha(S.Teal, ta);
                _cvDealText.rectTransform.anchoredPosition = new Vector2(Mathf.Round(p.x), Mathf.Round(p.y + 40f + 30f * CvEo(Gb / 1.8f)));
            }
        }

        /// <summary>「効いている効果」の欄の中心 (層の座標)。</summary>
        private Vector2 ConvoyFxBox()
        {
            if (_fxBox != null && TileRect(_fxBox, out var c, out var size) && size.x > 1f) return new Vector2(c.x, c.y + Mathf.Min(0f, size.y * 0.25f));
            return new Vector2(CvRx(ConvoyFxDefs.FxBoxX), CvTy(ConvoyFxDefs.FxBoxY));
        }

        // ================= 品物が効いている間 =================

        /// <summary>品物 (Boosts の cv_*) が残っている間 (ティール)。効く列に角ブラケットと、品物ごとの筋・粒。買った瞬間は外から寄ってくる。</summary>
        private void CvItems(List<string> items, float now)
        {
            var live = new HashSet<string>(items);
            var stale = new List<string>();
            foreach (var kv in _cvItemT0) if (!live.Contains(kv.Key)) stale.Add(kv.Key);
            foreach (var k in stale) _cvItemT0.Remove(k);
            if (items.Count == 0) return;
            var stages = _s.Layout.Stages;
            int n = stages.Count;
            foreach (var id in items)
            {
                if (!_cvItemT0.ContainsKey(id))
                    _cvItemT0[id] = _cvBought ? Mathf.Max(now, _cvDealT0 + 0.9f) : now; // 取引成立の文字のあとから (モックは 0.9 秒後)
                float t = now - _cvItemT0[id];
                if (t < 0f) continue;
                double left = _s.Boosts[id];
                float fade = CvCl((float)left / 0.6f);
                float pop = 1 - CvEase(t / 0.5f);
                float ba = (_cvReduced ? 0.35f : ConvoyFxDefs.ItemBracketAlpha + 0.10f * Mathf.Sin(t * 6.283f / ConvoyFxDefs.ItemPulseSeconds) * _cvFlash) * fade + 0.6f * pop;
                float arm = ConvoyFxDefs.ItemBracketArm + ConvoyFxDefs.ItemBracketPop * pop;
                var fx = ConvoyShow.ItemFxOf(id);
                bool haveCol = false;
                Vector2 unionMin = new Vector2(1e9f, 1e9f), unionMax = new Vector2(-1e9f, -1e9f);
                for (int si = 0; si < n; si++)
                {
                    string sid = stages[si].Id;
                    if (!_blocks.TryGetValue(sid, out var blk) || blk.Root == null || !TileRect(blk.Root, out var c, out var size)) continue;
                    unionMin = Vector2.Min(unionMin, c - size * 0.5f);
                    unionMax = Vector2.Max(unionMax, c + size * 0.5f);
                    haveCol = true;
                    if (!ConvoyShow.AffectsStage(id, si, n)) continue;
                    CvBracket(_cvFront, c, size + new Vector2(8, 8), arm, 3f, Alpha(S.Teal, ba));
                    if (_cvReduced) continue;
                    CvItemParticles(fx, c, size, t, fade, si);
                }
                if (fx == ConvoyShow.ItemFx.Shield && haveCol)
                {
                    // 工程の枠ぜんたいを囲む角ブラケットと、3 秒ごとに下りる見回りの走査線
                    var cmin = unionMin + new Vector2(-4, -96f);
                    var cmax = unionMax + new Vector2(4, 12f);
                    CvBracket(_cvFront, (cmin + cmax) * 0.5f, cmax - cmin, 40f + 50f * pop, 4f, Alpha(S.Teal, ba));
                    if (!_cvReduced)
                    {
                        float su = (t % 3f) / 3f;
                        CvRect(_cvFront, cmin.x + 4f, Mathf.Lerp(cmax.y - 2f, cmin.y + 2f, su), cmax.x - cmin.x - 8f, 2f, Alpha(S.Teal, 0.22f * fade * (1 - su)));
                    }
                }
            }
        }

        /// <summary>品物ごとの筋・粒 (列 c・size の中)。ブースト = 右へ流れる細い筋、高値の契約 = 下から昇る菱形、触媒 = 設備カードの角の十字のきらめき。</summary>
        private void CvItemParticles(ConvoyShow.ItemFx fx, Vector2 c, Vector2 size, float t, float fade, int col)
        {
            float left = c.x - size.x * 0.5f, top = c.y + size.y * 0.5f, bottom = c.y - size.y * 0.5f;
            switch (fx)
            {
                case ConvoyShow.ItemFx.Speed:
                    for (int k = 0; k < 3; k++)
                    {
                        float u = (t + k * 0.33f + col * 0.13f) % 1f;
                        float x = left + 10f + (size.x - 80f) * u, y = top - size.y * (170f + ((k * 211 + col * 97) % 560)) / 836f;
                        CvRect(_cvFront, Mathf.Round(x), Mathf.Round(y), 60f, 2f, Alpha(S.Teal, 0.5f * fade * Mathf.Sin(Mathf.PI * u)));
                    }
                    break;
                case ConvoyShow.ItemFx.Sale:
                    for (int k = 0; k < 6; k++)
                    {
                        if (_cvPartLeft <= 0) break;
                        float u = (t * 0.7f + k / 6f) % 1f;
                        _cvPartLeft--;
                        CvDia(_cvFront, Mathf.Round(left + 30f + ((k * 53) % 180)), Mathf.Round(bottom + 20f + 600f * (size.y / 836f) * u), k % 2 != 0 ? 5f : 7f, Alpha(S.Teal, 0.6f * fade * Mathf.Sin(Mathf.PI * u)));
                    }
                    break;
                case ConvoyShow.ItemFx.Merge:
                {
                    float ph = (t * 1.2f + col * 0.27f) % 1f;
                    int k3 = (int)Mathf.Floor(t * 1.2f + col * 0.27f) % 2;
                    if (_cvPartLeft <= 0) break;
                    _cvPartLeft--;
                    CvGlint(_cvFront, left + (k3 != 0 ? size.x - 12f : 12f), top - 142f - (k3 != 0 ? 172f : 0f), 14f, Alpha(Color.white, 0.7f * fade * Mathf.Sin(Mathf.PI * ph)));
                    break;
                }
            }
        }

        // ================= 揺れ =================

        /// <summary>画面の揺れ (工場の画面だけ。FX の層は動かさない)。振れの時刻と大きさはモックの cvShake と同じ。強さは ConvoyFxDefs.ShakeMax と「画面のゆれ」の設定。</summary>
        private Vector2 ConvoyShake(int mode, float G, float E, float leaveE, float dealGb, float now)
        {
            float scale = MotionPrefs.ShakeScale;
            if (_cvReduced || scale <= 0f) return Vector2.zero;
            float A = 0f;
            if (mode == 1)
            {
                if (G > ConvoyFxDefs.RumbleFrom) A += ConvoyFxDefs.RumbleAmp * Mathf.Pow((G - ConvoyFxDefs.RumbleFrom) / ConvoyFxDefs.RumbleRamp, 2); // 低いうなり
                for (int h = 0; h < ConvoyShow.OmenHornTimes.Length; h++)
                    A += CvShk(G, (float)ConvoyShow.OmenHornTimes[h], ConvoyFxDefs.HornShakeOmenBase + ConvoyFxDefs.HornShakeOmenPer * (float)ConvoyShow.OmenHornPower[h], ConvoyFxDefs.HornShakeSeconds);
            }
            if (mode == 2 || mode == 3)
            {
                for (int h = 0; h < ConvoyShow.ArriveHorns.Length; h++)
                    A += CvShk(E, (float)ConvoyShow.ArriveHorns[h], ConvoyFxDefs.ArriveShake[h], ConvoyFxDefs.ArriveShakeSeconds);
                if (E >= ConvoyShow.Intro && E < leaveE)
                {
                    float bp = (float)((E - ConvoyShow.Intro) % ConvoyShow.Beat);
                    A += ConvoyFxDefs.BeatPulse * Mathf.Pow(1 - CvCl(bp / ConvoyFxDefs.BeatPulseSeconds), 2); // キックで脈打つ
                    if ((E - ConvoyShow.Intro) % ConvoyShow.Bar < ConvoyShow.Beat) A += ConvoyFxDefs.BarPulse * Mathf.Pow(1 - CvCl(bp / ConvoyFxDefs.BarPulseSeconds), 2); // 小節の頭は少し強い
                }
                A += CvShk(E, leaveE, ConvoyFxDefs.DepartShake, ConvoyFxDefs.DepartShakeSeconds);
            }
            if (dealGb >= 0f) A += CvShk(dealGb, 0f, ConvoyFxDefs.DealShake, ConvoyFxDefs.DealShakeSeconds);
            A = Mathf.Min(A, ConvoyFxDefs.ShakeMax) * ConvoyFxDefs.ShakeGain * scale;
            if (A < 0.15f) return Vector2.zero;
            float t = now * 90f;
            return new Vector2(Mathf.Round(A * Mathf.Sin(t)), Mathf.Round(A * 0.7f * Mathf.Sin(t * 1.31f + 1.7f)));
        }

        // ================= 札 (中央の帯) =================

        /// <summary>札は来てから 1.4 秒で 0.35 秒かけて出る (モックの bannerAt)。出る前は隠す。</summary>
        private bool ConvoyBannerReady()
        {
            double e = ConvoyShow.Elapsed(_s);
            return e >= ConvoyShow.BannerAt;
        }

        private void ConvoyBanner(int mode, float E)
        {
            if (_spBanner == null) return;
            var cg = _spBanner.GetComponent<CanvasGroup>();
            bool cv = mode == 2 && _spBannerId == "convoy";
            if (!cv)
            {
                if (cg != null && cg.alpha < 1f) cg.alpha = 1f;
                return;
            }
            if (cg == null) cg = _spBanner.gameObject.AddComponent<CanvasGroup>();
            float ba = CvEase((E - (float)ConvoyShow.BannerAt) / (float)ConvoyShow.BannerFade);
            cg.alpha = _cvReduced ? 1f : ba;
            _spBanner.anchoredPosition = new Vector2(0, -(ColumnTop + 24) - (_cvReduced ? 0f : Mathf.Round(16f * (1 - ba))));
        }

        // ================= ヒントバーの文 =================

        private int ConvoyHintKey(int mode, float G, float E, float now)
        {
            if (mode == 1) return G < 3f ? 1 : 2;
            if (mode == 2)
            {
                if (E < ConvoyShow.BannerAt) return 3;
                return E >= ConvoyShow.DepartAt ? 5 : 4;
            }
            if (mode == 3)
            {
                if (_cvBought && now - _cvDealT0 < 2.2f) return 6;
                return E >= _cvLeaveE + 3.2f ? 7 : 5;
            }
            // 去ったあと、少しのあいだ (品物が効いていれば、その名前も)
            return now < _cvEndHintUntil ? 8 : 0;
        }

        private float _cvEndHintUntil;

        /// <summary>ヒントバーに出す商船団の文 (無ければ null)。</summary>
        private string ConvoyHintText()
        {
            switch (_cvHintKey)
            {
                case 1: return "遠くで汽笛が鳴った……";
                case 2: return "航路に灯がともる。まもなく商船団が通りかかる";
                case 3: return "商船団が来た！";
                case 4: return "商船団が通りかかっている。効果アイテム（すぐ効く・時間つき）を売っている";
                case 5: return "商船団が出発する";
                case 6: return (_cvLastBoughtName ?? "品物") + "を買った。商船団が出発する";
                case 7: return "商船団は去っていった" + (_s != null && ConvoyShow.ActiveItems(_s).Count > 0 ? "。買った品が効いている" : "");
                case 8: return "商船団は去っていった";
                default: return null;
            }
        }
    }
}

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Bgm;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 古代の信号塔の専用演出の数値 (Issue #267。モック Tools/design-mock-event-fx の <c>TW</c> と tower の定数を写した)。
    /// 秒は場面の始まりから。px は 1920×1080 の基準 (塔の高さ・幅は根元からの上向きの長さ)。
    /// 「(モックの仮の値)」と書いたものはモックでも仮。決めるのはマックス (spec.md の「決めてほしいこと」)。
    /// </summary>
    internal static class TowerFxDefs
    {
        // ---- 塔の形 ----
        public const int SegCount = 10;
        public const float SegH = 52f, SegGap = 6f, W0 = 96f, W1 = 46f;         // 下の段の幅 → 上の段の幅
        public const float BeaconAbove = 40f;                                   // てっぺんから灯台の中心まで
        public const float BaseFromBottom = 180f;                               // 根元は画面の下から (モックは y900 = 1080 − 180)
        public const float LeftOfBoard = 86f;                                   // 塔の中心は盤の左端からこれだけ左
        public const float NarrowGap = 120f, NarrowScale = 0.7f;                // 左の空きがこれより狭いと塔を細くする
        public const float PedestalReach = 44f;                                 // 台座のいちばん外 (塔の幅の半分に足す)
        public static float SegBottom(int k) => k * (SegH + SegGap);
        public static float SegWidth(int k) => Mathf.Round(W0 + (W1 - W0) * k / (SegCount - 1));
        public static float TopOfStones => SegCount * (SegH + SegGap) - SegGap;             // 574
        public static float BeaconY => TopOfStones + BeaconAbove;                           // 614

        // ---- 前兆 (6 秒。Core の Notice と同じ) ----
        public const float OmenSeconds = 6f;
        public static float OmenSegAt(int k) => 0.7f + 0.5f * k;               // 段の影が浮かぶ時刻 (リラの音と同じ)
        public static readonly float[] OmenStrikeAt = { 0.7f, 2.2f, 3.6f, 4.8f, 5.6f };   // 灯台の光 (ボウルの音と同じ)
        public const float OmenStrikeLen = 0.5f;
        public static readonly float[] OmenThudAt = { 1.5f, 3.4f, 4.9f };    // 地の底の一打

        // ---- ① 来たとき ----
        public const float ArriveSeconds = 3.4f, SegStagger = 0.08f, FireAt = 0.9f;
        public const float ConduitFrom = 1.2f, ConduitSeconds = 0.6f;
        public const float ArriveShake = 11f, ArriveShakeSeconds = 0.7f;

        // ---- ② 効いている間 ----
        public const float BarSeconds = 4f, IntroSeconds = 4f, LoopSeconds = 16f;        // BGM: 入場 1 小節 + ループ 4 小節 (テンポ 60)
        public static readonly float[] LoopStrikeAt = { 0f, 4f, 6f, 8f, 12f, 14f };      // ループの頭から。灯台の光 (銅鑼・ボウルの音と同じ)
        public static readonly float[] LoopStrikeLen = { 0.5f, 0.5f, 0.35f, 0.5f, 0.5f, 0.35f };
        public const float ShipTravel = 1.3f, ShipMinGap = 0.5f;                         // 出荷の粒が溝を走る秒・出る間隔 (1 秒に 2 個まで)
        public const float ClimbSeconds = 1.6f;

        // ---- 信号を送る (33・66・100%) ----
        public const float SendSeconds = 2.6f, SendPulseSeconds = 0.5f;
        public static float SendShake(int tier) => tier == 3 ? 15f : tier * 4f;           // 4 / 8 / 15 px
        public const float SendShakeSeconds = 0.6f, ShakeMax = 15f;                       // ゆれは重なっても 15px まで
        public const float FrontierDelay = 0.95f, RewardSeconds = 1.4f;                   // 菱形が開拓データのボタンへ届く秒・金ブラケット

        // ---- ③ 終わり ----
        public const float EndSeconds = 1.4f, ShatterSeconds = 1.0f;

        // ---- 暗い覆い (黒の濃さ) ----
        public const float ToneOmen = 0.06f, ToneActive = 0.20f, ToneReducedOmen = 0.04f, ToneReducedActive = 0.05f;

        // ---- 数の上限 ----
        public const int ParticleMax = 60;        // 同時に出す粒 (#194 の決まり)
        public const int PoolMax = 360;           // 動く絵の部品の数
    }

    public sealed partial class LineGame
    {
        private enum TwScene { None, Omen, Active, End }

        private TwScene _twScene;
        private RectTransform _twRoot, _twDyn, _twTower;
        private Image _twTone;
        private readonly List<Image> _twPool = new List<Image>();
        private int _twUsed, _twPrevUsed, _twBits;
        private float _twPrevLeft = -1f, _twLastTickAt;
        private float _twActiveAt = -999f, _twEndAt = -999f, _twEndEnergy;
        private bool _twBgmOn;
        private int _twSeenTier = -1;
        private readonly float[] _twTierAt = { -999f, -999f, -999f, -999f };
        private bool _twPendingShown;
        private double _twShipSeen = -1;
        private readonly List<float> _twDots = new List<float>();
        private float _twLastDotAt = -999f;
        private Vector2 _twChainOffset;
        private string _twHintKey;
        private float _twLastEnergy;

        // 塔の置き場所 (毎フレーム決める。演出の層の中心が原点・y は上向き)
        private float _twX, _twBaseY, _twScale = 1f;
        private bool _twHasTower;
        private Vector2 _twBeacon, _twFrontier, _twFrontierSize;
        private Vector2[] _twPath = new Vector2[3];
        private float _twPathLen;

        // 塔の石・刻み・台座 (動かない絵。実行時に 1 回だけ作って使い回す)
        private sealed class TwSeg
        {
            public Image Stone, Tint, Gold, Glow, Edge, Pulse, Top;
            public readonly List<Image> Rune = new List<Image>();
            public readonly List<float> RuneAlpha = new List<float>();
        }

        private readonly TwSeg[] _twSegs = new TwSeg[TowerFxDefs.SegCount];
        private readonly List<Image> _twBase = new List<Image>();       // 台座 3 段・控え・灯台の柱
        private readonly List<float> _twBaseAlpha = new List<float>();
        private Image _twPole;
        private readonly Image[] _twMarkLine = new Image[3], _twMarkDia = new Image[3];
        private readonly Image[][] _twMarkRing = new Image[3][];
        private readonly TextMeshProUGUI[] _twPlus = new TextMeshProUGUI[3];
        private bool _twBuilt;

        private static readonly Dictionary<string, Sprite> TwSprites = new Dictionary<string, Sprite>();

        // 古代の石の色 (モックの CELLC・TEALF。UiSkin の Cell・TealFill と同じ値)
        private static Color TwWhite => S.Text;

        // ================= 部品の絵 (実行時に作る) =================

        private static Sprite TwMake(string key, int w, int h, System.Func<int, int, Color32> px, Vector4 border)
        {
            if (TwSprites.TryGetValue(key, out var s) && s != null) return s;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var buf = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) buf[y * w + x] = px(x, y);
            tex.SetPixels32(buf);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
            TwSprites[key] = s;
            return s;
        }

        /// <summary>石の 1 段 (面取りした四角・かげ・面取りの明暗・内側のグラデーション)。9 分割なので段の幅に合わせて伸びる。</summary>
        private static Sprite TwStoneSprite() => TwMake("tw-stone", 64, 64, (x, y) =>
        {
            int yTop = 63 - y;
            if (x + yTop < 8 || (63 - x) + y < 8) return new Color32(0, 0, 0, 0); // 角を斜めに落とす (上の左と下の右)
            float fx = (x + 0.5f) / 64f, v = (yTop + 0.5f) / 64f;
            var c = new Color(11 / 255f, 31 / 255f, 39 / 255f);
            c = Color.Lerp(c, new Color(17 / 255f, 96 / 255f, 93 / 255f), 0.7f * (1 - v));   // 上が少し明るいティールの面
            if (fx < 0.35f) c = Color.Lerp(c, Color.white, 0.10f * (1 - fx / 0.35f));          // 左の面取りの明るさ
            else c = Color.Lerp(c, Color.black, 0.38f * (fx - 0.35f) / 0.65f);                  // 右のかげ
            if (yTop == 1 && x >= 8) c = Color.Lerp(c, Color.white, 0.28f);                       // 上の縁のハイライト
            if (x == 1 && yTop >= 9) c = Color.Lerp(c, Color.white, 0.18f);
            if (yTop >= 61) c = Color.Lerp(c, Color.black, 0.55f);                               // 下の影
            return (Color32)c;
        }, new Vector4(12, 12, 12, 12));

        /// <summary>横になめらかに消える帯 (光の柱・地面の光・金のにじみ)。白の芯が中央で、両端が 0。</summary>
        private static Sprite TwHGrad() => TwMake("tw-hgrad", 64, 4, (x, y) =>
        {
            float fx = (x + 0.5f) / 64f;
            float a = fx < 0.5f ? fx * 2f : (1 - fx) * 2f;
            return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
        }, Vector4.zero);

        /// <summary>灯台から伸びる光の扇 (細い三角)。頂点が上の中央で、下へ広がりながら消える。</summary>
        private static Sprite TwFanSprite() => TwMake("tw-fan", 32, 128, (x, y) =>
        {
            float v = 1f - (y + 0.5f) / 128f;       // 0 = 頂点 → 1 = 先
            float d = Mathf.Abs((x + 0.5f) / 32f - 0.5f) * 2f;
            float soft = Mathf.Clamp01((v - d) * 6f);
            return new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * (1 - v) * soft));
        }, Vector4.zero);

        private static Sprite TwFadeDown() => S.VerticalGradient(Color.white, new Color(1, 1, 1, 0));   // 上が濃く下へ消える
        private static Sprite TwFadeUp() => S.VerticalGradient(new Color(1, 1, 1, 0), Color.white);      // 上が消えて下が濃い

        // ================= 動く絵の部品 (使い回し) =================

        private static float Cl01(float v) => Mathf.Clamp01(v);
        private static float Sq(float v) => v * v;

        private Image TwNext()
        {
            if (_twUsed >= TowerFxDefs.PoolMax) return null;
            Image img;
            if (_twUsed < _twPool.Count) img = _twPool[_twUsed];
            else
            {
                img = S.Image(_twDyn, "P", null, Color.white, false);
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                _twPool.Add(img);
            }
            _twUsed++;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            return img;
        }

        /// <summary>四角 (中心 cx, cy・幅 w・高さ h・回転 rot 度)。sprite を渡すと帯などに使える。pivot は既定で中心。</summary>
        private void TwBox(float cx, float cy, float w, float h, Color c, float rot = 0f, Sprite sprite = null, float pivotY = 0.5f)
        {
            if (c.a <= 0.004f || w <= 0f || h <= 0f) return;
            var img = TwNext();
            if (img == null) return;
            img.sprite = sprite;
            img.color = c;
            var rt = img.rectTransform;
            rt.pivot = new Vector2(0.5f, pivotY);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.localRotation = rot == 0f ? Quaternion.identity : Quaternion.Euler(0, 0, rot);
        }

        /// <summary>2 点を結ぶ太さ th の筋。</summary>
        private void TwBar(Vector2 a, Vector2 b, float th, Color c)
        {
            var d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            TwBox((a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, len + th * 0.5f, th, c, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        /// <summary>粒 (四角か菱形)。同時に 60 個まで。出せなかったら false。</summary>
        private bool TwBit(float cx, float cy, float size, Color c, bool diamond)
        {
            if (_twBits >= TowerFxDefs.ParticleMax || c.a <= 0.004f) return false;
            _twBits++;
            if (diamond) TwBox(cx, cy, size * 1.4142f, size * 1.4142f, c, 45f);
            else TwBox(cx, cy, size, size, c);
            return true;
        }

        private void TwDia(float cx, float cy, float s, Color c) => TwBox(cx, cy, s * 1.4142f, s * 1.4142f, c, 45f);

        /// <summary>菱形の輪 (丸でなく、4 本の斜めの筋)。</summary>
        private void TwDiaRing(float cx, float cy, float r, float th, Color c)
        {
            if (c.a <= 0.004f || r <= 0f) return;
            var top = new Vector2(cx, cy + r); var right = new Vector2(cx + r, cy);
            var bottom = new Vector2(cx, cy - r); var left = new Vector2(cx - r, cy);
            TwBar(top, right, th, c); TwBar(right, bottom, th, c); TwBar(bottom, left, th, c); TwBar(left, top, th, c);
        }

        /// <summary>放射線 n 本 (r0 から r1 まで)。</summary>
        private void TwRays(Vector2 o, int n, float r0, float r1, float th, Color c, float rot)
        {
            if (c.a <= 0.004f || r1 <= r0) return;
            for (int i = 0; i < n; i++)
            {
                float an = i / (float)n * Mathf.PI * 2f + rot;
                var d = new Vector2(Mathf.Cos(an), Mathf.Sin(an));
                TwBar(o + d * r0, o + d * r1, th, c);
            }
        }

        private void TwGlint(float cx, float cy, float s, Color c)
        {
            TwBox(cx, cy, 2f, s * 2f, c);
            TwBox(cx, cy, s * 2f, 2f, c);
        }

        /// <summary>L 字の角ブラケット。dx・dy は腕の向き (+1 = 右・上)。</summary>
        private void TwCorner(float x, float y, float dx, float dy, float arm, float th, Color c)
        {
            if (c.a <= 0.004f) return;
            TwBox(x + dx * arm * 0.5f, y - dy * th * 0.5f, arm, th, c);        // 横の腕 (角から dx 向き)
            TwBox(x + dx * th * 0.5f, y + dy * arm * 0.5f, th, arm, c);        // 縦の腕 (角から dy 向き)
        }

        /// <summary>画面の四隅の角ブラケット (内側に inset)。</summary>
        private void TwFrame(float inset, float arm, float th, Color c)
        {
            if (c.a <= 0.004f) return;
            var h = FxHalf;
            TwCorner(-h.x + inset, h.y - inset, 1, -1, arm, th, c);
            TwCorner(h.x - inset, h.y - inset, -1, -1, arm, th, c);
            TwCorner(-h.x + inset, -h.y + inset, 1, 1, arm, th, c);
            TwCorner(h.x - inset, -h.y + inset, -1, 1, arm, th, c);
        }

        /// <summary>光の柱 (灯台から空へ)。帯＋白い芯＋昇る走査線と四角の粒。</summary>
        private void TwPillar(float clock, float a, float halfW, Color col, bool reduced)
        {
            if (a <= 0.004f) return;
            float bottom = _twBeacon.y + 18f, top = FxHalf.y;
            float h = top - bottom;
            if (h <= 4f) return;
            float cx = _twBeacon.x, mid = (top + bottom) * 0.5f;
            TwBox(cx, mid, halfW * 2f, h, Alpha(col, a), 0f, TwHGrad());
            TwBox(cx, mid, 4f, h, Alpha(TwWhite, Mathf.Min(1f, a * 1.2f)));
            if (reduced) return;
            float run = (clock * 140f) % 30f;
            for (float y = bottom + run; y < top; y += 30f)
                TwBox(cx, y, halfW * 1.5f, 2f, Alpha(col, a * 0.9f * Mathf.Min(1f, (top - y) / Mathf.Max(1f, h) + 0.2f)));
            for (int i = 0; i < 10; i++)
            {
                float yy = bottom + (clock * 190f + i * 83f) % h;
                float xx = cx + ((i * 53 % 100) / 100f * 2f - 1f) * halfW * 0.8f;
                TwBit(xx, yy, i % 3 != 0 ? 4f : 6f, Alpha(i % 2 == 1 ? S.Gold : TwWhite, a * 0.9f), false);
            }
        }

        /// <summary>灯台から斜めに伸びる光の扇 (細い三角 7 本。ゆっくり揺れる)。</summary>
        private void TwGodRays(float clock, float a, Color col)
        {
            if (a <= 0.004f) return;
            const int n = 7;
            const float L = 1500f;
            for (int i = 0; i < n; i++)
            {
                float an = -Mathf.PI * 0.5f + (i - (n - 1) / 2f) * 0.30f + Mathf.Sin(clock * 0.5f + i * 1.7f) * 0.05f;   // 画面の上が -90°
                float w = 0.028f + 0.012f * Mathf.Sin(clock * 0.9f + i);
                float theta = -an;                                    // 画面は y が上向きなので反転
                TwBox(_twBeacon.x, _twBeacon.y, 2f * L * Mathf.Tan(w), L, Alpha(col, a * (0.9f - (i % 3) * 0.2f)), theta * Mathf.Rad2Deg + 90f, TwFanSprite(), 1f);
            }
        }

        /// <summary>地面の光の帯 (根元の台座の下。横長の四角)。</summary>
        private void TwFloorGlow(float a, Color col)
        {
            if (a <= 0.004f) return;
            TwBox(_twX, _twBaseY - 13f, 840f, 10f, Alpha(col, a), 0f, TwHGrad());
            TwBox(_twX, _twBaseY - 20f, 520f, 4f, Alpha(col, a), 0f, TwHGrad());
        }

        /// <summary>
        /// 灯台 (てっぺんの菱形の冠)。lit 0〜1。blink は銅鑼・ボウルの音と同じ時刻の光。回る小さな菱形 4 つ。
        /// 光の点滅 (flash) は白い光にかける。
        /// </summary>
        private void TwBeacon(float lit, float blink, Color col, float clock, bool reduced, float flash)
        {
            float x = _twBeacon.x, y = _twBeacon.y;
            TwDiaRing(x, y, 22f, 2f, Alpha(S.Teal, 0.3f + 0.5f * lit));
            TwDiaRing(x, y, 14f, 2f, Alpha(col, 0.4f + 0.5f * lit));
            TwDia(x, y, 9f, Alpha(col, 0.3f + 0.65f * lit));
            if (lit > 0.5f && !reduced)
                for (int i = 0; i < 4; i++)
                {
                    float an = clock * 1.1f + i * 1.5708f;
                    TwDia(x + Mathf.Cos(an) * 34f, y + Mathf.Sin(an) * 34f, 4f, Alpha(col, 0.7f * lit));
                }
            if (blink > 0.01f)
            {
                TwDia(x, y, 10f + 8f * blink, Alpha(TwWhite, 0.85f * blink * flash));
                TwGlint(x, y, 22f + 16f * blink, Alpha(TwWhite, 0.6f * blink * flash));
                TwDiaRing(x, y, 22f + 50f * (1f - blink), 2f, Alpha(col, 0.5f * blink));
            }
        }

        private static float TwBlinkAt(float[] at, float[] len, float t, float loop = 0f)
        {
            float b = 0f;
            for (int i = 0; i < at.Length; i++)
            {
                float a = t - at[i];
                if (a >= 0 && a < len[i] + 0.25f) b = Mathf.Max(b, a < len[i] ? 1f : 1f - (a - len[i]) / 0.25f);
            }
            return b;
        }

        private static readonly float[] OmenStrikeLens = { 0.5f, 0.5f, 0.5f, 0.5f, 0.5f };

        /// <summary>灯台の光 (ループ中)。銅鑼・ボウルの音と同じ時刻。音の位置 (入場 4 秒のあとループ 16 秒) と同じ数え方。</summary>
        private static float TwLoopBlink(float e)
        {
            if (e < TowerFxDefs.IntroSeconds) return 0f;
            float lt = (e - TowerFxDefs.IntroSeconds) % TowerFxDefs.LoopSeconds;
            return Mathf.Max(TwBlinkAt(TowerFxDefs.LoopStrikeAt, TowerFxDefs.LoopStrikeLen, lt),
                TwBlinkAt(TowerFxDefs.LoopStrikeAt, TowerFxDefs.LoopStrikeLen, lt + TowerFxDefs.LoopSeconds));
        }

        // ================= 塔の置き場所 =================

        /// <summary>塔の置き場所・灯台・開拓データのボタン・溝の通り道を、今の盤の位置から決める。</summary>
        private void TwLayout()
        {
            var half = FxHalf;
            _twBaseY = -half.y + TowerFxDefs.BaseFromBottom;
            _twScale = 1f;
            float gridLeft = -half.x + 190f, gridBottom = _twBaseY + 55f, gridTop = half.y - 100f;
            Vector2 c, size;
            float cell = 102f;
            if (TileRect(_grid, out c, out size) && size.x > 8f)
            {
                gridLeft = c.x - size.x * 0.5f;
                gridBottom = c.y - size.y * 0.5f;
                gridTop = c.y + size.y * 0.5f;
                if (_cell > 0f) cell = _cell;
            }
            float gap = gridLeft + half.x;
            if (gap < TowerFxDefs.NarrowGap) _twScale = TowerFxDefs.NarrowScale;
            _twX = gridLeft - TowerFxDefs.LeftOfBoard * _twScale;
            float reach = (TowerFxDefs.W0 * 0.5f + TowerFxDefs.PedestalReach) * _twScale;
            _twHasTower = _twX - reach >= -half.x + 2f;      // 入らなければ塔は描かず、灯台だけ盤の左上の外に出す
            if (_twHasTower) _twBeacon = new Vector2(_twX, _twBaseY + TowerFxDefs.BeaconY * _twScale);
            else _twBeacon = new Vector2(Mathf.Max(-half.x + 56f, gridLeft - 34f), Mathf.Min(half.y - 60f, gridTop - 20f));

            if (_frButton != null && TileRect((RectTransform)_frButton.transform, out c, out size)) { _twFrontier = c; _twFrontierSize = size; }
            else { _twFrontier = new Vector2(half.x - 270f, half.y - 42f); _twFrontierSize = new Vector2(234f, 52f); }

            // 溝: 組立の設備のいちばん下の列 → 盤の下 → 塔の根元 (モックの TPATH)
            float colX = gridLeft + 4.5f * cell;
            if (_s != null && _s.Board != null)
            {
                int bestY = -1, bestX = 4;
                foreach (var p in _s.Board.Pieces)
                {
                    if (p.Equipment.Kind != LineKind.Assemble) continue;
                    foreach (var pc in p.Cells())
                        if (pc.Y > bestY || (pc.Y == bestY && pc.X > bestX)) { bestY = pc.Y; bestX = pc.X; }
                }
                colX = gridLeft + (bestX + 0.5f) * cell;
            }
            float laneY = _twBaseY - 14f;
            float endX = _twHasTower ? _twX + (TowerFxDefs.W0 * 0.5f + 4f) * _twScale : _twBeacon.x;
            _twPath[0] = new Vector2(colX, Mathf.Max(gridBottom, laneY + 1f));
            _twPath[1] = new Vector2(colX, laneY);
            _twPath[2] = new Vector2(endX, laneY);
            _twPathLen = Mathf.Abs(_twPath[1].y - _twPath[0].y) + Mathf.Abs(_twPath[2].x - _twPath[1].x);
        }

        private Vector2 TwPathAt(float d)
        {
            float l0 = Mathf.Abs(_twPath[1].y - _twPath[0].y);
            if (d <= l0) return Vector2.Lerp(_twPath[0], _twPath[1], l0 > 0f ? d / l0 : 1f);
            float l1 = Mathf.Abs(_twPath[2].x - _twPath[1].x);
            return Vector2.Lerp(_twPath[1], _twPath[2], l1 > 0f ? Mathf.Clamp01((d - l0) / l1) : 1f);
        }

        // ================= 動かない絵 (塔の石・刻み・台座) =================

        private Image TwStatic(Transform parent, string name, Sprite sprite, Color color, bool sliced)
        {
            var img = S.Image(parent, name, sprite, color, sliced);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            return img;
        }

        private static void TwPlace(Image img, float cx, float cy, float w, float h, float rot = 0f)
        {
            var rt = img.rectTransform;
            rt.anchoredPosition = new Vector2(cx, cy);
            rt.sizeDelta = new Vector2(w, h);
            rt.localRotation = rot == 0f ? Quaternion.identity : Quaternion.Euler(0, 0, rot);
        }

        private void TwStaticBar(Transform parent, List<Image> list, Vector2 a, Vector2 b, float th, float factor = 1f, List<float> factors = null)
        {
            var img = TwStatic(parent, "B", null, Color.clear, false);
            var d = b - a;
            TwPlace(img, (a.x + b.x) * 0.5f, (a.y + b.y) * 0.5f, d.magnitude + th * 0.5f, th, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
            list.Add(img);
            if (factors != null) factors.Add(factor);
        }

        private void TwBuildRune(TwSeg sg, Transform parent, int k, float s, float cy)
        {
            var list = sg.Rune;
            var f = sg.RuneAlpha;
            void Bar(Vector2 a, Vector2 b, float th, float fa = 1f) => TwStaticBar(parent, list, a, b, th, fa, f);
            void Box(float x, float y, float w, float h, float fa = 1f)
            {
                var img = TwStatic(parent, "R", null, Color.clear, false);
                TwPlace(img, x, y, w, h);
                list.Add(img); f.Add(fa);
            }
            void Dia(float x, float y, float r)
            {
                var img = TwStatic(parent, "R", null, Color.clear, false);
                TwPlace(img, x, y, r * 1.4142f, r * 1.4142f, 45f);
                list.Add(img); f.Add(1f);
            }
            switch (k % 4)
            {
                case 0:   // 縦の柱・上に菱形・下に横の筋
                    Box(0, cy, 2, 28 * s); Dia(0, cy + 14 * s, 5 * s); Box(0, cy - 8 * s - 1, 20 * s, 2);
                    break;
                case 1:   // 山形 2 つ
                    foreach (float o in new[] { -8f, 4f })
                    {
                        Bar(new Vector2(-14 * s, cy - o * s), new Vector2(0, cy - (o + 10) * s), 2);
                        Bar(new Vector2(0, cy - (o + 10) * s), new Vector2(14 * s, cy - o * s), 2);
                    }
                    break;
                case 2:   // 菱形の輪と中心の点
                {
                    float r = 13 * s;
                    Bar(new Vector2(0, cy + r), new Vector2(r, cy), 2); Bar(new Vector2(r, cy), new Vector2(0, cy - r), 2);
                    Bar(new Vector2(0, cy - r), new Vector2(-r, cy), 2); Bar(new Vector2(-r, cy), new Vector2(0, cy + r), 2);
                    Dia(0, cy, 3.5f * s);
                    break;
                }
                default:  // 横の筋・中心の菱形・短い縦の筋 2 本
                    Box(-14 * s, cy, 12 * s, 2); Dia(0, cy, 5 * s); Box(14 * s, cy, 12 * s, 2);
                    Box(0, cy + 10 * s, 2, 8 * s, 0.7f); Box(0, cy - 10 * s, 2, 8 * s, 0.7f);
                    break;
            }
        }

        /// <summary>塔の石・刻み 4 種・台座・目印を作る (1 回だけ)。座標は根元の中心が原点・y は上向き (塔の拡大は _twTower の scale)。</summary>
        private void TwBuildTower()
        {
            _twTower = S.Rect(_twRoot, "Tower");
            _twTower.anchorMin = _twTower.anchorMax = _twTower.pivot = new Vector2(0.5f, 0.5f);
            _twTower.sizeDelta = Vector2.zero;
            _twTower.SetSiblingIndex(1);   // 覆いの上・動く絵の下
            var t = _twTower;
            // 台座 (三段) と斜めの控え・灯台の柱
            float w0 = TowerFxDefs.W0;
            void Stroke(float cx, float cy, float w, float h, float fa)
            {
                void Edge(float x, float y, float ww, float hh)
                {
                    var img = TwStatic(t, "Base", null, Color.clear, false);
                    TwPlace(img, x, y, ww, hh);
                    _twBase.Add(img); _twBaseAlpha.Add(fa);
                }
                Edge(cx, cy + h * 0.5f - 1f, w, 2f); Edge(cx, cy - h * 0.5f + 1f, w, 2f);
                Edge(cx - w * 0.5f + 1f, cy, 2f, h - 4f); Edge(cx + w * 0.5f - 1f, cy, 2f, h - 4f);
            }
            Stroke(0, -8f, w0 + 20f, 8f, 0.9f);
            Stroke(0, -18f, w0 + 52f, 8f, 0.6f);
            Stroke(0, -28f, w0 + 88f, 8f, 0.35f);
            TwStaticBar(t, _twBase, new Vector2(-w0 * 0.5f - 10f, -4f), new Vector2(-w0 * 0.5f + 4f, 96f), 2f, 0.5f, _twBaseAlpha);
            TwStaticBar(t, _twBase, new Vector2(w0 * 0.5f + 10f, -4f), new Vector2(w0 * 0.5f - 4f, 96f), 2f, 0.5f, _twBaseAlpha);
            _twPole = TwStatic(t, "Pole", null, Color.clear, false);
            float poleBottom = TowerFxDefs.TopOfStones, poleTop = TowerFxDefs.BeaconY - 16f;
            TwPlace(_twPole, 0, (poleBottom + poleTop) * 0.5f, 2f, poleTop - poleBottom);

            for (int k = 0; k < TowerFxDefs.SegCount; k++)
            {
                var sg = new TwSeg();
                float w = TowerFxDefs.SegWidth(k), h = TowerFxDefs.SegH, cy = TowerFxDefs.SegBottom(k) + h * 0.5f;
                sg.Stone = TwStatic(t, "Stone", TwStoneSprite(), Color.clear, true);
                TwPlace(sg.Stone, 0, cy, w, h);
                sg.Tint = TwStatic(t, "Tint", S.Cut(8), Color.clear, true);
                TwPlace(sg.Tint, 0, cy, w, h);
                sg.Gold = TwStatic(t, "Gold", TwFadeUp(), Color.clear, false);   // 下ほど濃い金 (モックの下 0.62 → 上 0.30)
                sg.Glow = TwStatic(t, "Glow", S.Glow(), Color.clear, true);      // 満ちた段の縁の発光 (加算の代わりの重ね塗り)
                TwPlace(sg.Glow, 0, cy, w + 28f, h + 28f);
                sg.Edge = TwStatic(t, "Edge", S.CutRing(8, 2), Color.clear, true);
                TwPlace(sg.Edge, 0, cy, w - 2f, h - 2f);
                sg.Top = TwStatic(t, "Top", null, Color.clear, false);
                TwPlace(sg.Top, 0, cy + h * 0.5f - 5f, w - 20f, 2f);
                TwBuildRune(sg, t, k, w / 96f, cy - 2f);
                sg.Pulse = TwStatic(t, "Pulse", S.CutRing(8, 3), Color.clear, true);
                TwPlace(sg.Pulse, 0, cy, w - 2f, h - 2f);
                _twSegs[k] = sg;
            }
            // 33・66・100% の目印 (塔の右の小さな菱形と短い筋)
            for (int i = 0; i < 3; i++)
            {
                float y = TowerFxDefs.TopOfStones * (i + 1) / 3f, x = w0 * 0.5f + 22f;
                _twMarkLine[i] = TwStatic(t, "MarkLine", null, Color.clear, false);
                TwPlace(_twMarkLine[i], w0 * 0.5f - 4f + 9f, y, 18f, 2f);
                _twMarkDia[i] = TwStatic(t, "MarkDia", null, Color.clear, false);
                TwPlace(_twMarkDia[i], x, y, 7f * 1.4142f, 7f * 1.4142f, 45f);
                var ring = new List<Image>();
                var pts = new[] { new Vector2(x, y + 7), new Vector2(x + 7, y), new Vector2(x, y - 7), new Vector2(x - 7, y) };
                for (int j = 0; j < 4; j++) TwStaticBar(t, ring, pts[j], pts[(j + 1) % 4], 1f);
                _twMarkRing[i] = ring.ToArray();
            }
            for (int i = 0; i < _twPlus.Length; i++)
            {
                _twPlus[i] = L(_twRoot, "Plus", "", 24, S.Gold, TextAlignmentOptions.Right);
                _twPlus[i].raycastTarget = false;
                _twPlus[i].rectTransform.sizeDelta = new Vector2(120, 36);
                _twPlus[i].gameObject.SetActive(false);
            }
        }

        private void BuildTowerFx()
        {
            if (_twRoot != null || _spFxRoot == null) return;
            _twRoot = S.Rect(_spFxRoot, "TowerFx");
            S.Stretch(_twRoot);
            _twTone = S.Image(_twRoot, "Tone", null, Color.clear, false);
            S.Stretch(_twTone.rectTransform);
            _twDyn = S.Rect(_twRoot, "Dyn");
            S.Stretch(_twDyn);
            TwBuildTower();
            _twRoot.gameObject.SetActive(false);
            _twBuilt = true;
        }

        // ================= 外から使うもの =================

        /// <summary>開拓データのボタンの数から引く、まだ菱形が届いていない分 (表示だけ遅らせる。Core の値はすぐ増えている)。</summary>
        private double TowerFrontierPending()
        {
            if (MotionPrefs.Reduced || _s == null) return 0;
            double amp = LineSpecial.Amp(_s), sum = 0;
            float now = Time.unscaledTime;
            for (int k = 1; k <= 3; k++)
                if (now - _twTierAt[k] < TowerFxDefs.FrontierDelay) sum += amp;
            return sum;
        }

        // ================= 毎フレーム =================

        private static string TwHint(int step) => step switch
        {
            0 => "空の向こうから、古い声のような音が聞こえる……",
            1 => "古代の塔が目を覚まそうとしている",
            2 => "古代の信号塔が目を覚ました！　出荷するたびに塔にエネルギーがたまる",
            _ => "",
        };

        private void TwSayOnce(string key, string text)
        {
            if (_twHintKey == key) return;
            _twHintKey = key;
            Say(text);
        }

        /// <summary>
        /// 毎フレーム (UpdateSpecial から)。古代の信号塔の前兆・来たとき・効いている間・信号を送る・終わり。
        /// canShow = 画面を開いていない・脱出中でない。絵は「いまの状態と時刻」だけで決まる (前兆は残り秒、効いている間は経過秒とエネルギー、
        /// 来たとき・信号・終わりは起きてからの秒) ので、飛ばしても同じ絵になる。
        /// </summary>
        private void UpdateTowerFx(bool canShow)
        {
            if (_s == null) return;
            if (_twRoot == null) { BuildTowerFx(); if (_twRoot == null) return; }
            float now = Time.unscaledTime;
            bool reduced = MotionPrefs.Reduced;
            float flash = MotionPrefs.FlashScale;
            var def = LineSpecial.Find("tower");
            bool isTower = _s.SpecialId == "tower";
            var phase = isTower ? _s.SpecialPhase : LineSpecialPhase.None;

            // ---- 場面を決める ----
            var want = TwScene.None;
            if (phase == LineSpecialPhase.Notice) want = TwScene.Omen;
            else if (phase == LineSpecialPhase.Active) want = TwScene.Active;
            else if (_twScene == TwScene.Active) { want = TwScene.End; _twEndAt = now; _twEndEnergy = _twLastEnergy; }
            else if (_twScene == TwScene.End && now - _twEndAt < TowerFxDefs.EndSeconds) want = TwScene.End;
            if (want != _twScene)
            {
                if (want == TwScene.Active && _twScene != TwScene.Active)
                {
                    float spent = (float)(LineSpecial.ActiveOf(_s, def) - _s.SpecialLeft);
                    _twActiveAt = spent < 0.5f ? now : -999f;     // 読み直しなどで途中から見たときは、来たときの演出はやり直さない
                    _twSeenTier = -1;
                    _twShipSeen = -1;
                    _twDots.Clear();
                }
                _twScene = want;
                _twHintKey = null;
            }

            // ---- 時間が進んでいるか (ポップアップ・ショップ・脱出で止まっている間は音も止める) ----
            float left = (float)_s.SpecialLeft;
            if (_twPrevLeft < 0f || left < _twPrevLeft - 1e-5f) _twLastTickAt = now;
            _twPrevLeft = isTower ? left : -1f;
            bool advancing = isTower && now - _twLastTickAt < 0.25f;

            // ---- 信号を送った (段が増えたフレーム) ----
            if (_twScene == TwScene.Active)
            {
                int tier = _s.TowerTier;
                if (_twSeenTier < 0) { _twSeenTier = tier; for (int k = 1; k <= tier && k <= 3; k++) _twTierAt[k] = -999f; }
                while (_twSeenTier < tier && _twSeenTier < 3)
                {
                    _twSeenTier++;
                    _twTierAt[_twSeenTier] = now;
                    if (_audio != null) _audio.PlayEventOverlay(BgmCatalog.TowerSend);
                    int amp = LineSpecial.Amp(_s);
                    Say(_twSeenTier < 3
                        ? $"塔が信号を送った！　開拓データ +{amp}（エネルギー {(_twSeenTier == 1 ? 33 : 66)}%）"
                        : $"エネルギー 100%！　信号が宇宙に届いた。開拓データ +{amp}");
                    _twHintKey = "tier" + _twSeenTier;
                    RefreshFrontierButton();
                }
                _twLastEnergy = (float)LineSpecial.TowerEnergy(_s);
            }
            // 開拓データの数は、菱形が届いてから増やす (届く秒が過ぎたら表示を合わせ直す)
            bool pending = TowerFrontierPending() > 0;
            if (pending != _twPendingShown) { _twPendingShown = pending; RefreshFrontierButton(); }

            // ---- BGM (前兆 → 本体。止まっている間は止め、倍速のときは合わせ直さない) ----
            if (_audio != null)
            {
                if (_twScene == TwScene.Omen)
                {
                    _audio.EventBgm(BgmCatalog.TowerOmen, Mathf.Clamp((float)(def.Notice - _s.SpecialLeft), 0f, TowerFxDefs.OmenSeconds), advancing, GameSpeed == 1);
                    _twBgmOn = true;
                }
                else if (_twScene == TwScene.Active)
                {
                    _audio.EventBgm(BgmCatalog.TowerMain, Mathf.Max(0f, (float)(LineSpecial.ActiveOf(_s, def) - _s.SpecialLeft)), advancing, GameSpeed == 1);
                    _twBgmOn = true;
                }
                else if (_twBgmOn)
                {
                    _audio.EventBgmStop(1.5f);   // 終わりは 1.5 秒で消える
                    _twBgmOn = false;
                }
            }

            // ---- 画面に出す ----
            bool show = canShow && _twScene != TwScene.None;
            if (_twRoot.gameObject.activeSelf != show) _twRoot.gameObject.SetActive(show);
            _twChainOffset = Vector2.zero;
            if (!show) { TwReleasePool(); return; }

            TwLayout();
            _twUsed = 0;
            _twBits = 0;
            switch (_twScene)
            {
                case TwScene.Omen: TwDrawOmen(def, reduced, flash); break;
                case TwScene.Active: TwDrawActive(def, now, reduced, flash, advancing); break;
                case TwScene.End: TwDrawEnd(now, reduced, flash); break;
            }
            TwReleasePool();
        }

        private void TwReleasePool()
        {
            for (int i = _twUsed; i < _twPrevUsed && i < _twPool.Count; i++)
                if (_twPool[i].gameObject.activeSelf) _twPool[i].gameObject.SetActive(false);
            _twPrevUsed = _twUsed;
        }

        // ---- 塔の石の見た目をそろえて決める (動かない絵の色と濃さだけ変える) ----

        private struct TwBody
        {
            public float StoneA, Amb;          // 石の濃さ・ぜんたいの濃さ (終わりで下がる)
            public float Energy;
            public int Gone;                   // 上から抜く段数 (終わり)
            public float Pulse;                // 信号を送った白い縁 (0〜1)
            public float[] Arrive;             // 来たとき: 段ごとの白い縁 (0〜1)
            public bool Omen;
            public float OmenT;
            public bool Reduced;
            public float Flash;
            public bool ShowBase;
            public float MarkA;
        }

        private static void TwSetAlpha(Image img, Color c, float a)
        {
            if (img == null) return;
            bool on = a > 0.004f;
            if (img.enabled != on) img.enabled = on;
            if (on) img.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(a));
        }

        private void TwApplyBody(TwBody b)
        {
            var root = _twTower;
            root.gameObject.SetActive(_twHasTower);
            if (!_twHasTower) return;
            root.anchoredPosition = new Vector2(_twX, _twBaseY);
            root.localScale = new Vector3(_twScale, _twScale, 1f);
            Color teal = S.Teal, gold = S.Gold;
            int keep = TowerFxDefs.SegCount - b.Gone;
            for (int k = 0; k < TowerFxDefs.SegCount; k++)
            {
                var sg = _twSegs[k];
                bool visible = k < keep;
                if (!visible || (b.Omen && b.OmenT < TowerFxDefs.OmenSegAt(k)))
                {
                    TwSetAlpha(sg.Stone, Color.white, 0); TwSetAlpha(sg.Tint, S.TealFill, 0); TwSetAlpha(sg.Gold, gold, 0);
                    TwSetAlpha(sg.Glow, gold, 0); TwSetAlpha(sg.Edge, teal, 0); TwSetAlpha(sg.Pulse, Color.white, 0); TwSetAlpha(sg.Top, teal, 0);
                    foreach (var r in sg.Rune) TwSetAlpha(r, teal, 0);
                    continue;
                }
                float pulse = Mathf.Max(b.Pulse, b.Arrive != null ? b.Arrive[k] : 0f);
                if (b.Omen)
                {
                    float age = b.OmenT - TowerFxDefs.OmenSegAt(k);
                    if (b.Reduced)
                    {
                        TwSetAlpha(sg.Edge, teal, 0.2f);   // 動きを減らすときは薄い縁だけ (出た段から)
                        TwSetAlpha(sg.Stone, Color.white, 0); TwSetAlpha(sg.Tint, S.TealFill, 0); TwSetAlpha(sg.Gold, gold, 0);
                        TwSetAlpha(sg.Glow, gold, 0); TwSetAlpha(sg.Pulse, Color.white, 0); TwSetAlpha(sg.Top, teal, 0);
                        foreach (var r in sg.Rune) TwSetAlpha(r, teal, 0);
                        continue;
                    }
                    TwSetAlpha(sg.Stone, Color.white, 0);
                    TwSetAlpha(sg.Tint, S.TealFill, 0.16f * Cl01(age / 0.4f));
                    TwSetAlpha(sg.Gold, gold, 0); TwSetAlpha(sg.Glow, gold, 0); TwSetAlpha(sg.Top, teal, 0); TwSetAlpha(sg.Pulse, Color.white, 0);
                    TwSetAlpha(sg.Edge, teal, 0.16f + 0.6f * Mathf.Max(0f, 1f - age / 0.45f) * b.Flash);
                    float ra = 0.14f + 0.5f * Mathf.Max(0f, 1f - age / 0.6f) * b.Flash;
                    for (int i = 0; i < sg.Rune.Count; i++) TwSetAlpha(sg.Rune[i], teal, ra * sg.RuneAlpha[i]);
                    continue;
                }
                float f = Cl01(b.Energy * TowerFxDefs.SegCount - k);
                bool full = f >= 1f;
                float sa = b.StoneA;
                TwSetAlpha(sg.Stone, Color.white, Mathf.Min(0.95f, sa * 2.1f));
                TwSetAlpha(sg.Tint, S.TealFill, 0);
                // 下から満ちる金 (縁の内側。高さは満ちた分)
                if (f > 0f)
                {
                    float h = (TowerFxDefs.SegH - 4f) * f, w = TowerFxDefs.SegWidth(k) - 4f;
                    var rt = sg.Gold.rectTransform;
                    rt.sizeDelta = new Vector2(w, h);
                    rt.anchoredPosition = new Vector2(0, TowerFxDefs.SegBottom(k) + 2f + h * 0.5f);
                    TwSetAlpha(sg.Gold, gold, 0.62f * b.Amb);
                }
                else TwSetAlpha(sg.Gold, gold, 0);
                TwSetAlpha(sg.Glow, gold, full && !b.Reduced ? 0.22f * b.Flash * b.Amb : 0f);
                TwSetAlpha(sg.Edge, full ? gold : teal, full ? Mathf.Min(1f, sa + 0.25f) : sa);
                TwSetAlpha(sg.Top, teal, sa * 0.55f);
                float runeA = full ? Mathf.Min(0.95f, sa + 0.4f) : sa * 0.7f;
                for (int i = 0; i < sg.Rune.Count; i++) TwSetAlpha(sg.Rune[i], full ? gold : teal, runeA * sg.RuneAlpha[i]);
                TwSetAlpha(sg.Pulse, TwWhite, pulse * b.Flash);
            }
            // 台座・控え・灯台の柱・目印
            for (int i = 0; i < _twBase.Count; i++) TwSetAlpha(_twBase[i], teal, b.ShowBase ? b.StoneA * _twBaseAlpha[i] : 0f);
            TwSetAlpha(_twPole, teal, b.ShowBase && b.Gone == 0 ? b.StoneA : 0f);
            for (int i = 0; i < 3; i++)
            {
                bool on = b.Energy >= (i + 1) / 3f - 1e-4f;
                float a = b.ShowBase ? b.MarkA : 0f;
                TwSetAlpha(_twMarkLine[i], on ? gold : teal, a * (on ? 0.8f : 0.35f));
                TwSetAlpha(_twMarkDia[i], on ? gold : S.Line, on ? a : a * 0.9f);
                foreach (var r in _twMarkRing[i]) TwSetAlpha(r, teal, on ? 0f : a * 0.5f);
            }
        }

        // ================= 前兆 (6 秒) =================

        private void TwDrawOmen(LineSpecialDef def, bool reduced, float flash)
        {
            float t = Mathf.Clamp((float)(def.Notice - _s.SpecialLeft), 0f, TowerFxDefs.OmenSeconds);
            float p = Ease(t / TowerFxDefs.OmenSeconds);
            var half = FxHalf;
            _twTone.color = new Color(0, 0, 0, reduced ? TowerFxDefs.ToneReducedOmen : TowerFxDefs.ToneOmen * p);
            TwSayOnce(t < 3f ? "omen0" : "omen1", TwHint(t < 3f ? 0 : 1));
            TwApplyBody(new TwBody { Omen = true, OmenT = t, Reduced = reduced, Flash = flash, Energy = 0, StoneA = 0.45f, Amb = 1f });
            float bx = _twBeacon.x;
            if (!reduced)
            {
                // 地から立つ小さな粒 (ティール。ゆっくり昇る)
                for (int i = 0; i < 18; i++)
                {
                    float r1 = TwRand(i, 1), r2 = TwRand(i, 2), r3 = TwRand(i, 3), r4 = TwRand(i, 4), r5 = TwRand(i, 5);
                    float t0 = r1 * 5f, per = 1.6f + r2 * 1.4f, age = t - t0;
                    if (age < 0) continue;
                    float x = _twX + (r3 * 2f - 1f) * 90f * _twScale, y = _twBaseY - 4f + r4 * 30f + (14f + r5 * 18f) * age;
                    float a = (0.25f + 0.2f * Mathf.Sin(6.283f * t / per + r5 * 6.28f)) * Mathf.Min(1f, age / 0.5f) * p;
                    TwBit(x, y, 4f, Alpha(S.Teal, a), false);
                }
                // 空から降りてくる細い光
                float len = (half.y - (_twBeacon.y + 18f)) * Ease((t - 0.3f) / 4.5f);
                if (len > 1f)
                {
                    float topY = half.y;
                    TwBox(bx, topY - len * 0.5f, 2f, len, Alpha(S.Teal, 0.35f), 0f, TwFadeUp());
                    TwBox(bx, topY - len, 16f, 2f, Alpha(S.Teal, 0.5f));
                }
                // 段の影が浮かぶ時の横の筋
                for (int k = 0; k < TowerFxDefs.SegCount; k++)
                {
                    float age = t - TowerFxDefs.OmenSegAt(k);
                    if (age < 0 || age >= 0.5f || !_twHasTower) continue;
                    float cy = _twBaseY + (TowerFxDefs.SegBottom(k) + TowerFxDefs.SegH * 0.5f) * _twScale;
                    TwBox(_twX, cy, (TowerFxDefs.SegWidth(k) + 16f) * _twScale, 2f, Alpha(S.Teal, 0.4f * (1f - age / 0.5f)));
                }
            }
            float bl = reduced ? 0f : TwBlinkAt(TowerFxDefs.OmenStrikeAt, OmenStrikeLens, t);
            TwBeacon(0.25f * p + 0.5f * bl, bl, S.Teal, t, reduced, flash);
            if (reduced) return;
            foreach (float q in TowerFxDefs.OmenStrikeAt)
            {
                float v = (t - q) / 0.8f;
                if (v < 0 || v > 1) continue;
                TwDiaRing(bx, _twBeacon.y, 16f + 260f * EaseOut(v), 2f, Alpha(S.Teal, 0.34f * (1 - v)));
            }
            for (int i = 0; i < TowerFxDefs.OmenThudAt.Length; i++)
            {
                float v = (t - TowerFxDefs.OmenThudAt[i]) / 0.6f;
                if (v < 0 || v > 1) continue;
                float w = 60f + 900f * EaseOut(v);
                TwBox(_twX, _twBaseY - 15.5f, w, 3f, Alpha(S.Teal, (0.4f + 0.1f * i) * (1 - v)));
                TwBox(_twX, _twBaseY - 22.5f, w, 1f, Alpha(S.Teal, 0.2f * (1 - v)));
            }
            float arm = 36f + 40f * p, ba = 0.55f * Ease((t - 1.2f) / 2.5f);
            TwCorner(_twX - 100f * _twScale, _twBaseY - 34f, 1, 1, arm, 3f, Alpha(S.Teal, ba));
            TwCorner(_twX + 100f * _twScale, _twBaseY - 34f, -1, 1, arm, 3f, Alpha(S.Teal, ba));
        }

        // 乱数の代わりに、番号から決まる 0〜1 (毎回同じ絵になるように)
        private static float TwRand(int i, int salt)
        {
            uint x = (uint)(i * 7919 + salt * 104729 + 267);
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            return (x & 0xFFFFFF) / 16777216f;
        }

        // ================= ① 来たとき・② 効いている間・信号を送る =================

        private void TwDrawActive(LineSpecialDef def, float now, bool reduced, float flash, bool advancing)
        {
            float e = Mathf.Max(0f, (float)(LineSpecial.ActiveOf(_s, def) - _s.SpecialLeft));   // 効いてからの秒 (ゲームの時間。倍速で進む)
            float aT = reduced ? 99f : now - _twActiveAt;                                        // 来たときの演出の秒 (ふつうの速さ)
            float energy = _twLastEnergy;
            bool full = energy >= 1f - 1e-4f;
            Color col = full ? S.Gold : S.Teal;

            // 暗い覆い (光を立たせる)
            float tone = reduced ? TowerFxDefs.ToneReducedActive : TowerFxDefs.ToneActive * Ease(aT / 1.2f);
            _twTone.color = new Color(0, 0, 0, tone);

            // 画面のゆれ (層 1 だけ。重なっても 15px まで。「画面のゆれ」の設定と動きを減らす設定に従う)
            float sh = 0f;
            if (!reduced)
            {
                float f = aT - TowerFxDefs.FireAt;
                if (f >= 0 && f < TowerFxDefs.ArriveShakeSeconds) sh += TowerFxDefs.ArriveShake * Sq(1f - f / TowerFxDefs.ArriveShakeSeconds);
                for (int k = 1; k <= 3; k++)
                {
                    float g = now - _twTierAt[k];
                    if (g >= 0 && g < TowerFxDefs.SendShakeSeconds) sh += TowerFxDefs.SendShake(k) * Sq(1f - g / TowerFxDefs.SendShakeSeconds);
                }
                sh = Mathf.Min(sh, TowerFxDefs.ShakeMax) * MotionPrefs.ShakeScale;
                if (sh > 0.2f) _twChainOffset = new Vector2(Mathf.Sin(now * 131f) * sh, Mathf.Cos(now * 97f) * sh);
            }

            float lit = reduced ? 1f : Ease((aT - TowerFxDefs.FireAt) / 0.4f);
            float sa = !reduced && aT < 3f ? Mathf.Min(0.45f, 0.45f * Cl01(aT / (TowerFxDefs.SegCount * TowerFxDefs.SegStagger + 0.1f))) : 0.45f;
            // 段ごとの白い縁 (来たとき: 下から 0.08 秒ずつ)。信号を送ったときは全段
            var arrive = new float[TowerFxDefs.SegCount];
            float pulse = 0f;
            if (!reduced)
            {
                for (int k = 0; k < TowerFxDefs.SegCount; k++)
                {
                    float age = aT - k * TowerFxDefs.SegStagger;
                    if (age >= 0 && age < 0.5f) arrive[k] = 0.9f * (1f - age / 0.5f);
                }
                for (int k = 1; k <= 3; k++)
                {
                    float pa = now - _twTierAt[k];
                    if (pa >= 0 && pa < TowerFxDefs.SendPulseSeconds) pulse = Mathf.Max(pulse, 1f - pa / TowerFxDefs.SendPulseSeconds);
                }
            }
            TwApplyBody(new TwBody
            {
                StoneA = sa, Amb = 1f, Energy = energy, Pulse = pulse, Arrive = arrive, Reduced = reduced, Flash = flash,
                ShowBase = true, MarkA = 0.9f * (aT < 1f ? Cl01(aT) : 1f),
            });

            float bl = reduced ? 0f : TwLoopBlink(e) * lit;
            if (!reduced && aT > TowerFxDefs.FireAt + 0.9f)
                TwPillar(e, (0.10f + 0.22f * energy + 0.2f * bl) * lit, 26f + 18f * energy, col, false);
            if (!reduced && e >= TowerFxDefs.IntroSeconds)
            {
                float ra = (e - TowerFxDefs.IntroSeconds) % TowerFxDefs.BarSeconds;
                TwDiaRing(_twBeacon.x, _twBeacon.y, 20f + 560f * EaseOut(ra / TowerFxDefs.BarSeconds), 2f, Alpha(col, 0.3f * (1f - ra / TowerFxDefs.BarSeconds)));
            }
            if (!reduced) TwGodRays(e, (0.07f + 0.10f * energy + 0.12f * bl) * lit, col);
            TwFloorGlow((0.3f + 0.3f * energy) * lit, col);
            TwBeacon(lit, bl, col, e, reduced, flash);

            if (!reduced)
            {
                TwConduit(0.22f, Cl01((aT - TowerFxDefs.ConduitFrom) / TowerFxDefs.ConduitSeconds), e);
                if (aT > TowerFxDefs.ConduitFrom) TwShipDots(now, advancing);
                TwClimb(e, 0.55f * (full ? 0.6f : 1f));
                if (full)
                    TwBox(_twBeacon.x, (_twBaseY + _twBeacon.y) * 0.5f, 220f, _twBeacon.y - _twBaseY, Alpha(S.Gold, (0.14f + 0.07f * Mathf.Sin(6.283f * e / 1.6f)) * flash), 0f, TwHGrad());
                TwArrive(aT, flash);
                for (int k = 1; k <= 3; k++) TwTransmit(now - _twTierAt[k], k, flash);
            }
            else TwConduit(0.22f, 1f, e);

            // 開拓データのボタンの金のブラケットと「＋N」
            for (int k = 1; k <= 3; k++) TwReward(k, now - _twTierAt[k] - (reduced ? 0f : TowerFxDefs.FrontierDelay), reduced);

            if (aT < 2.6f) TwSayOnce("arrive", TwHint(2));
        }

        /// <summary>来たとき (火が入ってから)。画面の閃光・放射線・光の扇・菱形の輪・光の柱・地面の衝撃・岩のかけら・金の角ブラケット。</summary>
        private void TwArrive(float aT, float flash)
        {
            if (aT < 0 || aT > TowerFxDefs.ArriveSeconds) return;
            var half = FxHalf;
            // 段が下から灯る (横の光の筋)
            if (_twHasTower)
                for (int k = 0; k < TowerFxDefs.SegCount; k++)
                {
                    float age = aT - k * TowerFxDefs.SegStagger;
                    if (age < 0 || age > 0.5f) continue;
                    float cy = _twBaseY + (TowerFxDefs.SegBottom(k) + TowerFxDefs.SegH * 0.5f) * _twScale;
                    TwBox(_twX, cy, (TowerFxDefs.SegWidth(k) * _twScale + 400f * (age / 0.5f)), 2f, Alpha(S.Teal, 0.5f * (1f - age / 0.5f)));
                }
            float a = aT - TowerFxDefs.FireAt;
            if (a < 0) return;
            var o = _twBeacon;
            if (a < 0.35f) TwBox(0, 0, half.x * 2f + 4f, half.y * 2f + 4f, Alpha(TwWhite, 0.5f * flash * Sq(1f - a / 0.35f)));
            float u = a / 1.1f;
            TwGodRays(a + 1f, 0.42f * Mathf.Pow(1f - Cl01(a / 1.6f), 1.5f), S.Gold);
            TwFloorGlow(0.9f * Mathf.Pow(1f - Cl01(a / 1.2f), 1.3f), TwWhite);
            if (u < 1f)
            {
                float eo = EaseOut(u);
                TwRays(o, 28, 40f + 900f * eo, 140f + 900f * eo + 240f * (1 - u), 2f, Alpha(S.Teal, 0.34f * Mathf.Pow(1 - u, 1.3f)), 0.05f);
                float eo2 = EaseOut(u);
                TwRays(o, 14, 40f + 700f * eo2, 110f + 700f * eo2 + 180f * (1 - u), 4f, Alpha(S.Gold, 0.34f * Mathf.Pow(1 - u, 1.3f)), 0.22f);
            }
            for (int i = 0; i < 4; i++)
            {
                float v = (a - 0.12f * i) / 1.4f;
                if (v < 0 || v > 1) continue;
                TwDiaRing(o.x, o.y, 20f + 900f * EaseOut(v), 5f - 3f * v, Alpha(i % 2 == 1 ? S.Gold : S.Teal, 0.4f * Mathf.Pow(1 - v, 1.5f)));
            }
            if (a < 0.9f) TwPillar(a * 3f, 0.9f * Mathf.Pow(1 - a / 0.9f, 1.1f) + 0.1f, 70f * (1 - a / 0.9f * 0.5f) + 16f, S.Teal, false);
            float w = 1700f * EaseOut(Cl01(a / 0.7f));
            if (a < 0.8f)
            {
                TwBox(_twX, _twBaseY - 16f, w * 2f, 4f, Alpha(TwWhite, 0.7f * (1 - a / 0.8f) * flash));
                TwBox(_twX, _twBaseY - 25f, w * 2f, 2f, Alpha(S.Teal, 0.5f * (1 - a / 0.8f)));
            }
            // 岩のかけらと粒 (金・ティール 40 個。上へ飛んで落ちる)
            for (int i = 0; i < 40; i++)
            {
                float life = 0.8f + TwRand(i, 11) * 0.7f;
                if (a > life) continue;
                float f = 1f - a / life;
                float vx = (TwRand(i, 12) * 2f - 1f) * 420f, vy = 160f + TwRand(i, 13) * 560f;
                float x = o.x + vx * a, y = o.y + vy * a - 250f * a * a;
                float sz = TwRand(i, 14) < 0.5f ? 4f : 6f;
                var c = Alpha(TwRand(i, 15) < 0.6f ? S.Gold : S.Teal, 0.85f * f * f);
                if (TwRand(i, 16) < 0.4f) TwBit(x, y, sz * 0.9f, c, true); else TwBit(x, y, sz, c, false);
            }
            for (int s = 0; s < 8; s++)
            {
                float ag = a - s * 0.03f;
                if (ag < 0 || ag > 1) continue;
                TwBit(_twX - 90f + s * 26f + ag * (s % 2 == 1 ? 40f : -40f), _twBaseY + ag * 120f, 4f, Alpha(S.Teal, 0.7f * (1 - ag)), false);
            }
            float ba = a < 1.6f ? 1f - a / 1.6f : 0f;
            TwFrame(12f, 150f + 40f * a, 5f, Alpha(S.Gold, 0.7f * ba));
        }

        /// <summary>信号を送る (33・66・100% に届いた瞬間から)。段が上がるほど多く大きい。100% は画面ぜんたいが金に光る。</summary>
        private void TwTransmit(float age, int k, float flash)
        {
            if (age < 0 || age > TowerFxDefs.SendSeconds) return;
            var o = _twBeacon;
            float u = age / 0.9f;
            bool big = k == 3;
            if (age < 0.9f) TwPillar(age * 3f, 0.95f * Mathf.Pow(1 - u, 1.2f), (big ? 96f : 62f) * (1 - u * 0.4f) + 14f, S.Gold, false);
            if (u < 1f)
            {
                float eo = EaseOut(u);
                TwRays(o, 10 + 8 * k, 30f + 900f * eo, 120f + 900f * eo + 220f * (1 - u), big ? 3f : 2f, Alpha(big ? S.Gold : S.Teal, (big ? 0.4f : 0.3f) * Mathf.Pow(1 - u, 1.4f)), 0.13f);
            }
            for (int i = 0; i <= k; i++)
            {
                float v = (age - i * 0.14f) / 1.5f;
                if (v < 0 || v > 1) continue;
                TwDiaRing(o.x, o.y, 20f + (big ? 1500f : 1000f) * EaseOut(v), (big ? 6f : 4f) - 3f * v, Alpha(i % 2 == 1 ? S.Teal : S.Gold, (big ? 0.6f : 0.45f) * Mathf.Pow(1 - v, 1.4f)));
            }
            if (age < 0.35f) TwDia(o.x, o.y, 16f + 34f * (age / 0.35f), Alpha(TwWhite, 0.8f * (1 - age / 0.35f) * flash));
            if (big)
            {
                var half = FxHalf;
                float fa = age < 0.7f ? 0.30f * Sq(1 - age / 0.7f) : 0f;
                TwBox(0, 0, half.x * 2f + 4f, half.y * 2f + 4f, Alpha(S.Gold, fa * flash));
                float ba = age < 1.8f ? 1f - age / 1.8f : 0f;
                TwFrame(12f, 150f + 60f * age, 6f, Alpha(S.Gold, 0.95f * ba));
            }
            // 金の菱形が尾を引いて開拓データのボタンへ飛ぶ
            float v2 = (age - 0.15f) / 0.9f;
            if (v2 >= 0 && v2 <= 1.05f)
            {
                var f = _twFrontier;
                for (int j = 0; j < 3 + k * 2; j++)
                {
                    float vv = Cl01(v2 - j * 0.04f), w = EaseOut(vv), ox = (j % 3 - 1) * 14f * (1 - w);
                    for (int t = 0; t < 4; t++)
                    {
                        float w2 = EaseOut(Cl01(vv - t * 0.025f));
                        float x = o.x + (f.x - o.x) * w2 + ox, y = o.y + (f.y - o.y) * w2 + Mathf.Sin(w2 * Mathf.PI) * (100f + 20f * j);
                        TwBit(x, y, Mathf.Max(2f, (big ? 11f : 8f) - t * 2f - j * 0.3f), Alpha(S.Gold, (0.95f - t * 0.2f) * (vv >= 1f ? 0f : 1f)), true);
                    }
                }
            }
        }

        /// <summary>開拓データのボタンの金のブラケットと「＋N」(菱形が届いてから 1.4 秒)。動きを減らすときは静止で出す。</summary>
        private void TwReward(int k, float age, bool reduced)
        {
            var label = _twPlus[k - 1];
            bool on = age >= 0 && age <= TowerFxDefs.RewardSeconds;
            if (label.gameObject.activeSelf != on) label.gameObject.SetActive(on);
            if (!on) return;
            var f = _twFrontier;
            var sz = _twFrontierSize;
            float u = age / TowerFxDefs.RewardSeconds;
            float a = reduced ? 0.8f : 1f - u;
            float x0 = f.x - sz.x * 0.5f - 8f, x1 = f.x + sz.x * 0.5f + 8f, y0 = f.y - sz.y * 0.5f - 8f, y1 = f.y + sz.y * 0.5f + 8f;
            float arm = 14f, th = 3f;
            var c = Alpha(S.Gold, a);
            TwCorner(x0, y1, 1, -1, arm, th, c); TwCorner(x1, y1, -1, -1, arm, th, c);
            TwCorner(x0, y0, 1, 1, arm, th, c); TwCorner(x1, y0, -1, 1, arm, th, c);
            if (reduced) { label.gameObject.SetActive(false); return; }
            for (int q = 0; q < 4; q++)
            {
                float d = ((q * 37) % 9) - 4;
                TwBit(f.x + d * 24f, y0 - 6f - age * 40f, 4f, Alpha(S.Gold, (1 - u) * 0.8f), false);
            }
            float uu = Cl01(age / 1.2f);
            label.text = "＋" + LineSpecial.Amp(_s);
            label.color = Alpha(S.Gold, 1f - uu * uu);
            var rt = label.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(f.x + sz.x * 0.5f - 12f, f.y - sz.y * 0.5f - 36f + 24f * EaseOut(uu));
        }

        /// <summary>溝 (盤の下。組立 → 塔の根元)。drawn は 0〜1 (来たときに伸びる)。伸びきったら小さな筋が流れる。</summary>
        private void TwConduit(float a, float drawn, float clock)
        {
            if (_twPathLen < 4f) return;
            float lim = _twPathLen * drawn, d = 0f;
            for (int i = 1; i < _twPath.Length; i++)
            {
                var p = _twPath[i - 1];
                var q = _twPath[i];
                float l = Vector2.Distance(p, q);
                float take = Mathf.Max(0f, Mathf.Min(l, lim - d));
                if (take > 0f && l > 0f)
                {
                    var end = Vector2.Lerp(p, q, take / l);
                    TwBox((p.x + end.x) * 0.5f, (p.y + end.y) * 0.5f, Mathf.Abs(end.x - p.x) + 2f, Mathf.Abs(end.y - p.y) + 2f, Alpha(S.Teal, a));
                }
                d += l;
            }
            if (drawn < 1f || MotionPrefs.Reduced) return;
            for (float s = (clock * 90f) % 36f; s < _twPathLen; s += 36f)
            {
                var pt = TwPathAt(s);
                TwBox(pt.x, pt.y, 6f, 2f, Alpha(S.Teal, Mathf.Min(1f, a * 1.6f)));
            }
        }

        /// <summary>出荷の粒: 出荷が 1 回あるたびに 1 個、組立から溝を走って塔の根元へ。1 秒に 2 個まで。</summary>
        private void TwShipDots(float now, bool advancing)
        {
            double shipped = _s.Shipped;
            if (_twShipSeen < 0) _twShipSeen = shipped;
            if (shipped > _twShipSeen + 1e-6)
            {
                _twShipSeen = shipped;
                if (advancing && now - _twLastDotAt >= TowerFxDefs.ShipMinGap) { _twDots.Add(now); _twLastDotAt = now; }
            }
            for (int i = _twDots.Count - 1; i >= 0; i--)
            {
                float age = now - _twDots[i];
                if (age > TowerFxDefs.ShipTravel + 0.3f) { _twDots.RemoveAt(i); continue; }
                if (age <= TowerFxDefs.ShipTravel)
                {
                    float u = EaseOut(age / TowerFxDefs.ShipTravel);
                    for (int k = 0; k < 3; k++)
                    {
                        var pt = TwPathAt(Mathf.Max(0f, u * _twPathLen - k * 14f));
                        float s = k == 0 ? 6f : 4f;
                        TwBit(pt.x, pt.y, s, Alpha(S.Gold, 0.9f * (1 - k * 0.3f)), false);
                    }
                }
                else
                {
                    float ag = age - TowerFxDefs.ShipTravel;   // 根元に着いた光 (0.3 秒)
                    TwBox(_twX, _twBaseY + 4f, TowerFxDefs.W0 * _twScale, 4f, Alpha(S.Gold, 0.8f * (1 - ag / 0.3f)));
                    for (int q = 0; q < 3; q++) TwBit(_twX - 30f + q * 30f + ag * 20f, _twBaseY + 8f + ag * 60f, 4f, Alpha(S.Gold, 1 - ag / 0.3f), false);
                }
            }
        }

        /// <summary>エネルギーが昇る走査線 (1 小節に 1 本。根元 → てっぺん)。</summary>
        private void TwClimb(float e, float a)
        {
            if (e < TowerFxDefs.IntroSeconds || !_twHasTower) return;
            float age = (e - TowerFxDefs.IntroSeconds) % TowerFxDefs.BarSeconds;
            if (age > TowerFxDefs.ClimbSeconds) return;
            float u = age / TowerFxDefs.ClimbSeconds;
            int k = Mathf.Min(TowerFxDefs.SegCount - 1, Mathf.FloorToInt(u * TowerFxDefs.SegCount));
            float y = _twBaseY + TowerFxDefs.TopOfStones * _twScale * u, w = (TowerFxDefs.SegWidth(k) + 20f) * _twScale;
            TwBox(_twX, y, w, 2f, Alpha(S.Teal, a * (1 - u * 0.5f)));
            TwBox(_twX, y - 24f, w - 12f * _twScale, 48f, Alpha(S.Teal, 0.22f * a), 0f, TwFadeDown());
        }

        // ================= ③ 終わり (約 1.4 秒) =================

        private void TwDrawEnd(float now, bool reduced, float flash)
        {
            float ee = now - _twEndAt;
            float energy = _twEndEnergy;
            float amb = 1f - Cl01(ee / TowerFxDefs.EndSeconds);
            _twTone.color = new Color(0, 0, 0, reduced ? 0f : TowerFxDefs.ToneActive * (1f - Cl01(ee / 1.2f)));
            int n = TowerFxDefs.SegCount;
            int gone = reduced ? (ee < 0.6f ? 0 : n) : Mathf.FloorToInt(Cl01(ee / TowerFxDefs.ShatterSeconds) * n);
            TwApplyBody(new TwBody { StoneA = 0.45f * amb, Amb = amb, Energy = energy, Gone = gone, Arrive = null, Reduced = reduced, Flash = flash, ShowBase = true, MarkA = 0.9f * amb });
            // 動きを減らすときの灯台は出したまま (静止)。それ以外は最後に 1 回光る
            if (!reduced)
            {
                // 上の段から四角い粒にくだけて消える (満ちていた段は金の粒)
                if (_twHasTower)
                    for (int k = 0; k < n; k++)
                    {
                        float tk = (n - 1 - k) / (float)n * TowerFxDefs.ShatterSeconds, age = ee - tk;
                        if (age < 0 || age > TowerFxDefs.ShatterSeconds) continue;
                        bool gold = energy >= 1f - 1e-4f || k < energy * n;
                        float cy = _twBaseY + (TowerFxDefs.SegBottom(k) + TowerFxDefs.SegH * 0.5f) * _twScale, w = TowerFxDefs.SegWidth(k) * _twScale;
                        for (int j = 0; j < 6; j++)
                        {
                            float u = TwRand(k * 6 + j, 21), vx = (TwRand(k * 6 + j, 22) * 2f - 1f) * 120f, vy = 40f + TwRand(k * 6 + j, 23) * 160f;
                            float x = _twX - w * 0.5f + u * w + vx * age, y = cy + vy * age - 200f * age * age;
                            TwBit(x, y, TwRand(k * 6 + j, 24) < 0.5f ? 4f : 6f, Alpha(gold ? S.Gold : S.Teal, 0.85f * (1 - age)), false);
                        }
                        if (age < 0.3f) TwBox(_twX, cy, w, 2f, Alpha(TwWhite, 0.7f * (1 - age / 0.3f) * flash));
                    }
                TwBeacon(amb, 0f, energy >= 1f - 1e-4f ? S.Gold : S.Teal, ee, false, flash);
                if (ee < 0.6f)
                {
                    TwDia(_twBeacon.x, _twBeacon.y, 14f + 34f * (ee / 0.6f), Alpha(TwWhite, 0.8f * (1 - ee / 0.6f) * flash));
                    TwDiaRing(_twBeacon.x, _twBeacon.y, 20f + 500f * EaseOut(ee / 0.6f), 3f, Alpha(S.Gold, 0.5f * (1 - ee / 0.6f)));
                }
            }
            else TwBeacon(amb, 0f, energy >= 1f - 1e-4f ? S.Gold : S.Teal, ee, true, flash);
            TwSayOnce("end", string.IsNullOrEmpty(_endHint) ? "信号塔が宇宙へ信号を送った" : _endHint);
        }

        private string _endHint;
    }
}

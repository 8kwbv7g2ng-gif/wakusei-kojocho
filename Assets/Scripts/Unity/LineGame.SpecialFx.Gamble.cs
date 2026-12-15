using UnityEngine;
using UnityEngine.UI;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 宇宙人の賭博師の専用演出の数値 (Issue #259。モック Tools/design-mock-gamble-cups。数値はすべて仮)。
    /// 秒は場面の始まりから。px は 1920×1080 の基準 (y は上から)。
    /// </summary>
    internal static class GambleFxDefs
    {
        // ---- ① 来たとき (#194 の共通の入場 + カードを配る扇) ----
        public const float BracketSeconds = 1.1f, ScanSeconds = 0.8f;
        public const int CardCount = 12;
        public const float CardW = 52f, CardH = 72f;
        public const float CardStagger = 0.04f;           // 1 枚ずつずらす間隔
        public const float CardFlySeconds = 0.8f;         // 扇に広がる
        public const float CardFadeFrom = 1.2f, FanSeconds = 1.8f; // 1.2 秒から 0.6 秒で消える
        public const float FanFromX = 960f, FanFromY = 980f;
        public const float FanAngle = 66f;                // 左右に ±66 度
        public const float FanRadiusFrom = 120f, FanRadiusAdd = 470f, FanSquash = 0.92f;
        public const int BurstCount = 24;                 // 中央から外へ出る四角・菱形の粒
        public const float BurstSeconds = 1.0f;

        // ---- ② 効いている間 (札が出ているあいだ) ----
        public const float TableY = 900f, TableFromX = 120f, TableToX = 1800f;
        public const int TableTicks = 9;
        public const float TableTickEvery = 210f;
        public const int ChipCount = 14;
        public const float ChipAlpha = 0.55f, TableAlpha = 0.35f;
        public const float ScanEvery = 4f, ScanSeconds2 = 0.8f, ScanAlpha = 0.10f;
        public const float FadeSpeed = 2f;                // 出る・消えるときの速さ (1 秒に 2 = 0.5 秒)
    }

    public sealed partial class LineGame
    {
        private RectTransform _gbRoot, _gbChipsRoot;
        private CanvasGroup _gbGroup;
        private Image _gbLine, _gbScan;
        private readonly Image[] _gbTicks = new Image[GambleFxDefs.TableTicks];
        private readonly RectTransform[] _gbChips = new RectTransform[GambleFxDefs.ChipCount];
        private readonly Image[] _gbChipFills = new Image[GambleFxDefs.ChipCount];
        private readonly float[] _gbBx = new float[GambleFxDefs.ChipCount];
        private readonly float[] _gbSpeed = new float[GambleFxDefs.ChipCount];
        private readonly float[] _gbPhase = new float[GambleFxDefs.ChipCount];
        private readonly float[] _gbFlip = new float[GambleFxDefs.ChipCount];

        /// <summary>基準 (1920×1080・y は上から) の点を、演出の層の中心を原点にした位置へ。大きさは高さに合わせて揃える。</summary>
        private static Vector2 GbPt(float x, float y, float k) => new Vector2((x - 960f) * k, (540f - y) * k);

        private Image GbBox(Transform parent, string name, Color color, float w, float h, float rot = 0f)
        {
            var img = S.Image(parent, name, null, color, false);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.localRotation = Quaternion.Euler(0, 0, rot);
            return img;
        }

        // ================= ① 来たとき =================

        /// <summary>
        /// 来たとき (SpecialEntranceFx の case "gamble")。共通の入場の角ブラケットと走査線 (ティール) に、カードを配る扇と粒を重ねる。
        /// 動きを減らすときは呼ばれない。色の閃光は SpecialEntranceFx が先に出している。
        /// </summary>
        private void GambleEntranceFx()
        {
            var half = FxHalf;
            float k = half.y / 540f;
            Color teal = S.Teal;

            // 画面の四隅の角ブラケット (1.1 秒)
            var frame = S.Rect(_spFxRoot, "GbEntranceBracket");
            S.Stretch(frame);
            var hBars = new Image[4];
            var vBars = new Image[4];
            for (int i = 0; i < 4; i++)
            {
                hBars[i] = GbBox(frame, "H", Color.clear, 1, 1);
                vBars[i] = GbBox(frame, "V", Color.clear, 1, 1);
            }
            AddFx(frame, GambleFxDefs.BracketSeconds, u =>
            {
                float a = 0.9f * (1 - u);
                float len = (120 + 60 * u) * k, thick = 4 * k, m = 24 * k;
                for (int i = 0; i < 4; i++)
                {
                    float sx = (i & 1) == 0 ? -1 : 1, sy = i < 2 ? 1 : -1;
                    var corner = new Vector2(sx * (half.x - m), sy * (half.y - m));
                    hBars[i].rectTransform.sizeDelta = new Vector2(len, thick);
                    hBars[i].rectTransform.anchoredPosition = corner + new Vector2(-sx * len * 0.5f, 0);
                    hBars[i].color = Alpha(teal, a);
                    vBars[i].rectTransform.sizeDelta = new Vector2(thick, len);
                    vBars[i].rectTransform.anchoredPosition = corner + new Vector2(0, -sy * len * 0.5f);
                    vBars[i].color = Alpha(teal, a);
                }
            });

            // 上から下へ走る走査線 (0.8 秒)
            var scan = S.Rect(_spFxRoot, "GbEntranceScan");
            scan.anchorMin = scan.anchorMax = scan.pivot = new Vector2(0.5f, 0.5f);
            scan.sizeDelta = new Vector2(half.x * 2f, 62);
            var glow = S.Image(scan, "Glow", S.VerticalGradient(Alpha(teal, 0f), Alpha(teal, 1f)), Color.white, false);
            S.Stretch(glow.rectTransform, 0, 0, 0, 2);
            glow.raycastTarget = false;
            var line = S.Image(scan, "Line", null, teal, false);
            line.rectTransform.anchorMin = new Vector2(0, 0);
            line.rectTransform.anchorMax = new Vector2(1, 0);
            line.rectTransform.pivot = new Vector2(0.5f, 0);
            line.rectTransform.sizeDelta = new Vector2(0, 2);
            line.raycastTarget = false;
            AddFx(scan, GambleFxDefs.ScanSeconds, u =>
            {
                scan.anchoredPosition = new Vector2(0, half.y - u * half.y * 2f + 30f);
                glow.color = new Color(1, 1, 1, 0.35f * (1 - u));
                line.color = Alpha(teal, 0.6f * (1 - u));
            });

            // カードを配る扇 (下の中央から 12 枚。縁はティールと濃いティールが交互、中に菱形の印)
            for (int i = 0; i < GambleFxDefs.CardCount; i++)
            {
                int n = i;
                var card = S.Rect(_spFxRoot, "GbCard");
                card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0.5f);
                card.sizeDelta = new Vector2(GambleFxDefs.CardW * k, GambleFxDefs.CardH * k);
                var group = card.gameObject.AddComponent<CanvasGroup>();
                group.blocksRaycasts = false;
                group.interactable = false;
                var edge = GbBox(card, "Edge", n % 2 == 1 ? teal : S.TealDeep, GambleFxDefs.CardW * k, GambleFxDefs.CardH * k);
                var fill = GbBox(card, "Fill", Alpha(S.PanelFill, 1f), (GambleFxDefs.CardW - 6) * k, (GambleFxDefs.CardH - 6) * k);
                var mark = GbBox(card, "Mark", n % 2 == 1 ? teal : S.Text, 14 * k, 14 * k, 45f);
                float angle = (-GambleFxDefs.FanAngle + 2f * GambleFxDefs.FanAngle * n / (GambleFxDefs.CardCount - 1)) * Mathf.Deg2Rad;
                AddFx(card, GambleFxDefs.FanSeconds, u =>
                {
                    float t = u * GambleFxDefs.FanSeconds;
                    float e = 1f - (1f - Mathf.Clamp01(t / GambleFxDefs.CardFlySeconds)) * (1f - Mathf.Clamp01(t / GambleFxDefs.CardFlySeconds));
                    float r = GambleFxDefs.FanRadiusFrom + GambleFxDefs.FanRadiusAdd * e;
                    float px = GambleFxDefs.FanFromX + Mathf.Sin(angle) * r;
                    float py = GambleFxDefs.FanFromY - Mathf.Cos(angle) * r * GambleFxDefs.FanSquash;
                    card.anchoredPosition = GbPt(px, py, k);
                    // 画面は y が上向きなので、基準 (y が下向き) の回転とは向きが逆
                    card.localRotation = Quaternion.Euler(0, 0, -(angle * 0.9f + (1f - e) * 0.6f) * Mathf.Rad2Deg);
                    float fade = t < GambleFxDefs.CardFadeFrom ? 1f : 1f - Mathf.Clamp01((t - GambleFxDefs.CardFadeFrom) / (GambleFxDefs.FanSeconds - GambleFxDefs.CardFadeFrom));
                    group.alpha = 0.9f * fade * Mathf.Clamp01(t / 0.05f);
                }, GambleFxDefs.CardStagger * n);
            }

            // 中央から外へ出る四角と菱形の粒
            for (int i = 0; i < GambleFxDefs.BurstCount; i++)
            {
                int n = i;
                float a2 = n / (float)GambleFxDefs.BurstCount * Mathf.PI * 2f + 0.3f;
                var col = n % 3 == 0 ? S.Text : S.Teal;
                var p = GbBox(_spFxRoot, "GbBit", col, 10 * k, 10 * k, n % 2 == 1 ? 45f : 0f);
                var prt = p.rectTransform;
                AddFx(prt, GambleFxDefs.BurstSeconds, u =>
                {
                    float e = 1f - (1f - u) * (1f - u);
                    float r2 = 60f + 360f * e;
                    prt.anchoredPosition = GbPt(960f + Mathf.Cos(a2) * r2 * 1.5f, 540f + Mathf.Sin(a2) * r2 * 0.8f, k);
                    p.color = Alpha(col, 0.8f * (1 - u));
                }, 0.05f);
            }
        }

        // ================= ② 効いている間 =================

        private void BuildGambleFx()
        {
            _gbRoot = S.Rect(_spFxRoot, "GambleAmbient");
            S.Stretch(_gbRoot);
            _gbGroup = _gbRoot.gameObject.AddComponent<CanvasGroup>();
            _gbGroup.alpha = 0f;
            _gbGroup.blocksRaycasts = false;
            _gbGroup.interactable = false;

            _gbLine = GbBox(_gbRoot, "TableLine", Alpha(S.TealDeep, GambleFxDefs.TableAlpha), 1, 1);
            for (int i = 0; i < _gbTicks.Length; i++)
                _gbTicks[i] = GbBox(_gbRoot, "Tick", Alpha(S.TealDeep, GambleFxDefs.TableAlpha), 1, 1);
            _gbScan = GbBox(_gbRoot, "Scan", Color.clear, 1, 2);

            _gbChipsRoot = S.Rect(_gbRoot, "Chips");
            S.Stretch(_gbChipsRoot);
            uint seed = 11; // 場所は毎回同じ (固定の乱数)。見た目を安定させる
            for (int i = 0; i < _gbChips.Length; i++)
            {
                _gbBx[i] = 100f + Gb01(ref seed) * 1700f;
                _gbSpeed[i] = 14f + Gb01(ref seed) * 22f;
                _gbPhase[i] = Gb01(ref seed) * 9f;
                _gbFlip[i] = 1.4f + Gb01(ref seed) * 1.2f;
                float size = 14f + Mathf.Floor(Gb01(ref seed) * 3f) * 6f; // 菱形の半径 14・20・26
                var rt = S.Rect(_gbChipsRoot, "Chip");
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = Vector2.zero;
                _gbChipFills[i] = GbBox(rt, "Fill", Color.clear, size * 1.4142f, size * 1.4142f, 45f);
                _gbChips[i] = rt;
            }
        }

        private static float Gb01(ref uint seed)
        {
            seed = seed * 1664525u + 1013904223u;
            return (seed >> 8) / 16777216f;
        }

        /// <summary>
        /// 毎フレーム (UpdateSpecialFx から)。札が出ているあいだ (on)、画面の下に卓の線と、ゆっくり裏返る菱形のチップを出す。
        /// 動きを減らすときは卓の線だけ (動かない絵)。on でなくなったら 0.5 秒でフェードアウトする。
        /// </summary>
        private void UpdateGambleFx(bool on, bool reduced)
        {
            if (_gbRoot == null)
            {
                if (!on) return;
                BuildGambleFx();
            }
            _gbGroup.alpha = Mathf.MoveTowards(_gbGroup.alpha, on ? 1f : 0f, Time.unscaledDeltaTime * GambleFxDefs.FadeSpeed);
            bool visible = _gbGroup.alpha > 0.01f;
            if (_gbRoot.gameObject.activeSelf != visible) _gbRoot.gameObject.SetActive(visible);
            if (!visible) return;

            var half = FxHalf;
            float k = half.y / 540f;
            float t = Time.unscaledTime;

            // 卓の線 (動かない)
            float width = (GambleFxDefs.TableToX - GambleFxDefs.TableFromX);
            _gbLine.rectTransform.sizeDelta = new Vector2(width * k, 2f * k);
            _gbLine.rectTransform.anchoredPosition = GbPt((GambleFxDefs.TableFromX + GambleFxDefs.TableToX) * 0.5f, GambleFxDefs.TableY, k);
            for (int i = 0; i < _gbTicks.Length; i++)
            {
                float len = (i % 2 == 1) ? 16f : 28f;
                _gbTicks[i].rectTransform.sizeDelta = new Vector2(2f * k, len * k);
                _gbTicks[i].rectTransform.anchoredPosition = GbPt(GambleFxDefs.TableFromX + i * GambleFxDefs.TableTickEvery, GambleFxDefs.TableY + len * 0.5f, k);
            }

            if (_gbChipsRoot.gameObject.activeSelf == reduced) _gbChipsRoot.gameObject.SetActive(!reduced);
            if (reduced)
            {
                _gbScan.color = Color.clear;
                return;
            }

            // 裏返る菱形のチップ (ゆっくり上へ漂い、たて幅が縮んで反転する。ティール ↔ 白)
            for (int j = 0; j < _gbChips.Length; j++)
            {
                float y = GambleFxDefs.TableY - ((t * _gbSpeed[j] + _gbPhase[j] * 90f) % 760f);
                float x = _gbBx[j] + Mathf.Sin(t * 0.6f + _gbPhase[j]) * 30f;
                float sc = Mathf.Cos(t * _gbFlip[j] + _gbPhase[j]);
                float fade = Mathf.Clamp01((GambleFxDefs.TableY - y) / 120f) * Mathf.Clamp01(y / 160f);
                var rt = _gbChips[j];
                rt.anchoredPosition = GbPt(x, y, k);
                rt.localScale = new Vector3(Mathf.Max(0.12f, Mathf.Abs(sc)) * k, k, 1f);
                _gbChipFills[j].color = Alpha(sc > 0 ? S.Teal : S.Text, GambleFxDefs.ChipAlpha * fade);
            }

            // 4 秒に 1 回の、ごく薄い走査線
            float cyc = t % GambleFxDefs.ScanEvery;
            if (cyc < GambleFxDefs.ScanSeconds2)
            {
                _gbScan.rectTransform.sizeDelta = new Vector2(half.x * 2f, 2f * k);
                _gbScan.rectTransform.anchoredPosition = GbPt(960f, 1080f * cyc / GambleFxDefs.ScanSeconds2, k);
                _gbScan.color = Alpha(S.Teal, GambleFxDefs.ScanAlpha);
            }
            else _gbScan.color = Color.clear;
        }
    }
}

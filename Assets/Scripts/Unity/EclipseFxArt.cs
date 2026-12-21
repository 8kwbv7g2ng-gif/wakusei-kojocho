using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 日食の空・札の絵を描くドット絵の関数 (Issue #234)。モック Tools/design-mock-eclipse-fx の drawEclipse を、見た目のままの考え方で
    /// C# に書き直したもの (JS のコピーではない)。Color32 の配列に描くだけで、画面の部品には触らない (Unity の画面は LineGame.SpecialFx.Eclipse.cs)。
    ///
    /// - 座標は上が 0・下が正のドット (モックと同じ)。配列に書くときだけ、Unity のテクスチャの向き (下が 0) にひっくり返す
    /// - 太陽は 3 色、月はほぼ黒、コロナは 4 色と、ならんだ点の濃さ (4×4 の網点＝ディザ) だけで作る。丸い光・なめらかなぼかしは使わない
    /// - コロナは 1.6 秒周期を 16 枚のフレームに描いて使い回す (毎フレーム描かない)。周期の頭と終わりがつながるよう、コロナの筋は回さない
    /// </summary>
    public static class EclipseFxArt
    {
        /// <summary>日食の状態 (空・札の絵で同じものを使う)。off は月の中心の太陽の中心からの離れ (太陽の半径の何倍か。0 = 皆既、負 = 抜けたあと)。</summary>
        public struct State
        {
            public float Off, SunA, Cor, Ring, RingAng, CScale, Pulse, Rot;
            public bool MoonOn;
            /// <summary>月も塗る (札の絵。空では月は別の層に黒い円板で描く)。</summary>
            public bool MoonSolid;
        }

        private static readonly int[] Bay = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };

        /// <summary>4×4 の網点のしきい値 (0〜1)。</summary>
        public static float Dither(int i, int j) => (Bay[((j & 3) << 2) | (i & 3)] + 0.5f) / 16f;

        public static float Clamp01(float u) => u < 0f ? 0f : u > 1f ? 1f : u;
        public static float Ease(float u) { u = Clamp01(u); return u * u * (3f - 2f * u); }
        public static float EaseOut(float u) { u = Clamp01(u); return 1f - (1f - u) * (1f - u) * (1f - u); }

        /// <summary>0〜1 の決まった乱数 (同じ n・s なら同じ値)。星・粒の位置に使う。</summary>
        public static float Hash(float n, float s)
        {
            float x = Mathf.Sin(n * 127.1f + s * 311.7f) * 43758.5453f;
            return x - Mathf.Floor(x);
        }

        /// <summary>w×h の配列を透明にする。</summary>
        public static void Clear(Color32[] px) => System.Array.Clear(px, 0, px.Length);

        private static void Put(Color32[] px, int w, int h, int x, int y, Color32 c)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            px[(h - 1 - y) * w + x] = c; // 上が 0 の座標 → Unity のテクスチャ (下が 0)
        }

        /// <summary>
        /// 太陽・月・コロナ・ダイヤモンドリングを描く (モックの drawEclipse)。(cx, cy) は配列の中のドット座標 (上が 0)、rs は太陽の半径 (ドット)、
        /// maxC はコロナの外径の倍率。px は w×h で、あらかじめ好きな下地で埋めておく (色のある所だけ上書きする)。
        /// </summary>
        public static void DrawEclipse(Color32[] px, int w, int h, float cx, float cy, float rs, float maxC, State st)
        {
            float rm = rs * EclipseFxDefs.MoonScale;
            float mx = cx + st.Off * rs * EclipseFxDefs.MoonDirX, my = cy + st.Off * rs * EclipseFxDefs.MoonDirY;
            float rc = maxC * rs * st.CScale * (1f + 0.05f * st.Pulse);
            float vis = Clamp01(st.Off);
            float reach = Mathf.Max(rc, rs * 1.75f, rm) + 2f;
            int x0 = Mathf.Max(0, (int)Mathf.Floor(cx - reach)), x1 = Mathf.Min(w, (int)Mathf.Ceil(cx + reach));
            int y0 = Mathf.Max(0, (int)Mathf.Floor(cy - reach)), y1 = Mathf.Min(h, (int)Mathf.Ceil(cy + reach));
            float rot = st.Rot;
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                float dx = x + 0.5f - cx, dy = y + 0.5f - cy;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float b = Dither(x, y);
                float mdx = x + 0.5f - mx, mdy = y + 0.5f - my;
                float dm = Mathf.Sqrt(mdx * mdx + mdy * mdy);
                bool has = false;
                Color32 col = default;
                if (st.MoonOn && dm < rm)
                {
                    // 月の円板の中。空では黒を描けないので、光っている縁だけ (皆既に近いとき)。札の絵は黒く塗る
                    if (st.MoonSolid)
                    {
                        has = true;
                        col = new Color32(6, 9, 13, 255);
                        if (dm > rm - 1.1f) col = st.Cor > 0.25f ? EclipseFxDefs.MoonLit : new Color32(30, 22, 12, 255);
                    }
                    else if (dm > rm - 1.1f && st.Cor > 0.25f) { has = true; col = EclipseFxDefs.MoonLit; }
                }
                else if (r < rs)
                {
                    if (st.SunA > b)
                    {
                        float q = r / rs + (b - 0.5f) * 0.16f;
                        has = true;
                        col = q < 0.5f ? EclipseFxDefs.SunWhite : q < 0.82f ? EclipseFxDefs.SunYellow : EclipseFxDefs.SunOrange;
                    }
                }
                else if (st.Cor > 0.01f && r < rc)
                {
                    // コロナ: 角度ごとに長さがちがう筋 (7 本と 11 本の重なり) を、外へ行くほど薄く
                    float ang = Mathf.Atan2(dy, dx);
                    float s1 = Mathf.Sin(ang * 7f + rot) * 0.5f + 0.5f, s2 = Mathf.Sin(ang * 11f - rot * 1.3f + 1.7f) * 0.5f + 0.5f;
                    float streak = Mathf.Pow(s1 * 0.6f + s2 * 0.4f, 1.6f);
                    float u = (r - rm) / (rc - rm);
                    float f = 1f - u / (0.55f + 0.75f * streak);
                    if (f > 0f)
                    {
                        float inten = f * f * st.Cor * (1f + 0.06f * st.Pulse);
                        if (inten > b)
                        {
                            has = true;
                            col = inten > 0.72f ? EclipseFxDefs.CoronaWhite : inten > 0.45f ? EclipseFxDefs.CoronaGold : inten > 0.22f ? EclipseFxDefs.CoronaAmber : EclipseFxDefs.CoronaBrown;
                        }
                    }
                }
                if (!has && st.SunA > 0.02f && vis > 0.02f && r >= rs)
                {
                    // 太陽のまわりの暗い琥珀のふち (月がはなれているあいだだけ)
                    float u2 = (r - rs) / (0.75f * rs);
                    if (u2 < 1f)
                    {
                        float i2 = 0.38f * (1f - u2) * (1f - u2) * st.SunA * vis;
                        if (i2 > b) { has = true; col = EclipseFxDefs.CoronaDark; }
                    }
                }
                if (has) px[(h - 1 - y) * w + x] = col;
            }
            if (st.Ring > 0.02f) DrawRing(px, w, h, cx + Mathf.Cos(st.RingAng) * rm, cy + Mathf.Sin(st.RingAng) * rm, st.Ring);
        }

        /// <summary>ダイヤモンドリング: 月のふちの 1 点が白く光り、十字の筋がのびる (ring 0〜1 で筋の長さが変わる)。(bx, by) は配列の中のドット座標。</summary>
        public static void DrawRing(Color32[] px, int w, int h, float bx, float by, float ring)
        {
            int ln = Mathf.RoundToInt(2f + 7f * ring), ix = Mathf.RoundToInt(bx), iy = Mathf.RoundToInt(by);
            for (int k = -ln; k <= ln; k++)
            {
                var c = k == 0 ? EclipseFxDefs.SunWhite : EclipseFxDefs.CoronaWhite;
                Put(px, w, h, ix + k, iy, c);
                Put(px, w, h, ix, iy + k, c);
            }
            var white = EclipseFxDefs.SunWhite;
            Put(px, w, h, ix + 1, iy + 1, white); Put(px, w, h, ix - 1, iy - 1, white);
            Put(px, w, h, ix + 1, iy - 1, white); Put(px, w, h, ix - 1, iy + 1, white);
        }

        /// <summary>
        /// 太陽の絵 (円板と、月に隠れていない部分と、まわりの暗い琥珀のふち)。月がずれるたびに描き直す小さな絵 (142×142 ドット)。
        /// 太陽の中心は配列のまんなか。コロナは含めない (コロナは <see cref="FillCoronaFrame"/> の 16 枚)。
        /// </summary>
        public static void FillSun(Color32[] px, int n, float off, float sunA)
        {
            Clear(px);
            var st = new State { Off = off, SunA = sunA, Cor = 0f, CScale = 1f, MoonOn = true };
            DrawEclipse(px, n, n, n * 0.5f, n * 0.5f, EclipseFxDefs.SunRadius, 0f, st);
        }

        /// <summary>
        /// コロナの 1 フレーム (frame 0〜15。脈 cos(2π·frame/16))。月は太陽の真上 (皆既) で、月のふちの光る輪もここに含める。
        /// 筋は回さない (回すと周期の頭と終わりがつながらない)。
        /// </summary>
        public static void FillCoronaFrame(Color32[] px, int n, int frame)
        {
            Clear(px);
            float pulse = Mathf.Cos(2f * Mathf.PI * frame / EclipseFxDefs.PulseFrames);
            var st = new State { Off = 0f, SunA = 1f, Cor = 1f, CScale = 1f, Pulse = pulse, Rot = 0f, MoonOn = true };
            DrawEclipse(px, n, n, n * 0.5f, n * 0.5f, EclipseFxDefs.SunRadius, EclipseFxDefs.CoronaOuter, st);
        }

        /// <summary>月の黒い円板 (不透明に近い黒。影の層に置く)。</summary>
        public static void FillMoon(Color32[] px, int n)
        {
            Clear(px);
            float c = n * 0.5f, rm = EclipseFxDefs.SunRadius * EclipseFxDefs.MoonScale;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - c, dy = y + 0.5f - c;
                if (dx * dx + dy * dy < rm * rm) px[y * n + x] = EclipseFxDefs.MoonDisc;
            }
        }

        /// <summary>ダイヤモンドリングの十字 (21×21 ドット。中心は (10,10))。ring 0〜1。</summary>
        public static void FillRing(Color32[] px, int n, float ring)
        {
            Clear(px);
            if (ring > 0.02f) DrawRing(px, n, n, n / 2, n / 2, ring);
        }

        /// <summary>
        /// 札の日食の小さな絵 (74×31 ドット): 暗い下地に、上ほど濃いティールの網点・星・欠けていく太陽。
        /// time は星のまたたきの時刻 (動きを減らすときは止める)。
        /// </summary>
        public static void FillBannerArt(Color32[] px, int w, int h, State st, float time, bool reduced)
        {
            var bg = new Color32(5, 9, 12, 255);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dd = 0.22f * (1f - (float)y / h);
                if (dd > Dither(x, y)) px[(h - 1 - y) * w + x] = Blend(bg, new Color32(70, 214, 200, 255), 0.16f);
            }
            for (int i = 0; i < 14; i++)
            {
                int sx = 2 + (int)Mathf.Floor(Hash(i, 31f) * 70f), sy = 1 + (int)Mathf.Floor(Hash(i, 32f) * 28f);
                if (Mathf.Abs(sx - 37) < 14 && Mathf.Abs(sy - 15) < 14) continue;
                float tw = reduced ? 0.7f : 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(time * (1.2f + Hash(i, 33f) * 2f) + Hash(i, 34f) * 9f));
                Put(px, w, h, sx, sy, Blend(bg, new Color32(232, 243, 241, 255), tw * 0.8f));
            }
            DrawEclipse(px, w, h, 37f, 15.5f, EclipseFxDefs.ArtRadius, EclipseFxDefs.ArtCorona, st);
        }

        private static Color32 Blend(Color32 a, Color32 b, float t)
            => new Color32((byte)Mathf.RoundToInt(a.r + (b.r - a.r) * t), (byte)Mathf.RoundToInt(a.g + (b.g - a.g) * t), (byte)Mathf.RoundToInt(a.b + (b.b - a.b) * t), 255);

        /// <summary>横にのびる光の筋 (32×1。まんなかが濃く、両はしが 0)。ダイヤモンドリングの筋・光条の下地。</summary>
        public static void FillStreak(Color32[] px, int n)
        {
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n * 2f - 1f;
                byte a = (byte)Mathf.RoundToInt(255f * (1f - Mathf.Abs(u)));
                px[x] = new Color32(255, 255, 255, a);
            }
        }

        /// <summary>光条 (三角形。左の根もとが太く濃く、右の先が細く 0。w×h)。</summary>
        public static void FillRay(Color32[] px, int w, int h)
        {
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float xn = (x + 0.5f) / w, yn = Mathf.Abs((y + 0.5f) / h * 2f - 1f);
                float edge = 1f - xn;                 // 先ほど細い
                float a = Clamp01((edge - yn) / 0.12f) * edge;
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
            }
        }

        /// <summary>左下の角から差す影の三角 (半影。n×n。濃さは角が最大で、斜めに薄くなる)。</summary>
        public static void FillPenumbra(Color32[] px, int n)
        {
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float u = (x + 0.5f) / n, v = (y + 0.5f) / n; // 左下が (0,0)
                float a = u + v <= 1f ? Clamp01(1f - (u + v) / 1.4f) : 0f;
                px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
            }
        }
    }
}

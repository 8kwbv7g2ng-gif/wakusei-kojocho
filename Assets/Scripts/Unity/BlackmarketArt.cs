using System.Collections.Generic;
using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 闇市の専用演出の数値 (Issue #271。仕様 Tools/design-mock-blackmarket-fx/spec.md。数値はモックの仮置きのまま)。
    /// 秒は場面の始まりから。px は 1920×1080 の基準の大きさ。
    /// </summary>
    internal static class BlackmarketFxDefs
    {
        // ---- 色 (spec「色と形」。演出の赤は #FF6B5E、青緑は #46D6C8。オレンジは「押すもの」用なので使わない) ----
        public static readonly Color32 Red = new Color32(255, 107, 94, 255);
        public static readonly Color32 Teal = new Color32(70, 214, 200, 255);
        public static readonly Color32 RedSoft = new Color32(255, 143, 132, 255); // 札・効果行の文字と縁 (SlowRed)
        public static readonly Color32 Text = new Color32(232, 243, 241, 255);
        // ドット絵の地・線の色 (spec: 「赤・青緑・暗い地・線の色の濃淡だけ」)
        public static readonly Color32 Ink = new Color32(4, 9, 12, 255);
        public static readonly Color32 Dark = new Color32(10, 26, 34, 255);
        public static readonly Color32 Line = new Color32(30, 72, 80, 255);
        public static readonly Color32 Gray = new Color32(155, 182, 180, 255);

        // ---- 時刻 (BlackmarketBeat と同じ。前兆の頭からの秒) ----
        public const float Notice = 24f;
        public const float SignAt = 0.5f, SignCornerAt = 0.9f;     // 札が出る・札の四隅の赤い角
        public const float EntranceFlash = 0.22f, EntranceFlashSeconds = 0.7f;
        public const float EntranceBracketSeconds = 1.1f, EntranceScanSeconds = 0.8f;
        public const float EdgeInSeconds = 0.5f, AwaySeconds = 0.6f;
        public const float CoatHalf = 0.55f, CoatOpen = 0.75f;    // コートが少し開く・全開 (前ぶれの割合)

        // ---- 商人・木箱 (ドット絵を整数倍に拡大。倍率 = 1.6 + 4.9 × 近さ) ----
        public const int DealerW = 64, DealerH = 80, CrateW = 16, CrateH = 12, ItemSize = 28;
        public const float ScaleFrom = 1.6f, ScaleRange = 4.9f;
        public const float DealerAlphaFrom = 0.42f, DealerAlphaRange = 0.40f;
        public const int SparkCount = 28; // 粒の上限 (60) に数えるのは火の粉だけ (決定 4)

        // ---- 縁の暗がり (近さ p で 0 → 1) ----
        public const float EdgeW0 = 170f, EdgeW1 = 320f, EdgeBottom0 = 110f, EdgeBottom1 = 160f;
        public const float EdgeA0 = 0.16f, EdgeA1 = 0.40f, TapeW0 = 12f, TapeW1 = 24f;
        public const float ToneFrom = 0.06f, ToneTo = 0.16f, ToneOmenFrom = 0.04f, ToneOmenTo = 0.08f;
        public const float FlickerDark = 0.38f, FlickerSeconds = 0.09f, PulseTone = 0.035f;

        // ---- 札・工程の角 ----
        public const float SignW = 860f, SignH = 290f, SignArm = 40f, SignThick = 4f;
        public const float HostArm = 44f, HostThick = 4f, HostOuterArm = 32f, HostOuterThick = 3f, HostOuterGap = 10f;
        public const float HostPulseSeconds = 2.4f;
        public const float ScanEvery = 5f, ScanSeconds = 1.2f;
        public const int HostSparksRed = 8, HostSparksTeal1 = 7, HostSparksTeal2 = 10;

        // ---- 据え付け (店を出たとき) ----
        public const float ThrowGap = 0.12f;       // 品 1 つごとのずらし
        public const float FlyFrom = 0.15f, HitAt = 0.9f;
        public const float FlipAfterHit = 0.55f;  // 当たってから反転まで (0.9 → 1.45)
        public const float FlipRedOut = 0.25f, FlipTealDelay = 0.2f, FlipTealIn = 0.3f;
        public const float EdgeOutFrom = 0.2f, EdgeOutSeconds = 0.6f;
        public const float HitFlash = 0.22f, HitFlashSeconds = 0.35f, HitRingSeconds = 0.7f, HitShardSeconds = 0.5f;
        public const float TealFlash = 0.16f;
        public const float InstallTone = 0.10f, InstallToneSeconds = 0.8f;

        // ---- 止まる (⑧⑨) ----
        public const float StopDim = 0.42f, StopTape = 36f, StopFlowPxPerSec = 24f;
        public const float StopWindow = 10f;

        // ---- 札の置き場所 (工程の枠の中。ステータスの札・チップとかぶらない行) ----
        public const float TagX = 176f, TagY = 44f, TagW = 176f, TagH = 36f;
    }

    /// <summary>
    /// 闇市のドット絵・勾配・規制線の絵 (spec「絵の考え方」。モック index.html の dealerSpr・crate・itemSpr・shopArt の移し)。
    /// 小さな絵を実行時に作り、点で拡大する (にじませない)。色は <see cref="BlackmarketFxDefs"/> のものだけ。
    /// </summary>
    internal static class BlackmarketArt
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static Texture2D _hazardTex;

        private sealed class Canvas32
        {
            public readonly int W, H;
            private readonly float[] _r, _g, _b, _a;
            public Canvas32(int w, int h) { W = w; H = h; _r = new float[w * h]; _g = new float[w * h]; _b = new float[w * h]; _a = new float[w * h]; }

            /// <summary>四角を重ねる (アルファ合成。座標は左上から)。</summary>
            public void Px(float x, float y, float w, float h, Color32 c, float a = 1f)
            {
                int x0 = Mathf.Max(0, Mathf.RoundToInt(x)), y0 = Mathf.Max(0, Mathf.RoundToInt(y));
                int x1 = Mathf.Min(W, Mathf.RoundToInt(x + w)), y1 = Mathf.Min(H, Mathf.RoundToInt(y + h));
                if (w > 0 && x1 <= x0 && x0 < W) x1 = x0 + 1;
                if (h > 0 && y1 <= y0 && y0 < H) y1 = y0 + 1;
                for (int yy = y0; yy < y1 && yy < H; yy++)
                    for (int xx = x0; xx < x1 && xx < W; xx++)
                    {
                        int i = yy * W + xx;
                        float oa = _a[i], na = a + oa * (1 - a);
                        if (na <= 0) continue;
                        _r[i] = (c.r / 255f * a + _r[i] * oa * (1 - a)) / na;
                        _g[i] = (c.g / 255f * a + _g[i] * oa * (1 - a)) / na;
                        _b[i] = (c.b / 255f * a + _b[i] * oa * (1 - a)) / na;
                        _a[i] = na;
                    }
            }

            public Sprite ToSprite(string name)
            {
                var px = new Color32[W * H];
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * W + x, o = (H - 1 - y) * W + x; // Texture2D は左下が原点
                        px[o] = new Color32((byte)Mathf.RoundToInt(_r[i] * 255), (byte)Mathf.RoundToInt(_g[i] * 255), (byte)Mathf.RoundToInt(_b[i] * 255), (byte)Mathf.RoundToInt(_a[i] * 255));
                    }
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
                tex.SetPixels32(px);
                tex.Apply(false, true);
                return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        private static int Round(double v) => (int)System.Math.Floor(v + 0.5); // JavaScript の Math.round と同じ (.5 は上へ)

        /// <summary>フードの商人 64×80。open: 0 閉じている / 1 少し開く / 2 コートの中の品が見える。</summary>
        public static Sprite Dealer(int open)
        {
            string key = "dealer" + open;
            if (Cache.TryGetValue(key, out var hit)) return hit;
            var c = new Canvas32(BlackmarketFxDefs.DealerW, BlackmarketFxDefs.DealerH);
            DrawDealer(c, open);
            return Cache[key] = c.ToSprite(key);
        }

        private static void DrawDealer(Canvas32 g, int open)
        {
            var D = BlackmarketFxDefs.Dark; var K = BlackmarketFxDefs.Ink; var L = BlackmarketFxDefs.Line;
            for (int y = 26; y < 80; y++)
            {
                double hw = y < 38 ? 13 + (y - 26) * 1.25 : 28 + (y - 38) * .05;
                hw = System.Math.Min(hw, 30);
                int x0 = Round(32 - hw), x1 = Round(32 + hw);
                g.Px(x0, y, x1 - x0, 1, D); g.Px(x0, y, 2, 1, L); g.Px(x1 - 2, y, 2, 1, L);
            }
            foreach (int xx in new[] { 14, 20, 44, 50 }) g.Px(xx, 46, 1, 34, K, .55f);
            for (int x = 18; x < 46; x++) g.Px(x, 31 + Round(System.Math.Abs(x - 32) * .45), 1, 1, L);
            for (int y = 2; y < 44; y++)
            {
                double dy = (y - 22) / 20.0;
                if (System.Math.Abs(dy) > 1) continue;
                int hw = Round(16 * System.Math.Sqrt(1 - dy * dy));
                if (y > 30) hw = System.Math.Max(hw, Round(16 + (y - 30) * .9));
                g.Px(32 - hw, y, hw * 2, 1, D); g.Px(32 - hw, y, 2, 1, L); g.Px(32 + hw - 2, y, 2, 1, L);
            }
            g.Px(24, 2, 16, 1, L); g.Px(20, 3, 24, 1, L, .7f);
            for (int y = 10; y < 38; y++)
            {
                double fy = (y - 24) / 14.0;
                if (System.Math.Abs(fy) > 1) continue;
                int hw = Round(10 * System.Math.Sqrt(1 - fy * fy));
                g.Px(32 - hw, y, hw * 2, 1, K);
            }
            g.Px(24, 33, 16, 3, K);
            if (open <= 0) return;
            float amount = open >= 2 ? 1f : 0.5f;
            for (int y = 44; y < 80; y++)
            {
                int op = Round(amount * (3 + (y - 44) * .24));
                g.Px(32 - op, y, op * 2, 1, K); g.Px(32 - op - 1, y, 1, 1, L); g.Px(32 + op, y, 1, 1, L);
            }
            if (open < 2) return;
            int[][] rows = { new[] { 54, 2 }, new[] { 62, 3 }, new[] { 70, 4 }, new[] { 77, 5 } };
            for (int ri = 0; ri < rows.Length; ri++)
                for (int i = -rows[ri][1]; i < rows[ri][1]; i++)
                {
                    int xx = 32 + i * 4 + 1;
                    var col = ((i + ri) & 1) != 0 ? BlackmarketFxDefs.Red : BlackmarketFxDefs.Teal;
                    g.Px(xx, rows[ri][0], 3, 4, col, .8f); g.Px(xx, rows[ri][0], 3, 1, BlackmarketFxDefs.Text, .55f);
                }
            for (int y = 46; y < 80; y += 4) g.Px(31, y, 2, 1, L, .7f);
        }

        /// <summary>木箱 16×12 (電球は動くので含めない)。</summary>
        public static Sprite Crate()
        {
            if (Cache.TryGetValue("crate", out var hit)) return hit;
            var g = new Canvas32(BlackmarketFxDefs.CrateW, BlackmarketFxDefs.CrateH);
            var D = BlackmarketFxDefs.Dark; var K = BlackmarketFxDefs.Ink; var L = BlackmarketFxDefs.Line;
            g.Px(0, 0, 16, 12, D, .95f); g.Px(0, 0, 16, 1, L); g.Px(0, 0, 1, 12, L, .8f); g.Px(15, 0, 1, 12, L, .8f); g.Px(0, 11, 16, 1, K);
            for (int i = 1; i < 4; i++) g.Px(i * 4, 1, 1, 10, L, .45f);
            g.Px(0, 4, 16, 1, BlackmarketFxDefs.Red, .55f); g.Px(0, 7, 16, 1, K, .6f);
            g.Px(1, 1, 1, 1, BlackmarketFxDefs.Gray, .6f); g.Px(14, 1, 1, 1, BlackmarketFxDefs.Gray, .6f);
            return Cache["crate"] = g.ToSprite("crate");
        }

        /// <summary>品物のドット絵 28×28。困りものの設備なので、さびと赤の傷を入れる。モックにある 4 つ以外は、困りごとごとの印を入れた箱。</summary>
        public static Sprite Item(string id)
        {
            string key = "item" + id;
            if (Cache.TryGetValue(key, out var hit)) return hit;
            var g = new Canvas32(BlackmarketFxDefs.ItemSize, BlackmarketFxDefs.ItemSize);
            var D = BlackmarketFxDefs.Dark; var K = BlackmarketFxDefs.Ink; var L = BlackmarketFxDefs.Line; var G = BlackmarketFxDefs.Gray;
            var R = BlackmarketFxDefs.Red; var RS = BlackmarketFxDefs.RedSoft; var T = BlackmarketFxDefs.Teal;
            void Rust(int seed, int n) { for (int i = 0; i < n; i++) g.Px((seed * 7 + i * 13) % 24 + 2, (seed * 11 + i * 5) % 22 + 3, 1, 1, R, .7f); }
            switch (id)
            {
                case "bm_crane":
                    g.Px(5, 24, 16, 3, D); g.Px(5, 24, 16, 1, L); g.Px(11, 7, 3, 17, G); g.Px(11, 7, 1, 17, L);
                    g.Px(3, 4, 23, 3, G); g.Px(3, 4, 23, 1, L); g.Px(3, 6, 23, 1, K, .6f);
                    for (int i = 0; i < 8; i++) { g.Px(12 + i, 8 + i, 1, 1, L); g.Px(14 - i, 8 + i, 1, 1, L, .7f); }
                    g.Px(2, 7, 5, 5, D); g.Px(2, 7, 5, 1, L); g.Px(3, 9, 3, 1, R, .7f);
                    g.Px(22, 7, 1, 8, L); g.Px(20, 15, 5, 2, R, .85f); g.Px(20, 17, 2, 3, R, .85f); g.Px(23, 17, 2, 2, R, .85f); Rust(3, 9);
                    break;
                case "bm_fan":
                    for (int y = 0; y < 28; y++)
                        for (int x = 0; x < 28; x++)
                        {
                            double d = System.Math.Sqrt((x - 13.5) * (x - 13.5) + (y - 13.5) * (y - 13.5));
                            if (d < 12.5 && d > 10.2) g.Px(x, y, 1, 1, d < 11 ? G : L);
                        }
                    for (int b = 0; b < 4; b++)
                        for (int r = 2; r < 10; r++)
                        {
                            double an = b * 1.5708 + r * .11;
                            g.Px(Round(13.5 + System.Math.Cos(an) * r), Round(13.5 + System.Math.Sin(an) * r), 2, 2, r > 5 ? G : L, .85f);
                        }
                    g.Px(12, 12, 4, 4, D); g.Px(13, 13, 2, 2, RS);
                    for (int i = 0; i < 5; i++) g.Px(14 + Round(System.Math.Cos(i * 1.3) * (3 + i)), 14 + Round(System.Math.Sin(i * 1.3) * (3 + i)), 1, 1, T, .9f);
                    Rust(5, 6);
                    break;
                case "bm_press":
                    g.Px(3, 2, 22, 4, G); g.Px(3, 2, 22, 1, L); g.Px(3, 5, 22, 1, K, .6f);
                    g.Px(12, 6, 4, 7, L); g.Px(12, 6, 1, 7, G, .9f);
                    g.Px(5, 13, 18, 7, D); g.Px(5, 13, 18, 1, L); g.Px(5, 19, 18, 1, K);
                    for (int i = 0; i < 9; i++) g.Px(6 + i * 2, 14 + (i & 1), 1, 4, R, .75f);
                    g.Px(3, 22, 22, 5, G, .9f); g.Px(3, 22, 22, 1, L); g.Px(3, 26, 22, 1, K);
                    g.Px(5, 3, 1, 1, K); g.Px(22, 3, 1, 1, K); g.Px(6, 23, 1, 1, K); g.Px(21, 23, 1, 1, K); Rust(7, 8);
                    break;
                case "bm_drill":
                    g.Px(8, 1, 12, 6, D); g.Px(8, 1, 12, 1, L); g.Px(8, 6, 12, 1, K); g.Px(10, 3, 2, 2, RS); g.Px(14, 3, 4, 1, G);
                    for (int y = 7; y < 27; y++)
                    {
                        int hw = Round(7 * (1 - (y - 7) / 21.0));
                        for (int x = -hw; x <= hw; x++) { bool band = ((x + (y >> 1)) & 3) < 2; g.Px(14 + x, y, 1, 1, band ? G : D, band ? .8f : 1f); }
                        g.Px(14 - hw, y, 1, 1, L); g.Px(14 + hw, y, 1, 1, L);
                    }
                    g.Px(13, 26, 2, 2, RS); g.Px(9, 25, 1, 1, R); g.Px(19, 24, 1, 1, R); g.Px(6, 22, 1, 1, R, .8f); g.Px(22, 21, 1, 1, R, .8f); Rust(9, 6);
                    break;
                default:
                    // 箱 + 困りごとごとの印 (モックにない 4 品: くじ引き炉・呪いの羅針盤・借金の金庫・封印の箱)
                    g.Px(3, 6, 22, 20, D); g.Px(3, 6, 22, 1, L); g.Px(3, 6, 1, 20, L, .8f); g.Px(24, 6, 1, 20, L, .8f); g.Px(3, 25, 22, 1, K);
                    g.Px(3, 11, 22, 1, R, .55f); g.Px(3, 20, 22, 1, K, .6f);
                    int mark = System.Math.Abs(id.GetHashCode()) % 4;
                    if (mark == 0) { g.Px(11, 13, 6, 6, G, .9f); g.Px(13, 15, 2, 2, K); }
                    else if (mark == 1) { for (int i = 0; i < 7; i++) { g.Px(10 + i, 13 + i, 1, 1, RS); g.Px(16 - i, 13 + i, 1, 1, RS); } }
                    else if (mark == 2) { g.Px(9, 14, 10, 5, G, .85f); g.Px(12, 12, 4, 2, L); }
                    else { g.Px(9, 14, 10, 2, T, .8f); g.Px(9, 17, 10, 2, R, .8f); }
                    Rust(id.Length, 8);
                    break;
            }
            return Cache[key] = g.ToSprite(key);
        }

        /// <summary>
        /// 店の背景 (裏路地)。波板の壁・上下の赤のハザード帯・吊りの裸電球 2 つ・外套を広げた商人の肩。ドット 1 つ = 4px (w4 × h4 の小さな絵)。
        /// 吊り電球のちらつきは動くので含めない (灯だけ別に重ねる)。
        /// </summary>
        public static Sprite ShopBackdrop(int cols, int rows)
        {
            string key = $"shop{cols}x{rows}";
            if (Cache.TryGetValue(key, out var hit)) return hit;
            var g = new Canvas32(cols, rows);
            var K = BlackmarketFxDefs.Ink; var L = BlackmarketFxDefs.Line; var G = BlackmarketFxDefs.Gray; var R = BlackmarketFxDefs.Red; var RS = BlackmarketFxDefs.RedSoft;
            g.Px(0, 0, cols, rows, new Color32(6, 18, 24, 255), .98f);
            for (int x = 0; x < cols; x += 6) { g.Px(x, 0, 1, rows, L, .38f); g.Px(x + 1, 0, 1, rows, K, .5f); } // 波板の縦の筋
            for (int y = rows / 4; y < rows; y += rows / 4) { g.Px(0, y, cols, 1, L, .55f); for (int x = 4; x < cols; x += 24) g.Px(x, y + 2, 1, 1, G, .35f); } // 横のリブとリベット
            // 背後の外套: 左右へ広がり、商人の顔と肩
            int cx = cols / 2;
            for (int x = 10; x < cols - 10; x++) { int ey = rows / 5 + Round(System.Math.Abs(x - cx) * .035 * .25) ; g.Px(x, ey + 10, 1, rows / 3, K, .9f); g.Px(x, ey + 10, 1, 1, L, .7f); }
            // 上下のハザード帯
            foreach (int[] z in new[] { new[] { 0, 3 }, new[] { rows - 3, 3 } })
            {
                g.Px(0, z[0], cols, z[1], K, .85f);
                for (int x = -6; x < cols; x += 6) for (int r = 0; r < z[1]; r++) g.Px(x + r, z[0] + r, 3, 1, R, .6f);
            }
            // 吊りの電球 (灯の消えた形。赤い光の円すいは動く部分で重ねる)
            foreach (float fx in new[] { 0.247f, 0.753f })
            {
                int bx = Round(cols * fx);
                g.Px(bx, 3, 1, 14, L, .9f); g.Px(bx - 2, 17, 4, 2, G, .8f); g.Px(bx - 2, 19, 4, 4, RS, .95f);
            }
            return Cache[key] = g.ToSprite(key);
        }

        private static Sprite Gradient(string key, bool horizontal)
        {
            if (Cache.TryGetValue(key, out var hit)) return hit;
            int n = 64;
            var tex = new Texture2D(horizontal ? n : 1, horizontal ? 1 : n, TextureFormat.RGBA32, false)
            { name = key, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < n; i++)
            {
                float a = i / (n - 1f);
                // 横: 左 0 → 右 1。縦: 上 0 → 下 1 (Texture2D は下が原点なので反転)
                var col = new Color(1, 1, 1, a);
                if (horizontal) tex.SetPixel(i, 0, col); else tex.SetPixel(0, n - 1 - i, col);
            }
            tex.Apply(false, true);
            return Cache[key] = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        /// <summary>左が透明 → 右が不透明の勾配 (向きを変えるときは scale.x = -1)。</summary>
        public static Sprite GradH() => Gradient("gradH", true);
        /// <summary>上が透明 → 下が不透明の勾配 (scale.y = -1 で逆)。</summary>
        public static Sprite GradV() => Gradient("gradV", false);

        /// <summary>規制線の斜めのしま (周期 24px。黒 0.5・赤 0.62 の 2 色。点で拡大せず、繰り返しで貼る)。</summary>
        public static Texture2D HazardTexture()
        {
            if (_hazardTex != null) return _hazardTex;
            const int P = 24;
            var px = new Color32[P * P];
            for (int y = 0; y < P; y++)
                for (int x = 0; x < P; x++)
                {
                    bool red = ((x + y) % P) < P / 2; // 画面では右上がりのしま (y が下向きなので x + y 一定の線)
                    var c = red ? new Color32(255, 107, 94, (byte)(0.62f * 255)) : new Color32(0, 0, 0, (byte)(0.5f * 255));
                    px[(P - 1 - y) * P + x] = c;
                }
            _hazardTex = new Texture2D(P, P, TextureFormat.RGBA32, false) { name = "bmHazard", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Repeat };
            _hazardTex.SetPixels32(px);
            _hazardTex.Apply(false, true);
            return _hazardTex;
        }
    }
}

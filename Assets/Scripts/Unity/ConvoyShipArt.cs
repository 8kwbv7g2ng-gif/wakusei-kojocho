using System;
using System.Collections.Generic;
using UnityEngine;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 商船団の船のドット絵 (Issue #266)。Claude Design のモック Tools/design-mock-event-fx/index.html の freighter / tanker / pilot
    /// (第 3 版。1 ドット = 1px・設計図の座標を 3 倍に細かくしたもの) の描き方をそのまま C# に移した。
    /// Texture2D に 1 回だけ描いて (輪郭・8 段の陰・継ぎ目とリベット・手すり・窓の縁・クレーン・タンカーの円筒のつや・3 段の艦橋とレーダー皿)、
    /// Image で動かす (最近傍で拡大しない = 表示サイズは絵の大きさのまま)。窓の灯りは別の絵 (Lights) に焼き、色と濃さは Image.color で変える。
    /// 色は UiSkin (ConsoleSkin) の色だけ。四捨五入は JS の Math.round (0.5 は上へ) に合わせて、モックと 1 ドットもずれないようにした。
    /// </summary>
    public static class ConvoyShipArt
    {
        /// <summary>設計図の 1 単位を何ドットにするか (モックの SC)。</summary>
        public const int Scale = 3;

        /// <summary>1 隻ぶんの絵と、動かすのに要る点 (すべて絵の中のドット座標。左上が原点・下向き +y)。</summary>
        public sealed class Ship
        {
            public Sprite Body, Lights;
            public int W, H;
            /// <summary>甲板の高さ (設計図の y)。荷の粒が昇り始める高さに使う。</summary>
            public double Top;
            public int BeaconX, BeaconY;
            public readonly List<Vector2Int> Engines = new List<Vector2Int>();
            /// <summary>先頭の灯りの色 (true = 白、false = ティール)。</summary>
            public bool WhiteBeacon;
            /// <summary>窓を白で灯す (旗艦)。</summary>
            public bool WhiteWindows;
        }

        private static Ship[] s_fleet;

        /// <summary>船団 6 隻 (先頭から: 水先の小船・貨物船・旗艦 (大きな貨物船)・タンカー・貨物船・しんがりの小船)。最初の 1 回だけ描く。</summary>
        public static Ship[] Fleet()
        {
            if (s_fleet != null && s_fleet.Length > 0 && s_fleet[0].Body != null) return s_fleet;
            var pk = Palette.Make();
            s_fleet = new[]
            {
                Pilot(pk, 56, pk.Teal, true, false),
                Freighter(pk, 96, false, pk.TealD, 31, false, false),
                Freighter(pk, 128, true, pk.Blue, 7, true, true),
                Tanker(pk, 104, pk.Blue, false),
                Freighter(pk, 96, false, pk.Purp, 53, false, false),
                Pilot(pk, 52, pk.TealD, true, false),
            };
            return s_fleet;
        }

        // ================= パレット (モックの PK。UiSkin の色) =================

        private struct Rgb
        {
            public int R, G, B;
            public Rgb(int r, int g, int b) { R = r; G = g; B = b; }
            public static Rgb Of(Color c) => new Rgb(Mathf.RoundToInt(c.r * 255f), Mathf.RoundToInt(c.g * 255f), Mathf.RoundToInt(c.b * 255f));
            public Color32 C32 => new Color32((byte)Clamp(R), (byte)Clamp(G), (byte)Clamp(B), 255);
            private static int Clamp(int v) => v < 0 ? 0 : v > 255 ? 255 : v;
        }

        private sealed class Palette
        {
            public Rgb Sub, Gry, Dim, Line, Teal, TealD, TealF, Cell, Blue, Purp;
            public Rgb[] HullRamp;
            public Rgb Outline;

            public static Palette Make()
            {
                var p = new Palette
                {
                    Sub = Rgb.Of(S.Sub), Gry = Rgb.Of(S.Level(1).Frame), Dim = Rgb.Of(S.Dim), Line = Rgb.Of(S.Line),
                    Teal = Rgb.Of(S.Teal), TealD = Rgb.Of(S.TealDeep), TealF = Rgb.Of(S.TealFill), Cell = Rgb.Of(S.Cell),
                    Blue = Rgb.Of(S.Level(2).Frame), Purp = Rgb.Of(S.Level(3).Frame),
                };
                p.HullRamp = new[] { Lighten(p.Sub, .25), p.Sub, p.Sub, p.Gry, p.Gry, p.Dim, p.Dim, Shade(p.Dim, .78), Shade(p.Dim, .6), Shade(p.Line, 1.05) };
                p.Outline = Shade(p.Line, .5);
                return p;
            }
        }

        /// <summary>JS の Math.round (0.5 は上へ)。</summary>
        private static int Rnd(double v) => (int)Math.Floor(v + 0.5);

        private static Rgb Shade(Rgb c, double k) => new Rgb(Rnd(c.R * k), Rnd(c.G * k), Rnd(c.B * k));
        private static Rgb Lighten(Rgb c, double k) => new Rgb(Rnd(c.R + (255 - c.R) * k), Rnd(c.G + (255 - c.G) * k), Rnd(c.B + (255 - c.B) * k));

        /// <summary>モックの rng (mulberry32)。同じ種で同じ並びになる (荷の箱の色・高さ・ラベル)。</summary>
        private sealed class Rng
        {
            private uint _a;
            public Rng(int seed) { _a = unchecked((uint)seed); }
            public double Next()
            {
                unchecked
                {
                    _a += 0x6D2B79F5u;
                    uint t = (_a ^ (_a >> 15)) * (1u | _a);
                    t = (t + (t ^ (t >> 7)) * (61u | t)) ^ t;
                    return (t ^ (t >> 14)) / 4294967296.0;
                }
            }
        }

        // ================= 小さな描画板 (モックの canvas の fillRect と多角形ぬり) =================

        private sealed class Sheet
        {
            public readonly int W, H;
            public readonly Color32[] Px;
            public readonly List<RectInt> Windows = new List<RectInt>();
            public readonly Ship Out = new Ship();

            public Sheet(double w, double h)
            {
                W = (int)Math.Ceiling(w * Scale);
                H = (int)Math.Ceiling(h * Scale);
                Px = new Color32[W * H];
                Out.W = W;
                Out.H = H;
            }

            private void Dot(int x, int y, Color32 c)
            {
                if (x < 0 || y < 0 || x >= W || y >= H) return;
                Px[y * W + x] = c;
            }

            /// <summary>四角のぬり。設計図の座標 (Scale 倍する)。四捨五入は左端と右端で行い、隣どうしにすき間もはみ出しも出ない。</summary>
            public void Rf(double x, double y, double w, double h, Rgb col)
            {
                int x0 = Rnd(x * Scale), y0 = Rnd(y * Scale), x1 = Rnd((x + w) * Scale), y1 = Rnd((y + h) * Scale);
                int ww = Math.Max(1, x1 - x0), hh = Math.Max(1, y1 - y0);
                var c = col.C32;
                for (int yy = y0; yy < y0 + hh; yy++)
                for (int xx = x0; xx < x0 + ww; xx++) Dot(xx, yy, c);
            }

            public void Win(double x, double y, double w, double h)
                => Windows.Add(new RectInt(Rnd(x * Scale), Rnd(y * Scale), Math.Max(1, Rnd(w * Scale)), Math.Max(1, Rnd(h * Scale))));

            public void Beacon(double x, double y) { Out.BeaconX = Rnd(x * Scale); Out.BeaconY = Rnd(y * Scale); }
            public void Engine(double x, double y) => Out.Engines.Add(new Vector2Int(Rnd(x * Scale), Rnd(y * Scale)));

            private static bool Inside(double[,] p, double x, double y)
            {
                bool o = false;
                int n = p.GetLength(0);
                for (int i = 0, j = n - 1; i < n; j = i++)
                {
                    double xi = p[i, 0], yi = p[i, 1], xj = p[j, 0], yj = p[j, 1];
                    if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi) o = !o;
                }
                return o;
            }

            /// <summary>多角形のぬり: 面の色は col(x, y) (設計図の座標)、いちばん外側の 1 ドットは輪郭の暗い色。</summary>
            public void PolyFill(double[,] poly, Func<double, double, Rgb> col, Rgb line)
            {
                int n = poly.GetLength(0);
                var q = new double[n, 2];
                double x0 = 1e9, x1 = -1e9, y0 = 1e9, y1 = -1e9;
                for (int i = 0; i < n; i++)
                {
                    q[i, 0] = poly[i, 0] * Scale;
                    q[i, 1] = poly[i, 1] * Scale;
                    x0 = Math.Min(x0, q[i, 0]); x1 = Math.Max(x1, q[i, 0]);
                    y0 = Math.Min(y0, q[i, 1]); y1 = Math.Max(y1, q[i, 1]);
                }
                int bx = (int)Math.Floor(x0) - 1, by = (int)Math.Floor(y0) - 1;
                int w = (int)Math.Ceiling(x1) - bx + 2, h = (int)Math.Ceiling(y1) - by + 2;
                var m = new byte[w * h];
                for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                    if (Inside(q, bx + x + .5, by + y + .5)) m[y * w + x] = 1;
                for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    if (m[y * w + x] == 0) continue;
                    bool edge = m[y * w + x - 1] == 0 || m[y * w + x + 1] == 0 || m[(y - 1) * w + x] == 0 || m[(y + 1) * w + x] == 0;
                    var c = edge ? line : col((bx + x) / (double)Scale, (by + y) / (double)Scale);
                    Dot(bx + x, by + y, c.C32);
                }
            }

            /// <summary>絵を作る: 描いた板 (上が y=0) → Texture2D (下が y=0) を 2 枚 (船体と、窓の灯り)。</summary>
            public Ship Bake()
            {
                Out.Body = ToSprite(Px);
                // 窓の灯り: 白地にアルファだけ。縁のにじみ (3px 外・濃さ 0.13) と芯 (1.0)。色と全体の濃さは Image.color で掛ける
                var glow = new Color32[W * H];
                foreach (var r in Windows) FillAlpha(glow, new RectInt(r.x - 3, r.y - 3, r.width + 6, r.height + 6), 33);
                foreach (var r in Windows) FillAlpha(glow, r, 255);
                Out.Lights = ToSprite(glow);
                return Out;
            }

            private void FillAlpha(Color32[] buf, RectInt r, byte a)
            {
                for (int y = Math.Max(0, r.y); y < Math.Min(H, r.y + r.height); y++)
                for (int x = Math.Max(0, r.x); x < Math.Min(W, r.x + r.width); x++)
                {
                    int i = y * W + x;
                    if (buf[i].a < a) buf[i] = new Color32(255, 255, 255, a);
                }
            }

            private Sprite ToSprite(Color32[] top)
            {
                var flipped = new Color32[W * H];
                for (int y = 0; y < H; y++) Array.Copy(top, y * W, flipped, (H - 1 - y) * W, W);
                var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "ConvoyShip" };
                tex.SetPixels32(flipped);
                tex.Apply(false, false);
                return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f), 100f);
            }
        }

        // ================= 部品 (モックと同じ順・同じ数値) =================

        private static Rgb HullColor(Palette pk, double d, double n)
        {
            double r = Math.Max(0, Math.Min(.999, d / n));
            return pk.HullRamp[(int)Math.Floor(r * pk.HullRamp.Length)];
        }

        /// <summary>船体の飾り: 継ぎ目 (右に光の筋)・リベット・腰の線。</summary>
        private static void Plates(Sheet g, Palette pk, double x0, double x1, double top, double bot, double seam)
        {
            for (double x = x0 + seam; x < x1 - 6; x += seam)
            {
                g.Rf(x, top + 1.5, .8, bot - top - 3, Shade(pk.Dim, .4));
                g.Rf(x + .8, top + 1.5, .7, bot - top - 3, Lighten(pk.Gry, .12));
            }
            for (double x2 = x0 + 3; x2 < x1 - 4; x2 += 3)
            {
                g.Rf(x2, top + 2, .7, .7, Lighten(pk.Gry, .3));
                g.Rf(x2, bot - 3, .7, .7, Shade(pk.Dim, .5));
            }
            g.Rf(x0, top + (bot - top) * .55, x1 - x0, .7, Shade(pk.Dim, .55));
        }

        private static void Rail(Sheet g, Palette pk, double x0, double x1, double y, double h)
        {
            g.Rf(x0, y - h, x1 - x0, .7, pk.Sub);
            for (double x = x0; x < x1; x += 3) g.Rf(x, y - h, .7, h, pk.Gry);
        }

        private static void WinRow(Sheet s, Palette pk, double x0, double x1, double y, double step)
        {
            for (double x = x0; x < x1; x += step)
            {
                s.Rf(x - .7, y - .7, step - .6, 2.8, Shade(pk.Line, .85));
                s.Rf(x, y, step - 1.7, 1.4, pk.Cell);
                s.Win(x, y, step - 1.7, 1.4);
            }
        }

        /// <summary>荷の箱 (コンテナ)。色・幅・段数・ラベルは乱数 (種はモックと同じ)。</summary>
        private static void Crates(Sheet g, Palette pk, Rng r, double x0, double x1, double top, int layers)
        {
            var cols = new[] { Shade(pk.Blue, .62), pk.TealD, Shade(pk.Purp, .5), pk.Dim, Shade(pk.Teal, .55) };
            double cx = x0;
            while (cx < x1 - 8)
            {
                double w = 12 + (r.Next() < .3 ? 4 : 0);
                var c0 = cols[(int)Math.Floor(r.Next() * cols.Length)];
                int ly = r.Next() < .7 ? layers : 1;
                for (int l = 0; l < ly; l++)
                {
                    double y0 = top - 7 * (l + 1);
                    g.Rf(cx, y0, w, 7, c0);
                    g.Rf(cx, y0, w, .8, Lighten(c0, .45));
                    g.Rf(cx, y0 + .8, w, .7, Lighten(c0, .18));
                    g.Rf(cx, y0, .8, 7, Shade(c0, .78));
                    g.Rf(cx + w - 1, y0 + 1, 1, 6, Shade(c0, .5));
                    g.Rf(cx, y0 + 6, w, 1, Shade(c0, .5));
                    for (double dx = 3; dx < w - 2; dx += 3) g.Rf(cx + dx, y0 + 2, .7, 4, Shade(c0, .7)); // 波板
                    g.Rf(cx + w / 2 - .4, y0 + 1.5, .8, 5, Shade(c0, .42));                              // 扉の合わせ目
                    if (r.Next() < .35) g.Rf(cx + 2, y0 + 1.5, 3, 1.2, Lighten(c0, .5));                  // ラベル
                }
                g.Rf(cx, top - 1, w, 1, Shade(pk.Line, .9));
                cx += w + 1;
            }
        }

        private static void Nozzle(Sheet s, Palette pk, double xe, double top, double[] rows)
        {
            foreach (double dy in rows)
            {
                s.Rf(xe, top + dy - .5, 4.5, 4, Shade(pk.Line, .75));
                s.Rf(xe + .8, top + dy - .5, .8, 4, pk.Dim);
                s.Rf(xe + 3, top + dy - .5, 1.5, 4, Shade(pk.Dim, .6));
                s.Rf(xe + 1.5, top + dy + .7, 2.5, 1.6, pk.Cell);
                s.Engine(xe + 4.6, top + dy + 1.5);
            }
        }

        /// <summary>艦橋: 3 段・窓の帯・レーダー皿・アンテナ・先頭の灯りの位置。</summary>
        private static void Bridge(Sheet s, Palette pk, double bx, double bw, double top, double bh, bool tiers)
        {
            double by = top - bh, ytop = by;
            s.Rf(bx, by, bw, bh, pk.Dim);
            s.Rf(bx, by, bw, .8, pk.Sub);
            s.Rf(bx, by, .8, bh, pk.Gry);
            s.Rf(bx + bw - 2, by + 1, 2, bh - 1, Shade(pk.Dim, .55));
            s.Rf(bx, by + bh - 1.5, bw, 1.5, Shade(pk.Dim, .7));
            WinRow(s, pk, bx + 2.5, bx + bw - 4, by + 3, 4);
            if (tiers)
            {
                double tx = bx + 4, tw = bw - 9, ty = by - 7;
                s.Rf(tx, ty, tw, 7, pk.Gry);
                s.Rf(tx, ty, tw, .8, pk.Sub);
                s.Rf(tx + tw - 2, ty + 1, 2, 6, Shade(pk.Dim, .6));
                WinRow(s, pk, tx + 2, tx + tw - 3, ty + 3, 4);
                double t2x = tx + 3, t2w = tw - 7, t2y = ty - 5;
                s.Rf(t2x, t2y, t2w, 5, pk.Dim);
                s.Rf(t2x, t2y, t2w, .8, pk.Sub);
                WinRow(s, pk, t2x + 1.5, t2x + t2w - 2, t2y + 2, 3.5);
                ytop = t2y;
                s.Rf(bx - 7, by - 5, 8, .8, pk.Sub);                  // 受信皿
                s.Rf(bx - 7, by - 4.2, 8, .8, Shade(pk.Dim, .6));
                s.Rf(bx - 3, by - 3, .8, 3, pk.Line);
                Rail(s, pk, bx - 1, bx + bw + 1, by + 0, 2);
            }
            double ax = bx + bw - 5, at = ytop - (tiers ? 10 : 7);
            s.Rf(ax, at, .8, ytop - at, pk.Line);
            s.Rf(ax - 2, at + 2, 4.8, .8, pk.Line);
            s.Beacon(ax, at - 1.5);
        }

        // ================= 3 種の船 =================

        private static Ship Freighter(Palette pk, double len, bool big, Rgb stripe, int seed, bool whiteBeacon, bool whiteWindows)
        {
            double h = big ? 46 : 37;
            var s = new Sheet(len + 8, h);
            var r = new Rng(seed);
            double top = big ? 27 : 21, bot = top + 13;
            s.Out.Top = top;
            s.PolyFill(new double[,] { { 18, top }, { len - 2, top }, { len + 4, top + 4 }, { len + 4, bot - 2 }, { len - 12, bot }, { 14, bot }, { 4, bot - 5 } },
                (x, y) => HullColor(pk, y - top, 13), pk.Outline);
            Plates(s, pk, 18, len, top, bot, 22);
            for (double x3 = 30; x3 < len - 34; x3 += .7)
                s.Rf(x3, top + 5.5, .7, 2, ((x3 + top) % 6) < 3 ? stripe : Shade(stripe, .4)); // 警戒の斜め帯
            WinRow(s, pk, 30, len - 36, top + 9, 6);
            s.Rf(14, bot, len - 26, 1, Shade(pk.Line, .5));
            Crates(s, pk, r, 22, len - 30, top, big ? 2 : 1);
            if (big)
            {
                double mx = Rnd(len * .42);
                s.Rf(mx, top - 24, 1.5, 24, pk.Gry);                                    // クレーン
                s.Rf(mx, top - 24, .8, 24, pk.Sub);
                s.Rf(mx - 1, top - 24, 22, .8, pk.Sub);
                s.Rf(mx + 21, top - 24, .8, 10, pk.Line);
                s.Rf(mx - 6, top - 24, 6, .8, pk.Gry);
            }
            Bridge(s, pk, len - 26, 22, top, big ? 17 : 11, big);
            Nozzle(s, pk, len + 4, top, new double[] { 2, 6 });
            s.Out.WhiteBeacon = whiteBeacon;
            s.Out.WhiteWindows = whiteWindows;
            return s.Bake();
        }

        private static Ship Tanker(Palette pk, double len, Rgb band, bool whiteBeacon)
        {
            var s = new Sheet(len + 8, 42);
            double top = 27, bot = top + 10;
            s.Out.Top = top - 14;
            s.PolyFill(new double[,] { { 14, top }, { len - 4, top }, { len + 4, top + 3 }, { len + 4, bot - 2 }, { len - 10, bot }, { 10, bot }, { 3, bot - 4 } },
                (x, y) => HullColor(pk, y - top, 10), pk.Outline);
            Plates(s, pk, 14, len, top, bot, 20);
            var ramp = new[]
            {
                pk.Sub, pk.Gry, pk.Gry, pk.Dim, pk.Dim, pk.Dim, Shade(pk.Dim, .78), Shade(pk.Dim, .62), Shade(pk.Dim, .5),
                pk.Line, Shade(pk.Line, .85), Shade(pk.Line, .7), Shade(pk.Line, .6), Shade(pk.Line, .5),
            };
            for (int t = 0; t < 3; t++)
            {
                double tx = 18 + t * 33, tw = 30, ty = top - 14;
                for (int rw = 0; rw < 14; rw++)
                {
                    int cut = (rw == 0 || rw == 13) ? 2 : (rw == 1 || rw == 12) ? 1 : 0;
                    s.Rf(tx + cut, ty + rw, tw - cut * 2, 1, ramp[rw]);
                }
                s.Rf(tx + 7, ty + 1, 1.6, 12, Lighten(pk.Gry, .3));                    // 円筒のつやの筋
                s.Rf(tx + 9, ty + 1, .8, 12, Lighten(pk.Gry, .12));
                s.Rf(tx + 2, ty + 2, .8, 10, Shade(pk.Line, .6));                      // 端の輪
                s.Rf(tx + tw - 3, ty + 2, .8, 10, Shade(pk.Line, .6));
                for (int r2 = 1; r2 < 13; r2++)
                {
                    var cc = Shade(band, .55 + .45 * (1 - r2 / 13.0));
                    s.Rf(tx + 11, ty + r2, 2, 1, cc);
                    s.Rf(tx + tw - 13, ty + r2, 2, 1, cc);
                }
                s.Rf(tx + 13, ty - 2.5, 4, 2.5, pk.Line);                              // 弁・配管
                s.Rf(tx + 14, ty - 3.5, 2, 1, pk.Dim);
                s.Rf(tx - 3, top - 2, 3, 1, pk.Gry);
            }
            Rail(s, pk, 18, 18 + 3 * 33, top - 14, 2);
            s.Rf(16, top - 1, 3 * 33, 1, Shade(pk.Line, .9));
            Bridge(s, pk, len - 24, 16, top, 11, false);
            Nozzle(s, pk, len + 4, top, new double[] { 1, 4 });
            s.Out.WhiteBeacon = whiteBeacon;
            return s.Bake();
        }

        private static Ship Pilot(Palette pk, double len, Rgb accent, bool whiteBeacon, bool whiteWindows)
        {
            var s = new Sheet(len + 8, 31);
            double top = 15, bot = top + 12;
            s.Out.Top = top;
            s.PolyFill(new double[,] { { 3, top + 4 }, { 16, top }, { len - 14, top }, { len, top + 3 }, { len + 3, top + 8 }, { len - 12, bot }, { 12, bot } },
                (x, y) => HullColor(pk, y - top, 12), pk.Outline);
            Plates(s, pk, 6, len - 8, top, bot, 14);
            s.PolyFill(new double[,] { { 16, top }, { 22, top - 6 }, { 34, top - 6 }, { 38, top } },
                (x, y) => y < top - 3 ? pk.TealD : pk.TealF, pk.Outline);              // 操縦席のガラス
            s.Rf(23, top - 5, 3, .8, pk.Teal);
            s.Rf(22, top - 4, .8, 1.6, pk.Teal);
            s.Rf(30, top - 5, .8, 4, Lighten(pk.TealD, .4));
            s.Win(25.5, top - 3.7, 3.4, 1.8);
            s.Win(30.5, top - 3.7, 2.4, 1.8);
            s.PolyFill(new double[,] { { len - 28, top }, { len - 17, 3 }, { len - 8, 3 }, { len - 6, top } },
                (x, y) => y < 5 ? pk.Gry : y < 9 ? pk.Dim : Shade(pk.Dim, .6), pk.Outline); // ひれ
            s.Rf(len - 17, 3, 9, .8, pk.Sub);
            for (double x = 20; x < len - 18; x += 7) s.Rf(x, top + 5, 3, 1, accent);
            s.Rf(12, bot, len - 22, 1, Shade(pk.Line, .5));
            s.Beacon(len - 13, 3.5);
            s.Rf(len - 12, 4.5, .8, top - 5, pk.Line);
            Nozzle(s, pk, len + 3, top, new double[] { 3, 6 });
            s.Out.WhiteBeacon = whiteBeacon;
            s.Out.WhiteWindows = whiteWindows;
            return s.Bake();
        }
    }
}

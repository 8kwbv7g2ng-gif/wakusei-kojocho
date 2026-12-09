using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 画面の質感をまとめたもの。見た目は画面モック (Tools/screen-mockup) に寄せている:
    ///   パネル = 角に切り込みのある濃い半透明 + うっすらしたグリッド線と六角形の模様 + ティールの縁取りと角のオレンジ
    ///   ボタン = オレンジの枠線 + 濃い半透明の塗りのピル型 (トーンでティール・オレンジ・金・押せないを切り替える)
    /// スプライト・模様は起動時にコードで生成する (外部画像に頼らない / Editor 作業が要らない)。
    /// Textured が false (Use Icons を外した確認用) のときは模様だけ付けない。
    /// </summary>
    public static class UiSkin
    {
        // ---------------- 配色 (screen-mockup の CSS 値) ----------------
        public static readonly Color Orange = new Color(1f, 0.541f, 0.239f);          // #ff8a3d
        public static readonly Color OrangeLight = new Color(1f, 0.690f, 0.400f);     // #ffb066
        public static readonly Color Teal = new Color(0.247f, 0.816f, 0.788f);        // #3fd0c9
        public static readonly Color TealLight = new Color(0.561f, 0.910f, 0.886f);   // #8fe8e2
        public static readonly Color Green = new Color(0.420f, 0.890f, 0.541f);       // #6be38a
        public static readonly Color Text = new Color(0.902f, 0.933f, 0.949f);        // #e6eef2
        public static readonly Color SubText = new Color(0.576f, 0.659f, 0.706f);     // #93a8b4
        public static readonly Color PanelFill = new Color(0.031f, 0.086f, 0.141f);   // rgba(8,22,36,0.78) の色 (不透明度は呼び出し側)
        public static readonly Color CardFill = new Color(0.016f, 0.055f, 0.094f, 0.62f); // rgba(4,14,24,0.62)
        public static readonly Color CardEdge = new Color(0.247f, 0.816f, 0.788f, 0.18f);

        /// <summary>ボタンの色の役割。塗りと枠線の組み合わせを決める (GameUI は色ではなくこれで指定する)。</summary>
        public enum Tone { Neutral, Teal, Orange, Gold, Disabled }

        // パネルの角の切り込み (モックの --cut: 18px) と、ボタンの丸み (高さ 44 までは完全なピル型)
        public const int PanelCut = 18;
        public const int PillRadius = 22;
        private const string EdgeName = "Edge";
        private const string PatternName = "Pattern";
        // 選択中 (パレットの選択・選択中のマス・自動売却ON・現在のレシピ) を示す枠。
        // 色だけでなく枠でも分かるようにする (ティールにもオレンジにも乗るクリーム色)
        public static readonly Color SelectFrameColor = new Color(0.98f, 0.92f, 0.78f, 1f);
        // 押している間だけ出る枠
        public static readonly Color PressFrameColor = new Color(1f, 1f, 1f, 0.9f);
        private static readonly Color ShadowColor = new Color(0f, 0f, 0f, 0.28f);

        private const string SelectFrameName = "SelectFrame";
        private const string BevelName = "Bevel";

        /// <summary>
        /// 面取り・マスの素材感を付けるか。GameUI が起動時に「アイコンを使う」設定と同じ値にする
        /// (Use Icons を外すと、アイコンと一緒にこの質感も消えて従来の見た目に戻る)。
        /// </summary>
        public static bool Textured = true;

        // 面取りの濃さ (0..1)。上の縁の明るさ / 下の縁の暗さ
        private const float BevelLight = 0.16f;
        private const float BevelShade = 0.22f;
        private const float BevelWidth = 3f;

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        // ---------------- スプライト生成 ----------------

        /// <summary>角丸の塗り (9スライス)。白なので Image.color で色を付ける。</summary>
        public static Sprite Rounded(int radius) => PanelSprite(radius, 1f, 1f, 1f);

        /// <summary>
        /// パネル用の角丸: 中は fillGray (少し暗い) と fillAlpha (背景が少し透ける)、
        /// 外周1pxは白・不透明。Image.color を掛けると「中より少し明るい1pxの境界」になる。
        /// </summary>
        public static Sprite PanelSprite(int radius, float fillGray, float fillAlpha, float borderGray)
        {
            string key = $"panel:{radius}:{fillGray:0.00}:{fillAlpha:0.00}:{borderGray:0.00}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int size = radius * 2 + 4;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectDistance(x + 0.5f, y + 0.5f, size, radius);
                float inside = Mathf.Clamp01(0.5f - d);           // 形の内側 (縁はアンチエイリアス)
                float border = Mathf.Clamp01(d + 1.5f);           // 外周から1pxの帯
                float gray = Mathf.Lerp(fillGray, borderGray, border);
                float alpha = Mathf.Lerp(fillAlpha, 1f, border) * inside;
                byte g = (byte)Mathf.RoundToInt(gray * 255f);
                px[y * size + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            var sprite = MakeSprite(px, size, radius + 1);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>角丸の枠だけ (9スライス)。選択枠・押下枠に使う。</summary>
        public static Sprite Ring(int radius, int thickness)
        {
            string key = $"ring:{radius}:{thickness}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int size = radius * 2 + 4;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectDistance(x + 0.5f, y + 0.5f, size, radius);
                float a = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + thickness + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            var sprite = MakeSprite(px, size, radius + 1);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// 面取りの重ね (9スライス): 外周1pxの内側 BevelWidth px の帯に、上半分は白・下半分は黒をごく薄く乗せる。
        /// 中央の行は透明なので、縦に伸ばしても左右の辺の真ん中には何も出ない。
        /// </summary>
        public static Sprite BevelSprite(int radius)
        {
            string key = $"bevel:{radius}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int size = radius * 2 + 4;
            float c = size / 2f;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = RoundedRectDistance(x + 0.5f, y + 0.5f, size, radius);
                float band = BevelBand(d);
                float v = Mathf.Clamp((y + 0.5f - c) / (c - 1f), -1f, 1f); // 下 -1 … 上 +1 (テクスチャは下が y=0)
                float a = v >= 0f ? band * v * BevelLight : band * -v * BevelShade;
                byte g = v >= 0f ? (byte)255 : (byte)0;
                px[y * size + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f));
            }
            var sprite = MakeSprite(px, size, radius + 1);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>面取りの帯の強さ: 外周1pxの内側から BevelWidth px で 1→0 に薄れる (形の外は 0)。</summary>
        internal static float BevelBand(float signedDistance)
        {
            float depth = -signedDistance - 1f; // 外周1pxの内側からの距離
            if (signedDistance > 0f) return 0f;
            if (depth < 0f) return Mathf.Clamp01(1f + depth); // 外周1pxの上は少しだけ
            return Mathf.Clamp01(1f - depth / BevelWidth);
        }

        /// <summary>
        /// マスの素材 (タイル状に繰り返せる 128px)。rock = 岩盤 (なめらかなまだら + 小さな粒)、
        /// metal = 金属床 (2x2 の板の継ぎ目 + 角のリベット + 横方向のヘアライン)。
        /// 白と黒の半透明で描くので、下地の色を変えずに明暗だけを足す。
        /// </summary>
        public static Texture2D CellMaterial(bool metal)
        {
            string key = metal ? "mat:metal" : "mat:rock";
            if (MaterialCache.TryGetValue(key, out var cached)) return cached;
            const int n = 128;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float v = metal ? MetalValue(x, y, n) : RockValue(x, y, n); // -1 (暗) … +1 (明)
                byte g = v >= 0f ? (byte)255 : (byte)0;
                px[y * n + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt(Mathf.Clamp01(Mathf.Abs(v)) * 255f));
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "UiSkinMaterial"
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            MaterialCache[key] = tex;
            return tex;
        }

        private static readonly Dictionary<string, Texture2D> MaterialCache = new Dictionary<string, Texture2D>();

        /// <summary>岩盤: 2段のなめらかなまだら + まばらな粒 (-1..1)。端でつながる (繰り返しても継ぎ目が出ない)。</summary>
        internal static float RockValue(int x, int y, int n)
        {
            float v = 0.65f * TileNoise(x, y, n, 8, 11) + 0.35f * TileNoise(x, y, n, 32, 23);
            uint h = Hash((uint)x, (uint)y, 97);
            if ((h & 63) == 0) v += (h & 64) != 0 ? 0.9f : -0.9f; // 粒
            return Mathf.Clamp(v, -1f, 1f);
        }

        /// <summary>金属床: 板の継ぎ目 (暗い線の下に明るい線) + 角のリベット + ヘアライン (-1..1)。</summary>
        internal static float MetalValue(int x, int y, int n)
        {
            int half = n / 2;
            int lx = x % half, ly = y % half;
            // 継ぎ目: 板の左端と下端に暗い線、その内側に明るい線
            if (lx == 0 || ly == 0) return -0.9f;
            if (lx == 1 || ly == 1) return 0.45f;
            // リベット: 板の四隅の少し内側
            int rx = lx < half / 2 ? lx - 6 : lx - (half - 6);
            int ry = ly < half / 2 ? ly - 6 : ly - (half - 6);
            if (rx * rx + ry * ry <= 4) return rx + ry > 0 ? 0.7f : -0.5f; // 左上が光る (y は上向き)
            // ヘアライン: 横方向に細い筋
            float line = ((Hash(0, (uint)y, 5) & 255) / 255f - 0.5f) * 0.35f;
            return line + 0.12f * TileNoise(x, y, n, 4, 31);
        }

        /// <summary>周期 n で端がつながるバリューノイズ (-1..1)。cells = 一辺の格子数。</summary>
        private static float TileNoise(int x, int y, int n, int cells, uint seed)
        {
            float fx = x * (float)cells / n, fy = y * (float)cells / n;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0, ty = fy - y0;
            tx = tx * tx * (3f - 2f * tx);
            ty = ty * ty * (3f - 2f * ty);
            float Corner(int cx, int cy) => (Hash((uint)(cx % cells), (uint)(cy % cells), seed) & 1023) / 511.5f - 1f;
            float a = Mathf.Lerp(Corner(x0, y0), Corner(x0 + 1, y0), tx);
            float b = Mathf.Lerp(Corner(x0, y0 + 1), Corner(x0 + 1, y0 + 1), tx);
            return Mathf.Lerp(a, b, ty);
        }

        private static uint Hash(uint x, uint y, uint seed)
        {
            uint h = x * 374761393u + y * 668265263u + seed * 2246822519u;
            h = (h ^ (h >> 13)) * 1274126177u;
            return h ^ (h >> 16);
        }

        /// <summary>塗りつぶしの円 (レシピアイコンの下敷き)。</summary>
        public static Sprite Circle() => Rounded(16);

        // ---------------- 切り込みパネル・縁取り・模様 (screen-mockup の .panel / .frame) ----------------

        /// <summary>
        /// 角を 45° に切り落とした四角形までの符号付き距離 (負なら内側)。外周 = 画像の端から 1px 内側。
        /// </summary>
        internal static float CutRectDistance(float x, float y, int size, int cut)
        {
            float c = size / 2f, half = size / 2f - 1f;
            float ax = Mathf.Abs(x - c), ay = Mathf.Abs(y - c);
            float box = Mathf.Max(ax - half, ay - half);
            float diag = (ax + ay - (2f * half - cut)) * 0.70710678f;
            return Mathf.Max(box, diag);
        }

        /// <summary>
        /// 切り込みパネルの塗り (9スライス)。中は fillGray と fillAlpha、外周1pxは borderGray・不透明
        /// (PanelSprite の切り込み版。Image.color を掛けると中より少し明るい1pxの境界になる)。
        /// </summary>
        public static Sprite CutPanelSprite(int cut, float fillGray, float fillAlpha, float borderGray)
        {
            string key = $"cut:{cut}:{fillGray:0.00}:{fillAlpha:0.00}:{borderGray:0.00}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int border = cut + 2, size = border * 2 + 4;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = CutRectDistance(x + 0.5f, y + 0.5f, size, cut);
                float inside = Mathf.Clamp01(0.5f - d);
                float edge = Mathf.Clamp01(d + 1.5f);
                float gray = Mathf.Lerp(fillGray, borderGray, edge);
                float alpha = Mathf.Lerp(fillAlpha, 1f, edge) * inside;
                byte g = (byte)Mathf.RoundToInt(gray * 255f);
                px[y * size + x] = new Color32(g, g, g, (byte)Mathf.RoundToInt(alpha * 255f));
            }
            var sprite = MakeSprite(px, size, border);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// パネルの縁取り (9スライス・色は焼き込み済みなので Image.color は白のまま):
        /// 切り込みに沿ったティールの細い線 + 左上と右下の角だけオレンジの太い線 (accent = 角から伸ばす長さ)。
        /// light = 明るいパネル (チュートリアルの吹き出し) 用: オレンジの線で一周する。
        /// </summary>
        public static Sprite EdgeSprite(int cut, int accent, bool light = false)
        {
            string key = $"edge:{cut}:{accent}:{light}";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            int border = cut + accent + 3, size = border * 2 + 4;
            var px = new Color32[size * size];
            Color32 teal = Teal, orange = Orange;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float d = CutRectDistance(fx, fy, size, cut);
                float inside = Mathf.Clamp01(0.5f - d);
                float thin = inside * Mathf.Clamp01(d + 2.5f);  // 2px
                float thick = inside * Mathf.Clamp01(d + 4.5f); // 4px
                // 角からの距離 (左上: 左端からの x + 上端からの y。テクスチャは下が y=0)
                float topLeft = (fx - 1f) + (size - 1f - fy);
                float bottomRight = (size - 1f - fx) + (fy - 1f);
                bool accentHere = accent > 0 && (topLeft <= cut + accent || bottomRight <= cut + accent);
                Color32 c;
                if (light) c = new Color32(orange.r, orange.g, orange.b, (byte)Mathf.RoundToInt(thin * 255f));
                else if (accentHere && thick > 0f) c = new Color32(orange.r, orange.g, orange.b, (byte)Mathf.RoundToInt(thick * 255f));
                else c = new Color32(teal.r, teal.g, teal.b, (byte)Mathf.RoundToInt(thin * 0.55f * 255f));
                px[y * size + x] = c;
            }
            var sprite = MakeSprite(px, size, border);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// パネルに重ねる模様 (タイル状に繰り返す 64x112): 六角形の線 (ティール 10%) と 32x28 のグリッド線 (6%)。
        /// モックでは模様全体を 55% の濃さで重ねているので、その分も焼き込む。
        /// </summary>
        public static Sprite PatternSprite()
        {
            const string key = "pattern";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            const int w = 64, h = 112;
            var segs = PatternSegments(w, h);
            var px = new Color32[w * h];
            Color32 teal = Teal;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float a = 0f;
                // 六角形: 線までの距離 (繰り返しの継ぎ目でも切れないよう、隣のタイルの線も見る)
                float best = 99f;
                for (int i = 0; i < segs.Length; i += 4)
                for (int ox = -1; ox <= 1; ox++)
                for (int oy = -1; oy <= 1; oy++)
                    best = Mathf.Min(best, SegmentDistance(x + 0.5f + ox * w, (h - 1 - y) + 0.5f + oy * h,
                        segs[i], segs[i + 1], segs[i + 2], segs[i + 3]));
                a = Mathf.Max(a, Mathf.Clamp01(1.2f - best) * 0.10f);
                // グリッド線 (1px)
                if (x % 32 == 0 || (h - 1 - y) % 28 == 0) a = Mathf.Max(a, 0.06f);
                px[y * w + x] = new Color32(teal.r, teal.g, teal.b, (byte)Mathf.RoundToInt(a * 0.55f * 255f));
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
                name = "UiSkinPattern"
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>モックの六角形の模様 (56x97 の SVG パス) を w x h に伸ばした線分 (x0,y0,x1,y1 の並び。y は下向き)。</summary>
        internal static float[] PatternSegments(int w, int h)
        {
            float[] p =
            {
                28, 0, 56, 16,  56, 16, 56, 48,  56, 48, 28, 64,  28, 64, 0, 48,  0, 48, 0, 16,  0, 16, 28, 0,
                28, 64, 28, 97,  0, 48, 0, 81,  0, 81, 28, 97,  28, 97, 56, 81,  56, 81, 56, 48,
            };
            float sx = w / 56f, sy = h / 97f;
            for (int i = 0; i < p.Length; i += 2) { p[i] *= sx; p[i + 1] *= sy; }
            return p;
        }

        private static float SegmentDistance(float px, float py, float x0, float y0, float x1, float y1)
        {
            float dx = x1 - x0, dy = y1 - y0;
            float len2 = dx * dx + dy * dy;
            float t = len2 > 0f ? Mathf.Clamp01(((px - x0) * dx + (py - y0) * dy) / len2) : 0f;
            float qx = x0 + t * dx - px, qy = y0 + t * dy - py;
            return Mathf.Sqrt(qx * qx + qy * qy);
        }

        /// <summary>
        /// ヘッダーの惑星アイコン (64x64): ティールの惑星と、斜めのオレンジの環 (奥側は惑星に隠れる)。
        /// </summary>
        public static Sprite PlanetIcon()
        {
            const string key = "planet-icon";
            if (Cache.TryGetValue(key, out var cached)) return cached;
            const int n = 64;
            var px = new Color32[n * n];
            float ang = 14f * Mathf.Deg2Rad, cs = Mathf.Cos(ang), sn = Mathf.Sin(ang);
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float fx = x + 0.5f - 32f, fy = y + 0.5f - 32f; // y は上向き
                float r = Mathf.Sqrt(fx * fx + fy * fy);
                float planet = Mathf.Clamp01(18.5f - r);
                // 環: 楕円 (半径 29 x 9) を 14° 傾けたものの線 (太さ 3)
                float ex = fx * cs - fy * sn, ey = fx * sn + fy * cs;
                float e = Mathf.Sqrt(ex * ex / (29f * 29f) + ey * ey / (9f * 9f));
                float ring = Mathf.Clamp01(1.6f - Mathf.Abs(e - 1f) * 18f);
                bool behind = ey > 0f && planet > 0f; // 奥 (上側) の環は惑星の後ろ
                Color c = new Color(0, 0, 0, 0);
                if (planet > 0f)
                {
                    float shade = Mathf.Clamp01(0.75f + (-fx + fy) / 40f);
                    c = new Color(Teal.r * shade, Teal.g * shade, Teal.b * shade, planet);
                }
                if (ring > 0f && !behind) c = Color.Lerp(c, new Color(Orange.r, Orange.g, Orange.b, 1f), ring);
                px[y * n + x] = c;
            }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UiSkinPlanet" };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>横向きのグラデーション (完成度のバー・ごほうびゲージの塗り)。stops を等間隔に並べる。</summary>
        public static Sprite GradientSprite(string name, params Color[] stops)
        {
            string key = "grad:" + name;
            if (Cache.TryGetValue(key, out var cached)) return cached;
            const int w = 128, h = 4;
            var px = new Color32[w * h];
            for (int x = 0; x < w; x++)
            {
                float t = x / (w - 1f) * (stops.Length - 1);
                int i = Mathf.Min(Mathf.FloorToInt(t), stops.Length - 2);
                Color32 c = Color.Lerp(stops[i], stops[i + 1], t - i);
                for (int y = 0; y < h; y++) px[y * w + x] = c;
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UiSkinGradient"
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }

        /// <summary>
        /// タイトル画面の下端に置く工場のシルエット (1024x160、下が地面)。
        /// 建屋・煙突・ドーム・タンクを決まった乱数で並べ、窓のいくつかをオレンジに灯す。
        /// 色は焼き込み済み (RawImage.color は白のまま)。
        /// </summary>
        public static Texture2D FactorySilhouette()
        {
            const string key = "silhouette";
            if (MaterialCache.TryGetValue(key, out var cached)) return cached;
            const int w = 1024, h = 160;
            var height = FactorySkyline(w, h, out var windows);
            var px = new Color32[w * h];
            var body = new Color32(5, 10, 18, 245);
            var rim = new Color32(255, 138, 61, 70);
            for (int x = 0; x < w; x++)
            for (int y = 0; y < h; y++)
            {
                int top = height[x];
                if (y < top) px[y * w + x] = y == top - 1 ? rim : body;
            }
            foreach (var wv in windows)
            {
                int wx = wv.x, wy = wv.y;
                for (int dx = 0; dx < 3; dx++)
                for (int dy = 0; dy < 4; dy++)
                    if (wx + dx < w && wy + dy < h) px[(wy + dy) * w + wx + dx] = new Color32(255, 160, 80, 220);
            }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UiSkinFactory"
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            MaterialCache[key] = tex;
            return tex;
        }

        /// <summary>シルエットの各列の高さ (下から) と灯った窓の位置。決まった乱数なので毎回同じ形。</summary>
        internal static int[] FactorySkyline(int w, int h, out List<Vector2Int> windows)
        {
            var top = new int[w];
            for (int x = 0; x < w; x++) top[x] = 18; // 地面
            windows = new List<Vector2Int>();
            float R(uint i, uint seed) => (Hash(i, 0, seed) & 0xFFFF) / 65535f;
            // 建屋 (窓つき)
            uint n = 0;
            for (int x = 0; x < w; n++)
            {
                int bw = 36 + Mathf.RoundToInt(R(n, 3) * 84);
                int bh = 34 + Mathf.RoundToInt(R(n, 5) * 66);
                if (R(n, 7) < 0.18f) { x += bw / 2; continue; } // ところどころ空ける
                for (int i = x; i < Mathf.Min(w, x + bw); i++) top[i] = Mathf.Max(top[i], bh);
                for (int wy = 26; wy < bh - 8; wy += 12)
                for (int wx = x + 6; wx < Mathf.Min(w, x + bw) - 6; wx += 10)
                    if (R((uint)(wx * 131 + wy), 11) < 0.12f) windows.Add(new Vector2Int(wx, wy));
                x += bw + 2;
            }
            // 煙突・ドーム・タンク
            for (uint i = 0; i < 14; i++)
            {
                int cx = Mathf.RoundToInt(R(i, 13) * w);
                float kind = R(i, 17);
                if (kind < 0.45f)
                {
                    int cw = 6 + Mathf.RoundToInt(R(i, 19) * 6), ch = 110 + Mathf.RoundToInt(R(i, 23) * (h - 120));
                    for (int x = cx; x < Mathf.Min(w, cx + cw); x++) top[x] = Mathf.Max(top[x], ch);
                }
                else
                {
                    int r = 22 + Mathf.RoundToInt(R(i, 29) * 26), baseY = kind < 0.75f ? 40 : 18;
                    for (int x = Mathf.Max(0, cx - r); x < Mathf.Min(w, cx + r); x++)
                    {
                        float dx = x - cx;
                        top[x] = Mathf.Max(top[x], baseY + Mathf.RoundToInt(Mathf.Sqrt(r * r - dx * dx)));
                    }
                }
            }
            for (int x = 0; x < w; x++) top[x] = Mathf.Min(top[x], h);
            return top;
        }

        private static float RoundedRectDistance(float x, float y, int size, int radius)
        {
            // 角丸四角形 (外周 = 画像の端から 1px 内側) までの符号付き距離。負なら内側
            float half = size / 2f - 1f;
            float c = size / 2f;
            float qx = Mathf.Abs(x - c) - (half - radius);
            float qy = Mathf.Abs(y - c) - (half - radius);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
        }

        private static Sprite MakeSprite(Color32[] px, int size, int border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "UiSkinGenerated"
            };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(border, border, border, border));
        }

        // ---------------- 適用 ----------------

        /// <summary>Image を角丸 (9スライス) にする。</summary>
        public static void Round(Image img, int radius)
        {
            if (img == null) return;
            img.sprite = Rounded(radius);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
        }

        /// <summary>
        /// パネルの質感: 角丸 + 少し明るい1pxの境界 + ごく薄い影。
        /// fillAlpha を 1 未満にすると背面の惑星の背景がうっすら透ける。
        /// (境界はスプライトに焼き込むので、子オブジェクトを増やさない = 子の並び順に依存する既存コードを壊さない)
        /// </summary>
        public static void StylePanel(GameObject go, Color color, float fillAlpha, int radius = 14, int accent = -1)
        {
            var img = go.GetComponent<Image>();
            if (img == null) return;
            // 角の切り込み: 既定 (radius 14) でモックの 18px。小さいパネル (ツールチップ) は小さく
            int cut = radius + 4;
            // 暗いパネル: 中を少し暗く・境界を白に → 境界が中より少し明るい1px になる。
            // 明るいパネル (チュートリアルの吹き出しなど): 中は白のまま・境界を少し暗くする
            // (明るい色を 0.88 で割ると 1 を超えて頭打ちになり、境界が見えなくなるため)
            bool light = Mathf.Max(color.r, Mathf.Max(color.g, color.b)) > 0.85f;
            float fillGray = light ? 1f : 0.88f;
            float borderGray = light ? 0.80f : 1f;
            img.sprite = CutPanelSprite(cut, fillGray, fillAlpha, borderGray);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            // スプライトの中の灰色を打ち消して、中の色が指定色になるようにする
            img.color = new Color(Mathf.Clamp01(color.r / fillGray), Mathf.Clamp01(color.g / fillGray),
                Mathf.Clamp01(color.b / fillGray), color.a);
            AddShadow(go, new Vector2(0, -4));
            // 縁取り (ティールの線 + 角のオレンジ) と模様。どちらも最背面 (文字やボタンの後ろ)・レイアウトの計算の外
            if (accent < 0) accent = cut >= 14 ? 42 : 0; // 角のオレンジの長さ (小さいパネルは付けない)
            AddPanelEdge(go, cut, light ? 0 : accent, light);
            if (!light) AddPattern(go, cut);
        }

        /// <summary>縁取りを子に足す (2回呼んでも1枚だけ)。</summary>
        public static void AddPanelEdge(GameObject go, int cut, int accent, bool light = false)
        {
            if (go == null || go.transform.Find(EdgeName) != null) return;
            var img = AddFrame(go, EdgeName, Color.white, 4, 0);
            img.sprite = EdgeSprite(cut, accent, light);
            img.gameObject.SetActive(true);
            img.transform.SetAsFirstSibling();
        }

        /// <summary>
        /// うっすらした模様 (グリッド線と六角形) を子に足す。切り込みの角から少しはみ出さないよう内側へ寄せる。
        /// Textured が false なら何もしない。
        /// </summary>
        public static void AddPattern(GameObject go, int cut)
        {
            if (!Textured || go == null || go.transform.Find(PatternName) != null) return;
            var img = AddFrame(go, PatternName, Color.white, 4, 0);
            img.sprite = PatternSprite();
            img.type = Image.Type.Tiled;
            var rt = (RectTransform)img.transform;
            float inset = Mathf.Max(2f, cut * 0.5f);
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            img.gameObject.SetActive(true);
            img.transform.SetAsFirstSibling();
        }

        /// <summary>
        /// カード (資源の行・内訳・実績の行): 角丸 10 の濃い半透明 + ティールの細い縁 (モックの .card)。
        /// 縁は子に足す (レイアウトの計算の外・最背面)。
        /// </summary>
        public static void StyleCard(Image img, Color? fill = null)
        {
            if (img == null) return;
            Round(img, 10);
            img.color = fill ?? CardFill;
            if (img.transform.Find(EdgeName) != null) return;
            var edge = AddFrame(img.gameObject, EdgeName, CardEdge, 10, 1);
            edge.gameObject.SetActive(true);
            edge.transform.SetAsFirstSibling();
        }

        /// <summary>
        /// 面取りを子に足す (親いっぱい・レイアウトの計算から外す・最背面 = 文字やアイコンの後ろ)。
        /// Textured が false なら何もしない。2回呼んでも1枚だけ。
        /// </summary>
        public static void AddBevel(GameObject go, int radius)
        {
            if (!Textured || go == null || go.transform.Find(BevelName) != null) return;
            var img = AddFrame(go, BevelName, Color.white, radius, 0);
            img.sprite = BevelSprite(radius);
            img.gameObject.SetActive(true);
            img.transform.SetAsFirstSibling();
        }

        /// <summary>ごく薄い落ち影 (UI 標準の Shadow を薄く使う)。</summary>
        public static void AddShadow(GameObject go, Vector2 distance)
        {
            if (go.GetComponent<Shadow>() != null) return;
            var sh = go.AddComponent<Shadow>();
            sh.effectColor = ShadowColor;
            sh.effectDistance = distance;
        }

        /// <summary>
        /// ボタンの質感: ピル型の塗り + 2px の枠線 (トーンで色が変わる) + 小さな影 + 押下中の枠
        /// (色の変化に加えて枠と縮みで分かる)。色は SetTone で付ける。
        /// </summary>
        public static void StyleButton(Button btn, int radius = PillRadius)
        {
            var img = btn.targetGraphic as Image;
            Round(img, radius);
            btn.gameObject.AddComponent<SkinShape>().Radius = radius;
            AddShadow(btn.gameObject, new Vector2(0, -2));
            var edge = AddFrame(btn.gameObject, EdgeName, Orange, radius, 2);
            edge.gameObject.SetActive(true);
            edge.transform.SetAsFirstSibling();
            var press = btn.gameObject.AddComponent<PressFeedback>();
            press.Frame = AddFrame(btn.gameObject, "PressFrame", PressFrameColor, radius, 2);
            press.Target = btn;
            SetTone(btn, Tone.Neutral);
        }

        /// <summary>
        /// グリッドのマス用: ボタンをピル型から角丸 10 に戻し、枠線をごく薄いティールにする
        /// (マスの下地の色は GameUI が稼働率などで直接塗る)。
        /// </summary>
        public static void StyleCell(Button btn)
        {
            const int r = 10;
            Round(btn.targetGraphic as Image, r);
            var shape = btn.GetComponent<SkinShape>();
            if (shape != null) shape.Radius = r;
            var edge = btn.transform.Find(EdgeName);
            if (edge != null)
            {
                var img = edge.GetComponent<Image>();
                img.sprite = Ring(r, 2);
                img.color = new Color(Teal.r, Teal.g, Teal.b, 0.22f);
            }
            var press = btn.GetComponent<PressFeedback>();
            if (press != null && press.Frame != null) press.Frame.sprite = Ring(r, 2);
            AddBevel(btn.gameObject, r); // マスだけは面取りを残す (素材感の一部)
        }

        /// <summary>ボタンの塗りと枠線の色を役割に合わせる (同じなら何もしない)。</summary>
        public static void SetTone(Button btn, Tone tone)
        {
            if (btn == null) return;
            var shape = btn.GetComponent<SkinShape>();
            if (shape != null && shape.Toned && shape.Tone == tone) return;
            ToneColors(tone, out var fill, out var edgeColor);
            if (btn.targetGraphic is Image img) img.color = fill;
            var edge = btn.transform.Find(EdgeName);
            if (edge != null) edge.GetComponent<Image>().color = edgeColor;
            if (shape != null) { shape.Tone = tone; shape.Toned = true; }
        }

        /// <summary>役割ごとの塗りと枠線 (screen-mockup の .btn.cut / .btn.teal / .btn.solid に合わせた色)。</summary>
        internal static void ToneColors(Tone tone, out Color fill, out Color edge)
        {
            switch (tone)
            {
                case Tone.Teal:
                    fill = new Color(0.063f, 0.243f, 0.259f, 0.92f); edge = Teal; break;
                case Tone.Orange:
                    fill = new Color(0.86f, 0.40f, 0.14f, 1f); edge = OrangeLight; break;
                case Tone.Gold:
                    fill = new Color(0.47f, 0.34f, 0.10f, 0.94f); edge = new Color(1f, 0.77f, 0.30f); break;
                case Tone.Disabled:
                    fill = new Color(0.06f, 0.09f, 0.12f, 0.80f); edge = new Color(0.42f, 0.49f, 0.53f, 0.8f); break;
                default:
                    fill = new Color(0.039f, 0.086f, 0.133f, 0.85f); edge = Orange; break;
            }
        }

        /// <summary>
        /// 枠を子に足す (親いっぱいに広げ、レイアウトの計算からは外す)。最初は非表示。
        /// ボタンの中にだけ使う (パネルの子の並び順を変えないため)。
        /// </summary>
        public static Image AddFrame(GameObject parent, string name, Color color, int radius, int thickness)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var img = go.AddComponent<Image>();
            img.sprite = Ring(radius, thickness);
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = color;
            img.raycastTarget = false;
            var le = go.AddComponent<LayoutElement>();
            le.ignoreLayout = true;
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            go.SetActive(false);
            return img;
        }

        /// <summary>選択状態の枠を出す / 消す (無ければ作る)。</summary>
        public static void SetSelected(Component target, bool selected, int radius = -1)
        {
            if (radius <= 0)
            {
                var shape = target != null ? target.GetComponent<SkinShape>() : null;
                radius = shape != null ? shape.Radius : 10; // ボタンはピル型に沿わせる
            }
            SetFrame(target, SelectFrameName, SelectFrameColor, selected, radius, 3);
        }

        /// <summary>
        /// 名前つきの枠を出す / 消す (無ければ作る)。inset で内側へ寄せると、ほかの枠と重ねても両方見える。
        /// </summary>
        public static void SetFrame(Component target, string name, Color color, bool on, int radius = 10,
            int thickness = 3, float inset = 0f)
        {
            if (target == null) return;
            var t = target.transform.Find(name);
            if (t == null)
            {
                if (!on) return;
                var frame = AddFrame(target.gameObject, name, color, radius, thickness);
                var rt = (RectTransform)frame.transform;
                rt.offsetMin = new Vector2(inset, inset);
                rt.offsetMax = new Vector2(-inset, -inset);
                t = frame.transform;
            }
            if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
            if (on) t.SetAsLastSibling(); // 後から足したアイコンより手前に出す
        }
    }

    /// <summary>ボタンの形 (丸みの半径) と今のトーン。選択枠をピル型に沿わせる・同じトーンを塗り直さないために持つ。</summary>
    public sealed class SkinShape : MonoBehaviour
    {
        public int Radius = UiSkin.PillRadius;
        public UiSkin.Tone Tone;
        public bool Toned;
    }

    /// <summary>
    /// 押している間だけ枠を出し、少し縮める (色の変化に頼らない押下表示)。
    /// Button と同じ GameObject に付ける。押下イベントは Button と両方に届く。
    /// </summary>
    public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public Image Frame;
        public Button Target;
        private static readonly Vector3 PressedScale = new Vector3(0.96f, 0.96f, 1f);

        public void OnPointerDown(PointerEventData eventData)
        {
            // ボタンが反応するのは左クリック (タッチ) だけなので、押下の枠も左だけ (右クリックで枠が出ないように)
            if (eventData.button != PointerEventData.InputButton.Left) return;
            if (Target != null && !Target.IsInteractable()) return;
            Show(true);
        }

        public void OnPointerUp(PointerEventData eventData) => Show(false);
        public void OnPointerExit(PointerEventData eventData) => Show(false);
        private void OnDisable() => Show(false);

        private void Show(bool pressed)
        {
            if (Frame != null)
            {
                if (pressed) Frame.transform.SetAsLastSibling();
                Frame.gameObject.SetActive(pressed);
            }
            transform.localScale = pressed ? PressedScale : Vector3.one;
        }
    }
}

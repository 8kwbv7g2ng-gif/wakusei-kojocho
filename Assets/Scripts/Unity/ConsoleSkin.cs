using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 新核の画面 (Claude Design「航法コンソール」: チェーン・スキルツリー・装飾品) の部品と色。
    /// 角は左上と右下だけを斜めに切る (モックの clip-path と同じ形)。絵はすべてコードで作る (画像ファイルを増やさない)。
    /// 色の役割: オレンジ = 押すもの・ゴール、ティール = 情報・選択中、ゴールド = ★・FEVER、赤 = 警告・削除だけ。
    /// </summary>
    public static class ConsoleSkin
    {
        // ---- 色 (モックの CSS のまま) ----
        public static readonly Color Bg = Hex(0x06121A);
        public static readonly Color Text = Hex(0xE8F3F1);
        public static readonly Color Sub = Hex(0x9BB6B4);
        public static readonly Color Dim = Hex(0x5D7A7B);
        public static readonly Color Teal = Hex(0x46D6C8);
        public static readonly Color TealDeep = Hex(0x3A9C98);
        public static readonly Color TealFill = Hex(0x11605D);
        public static readonly Color Orange = Hex(0xFF8A3D);
        public static readonly Color OrangeFill = new Color(1f, 0.541f, 0.239f, 0.12f);
        public static readonly Color Gold = Hex(0xFFD36B);
        public static readonly Color SlowRed = Hex(0xFF8F84);
        public static readonly Color SlowFill = new Color(1f, 0.561f, 0.518f, 0.10f);
        public static readonly Color Line = Hex(0x1E4850);
        public static readonly Color Cell = Hex(0x0B1F27);
        // 工程の色 (Issue #343。デザインのモック design-mock-puzzle-board で追加、ユーザー承認済み)。設備の面と左上の札だけに使う。Lv の色 (枠・Lv の札) とは役割を分ける
        public static readonly Color StageMine = Hex(0x7FE0A8);
        public static readonly Color StageSmelt = Hex(0xD9A066);
        public static readonly Color StageProcess = Hex(0x7FC8FF);
        public static readonly Color StageAssemble = Hex(0xB59BFF);
        // 機械の絵の配管・接続口の金具 (モックの機械の絵と同じ。暗い縁と鉄色)
        public static readonly Color MachineInk = Hex(0x0A1418);
        public static readonly Color MachineIron = Hex(0x5F6E74);
        public static readonly Color Well = Hex(0x0A1A22);
        public static readonly Color WaitFill = Hex(0x1A343B);
        public static readonly Color PanelFill = new Color(8 / 255f, 24 / 255f, 32 / 255f, 0.86f);
        public static readonly Color Belt = Hex(0x13232A);
        public static readonly Color BeltStripe = Hex(0x1F3A42);
        public static readonly Color EmptyDash = Hex(0x24505A);
        public static readonly Color Scrim = new Color(3 / 255f, 9 / 255f, 12 / 255f, 0.74f);

        public static Color Hex(int rgb, float a = 1f)
            => new Color(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f, a);

        // ---- 設備のレベル色 (Issue #52 の追加決定: Lv1 鉄 → Lv2 青 → Lv3 紫 → Lv4 桃 → Lv5 以上 虹) ----

        public struct LevelLook
        {
            public Color Frame, FillTop, FillBottom, BadgeText, Glow;
            public float GlowAlpha;
            public bool Rainbow;
        }

        public static LevelLook Level(int tier)
        {
            switch (Mathf.Clamp(tier, 1, 5))
            {
                case 1: return new LevelLook { Frame = Hex(0x8A9AA4), FillTop = Hex(0x1A2A30), FillBottom = Hex(0x0F1E24), BadgeText = Hex(0x0A1418), Glow = Hex(0x8A9AA4), GlowAlpha = 0.18f };
                case 2: return new LevelLook { Frame = Hex(0x5C9CFF), FillTop = Hex(0x15294A), FillBottom = Hex(0x0E1C2E), BadgeText = Hex(0x06121A), Glow = Hex(0x5C9CFF), GlowAlpha = 0.40f };
                case 3: return new LevelLook { Frame = Hex(0xB07CFF), FillTop = Hex(0x2A1C48), FillBottom = Hex(0x180F2C), BadgeText = Hex(0x14081F), Glow = Hex(0xB07CFF), GlowAlpha = 0.50f };
                case 4: return new LevelLook { Frame = Hex(0xFF7AC6), FillTop = Hex(0x3A1A33), FillBottom = Hex(0x22101E), BadgeText = Hex(0x1F0816), Glow = Hex(0xFF7AC6), GlowAlpha = 0.55f };
                default: return new LevelLook { Frame = Hex(0xFFF3B0), FillTop = Hex(0x2A2340), FillBottom = Hex(0x15122A), BadgeText = Hex(0x14081F), Glow = Hex(0xC8AAFF), GlowAlpha = 0.65f, Rainbow = true };
            }
        }

        /// <summary>虹 (Lv5 以上) の今の色。位置 phase をずらすと、枠の場所ごとに色が流れて見える。</summary>
        public static Color RainbowAt(float time, float phase)
        {
            // モックのグラデーションの色 (桃 → 薄黄 → 水色 → 青 → 紫 → 桃) をゆっくり巡る (4秒で1周)
            Color[] stops = { Hex(0xFF9BD0), Hex(0xFFF3B0), Hex(0x9FE8FF), Hex(0x5C9CFF), Hex(0xB07CFF) };
            float t = Mathf.Repeat(time / 4f + phase, 1f) * stops.Length;
            int i = (int)t;
            return Color.Lerp(stops[i % stops.Length], stops[(i + 1) % stops.Length], t - i);
        }

        // ---- 形 (9スライス。白で作り、Image.color で色を付ける) ----

        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        /// <summary>左上と右下を cut だけ斜めに切った塗りの形。</summary>
        public static Sprite Cut(int cut) => Shape($"cut{cut}", cut, -1);

        /// <summary>同じ形の縁だけ (太さ thick)。</summary>
        public static Sprite CutRing(int cut, int thick) => Shape($"ring{cut}:{thick}", cut, thick);

        private static Sprite Shape(string key, int cut, int thick)
        {
            if (Cache.TryGetValue(key, out var s)) return s;
            int border = cut + Mathf.Max(2, thick) + 2, size = border * 2 + 2;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = CutDistance(x + 0.5f, y + 0.5f, size, cut);
                float a = Mathf.Clamp01(0.5f - d);
                if (thick > 0) a *= Mathf.Clamp01(d + thick + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            s = Make(px, size, size, new Vector4(border, border, border, border), FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>形の外までの距離 (内側は負)。テクスチャは下が y=0 なので、左上 = (0, size)。</summary>
        private static float CutDistance(float x, float y, int size, int cut)
        {
            float top = size - y, left = x, right = size - x, bottom = y;
            float d = -Mathf.Min(Mathf.Min(top, bottom), Mathf.Min(left, right));
            // 左上の斜め: x + (size - y) >= cut の外側は削る
            float tl = (cut - (left + top)) / 1.41421f;
            float br = (cut - (right + bottom)) / 1.41421f;
            return Mathf.Max(d, Mathf.Max(tl, br));
        }

        /// <summary>点線の枠 (タイル貼りで繰り返す。空き枠の「＋ 空き」用)。</summary>
        public static Sprite Dashed()
        {
            const string key = "dashed";
            if (Cache.TryGetValue(key, out var s)) return s;
            // 16x16、縁 2px。縁の上を 6px 描いて 4px 空ける
            const int size = 20, t = 2;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool edgeX = x < t || x >= size - t, edgeY = y < t || y >= size - t;
                bool on = (edgeY && x % 10 < 6) || (edgeX && y % 10 < 6);
                px[y * size + x] = on ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
            s = Make(px, size, size, new Vector4(t, t, t, t), FilterMode.Point, TextureWrapMode.Repeat);
            Cache[key] = s;
            return s;
        }

        /// <summary>ぼんやりした光 (四角の周りに広がる。発光の表現。9スライス)。</summary>
        public static Sprite Glow()
        {
            const string key = "glow";
            if (Cache.TryGetValue(key, out var s)) return s;
            const int size = 64, b = 24;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Max(b - (x + 0.5f), (x + 0.5f) - (size - b)));
                float dy = Mathf.Max(0, Mathf.Max(b - (y + 0.5f), (y + 0.5f) - (size - b)));
                float d = Mathf.Sqrt(dx * dx + dy * dy) / b;
                float a = Mathf.Clamp01(1f - d);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * a * 255f));
            }
            s = Make(px, size, size, new Vector4(b, b, b, b), FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>丸 (惑星の印・選択の番号)。</summary>
        public static Sprite Disc()
        {
            const string key = "disc";
            if (Cache.TryGetValue(key, out var s)) return s;
            const int size = 64;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - size / 2f, dy = y + 0.5f - size / 2f;
                float a = Mathf.Clamp01(size / 2f - Mathf.Sqrt(dx * dx + dy * dy));
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            s = Make(px, size, size, Vector4.zero, FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>右向きの三角 (ベルトの流れの「▶▶」。フォントに ▶ が無いので絵で出す)。</summary>
        public static Sprite RightTriangle()
        {
            const string key = "tri-right";
            if (Cache.TryGetValue(key, out var s)) return s;
            const int size = 32;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // 左辺 (x=2) から右の頂点 (x=size-2, まん中) へ細くなる。縁は 1px ぼかす
                float fx = x + 0.5f, fy = Mathf.Abs(y + 0.5f - size / 2f);
                float half = (size - 2 - fx) / (size - 4) * (size / 2f - 1);
                float a = fx < 2 ? 0 : Mathf.Clamp01(half - fy + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            s = Make(px, size, size, Vector4.zero, FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>上から下への2色の塗り (設備タイルの中)。</summary>
        public static Sprite VerticalGradient(Color top, Color bottom)
        {
            string key = "vg" + ColorUtility.ToHtmlStringRGBA(top) + ColorUtility.ToHtmlStringRGBA(bottom);
            if (Cache.TryGetValue(key, out var s)) return s;
            const int h = 32;
            var px = new Color32[h * 2];
            for (int y = 0; y < h; y++)
            {
                var c = (Color32)Color.Lerp(bottom, top, y / (h - 1f));
                px[y * 2] = c; px[y * 2 + 1] = c;
            }
            s = Make(px, 2, h, Vector4.zero, FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>ベルトの縞 (横にタイル貼り)。</summary>
        public static Sprite BeltStripes()
        {
            const string key = "belt";
            if (Cache.TryGetValue(key, out var s)) return s;
            const int w = 16, h = 4;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = x >= 12 ? (Color32)BeltStripe : (Color32)Belt;
            s = Make(px, w, h, Vector4.zero, FilterMode.Point, TextureWrapMode.Repeat);
            Cache[key] = s;
            return s;
        }

        /// <summary>
        /// 丸の縁 (直径 size・太さ thick。ブラックホールの核の縁と広がる輪。Issue #272)。
        /// dashes が 1 以上なら縁を dashes 本の点線にする (線 6 割・すき間 4 割)。
        /// 大きさを変えて使うと縁の太さも変わるので、使う大きさに近い size で作る。
        /// </summary>
        public static Sprite Circle(int size, float thick, int dashes = 0)
        {
            string key = $"circle{size}:{thick}:{dashes}";
            if (Cache.TryGetValue(key, out var s)) return s;
            var px = new Color32[size * size];
            float r = size / 2f - 1f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - size / 2f, dy = y + 0.5f - size / 2f;
                float d = Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - (r - thick / 2f));
                float a = Mathf.Clamp01(thick / 2f + 0.5f - d);
                if (dashes > 0 && a > 0)
                {
                    float f = (Mathf.Atan2(dy, dx) / (Mathf.PI * 2f) + 1f) * dashes % 1f;
                    if (f > 0.6f) a = 0;
                }
                px[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
            }
            s = Make(px, size, size, Vector4.zero, FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>左が濃く右へ消える線 (尾を引く筋。左端を頭にして置く。Issue #272)。</summary>
        public static Sprite FadeLine()
        {
            const string key = "fadeline";
            if (Cache.TryGetValue(key, out var s)) return s;
            const int w = 64, h = 4;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt((1f - (x + 0.5f) / w) * 255f));
            s = Make(px, w, h, Vector4.zero, FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>横の破線 (32px で 18px 描いて 14px 空ける。繰り返して RawImage の uvRect で流す。Issue #272)。</summary>
        public static Sprite DashLine()
        {
            const string key = "dashline";
            if (Cache.TryGetValue(key, out var s)) return s;
            const int w = 32, h = 4;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)(x < 18 ? 255 : 0));
            s = Make(px, w, h, Vector4.zero, FilterMode.Point, TextureWrapMode.Repeat);
            Cache[key] = s;
            return s;
        }

        internal static Sprite Make(Color32[] px, int w, int h, Vector4 border, FilterMode filter,
            TextureWrapMode wrap = TextureWrapMode.Clamp)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = filter, wrapMode = wrap };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }

        // ---- 置き方 ----

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static Image Image(Transform parent, string name, Sprite sprite, Color color, bool sliced = true)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sprite == null ? UnityEngine.UI.Image.Type.Simple : sliced ? UnityEngine.UI.Image.Type.Sliced : UnityEngine.UI.Image.Type.Simple;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>左上を原点に、上から y・左から x の位置に w×h で置く (モックの座標をそのまま使う)。</summary>
        public static void Place(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>親いっぱい (内側に余白)。</summary>
        public static void Stretch(RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>パネル: 塗り (半透明) + ティールの細い縁 + 左上と右下の角に太い線 (モックの .panel の SVG と同じ)。</summary>
        public static Image Panel(Transform parent, string name, Color? fill = null, Color? edge = null, int cut = 14)
        {
            var bg = Image(parent, name, Cut(cut), fill ?? PanelFill);
            var e = Image(bg.transform, "Edge", CutRing(cut, 1), edge ?? TealDeep);
            Stretch(e.rectTransform);
            var corner = Image(bg.transform, "Corner", CornerSprite(cut), edge ?? TealDeep);
            Stretch(corner.rectTransform);
            return bg;
        }

        /// <summary>左上と右下の角だけ太い線 (長さ 36)。</summary>
        public static Sprite CornerSprite(int cut)
        {
            string key = "corner" + cut;
            if (Cache.TryGetValue(key, out var s)) return s;
            int len = 36, border = cut + len + 4, size = border * 2 + 2;
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float fx = x + 0.5f, fy = y + 0.5f;
                float d = CutDistance(fx, fy, size, cut);
                float ring = Mathf.Clamp01(0.5f - d) * Mathf.Clamp01(d + 3.5f);
                float topLeft = fx + (size - fy), bottomRight = (size - fx) + fy;
                bool near = topLeft <= cut + len || bottomRight <= cut + len;
                px[y * size + x] = new Color32(255, 255, 255, (byte)(near ? Mathf.RoundToInt(ring * 255f) : 0));
            }
            s = Make(px, size, size, new Vector4(border, border, border, border), FilterMode.Bilinear);
            Cache[key] = s;
            return s;
        }

        /// <summary>
        /// 字の大きさを字体 (PixelMplus12。12 ドット) のドットがそろう 12 の倍数に丸める (いちばん近い倍数、いちばん小さくて 12)。
        /// 字の大きさを入れる所はすべてここを通す。丸め方を変えるときはここだけ直す。
        /// 0 以下 (未設定) はそのまま。自動で縮める字 (Fit・enableAutoSizing) は、最大だけ丸めて最小は丸めない (狭い所で縮められるように。縮めたときだけ 12 の倍数から外れる)。
        /// </summary>
        public static float PixelSize(float size)
            => size <= 0f ? size : Mathf.Max(12f, Mathf.Floor(size / 12f + 0.5f) * 12f);

        /// <summary>
        /// 読む文字の指定の下限 (Issue #196)。1920x1080 の基準で 13〜17 と指定した文字は PixelSize で 12 になり、
        /// スマホでは 5pt ほどで読めなかったので、これ未満の指定は 18 (→ 24) に引き上げる。
        /// 飾りの記号 (◆ や ！ の小さな印) は対象外 (<see cref="Readable"/> を通さない)。
        /// </summary>
        public const float ReadableMin = 18f;

        /// <summary>自動で縮める字 (Fit) の下限。これより小さくは縮めない (変更前: 呼び出し側の指定どおり 9〜14 まで縮んだ)。</summary>
        public const float FitFloor = 18f;

        /// <summary>読む文字の大きさ指定 (<see cref="ReadableMin"/> より小さければ引き上げる)。</summary>
        public static float Readable(float size) => size <= 0f ? size : Mathf.Max(ReadableMin, size);

        public static TextMeshProUGUI Label(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, TMP_FontAsset font = null)
        {
            var rt = Rect(parent, name);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = ConsoleSkin.PixelSize(size);
            tmp.color = color;
            tmp.alignment = align;
            tmp.richText = true;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.raycastTarget = false;
            return tmp;
        }

        /// <summary>1行に収める: 枠より長ければ min まで縮める。</summary>
        public static void Fit(TextMeshProUGUI t, float min)
        {
            t.enableAutoSizing = true;
            t.fontSizeMax = ConsoleSkin.PixelSize(t.fontSize);
            t.fontSizeMin = Mathf.Min(Mathf.Max(min, FitFloor), t.fontSize); // 下限は FitFloor (Issue #196)
        }

        public enum ButtonKind { Primary, Normal, Chip, Ghost }

        /// <summary>
        /// ボタン3段階 (主要 72 / 通常 64 / 小 52): 主要 = オレンジの塗り・濃い文字、通常 = 暗い塗り・ティールの縁、
        /// 小 = 暗い塗り・灰の文字。押すと 2px 沈む。
        /// </summary>
        public static Button Button(Transform parent, string name, string label, ButtonKind kind, float fontSize,
            UnityEngine.Events.UnityAction onClick, TMP_FontAsset font)
        {
            var img = Image(parent, name, Cut(10), Color.white);
            img.raycastTarget = true;
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            var inner = Image(img.transform, "Fill", Cut(9), Color.white);
            Stretch(inner.rectTransform, 2, 2, 2, 2);
            var t = Label(img.transform, "Label", label, fontSize, Text, TextAlignmentOptions.Center, font);
            Stretch(t.rectTransform, 10, 2, 10, 2);
            Fit(t, Mathf.Max(14, fontSize - 8));
            if (onClick != null) btn.onClick.AddListener(onClick);
            img.gameObject.AddComponent<ConsoleButton>().Init(kind, img, inner, t);
            return btn;
        }

        public static void SetEnabled(Button b, bool on)
        {
            var cb = b != null ? b.GetComponent<ConsoleButton>() : null;
            if (cb != null) cb.SetEnabled(on);
        }

        public static void SetLabel(Button b, string text)
        {
            var t = b != null ? b.transform.Find("Label")?.GetComponent<TextMeshProUGUI>() : null;
            if (t != null && t.text != text) t.text = text;
        }
    }

    /// <summary>コンソールのボタンの見た目 (通常 / 押下 / 無効)。押下は 2px 沈めて塗りを暗くする。</summary>
    public sealed class ConsoleButton : MonoBehaviour, UnityEngine.EventSystems.IPointerDownHandler, UnityEngine.EventSystems.IPointerUpHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        private ConsoleSkin.ButtonKind _kind;
        private Image _edge, _fill;
        private TextMeshProUGUI _label;
        private bool _enabled = true, _pressed;
        private Vector2 _labelPos;

        public void Init(ConsoleSkin.ButtonKind kind, Image edge, Image fill, TextMeshProUGUI label)
        {
            _kind = kind; _edge = edge; _fill = fill; _label = label;
            _labelPos = label.rectTransform.anchoredPosition;
            Apply();
        }

        public void SetEnabled(bool on)
        {
            if (_enabled == on) return;
            _enabled = on;
            var b = GetComponent<Button>();
            if (b != null) b.interactable = on;
            Apply();
        }

        public void OnPointerDown(UnityEngine.EventSystems.PointerEventData e) { if (_enabled) { _pressed = true; Apply(); } }
        public void OnPointerUp(UnityEngine.EventSystems.PointerEventData e) { _pressed = false; Apply(); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { if (_pressed) { _pressed = false; Apply(); } }

        private void Apply()
        {
            Color edge, fill, text;
            switch (_kind)
            {
                case ConsoleSkin.ButtonKind.Primary:
                    edge = ConsoleSkin.Orange; fill = _pressed ? ConsoleSkin.Hex(0xD9661F) : ConsoleSkin.Hex(0xF88A44); text = ConsoleSkin.Hex(0x1B0E05);
                    if (!_enabled) { edge = ConsoleSkin.Hex(0x4A3A30); fill = ConsoleSkin.Hex(0x3A2E27); text = ConsoleSkin.Hex(0x8A7A70); }
                    break;
                case ConsoleSkin.ButtonKind.Chip:
                    edge = ConsoleSkin.Hex(0x24505A); fill = _pressed ? ConsoleSkin.Hex(0x08161C) : ConsoleSkin.Hex(0x0B1F27); text = ConsoleSkin.Sub;
                    if (!_enabled) { edge = ConsoleSkin.WaitFill; fill = ConsoleSkin.Hex(0x0A1A20); text = ConsoleSkin.Dim; }
                    break;
                case ConsoleSkin.ButtonKind.Ghost:
                    edge = ConsoleSkin.Line; fill = _pressed ? ConsoleSkin.Hex(0x08161C) : ConsoleSkin.Hex(0x0A1C24); text = ConsoleSkin.Text;
                    if (!_enabled) { edge = ConsoleSkin.WaitFill; fill = ConsoleSkin.Hex(0x0A1A20); text = ConsoleSkin.Dim; }
                    break;
                default:
                    edge = ConsoleSkin.TealDeep; fill = _pressed ? ConsoleSkin.Hex(0x08161C) : ConsoleSkin.Hex(0x0F2A32); text = ConsoleSkin.Text;
                    if (!_enabled) { edge = ConsoleSkin.WaitFill; fill = ConsoleSkin.Hex(0x0A1A20); text = ConsoleSkin.Dim; }
                    break;
            }
            if (_edge != null) _edge.color = edge;
            if (_fill != null) _fill.color = fill;
            if (_label != null)
            {
                _label.color = text;
                _label.rectTransform.anchoredPosition = _labelPos + (_pressed ? new Vector2(0, -2) : Vector2.zero);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 右下のアイコンボタン (設定 = 歯車・実績 = トロフィー・タイトルに戻る = ドア) の絵。
    /// 設定・実績・ドアは確定版のドット絵 (Resources/UiIcons) があればそれを使う。ピッケルとドリルは段ごとに色を付けるので手続きのまま。
    /// UiSkin の惑星アイコンと同じく、起動時に 64px の白いシルエットを手続きで描く (色はボタン側で付ける)。
    /// 縁は 4x4 のサンプリングでなめらかにする。
    /// </summary>
    public static class UiIcons
    {
        private const int N = 64;
        private const int SS = 4;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Gear() => Art("ui_settings") ?? Get("gear", IsGear);
        public static Sprite Trophy() => Art("ui_achievements") ?? Get("trophy", IsTrophy);
        public static Sprite Door() => Art("ui_exit") ?? Get("door", IsDoor);

        /// <summary>
        /// Issue #58 の確定版のドット絵 (Resources/UiIcons/ui_*.png。納品の @8x = 144px、色つき)。
        /// 無ければ null (手続きの白いシルエットに戻る)。色つきなので、使う側は IsArt なら白で塗る (色を掛けない)。
        /// </summary>
        private static Sprite Art(string name)
        {
            if (Cache.TryGetValue(name, out var cached)) return cached;
            var tex = Resources.Load<Texture2D>("UiIcons/" + name);
            Sprite sprite = null;
            if (tex != null)
            {
                tex.filterMode = FilterMode.Point; // ドットをにじませない
                sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
                sprite.name = "UiArt-" + name;
                ArtSprites.Add(sprite);
            }
            Cache[name] = sprite;
            return sprite;
        }

        private static readonly HashSet<Sprite> ArtSprites = new HashSet<Sprite>();

        /// <summary>色つきのドット絵か (ボタン側で色を掛けない)。</summary>
        public static bool IsArt(Sprite s) => s != null && ArtSprites.Contains(s);

        /// <summary>アイコンに掛ける色: ドット絵なら白 (そのままの色)、シルエットなら tint。</summary>
        public static Color TintFor(Sprite s, Color tint) => IsArt(s) ? Color.white : tint;
        /// <summary>ピッケル (フェーズ2: 掘るボタン。段ごとの色はボタン側で付ける)。</summary>
        public static Sprite Pickaxe() => Get("pickaxe", IsPickaxe);
        /// <summary>ドリル (ピッケルの最終段)。</summary>
        public static Sprite Drill() => Get("drill", IsDrill);

        // 座標は中心が (0,0)、y は上向き、範囲はおよそ -32..32

        private static bool IsGear(float x, float y)
        {
            float r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Atan2(y, x);
            float tooth = Mathf.Clamp01((Mathf.Cos(8f * a) - 0.15f) * 2.5f); // 歯 8 枚
            float outer = 20f + 7f * tooth;
            return r < outer && r > 8f;
        }

        private static bool IsTrophy(float x, float y)
        {
            float cy = (y - 24f) / 22f;
            bool cup = y <= 24f && y >= 2f && x * x / (17f * 17f) + cy * cy < 1f;
            bool handle = false;
            for (int sx = -1; sx <= 1; sx += 2)
            {
                float dx = x - sx * 17f, dy = y - 15f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > 5f && d < 9f && x * sx > 14f) handle = true;
            }
            bool stem = Mathf.Abs(x) < 3.5f && y >= -14f && y <= 4f;
            bool neck = Mathf.Abs(x) < 8f && y >= -16f && y <= -12f;
            bool foot = Mathf.Abs(x) < 13f && y >= -24f && y <= -15f;
            return cup || handle || stem || neck || foot;
        }

        private static bool IsDoor(float x, float y)
        {
            bool outer = x >= -27f && x <= 3f && y >= -27f && y <= 27f;
            bool inner = x >= -22f && x <= -2f && y >= -22f && y <= 22f;
            bool gap = x > -2f && x <= 3f && Mathf.Abs(y) < 9f; // 矢印が抜ける戸口
            bool shaft = x >= -14f && x <= 16f && Mathf.Abs(y) < 4f;
            bool head = x >= 12f && x <= 29f && Mathf.Abs(y) < (29f - x) * 0.8f;
            return (outer && !inner && !gap) || shaft || head;
        }

        private static bool IsPickaxe(float x, float y)
        {
            // 柄: 左下から右上への斜めの棒
            float u = (x + y) * 0.7071f, v = (y - x) * 0.7071f;
            bool handle = Mathf.Abs(v) < 3.4f && u > -38f && u < 22f;
            // 頭: 柄の延長線上 (左下) を中心にした弧。柄の先で太く、両端は細く尖る
            float dx = x + 7f, dy = y + 7f;
            float r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
            float along = Mathf.Abs(Mathf.DeltaAngle(a, 45f)) / 58f; // 0 = 柄の先、1 = 先端
            float thick = 6f * (1f - along * along) + 0.6f;
            bool head = along < 1f && Mathf.Abs(r - 29f) < thick;
            return handle || head;
        }

        private static bool IsDrill(float x, float y)
        {
            // 本体 (左の箱) + 先細りの刃 (右へ尖る) + 刃の溝
            bool body = x >= -28f && x <= -6f && Mathf.Abs(y) <= 13f;
            bool grip = x >= -22f && x <= -12f && y <= -13f && y >= -27f;
            float half = Mathf.Max(0f, 10f * (1f - (x + 6f) / 34f));
            bool bit = x > -6f && x < 28f && Mathf.Abs(y) < half;
            bool groove = bit && Mathf.Abs(Mathf.Repeat(x - y * 0.8f, 9f) - 4.5f) < 1.0f;
            return body || grip || (bit && !groove);
        }

        private static Sprite Get(string key, Func<float, float, bool> inside)
        {
            if (Cache.TryGetValue(key, out var cached)) return cached;
            var px = new Color32[N * N];
            for (int py = 0; py < N; py++)
            for (int pxi = 0; pxi < N; pxi++)
            {
                int hits = 0;
                for (int sy = 0; sy < SS; sy++)
                for (int sx = 0; sx < SS; sx++)
                {
                    float x = pxi + (sx + 0.5f) / SS - 32f;
                    float y = py + (sy + 0.5f) / SS - 32f; // テクスチャの行 0 が下なので y 上向きのまま
                    if (inside(x, y)) hits++;
                }
                px[py * N + pxi] = new Color32(255, 255, 255, (byte)(255 * hits / (SS * SS)));
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "UiIcon-" + key };
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sprite = Sprite.Create(tex, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            Cache[key] = sprite;
            return sprite;
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 右下のアイコンボタン (設定 = 歯車・実績 = トロフィー・タイトルに戻る = ドア) の絵。
    /// UiSkin の惑星アイコンと同じく、起動時に 64px の白いシルエットを手続きで描く (色はボタン側で付ける)。
    /// 縁は 4x4 のサンプリングでなめらかにする。
    /// </summary>
    public static class UiIcons
    {
        private const int N = 64;
        private const int SS = 4;
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();

        public static Sprite Gear() => Get("gear", IsGear);
        public static Sprite Trophy() => Get("trophy", IsTrophy);
        public static Sprite Door() => Get("door", IsDoor);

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

using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 脱出の打ち上げ演出の「差し替えパート」(Issue #182。提案 Tools/design-mock-escape-themes)。
    /// 共通パート (船・煙・カウントダウン・ブースター分離・ワープ。LineGame.EscapeShow.cs) は全惑星で同じで、
    /// ここでは空の色合い・パーティクルだけを惑星のテーマ Id (LineLayout.EscapeThemeId) で引いて入れ替える。
    /// Core は Id しか知らない。色・粒の数・動きはこのファイルにだけ置く (モックは「仮」なので数値はすべて仮)。
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>差し替えパートの中身 1 つ。Default は粒も色もなし = Issue #182 より前と同じ見た目。</summary>
        private sealed class EscapeTheme
        {
            public string Id;
            /// <summary>空にかぶせる色 (a が一番濃いときの濃さ。0 なら何もかぶせない)。</summary>
            public Color SkyTint;
            public int Count;
            public Color[] Colors = new Color[0];
            public float SizeMin, SizeMax;
            /// <summary>粒の動き (ステージの px/秒。y は下が +)。</summary>
            public float Vx, Vy;
            /// <summary>左右のゆれの幅 (px)。</summary>
            public float Sway;
            /// <summary>true なら雨のように速度の向きへ細長く伸ばす。</summary>
            public bool Streak;
            /// <summary>締めの効果音 (打ち上げの 5.0 秒)。専用の素材がまだ無いので、今は全テーマ null (提案の se_escape_* が揃ってから入れる)。</summary>
            public Sfx? EndSfx;
        }

        private const int MaxEscapeParticles = 64;
        /// <summary>締めの効果音を鳴らす位置 (6 秒に対する %。5.0 秒 = 83)。</summary>
        private const float EscapeThemeEndAt = 83f;

        // 色は ConsoleSkin のものだけ。ゴールドは「★・実績・レア」専用なので、粒には使わずオレンジ／ティールにしてある (要判断。spec.md の「色について」)
        private static readonly EscapeTheme[] EscapeThemes =
        {
            new EscapeTheme { Id = LineEscapeThemes.Default },
            // プロメテウス: 夜明けの灯 — ゆっくり昇る光の粒
            new EscapeTheme { Id = LineEscapeThemes.Dawn, SkyTint = Tint(S.Orange, 0.30f), Count = 36,
                Colors = new[] { S.Orange, S.Teal }, SizeMin = 3, SizeMax = 6, Vx = 0, Vy = -60, Sway = 14 },
            // グレイシア: オーロラ — ティールの空に降る氷の粒 (オーロラの帯は未実装)
            new EscapeTheme { Id = LineEscapeThemes.Aurora, SkyTint = Tint(S.Teal, 0.32f), Count = 24,
                Colors = new[] { S.Text }, SizeMin = 3, SizeMax = 6, Vx = 0, Vy = 40, Sway = 8 },
            // ヴォルカン: 噴火 — 速く吹き上がる火の粉と灰
            new EscapeTheme { Id = LineEscapeThemes.Eruption, SkyTint = Tint(S.Orange, 0.36f), Count = 48,
                Colors = new[] { S.Orange, S.Orange, S.Text, S.Dim }, SizeMin = 3, SizeMax = 7, Vx = 0, Vy = -260, Sway = 20 },
            // テンペスト: 嵐 — 斜めの雨 (稲妻は未実装)
            new EscapeTheme { Id = LineEscapeThemes.Storm, SkyTint = Tint(S.Dim, 0.40f), Count = 48,
                Colors = new[] { S.Teal }, SizeMin = 2, SizeMax = 3, Vx = -120, Vy = 900, Sway = 0, Streak = true },
            // エリュシオン: 光の花吹雪 — 左右にゆれながら降る花びら
            new EscapeTheme { Id = LineEscapeThemes.Blossom, SkyTint = Tint(S.Teal, 0.18f), Count = 30,
                Colors = new[] { S.Orange, S.Teal }, SizeMin = 6, SizeMax = 10, Vx = 0, Vy = 50, Sway = 40 },
        };

        private static Color Tint(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private static EscapeTheme FindEscapeTheme(string id)
        {
            string key = LineEscapeThemes.Normalize(id);
            foreach (var t in EscapeThemes) if (t.Id == key) return t;
            return EscapeThemes[0];
        }

        private sealed class ThemeParticle
        {
            public RectTransform Rect;
            public Image Image;
            public float X0, Y0, Phase, Speed, Size;
            public int ColorIndex;
        }

        private EscapeTheme _esTheme = EscapeThemes[0];
        private Image _esTint;
        private RectTransform _esThemeLayer;
        private readonly System.Collections.Generic.List<ThemeParticle> _esThemeParticles = new System.Collections.Generic.List<ThemeParticle>();

        /// <summary>空の色合いの層 (宇宙・星・光の筋の上、惑星の弧の下)。BuildEscapeShow から。</summary>
        private void BuildEscapeThemeTint()
        {
            _esTint = S.Image(_esStage, "ThemeTint", null, new Color(0, 0, 0, 0), false);
            S.Place(_esTint.rectTransform, 0, 0, StageW, StageH);
            _esTint.raycastTarget = false;
        }

        /// <summary>粒の入れ物と使い回しの粒 (街並みの上、ロケットの下)。BuildEscapeShow から。</summary>
        private void BuildEscapeThemeParticles()
        {
            _esThemeLayer = Group(_esStage, "ThemeParticles");
            var rng = new System.Random(182);
            for (int i = 0; i < MaxEscapeParticles; i++)
            {
                var pt = new ThemeParticle
                {
                    X0 = (float)rng.NextDouble() * StageW,
                    Y0 = (float)rng.NextDouble() * StageH,
                    Phase = (float)rng.NextDouble() * Mathf.PI * 2f,
                    Speed = 0.7f + 0.6f * (float)rng.NextDouble(),
                    Size = (float)rng.NextDouble(),
                    ColorIndex = rng.Next(1 << 16),
                };
                pt.Image = S.Image(_esThemeLayer, "Particle", S.Disc(), new Color(1, 1, 1, 0), false);
                pt.Image.raycastTarget = false;
                pt.Rect = pt.Image.rectTransform;
                pt.Rect.anchorMin = pt.Rect.anchorMax = new Vector2(0, 1);
                pt.Rect.pivot = new Vector2(0.5f, 0.5f);
                pt.Image.gameObject.SetActive(false);
                _esThemeParticles.Add(pt);
            }
        }

        /// <summary>演出を始めるとき、惑星のテーマに合わせて粒の形・数・色を決める (動きは PoseEscapeTheme)。</summary>
        private void SetEscapeTheme(string themeId)
        {
            _esTheme = FindEscapeTheme(themeId);
            for (int i = 0; i < _esThemeParticles.Count; i++)
            {
                var pt = _esThemeParticles[i];
                bool on = i < _esTheme.Count && _esTheme.Colors.Length > 0;
                pt.Image.gameObject.SetActive(on);
                if (!on) continue;
                float size = Mathf.Lerp(_esTheme.SizeMin, _esTheme.SizeMax, pt.Size);
                if (_esTheme.Streak)
                {
                    // 雨: 細長い四角を、動く向きにそろえる
                    pt.Image.sprite = null;
                    pt.Rect.sizeDelta = new Vector2(size, 60f + 50f * pt.Size);
                    pt.Rect.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(_esTheme.Vx, _esTheme.Vy) * Mathf.Rad2Deg);
                }
                else
                {
                    pt.Image.sprite = S.Disc();
                    pt.Rect.sizeDelta = new Vector2(size, size);
                    pt.Rect.localEulerAngles = Vector3.zero;
                }
                pt.Image.color = new Color(1, 1, 1, 0);
            }
        }

        /// <summary>差し替えパートの1コマ (PoseEscapeShow から)。p は 6 秒に対する %。動きを減らす設定では何も出さない。</summary>
        private void PoseEscapeTheme(float sec, float p, bool reduced)
        {
            var t = _esTheme;
            // 空の色: 地平から始まり、大気圏で暗くなっても惑星色がわずかに残る (spec の時間軸)
            float tintA = reduced ? 0f : t.SkyTint.a * Key(p, new float[] { 0, 5, 34, 64, 100 }, new float[] { 0, 1, 1, 0.4f, 0.25f });
            _esTint.color = new Color(t.SkyTint.r, t.SkyTint.g, t.SkyTint.b, tintA);

            // 粒: 点火のあとに現れ、大気圏で最大、ブースター分離で消えていく
            float env = reduced ? 0f : Key(p, new float[] { 25, 30, 42, 67, 80 }, new float[] { 0, 0.4f, 1, 1, 0 });
            for (int i = 0; i < _esThemeParticles.Count && i < t.Count; i++)
            {
                var pt = _esThemeParticles[i];
                if (!pt.Image.gameObject.activeSelf) continue;
                float x = Mathf.Repeat(pt.X0 + t.Vx * pt.Speed * sec + Mathf.Sin(sec * 1.6f * pt.Speed + pt.Phase) * t.Sway, StageW);
                float y = Mathf.Repeat(pt.Y0 + t.Vy * pt.Speed * sec, StageH);
                pt.Rect.anchoredPosition = new Vector2(x, -y);
                var c = t.Colors[pt.ColorIndex % t.Colors.Length];
                pt.Image.color = new Color(c.r, c.g, c.b, env * (t.Streak ? 0.55f : 0.85f));
            }
        }
    }
}

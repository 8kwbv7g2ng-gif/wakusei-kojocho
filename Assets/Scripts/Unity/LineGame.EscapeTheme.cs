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
            /// <summary>空の色 (上 → 地平。bg_planet* の絵から採った色で、ConsoleSkin にない。SkyTop.a が 0 なら何もかぶせない)。</summary>
            public Color SkyTop, SkyHorizon;
            /// <summary>グレイシアのオーロラの帯を出すか。</summary>
            public bool Aurora;
            /// <summary>テンペストの稲妻を出すか。</summary>
            public bool Lightning;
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

        private const int MaxEscapeParticles = 80; // (変更前 64。提案の粒の数: ヴォルカンが火の粉 56 + 灰 18)
        /// <summary>空の色をかぶせる一番濃いときの濃さ (背景の絵を隠しすぎない)。</summary>
        private const float SkyStrength = 0.5f;
        /// <summary>締めの効果音を鳴らす位置 (6 秒に対する %。5.0 秒 = 83)。</summary>
        private const float EscapeThemeEndAt = 83f;

        // 粒の色は ConsoleSkin のものだけ。ゴールドは「★・実績・レア」専用なので使わない (提案のゴールドなし案 A)。
        // 粒の数・動き・色の割合は提案 Tools/design-mock-escape-themes/spec.md の仮の値。
        private static readonly EscapeTheme[] EscapeThemes =
        {
            new EscapeTheme { Id = LineEscapeThemes.Default },
            // プロメテウス: 夜明けの灯 — ゆっくり昇る光の粒 (オレンジ 55 / 本文色 35 / ティール 10)
            new EscapeTheme { Id = LineEscapeThemes.Dawn, SkyTop = Hex(0x060B0F), SkyHorizon = Hex(0x261917), Count = 48,
                Colors = Mix((S.Orange, 11), (S.Text, 7), (S.Teal, 2)), SizeMin = 3, SizeMax = 6, Vx = 0, Vy = -60, Sway = 14 },
            // グレイシア: オーロラ — 氷の粒とオーロラの帯
            new EscapeTheme { Id = LineEscapeThemes.Aurora, SkyTop = Hex(0x040B12), SkyHorizon = Hex(0x0F283D), Count = 34, Aurora = true,
                Colors = new[] { S.Text }, SizeMin = 3, SizeMax = 6, Vx = 0, Vy = 40, Sway = 8 },
            // ヴォルカン: 噴火 — 速く吹き上がる火の粉 56 と灰 18 (灰は暗い色)
            new EscapeTheme { Id = LineEscapeThemes.Eruption, SkyTop = Hex(0x080405), SkyHorizon = Hex(0x220E0B), Count = 74,
                Colors = Mix((S.Orange, 12), (S.Text, 2), (S.Dim, 5)), SizeMin = 3, SizeMax = 7, Vx = 0, Vy = -260, Sway = 20 },
            // テンペスト: 嵐 — 斜めの雨と稲妻
            new EscapeTheme { Id = LineEscapeThemes.Storm, SkyTop = Hex(0x060619), SkyHorizon = Hex(0x161A3B), Count = 56, Lightning = true,
                Colors = new[] { S.Teal }, SizeMin = 2, SizeMax = 3, Vx = -120, Vy = 900, Sway = 0, Streak = true },
            // エリュシオン: 光の花吹雪 — 左右にゆれながら降る花びら (ティール 45 / 本文色 30 / 濃いティール 15 / オレンジ 10)
            new EscapeTheme { Id = LineEscapeThemes.Blossom, SkyTop = Hex(0x040C0E), SkyHorizon = Hex(0x0F392C), Count = 44,
                Colors = Mix((S.Teal, 9), (S.Text, 6), (S.TealDeep, 3), (S.Orange, 2)), SizeMin = 6, SizeMax = 10, Vx = 0, Vy = 50, Sway = 40 },
        };

        /// <summary>色を割合の個数ぶんくり返した並び (粒がこの並びから順に色をもらうので、割合どおりに混ざる)。</summary>
        private static Color[] Mix(params (Color color, int weight)[] parts)
        {
            var list = new System.Collections.Generic.List<Color>();
            foreach (var (color, weight) in parts)
                for (int i = 0; i < weight; i++) list.Add(color);
            return list.ToArray();
        }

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
        private Image _esTint, _esLightningFlash;
        private RectTransform _esAurora, _esLightning;
        private CanvasGroup _esAuroraGroup, _esLightningGroup;
        private readonly System.Collections.Generic.List<float> _esAuroraBaseX = new System.Collections.Generic.List<float>();
        private readonly System.Collections.Generic.List<RectTransform> _esAuroraStrands = new System.Collections.Generic.List<RectTransform>();
        private RectTransform _esThemeLayer;
        private readonly System.Collections.Generic.List<ThemeParticle> _esThemeParticles = new System.Collections.Generic.List<ThemeParticle>();

        /// <summary>空の色合いの層 (宇宙・星・光の筋の上、惑星の弧の下)。BuildEscapeShow から。</summary>
        private void BuildEscapeThemeTint()
        {
            _esTint = S.Image(_esStage, "ThemeTint", null, new Color(1, 1, 1, 0), false);
            S.Place(_esTint.rectTransform, 0, 0, StageW, StageH);
            _esTint.raycastTarget = false;
        }

        private const int AuroraCurtains = 6, AuroraStrandsPerCurtain = 7;

        /// <summary>
        /// オーロラの帯 (グレイシア。細い縦の帯 6 本 × すじ 7 本) と稲妻 (テンペスト) の部品。BuildEscapeShow から。
        /// オーロラは遠景の中 (宇宙に切り替わる動きと一緒に下へ流れる)、稲妻と白飛びは宇宙の上・ロケットの下。
        /// 出すかどうかはテーマ (SetEscapeTheme) が決めるので、ここでは全部作って隠しておく。
        /// </summary>
        private void BuildEscapeThemeFx()
        {
            // オーロラ: 上が透けて下が濃い縦の帯。Image の色でティール／濃いティール／本文色 (芯) に染める
            _esAurora = Group(_esFar, "Aurora");
            _esAuroraGroup = _esAurora.gameObject.AddComponent<CanvasGroup>();
            var fade = S.VerticalGradient(new Color(1, 1, 1, 0), Color.white);
            for (int c = 0; c < AuroraCurtains; c++)
                for (int j = 0; j < AuroraStrandsPerCurtain; j++)
                {
                    bool core = j == AuroraStrandsPerCurtain / 2;
                    var img = S.Image(_esAurora, "Strand", fade, core ? S.Text : (c % 2 == 0 ? S.Teal : S.TealDeep), false);
                    img.raycastTarget = false;
                    var rt = img.rectTransform;
                    // 帯 c のすじ j: 縦長 (幅 28px) で、すじごとに少しずつ高さをずらしてカーテンのひだにする
                    float x = 940 + c * 95 + (j - AuroraStrandsPerCurtain / 2) * 14;
                    float h = 420 + 80 * ((j * 37 + c * 11) % 7) / 6f;
                    S.Place(rt, x, 60, 28, h);
                    _esAuroraStrands.Add(rt);
                    _esAuroraBaseX.Add(rt.anchoredPosition.x); // ゆれの基準 (Place のあとの位置)
                }
            _esAuroraGroup.alpha = 0;
            _esAurora.gameObject.SetActive(false);

            // 稲妻: 7 区間の折れ線 (x≈1010〜1130) と枝 2 本。芯は本文色 10px、まわりはティールの光 26px
            _esLightning = Group(_esStage, "Lightning");
            _esLightningGroup = _esLightning.gameObject.AddComponent<CanvasGroup>();
            Vector2[] trunk = { new Vector2(1070, 0), new Vector2(1040, 120), new Vector2(1100, 210), new Vector2(1050, 330),
                                new Vector2(1120, 430), new Vector2(1075, 540), new Vector2(1010, 650), new Vector2(1060, 760) };
            Vector2[] branchA = { new Vector2(1100, 210), new Vector2(1160, 300), new Vector2(1150, 380) };
            Vector2[] branchB = { new Vector2(1050, 330), new Vector2(1000, 410), new Vector2(1015, 480) };
            foreach (var path in new[] { trunk, branchA, branchB })
                for (int i = 0; i + 1 < path.Length; i++)
                {
                    Bolt(path[i], path[i + 1], 26f, new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.35f));
                    Bolt(path[i], path[i + 1], 10f, S.Text);
                }
            _esLightningGroup.alpha = 0;
            _esLightning.gameObject.SetActive(false);

            // 稲妻の白飛び: ワープ用の _escapeFlash とは別の板 (同時に動いても混ざらないように)
            _esLightningFlash = S.Image(_esStage, "LightningFlash", null, new Color(S.Text.r, S.Text.g, S.Text.b, 0), false);
            S.Place(_esLightningFlash.rectTransform, 0, 0, StageW, StageH);
            _esLightningFlash.raycastTarget = false;
        }

        /// <summary>稲妻の1区間: 上の端 a から下の端 b へ、幅 width の細長い四角 (回して向きをそろえる)。</summary>
        private void Bolt(Vector2 a, Vector2 b, float width, Color color)
        {
            var img = S.Image(_esLightning, "Bolt", null, color, false);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(a.x, -a.y);
            var d = b - a;
            rt.sizeDelta = new Vector2(width, d.magnitude);
            rt.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg);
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
            _esTint.sprite = _esTheme.SkyTop.a > 0 ? S.VerticalGradient(_esTheme.SkyTop, _esTheme.SkyHorizon) : null;
            _esAurora.gameObject.SetActive(_esTheme.Aurora);
            _esLightning.gameObject.SetActive(_esTheme.Lightning);
            _esLightningFlash.color = new Color(S.Text.r, S.Text.g, S.Text.b, 0);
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
            float tintA = reduced || t.SkyTop.a <= 0 ? 0f : SkyStrength * Key(p, new float[] { 0, 5, 34, 64, 100 }, new float[] { 0, 1, 1, 0.4f, 0.25f });
            _esTint.color = new Color(1, 1, 1, tintA);

            // オーロラ: 14% に出始め → 34% で全開 → 63% まで保つ → 72% で消える。横に ±60px (6 秒で 1 往復) ゆれ、濃さは ±25% 脈打つ
            if (t.Aurora)
            {
                float pulse = 1f + 0.25f * Mathf.Sin(sec * Mathf.PI * 2f / 1.5f);
                _esAuroraGroup.alpha = reduced ? 0f : 0.5f * pulse * Key(p, new float[] { 14, 34, 63, 72 }, new float[] { 0, 1, 1, 0 });
                for (int i = 0; i < _esAuroraStrands.Count; i++)
                {
                    float sway = 60f * Mathf.Sin(sec * Mathf.PI * 2f / EscapeShowSeconds + i * 0.35f);
                    var rt = _esAuroraStrands[i];
                    rt.anchoredPosition = new Vector2(_esAuroraBaseX[i] + sway, rt.anchoredPosition.y);
                }
            }

            // 稲妻: 48% (約 2.9 秒) に 1 回だけ。本体と白飛び (最大 30%) の濃さの折れ線は提案どおり
            if (t.Lightning)
            {
                float[] lt = { 47.9f, 48f, 49.4f, 49.6f, 50.4f, 50.8f };
                _esLightningGroup.alpha = reduced ? 0f : Key(p, lt, new float[] { 0, 1, 1, 0.55f, 0.55f, 0 });
                float flash = reduced ? 0f : Key(p, lt, new float[] { 0, 0.30f, 0.08f, 0.08f, 0.18f, 0 });
                _esLightningFlash.color = new Color(S.Text.r, S.Text.g, S.Text.b, flash);
            }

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

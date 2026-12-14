using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 脱出の打ち上げ演出 (Issue #85。モック Tools/design-mock-escape)。6 秒で
    /// 点火 (3-2-1) → 離陸 (煙・揺れ) → 大気圏を上昇 (空が暗くなる) → ブースター分離 → 軌道に到達 (惑星の弧・「脱出！」) → ワープ (光の線・白く光る)。
    /// 発射台・地面・空はタイトル画面と同じ絵 (Title/title_*。1 ドット = 1px のドット絵を広げる)。ロケットはタイトルの絵から切り出したもの (Resources/Escape。Tools/make_escape_art.py)。
    /// 動きはモックの CSS の keyframes を、そのまま折れ線で写した (時刻は 6 秒に対する % )。
    /// 演出を減らす設定では、動かさずに打ち上げ前の絵と「脱出！」を 2 秒だけ出す。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float StageW = 1920f, StageH = 1080f;
        /// <summary>画面がステージより細いとき (縦長) に、まん中に寄せる x (ロケットが見える所)。</summary>
        private const float StageFocusX = 1180f;
        private const float RocketPivotX = 1324f, RocketPivotY = 576f;

        private RectTransform _esStage, _esFar, _esNear, _esRocket, _esBoostL, _esBoostR, _esFlame, _esFlameL, _esFlameR,
            _esGlow, _esOrbit, _esStreaks, _esWarp, _esCount, _esShout, _esHud;
        private CanvasGroup _esSpace, _esStars, _esStreakGroup, _esWarpGroup, _esCountGroup, _esShoutGroup, _esHudGroup, _esSkipGroup,
            _esFlameGroup, _esFlameLGroup, _esFlameRGroup, _esBoostLGroup, _esBoostRGroup, _esGlowGroup;
        private TextMeshProUGUI _esPhase, _esClock, _esAlt, _esSpd, _esCountText, _esSub;
        private readonly List<Puff> _esPuffs = new List<Puff>();
        private string _escapeFrom = "";
        private float _escapeLastP = -1f;
        /// <summary>プローブ用: 0 以上ならこの秒で止めて見せる (escape:at:秒)。</summary>
        private float _escapeFreeze = -1f;

        private sealed class Puff
        {
            public RectTransform Rect;
            public Image Image;
            public float X, Y, R, Dx, Dy, Delay;
            public Color Color;
        }

        private static readonly string[] EscapePhases = { "点火", "離陸", "大気圏を上昇", "ブースター分離", "軌道に到達", "ワープ" };

        // ---------------- 作る ----------------

        private void BuildEscapeShow()
        {
            _escapeShow = new GameObject("EscapeShow", typeof(RectTransform));
            _escapeShow.transform.SetParent(_canvasRoot, false);
            S.Stretch((RectTransform)_escapeShow.transform);
            var sky = _escapeShow.AddComponent<Image>();
            sky.color = Hex(0x02070A);
            var skip = _escapeShow.AddComponent<Button>();
            skip.transition = Selectable.Transition.None;
            skip.onClick.AddListener(SkipEscapeShow);

            // ステージ (1920x1080。画面を覆うように拡大して真ん中に置く。揺れはここを動かす)
            _esStage = S.Rect(_escapeShow.transform, "Stage");
            _esStage.anchorMin = _esStage.anchorMax = new Vector2(0.5f, 0.5f);
            _esStage.pivot = new Vector2(0.5f, 0.5f);
            _esStage.sizeDelta = new Vector2(StageW, StageH);

            // 遠景: 空・月・惑星・発射塔 (タイトルの絵)。ロケットのあった所は当て布で埋める
            _esFar = Group(_esStage, "Far");
            Raw(_esFar, "Back", "Title/title_back", 0, 0, StageW, StageH);
            Raw(_esFar, "Right", "Title/title_right", 0, 0, StageW, StageH);
            Raw(_esFar, "Patch", "Escape/escape_patch", 1212, 316, 222, 510);

            // 宇宙 (大気圏を抜けると空が暗くなる)・星・流れる光の筋
            var space = S.Image(_esStage, "Space", S.VerticalGradient(Hex(0x01040A), Hex(0x061A22)), Color.white, false);
            S.Place(space.rectTransform, 0, 0, StageW, StageH);
            _esSpace = space.gameObject.AddComponent<CanvasGroup>();
            var stars = Group(_esStage, "Stars");
            _esStars = stars.gameObject.AddComponent<CanvasGroup>();
            var rng = new System.Random(85);
            for (int i = 0; i < 140; i++)
            {
                float size = 1.5f + 2.5f * (float)rng.NextDouble();
                var st = S.Image(stars, "Star", S.Disc(), new Color(0.85f, 0.97f, 1f, 0.25f + 0.65f * (float)rng.NextDouble()), false);
                S.Place(st.rectTransform, (float)rng.NextDouble() * StageW, (float)rng.NextDouble() * StageH, size, size);
            }
            _esStreaks = Group(_esStage, "Streaks");
            _esStreakGroup = _esStreaks.gameObject.AddComponent<CanvasGroup>();
            for (int i = 0; i < 70; i++)
            {
                var sk = S.Image(_esStreaks, "Streak", null, new Color(0.75f, 1f, 0.96f, 0.15f + 0.3f * (float)rng.NextDouble()), false);
                S.Place(sk.rectTransform, (float)rng.NextDouble() * StageW, -1080f + (float)rng.NextDouble() * 2160f, 2, 100 + 160 * (float)rng.NextDouble());
            }

            BuildEscapeThemeTint(); // 差し替えパート: 空の色合い (LineGame.EscapeTheme.cs)

            // 軌道から見た惑星の弧 (下から上がってくる)
            _esOrbit = Group(_esStage, "Orbit");
            Raw(_esOrbit, "Planet", "Escape/escape_orbit", 0, 640, StageW, 440);

            // 近景: 街並み (タイトルの絵) と発射台の煙
            _esNear = Group(_esStage, "Near");
            Raw(_esNear, "City", "Title/title_front", 0, 0, StageW, StageH);
            var puffTex = Resources.Load<Texture2D>("Escape/escape_puff");
            var puffSprite = puffTex != null ? Sprite.Create(puffTex, new Rect(0, 0, puffTex.width, puffTex.height), new Vector2(0.5f, 0.5f)) : S.Disc();
            Color[] greys = { Hex(0x8FA0A4), Hex(0xC9D3D6), Hex(0xAEB9BC), Hex(0xE4E9E6) };
            for (int i = 0; i < 40; i++)
            {
                // モックの煙 (40 個) と同じ範囲の乱数: 発射台の下から左右へ広がって薄れる
                var p = new Puff
                {
                    X = 1285 + 76 * (float)rng.NextDouble(),
                    Y = 851 + 29 * (float)rng.NextDouble(),
                    R = 41 + 39 * (float)rng.NextDouble(),
                    Dx = (i % 2 == 0 ? 1 : -1) * (160 + 425 * (float)rng.NextDouble()),
                    Dy = -(24 + 136 * (float)rng.NextDouble()),
                    Delay = 0.62f + 1.58f * (float)rng.NextDouble(),
                    Color = greys[rng.Next(greys.Length)],
                };
                p.Image = S.Image(_esNear, "Puff", puffSprite, new Color(p.Color.r, p.Color.g, p.Color.b, 0), false);
                p.Rect = p.Image.rectTransform;
                p.Rect.anchorMin = p.Rect.anchorMax = new Vector2(0, 1);
                p.Rect.pivot = new Vector2(0.5f, 0.5f);
                p.Rect.sizeDelta = new Vector2(p.R * 2, p.R * 2);
                _esPuffs.Add(p);
            }

            BuildEscapeThemeParticles(); // 差し替えパート: 惑星ごとの粒 (街並みの上・ロケットの下)
            BuildEscapeThemeFx(); // 差し替えパート: オーロラ・稲妻 (遠景の中と、粒の上)

            // ロケット (ブースター・炎ごと、モックの回転の中心 (1324, 576) で動かす)
            _esRocket = Group(_esStage, "Rocket");
            _esRocket.pivot = new Vector2(RocketPivotX / StageW, 1f - RocketPivotY / StageH);
            _esGlow = Raw(_esRocket, "FlameGlow", null, 1324 - 150, 860 - 100, 300, 200);
            var glowImg = S.Image(_esGlow, "Glow", S.Glow(), new Color(1f, 0.54f, 0.24f, 0.55f), false);
            S.Stretch(glowImg.rectTransform);
            _esGlowGroup = _esGlow.gameObject.AddComponent<CanvasGroup>();
            _esFlameL = Raw(_esRocket, "FlameL", "Escape/escape_flame_small", 1254, 808, 28, 92, pivotTop: true);
            _esFlameLGroup = _esFlameL.gameObject.AddComponent<CanvasGroup>();
            _esFlameR = Raw(_esRocket, "FlameR", "Escape/escape_flame_small", 1366, 808, 28, 92, pivotTop: true);
            _esFlameRGroup = _esFlameR.gameObject.AddComponent<CanvasGroup>();
            _esFlame = Raw(_esRocket, "Flame", "Escape/escape_flame", 1284, 822, 80, 218, pivotTop: true);
            _esFlameGroup = _esFlame.gameObject.AddComponent<CanvasGroup>();
            // ブースター (左は絵のまま、右は左右反転)。炎はブースターと一緒に落ちる。細い帰還船 (胴 x 1284-1364) の両脇に付ける
            _esBoostL = Raw(_esRocket, "BoosterL", "Escape/escape_booster", 1252, 556, 32, 256, center: true);
            _esBoostLGroup = _esBoostL.gameObject.AddComponent<CanvasGroup>();
            _esBoostR = Raw(_esRocket, "BoosterR", "Escape/escape_booster", 1364, 556, 32, 256, center: true);
            _esBoostR.localScale = new Vector3(-1, 1, 1);
            _esBoostRGroup = _esBoostR.gameObject.AddComponent<CanvasGroup>();
            _esFlameL.SetParent(_esBoostL, true);
            _esFlameR.SetParent(_esBoostR, true);
            Raw(_esRocket, "Body", "Escape/escape_rocket", 1212, 316, 222, 510);

            // ワープの光の線 (右上の一点から放射状に)
            _esWarp = Group(_esStage, "Warp");
            _esWarp.pivot = new Vector2(1500f / StageW, 1f - 180f / StageH);
            _esWarpGroup = _esWarp.gameObject.AddComponent<CanvasGroup>();
            for (int i = 0; i < 46; i++)
            {
                float ang = (float)(rng.NextDouble() * Mathf.PI * 2);
                float r0 = 40 + 260 * (float)rng.NextDouble(), len = 300 + 500 * (float)rng.NextDouble();
                var ln = S.Image(_esWarp, "Line", null, new Color(0.91f, 1f, 0.98f, 0.3f + 0.6f * (float)rng.NextDouble()), false);
                var rt = ln.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
                rt.pivot = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(1500 + Mathf.Cos(ang) * r0, -(180 + Mathf.Sin(ang) * r0));
                rt.sizeDelta = new Vector2(len, 2 + rng.Next(3));
                rt.localEulerAngles = new Vector3(0, 0, -ang * Mathf.Rad2Deg);
            }

            // ---- 画面に重ねる文字 (ステージの拡大とは別。ノッチで隠れない範囲) ----
            var over = S.Rect(_escapeShow.transform, "Overlay");
            S.Stretch(over);
            var safe = ((RectTransform)_root);
            over.anchorMin = safe.anchorMin;
            over.anchorMax = safe.anchorMax;
            over.offsetMin = safe.offsetMin;
            over.offsetMax = safe.offsetMax;

            // 左上の計器: 脱出シーケンス / 工程 / T / 高度 / 速度
            var hud = S.Panel(over, "Hud", new Color(0.024f, 0.078f, 0.1f, 0.78f), S.Teal, 12);
            _esHud = hud.rectTransform;
            S.Place(_esHud, 40, 36, 540, 156);
            _esHudGroup = hud.gameObject.AddComponent<CanvasGroup>();
            var tag = S.Image(hud.transform, "Tag", S.Cut(6), Hex(0x11605D));
            S.Place(tag.rectTransform, 22, 18, 150, 30);
            var tagText = L(tag.transform, "Text", "脱出シーケンス", 16, Color.white, TextAlignmentOptions.Center);
            S.Stretch(tagText.rectTransform);
            var tl = L(hud.transform, "TLabel", "T", 20, S.Sub, TextAlignmentOptions.Right);
            S.Place(tl.rectTransform, 380, 18, 70, 30);
            _esClock = L(hud.transform, "Clock", "-3", 24, S.Text, TextAlignmentOptions.Right);
            S.Place(_esClock.rectTransform, 452, 16, 66, 32);
            _esPhase = L(hud.transform, "Phase", EscapePhases[0], 32, S.Text);
            S.Place(_esPhase.rectTransform, 22, 58, 496, 44);
            var al = L(hud.transform, "AltLabel", "高度", 20, S.Sub);
            S.Place(al.rectTransform, 22, 110, 50, 32);
            _esAlt = L(hud.transform, "Alt", "0", 28, S.Text, TextAlignmentOptions.Right);
            S.Place(_esAlt.rectTransform, 72, 106, 90, 36);
            var ak = L(hud.transform, "AltUnit", "km", 20, S.Sub);
            S.Place(ak.rectTransform, 170, 110, 50, 32);
            var sl = L(hud.transform, "SpdLabel", "速度", 20, S.Sub);
            S.Place(sl.rectTransform, 300, 110, 50, 32);
            _esSpd = L(hud.transform, "Spd", "0", 28, S.Text, TextAlignmentOptions.Right);
            S.Place(_esSpd.rectTransform, 350, 106, 80, 36);
            var su = L(hud.transform, "SpdUnit", "km/s", 20, S.Sub);
            S.Place(su.rectTransform, 438, 110, 80, 32);

            // 3-2-1 (画面の上寄り・まん中)
            _esCount = S.Rect(over, "Count");
            _esCount.anchorMin = _esCount.anchorMax = new Vector2(0.5f, 1f);
            _esCount.pivot = new Vector2(0.5f, 0.5f);
            _esCount.anchoredPosition = new Vector2(0, -440);
            _esCount.sizeDelta = new Vector2(400, 180);
            _esCountGroup = _esCount.gameObject.AddComponent<CanvasGroup>();
            _esCountText = L(_esCount, "Text", "3", 160, Hex(0xE8FFFA), TextAlignmentOptions.Center);
            S.Stretch(_esCountText.rectTransform);
            Shadow(_esCountText, Hex(0x0B3A3C));

            // 「脱出！」と「<惑星>を離れて、次の惑星へ」
            _esShout = S.Rect(over, "Shout");
            _esShout.anchorMin = new Vector2(0f, 0f);
            _esShout.anchorMax = new Vector2(1f, 0f);
            _esShout.pivot = new Vector2(0.5f, 0.5f);
            _esShout.anchoredPosition = new Vector2(0, 300);
            _esShout.sizeDelta = new Vector2(0, 320);
            _esShoutGroup = _esShout.gameObject.AddComponent<CanvasGroup>();
            var shout = L(_esShout, "Text", "脱出！", 150, Hex(0xFFB060), TextAlignmentOptions.Center);
            shout.characterSpacing = 12;
            S.Place(shout.rectTransform, 0, 0, 0, 170);
            shout.rectTransform.anchorMax = new Vector2(1, 1);
            shout.rectTransform.sizeDelta = new Vector2(0, 170);
            Shadow(shout, Hex(0xB04E18));
            _esSub = L(_esShout, "Sub", "", 28, Hex(0xCFF3EE), TextAlignmentOptions.Center);
            _esSub.characterSpacing = 6;
            _esSub.rectTransform.anchorMin = new Vector2(0, 1);
            _esSub.rectTransform.anchorMax = new Vector2(1, 1);
            _esSub.rectTransform.pivot = new Vector2(0.5f, 1);
            _esSub.rectTransform.anchoredPosition = new Vector2(0, -196);
            _esSub.rectTransform.sizeDelta = new Vector2(0, 44);

            var skipText = L(over, "Skip", "タップでスキップ", 20, S.Sub, TextAlignmentOptions.Right);
            skipText.rectTransform.anchorMin = skipText.rectTransform.anchorMax = new Vector2(1, 0);
            skipText.rectTransform.pivot = new Vector2(1, 0);
            skipText.rectTransform.anchoredPosition = new Vector2(-40, 36);
            skipText.rectTransform.sizeDelta = new Vector2(400, 32);
            _esSkipGroup = skipText.gameObject.AddComponent<CanvasGroup>();

            _escapeFlash = S.Image(_escapeShow.transform, "Flash", null, new Color(1, 1, 1, 0), false);
            S.Stretch(_escapeFlash.rectTransform);
            _escapeFlash.raycastTarget = false;
            BuildStarmap(); // 脱出のあとの星図 (LineGame.Starmap.cs)。白い光の下に置く
            _escapeShow.SetActive(false);
        }

        private static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f);

        private static void Shadow(TextMeshProUGUI t, Color c)
        {
            // 影の代わりに縁取り (TMP の下敷きはフォントのマテリアルを書き換えるので使わない)
            t.outlineWidth = 0.18f;
            t.outlineColor = c;
        }

        /// <summary>ステージいっぱいの入れ物 (中の部品は 1920x1080 のモックの座標で置く)。</summary>
        private static RectTransform Group(Transform parent, string name)
        {
            var rt = S.Rect(parent, name);
            S.Stretch(rt);
            return rt;
        }

        /// <summary>
        /// 絵 (Resources の path。null なら空の入れ物) を (x, y) に w×h で置く。
        /// pivotTop: 上辺の中央を中心にする (炎を下へ伸ばす)。center: 真ん中を中心にする (回して落とす)。
        /// </summary>
        private static RectTransform Raw(Transform parent, string name, string path, float x, float y, float w, float h,
            bool pivotTop = false, bool center = false)
        {
            var rt = S.Rect(parent, name);
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            var pivot = pivotTop ? new Vector2(0.5f, 1f) : center ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 1f);
            rt.pivot = pivot;
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x + pivot.x * w, -(y + (1 - pivot.y) * h));
            if (path != null)
            {
                var raw = rt.gameObject.AddComponent<RawImage>();
                raw.texture = Resources.Load<Texture2D>(path);
                raw.raycastTarget = false;
                if (raw.texture == null) raw.color = new Color(0, 0, 0, 0);
            }
            return rt;
        }

        // ---------------- 動かす ----------------

        /// <summary>折れ線 (times は 0..100 の %)。範囲の外は端の値。</summary>
        private static float Key(float p, float[] times, float[] values)
        {
            if (p <= times[0]) return values[0];
            for (int i = 1; i < times.Length; i++)
            {
                if (p <= times[i])
                {
                    float span = times[i] - times[i - 1];
                    float u = span <= 0 ? 1 : (p - times[i - 1]) / span;
                    return Mathf.Lerp(values[i - 1], values[i], u);
                }
            }
            return values[values.Length - 1];
        }

        private static readonly float[] RkT = { 0, 19, 20, 25, 40, 55, 70, 88, 94, 100 };
        private static readonly float[] RkX = { 0, 0, 0, 0, 0, -160, -300, -80, 60, 800 };
        private static readonly float[] RkY = { 0, 0, 2, -18, -230, -230, -200, -330, -420, -900 };
        private static readonly float[] RkRot = { 0, 0, 0, 0, 0, -4, 6, 28, 36, 36 };
        private static readonly float[] RkSx = { 1, 1, 1, 1, 1, 1, 0.8f, 0.42f, 0.36f, 0.3f };
        private static readonly float[] RkSy = { 1, 1, 1, 1, 1, 1, 0.8f, 0.42f, 0.36f, 1.6f };
        private static readonly float[] ShakeT = { 20, 21, 22, 23, 24, 25, 26, 27, 28, 30, 32, 34, 59, 60, 61, 62 };
        private static readonly float[] ShakeX = { 0, 6, -6, 5, -4, 4, -5, 3, -3, 2, -2, 0, 0, 3, -3, 0 };
        private static readonly float[] ShakeY = { 0, -4, 5, 4, -5, 3, 2, -3, 3, -2, 1, 0, 0, -2, 2, 0 };

        /// <summary>演出の1コマ。sec は始まってからの秒 (6 秒で終わり)。</summary>
        private void PoseEscapeShow(float sec, bool reduced)
        {
            float p = reduced ? 0f : Mathf.Clamp(sec / EscapeShowSeconds * 100f, 0f, 100f);
            float now = Time.unscaledTime;

            // ステージを画面に合わせる (覆うように拡大・縦長はロケットの辺りを真ん中に)
            var area = ((RectTransform)_canvasRoot).rect;
            float scale = Mathf.Max(area.width / StageW, area.height / StageH);
            float visibleW = area.width / scale;
            float cx = Mathf.Clamp(StageFocusX, visibleW / 2f, StageW - visibleW / 2f);
            float amp = reduced ? 0f : MotionPrefs.ShakeScale; // 設定「画面のゆれ」
            bool shake = amp > 0;
            float sx = shake ? Key(p, ShakeT, ShakeX) * amp : 0, sy = shake ? Key(p, ShakeT, ShakeY) * amp : 0;
            _esStage.localScale = new Vector3(scale, scale, 1);
            _esStage.anchoredPosition = new Vector2((StageW / 2f - cx + sx) * scale, -sy * scale);

            _esFar.anchoredPosition = new Vector2(0, -Key(p, new float[] { 22, 70 }, new float[] { 0, 360 }));
            _esNear.anchoredPosition = new Vector2(0, -Key(p, new float[] { 22, 40, 68 }, new float[] { 0, 140, 1300 }));
            _esSpace.alpha = Key(p, new float[] { 34, 64 }, new float[] { 0, 1 });
            _esStars.alpha = Key(p, new float[] { 40, 66 }, new float[] { 0, 1 });
            _esStreaks.anchoredPosition = new Vector2(0, -Key(p, new float[] { 36, 68, 74 }, new float[] { -1080, 0, 200 }));
            _esStreakGroup.alpha = Key(p, new float[] { 36, 42, 68, 74 }, new float[] { 0, 1, 1, 0 });
            _esOrbit.anchoredPosition = new Vector2(0, -Key(p, new float[] { 60, 82 }, new float[] { 700, 0 }));

            // ロケット
            _esRocket.anchoredPosition = new Vector2(Key(p, RkT, RkX), -Key(p, RkT, RkY));
            _esRocket.localEulerAngles = new Vector3(0, 0, -Key(p, RkT, RkRot));
            _esRocket.localScale = new Vector3(Key(p, RkT, RkSx), Key(p, RkT, RkSy), 1);
            // ブースター分離 (60% から外へ回りながら落ちる)
            var bt = new float[] { 60, 72, 80 };
            _esBoostL.anchoredPosition = new Vector2(1252 + 16 + Key(p, bt, new float[] { 0, -140, -220 }), -(556 + 128) - Key(p, bt, new float[] { 0, 360, 620 }));
            _esBoostL.localEulerAngles = new Vector3(0, 0, Key(p, bt, new float[] { 0, 38, 60 }));
            _esBoostLGroup.alpha = Key(p, new float[] { 72, 80 }, new float[] { 1, 0 });
            _esBoostR.anchoredPosition = new Vector2(1364 + 16 + Key(p, bt, new float[] { 0, 140, 220 }), -(556 + 128) - Key(p, bt, new float[] { 0, 380, 640 }));
            _esBoostR.localEulerAngles = new Vector3(0, 0, -Key(p, bt, new float[] { 0, 38, 60 }));
            _esBoostRGroup.alpha = _esBoostLGroup.alpha;
            // 炎 (本体: 点火で小さく → 離陸で大きく → ワープでさらに伸びる。ブースター: 分離で消える)。ちらつきは 0.06 秒ごと
            bool flick = !reduced && Mathf.Repeat(now, 0.12f) > 0.06f;
            float fm = Key(p, new float[] { 6, 10, 19, 22, 40, 86, 92, 100 }, new float[] { 0, 0.25f, 0.35f, 1.25f, 1.1f, 0.9f, 1.6f, 2.4f });
            _esFlame.localScale = new Vector3(flick ? 0.92f : 1f, fm, 1);
            _esFlameGroup.alpha = Key(p, new float[] { 6, 10 }, new float[] { 0, 1 }) * (flick ? 0.75f : 1f);
            float fb = Key(p, new float[] { 8, 12, 22, 60, 62 }, new float[] { 0, 0.3f, 1.2f, 1f, 0 });
            _esFlameL.localScale = _esFlameR.localScale = new Vector3(1, fb, 1);
            _esFlameLGroup.alpha = _esFlameRGroup.alpha = Key(p, new float[] { 8, 12, 60, 62 }, new float[] { 0, 1, 1, 0 });
            _esGlowGroup.alpha = Key(p, new float[] { 6, 10 }, new float[] { 0, 1 }) * (!reduced && Mathf.Repeat(now, 0.2f) > 0.1f ? 0.5f : 1f);

            // 煙 (2.6 秒で広がって消える。始まりは 0.62〜2.2 秒)
            foreach (var pf in _esPuffs)
            {
                float u = reduced ? -1 : (sec - pf.Delay) / 2.6f;
                if (u < 0 || u > 1) { pf.Image.color = new Color(pf.Color.r, pf.Color.g, pf.Color.b, 0); continue; }
                float a = u < 0.12f ? u / 0.12f * 0.85f : Mathf.Lerp(0.85f, 0f, (u - 0.12f) / 0.88f);
                pf.Image.color = new Color(pf.Color.r, pf.Color.g, pf.Color.b, a);
                pf.Rect.anchoredPosition = new Vector2(pf.X + pf.Dx * u, -(pf.Y + pf.Dy * u));
                float s = Mathf.Lerp(0.3f, 3.6f, u);
                pf.Rect.localScale = new Vector3(s, s, 1);
            }

            // ワープ・白い光
            _esWarpGroup.alpha = Key(p, new float[] { 88, 94 }, new float[] { 0, 1 });
            float ws = Key(p, new float[] { 88, 100 }, new float[] { 0.6f, 1.6f });
            _esWarp.localScale = new Vector3(ws, ws, 1);
            _escapeFlash.color = new Color(1, 1, 1, Key(p, new float[] { 92, 100 }, new float[] { 0, 1 }));

            // 計器
            _esHudGroup.alpha = reduced ? 1 : Key(p, new float[] { 0, 5, 92, 100 }, new float[] { 0, 1, 1, 0 });
            _esHud.anchoredPosition = new Vector2(40 + (reduced ? 0 : Key(p, new float[] { 0, 5 }, new float[] { -30, 0 })), -36);
            int phase = reduced ? 5 : p < 20 ? 0 : p < 40 ? 1 : p < 60 ? 2 : p < 70 ? 3 : p < 90 ? 4 : 5;
            _esPhase.text = EscapePhases[phase];
            int tt = reduced ? 5 : Mathf.FloorToInt(Key(p, new float[] { 0, 20, 100 }, new float[] { -3, 0, 5 }) + 1e-3f);
            _esClock.text = tt > 0 ? "+" + tt : tt.ToString();
            _esAlt.text = Mathf.FloorToInt(reduced ? 999 : Key(p, new float[] { 20, 40, 70, 90, 100 }, new float[] { 0, 12, 180, 420, 999 })).ToString();
            _esSpd.text = Mathf.FloorToInt(reduced ? 11 : Key(p, new float[] { 20, 40, 70, 100 }, new float[] { 0, 1, 7, 11 })).ToString();

            // 3-2-1
            int n = p < 7 ? 3 : p < 14 ? 2 : p < 20 ? 1 : 0;
            if (reduced) n = 0;
            _esCountGroup.alpha = n == 0 ? 0 : 1;
            if (n > 0)
            {
                _esCountText.text = n.ToString();
                float start = n == 3 ? 0 : n == 2 ? 7 : 14;
                float cs = Mathf.Lerp(1.4f, 1f, Mathf.Clamp01((p - start) / 1f));
                _esCount.localScale = new Vector3(cs, cs, 1);
            }

            // 「脱出！」
            float sa = reduced ? 1 : Key(p, new float[] { 71, 74, 90, 95 }, new float[] { 0, 1, 1, 0 });
            float ss = reduced ? 1 : Key(p, new float[] { 71, 74, 76, 90, 95 }, new float[] { 0.7f, 1.12f, 1f, 1f, 1.05f });
            _esShoutGroup.alpha = sa;
            _esShout.localScale = new Vector3(ss, ss, 1);
            _esShout.anchoredPosition = new Vector2(0, 300 - (reduced ? 0 : Key(p, new float[] { 71, 74 }, new float[] { 30, 0 })));
            _esSkipGroup.alpha = reduced ? 0.8f : Key(p, new float[] { 16, 20 }, new float[] { 0, 0.8f });

            PoseEscapeTheme(sec, p, reduced);

            // 音 (時刻を越えたときに1回)
            if (!reduced && _escapeFreeze < 0)
            {
                float last = _escapeLastP;
                if (Crossed(last, p, 0)) Sound(Sfx.Countdown);
                if (Crossed(last, p, 7)) Sound(Sfx.Countdown);
                if (Crossed(last, p, 14)) Sound(Sfx.Countdown);
                if (Crossed(last, p, 20)) { Sound(Sfx.Liftoff); Haptics.Buzz(true); }
                if (Crossed(last, p, 60)) Sound(Sfx.Separate);
                if (Crossed(last, p, 88)) Sound(Sfx.Warp);
                if (_esTheme.EndSfx.HasValue && Crossed(last, p, EscapeThemeEndAt)) Sound(_esTheme.EndSfx.Value); // 惑星ごとの締めの音 (差し替えパート)
            }
            _escapeLastP = p;
        }

        private static bool Crossed(float last, float p, float at) => (last < at || (at == 0 && last < 0)) && p >= at;

        /// <summary>演出を始める (StartEscape から)。from は離れる惑星の名前、themeId は差し替えパートの Id (LineEscapeThemes)。</summary>
        private void BeginEscapeShow(string from, string themeId)
        {
            _escapeFrom = from;
            SetEscapeTheme(themeId);
            _esSub.text = $"{from}を離れて、次の惑星へ";
            _escapeLastP = -1f;
            _escapeFreeze = -1f;
            PoseEscapeShow(0f, MotionPrefs.Reduced);
        }
    }
}

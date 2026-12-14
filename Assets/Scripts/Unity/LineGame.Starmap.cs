using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 脱出の打ち上げのあとに見せる星図 (Issue #182 の土台 C1。モック Tools/design-mock-escape-starmap)。
    /// 脱出のたびに今の惑星から次の惑星へ線が 1 本伸び、5 本目で輪が閉じる。初めてエリュシオンから脱出した回だけ、
    /// 輪が閉じる瞬間にゴールドの ★ を出す (shared-decisions の「脱出演出の色」)。
    /// 何を描くか (線の本数・輪・★・記録) は Core の <see cref="LineStarmap"/> が決め、ここは表示と時間だけ。
    /// 時間・座標・色はモックの提案 (仮)。動きを減らす設定では、最初から終わった状態を出し、白い光も使わない。
    /// </summary>
    public sealed partial class LineGame
    {
        // ---- 時間 (星図の頭 = 打ち上げのワープの白い光が真っ白になった瞬間から。秒。仮) ----
        private const float SmFadeIn = 0.2f, SmFadeInEnd = 0.4f, SmFlashOut = 0.4f;
        private const float SmGrowStart = 0.6f, SmDotsPerSecond = 100f;
        private const float SmPopSeconds = 0.15f, SmAfterArrive = 1.2f;
        private const float SmLightSeconds = 0.6f, SmLightDots = 24f;
        private const float SmTextAt = 2.2f, SmStarGap = 0.2f, SmStarPop = 0.08f;
        private const float SmFirstFadeStart = 4.2f, SmFirstEnd = 4.5f, SmRingEnd = 3.2f;
        private const float SmReducedNormal = 2.0f, SmReducedFirst = 3.0f, SmReducedRing = 2.0f;
        private const float SmTapGuard = 0.5f, SmStarTapGuardEnd = 2.9f;

        // ---- 座標 (まとまり 800x1040 の中。台紙は (20,112) の 760x760。惑星は家の形で、5 本とも縦・横・45 度) ----
        private const float SmBlockW = 800f, SmBlockH = 1040f, SmPanelX = 20f, SmPanelY = 112f, SmPanelSize = 760f;
        private const float SmDotStep = 4f, SmDot = 8f, SmPlanetSize = 72f;
        private static readonly Vector2[] SmPlanetCenter =
        {
            new Vector2(180, 600), new Vector2(180, 340), new Vector2(380, 140), new Vector2(580, 340), new Vector2(580, 600),
        };
        /// <summary>名前を置く向き: 0 下 / 1 左 / 2 上 / 3 右。</summary>
        private static readonly int[] SmNameSide = { 0, 1, 2, 3, 0 };
        /// <summary>背景の絵から切り抜く範囲 (x, y, 幅, 高さ。1920x1080 の絵の上)。</summary>
        private static readonly Rect[] SmTileCrop =
        {
            new Rect(900, 100, 600, 600), new Rect(1050, 0, 600, 600), new Rect(1320, 420, 600, 600),
            new Rect(865, 175, 600, 600), new Rect(820, 300, 600, 600),
        };
        private static readonly string[] SmStarBig =
        {
            ".....G.....", ".....G.....", "....GGG....", "....GGG....", "GGGGGGGGGGG", ".GGGGGGGGG.",
            "..GGGGGGG..", "...GGGGG...", "...GGGGG...", "..GGG.GGG..", ".GG.....GG.",
        };
        private static readonly string[] SmStarSmall = { "...G...", "..GGG..", "GGGGGGG", ".GGGGG.", "..GGG..", ".GG.GG.", ".G...G." };

        private sealed class SmPlanetView
        {
            public RectTransform Root;
            public Image Border, Tint;
            public RawImage Tile;
            public TextMeshProUGUI Fog, Name;
        }

        private GameObject _starmap;
        private RectTransform _smBlock;
        private CanvasGroup _smGroup, _smHintGroup, _smStarGroup;
        private TextMeshProUGUI _smChip, _smTitle, _smCount, _smRingText;
        private RectTransform[] _smStars;
        private RectTransform _smHead;
        private readonly SmPlanetView[] _smPlanets = new SmPlanetView[5];
        private readonly List<Image>[] _smDots = new List<Image>[5];
        private readonly Vector2[][] _smDotPos = new Vector2[5][];

        private LineStarmapView _starmapView;
        private float _starmapAt = -1f;
        private bool StarmapOpen => _starmapAt >= 0f;

        // ---------------- 作る ----------------

        /// <summary>星図の部品 (BuildEscapeShow から。最初は隠しておく)。打ち上げの絵の上・白い光の下に置く。</summary>
        private void BuildStarmap()
        {
            _starmap = new GameObject("Starmap", typeof(RectTransform));
            _starmap.transform.SetParent(_escapeShow.transform, false);
            S.Stretch((RectTransform)_starmap.transform);
            var bg = _starmap.AddComponent<Image>();
            bg.color = S.Bg;
            bg.raycastTarget = false; // タップは打ち上げと同じ入れ物 (_escapeShow の Button) で受ける
            // 背景の細かい星 (frontier-map に合わせた TealDeep の 3px 角。70 個)
            var rng = new System.Random(1812);
            var stars = S.Rect(_starmap.transform, "Stars");
            S.Stretch(stars);
            for (int i = 0; i < 70; i++)
            {
                var st = S.Image(stars, "Star", null, new Color(S.TealDeep.r, S.TealDeep.g, S.TealDeep.b, 0.35f), false);
                st.rectTransform.anchorMin = st.rectTransform.anchorMax = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                st.rectTransform.sizeDelta = new Vector2(3, 3);
            }

            _smBlock = S.Rect(_starmap.transform, "Block");
            _smBlock.anchorMin = _smBlock.anchorMax = new Vector2(0.5f, 0.5f);
            _smBlock.pivot = new Vector2(0.5f, 0.5f);
            _smBlock.sizeDelta = new Vector2(SmBlockW, SmBlockH);
            _smGroup = _smBlock.gameObject.AddComponent<CanvasGroup>();

            var chip = S.Panel(_smBlock, "Chip", S.Cell, S.Teal, 6);
            S.Place(chip.rectTransform, 20, 16, 120, 48);
            _smChip = L(chip.transform, "Text", "1周目", 24, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_smChip.rectTransform);
            _smTitle = L(_smBlock, "Title", "", 32, S.Text, TextAlignmentOptions.Center);
            S.Place(_smTitle.rectTransform, 150, 12, 630, 48);

            var panel = S.Panel(_smBlock, "Panel", S.PanelFill, S.Line, 16);
            S.Place(panel.rectTransform, SmPanelX, SmPanelY, SmPanelSize, SmPanelSize);

            // 線 (辺ごとにドットを作っておき、色と数だけ出し入れする)
            for (int e = 0; e < 5; e++)
            {
                var a = SmPlanetCenter[e];
                var b = SmPlanetCenter[(e + 1) % 5];
                var d = b - a;
                int n = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y)) / SmDotStep);
                _smDots[e] = new List<Image>();
                _smDotPos[e] = new Vector2[n];
                for (int i = 0; i < n; i++)
                {
                    var pos = a + d * ((i + 1f) / n) + new Vector2(SmPanelX, SmPanelY);
                    _smDotPos[e][i] = pos;
                    var dot = S.Image(_smBlock, "Dot", null, Color.clear, false);
                    CenterAt(dot.rectTransform, pos, SmDot);
                    _smDots[e].Add(dot);
                }
            }
            var head = S.Image(_smBlock, "Head", null, S.Text, false);
            _smHead = head.rectTransform;
            CenterAt(_smHead, Vector2.zero, 12f);
            _smHead.gameObject.SetActive(false);

            // 惑星 (タイル・枠・名前)
            for (int i = 0; i < 5; i++)
            {
                var v = new SmPlanetView();
                v.Root = S.Rect(_smBlock, "Planet" + i);
                CenterAt(v.Root, SmPlanetCenter[i] + new Vector2(SmPanelX, SmPanelY), SmPlanetSize);
                v.Border = S.Image(v.Root, "Border", S.Cut(10), S.Teal);
                S.Stretch(v.Border.rectTransform);
                var tileRt = S.Rect(v.Root, "Tile");
                S.Stretch(tileRt, 4, 4, 4, 4);
                v.Tile = tileRt.gameObject.AddComponent<RawImage>();
                v.Tile.raycastTarget = false;
                var tex = IconLibrary.Background(i);
                v.Tile.texture = tex;
                var c = SmTileCrop[i];
                v.Tile.uvRect = new Rect(c.x / 1920f, 1f - (c.y + c.height) / 1080f, c.width / 1920f, c.height / 1080f);
                v.Tint = S.Image(v.Root, "Tint", null, Color.clear, false);
                S.Stretch(v.Tint.rectTransform, 4, 4, 4, 4);
                v.Fog = L(v.Root, "Fog", "？", 28, S.Dim, TextAlignmentOptions.Center);
                S.Stretch(v.Fog.rectTransform);
                v.Name = L(_smBlock, "Name" + i, LineLayouts.PlanetName(i), 24, S.Text, SmNameSide[i] == 1 ? TextAlignmentOptions.Right
                    : SmNameSide[i] == 3 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center);
                var cc = SmPlanetCenter[i] + new Vector2(SmPanelX, SmPanelY);
                const float nw = 190f, nh = 34f, gap = SmPlanetSize / 2f + 10f;
                switch (SmNameSide[i])
                {
                    case 0: S.Place(v.Name.rectTransform, cc.x - nw / 2, cc.y + gap, nw, nh); break;
                    case 1: S.Place(v.Name.rectTransform, cc.x - gap - nw, cc.y - nh / 2, nw, nh); break;
                    case 2: S.Place(v.Name.rectTransform, cc.x - nw / 2, cc.y - gap - nh, nw, nh); break;
                    default: S.Place(v.Name.rectTransform, cc.x + gap, cc.y - nh / 2, nw, nh); break;
                }
                _smPlanets[i] = v;
            }

            // 下の字・ヒント
            _smCount = L(_smBlock, "Count", "", 24, S.Sub, TextAlignmentOptions.Center);
            S.Place(_smCount.rectTransform, 100, 924, 600, 36);
            var hint = L(_smBlock, "Hint", "タップでさきへ", 16, S.Dim, TextAlignmentOptions.Center);
            S.Place(hint.rectTransform, 100, 988, 600, 28);
            _smHintGroup = hint.gameObject.AddComponent<CanvasGroup>();

            // ★ (ゴールドを使うのはこの 3 つだけ。光・縁取り・影は付けない) と「1周つながった」
            var starLayer = S.Rect(_smBlock, "StarLayer");
            S.Stretch(starLayer);
            _smStarGroup = starLayer.gameObject.AddComponent<CanvasGroup>();
            _smStars = new RectTransform[3];
            var big = PixelSprite(SmStarBig);
            var small = PixelSprite(SmStarSmall);
            var spots = new[] { (big, 11, new Vector2(400, 492)), (small, 7, new Vector2(316, 582)), (small, 7, new Vector2(484, 582)) };
            for (int i = 0; i < 3; i++)
            {
                var (tex, dots, c) = spots[i];
                var raw = S.Rect(starLayer, "StarMark" + i);
                CenterAt(raw, c, dots * 8f);
                var ri = raw.gameObject.AddComponent<RawImage>();
                ri.texture = tex;
                ri.raycastTarget = false;
                _smStars[i] = raw;
            }
            _smRingText = L(starLayer, "RingText", "1周つながった", 28, S.Text, TextAlignmentOptions.Center);
            S.Place(_smRingText.rectTransform, 100, 644, 600, 40);
            _starmap.SetActive(false);
        }

        private static void CenterAt(RectTransform rt, Vector2 pos, float size)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(pos.x, -pos.y);
            rt.sizeDelta = new Vector2(size, size);
        }

        /// <summary>文字列のドット絵 (G = ゴールド) → ボケない (Point) テクスチャ。</summary>
        private static Texture2D PixelSprite(string[] rows)
        {
            int h = rows.Length, w = rows[0].Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    tex.SetPixel(x, h - 1 - y, rows[y][x] == 'G' ? S.Gold : Color.clear);
            tex.Apply();
            return tex;
        }

        // ---------------- 時間 ----------------

        private int SmEdge => _starmapView.LinesDrawn - 1;
        private float SmGrowSeconds => _smDotPos[SmEdge].Length / SmDotsPerSecond;
        private float SmArriveAt => SmGrowStart + SmGrowSeconds;
        private float SmEnd
        {
            get
            {
                bool reduced = MotionPrefs.Reduced;
                if (_starmapView.FirstRing) return reduced ? SmReducedFirst : SmFirstEnd;
                if (_starmapView.RingCloses) return reduced ? SmReducedRing : SmRingEnd;
                return reduced ? SmReducedNormal : SmArriveAt + SmAfterArrive;
            }
        }

        /// <summary>星図を始める (打ち上げが終わった・タップで飛ばしたとき)。打ち上げの絵は止めたまま、上に重ねる。</summary>
        private void BeginStarmap()
        {
            if (_starmap == null || _starmapAt >= 0f) return;
            _starmapAt = Time.unscaledTime;
            _starmap.SetActive(true);
            _starmap.transform.SetSiblingIndex(_escapeFlash.transform.GetSiblingIndex()); // 白い光 (ワープ) は星図の上に残す
            _smChip.text = $"{_starmapView.Lap}周目";
            PoseStarmap(0f);
        }

        private void HideStarmap()
        {
            _starmapAt = -1f;
            if (_starmap != null) _starmap.SetActive(false);
        }

        /// <summary>演出 (UpdateEscapeShow から)。終わりまで来たら惑星の紹介へ。</summary>
        private void UpdateStarmap()
        {
            float t = Time.unscaledTime - _starmapAt;
            PoseStarmap(t);
            if (t >= SmEnd) ShowIntro();
        }

        /// <summary>タップ: 線が伸びている途中なら着いた所 (輪が閉じる初回は ★ まで) へ、着いたあとなら紹介へ。</summary>
        private void SkipStarmap()
        {
            float t = Time.unscaledTime - _starmapAt;
            if (t < SmTapGuard) return; // 打ち上げを飛ばしたタップで、星図まで飛ばさない
            if (MotionPrefs.Reduced) { ShowIntro(); return; }
            if (t < SmArriveAt)
            {
                _starmapAt = Time.unscaledTime - (_starmapView.FirstRing ? SmTextAt + 2 * SmStarGap + 0.1f : SmArriveAt);
                return;
            }
            if (_starmapView.FirstRing && t < SmStarTapGuardEnd) return; // ★ が出るひと呼吸のあいだはタップを受けない
            ShowIntro();
        }

        // ---------------- 動かす ----------------

        private void PoseStarmap(float t)
        {
            bool reduced = MotionPrefs.Reduced;
            var v = _starmapView;
            float tt = reduced ? 99f : t; // 動きを減らす設定は、最初から終わった状態
            var area = ((RectTransform)_canvasRoot).rect;
            float scale = Mathf.Min(area.width / SmBlockW, area.height / SmBlockH) * 0.98f;
            _smBlock.localScale = new Vector3(scale, scale, 1);

            _smGroup.alpha = reduced ? 1f : Key(t, new float[] { SmFadeIn, SmFadeInEnd }, new float[] { 0, 1 });
            _escapeFlash.color = new Color(1, 1, 1, reduced ? 0f : Key(t, new float[] { 0, SmFlashOut }, new float[] { 1, 0 })); // 動きを減らす設定は白い光なし

            int edge = SmEdge;
            int n = _smDotPos[edge].Length;
            float grown = reduced ? 1f : Mathf.Clamp01((t - SmGrowStart) / SmGrowSeconds);
            bool arrived = tt >= SmArriveAt;
            float lightT = v.RingCloses && !reduced ? (t - SmArriveAt) / SmLightSeconds : -1f;
            if (v.RingCloses && reduced) lightT = -1f;

            // 線: 今の周で引いた辺は Teal、伸びている辺は Orange、記録は Dim の実線、これから引く 1 本は EmptyDash の破線
            int total = 0;
            for (int e = 0; e < 5; e++) total += _smDotPos[e].Length;
            int before = 0;
            for (int e = 0; e < 5; e++)
            {
                bool run = e < v.LinesDrawn;
                bool rec = e < v.RecordLines;
                bool previewEdge = e == v.LinesDrawn && !rec && !v.RingCloses;
                int len = _smDotPos[e].Length;
                int lit = e < edge ? len : e == edge ? Mathf.CeilToInt(grown * len) : 0;
                for (int i = 0; i < len; i++)
                {
                    var dot = _smDots[e][i];
                    Color c = Color.clear;
                    float size = SmDot;
                    bool drawn = run && i < lit;
                    if (drawn) c = (e == edge && !arrived) ? S.Orange : S.Teal;
                    else if (rec) c = S.Dim;
                    else if ((run || previewEdge) && !drawn) { c = (i % 4 < 2) ? S.EmptyDash : Color.clear; size = 4f; }
                    // 輪が閉じる光: 24 ドット幅の窓が輪を一周する
                    if (lightT >= 0f && lightT <= 1f && drawn)
                    {
                        float pos = lightT * (total + SmLightDots) - SmLightDots;
                        float g = before + i;
                        if (g >= pos && g < pos + SmLightDots) c = S.Text;
                    }
                    dot.color = c;
                    dot.rectTransform.sizeDelta = new Vector2(size, size);
                }
                before += len;
            }
            bool growing = !reduced && t >= SmGrowStart && grown < 1f;
            _smHead.gameObject.SetActive(growing);
            if (growing)
            {
                int k = Mathf.Clamp(Mathf.CeilToInt(grown * n) - 1, 0, n - 1);
                _smHead.anchoredPosition = new Vector2(_smDotPos[edge][k].x, -_smDotPos[edge][k].y);
            }

            // 惑星
            int fromIdx = v.From % 5, toIdx = v.To % 5;
            for (int i = 0; i < 5; i++)
            {
                var p = _smPlanets[i];
                bool own = i <= fromIdx || (v.RingCloses && i == 0);
                bool isTo = i == toIdx;
                bool rec = i < v.RecordPlanets;
                string state = isTo && arrived ? "cur" : own ? "own" : rec ? "rec" : "fog";
                if (isTo && !arrived) state = rec || own ? (own ? "own" : "rec") : "fog";
                Color border = S.Teal, tint = new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.28f);
                bool fog = false;
                switch (state)
                {
                    case "cur":
                        float blink = reduced ? 1f : (Mathf.Repeat(t - SmArriveAt, 1.4f) < 0.7f ? 1f : 0.25f);
                        border = new Color(S.Orange.r, S.Orange.g, S.Orange.b, blink);
                        tint = S.OrangeFill;
                        break;
                    case "rec": border = S.Dim; tint = new Color(S.Bg.r, S.Bg.g, S.Bg.b, 0.55f); break;
                    case "fog": fog = true; border = S.EmptyDash; break;
                }
                p.Border.color = border;
                p.Tint.color = fog ? S.Cell : tint;
                p.Tile.enabled = !fog;
                p.Fog.gameObject.SetActive(fog);
                bool known = !fog;
                p.Name.text = known ? LineLayouts.PlanetName(i) : "？？？";
                p.Name.color = state == "rec" ? S.Sub : known ? S.Text : S.Dim;
                float pop = 1f;
                if (isTo && !reduced && t >= SmArriveAt && t < SmArriveAt + SmPopSeconds)
                {
                    float u = (t - SmArriveAt) / SmPopSeconds;
                    pop = u < 0.33f ? 1.06f : u < 0.66f ? 1.12f : 1.06f;
                }
                p.Root.localScale = new Vector3(pop, pop, 1);
            }

            // 見出し・下の字・ヒント
            string fromName = LineLayouts.PlanetName(fromIdx);
            string toName = arrived || _smPlanets[toIdx].Tile.enabled || toIdx <= fromIdx ? LineLayouts.PlanetName(toIdx) : "？？？";
            _smTitle.text = $"{fromName} → {toName}";
            _smCount.text = (v.Lap >= 2 ? $"{v.Lap}周目　" : "") + $"つながった線 {v.LinesDrawn} / 5";
            _smHintGroup.alpha = arrived ? 1f : 0f;

            // ★ と文字 (輪が閉じる回だけ。★ は初めてエリュシオンから脱出した回だけ)
            bool text = v.RingCloses && tt >= SmTextAt;
            float fade = reduced ? 1f : v.FirstRing ? Key(t, new float[] { SmFirstFadeStart, SmFirstEnd }, new float[] { 1, 0 }) : 1f;
            _smStarGroup.alpha = text ? fade : 0f;
            _smRingText.text = $"{v.Lap}周つながった";
            for (int i = 0; i < 3; i++)
            {
                bool on = v.FirstRing && tt >= SmTextAt + i * SmStarGap;
                _smStars[i].gameObject.SetActive(on);
                if (!on) continue;
                float u = reduced ? 1f : (t - (SmTextAt + i * SmStarGap)) / SmStarPop;
                float s = u < 1f ? 0.5f : u < 2f ? 1.25f : 1f;
                _smStars[i].localScale = new Vector3(s, s, 1);
            }
            _smRingText.gameObject.SetActive(text);
        }
    }
}

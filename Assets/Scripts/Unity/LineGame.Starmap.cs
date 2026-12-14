using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 脱出したあとの星図 (Issue #182。仕様 Tools/design-mock-escape-starmap/spec.md)。打ち上げ → ワープの白い光 → 星図 → 次の惑星の紹介。
    /// 5 惑星を家の形に並べ、脱出のたびに線が 1 本伸びる。5 本で輪が閉じ、初めて閉じた回だけ★3 つ。
    /// 何を描くか (記録の線・惑星の見え方・★の条件) は Core の <see cref="LineStarmap"/>。ここは時間・座標・色と表示だけ。
    /// 決定 (2026-12-14): 酸素切れでやり直したあとは最遠到達まで薄く残す (案B) / 動きを減らす設定では白い光を出さない /
    /// 長さはふだん約 2.4 秒・初回の輪 4.5 秒のまま、タップで飛ばせる。
    /// 工場は止めたまま (_s = null)。セーブは変えない (脱出は星図の前に保存済み)。音は未決なので鳴らさない。
    /// </summary>
    public sealed partial class LineGame
    {
        // ---- 時間 (秒。星図の頭 = ワープの白い光が真っ白になった瞬間) ----
        private const float SmFlashOut = 0.4f;          // 白い光がひく
        private const float SmFadeFrom = 0.2f, SmFadeTo = 0.4f; // 台紙・線・惑星が出る
        private const float SmLineStart = 0.6f;         // 線が伸び始める
        private const float SmDotsPerSecond = 100f;     // 線の速さ (ドット / 秒)
        private const float SmAfterArrive = 1.2f;       // ふだんの回: 着いてから紹介まで
        private const float SmBounceStep = 0.05f;       // 着いた惑星の弾み 1 コマ
        private const float SmRevealStep = 0.05f;       // 「？」から絵が出る 1 コマ
        private const float SmRevealBounceDelay = 0.10f; // 「？」の着地だけ、弾みを遅らせる
        private const float SmNameSwap = 0.15f;         // 「？？？」が名前に変わる
        private const float SmBlinkPeriod = 1.4f, SmBlinkDim = 0.25f; // いまいる惑星の点滅枠
        private const float SmLoopSeconds = 0.6f;       // 光が輪を一周
        private const int SmLoopWindow = 24;            // 光の窓の幅 (ドット)
        private const float SmStarStep = 0.2f, SmStarBounceStep = 0.08f; // ★の間隔・弾み 1 コマ
        private const float SmStarFadeFrom = 4.2f, SmFirstLoopEnd = 4.5f; // 初回の輪: ★と字が消える・紹介へ (決定: 4.5 秒のまま)
        private const float SmLaterLoopEnd = 3.2f;      // 2 周目以降の輪 (★なし)
        private const float SmReducedNormal = 2.0f, SmReducedFirstLoop = 3.0f, SmReducedLaterLoop = 2.0f; // 動きを減らす設定の長さ
        private const float SmTapLockAfterSkip = 0.5f;  // 打ち上げを飛ばして来たとき、同じタップで星図まで飛ばさない
        private const float SmStarTapLock = 0.3f;       // ★が出てからひと呼吸はタップを受けない

        // ---- 大きさ (まとまり 800x1040・台紙 760x760。座標はすべて 4 の倍数) ----
        private const float SmGroupW = 800f, SmGroupH = 1040f, SmFit = 0.98f;
        private const float SmBoardX = 20f, SmBoardY = 112f, SmBoardSize = 760f;
        private const float SmDot = 8f, SmStep = 4f, SmHead = 12f, SmDash = 4f;
        private const float SmPlanet = 72f;
        private const int SmBgDots = 70;

        /// <summary>惑星 0〜4 の中心 (台紙の中)。家の形にして、5 本とも縦・横・45 度のまっすぐな線にした。</summary>
        private static readonly Vector2[] SmPos = { new Vector2(180, 600), new Vector2(180, 340), new Vector2(380, 140), new Vector2(580, 340), new Vector2(580, 600) };
        /// <summary>名前の置き場所 (0 下・1 左・2 上・3 右)。</summary>
        private static readonly int[] SmNameSide = { 0, 1, 2, 3, 0 };
        private static readonly string[] SmTile = { "Backgrounds/bg_planet", "Backgrounds/bg_planet_1", "Backgrounds/bg_planet_2", "Backgrounds/bg_planet_3", "Backgrounds/bg_planet_4" };
        /// <summary>背景の絵 (1920x1080) から切り抜く所 (x, y, 幅, 高さ。上が y=0)。</summary>
        private static readonly RectInt[] SmCrop = { new RectInt(900, 100, 600, 600), new RectInt(1050, 0, 600, 600), new RectInt(1320, 420, 600, 600), new RectInt(865, 175, 600, 600), new RectInt(820, 300, 600, 600) };
        private static readonly float[] SmBounce = { 1.06f, 1.12f, 1.06f, 1f };
        private static readonly float[] SmCover = { 52f, 32f, 16f, 0f }; // 「？」の覆いの高さ (72 から)
        private static readonly float[] SmStarBounce = { 0.5f, 1.25f, 1f };
        private static readonly Vector2[] SmStarPos = { new Vector2(380, 380), new Vector2(296, 470), new Vector2(464, 470) };
        private static readonly Vector2 SmLoopTextPos = new Vector2(380, 548);

        private static readonly string[] SmStarBig =
        {
            ".....G.....", ".....G.....", "....GGG....", "....GGG....", "GGGGGGGGGGG", ".GGGGGGGGG.",
            "..GGGGGGG..", "...GGGGG...", "...GGGGG...", "..GGG.GGG..", ".GG.....GG.",
        };
        private static readonly string[] SmStarSmall = { "...G...", "..GGG..", "GGGGGGG", ".GGGGG.", "..GGG..", ".GG.GG.", ".G...G." };

        private sealed class SmPlanetView
        {
            public RectTransform Root;
            public Image Tint, Fog, Border, Cover;
            public TextMeshProUGUI FogMark, CoverMark, Name;
            public StarmapPlanetState Shown = (StarmapPlanetState)(-1);
        }

        private GameObject _starmap;
        private RectTransform _smGroup, _smHeadDot;
        private CanvasGroup _smContent, _smLoopGroup;
        private Image _smFlash;
        private TextMeshProUGUI _smChip, _smTitle, _smCaption, _smHint, _smLoopText;
        private readonly List<Image>[] _smOwn = new List<Image>[5];
        private readonly RectTransform[] _smRecord = new RectTransform[5], _smPreview = new RectTransform[5];
        private readonly SmPlanetView[] _smPlanets = new SmPlanetView[5];
        private readonly RectTransform[] _smStars = new RectTransform[3];
        private readonly List<Image> _smRing = new List<Image>();
        private LineStarmap _smPlan;
        private float _smAt = -1f, _smTapAfter;
        /// <summary>プローブ用: 0 以上ならこの秒で止めて見せる (starmap:at:秒)。</summary>
        private float _smFreeze = -1f;
        private bool _smReduced, _smFlashOn;
        private int _smShownDots = -1;

        private bool StarmapOpen => _starmap != null && _starmap.activeSelf;

        // ---------------- 作る ----------------

        private void BuildStarmap()
        {
            _starmap = new GameObject("Starmap", typeof(RectTransform));
            _starmap.transform.SetParent(_canvasRoot, false);
            S.Stretch((RectTransform)_starmap.transform);
            var bg = _starmap.AddComponent<Image>();
            bg.color = S.Bg;
            var tap = _starmap.AddComponent<Button>();
            tap.transition = Selectable.Transition.None;
            tap.onClick.AddListener(TapStarmap);

            // 背景の星 (TealDeep の 3px 角。画面のどこでも同じ並びになるよう、種を決めて散らす)
            var sky = S.Rect(_starmap.transform, "Sky");
            S.Stretch(sky);
            var rng = new System.Random(182);
            var skyColor = new Color(S.TealDeep.r, S.TealDeep.g, S.TealDeep.b, 0.35f);
            for (int i = 0; i < SmBgDots; i++)
            {
                var d = S.Image(sky, "Star" + i, null, skyColor);
                var rt = d.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(3, 3);
            }

            // まとまり (800x1040。画面にぴったり収めて真ん中に)
            _smGroup = S.Rect(_starmap.transform, "Group");
            _smGroup.anchorMin = _smGroup.anchorMax = _smGroup.pivot = new Vector2(0.5f, 0.5f);
            _smGroup.sizeDelta = new Vector2(SmGroupW, SmGroupH);
            _smContent = _smGroup.gameObject.AddComponent<CanvasGroup>();
            _smContent.blocksRaycasts = false;
            var g = _smGroup.transform;

            // 周回のチップ・見出し
            var chip = S.Panel(g, "Chip", S.Cell, S.Teal, 6);
            S.Place(chip.rectTransform, 20, 16, 120, 48);
            _smChip = L(chip.transform, "Text", "1周目", 24, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_smChip.rectTransform);
            _smTitle = L(g, "Title", "", 32, S.Text, TextAlignmentOptions.Bottom);
            S.Place(_smTitle.rectTransform, 160, 8, 480, 48);
            S.Fit(_smTitle, 18);

            // 台紙 (格子は入れない: α0.05 では縦長でほぼ見えない。Design 第4弾「入れなくてもよい」)
            var board = S.Panel(g, "Board", S.PanelFill, S.Line, 16);
            S.Place(board.rectTransform, SmBoardX, SmBoardY, SmBoardSize, SmBoardSize);
            var b = board.transform;

            // 線: 下から 予告の破線 → 記録 (Dim) → 今の周 (Teal / 伸びている間は Orange)
            for (int e = 0; e < 5; e++)
            {
                var pts = EdgePoints(e);
                _smPreview[e] = S.Rect(b, "Preview" + e);
                S.Stretch(_smPreview[e]);
                for (int i = 0; i < pts.Count; i++)
                    if ((i / 2) % 2 == 0) Dot(_smPreview[e], pts[i], SmDash, S.EmptyDash); // 8px 引いて 8px あける
                _smRecord[e] = S.Rect(b, "Record" + e);
                S.Stretch(_smRecord[e]);
                foreach (var p in pts) Dot(_smRecord[e], p, SmDot, S.Dim);
            }
            for (int e = 0; e < 5; e++)
            {
                var pts = EdgePoints(e);
                var holder = S.Rect(b, "Own" + e);
                S.Stretch(holder);
                _smOwn[e] = new List<Image>(pts.Count);
                foreach (var p in pts) _smOwn[e].Add(Dot(holder, p, SmDot, S.Teal));
                // 輪の光が回る順 (つなぎ目の点は 1 つだけ数える)
                for (int i = e == 0 ? 0 : 1; i < _smOwn[e].Count; i++) _smRing.Add(_smOwn[e][i]);
            }
            _smHeadDot = Dot(b, Vector2.zero, SmHead, S.Text).rectTransform;

            for (int p = 0; p < 5; p++) _smPlanets[p] = BuildSmPlanet(b, p);

            // ★と「1周つながった」
            _smLoopGroup = S.Rect(b, "Loop").gameObject.AddComponent<CanvasGroup>();
            S.Stretch((RectTransform)_smLoopGroup.transform);
            var bigTex = PixelTexture(SmStarBig);
            var smallTex = PixelTexture(SmStarSmall);
            for (int i = 0; i < 3; i++)
            {
                var tex = i == 0 ? bigTex : smallTex;
                float size = tex.width * SmDot;
                var rt = S.Rect(_smLoopGroup.transform, "Star" + i);
                PlaceAt(rt, SmStarPos[i], size, size);
                var raw = rt.gameObject.AddComponent<RawImage>();
                raw.texture = tex;
                raw.color = S.Gold; // ゴールドは★だけ。光・縁取り・影は付けない
                raw.raycastTarget = false;
                _smStars[i] = rt;
            }
            _smLoopText = L(_smLoopGroup.transform, "Text", "", 28, S.Text, TextAlignmentOptions.Center);
            PlaceAt(_smLoopText.rectTransform, SmLoopTextPos, 600, 40);

            // 下の字・ヒント
            _smCaption = L(g, "Caption", "", 24, S.Sub, TextAlignmentOptions.Center);
            PlaceAt(_smCaption.rectTransform, new Vector2(400, 936), 760, 36);
            _smHint = L(g, "Hint", "タップでさきへ", 16, S.Dim, TextAlignmentOptions.Center);
            PlaceAt(_smHint.rectTransform, new Vector2(400, 1000), 760, 28);

            // 白い光 (打ち上げの最後の白から、星図の頭 0.4 秒でひく)
            _smFlash = S.Image(_starmap.transform, "Flash", null, new Color(1, 1, 1, 0));
            S.Stretch(_smFlash.rectTransform);
            _starmap.SetActive(false);
        }

        private SmPlanetView BuildSmPlanet(Transform board, int p)
        {
            var v = new SmPlanetView();
            v.Root = S.Rect(board, "Planet" + p);
            PlaceAt(v.Root, SmPos[p], SmPlanet, SmPlanet);
            // 絵 (背景の絵の切り抜き)。角カット 10px で切る
            var mask = S.Image(v.Root, "Mask", S.Cut(10), Color.white);
            S.Stretch(mask.rectTransform);
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var tile = S.Rect(mask.transform, "Tile");
            S.Stretch(tile);
            var raw = tile.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            var tex = Resources.Load<Texture2D>(SmTile[p]);
            raw.texture = tex;
            if (tex != null)
            {
                var c = SmCrop[p];
                float tw = tex.width, th = tex.height, sx = tw / 1920f, sy = th / 1080f;
                raw.uvRect = new Rect(c.x * sx / tw, 1f - (c.y + c.height) * sy / th, c.width * sx / tw, c.height * sy / th);
            }
            else raw.color = S.Cell;
            v.Tint = S.Image(mask.transform, "Tint", null, Color.clear);
            S.Stretch(v.Tint.rectTransform);
            v.Fog = S.Image(mask.transform, "Fog", null, S.Cell);
            S.Stretch(v.Fog.rectTransform);
            v.FogMark = L(v.Fog.transform, "Mark", "？", 28, S.Dim, TextAlignmentOptions.Center);
            S.Stretch(v.FogMark.rectTransform);
            // 「？」から絵が出る覆い (上に付けて、下から絵が見えてくる)
            v.Cover = S.Image(mask.transform, "Cover", null, S.Cell);
            var cr = v.Cover.rectTransform;
            cr.anchorMin = new Vector2(0, 1); cr.anchorMax = new Vector2(1, 1); cr.pivot = new Vector2(0.5f, 1);
            cr.anchoredPosition = Vector2.zero;
            v.CoverMark = L(v.Cover.transform, "Mark", "？", 28, S.Dim, TextAlignmentOptions.Center);
            S.Stretch(v.CoverMark.rectTransform);
            v.Border = S.Image(v.Root, "Border", S.CutRing(10, 4), S.Teal);
            S.Stretch(v.Border.rectTransform);

            v.Name = L(board, "Name" + p, "", 24, S.Text);
            const float gap = 12f, w = 240f, h = 32f;
            var at = SmPos[p];
            float half = SmPlanet / 2f;
            switch (SmNameSide[p])
            {
                case 0: v.Name.alignment = TextAlignmentOptions.Center; PlaceAt(v.Name.rectTransform, new Vector2(at.x, at.y + half + gap + h / 2), w, h); break;
                case 1: v.Name.alignment = TextAlignmentOptions.Right; PlaceAt(v.Name.rectTransform, new Vector2(at.x - half - gap - w / 2, at.y), w, h); break;
                case 2: v.Name.alignment = TextAlignmentOptions.Center; PlaceAt(v.Name.rectTransform, new Vector2(at.x, at.y - half - gap - h / 2), w, h); break;
                default: v.Name.alignment = TextAlignmentOptions.Left; PlaceAt(v.Name.rectTransform, new Vector2(at.x + half + gap + w / 2, at.y), w, h); break;
            }
            return v;
        }

        /// <summary>線 e の点 (惑星の中心から中心へ 4px おき。縦・横・45 度なので、どちらも 4px ずつ進む)。</summary>
        private static List<Vector2> EdgePoints(int e)
        {
            var a = SmPos[LineStarmap.EdgeStart(e)];
            var z = SmPos[LineStarmap.EdgeEnd(e)];
            int steps = Mathf.RoundToInt(Mathf.Max(Mathf.Abs(z.x - a.x), Mathf.Abs(z.y - a.y)) / SmStep);
            var pts = new List<Vector2>(steps + 1);
            for (int i = 0; i <= steps; i++) pts.Add(Vector2.Lerp(a, z, steps == 0 ? 1f : (float)i / steps));
            return pts;
        }

        private static Image Dot(Transform parent, Vector2 at, float size, Color color)
        {
            var d = S.Image(parent, "Dot", null, color);
            PlaceAt(d.rectTransform, at, size, size);
            return d;
        }

        /// <summary>台紙・まとまりの座標 (左上が原点・下向きが +y) で、中心を (x, y) に置く。</summary>
        private static void PlaceAt(RectTransform rt, Vector2 at, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(at.x, -at.y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>ドット絵の★ (1 ドット = 1 テクセル。Point で広げる。色は RawImage の色で付ける)。</summary>
        private static Texture2D PixelTexture(string[] rows)
        {
            int h = rows.Length, w = rows[0].Length;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[(h - 1 - y) * w + x] = rows[y][x] == 'G' ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return tex;
        }

        // ---------------- 流れ ----------------

        /// <summary>
        /// 星図を始める (打ち上げが終わったとき・飛ばしたとき)。fromSkip は打ち上げをタップで飛ばして来た
        /// (同じタップで星図まで飛ばさないよう、少しタップを受けない)。計画が無ければ紹介へ。
        /// </summary>
        private void OpenStarmap(bool fromSkip)
        {
            _escapeShowAt = -1f;
            if (_escapeShow != null) _escapeShow.SetActive(false);
            if (_starmap == null || _smPlan == null) { ShowIntro(); return; }
            _smReduced = MotionPrefs.Reduced;
            _smFlashOn = !_smReduced; // 動きを減らす設定では白い光を出さない (2026-12-14 決定)
            _smAt = Time.unscaledTime;
            _smTapAfter = _smAt + (fromSkip ? SmTapLockAfterSkip : 0f);
            _smFreeze = -1f;
            _smShownDots = int.MinValue; // 次のコマで必ず点を出し直す (-1 は「まだ伸びていない」の値なので使わない)
            foreach (var v in _smPlanets) v.Shown = (StarmapPlanetState)(-1);
            // 前に開いたときの途中の色 (伸びている Orange・光の窓) が残らないように戻す
            foreach (var list in _smOwn)
                foreach (var d in list) { d.color = S.Teal; d.enabled = true; }
            _starmap.SetActive(true);
            _starmap.transform.SetAsLastSibling();
            PoseStarmap(0f);
        }

        /// <summary>星図を閉じて紹介へ (脱出の流れでないとき = プローブの見本は閉じるだけ)。</summary>
        private void CloseStarmap()
        {
            _smAt = -1f;
            _smFreeze = -1f;
            if (_starmap != null) _starmap.SetActive(false);
            if (_escaped != null) ShowIntro();
        }

        /// <summary>線が着く秒 (線の長さで決まる。短い線 0.5 秒・最後の長い線 1.0 秒)。</summary>
        private float SmArrive => SmLineStart + (_smOwn[_smPlan.Edge].Count - 1) / SmDotsPerSecond;

        /// <summary>星図の長さ (この秒で紹介へ)。</summary>
        private float SmLength
        {
            get
            {
                if (_smReduced) return !_smPlan.ClosesLoop ? SmReducedNormal : _smPlan.FirstStar ? SmReducedFirstLoop : SmReducedLaterLoop;
                if (!_smPlan.ClosesLoop) return SmArrive + SmAfterArrive;
                return _smPlan.FirstStar ? SmFirstLoopEnd : SmLaterLoopEnd;
            }
        }

        /// <summary>全部出そろう秒 (1 回目のタップでここへ飛ぶ。ここから先のタップは閉じる)。</summary>
        private float SmShownAt
        {
            get
            {
                if (_smReduced) return 0f;
                if (!_smPlan.ClosesLoop) return SmArrive;
                float loopEnd = SmArrive + SmLoopSeconds;
                return _smPlan.FirstStar ? loopEnd + SmStarStep * 2 : loopEnd;
            }
        }

        private float SmSec => _smFreeze >= 0f ? _smFreeze : Time.unscaledTime - _smAt;

        /// <summary>
        /// タップ (決定: ふだんの回も初回の輪もタップで飛ばせる)。伸びている途中なら出そろった所まで進め、出そろったあとなら閉じる。
        /// 動きを減らす設定は最初から出そろっているので 1 回で閉じる。★が出てから 0.3 秒は受けない (ひと呼吸)。
        /// </summary>
        private void TapStarmap()
        {
            if (_smAt < 0f || _smPlan == null || Time.unscaledTime < _smTapAfter) return;
            float sec = SmSec;
            if (!_smReduced && _smPlan.FirstStar)
            {
                float first = SmArrive + SmLoopSeconds;
                for (int i = 0; i < 3; i++)
                {
                    float at = first + SmStarStep * i;
                    if (sec >= at && sec < at + SmStarTapLock) return;
                }
            }
            float shown = SmShownAt;
            if (sec < shown && _smFreeze < 0f)
            {
                _smAt = Time.unscaledTime - shown;
                _smTapAfter = Time.unscaledTime + SmStarTapLock; // 飛んだ先で★が出た直後なので、続けて閉じないように
                return;
            }
            CloseStarmap();
        }

        /// <summary>毎フレーム (Update から。工場が止まっている間も動かす)。</summary>
        private void UpdateStarmap()
        {
            if (_smAt < 0f || !StarmapOpen || _smPlan == null) return;
            float sec = SmSec;
            PoseStarmap(sec);
            if (_smFreeze < 0f && sec >= SmLength) CloseStarmap();
        }

        // ---------------- 動かす ----------------

        /// <summary>星図の 1 コマ。sec は星図の頭からの秒。動きを減らす設定は終わった絵を最初から出す。</summary>
        private void PoseStarmap(float sec)
        {
            var m = _smPlan;
            bool reduced = _smReduced;
            float t = reduced ? 99f : sec; // 動きを減らす設定: いつも「終わった」絵
            float arrive = SmArrive;
            bool arrived = t >= arrive;

            // まとまりを画面に収める
            var area = ((RectTransform)_canvasRoot).rect;
            float scale = Mathf.Min(area.width / SmGroupW, area.height / SmGroupH) * SmFit;
            _smGroup.localScale = new Vector3(scale, scale, 1);
            _smGroup.anchoredPosition = Vector2.zero;

            _smFlash.color = new Color(1, 1, 1, _smFlashOn ? Mathf.Clamp01(1f - sec / SmFlashOut) : 0f);
            _smContent.alpha = reduced ? 1f : Mathf.Clamp01((sec - SmFadeFrom) / (SmFadeTo - SmFadeFrom));

            // 線
            int edge = m.Edge;
            int total = _smOwn[edge].Count - 1;
            int shown = !arrived ? (t < SmLineStart ? -1 : Mathf.Min(total, Mathf.FloorToInt((t - SmLineStart) * SmDotsPerSecond))) : total;
            int preview = m.PreviewEdge(arrived);
            for (int e = 0; e < 5; e++)
            {
                Active(_smRecord[e], m.EdgeRecord(e));
                Active(_smPreview[e], e == preview);
                bool own = m.EdgeOwn(e, arrived) || e == edge;
                Active(_smOwn[e][0].transform.parent, own);
            }
            if (shown != _smShownDots || arrived)
            {
                var col = arrived ? S.Teal : S.Orange; // 着いたら Teal に変わる (1 コマ)
                for (int i = 0; i < _smOwn[edge].Count; i++)
                {
                    var d = _smOwn[edge][i];
                    bool on = i <= shown;
                    if (d.enabled != on) d.enabled = on;
                    d.color = col;
                }
                _smShownDots = shown;
            }
            bool head = !arrived && shown >= 0;
            if (_smHeadDot.gameObject.activeSelf != head) _smHeadDot.gameObject.SetActive(head);
            if (head) _smHeadDot.anchoredPosition = _smOwn[edge][shown].rectTransform.anchoredPosition;

            // 輪の光 (着いてから 0.6 秒で一周。Text の窓が輪の上を走る)
            if (m.ClosesLoop && arrived)
            {
                float u = reduced ? -1f : (t - arrive) / SmLoopSeconds;
                int n = _smRing.Count;
                int at = u >= 0f && u < 1f ? Mathf.FloorToInt(u * n) : -1;
                for (int i = 0; i < n; i++)
                {
                    int k = at < 0 ? -1 : (i - at + n) % n;
                    _smRing[i].color = k >= 0 && k < SmLoopWindow ? S.Text : S.Teal;
                }
            }

            // 惑星
            float blinkFrom = arrived ? arrive : 0f;
            for (int p = 0; p < 5; p++)
            {
                var v = _smPlanets[p];
                var st = m.Planet(p, arrived);
                bool isTo = p == m.ToIndex;
                float since = t - arrive;
                bool revealing = !reduced && isTo && arrived && m.Reveals && since < SmRevealStep * SmCover.Length;
                ApplySmPlanet(v, p, st, isTo && m.Reveals && arrived && !reduced && since < SmNameSwap);
                // 「？」から絵が出る 4 コマ (覆いの高さ 52 → 32 → 16 → 0。コマ 1 だけ覆いに「？」)
                if (revealing)
                {
                    int f = Mathf.Clamp(Mathf.FloorToInt(since / SmRevealStep), 0, SmCover.Length - 1);
                    v.Cover.gameObject.SetActive(SmCover[f] > 0f);
                    v.Cover.rectTransform.sizeDelta = new Vector2(0, SmCover[f]);
                    v.CoverMark.enabled = f == 0;
                }
                else if (v.Cover.gameObject.activeSelf) v.Cover.gameObject.SetActive(false);
                // 弾み (着いた惑星。「？」の着地だけ 0.10 秒遅らせる)
                float s = 1f;
                if (!reduced && isTo && arrived)
                {
                    float b = since - (m.Reveals ? SmRevealBounceDelay : 0f);
                    if (b >= 0f && b < SmBounceStep * SmBounce.Length) s = SmBounce[Mathf.FloorToInt(b / SmBounceStep)];
                }
                v.Root.localScale = new Vector3(s, s, 1);
                // いまいる惑星の点滅枠 (0.7 秒ずつ「くっきり」「α 0.25」)
                if (st == StarmapPlanetState.Current)
                {
                    float a = reduced || Mathf.Repeat(t - blinkFrom, SmBlinkPeriod) < SmBlinkPeriod / 2f ? 1f : SmBlinkDim;
                    var c = S.Orange;
                    v.Border.color = new Color(c.r, c.g, c.b, a);
                }
            }

            // ★と字 (輪が閉じた回)
            float loopEnd = arrive + SmLoopSeconds;
            bool loopText = m.ClosesLoop && (reduced || t >= loopEnd);
            _smLoopGroup.gameObject.SetActive(loopText);
            if (loopText)
            {
                _smLoopText.text = m.LoopText;
                _smLoopGroup.alpha = m.FirstStar && !reduced ? Mathf.Clamp01((SmFirstLoopEnd - t) / (SmFirstLoopEnd - SmStarFadeFrom)) : 1f;
                for (int i = 0; i < 3; i++)
                {
                    bool on = m.FirstStar && (reduced || t >= loopEnd + SmStarStep * i);
                    if (_smStars[i].gameObject.activeSelf != on) _smStars[i].gameObject.SetActive(on);
                    if (!on) continue;
                    float b = reduced ? 99f : t - (loopEnd + SmStarStep * i);
                    float s = b < SmStarBounceStep * SmStarBounce.Length ? SmStarBounce[Mathf.FloorToInt(b / SmStarBounceStep)] : 1f;
                    _smStars[i].localScale = new Vector3(s, s, 1);
                }
            }

            // 字
            _smChip.text = $"{m.Lap}周目";
            _smTitle.text = m.Heading(arrived && (reduced || !m.Reveals || t - arrive >= SmNameSwap));
            _smCaption.text = arrived ? m.Caption : (m.Lap > 1 ? $"{m.Lap}周目　" : "") + $"つながった線 {m.Edge} / {LineStarmap.Count}";
            _smHint.enabled = arrived;
        }

        /// <summary>惑星の見え方 (変わったときだけ塗り直す。枠の点滅は呼んだ側)。hideName は「？」の着地で名前を出す前。</summary>
        private static void ApplySmPlanet(SmPlanetView v, int p, StarmapPlanetState st, bool hideName)
        {
            string name = LineLayouts.PlanetName(p);
            bool fog = st == StarmapPlanetState.Fog;
            v.Name.text = fog || hideName ? "？？？" : name;
            v.Name.color = fog || hideName ? S.Dim : st == StarmapPlanetState.Record ? S.Sub : S.Text;
            if (v.Shown == st) return;
            v.Shown = st;
            v.Fog.enabled = fog;
            v.FogMark.enabled = fog;
            switch (st)
            {
                case StarmapPlanetState.Current:
                    v.Tint.color = S.OrangeFill;
                    v.Border.sprite = S.CutRing(10, 4);
                    v.Border.color = S.Orange;
                    break;
                case StarmapPlanetState.Own:
                    v.Tint.color = new Color(S.TealFill.r, S.TealFill.g, S.TealFill.b, 0.28f);
                    v.Border.sprite = S.CutRing(10, 4);
                    v.Border.color = S.Teal;
                    break;
                case StarmapPlanetState.Record:
                    v.Tint.color = new Color(S.Bg.r, S.Bg.g, S.Bg.b, 0.55f);
                    v.Border.sprite = S.CutRing(10, 3);
                    v.Border.color = S.Dim;
                    break;
                default:
                    v.Tint.color = Color.clear;
                    v.Border.sprite = S.CutRing(10, 2);
                    v.Border.color = S.EmptyDash;
                    break;
            }
        }

        private static void Active(Transform t, bool on)
        {
            if (t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
        }

        // ---------------- 確かめ用 ----------------

        /// <summary>
        /// プローブ: starmap:q:N[:fb:X] … 惑星 N に着いた回の星図を見本で開く (X は脱出前の最遠。省くと N-1) /
        /// starmap:at:秒 (止める。-1 で再開) / starmap:tap / starmap:close。
        /// </summary>
        private void ProbeStarmap(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "q" && p.Length > 2 && int.TryParse(p[2], out int to) && to >= 1)
            {
                int fb = to - 1;
                if (p.Length > 4 && p[3] == "fb") int.TryParse(p[4], out fb);
                _smPlan = new LineStarmap(to - 1, fb);
                OpenStarmap(false);
            }
            else if (a == "at" && p.Length > 2 && float.TryParse(p[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var at))
                _smFreeze = at;
            else if (a == "tap") { _smTapAfter = 0f; TapStarmap(); }
            else if (a == "close") CloseStarmap();
        }
    }
}

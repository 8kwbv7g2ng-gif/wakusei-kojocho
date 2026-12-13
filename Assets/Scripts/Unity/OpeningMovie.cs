using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// オープニングムービー (モック Tools/design-mock-opening。30 秒・8 場面)。絵はコードで作り、時刻だけから毎フレーム描き直す
    /// (Apply(t)。確かめ用に途中で止めて撮れる)。音は 30 秒の1本の波形 (OpeningSound)。
    ///
    /// - ?core=2 の初回起動だけタイトルの上で自動で流す (見たことは PlayerPrefs の wk_opening_seen に残す)
    /// - 2 段階のスキップ: 1 回目のタップで「スキップ」を出し、出ている 3 秒の間にもう一度タップすると飛ばす (OpeningSkip)
    /// - 設定の「オープニングをもう一度見る」から何度でも (ゲームの中なら設定を開いたまま = 酸素は止まったまま)
    /// - 流している間は BGM を消しておき、終わったら戻す。演出の動き「控えめ」・画面のゆれ・光の点滅の設定に従う
    ///
    /// 本編の Canvas とは別の Canvas に置く (縦画面のオーバーレイよりは下)。座標はモックの 1920×1080 のまま (DesignStage)。
    /// </summary>
    public sealed class OpeningMovie : MonoBehaviour, IPointerDownHandler
    {
        public const string SeenKey = "wk_opening_seen";
        /// <summary>縦画面のオーバーレイ (32000) よりは下、ほかの画面よりは上。</summary>
        internal const int SortingOrder = 31900;
        private const float W = DesignStage.W, H = DesignStage.H;
        private const float FadeSeconds = 0.35f;

        public static OpeningMovie Current { get; private set; }
        public static bool Playing => Current != null;
        public static bool Seen => PlayerPrefs.GetInt(SeenKey, 0) == 1;

        /// <summary>見たことにする (初回の自動再生を始めたとき。途中で閉じても次からは出さない)。</summary>
        public static void MarkSeen()
        {
            if (Seen) return;
            PlayerPrefs.SetInt(SeenKey, 1);
            PlayerPrefs.Save();
        }

        private TMP_FontAsset _font;
        private GameAudio _audio;
        private Action _done;
        private bool _auto;
        private float _t, _real, _closeAt = -1f;
        private bool _frozen;
        private readonly OpeningSkip _skip = new OpeningSkip();
        private CanvasGroup _root;
        private RectTransform _stage;
        private readonly CanvasGroup[] _scenes = new CanvasGroup[8];
        private AudioSource _src;
        private CanvasGroup _skipGroup;
        private TextMeshProUGUI _skipHint;
        private readonly List<(RawImage img, float speed, float tileW, float tileH)> _scrollers = new List<(RawImage, float, float, float)>();
        private bool _reduced;
        private float _shake, _flash;

        public float Time => _t;
        public bool Auto => _auto;
        public bool SkipShown => _skip.Shown(_real);
        public bool Frozen => _frozen;
        public bool Closing => _closeAt >= 0f;

        // ================= 始める・終わる =================

        /// <summary>
        /// 流す (すでに流していればそれを返す)。auto = 初回の自動再生 (見たことにする)。done は閉じたあと (飛ばしても最後まででも) に呼ぶ。
        /// </summary>
        public static OpeningMovie Play(TMP_FontAsset font, GameAudio audio, bool auto, Action done)
        {
            if (Current != null) return Current;
            if (auto) MarkSeen();
            var go = new GameObject("OpeningCanvas", typeof(RectTransform));
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            go.AddComponent<GraphicRaycaster>();
            var m = go.AddComponent<OpeningMovie>();
            m._font = font;
            m._audio = audio;
            m._auto = auto;
            m._done = done;
            Current = m;
            m.Build();
            m.StartSound();
            m.Apply(0f);
            return m;
        }

        /// <summary>飛ばす (2 回目のタップ・確かめ用)。</summary>
        public void Skip()
        {
            if (Closing) return;
            _closeAt = _real;
        }

        private void Finish()
        {
            if (Current == this) Current = null;
            if (_src != null)
            {
                _src.Stop();
                if (_src.clip != null) Destroy(_src.clip);
                _src.clip = null;
            }
            if (_audio != null) _audio.HoldMusic(false);
            var done = _done;
            _done = null;
            Destroy(gameObject);
            done?.Invoke();
        }

        private void OnDestroy()
        {
            if (Current == this)
            {
                Current = null;
                if (_audio != null) _audio.HoldMusic(false);
            }
        }

        private void StartSound()
        {
            if (_audio != null) _audio.HoldMusic(true);
            _src = gameObject.AddComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.loop = false;
            _src.spatialBlend = 0f;
            var buf = OpeningSound.Render(OpeningSound.Rate);
            var clip = AudioClip.Create("opening", buf.Length, 1, OpeningSound.Rate, false);
            clip.SetData(buf, 0);
            _src.clip = clip;
            _src.volume = Volume();
            _src.Play();
        }

        private float Volume() => _audio != null ? GameAudio.Gain(_audio.BgmVolume) : 0.5f;

        // ================= 毎フレーム =================

        public void OnPointerDown(PointerEventData e) => Tap();

        /// <summary>タップ (どこでも)。1 回目は「スキップ」を出し、出ている間の 2 回目で飛ばす。</summary>
        public void Tap()
        {
            if (Closing) return;
            if (_audio != null) _audio.NotifyUserAction();
            if (_skip.Tap(_real)) Skip();
        }

        private void Update()
        {
            float dt = UnityEngine.Time.unscaledDeltaTime;
            _real += dt;
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)) Tap();
#endif
            if (!_frozen && !Closing) _t = Mathf.Min(OpeningScript.Length, _t + dt);
            if (!Closing && _t >= OpeningScript.Length) _closeAt = _real;
            if (Closing)
            {
                float k = Mathf.Clamp01((_real - _closeAt) / FadeSeconds);
                _root.alpha = 1f - k;
                if (_src != null) _src.volume = Volume() * (1f - k);
                if (k >= 1f) { Finish(); return; }
            }
            else if (_src != null)
            {
                _src.volume = Volume();
                // 止めている間 (確かめ用) は音も止め、絵と 0.3 秒以上ずれたら合わせ直す (ブラウザが最初のタップまで音を止めていたときなど)
                if (_frozen) { if (_src.isPlaying) _src.Pause(); }
                else
                {
                    if (!_src.isPlaying && _t < OpeningScript.Length - 0.1f) _src.UnPause();
                    if (_src.clip != null && Mathf.Abs(_src.time - _t) > 0.3f) _src.time = Mathf.Clamp(_t, 0f, _src.clip.length - 0.05f);
                }
            }
            Apply(_t);
        }

        // ================= 確かめ用 (?touchprobe=1) =================

        /// <summary>opening:at:秒 (そこで止める) / resume / tap / skip / end (終わりの直前へ)。</summary>
        public static void RunProbe(string[] parts)
        {
            var m = Current;
            if (m == null || parts.Length < 2) return;
            switch (parts[1])
            {
                case "at":
                    if (parts.Length > 2 && float.TryParse(parts[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var at))
                    {
                        m._t = Mathf.Clamp(at, 0f, OpeningScript.Length - 0.01f);
                        m._frozen = true;
                        m.Apply(m._t);
                    }
                    break;
                case "resume": m._frozen = false; break;
                case "tap": m.Tap(); break;
                case "skip": m.Skip(); break;
                case "end": m._t = OpeningScript.Length - 0.2f; m._frozen = false; break;
            }
        }

        public static string ProbeJson()
        {
            var m = Current;
            string seen = Seen ? "true" : "false";
            if (m == null) return $"{{\"playing\":false,\"seen\":{seen}}}";
            return "{\"playing\":true,\"t\":" + m._t.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                + ",\"scene\":" + OpeningScript.SceneAt(m._t) + ",\"skip\":" + (m.SkipShown ? "true" : "false")
                + ",\"closing\":" + (m.Closing ? "true" : "false") + ",\"frozen\":" + (m._frozen ? "true" : "false")
                + ",\"auto\":" + (m._auto ? "true" : "false") + ",\"seen\":" + seen + "}";
        }

        // ================= 作る =================

        // 場面ごとに動かすもの
        private TextMeshProUGUI _warnTitle;
        private CanvasGroup _warnGroup;
        private Image _redVignette;
        private RectTransform _ship, _shipFlame;
        private readonly List<(RectTransform rt, Image img, float delay, float y)> _dust = new List<(RectTransform, Image, float, float)>();
        private Image _crashFlash;
        private CanvasGroup _crashTag;
        private readonly List<CanvasGroup> _bootRows = new List<CanvasGroup>();
        private CanvasGroup _o2Box;
        private TextMeshProUGUI _o2Wake;
        private RectTransform _o2WakeBar;
        private RectTransform _scan;
        private CanvasGroup _ore, _oreText;
        private RectTransform _oreRing;
        private Image _oreRingImg;
        private readonly List<(RectTransform rt, CanvasGroup g, float delay)> _cols = new List<(RectTransform, CanvasGroup, float)>();
        private RectTransform _tile2;
        private CanvasGroup _tile2Group;
        private TextMeshProUGUI _lv1, _lv2;
        private Image _mergeFlash;
        private RectTransform _beltLit;
        private Image _beltLitImg;
        private CanvasGroup _beltFlow;
        private RectTransform _buildMask, _buildContent;
        private TextMeshProUGUI _pct, _o2Rush;
        private RectTransform _pctBar;
        private CanvasGroup _rank;
        private RectTransform _launchScene, _launchRocket, _launchFlame;
        private TextMeshProUGUI _count;
        private Image _launchFlash;
        private CanvasGroup _glimpse;
        private RectTransform _logo;
        private CanvasGroup _logoGroup, _tagline;

        private void Build()
        {
            _reduced = MotionPrefs.Reduced;
            _shake = MotionPrefs.ShakeScale;
            _flash = MotionPrefs.FlashScale;
            var rootRt = (RectTransform)transform;
            _root = gameObject.AddComponent<CanvasGroup>();
            // 全面の黒 (横長・縦長で 16:9 の外を埋める)。ここを触るとタップになる
            var back = S.Image(rootRt, "Back", null, Color.black);
            back.raycastTarget = true;
            S.Stretch(back.rectTransform);
            _stage = DesignStage.Make(rootRt, "Stage");
            _stage.gameObject.AddComponent<RectMask2D>();

            BuildAlarm(Scene(0));
            BuildCrash(Scene(1));
            BuildWake(Scene(2));
            BuildScan(Scene(3));
            BuildFactory(Scene(4));
            BuildShip(Scene(5));
            BuildLaunch(Scene(6));
            BuildTitle(Scene(7));
            BuildSkip();
        }

        private RectTransform Scene(int i)
        {
            var rt = S.Rect(_stage, "Scene" + i + "-" + OpeningScript.SceneNames[i]);
            S.Place(rt, 0, 0, W, H);
            _scenes[i] = rt.gameObject.AddComponent<CanvasGroup>();
            _scenes[i].blocksRaycasts = false;
            return rt;
        }

        // ---- 0 警報 ----
        private void BuildAlarm(RectTransform p)
        {
            Img(p, "Bg", null, S.Hex(0x020509), 0, 0, W, H);
            Stars(p, 220f);
            HudFrame(p);
            _redVignette = Img(p, "Red", Vignette("red", 0.40f, 1f), new Color(1f, 60 / 255f, 40 / 255f, 0.45f), 0, 0, W, H);
            var warn = S.Rect(p, "Warn");
            S.Place(warn, 0, 0, W, H);
            _warnGroup = warn.gameObject.AddComponent<CanvasGroup>();
            Txt(warn, "Warning", "WARNING", 20, S.Hex(0xFF8F84), 0, 400, W, 28, TextAlignmentOptions.Center, 10);
            Img(warn, "Glow", S.Glow(), new Color(1f, 80 / 255f, 60 / 255f, 0.35f), 560, 410, 800, 170);
            _warnTitle = Txt(warn, "Title", "推進系異常", 84, S.Hex(0xFF6B5E), 0, 436, W, 118, TextAlignmentOptions.Center, 12);
            Txt(warn, "Sub", "高度が下がっている　最寄りの惑星へ", 20, S.Hex(0xFFB0A8), 0, 562, W, 28, TextAlignmentOptions.Center);
        }

        // ---- 1 不時着 ----
        private void BuildCrash(RectTransform p)
        {
            WarmPlanet(p, false);
            // 落ちていく船 (モックの 120×260 の箱。中心を軸に回る)
            _ship = S.Rect(p, "Ship");
            _ship.anchorMin = _ship.anchorMax = new Vector2(0, 1);
            _ship.pivot = new Vector2(0.5f, 0.5f);
            _ship.sizeDelta = new Vector2(120, 260);
            _shipFlame = Raw(_ship, "Flame", "Escape/escape_flame", 60 - 18, 200, 36, 90, Color.white).rectTransform;
            _shipFlame.pivot = new Vector2(0.5f, 1f);
            _shipFlame.anchoredPosition = new Vector2(60, -196);
            Raw(_ship, "Body", "Escape/escape_rocket", 60 - 52, 0, 104, 239, Color.white);
            // 土ぼこり (不時着の 2.6 秒から少しずつずらして 8 個)
            for (int k = 0; k < 8; k++)
            {
                var d = Img(p, "Dust" + k, SoftDot(), S.Hex(0xC08060), 1180 + 50 * k, (k % 3) == 0 ? 900 : (k % 3) == 1 ? 880 : 860, 160, 160);
                d.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                d.rectTransform.anchoredPosition += new Vector2(80, -80);
                _dust.Add((d.rectTransform, d, 2.6f + 0.05f * k, d.rectTransform.anchoredPosition.y));
            }
            _crashFlash = Img(p, "Flash", null, Color.white, 0, 0, W, H);
            var tag = S.Rect(p, "Tag");
            S.Place(tag, 120, 140, 900, 140);
            _crashTag = tag.gameObject.AddComponent<CanvasGroup>();
            Txt(tag, "En", "EMERGENCY LANDING", 20, S.Hex(0xFF8F84), 0, 0, 900, 28, TextAlignmentOptions.Left, 6);
            Txt(tag, "Title", "不時着", 56, S.Text, 0, 32, 900, 78);
            Txt(tag, "Planet", "惑星 " + PlanetSetup.PlanetNames[0], 20, S.Sub, 0, 114, 900, 28);
        }

        // ---- 2 目覚め ----
        private void BuildWake(RectTransform p)
        {
            Img(p, "Bg", Radial("wake", S.Hex(0x0A2028), S.Hex(0x020509), 0.5f, 0.5f, 0.7f), Color.white, 0, 0, W, H);
            HudFrame(p);
            string[] names = { "生命維持", "動力", "通信", "船体" };
            string[] vals = { "OK", "12%", "×", "大破" };
            Color[] cols = { S.Teal, S.Gold, S.Hex(0xFF6B5E), S.Hex(0xFF6B5E) };
            for (int i = 0; i < 4; i++)
            {
                var row = S.Rect(p, "Boot" + i);
                S.Place(row, 300, 300 + 67 * i, 520, 67);
                var g = row.gameObject.AddComponent<CanvasGroup>();
                Txt(row, "Name", names[i], 30, S.Text, 0, 12, 400, 42);
                Txt(row, "Value", vals[i], 30, cols[i], 120, 12, 400, 42, TextAlignmentOptions.Right);
                Img(row, "Line", null, S.Line, 0, 66, 520, 1);
                _bootRows.Add(g);
            }
            var box = S.Rect(p, "Oxygen");
            S.Place(box, 1020, 300, 560, 302);
            _o2Box = box.gameObject.AddComponent<CanvasGroup>();
            Img(box, "Fill", null, new Color(6 / 255f, 22 / 255f, 28 / 255f, 0.9f), 0, 0, 560, 302);
            Frame(box, 0, 0, 560, 302, 2, S.Teal);
            Txt(box, "En", "OXYGEN", 20, S.Sub, 30, 30, 500, 28, TextAlignmentOptions.Left, 6);
            Txt(box, "Label", "残り酸素", 24, S.Text, 30, 64, 500, 34);
            _o2Wake = Txt(box, "Value", "5:00", 150, S.Text, 30, 104, 500, 150);
            Img(box, "BarBack", null, S.Hex(0x173038), 30, 260, 500, 12);
            _o2WakeBar = Img(box, "Bar", null, S.Teal, 30, 260, 500, 12).rectTransform;
        }

        // ---- 3 調査 ----
        private void BuildScan(RectTransform p)
        {
            WarmPlanet(p, true);
            _scan = S.Rect(p, "ScanLine");
            S.Place(_scan, 0, 300, W, 6);
            Img(_scan, "Glow", S.Glow(), new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.55f), 0, -77, W, 160);
            Img(_scan, "Line", null, S.Teal, 0, 0, W, 6);
            var ore = S.Rect(p, "Ore");
            S.Place(ore, 1180, 880, 80, 80);
            _ore = ore.gameObject.AddComponent<CanvasGroup>();
            Img(ore, "Icon", Glyph("diamond", GDiamond), S.Teal, 12, 12, 56, 56);
            _oreRingImg = Img(ore, "Ring", RingSprite(), S.Teal, -20, -20, 120, 120);
            _oreRing = _oreRingImg.rectTransform;
            _oreRing.pivot = new Vector2(0.5f, 0.5f);
            _oreRing.anchoredPosition = new Vector2(40, -40);
            var txt = S.Rect(p, "OreText");
            S.Place(txt, 1290, 880, 500, 80);
            _oreText = txt.gameObject.AddComponent<CanvasGroup>();
            Txt(txt, "En", "SCAN", 16, S.Teal, 0, 0, 500, 22, TextAlignmentOptions.Left, 4);
            Txt(txt, "Ja", "鉱脈を発見", 34, S.Text, 0, 24, 500, 48);
        }

        // ---- 4 工場を建てる ----
        private static readonly string[] StageNames = { "採掘", "精錬", "加工", "組立", "出荷" };

        private void BuildFactory(RectTransform p)
        {
            WarmPlanet(p, true);
            var icons = StageIcons();
            for (int i = 0; i < 5; i++)
            {
                var col = S.Rect(p, "Col-" + StageNames[i]);
                S.Place(col, 140 + 340 * i, 220, 300, 640);
                Center(col);
                var g = col.gameObject.AddComponent<CanvasGroup>();
                Img(col, "Fill", null, new Color(8 / 255f, 24 / 255f, 32 / 255f, 0.6f), 0, 0, 300, 640);
                Frame(col, 0, 0, 300, 640, 1, new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.5f));
                Txt(col, "Name", StageNames[i], 24, S.Text, 16, 14, 260, 34);
                var lv = Tile(col, "Tile", icons[i], 72);
                if (i == 0)
                {
                    _lv1 = lv;
                    var t2 = S.Rect(col, "Tile2");
                    S.Place(t2, 0, 0, 300, 640);
                    _tile2Group = t2.gameObject.AddComponent<CanvasGroup>();
                    _tile2 = t2;
                    Tile(t2, "Tile", icons[0], 282);
                    _mergeFlash = Img(col, "MergeFlash", null, Color.white, 40, 72, 220, 200);
                    _lv2 = Txt(col, "Lv2", "Lv2", 40, S.Gold, 50, 230, 120, 50);
                    _lv2.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    _lv2.rectTransform.anchoredPosition += new Vector2(60, -25);
                }
                _cols.Add((col, g, 0.5f + 0.5f * i));
            }
            var belt = S.Rect(p, "Belt");
            S.Place(belt, 140, 880, 1660, 40);
            Img(belt, "Fill", null, S.Hex(0x071820), 0, 0, 1660, 40);
            Frame(belt, 0, 0, 1660, 40, 1, S.Hex(0x24434C));
            _beltLitImg = Img(belt, "Lit", HGrad("lit", S.Teal, new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0f)), Color.white, 0, 0, 1660, 40);
            _beltLit = _beltLitImg.rectTransform;
            _beltLit.pivot = new Vector2(0f, 0.5f);
            _beltLit.anchoredPosition = new Vector2(0, -20);
            var flow = S.Rect(belt, "Flow");
            S.Place(flow, 0, 14, 1660, 12);
            _beltFlow = flow.gameObject.AddComponent<CanvasGroup>();
            Scroller(flow, "Dots", FlowTile(), Color.white, 0, 0, 1660, 12, 96, 12, -96f);
            var tag = S.Rect(p, "Tag");
            S.Place(tag, 140, 110, 600, 80);
            Txt(tag, "En", "BUILD", 16, S.Teal, 0, 0, 600, 22, TextAlignmentOptions.Left, 4);
            Txt(tag, "Ja", "工場を建てる", 34, S.Text, 0, 24, 600, 48);
        }

        /// <summary>設備のカード (220×200・アイコン 96・左下に Lv1)。Lv の文字を返す。</summary>
        private TextMeshProUGUI Tile(RectTransform parent, string name, Sprite icon, float y)
        {
            var t = S.Rect(parent, name);
            S.Place(t, 40, y, 220, 200);
            Img(t, "Fill", null, S.Hex(0x0F2A33), 0, 0, 220, 200);
            Frame(t, 0, 0, 220, 200, 2, S.Hex(0x2E5E66));
            Img(t, "Icon", icon, S.Hex(0xCFE9E6), 62, 52, 96, 96);
            return Txt(t, "Lv", "Lv1", 20, S.Text, 10, 164, 100, 28);
        }

        // ---- 5 船を作る ----
        private void BuildShip(RectTransform p)
        {
            Img(p, "Bg", Radial("ship", S.Hex(0x123848), S.Hex(0x040C12), 0.6f, 0.4f, 0.65f), Color.white, 0, 0, W, H);
            Stars(p, 1100f);
            // 組み上がっていく船 (下から見えていく: 枠の上端を下げ、中身は動かさない)
            _buildMask = S.Rect(p, "BuildMask");
            S.Place(_buildMask, 1050, 260, 420, 640);
            _buildMask.gameObject.AddComponent<RectMask2D>();
            _buildContent = S.Rect(_buildMask, "Content");
            S.Place(_buildContent, 0, 0, 420, 640);
            Pad(_buildContent, 0, out _, out _);

            var info = S.Rect(p, "Info");
            S.Place(info, 200, 220, 520, 330);
            Txt(info, "PctLabel", "船の完成度", 20, S.Sub, 0, 0, 520, 28);
            _pct = Txt(info, "Pct", "0%", 120, S.Text, 0, 30, 520, 124);
            Img(info, "BarBack", null, S.Hex(0x173038), 0, 158, 520, 14);
            _pctBar = Img(info, "Bar", null, S.Orange, 0, 158, 0, 14).rectTransform;
            Txt(info, "O2Label", "残り酸素", 20, S.Sub, 0, 210, 520, 28);
            _o2Rush = Txt(info, "O2", "4:12", 90, S.Hex(0xFFB0A8), 0, 236, 520, 94);

            var mini = S.Rect(p, "Line");
            S.Place(mini, 200, 760, 444, 110);
            var icons = StageIcons();
            for (int i = 0; i < 5; i++)
            {
                Img(mini, "Tile" + i, null, S.Hex(0x0F2A33), 92 * i, 0, 76, 76);
                Frame(mini, 92 * i, 0, 76, 76, 1, S.Hex(0x2E5E66));
                Img(mini, "Icon" + i, icons[i], S.Hex(0xCFE9E6), 92 * i + 14, 14, 48, 48);
            }
            Scroller(mini, "Belt", DashTile(), Color.white, 0, 92, 444, 8, 40, 8, -133f);

            var rank = S.Rect(p, "Rank");
            S.Place(rank, 200, 120, 900, 44);
            _rank = rank.gameObject.AddComponent<CanvasGroup>();
            Txt(rank, "Text", "巡航 ×5 → 高速巡航 ×10", 30, S.Hex(0x6FF0E4), 0, 0, 900, 44);
        }

        /// <summary>発射台・塔・船 (モックの rk1/rk2 の絵。content の左上 = モックの (1114, 300))。</summary>
        private void Pad(RectTransform content, float dx, out RectTransform rocket, out RectTransform flame)
        {
            float ox = -1114 + dx, oy = -300;
            var tower = Color.Lerp(S.Hex(0x0C1B22), S.Hex(0x2A3C44), 0.5f);
            // 塔 (2 本の柱と、筋交い)
            Img(content, "RailA", null, tower, 1404 + ox, 300 + oy, 8, 560);
            Img(content, "RailB", null, tower, 1468 + ox, 300 + oy, 8, 560);
            Img(content, "RailGlint", null, new Color(1f, 0.72f, 0.42f, 0.5f), 1404 + ox, 300 + oy, 2, 560);
            for (int k = 0; k < 13; k++)
            {
                float y = 310 + 40 * k + oy;
                Line(content, 1408 + ox, y, 1472 + ox, y + 40, 4, tower);
                Line(content, 1472 + ox, y, 1408 + ox, y + 40, 4, tower);
                Img(content, "Rung" + k, null, S.Hex(0x13262E), 1404 + ox, y - 1.5f, 72, 3);
            }
            for (int k = 0; k < 6; k++) Img(content, "Lamp" + k, null, S.Hex(0xFFB86A), 1478 + ox, 330 + 90 * k + oy, 5, 5);
            // 船
            rocket = S.Rect(content, "Rocket");
            S.Place(rocket, 1213 + ox, 322 + oy, 222, 510);
            flame = Raw(rocket, "Flame", "Escape/escape_flame", 71, 470, 80, 218, Color.white).rectTransform;
            flame.pivot = new Vector2(0.5f, 1f);
            flame.anchoredPosition = new Vector2(111, -468);
            Raw(rocket, "Body", "Escape/escape_rocket", 0, 0, 222, 510, Color.white);
            // 発射台 (暗い台・ティールの点線・両端の灯り)
            Img(content, "PadGlow", S.Glow(), new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.18f), 1150 + ox, 820 + oy, 360, 110);
            Img(content, "Pad", null, S.Hex(0x13262E), 1170 + ox, 858 + oy, 320, 30);
            Img(content, "PadTop", null, S.Hex(0x24434C), 1170 + ox, 858 + oy, 320, 3);
            for (int k = 0; k < 12; k++) Img(content, "PadDot" + k, null, S.Teal, 1190 + 24 * k + ox, 870 + oy, 12, 3);
            Img(content, "PadLampL", null, S.Hex(0xBFFFF4), 1158 + ox, 874 + oy, 18, 8);
            Img(content, "PadLampR", null, S.Hex(0xFFD9A0), 1454 + ox, 874 + oy, 18, 8);
        }

        // ---- 6 発進 ----
        private void BuildLaunch(RectTransform p)
        {
            _launchScene = S.Rect(p, "Shake");
            S.Place(_launchScene, 0, 0, W, H);
            WarmPlanet(_launchScene, false);
            var content = S.Rect(_launchScene, "PadContent");
            S.Place(content, 642, 260, 420, 640);
            Pad(content, 0, out _launchRocket, out _launchFlame);
            _count = Txt(_launchScene, "Count", "", 240, S.Gold, 1150, 300, 300, 300, TextAlignmentOptions.Center);
            _count.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            _count.rectTransform.anchoredPosition += new Vector2(150, -150);
            _launchFlash = Img(_launchScene, "Flash", Radial("liftoff", S.Hex(0xFFE6C0), new Color(1f, 0.9f, 0.75f, 0f), 0.5f, 0.8f, 0.6f), Color.white, 0, 0, W, H);
            // ほんの一瞬、次の惑星 (氷の結晶の地形) が見える
            var gl = S.Rect(p, "Glimpse");
            S.Place(gl, 0, 0, W, H);
            _glimpse = gl.gameObject.AddComponent<CanvasGroup>();
            IcePlanet(gl);
        }

        // ---- 7 タイトル ----
        private void BuildTitle(RectTransform p)
        {
            Img(p, "Bg", Radial("title", S.Hex(0x123848), S.Hex(0x020509), 0.5f, 0.4f, 0.7f), Color.white, 0, 0, W, H);
            Stars(p, 220f);
            _logo = S.Rect(p, "Logo");
            S.Place(_logo, 475, 330, 970, 147);
            Center(_logo);
            _logoGroup = _logo.gameObject.AddComponent<CanvasGroup>();
            var tex = Resources.Load<Texture2D>("Title/logo_mergeline");
            if (tex != null) { tex.filterMode = FilterMode.Point; Raw(_logo, "Art", "Title/logo_mergeline", 0, 0, 970, 147, Color.white); }
            else Txt(_logo, "Name", GameBrand.Name, 120, S.Orange, 0, 0, 970, 147, TextAlignmentOptions.Center, 8);
            Txt(_logo, "Sub", GameBrand.Subtitle, 34, S.Hex(0xCFF3EE), 0, 160, 970, 48, TextAlignmentOptions.Center, 8);
            var tag = S.Rect(p, "Tagline");
            S.Place(tag, 0, 620, W, 50);
            _tagline = tag.gameObject.AddComponent<CanvasGroup>();
            Txt(tag, "Text", "酸素が尽きる前に、惑星を脱出せよ", 34, S.Hex(0xCFF3EE), 0, 0, W, 50, TextAlignmentOptions.Center, 6);
        }

        // ---- スキップ ----
        private void BuildSkip()
        {
            var box = S.Rect(_stage, "Skip");
            S.Place(box, W - 40 - 660, H - 40 - 72, 660, 72);
            _skipGroup = box.gameObject.AddComponent<CanvasGroup>();
            _skipHint = Txt(box, "Hint", "もう一度タップでスキップ", 24, S.Sub, 0, 0, 420, 72, TextAlignmentOptions.Right);
            var b = S.Button(box, "Button", "スキップ", S.ButtonKind.Normal, 28, () => { if (!Closing) Skip(); }, _font);
            S.Place((RectTransform)b.transform, 440, 4, 220, 64);
            var icon = S.Image(b.transform, "Icon", LineGame.MaskSprite("play", LineGame.IconPlay), S.Text, false);
            S.Place(icon.rectTransform, 22, 22, 20, 20);
            var label = b.transform.Find("Label");
            if (label != null) S.Stretch((RectTransform)label, 40, 2, 10, 2);
            _skipGroup.alpha = 0f;
            _skipGroup.blocksRaycasts = false;
        }

        // ================= 時刻から描く =================

        private void Apply(float t)
        {
            for (int i = 0; i < _scenes.Length; i++)
            {
                float a = OpeningScript.SceneAlpha(i, t);
                _scenes[i].alpha = a;
                _scenes[i].gameObject.SetActive(a > 0.001f);
            }
            foreach (var s in _scrollers)
            {
                if (!s.img.gameObject.activeInHierarchy) continue;
                var r = s.img.uvRect;
                float speed = _reduced ? 0f : s.speed;
                s.img.uvRect = new Rect(Frac(t * speed / s.tileW), 0, r.width, r.height);
            }
            int scene = OpeningScript.SceneAt(t);
            float lt = t - OpeningScript.SceneStart[scene];
            switch (scene)
            {
                case 0: ApplyAlarm(t); break;
                case 1: ApplyCrash(t - 3f); break;
                case 2: ApplyWake(t); break;
                case 3: ApplyScan(t - 10f); break;
                case 4: ApplyFactory(t - 13f); break;
                case 5: ApplyShip(t); break;
                case 6: ApplyLaunch(t - 25f); break;
                case 7: ApplyTitle(t - 28f); break;
            }
            // 前の場面が消えていく間も最後の形で止めておく (重なりの 0.25 秒)
            if (scene > 0 && lt < OpeningScript.CrossFade)
            {
                float prev = OpeningScript.SceneStart[scene] - 0.001f;
                switch (scene - 1)
                {
                    case 0: ApplyAlarm(prev); break;
                    case 1: ApplyCrash(prev - 3f); break;
                    case 2: ApplyWake(prev); break;
                    case 3: ApplyScan(prev - 10f); break;
                    case 4: ApplyFactory(prev - 13f); break;
                    case 5: ApplyShip(prev); break;
                    case 6: ApplyLaunch(prev - 25f); break;
                }
            }
            ApplySkip();
        }

        private void ApplyAlarm(float t)
        {
            // 赤い縁取りが 0.8 秒で脈打ち、文字は 0.2 秒ごとに点滅する (控えめでは止める)
            float pulse = _reduced ? 0.7f : 1f - 0.8f * EaseInOut(PingPong(t / 0.4f));
            _redVignette.color = new Color(1f, 60 / 255f, 40 / 255f, 0.45f * pulse);
            _warnGroup.alpha = _reduced ? 1f : (Mathf.FloorToInt(t / 0.2f) % 2 == 0 ? 1f : 0.55f);
        }

        private void ApplyCrash(float lt)
        {
            float p = Bezier(.5f, 0f, .9f, .6f, Mathf.Clamp01(lt / 2.6f));
            _ship.anchoredPosition = new Vector2(-140 + 1420 * p, -(-170 + 1180 * p));
            _ship.localEulerAngles = new Vector3(0, 0, -(130 + 20 * p));
            bool falling = lt < 2.6f;
            _shipFlame.gameObject.SetActive(falling);
            if (falling) _shipFlame.localScale = new Vector3(1, Mathf.FloorToInt(lt / 0.05f) % 2 == 0 ? 1f : 0.7f, 1);
            foreach (var d in _dust)
            {
                float k = Mathf.Clamp01((lt - d.delay) / 1.4f);
                bool on = lt >= d.delay && k < 1f;
                d.img.enabled = on;
                if (!on) continue;
                float e = EaseOut(k);
                d.img.color = new Color(0xC0 / 255f, 0x80 / 255f, 0x60 / 255f, 0.9f * (1f - e));
                d.rt.localScale = Vector3.one * Mathf.Lerp(0.2f, 2.4f, e);
                d.rt.anchoredPosition = new Vector2(d.rt.anchoredPosition.x, d.y + 120 * e);
            }
            float f = lt >= 2.6f ? 1f - EaseOut(Mathf.Clamp01((lt - 2.6f) / 0.6f)) : 0f;
            _crashFlash.color = new Color(1, 1, 1, 0.9f * f * _flash);
            _crashTag.alpha = Mathf.Clamp01((lt - 2.8f) / 0.3f);
        }

        private void ApplyWake(float t)
        {
            float lt = t - 7f;
            float[] at = { 0.30f, 0.65f, 1.00f, 1.35f };
            for (int i = 0; i < _bootRows.Count; i++) _bootRows[i].alpha = lt >= at[i] ? 1f : 0f;
            _o2Box.alpha = Mathf.Clamp01((lt - 1.6f) / 0.2f);
            float o2 = OpeningScript.WakeOxygen(t);
            _o2Wake.text = OpeningScript.Clock(o2);
            _o2WakeBar.sizeDelta = new Vector2(500 * Mathf.Clamp01(o2 / 300f), 12);
        }

        private void ApplyScan(float lt)
        {
            float k = EaseInOut(Mathf.Clamp01(lt / 1.6f));
            _scan.anchoredPosition = new Vector2(0, -(300 + 700 * k));
            _ore.alpha = Mathf.Clamp01((lt - 1.5f) / 0.2f);
            _oreText.alpha = Mathf.Clamp01((lt - 1.7f) / 0.2f);
            float r = lt >= 1.5f ? Frac(lt - 1.5f) : 0f;
            float e = EaseOut(r);
            _oreRing.localScale = Vector3.one * Mathf.Lerp(0.5f, 1.8f, e);
            _oreRingImg.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, lt >= 1.5f ? 1f - e : 0f);
        }

        private void ApplyFactory(float lt)
        {
            foreach (var c in _cols)
            {
                float k = Mathf.Clamp01((lt - c.delay) / 0.35f);
                c.g.alpha = Mathf.Clamp01((lt - c.delay) / 0.12f);
                float s = lt < c.delay ? 0.6f : Mathf.LerpUnclamped(0.6f, 1f, Bezier(.2f, 1.6f, .4f, 1f, k));
                c.rt.localScale = new Vector3(s, s, 1);
            }
            // 2 台目のカード: 1 秒遅れて出て、4.5 秒で上のカードへ重なって消える (マージ)。4.9 秒で光って Lv2
            float k2 = Mathf.Clamp01((lt - 1.0f) / 0.35f);
            float m = Mathf.Clamp01((lt - 4.5f) / 0.4f);
            float me = m * m * m; // ease-in
            _tile2Group.alpha = lt < 1.0f ? 0f : Mathf.Clamp01((lt - 1.0f) / 0.12f) * (1f - me);
            float s2 = lt < 1.0f ? 0.6f : Mathf.LerpUnclamped(0.6f, 1f, Bezier(.2f, 1.6f, .4f, 1f, k2));
            _tile2.localScale = new Vector3(1, 1, 1);
            _tile2.anchoredPosition = new Vector2(0, 210 * me);
            _tile2.Find("Tile").localScale = new Vector3(s2, s2, 1);
            bool merged = lt >= 4.9f;
            _lv1.enabled = !merged;
            _lv2.enabled = merged;
            if (merged) _lv2.rectTransform.localScale = Vector3.one * Mathf.Lerp(2f, 1f, EaseOut(Mathf.Clamp01((lt - 4.9f) / 0.5f)));
            float f = merged ? 1f - EaseOut(Mathf.Clamp01((lt - 4.9f) / 0.5f)) : 0f;
            _mergeFlash.color = new Color(1, 1, 1, 0.9f * f * _flash);
            // ベルト: 3.2 秒で光が左から走り、3.6 秒から粒が流れる
            float lit = EaseOut(Mathf.Clamp01((lt - 3.2f) / 0.6f));
            _beltLit.localScale = new Vector3(lit, 1, 1);
            _beltLitImg.color = new Color(1, 1, 1, Mathf.Lerp(1f, 0.25f, lit));
            _beltLitImg.enabled = lt >= 3.2f;
            _beltFlow.alpha = lt >= 3.6f ? 1f : 0f;
        }

        private void ApplyShip(float t)
        {
            float lt = t - 19f;
            float reveal = Mathf.Clamp01(lt / 5.5f);
            float hide = 640 * (1f - reveal);
            S.Place(_buildMask, 1050, 260 + hide, 420, 640 - hide);
            _buildContent.anchoredPosition = new Vector2(0, hide);
            int pct = OpeningScript.ShipPercent(t);
            _pct.text = pct + "%";
            _pctBar.sizeDelta = new Vector2(520 * pct / 100f, 14);
            _o2Rush.text = OpeningScript.Clock(OpeningScript.RushOxygen(t));
            _rank.alpha = Mathf.Clamp01((lt - 3f) / 0.2f);
        }

        private void ApplyLaunch(float lt)
        {
            float t = lt + 25f;
            string n = OpeningScript.Countdown(t);
            _count.text = n;
            if (n.Length > 0)
            {
                float k = Mathf.Clamp01((t - OpeningScript.CountdownSince(t)) / 0.7f);
                float a = k < 0.2f ? EaseOut(k / 0.2f) : 1f;
                _count.alpha = a;
                _count.rectTransform.localScale = Vector3.one * (k < 0.2f ? Mathf.Lerp(1.6f, 1f, EaseOut(k / 0.2f)) : 1f);
            }
            // 2.1 秒で発進: 船だけ 1 秒で上へ (ease-in)。炎・光・ゆれ
            float up = Mathf.Clamp01((lt - 2.1f) / 1f);
            float ue = Bezier(.42f, 0f, 1f, 1f, up);
            _launchRocket.anchoredPosition = new Vector2(_launchRocket.anchoredPosition.x, -(322 - 300) + 1400 * ue);
            bool fire = lt >= 1.6f;
            _launchFlame.gameObject.SetActive(fire);
            if (fire) _launchFlame.localScale = new Vector3(1, (lt < 2.1f ? 0.5f : 1f) * (Mathf.FloorToInt(lt / 0.05f) % 2 == 0 ? 1f : 0.75f), 1);
            float f = lt >= 2.1f ? 1f - EaseOut(Mathf.Clamp01((lt - 2.1f) / 0.7f)) : 0f;
            _launchFlash.color = new Color(1, 1, 1, 0.9f * f * _flash);
            float sk = lt >= 2.1f && lt < 2.6f ? _shake : 0f;
            if (sk > 0f)
            {
                int step = Mathf.FloorToInt((lt - 2.1f) / (0.5f / 6f));
                Vector2[] off = { new Vector2(-8, 3), new Vector2(6, -4), new Vector2(-4, 2), Vector2.zero, new Vector2(3, -2), Vector2.zero };
                var o = off[Mathf.Clamp(step, 0, off.Length - 1)] * sk;
                _launchScene.anchoredPosition = new Vector2(o.x, -o.y);
            }
            else _launchScene.anchoredPosition = Vector2.zero;
            float g = Mathf.Clamp01((lt - 2.4f) / 1f);
            _glimpse.alpha = lt < 2.4f ? 0f : g < 0.4f ? 0.85f * EaseOut(g / 0.4f) : 0.85f * (1f - EaseOut((g - 0.4f) / 0.6f));
        }

        private void ApplyTitle(float lt)
        {
            float k = Mathf.Clamp01(lt / 0.9f);
            float s = Mathf.LerpUnclamped(1.3f, 1f, Bezier(.2f, 1.4f, .4f, 1f, k));
            _logo.localScale = new Vector3(s, s, 1);
            _logoGroup.alpha = EaseOut(Mathf.Clamp01(lt / 0.45f));
            _tagline.alpha = Mathf.Clamp01((lt - 0.6f) / 0.5f);
        }

        private void ApplySkip()
        {
            float since = _skip.ShownFor(_real);
            bool on = since >= 0f && !Closing;
            float a = !on ? 0f : Mathf.Min(Mathf.Clamp01(since / 0.15f), Mathf.Clamp01((OpeningSkip.HintSeconds - since) / 0.3f));
            _skipGroup.alpha = a;
            _skipGroup.blocksRaycasts = on;
        }

        // ================= 惑星の背景 =================

        private static readonly float[] WarmFar = { -20, 1100, -20, 868, 127, 835, 263, 864, 413, 887, 554, 856, 727, 893, 845, 894, 1019, 851, 1108, 831, 1300, 854, 1453, 889, 1539, 863, 1629, 887, 1741, 898, 1877, 869, 1940, 1100 };
        private static readonly float[] WarmNear = { -20, 1100, -20, 956, 81, 948, 146, 975, 227, 964, 339, 947, 436, 953, 538, 969, 624, 969, 743, 973, 856, 972, 959, 962, 1042, 941, 1098, 973, 1218, 955, 1278, 936, 1400, 970, 1485, 970, 1561, 950, 1627, 947, 1685, 968, 1797, 959, 1882, 951, 1940, 1100 };
        private static readonly float[][] WarmRocks = { new float[] { 140, 1080, 260, 990, 300, 990, 330, 1080 }, new float[] { 1650, 1080, 1700, 1000, 1760, 1000, 1820, 1080 } };

        /// <summary>着いた惑星 (プロメテウス): 夜空・輪のある茶色の惑星と月・山の影・点線の地面 (モックの svg)。dim は暗くする (調査・工場)。</summary>
        private void WarmPlanet(RectTransform p, bool dim)
        {
            Img(p, "Sky", VGrad("sky-warm", new[] { S.Hex(0x060B10), S.Hex(0x0E151C), S.Hex(0x2A1813), S.Hex(0x4A2416) }, new[] { 0f, .55f, .82f, 1f }), Color.white, 0, 0, W, H);
            Img(p, "StarsFixed", StarField(), Color.white, 0, 0, W, H);
            var pl = S.Rect(p, "Planet");
            S.Place(pl, 0, 0, W, H);
            pl.gameObject.AddComponent<CanvasGroup>().alpha = 0.5f;
            Img(pl, "Disc", PlanetDisc("warm", S.Hex(0xB8683E), S.Hex(0x5A2616), S.Hex(0x22100A)), Color.white, 930, 110, 500, 500);
            var ring = Img(pl, "Ring", EllipseRing(), new Color(0xD4 / 255f, 0x9A / 255f, 0x6A / 255f, 0.45f), 1180 - 440, 360 - 80, 880, 160).rectTransform;
            ring.pivot = new Vector2(0.5f, 0.5f);
            ring.anchoredPosition = new Vector2(1180, -360);
            ring.localEulerAngles = new Vector3(0, 0, 14);
            Img(p, "Moon", S.Disc(), new Color(0xCD / 255f, 0xBA / 255f, 0xA2 / 255f, 0.35f), 1496, 156, 68, 68);
            Img(p, "Haze", VGrad("haze-warm", new[] { new Color(0.784f, 0.392f, 0.227f, 0f), new Color(0.784f, 0.392f, 0.227f, 0.22f) }, new[] { 0f, 1f }), Color.white, 0, 760, W, 240);
            Img(p, "Far", Poly("warm-far", 0, 820, W, 260, WarmFar), new Color(0x2A / 255f, 0x16 / 255f, 0x10 / 255f, 0.9f), 0, 820, W, 260);
            Img(p, "Near", Poly("warm-near", 0, 930, W, 150, WarmNear), S.Hex(0x1A0D09), 0, 930, W, 150);
            for (int k = 0; k < 9; k++) Img(p, "Dash" + k, null, new Color(0.784f, 0.392f, 0.227f, 0.45f), 380 + 140 * k, 1012, 70, 6);
            foreach (var x in new[] { 360, 960, 1580 }) Img(p, "Light" + x, S.Disc(), new Color(1f, 0.698f, 0.478f, 0.8f), x - 3, 997, 6, 6);
            Img(p, "Rocks", Poly("warm-rocks", 0, 980, W, 100, WarmRocks), S.Hex(0x120806), 0, 980, W, 100);
            Img(p, "Vignette", Vignette("dark", 0.55f, 0.55f), Color.black, 0, 0, W, H);
            if (dim) Img(p, "Dim", null, new Color(0, 0, 0, 0.45f), 0, 0, W, H);
        }

        private static readonly float[] IceBack = { -20, 1100, -20, 840, 84, 784, 172, 834, 283, 763, 374, 799, 445, 860, 526, 790, 585, 765, 656, 832, 713, 740, 820, 755, 918, 856, 996, 800, 1058, 746, 1139, 841, 1252, 845, 1372, 806, 1466, 819, 1555, 838, 1612, 756, 1683, 766, 1752, 744, 1870, 769, 1940, 1100 };
        private static readonly float[][] IceCrystals =
        {
            new float[] { 849, 900, 902, 818, 914, 824, 966, 900 }, new float[] { 1624, 900, 1660, 760, 1668, 771, 1704, 900 },
            new float[] { 1685, 900, 1724, 751, 1733, 763, 1773, 900 }, new float[] { 1144, 900, 1182, 779, 1190, 789, 1228, 900 },
            new float[] { 1311, 900, 1367, 724, 1380, 738, 1436, 900 }, new float[] { 262, 900, 308, 822, 319, 828, 366, 900 },
            new float[] { 932, 900, 1010, 746, 1027, 758, 1104, 900 }, new float[] { 1446, 900, 1500, 721, 1512, 735, 1565, 900 },
            new float[] { 155, 900, 204, 732, 215, 746, 264, 900 }, new float[] { 1353, 900, 1408, 826, 1421, 832, 1476, 900 },
            new float[] { 472, 900, 518, 795, 528, 803, 573, 900 }, new float[] { 1514, 900, 1559, 698, 1569, 714, 1614, 900 },
            new float[] { 1648, 900, 1687, 779, 1695, 789, 1734, 900 }, new float[] { 904, 900, 941, 772, 949, 782, 986, 900 },
        };
        private static readonly float[] IceFront = { -20, 1100, -20, 893, 58, 958, 212, 947, 289, 914, 385, 898, 472, 893, 566, 918, 714, 912, 861, 910, 931, 898, 1049, 938, 1132, 901, 1249, 894, 1383, 893, 1499, 911, 1619, 942, 1769, 938, 1904, 893, 1940, 1100 };
        private static readonly float[][] IceSpikes =
        {
            new float[] { 120, 1080, 138, 900, 156, 1080 }, new float[] { 190, 1080, 208, 940, 226, 1080 }, new float[] { 1700, 1080, 1718, 880, 1736, 1080 },
            new float[] { 1770, 1080, 1788, 930, 1806, 1080 }, new float[] { 1640, 1080, 1658, 960, 1676, 1080 },
        };

        /// <summary>次の惑星 (氷の結晶の地形)。発進の一瞬だけ見せる。</summary>
        private void IcePlanet(RectTransform p)
        {
            Img(p, "Sky", VGrad("sky-ice", new[] { S.Hex(0x040A12), S.Hex(0x0A1A2A), S.Hex(0x12324A), S.Hex(0x1C4A62) }, new[] { 0f, .5f, .82f, 1f }), Color.white, 0, 0, W, H);
            Img(p, "StarsFixed", StarField(), new Color(0.87f, 0.96f, 1f, 1f), 0, 0, W, H);
            var pl = S.Rect(p, "Planet");
            S.Place(pl, 0, 0, W, H);
            pl.gameObject.AddComponent<CanvasGroup>().alpha = 0.45f;
            Img(pl, "Disc", PlanetDisc("ice", S.Hex(0xEAF6FA), S.Hex(0x9FC6D6), S.Hex(0x4A6A7A)), Color.white, 1250, 190, 220, 220);
            Img(p, "Back", Poly("ice-back", 0, 730, W, 350, IceBack), new Color(0x0E / 255f, 0x22 / 255f, 0x34 / 255f, 0.95f), 0, 730, W, 350);
            Img(p, "Crystals", Poly("ice-crystals", 0, 690, W, 210, IceCrystals), S.Hex(0x133048), 0, 690, W, 210);
            Img(p, "Front", Poly("ice-front", 0, 880, W, 200, IceFront), S.Hex(0x0A1824), 0, 880, W, 200);
            Img(p, "Spikes", Poly("ice-spikes", 0, 870, W, 210, IceSpikes), S.Hex(0x12283A), 0, 870, W, 210);
            Img(p, "Frost", null, new Color(0.75f, 0.94f, 1f, 0.06f), 0, 990, W, 90);
            Img(p, "Vignette", Vignette("dark", 0.55f, 0.55f), Color.black, 0, 0, W, H);
        }

        // ================= 部品 =================

        private Image Img(Transform p, string name, Sprite sprite, Color c, float x, float y, float w, float h)
        {
            var img = S.Image(p, name, sprite, c, false);
            S.Place(img.rectTransform, x, y, w, h);
            return img;
        }

        private RawImage Raw(Transform p, string name, string path, float x, float y, float w, float h, Color c)
        {
            var rt = S.Rect(p, name);
            S.Place(rt, x, y, w, h);
            var raw = rt.gameObject.AddComponent<RawImage>();
            raw.texture = Resources.Load<Texture2D>(path);
            raw.color = raw.texture == null ? new Color(0, 0, 0, 0) : c;
            raw.raycastTarget = false;
            return raw;
        }

        private TextMeshProUGUI Txt(Transform p, string name, string text, float size, Color c, float x, float y, float w, float h,
            TextAlignmentOptions align = TextAlignmentOptions.Left, float spacingPx = 0f)
        {
            var t = S.Label(p, name, text, size, c, align, _font);
            S.Place(t.rectTransform, x, y, w, h);
            if (spacingPx > 0f) t.characterSpacing = spacingPx / size * 100f;
            t.alignment = align == TextAlignmentOptions.Left ? TextAlignmentOptions.TopLeft
                : align == TextAlignmentOptions.Right ? TextAlignmentOptions.TopRight
                : align == TextAlignmentOptions.Center ? TextAlignmentOptions.Top : align;
            if (h >= size * 1.6f) t.alignment = align == TextAlignmentOptions.Center ? TextAlignmentOptions.Center : align == TextAlignmentOptions.Right ? TextAlignmentOptions.Right : TextAlignmentOptions.Left;
            return t;
        }

        /// <summary>枠線 (4 本の細い線)。</summary>
        private void Frame(Transform p, float x, float y, float w, float h, float th, Color c)
        {
            Img(p, "FrameT", null, c, x, y, w, th);
            Img(p, "FrameB", null, c, x, y + h - th, w, th);
            Img(p, "FrameL", null, c, x, y, th, h);
            Img(p, "FrameR", null, c, x + w - th, y, th, h);
        }

        private void HudFrame(RectTransform p) => Frame(p, 40, 40, W - 80, H - 80, 2, new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.35f));

        /// <summary>2 点を結ぶ線 (傾けた細い四角)。</summary>
        private void Line(Transform p, float x1, float y1, float x2, float y2, float th, Color c)
        {
            float dx = x2 - x1, dy = y2 - y1;
            var img = Img(p, "Brace", null, c, x1, y1, Mathf.Sqrt(dx * dx + dy * dy), th);
            img.rectTransform.pivot = new Vector2(0f, 0.5f);
            img.rectTransform.anchoredPosition = new Vector2(x1, -y1);
            img.rectTransform.localEulerAngles = new Vector3(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
        }

        /// <summary>流れる星 (横に流れる。speed は 1 秒に動くピクセル)。</summary>
        private void Stars(RectTransform p, float speed) => Scroller(p, "Stars", StarTile(), Color.white, 0, 0, W, H, 220, 180, speed);

        private void Scroller(Transform p, string name, Texture2D tex, Color c, float x, float y, float w, float h, float tileW, float tileH, float speed)
        {
            var rt = S.Rect(p, name);
            S.Place(rt, x, y, w, h);
            var raw = rt.gameObject.AddComponent<RawImage>();
            raw.texture = tex;
            raw.color = c;
            raw.raycastTarget = false;
            raw.uvRect = new Rect(0, 0, w / tileW, h / tileH);
            _scrollers.Add((raw, speed, tileW, tileH));
        }

        /// <summary>左上の位置はそのままで、軸を真ん中にする (拡大・回転を真ん中から)。</summary>
        private static void Center(RectTransform rt)
        {
            var size = rt.sizeDelta;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition += new Vector2(size.x / 2f, -size.y / 2f);
        }

        // ================= 動きの曲線 =================

        private static float Frac(float v) => v - Mathf.Floor(v);
        private static float PingPong(float v) { float f = Frac(v / 2f) * 2f; return f < 1f ? f : 2f - f; }
        private static float EaseOut(float k) => Bezier(0f, 0f, .58f, 1f, k);
        private static float EaseInOut(float k) => Bezier(.42f, 0f, .58f, 1f, k);

        /// <summary>CSS の cubic-bezier(x1, y1, x2, y2) (x から y を求める)。</summary>
        internal static float Bezier(float x1, float y1, float x2, float y2, float x)
        {
            x = Mathf.Clamp01(x);
            float lo = 0f, hi = 1f, u = x;
            for (int i = 0; i < 24; i++)
            {
                float bx = Cubic(x1, x2, u);
                if (Mathf.Abs(bx - x) < 1e-4f) break;
                if (bx < x) lo = u; else hi = u;
                u = (lo + hi) * 0.5f;
            }
            return Cubic(y1, y2, u);
        }

        private static float Cubic(float a, float b, float u) => 3f * a * (1 - u) * (1 - u) * u + 3f * b * (1 - u) * u * u + u * u * u;

        // ================= 絵 (コードで作って覚えておく) =================

        private static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Texture2D> Textures = new Dictionary<string, Texture2D>();

        private static Sprite Cached(string key, int w, int h, Func<int, int, Color> pixel)
        {
            if (Sprites.TryGetValue(key, out var s)) return s;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = pixel(x, y);
            s = S.Make(px, w, h, Vector4.zero, FilterMode.Bilinear);
            Sprites[key] = s;
            return s;
        }

        /// <summary>縦のグラデーション (上から stops の位置で colors)。</summary>
        private static Sprite VGrad(string key, Color[] colors, float[] stops) => Cached("vg-" + key, 4, 256, (x, y) =>
        {
            float v = 1f - (y + 0.5f) / 256f;
            return Sample(colors, stops, v);
        });

        /// <summary>横のグラデーション (左 a → 右 b)。</summary>
        private static Sprite HGrad(string key, Color a, Color b) => Cached("hg-" + key, 256, 4, (x, y) => Color.Lerp(a, b, (x + 0.5f) / 256f));

        private static Color Sample(Color[] colors, float[] stops, float v)
        {
            if (v <= stops[0]) return colors[0];
            for (int i = 1; i < stops.Length; i++)
                if (v <= stops[i]) return Color.Lerp(colors[i - 1], colors[i], (v - stops[i - 1]) / Mathf.Max(1e-4f, stops[i] - stops[i - 1]));
            return colors[colors.Length - 1];
        }

        /// <summary>CSS の radial-gradient(ellipse at cx cy, inner, outer end) に近いもの (16:9 の縦横比)。</summary>
        private static Sprite Radial(string key, Color inner, Color outer, float cx, float cy, float end) => Cached("rad-" + key, 96, 54, (x, y) =>
        {
            float u = (x + 0.5f) / 96f, v = 1f - (y + 0.5f) / 54f;
            float dx = (u - cx) / Mathf.Max(cx, 1 - cx), dy = (v - cy) / Mathf.Max(cy, 1 - cy);
            float d = Mathf.Sqrt(dx * dx + dy * dy) / 1.41421f;
            return Color.Lerp(inner, outer, Mathf.Clamp01(d / end));
        });

        /// <summary>周りを暗く (色は Image の色で)。from より外が濃くなり、端で peak。</summary>
        private static Sprite Vignette(string key, float from, float peak) => Cached("vig-" + key, 96, 54, (x, y) =>
        {
            float u = (x + 0.5f) / 96f, v = 1f - (y + 0.5f) / 54f;
            float d = Mathf.Sqrt(Sq((u - 0.5f) / 0.75f) + Sq((v - 0.45f) / 0.75f)) * 1.0f;
            float a = Mathf.Clamp01((d - from) / Mathf.Max(0.05f, 0.75f - from * 0.5f));
            return new Color(1, 1, 1, a * peak);
        });

        private static float Sq(float v) => v * v;

        /// <summary>中心が明るい丸 (土ぼこり)。</summary>
        private static Sprite SoftDot() => Cached("softdot", 64, 64, (x, y) =>
        {
            float d = Mathf.Sqrt(Sq((x + 0.5f) / 32f - 1f) + Sq((y + 0.5f) / 32f - 1f));
            return new Color(1, 1, 1, Mathf.Clamp01(1f - d / 0.7f));
        });

        /// <summary>丸い輪 (鉱脈の印)。</summary>
        private static Sprite RingSprite() => Cached("ring", 128, 128, (x, y) =>
        {
            float d = Mathf.Sqrt(Sq(x + 0.5f - 64f) + Sq(y + 0.5f - 64f));
            float edge = Mathf.Abs(d - 61f);
            return new Color(1, 1, 1, Mathf.Clamp01(2.2f - edge));
        });

        /// <summary>惑星 (左上が明るい丸。縁はなめらか)。</summary>
        private static Sprite PlanetDisc(string key, Color c0, Color c1, Color c2) => Cached("planet-" + key, 256, 256, (x, y) =>
        {
            float fx = (x + 0.5f) / 256f, fy = 1f - (y + 0.5f) / 256f;
            float r = Mathf.Sqrt(Sq(fx - 0.5f) + Sq(fy - 0.5f)) * 256f;
            float a = Mathf.Clamp01(128f - r);
            float g = Mathf.Sqrt(Sq(fx - 0.4f) + Sq(fy - 0.35f)) / 0.7f;
            var c = g < 0.6f ? Color.Lerp(c0, c1, g / 0.6f) : Color.Lerp(c1, c2, Mathf.Clamp01((g - 0.6f) / 0.4f));
            c.a = a;
            return c;
        });

        /// <summary>惑星の輪 (楕円 430×70・太さ 10 を半分の大きさで)。</summary>
        private static Sprite EllipseRing() => Cached("ellipse", 440, 80, (x, y) =>
        {
            float px = x + 0.5f - 220f, py = y + 0.5f - 40f;
            const float rx = 215f, ry = 35f;
            float f = Sq(px / rx) + Sq(py / ry) - 1f;
            float g = 2f * Mathf.Sqrt(Sq(px / (rx * rx)) + Sq(py / (ry * ry)));
            float dist = Mathf.Abs(f / Mathf.Max(1e-4f, g));
            return new Color(1, 1, 1, Mathf.Clamp01(3f - dist));
        });

        /// <summary>多角形を塗る (座標はモックの 1920×1080。x0, y0, w, h の範囲を半分の大きさの絵にする)。</summary>
        private static Sprite Poly(string key, float x0, float y0, float w, float h, params float[][] polys)
        {
            if (Sprites.TryGetValue("poly-" + key, out var s)) return s;
            const float scale = 0.5f;
            int tw = Mathf.CeilToInt(w * scale), th = Mathf.CeilToInt(h * scale);
            var cov = new float[tw * th];
            var xs = new List<float>();
            for (int row = 0; row < th; row++)
            {
                float yy = y0 + (th - row - 0.5f) / scale;
                foreach (var poly in polys)
                {
                    xs.Clear();
                    int n = poly.Length / 2;
                    for (int i = 0; i < n; i++)
                    {
                        int j = (i + 1) % n;
                        float ax = poly[2 * i], ay = poly[2 * i + 1], bx = poly[2 * j], by = poly[2 * j + 1];
                        if ((ay <= yy && by > yy) || (by <= yy && ay > yy)) xs.Add(ax + (yy - ay) / (by - ay) * (bx - ax));
                    }
                    xs.Sort();
                    for (int k = 0; k + 1 < xs.Count; k += 2)
                    {
                        float a = (xs[k] - x0) * scale, b = (xs[k + 1] - x0) * scale;
                        int from = Mathf.Max(0, Mathf.FloorToInt(a)), to = Mathf.Min(tw - 1, Mathf.CeilToInt(b));
                        for (int px = from; px <= to; px++)
                        {
                            float c = Mathf.Clamp01(Mathf.Min(px + 1, b) - Mathf.Max(px, a));
                            int idx = row * tw + px;
                            cov[idx] = Mathf.Min(1f, cov[idx] + c);
                        }
                    }
                }
            }
            var pix = new Color32[tw * th];
            for (int i = 0; i < pix.Length; i++) pix[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(cov[i] * 255f));
            s = S.Make(pix, tw, th, Vector4.zero, FilterMode.Bilinear);
            Sprites["poly-" + key] = s;
            return s;
        }

        private static Sprite Poly(string key, float x0, float y0, float w, float h, float[] poly) => Poly(key, x0, y0, w, h, new[] { poly });

        /// <summary>止まった星 (惑星の空。乱数の種は決めてある)。</summary>
        private static Sprite StarField()
        {
            if (Sprites.TryGetValue("starfield", out var s)) return s;
            const int w = 480, h = 270;
            var px = new Color32[w * h];
            var rng = new System.Random(20261213);
            for (int i = 0; i < 110; i++)
            {
                int x = rng.Next(w), y = rng.Next(h / 3, h);
                byte a = (byte)rng.Next(70, 230);
                px[y * w + x] = new Color32(255, 255, 255, a);
            }
            s = S.Make(px, w, h, Vector4.zero, FilterMode.Bilinear);
            Sprites["starfield"] = s;
            return s;
        }

        /// <summary>流れる星の 1 枚 (220×180 に 3 つ。繰り返して敷く)。</summary>
        private static Texture2D StarTile() => Tile("stars", 220, 180, (x, y) =>
        {
            int yy = 179 - y;
            if (Near(x, yy, 20, 30, 1)) return new Color(0.81f, 0.96f, 0.95f, 0.9f);
            if (Near(x, yy, 140, 90, 1.5f)) return Color.white;
            if (Near(x, yy, 80, 150, 1)) return new Color(0.6f, 1f, 0.8f, 0.8f);
            return new Color(1, 1, 1, 0);
        });

        private static bool Near(int x, int y, float cx, float cy, float r) => Sq(x + 0.5f - cx) + Sq(y + 0.5f - cy) <= r * r + 0.5f;

        /// <summary>ベルトを流れる粒 (96 ごとに明るい点)。</summary>
        private static Texture2D FlowTile() => Tile("flow", 96, 12, (x, y) =>
        {
            float u = (x + 0.5f) / 96f;
            if (u >= 0.88f) return S.Hex(0xCFFFF8);
            if (u >= 0.7f) return new Color(S.Teal.r, S.Teal.g, S.Teal.b, 0.6f * (u - 0.7f) / 0.18f);
            return new Color(1, 1, 1, 0);
        });

        /// <summary>小さな点線 (40 ごとに 16)。</summary>
        private static Texture2D DashTile() => Tile("dash", 40, 8, (x, y) => x >= 24 ? S.Hex(0xCFFFF8) : new Color(1, 1, 1, 0));

        private static Texture2D Tile(string key, int w, int h, Func<int, int, Color> pixel)
        {
            if (Textures.TryGetValue(key, out var t)) return t;
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = pixel(x, y);
            var s = S.Make(px, w, h, Vector4.zero, FilterMode.Bilinear, TextureWrapMode.Repeat);
            t = s.texture;
            Textures[key] = t;
            return t;
        }

        // ---- 工程のドット絵 (モックの 12×12 のアイコン) ----

        private static Sprite Glyph(string key, string[] rows) => LineGame.MaskSprite("op-" + key, rows);

        private static Sprite[] StageIcons() => new[]
        {
            Glyph("drill", GDrill), Glyph("fire", GFire), Glyph("gear", GGear), Glyph("arm", GArm), Glyph("ship", GShip),
        };

        private static readonly string[] GDrill = { "..XXXXXXXX..", "..X......X..", "..XXXXXXXX..", "...XXXXXX...", "...X.XX.X...", "....XXXX....", "....X..X....", ".....XX.....", ".....XX.....", "......X.....", "......X.....", "............" };
        private static readonly string[] GFire = { ".....X......", ".....XX.....", "....XXX.....", "...XXXX..X..", "...XXXXX.XX.", "..XXX.XXXX..", "..XX...XXX..", ".XX.....XX..", ".XX..X..XX..", ".XX.XXX.XX..", "..XXXXXXX...", "...XXXXX...." };
        private static readonly string[] GGear = { ".....XX.....", "..X.XXXX.X..", "..XXXXXXXX..", "...XXX.XXX..", ".XXXX..XXXX.", ".XXX....XXX.", ".XXX....XXX.", ".XXXX..XXXX.", "...XXX.XXX..", "..XXXXXXXX..", "..X.XXXX.X..", ".....XX....." };
        private static readonly string[] GArm = { ".......XXXX.", "......X....X", ".....X..XX.X", "....X..X..X.", "...X..X.....", "..X..X......", ".X..X.......", ".XXXX.......", "............", ".XXXXXXX....", "XXXXXXXXX...", "XXXXXXXXX..." };
        private static readonly string[] GShip = { ".....X......", "....XXX.....", "...XX.XX....", "...X...X....", "...X.X.X....", "...X...X....", "..XX...XX...", ".X.X...X.X..", "X..XXXXX..X.", "X..X.X.X..X.", "...X.X.X....", "...X...X...." };
        private static readonly string[] GDiamond = { "............", ".....XX.....", "....XXXX....", "...XXXXXX...", "..XXXXXXXX..", ".XXXXXXXXXX.", "..XXXXXXXX..", "...XXXXXX...", "....XXXX....", ".....XX.....", "............", "............" };
    }
}

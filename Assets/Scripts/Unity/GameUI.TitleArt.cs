using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// タイトル画面の絵と動き (Issue #57。モック: Tools/design-mock-title/index.html)。GameUI の続き (partial)。
    ///
    /// 絵はドット絵の3枚の静止画 (不時着した惑星の発射場。Tools/title-art/make_title_pixel.py で作る):
    ///   back  = 空・オーロラ・昇る大きな月・山並み (横に伸ばす)
    ///   right = 投光器・塔型クレーン・発射塔・足場と作業員・作りかけの帰還船・発射台 (右端からの距離を保つ)
    ///   front = 地面・墜落した船・居住ドーム・精錬所・ベルト・手前の配管・暗がり (横に伸ばす)
    /// 並びは左上にロゴ、その下に縦のメニュー (工事現場の鉄板のボタン。Issue #163)。
    /// 絵は 1 ドット = 1px (480x270) で持ち、最近傍で 1920x1080 に広げて出す (Resources/Title はドット絵の取り込み設定)。
    /// 動く部品 (星のまたたき・窓の明かり・煙・荷物など) は Resources/Title/title_fx.json の一覧から小さな四角や丸で重ねる。
    /// 画面全体は 1920×1080 の設計の座標で組み、縦が足りなければ縮める (横長の画面では横に広げる)。
    ///
    /// ゲーム名は GameBrand (Core) の1か所だけ。ロゴはドット絵 (Resources/Title/logo_mergeline.png・logo_letters.json。Tools/logo.zip から)。
    /// 名前を変えるときは GameBrand.Name を書き換え、同じ形の画像と文字の位置の JSON を差し替える
    /// (画像の文字が名前と合わない間は、ドット絵の代わりに文字で出す)。
    /// </summary>
    public sealed partial class GameUI
    {
        private const float TitleW = 1920f, TitleH = 1080f;
        private static readonly Color TitleSky = ConsoleSkin.Hex(0x02070C);
        private static readonly Color LogoColor = ConsoleSkin.Hex(0xFFB060);
        private static readonly Color LogoMid = ConsoleSkin.Hex(0xB04E18);
        private static readonly Color LogoDeep = ConsoleSkin.Hex(0x5A2408);
        private static readonly Color CopyColor = ConsoleSkin.Hex(0xCFF3EE);
        private static readonly Color ContinueSubColor = ConsoleSkin.Hex(0x3A1A04); // オレンジの上で読めるよう濃いめ

        /// <summary>「発進」の2行目。キャッチコピー (不時着した惑星で、帰る船を完成させよう) と食い違わない言い方にする。</summary>
        internal const string LaunchSubText = "工場を建てて\n脱出をめざす"; // 2 行 (大きな「発進」の右に収める)

        /// <summary>登場の演出の長さ (秒)。この間に画面を押すと最後まで飛ばす。</summary>
        internal const float TitleIntroSeconds = 2.7f;

        [Serializable] private sealed class TitleFxList { public TitleFxItem[] items; }
        [Serializable] private sealed class TitleFxItem
        {
            public string k, layer, color;
            public bool circle;
            public float x, y, w, h, o, L, dur, delay;
        }

        private sealed class TitleFx
        {
            public TitleFxItem Def;
            public RectTransform Rt;
            public Graphic G;
            public Vector2 Base;
        }

        private sealed class Reveal
        {
            public RectTransform Rt;
            public CanvasGroup Group;
            public float Start, Length, Rise;
            public Vector2 Base;
            public bool Steps; // 1文字ずつ落ちる (steps(6))
        }

        private RectTransform _titleStage;   // 設計の座標 (1920×1080) の絵と文字。縦に合わせて縮める
        private RectTransform _titleArt;     // 絵の3枚 (ステージの中、下寄せ)
        private RectTransform _titleSkyFill; // 画面の上の余り (空の色)
        private readonly List<TitleFx> _titleFx = new List<TitleFx>();
        private readonly List<Reveal> _titleReveals = new List<Reveal>();
        private readonly List<Graphic> _logoShines = new List<Graphic>(); // ロゴの1文字ずつの白い重ね (時々光る)
        private Image _continueGlow;
        private Button _titleNewButton, _titleSlotsButton;
        // 「発進/再開」の中身 (Issue #122)
        // 並び (Issue #163): 左上にロゴ (1400 幅の組みを LogoScale 倍)、その下に縦のメニュー。大きさは鉄板の絵 (btn_*.png) と同じ
        // ロゴの組みは 1400 幅の中にドット絵 (909 幅) を真ん中に置いたもの。左端を LogoX にそろえる
        private const float LogoX = 96f, LogoY = 72f, LogoScale = 0.9f, LogoArtW = 909f;
        private const float MenuX = 120f, MenuY = 340f;
        private const float LaunchW = 560f, LaunchH = 128f, TreeW = 560f, NewW = 560f, PlateH = 88f, SmallH = 72f, TitleGap = 18f;
        private const float PlateTextX = 96f, PlateLabelW = 200f; // 鉄板のボタンの文字の左 (左の注意の帯とアイコンの右) と、名前の幅 (右は添え書き)
        private static readonly Color LaunchInk = ConsoleSkin.Hex(0x1B0E05);
        private RectTransform _titleRow;
        private TextMeshProUGUI _launchEn, _launchJp;
        private Image _launchSweep;
        private readonly List<RectTransform> _launchChevrons = new List<RectTransform>();
        private RectTransform _titleLogo;     // 左上のロゴ (ノッチの分だけ右へ寄せる)
        private Button _titleSettingsButton, _titleAchButton;
        private TextMeshProUGUI _titleAchCount; // 「実績」の右の 3 / 16
        private float _titleLeftInset;        // 左のノッチ・角の丸みで隠れる幅 (設計の座標)
        private Vector2 _titleSafeMin = Vector2.zero;
        private float _titleSafeCheckAt;
        private Vector2 _titleSafeMax = Vector2.one;
        private TextMeshProUGUI _continueSub;
        private float _titleShownAt = -100f;
        private Vector2 _titleStageSize;
        private bool _titleHasSave;

        /// <summary>設計の座標 (幅 w・高さ h の画面) を何倍で出すか: 縦か横の足りない方に合わせる (16:9 で 1)。</summary>
        internal static float TitleStageScale(float w, float h)
            => Mathf.Max(0.01f, Mathf.Min(h / TitleH, w / TitleW));

        /// <summary>セーブは1データだけ (スロットは選ばない)。タイトルからはいつもこのスロットで始める・再開する。</summary>
        internal const int TitleDataSlot = 1;

        /// <summary>「はじめから」の確認待ち (この時刻までにもう一度押すと、データを消して始める)。0 なら待っていない。</summary>
        private float _titleNewArmUntil;
        private TextMeshProUGUI _titleNewSub, _titleNewLabel;

        /// <summary>「再開」の2行目 (惑星の名前・船の完成度)。</summary>
        internal static string ContinueSubText(SlotSummary s)
            => s == null ? "" : $"{s.PlanetName}\n船 {SlotSummary.Percent(s.Development)}"; // 2 行 (大きな「再開」の右に収める)

        /// <summary>「続きから」でそのまま再開するスロット: 最後に遊んだスロットが読めればそれ、無ければ 0 (スロット選択を開く)。</summary>
        internal static int ContinueSlot(IReadOnlyList<SlotSummary> slots, int lastSlot)
        {
            if (slots == null || !Profile.IsValidSlot(lastSlot) || lastSlot > slots.Count) return 0;
            var s = slots[lastSlot - 1];
            return s != null && s.HasData && s.Readable ? lastSlot : 0;
        }

        // ================= 組み立て =================

        private void BuildTitleArt(Transform titleRoot)
        {
            var sky = ConsoleSkin.Image(titleRoot, "TitleSky", null, TitleSky);
            ConsoleSkin.Stretch(sky.rectTransform);
            _titleSkyFill = sky.rectTransform;

            _titleStage = ConsoleSkin.Rect(titleRoot, "TitleStage");
            _titleStage.anchorMin = _titleStage.anchorMax = new Vector2(0.5f, 0f);
            _titleStage.pivot = new Vector2(0.5f, 0f);
            _titleStage.anchoredPosition = Vector2.zero;
            _titleStage.sizeDelta = new Vector2(TitleW, TitleH);

            _titleArt = ConsoleSkin.Rect(_titleStage, "TitleArt");
            ConsoleSkin.Stretch(_titleArt);
            var layers = new Dictionary<string, RectTransform>
            {
                ["back"] = TitleLayer("back", "Title/title_back", stretch: true),
                ["right"] = TitleLayer("right", "Title/title_right", stretch: false),
            };
            // 動く部品は、その層の絵の上に重ねる (街並みの手前の煙が街の後ろに隠れないよう、front の部品は front の上)
            layers["front"] = TitleLayer("front", "Title/title_front", stretch: true);
            BuildTitleFx(layers);
        }

        private RectTransform TitleLayer(string name, string path, bool stretch)
        {
            var tex = Resources.Load<Texture2D>(path);
            var rt = ConsoleSkin.Rect(_titleArt, "Layer-" + name);
            if (stretch)
            {
                ConsoleSkin.Stretch(rt);
            }
            else
            {
                rt.anchorMin = new Vector2(1f, 0f);
                rt.anchorMax = new Vector2(1f, 1f);
                rt.pivot = new Vector2(1f, 0.5f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(TitleW, 0f);
            }
            if (tex != null)
            {
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Point; // 1 ドット = 1px の絵を広げて出す (ドットをにじませない)
                var img = rt.gameObject.AddComponent<RawImage>();
                img.texture = tex;
                img.raycastTarget = false;
            }
            return rt;
        }

        private void BuildTitleFx(Dictionary<string, RectTransform> layers)
        {
            var json = Resources.Load<TextAsset>("Title/title_fx");
            if (json == null) return;
            TitleFxList list;
            try { list = JsonUtility.FromJson<TitleFxList>(json.text); }
            catch (Exception) { return; }
            if (list == null || list.items == null) return;
            foreach (var d in list.items)
            {
                if (d == null || !layers.TryGetValue(d.layer ?? "", out var layer)) continue;
                bool stretched = d.layer != "right";
                Sprite sprite = d.circle ? ConsoleSkin.Disc() : null;
                var color = ParseHex(d.color);
                var img = ConsoleSkin.Image(layer, "Fx-" + d.k, sprite, color, sliced: false);
                var rt = img.rectTransform;
                float cx = d.x + d.w / 2f, cy = d.y + d.h / 2f;
                // 横に伸ばす層は、画面の幅に対する割合の位置 (絵と一緒に動く)。右の層は右端からの距離のまま
                rt.anchorMin = rt.anchorMax = stretched ? new Vector2(cx / TitleW, 1f) : new Vector2(0f, 1f);
                rt.pivot = new Vector2(0.5f, 0.5f);
                var basePos = stretched ? new Vector2(0f, -cy) : new Vector2(cx, -cy);
                rt.anchoredPosition = basePos;
                rt.sizeDelta = new Vector2(Mathf.Max(1f, d.w), Mathf.Max(1f, d.h));
                if (d.k == "meteor")
                {
                    // 流れ星: 細い帯 (右へ行くほど明るい)。動きは UpdateTitleArt
                    img.sprite = HorizontalFade();
                    rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
                    rt.pivot = new Vector2(0f, 0.5f);
                }
                _titleFx.Add(new TitleFx { Def = d, Rt = rt, G = img, Base = rt.anchoredPosition });
            }
        }

        private static Sprite _fadeSprite;

        /// <summary>左が透明・右が白の横の帯 (流れ星の尾)。</summary>
        private static Sprite HorizontalFade()
        {
            if (_fadeSprite != null) return _fadeSprite;
            const int w = 64;
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w];
            for (int i = 0; i < w; i++) px[i] = new Color32(255, 255, 255, (byte)(255 * i / (w - 1)));
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _fadeSprite = Sprite.Create(tex, new Rect(0, 0, w, 1), new Vector2(0.5f, 0.5f), 100f);
            return _fadeSprite;
        }

        private static Color ParseHex(string s)
        {
            if (!string.IsNullOrEmpty(s) && s[0] == '#' && s.Length == 7
                && int.TryParse(s.Substring(1), System.Globalization.NumberStyles.HexNumber, null, out int v))
                return ConsoleSkin.Hex(v);
            return Color.white;
        }

        /// <summary>
        /// ロゴ (ゲーム名と副題)・キャッチコピー・ボタン・右上の設定と実績。
        /// 並び: 左上にロゴ、その下に縦のメニュー (工事現場の鉄板のボタン。Issue #163)、右半分は発射場の絵。
        /// </summary>
        private void BuildTitleHud()
        {
            // ---- ロゴ (左上。設計 1400 幅の組みを縮めて置く: 上にドット絵のゲーム名、14 下に副題、16 下にキャッチコピー) ----
            var logoWrap = ConsoleSkin.Rect(_titleStage, "TitleLogo");
            logoWrap.anchorMin = logoWrap.anchorMax = new Vector2(0f, 1f);
            logoWrap.pivot = new Vector2(0f, 1f);
            logoWrap.anchoredPosition = new Vector2(LogoLeft(0f), -LogoY);
            _titleLogo = logoWrap;
            logoWrap.sizeDelta = new Vector2(1400f, 300f);
            logoWrap.localScale = new Vector3(LogoScale, LogoScale, 1f);
            AddReveal(logoWrap, 0.3f, 1.0f, 30f);

            var glow = ConsoleSkin.Image(logoWrap, "LogoGlow", ConsoleSkin.Glow(), new Color(1f, 0.54f, 0.24f, 0.22f), sliced: false);
            ConsoleSkin.Place(glow.rectTransform, 150f, -70f, 1100f, 280f);

            float logoH = BuildLogoLetters(logoWrap);
            float y = logoH + 14f;
            var sub = ConsoleSkin.Label(logoWrap, "LogoSubtitle", GameBrand.Subtitle, 48, ConsoleSkin.Hex(0xE8FBF8), TextAlignmentOptions.Center, fontAsset);
            sub.characterSpacing = 12;
            ConsoleSkin.Place(sub.rectTransform, 0f, y, 1400f, 48f);
            var subShadow = sub.gameObject.AddComponent<Shadow>();
            subShadow.effectColor = ConsoleSkin.Hex(0x0B3A3C);
            subShadow.effectDistance = new Vector2(0f, -3f);
            AddReveal(sub.rectTransform, 1.25f, 0.6f, -10f);
            y += 48f + 16f;

            // ---- キャッチコピー (両側にティールの線) ----
            var copy = ConsoleSkin.Rect(logoWrap, "TitleCopy");
            ConsoleSkin.Place(copy, 0f, y, 1400f, 44f);
            var copyText = ConsoleSkin.Label(copy, "Text", "不時着した惑星で、帰る船を完成させよう", 36, CopyColor, TextAlignmentOptions.Center, fontAsset);
            copyText.characterSpacing = 8;
            ConsoleSkin.Stretch(copyText.rectTransform);
            var cs = copyText.gameObject.AddComponent<Shadow>();
            cs.effectColor = new Color(0f, 0f, 0f, 0.8f);
            cs.effectDistance = new Vector2(0f, -2f);
            float textW = copyText.preferredWidth > 1f ? copyText.preferredWidth : 820f;
            for (int side = 0; side < 2; side++)
            {
                var line = ConsoleSkin.Image(copy, side == 0 ? "LineL" : "LineR", HorizontalFade(), ConsoleSkin.Teal, sliced: false);
                float lx = side == 0 ? 700f - textW / 2f - 18f - 90f : 700f + textW / 2f + 18f;
                ConsoleSkin.Place(line.rectTransform, lx, 21f, 90f, 3f);
                if (side == 1) line.rectTransform.localScale = new Vector3(-1f, 1f, 1f); // 右は外へ向かって薄く
            }
            AddReveal(copy, 1.5f, 0.6f, 12f);

            // ---- メニュー (左に縦並び)。データあり: 再開 (大) → 開拓ツリー → 新しく発進。無し: 発進 (大) → 開拓ツリー (鍵付き) ----
            var row = ConsoleSkin.Rect(_titleStage, "TitleButtons");
            row.anchorMin = row.anchorMax = new Vector2(0f, 1f);
            row.pivot = new Vector2(0f, 1f);
            row.anchoredPosition = new Vector2(MenuX, -MenuY);
            row.sizeDelta = new Vector2(LaunchW, LaunchH + 2f * PlateH + 2f * SmallH + 4f * TitleGap);
            _titleRow = row;

            _continueGlow = ConsoleSkin.Image(row, "ContinueGlow", ConsoleSkin.Glow(), new Color(1f, 0.54f, 0.24f, 0.35f), sliced: false);
            var cp = MakeTitlePlate(row, "TitleContinue", "Title/btn_primary", LaunchW, LaunchH, ConsoleSkin.Orange, OnTitleContinuePressed);
            _continueButton = cp.Button;
            var crt = cp.Root;
            cp.Body.gameObject.AddComponent<RectMask2D>(); // 光の帯をボタンの中だけに
            // 左の「>>>」(順に点く)
            for (int i = 0; i < 3; i++)
            {
                var chev = ConsoleSkin.Rect(cp.Body, "Chev" + i);
                ConsoleSkin.Place(chev, 30f + i * 22f, (LaunchH - 34f) / 2f, 18f, 34f);
                for (int k = 0; k < 2; k++)
                {
                    var bar = ConsoleSkin.Image(chev, k == 0 ? "Up" : "Down", null, LaunchInk);
                    var brt = bar.rectTransform;
                    brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f);
                    brt.sizeDelta = new Vector2(6f, 21f);
                    brt.anchoredPosition = new Vector2(0f, k == 0 ? 7.5f : -7.5f);
                    brt.localRotation = Quaternion.Euler(0f, 0f, k == 0 ? 30f : -30f);
                    bar.raycastTarget = false;
                }
                _launchChevrons.Add(chev);
            }
            // 文字の大きさは字体 (PixelMplus12) のドットがそろう 12 の倍数
            _launchEn = ConsoleSkin.Label(cp.Body, "En", "LAUNCH", 12, ConsoleSkin.Hex(0x5A2A08), TextAlignmentOptions.TopLeft, fontAsset);
            _launchEn.characterSpacing = 30;
            ConsoleSkin.Place(_launchEn.rectTransform, 124f, 24f, 300f, 16f);
            _launchJp = ConsoleSkin.Label(cp.Body, "Jp", "発進", 60, LaunchInk, TextAlignmentOptions.TopLeft, fontAsset);
            _launchJp.fontStyle = FontStyles.Bold;
            _launchJp.characterSpacing = 4;
            ConsoleSkin.Place(_launchJp.rectTransform, 122f, 42f, 150f, 64f);
            var jpShadow = _launchJp.gameObject.AddComponent<Shadow>();
            jpShadow.effectColor = new Color(1f, 0.86f, 0.7f, 0.55f);
            jpShadow.effectDistance = new Vector2(0f, -3f);
            _continueSub = ConsoleSkin.Label(cp.Body, "Sub", LaunchSubText, 24, ContinueSubColor, TextAlignmentOptions.Right, fontAsset);
            _continueSub.lineSpacing = -8f;
            ConsoleSkin.Place(_continueSub.rectTransform, 272f, 32f, LaunchW - 272f - 28f, 64f);
            ConsoleSkin.Fit(_continueSub, 13);
            _launchSweep = ConsoleSkin.Image(cp.Body, "Sweep", ConsoleSkin.Glow(), new Color(1f, 1f, 1f, 0f), sliced: false);
            _launchSweep.raycastTarget = false;
            ConsoleSkin.Place(_launchSweep.rectTransform, 0f, -40f, 120f, LaunchH + 80f);
            _launchSweep.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -10f);
            AddReveal(crt, 1.75f, 0.5f, 12f);
            AddReveal(_continueGlow.rectTransform, 1.75f, 0.5f, 12f);

            BuildTitleTreeButton(row);

            // 新しく発進 / はじめから (データがあるときだけ。赤い縁の鉄板)
            var np = MakeTitlePlate(row, "TitleNew", "Title/btn_danger", NewW, PlateH, ConsoleSkin.Hex(0x1C3036), OnTitleNewPressed);
            _titleNewButton = np.Button;
            _titleNewLabel = ConsoleSkin.Label(np.Body, "Label", "はじめから", 36, ConsoleSkin.Hex(0xE8FBF8), TextAlignmentOptions.Left, fontAsset);
            _titleNewLabel.fontStyle = FontStyles.Bold;
            ConsoleSkin.Place(_titleNewLabel.rectTransform, PlateTextX, 0f, PlateLabelW, PlateH);
            ConsoleSkin.Fit(_titleNewLabel, 24);
            _titleNewSub = ConsoleSkin.Label(np.Body, "Sub", "", 24, ConsoleSkin.Sub, TextAlignmentOptions.Right, fontAsset);
            ConsoleSkin.Place(_titleNewSub.rectTransform, PlateTextX + PlateLabelW, 0f, NewW - PlateTextX - PlateLabelW - 28f, PlateH);
            ConsoleSkin.Fit(_titleNewSub, 12);
            SetTitleNewArmed(false);
            AddReveal(np.Root, 2.05f, 0.5f, 12f);

            // スロットは選ばない (1データだけ)。ボタンは作るが出さない (Esc の階層などの古い道のため)
            _titleSlotsButton = ConsoleSkin.Button(_titleStage, "TitleSlots", "スロットを選ぶ", ConsoleSkin.ButtonKind.Ghost, 18,
                () => OpenSlotPanel(resume: _titleHasSave), fontAsset);
            var srt = (RectTransform)_titleSlotsButton.transform;
            srt.anchorMin = srt.anchorMax = new Vector2(0.5f, 1f);
            srt.pivot = new Vector2(0.5f, 1f);
            srt.anchoredPosition = new Vector2(0f, -1000f);
            srt.sizeDelta = new Vector2(220f, 44f);
            AddReveal(srt, 2.15f, 0.5f, 8f);

            // ---- 設定・実績 (メニューのいちばん下。小さめの鉄板) ----
            _titleSettingsButton = TitleMenuSmall(row, "TitleSettings", "設定", UiIcons.Gear(), OpenSettingsPanel, 2.15f, out _);
            _titleAchButton = TitleMenuSmall(row, "TitleAchievements", "実績", UiIcons.Trophy(), OpenAchievementsPanel, 2.25f, out _titleAchCount);
            LayoutTitleRow(false, false);

            // ---- 起動時の知らせ (左下) ----
            _titleNote = ConsoleSkin.Label(_titleStage, "TitleNote", "", 18, NoteTextColor, TextAlignmentOptions.BottomLeft, fontAsset);
            var nrt = _titleNote.rectTransform;
            nrt.anchorMin = nrt.anchorMax = new Vector2(0f, 0f);
            nrt.pivot = new Vector2(0f, 0f);
            nrt.anchoredPosition = new Vector2(MenuX, 40f);
            nrt.sizeDelta = new Vector2(900f, 120f);
            _titleNote.textWrappingMode = TextWrappingModes.Normal;
            var ns = _titleNote.gameObject.AddComponent<Shadow>();
            ns.effectColor = new Color(0f, 0f, 0f, 0.9f);
            ns.effectDistance = new Vector2(0f, -2f);

            // ---- バージョン (右下) ----
            var version = ConsoleSkin.Label(_titleStage, "TitleVersion", TitleVersionLabel(Application.version),
                16, ConsoleSkin.Dim, TextAlignmentOptions.BottomRight, fontAsset);
            var vrt = version.rectTransform;
            vrt.anchorMin = vrt.anchorMax = new Vector2(1f, 0f);
            vrt.pivot = new Vector2(1f, 0f);
            vrt.anchoredPosition = new Vector2(-32f, 20f);
            vrt.sizeDelta = new Vector2(600f, 30f);
            AddReveal(vrt, 2.2f, 0.5f, 0f);
        }

        /// <summary>タイトル右下の版 (「v1.0」だけ。セーブの版は設定のデータの欄と遊んでいる画面に出す)。</summary>
        internal static string TitleVersionLabel(string appVersion)
        {
            string v = string.IsNullOrWhiteSpace(appVersion) ? "?" : appVersion.Trim();
            return v.StartsWith("v") || v.StartsWith("V") ? v : "v" + v;
        }

        /// <summary>メニューの小さめの鉄板 (設定・実績): 左にアイコン、文字、右に添え書き (実績の数など)。</summary>
        private Button TitleMenuSmall(RectTransform parent, string name, string label, Sprite icon,
            UnityEngine.Events.UnityAction onClick, float revealAt, out TextMeshProUGUI note)
        {
            var p = MakeTitlePlate(parent, name, "Title/btn_small", LaunchW, SmallH, ConsoleSkin.Hex(0x1C3036), onClick);
            if (icon != null)
            {
                var img = ConsoleSkin.Image(p.Body, "Icon", icon, UiIcons.TintFor(icon, ConsoleSkin.Hex(0x9BB6B4)), sliced: false);
                img.preserveAspect = true;
                ConsoleSkin.Place(img.rectTransform, 50f, (SmallH - 30f) / 2f, 30f, 30f);
            }
            var t = ConsoleSkin.Label(p.Body, "Label", label, 36, ConsoleSkin.Hex(0xE8FBF8), TextAlignmentOptions.Left, fontAsset);
            t.fontStyle = FontStyles.Bold;
            ConsoleSkin.Place(t.rectTransform, PlateTextX, 0f, PlateLabelW, SmallH);
            ConsoleSkin.Fit(t, 24);
            note = ConsoleSkin.Label(p.Body, "Note", "", 24, ConsoleSkin.Sub, TextAlignmentOptions.Right, fontAsset);
            ConsoleSkin.Place(note.rectTransform, PlateTextX + PlateLabelW, 0f, LaunchW - PlateTextX - PlateLabelW - 28f, SmallH);
            ConsoleSkin.Fit(note, 12);
            AddReveal(p.Root, revealAt, 0.5f, 12f);
            return p.Button;
        }

        /// <summary>ロゴの組み (1400 幅) の左の位置: ドット絵の左端が LogoX + 左の隠れる幅 に来るように。</summary>
        private static float LogoLeft(float inset) => LogoX + inset - (1400f - LogoArtW) / 2f * LogoScale;

        // ================= 鉄板のボタン (Issue #163) =================

        /// <summary>タイトルのボタン1つ: 外枠 (並べる・登場の演出・押す当たり) と、中身 (鉄板の絵と文字。乗せると右へ少し出る)。</summary>
        private sealed class TitlePlate
        {
            public RectTransform Root, Body;
            public Button Button;
            public RawImage Plate;
            public TitlePlateHover Hover;
        }

        /// <summary>
        /// 鉄板のボタンを作る (絵は Resources/Title/btn_*.png。Tools/title-art/make_title_pixel.py で作る)。
        /// 絵が無いときは fallback の色の板で出す (押せなくならないように)。
        /// </summary>
        private TitlePlate MakeTitlePlate(Transform parent, string name, string texPath, float w, float h, Color fallback,
            UnityEngine.Events.UnityAction onClick)
        {
            var root = ConsoleSkin.Rect(parent, name);
            ConsoleSkin.Place(root, 0f, 0f, w, h);
            var hit = root.gameObject.AddComponent<Image>(); // 当たり判定だけ (透明)
            hit.color = new Color(0f, 0f, 0f, 0f);
            hit.raycastTarget = true;
            var btn = root.gameObject.AddComponent<Button>();
            btn.targetGraphic = hit;
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            if (onClick != null) btn.onClick.AddListener(onClick);

            var body = ConsoleSkin.Rect(root, "Body");
            ConsoleSkin.Stretch(body);
            var plate = body.gameObject.AddComponent<RawImage>();
            plate.raycastTarget = false;
            var tex = Resources.Load<Texture2D>(texPath);
            if (tex != null)
            {
                tex.filterMode = FilterMode.Point; // ドットをにじませない
                tex.wrapMode = TextureWrapMode.Clamp;
                plate.texture = tex;
            }
            var hover = root.gameObject.AddComponent<TitlePlateHover>();
            hover.Init(btn, body, plate, tex != null ? Color.white : fallback);
            return new TitlePlate { Root = root, Body = body, Button = btn, Plate = plate, Hover = hover };
        }

        [Serializable] private sealed class LogoLetters { public float height_px; public LogoLetter[] letters; }
        [Serializable] private sealed class LogoLetter { public string @char; public float x_px, w_px; }

        /// <summary>
        /// ゲーム名を1文字ずつ (上から落ちてくる・時々光る)。ロゴのドット絵 (Resources/Title/logo_mergeline.png と
        /// logo_letters.json) の文字が GameBrand.Name と同じならそれを切り出して使い、違えば (名前を変えて絵がまだ無い間) 文字で出す。
        /// 戻り値はロゴの高さ。
        /// </summary>
        private float BuildLogoLetters(RectTransform logoWrap)
        {
            string name = GameBrand.Name;
            var tex = Resources.Load<Texture2D>("Title/logo_mergeline");
            var json = Resources.Load<TextAsset>("Title/logo_letters");
            LogoLetters def = null;
            if (tex != null && json != null)
            {
                try { def = JsonUtility.FromJson<LogoLetters>(json.text); } catch (Exception) { def = null; }
            }
            if (def != null && def.letters != null && def.height_px > 0f && LettersSpell(def.letters, name))
            {
                tex.filterMode = FilterMode.Point; // ドットをにじませない
                float total = 0f;
                foreach (var l in def.letters) total = Mathf.Max(total, l.x_px + l.w_px);
                float x0 = (1400f - total) / 2f, h = def.height_px;
                for (int i = 0; i < def.letters.Length; i++)
                {
                    var l = def.letters[i];
                    var root = ConsoleSkin.Rect(logoWrap, "Letter-" + i);
                    ConsoleSkin.Place(root, x0 + l.x_px, 0f, l.w_px, h);
                    var uv = new Rect(l.x_px / total, 0f, l.w_px / total, 1f);
                    var img = LogoPiece(root, "Main", tex, uv, Color.white);
                    var sh = img.gameObject.AddComponent<Shadow>(); // 下の影 (モックの drop-shadow 0 8px)
                    sh.effectColor = new Color(0f, 0f, 0f, 0.45f);
                    sh.effectDistance = new Vector2(0f, -8f);
                    var shine = LogoPiece(root, "Shine", tex, uv, new Color(1f, 1f, 1f, 0f));
                    AddLetter(root, shine, i);
                }
                return h;
            }

            // 文字で出す (ドット絵が無い・名前が違う)。厚みは下にずらした濃い色の2枚
            const float size = 138f, spacing = 10f;
            var placed = new List<(RectTransform rt, float w)>();
            float sum = 0f;
            for (int i = 0; i < name.Length; i++)
            {
                string ch = name[i].ToString();
                var root = ConsoleSkin.Rect(logoWrap, "Letter-" + i);
                var deep = ConsoleSkin.Label(root, "Deep", ch, size, LogoDeep, TextAlignmentOptions.Center, fontAsset);
                var mid = ConsoleSkin.Label(root, "Mid", ch, size, LogoMid, TextAlignmentOptions.Center, fontAsset);
                var main = ConsoleSkin.Label(root, "Main", ch, size, LogoColor, TextAlignmentOptions.Center, fontAsset);
                var shine = ConsoleSkin.Label(root, "Shine", ch, size, new Color(1f, 1f, 1f, 0f), TextAlignmentOptions.Center, fontAsset);
                ConsoleSkin.Stretch(deep.rectTransform, 0, 12, 0, -12);
                ConsoleSkin.Stretch(mid.rectTransform, 0, 6, 0, -6);
                ConsoleSkin.Stretch(main.rectTransform);
                ConsoleSkin.Stretch(shine.rectTransform);
                float w = main.preferredWidth > 1f ? main.preferredWidth : size * (ch[0] < 0x80 ? 0.5f : 1f);
                placed.Add((root, w));
                AddLetter(root, shine, i);
                sum += w + (i > 0 ? spacing : 0f);
            }
            float scale = sum > 1360f ? 1360f / sum : 1f; // 長い名前は縮める
            float x = (1400f - sum * scale) / 2f;
            foreach (var (rt, w) in placed)
            {
                ConsoleSkin.Place(rt, x, 0f, w, size);
                rt.localScale = new Vector3(scale, scale, 1f);
                x += (w + spacing) * scale;
            }
            foreach (var r in _titleReveals) if (r.Steps) r.Base = r.Rt.anchoredPosition; // 置き直した位置を登場の基準に
            return size;
        }

        private static bool LettersSpell(LogoLetter[] letters, string name)
        {
            if (letters.Length != name.Length) return false;
            for (int i = 0; i < letters.Length; i++)
                if (letters[i] == null || letters[i].@char != name[i].ToString()) return false;
            return true;
        }

        private static RawImage LogoPiece(RectTransform root, string name, Texture2D tex, Rect uv, Color color)
        {
            var rt = ConsoleSkin.Rect(root, name);
            ConsoleSkin.Stretch(rt);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.texture = tex;
            img.uvRect = uv;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>1文字の登場 (0.5 秒から 0.07 秒おきに上から落ちる) と、光らせる白い重ね。</summary>
        private void AddLetter(RectTransform root, Graphic shine, int i)
        {
            _logoShines.Add(shine);
            _titleReveals.Add(new Reveal { Rt = root, Group = root.gameObject.AddComponent<CanvasGroup>(), Start = 0.5f + i * 0.07f,
                Length = 0.5f, Rise = -48f, Base = root.anchoredPosition, Steps = true });
        }

        private void AddReveal(RectTransform rt, float start, float length, float rise)
        {
            var g = rt.gameObject.GetComponent<CanvasGroup>();
            if (g == null) g = rt.gameObject.AddComponent<CanvasGroup>(); // ?? は Unity の「破棄済み」を見分けないので使わない
            _titleReveals.Add(new Reveal { Rt = rt, Group = g, Start = start, Length = length, Rise = rise, Base = rt.anchoredPosition });
        }

        // ================= ボタン =================

        private void OnTitleNewPressed()
        {
            // 「はじめから」(データがあるときだけ出る): 1回目で確認、確認中にもう一度でデータを消して最初から
            if (!_titleHasSave) return;
            if (LineEntry.Requested) { AskTitleNewRun(); return; } // ?core=2:「新しく発進」は確認のダイアログ (GameUI.TitleSettings.cs)
            if (_titleNewArmUntil > 0f && Time.unscaledTime < _titleNewArmUntil)
            {
                SetTitleNewArmed(false);
                StartSlot(TitleDataSlot, newGame: true);
                return;
            }
            SetTitleNewArmed(true);
        }

        private void SetTitleNewArmed(bool on)
        {
            _titleNewArmUntil = on ? Time.unscaledTime + SlotConfirmSeconds : 0f;
            bool line = LineEntry.Requested; // ?core=2:「新しく発進」(開拓ツリー・実績・記録は残る)
            if (_titleNewLabel != null) _titleNewLabel.text = line ? "新しく発進" : on ? "もう一度で始める" : "はじめから";
            if (_titleNewSub != null)
                _titleNewSub.text = line ? "いまのランは消える" : on ? "<color=#FF8F84>今のデータは消える</color>" : "データを消して最初から";
        }

        private void OnTitleContinuePressed()
        {
            if (!_titleHasSave) { StartSlot(TitleDataSlot, newGame: true); return; } // 「発進」
            if (ContinueSlot(_slotSummaries, TitleDataSlot) > 0) StartSlot(TitleDataSlot, newGame: false);
            else if (LineEntry.Requested) AskTitleNewRun(); // 読めないデータ: 「新しく発進」の確認を出す
            else SetTitleNewArmed(true); // 読めないデータ: 「はじめから」の確認を出す
        }

        /// <summary>セーブの有無でボタンの並びを変える (RefreshTitle から)。セーブあり =「再開」、無し =「発進」。</summary>
        private void RefreshTitleButtons(bool any)
        {
            _titleHasSave = any;
            if (_continueButton == null) return;
            int slot = any ? ContinueSlot(_slotSummaries, TitleDataSlot) : 0;
            if (_launchEn != null) _launchEn.text = any ? "CONTINUE" : "LAUNCH";
            if (_launchJp != null) _launchJp.text = any ? "再開" : "発進";
            if (_continueSub != null)
                _continueSub.text = !any ? LaunchSubText
                    : slot > 0 ? ContinueSubText(_slotSummaries[slot - 1])
                    : "データが読めない";
            ConsoleSkin.SetEnabled(_titleNewButton, any);
            if (_titleNewButton != null) _titleNewButton.interactable = any;
            if (_titleSlotsButton != null) _titleSlotsButton.gameObject.SetActive(false);
            if (!any) SetTitleNewArmed(false);
            RefreshTitleTree(slot > 0 ? slot : _titleRunOver ? TitleDataSlot : 0); // 終えたランでも開拓ツリーは見られる
            LayoutTitleRow(any, _treeShown);
        }

        // ================= 毎フレーム =================

        /// <summary>タイトル画面を出したとき: 登場の演出を最初から (演出 OFF なら最後の形のまま)。</summary>
        private void StartTitleIntro()
        {
            _titleShownAt = FxOn ? Time.unscaledTime : -100f;
            _titleStageSize = Vector2.zero; // 次のフレームで大きさを合わせ直す
            UpdateTitleArt();
        }

        private void SkipTitleIntro() => _titleShownAt = -100f;

        private bool TitleIntroRunning => Time.unscaledTime - _titleShownAt < TitleIntroSeconds;

        /// <summary>タイトル画面の毎フレーム: 大きさ合わせ・登場の演出・背景の動き。</summary>
        private void UpdateTitleArt()
        {
            if (_titleStage == null || _titleRoot == null || !_titleRoot.activeInHierarchy) return;
            FitTitleStage();
            if (_titleNewArmUntil > 0f && Time.unscaledTime >= _titleNewArmUntil) SetTitleNewArmed(false); // 確認の待ちが切れた
#if ENABLE_LEGACY_INPUT_MANAGER
            // 登場の途中で押したら最後まで飛ばす (その1回はボタンに届かない: まだ押せない状態)
            if (TitleIntroRunning && (Input.GetMouseButtonDown(0) || Input.touchCount > 0)) SkipTitleIntro();
#endif
            float now = Time.unscaledTime;
            float t = now - _titleShownAt;
            foreach (var r in _titleReveals) ApplyReveal(r, t);

            bool fx = FxOn && !MotionPrefs.Reduced; // 設定の「演出の動き：控えめ」(Issue #60) でも止める
            // ロゴの文字が時々光る (6 秒ごと、1文字ずつずれて)
            for (int i = 0; i < _logoShines.Count; i++)
            {
                float p = fx ? Mathf.Repeat(now - (2.4f + i * 0.09f), 6f) / 6f : 0f;
                float k = p < 0.80f || p > 0.92f ? 0f : p < 0.86f ? (p - 0.80f) / 0.06f : (0.92f - p) / 0.06f;
                _logoShines[i].color = new Color(1f, 1f, 1f, 0.45f * k);
            }
            // 「再開/発進」の光 (2.4 秒で強く弱く)
            if (_continueGlow != null)
            {
                float k = fx ? 0.5f - 0.5f * Mathf.Cos(Mathf.Max(0f, now - 2.6f) / 2.4f * Mathf.PI * 2f) : 0f;
                _continueGlow.color = new Color(1f, 0.54f, 0.24f, Mathf.Lerp(0.30f, 0.75f, k));
                _continueGlow.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.92f, 1.08f, k);
            }
            foreach (var f in _titleFx) AnimateFx(f, fx ? now : 0f, fx);
            AnimateTitleButtons(now, fx);
        }

        /// <summary>設計の座標の画面を、今の画面の大きさに合わせる (縦が足りなければ縮める・横長なら横に広げる)。</summary>
        private void FitTitleStage()
        {
            var root = (RectTransform)_titleRoot.transform;
            var size = root.rect.size;
            if (Time.unscaledTime >= _titleSafeCheckAt) // ノッチ・角の丸みで隠れる幅 (?core=2 は画面の端まで描く。Issue #71)
            {
                _titleSafeCheckAt = Time.unscaledTime + 0.5f;
                SafeArea.Anchors(out var smin, out var smax);
                if (smax != _titleSafeMax || smin != _titleSafeMin) { _titleSafeMax = smax; _titleSafeMin = smin; _titleStageSize = Vector2.zero; }
            }
            if (size == _titleStageSize || size.x < 1f || size.y < 1f) return;
            _titleStageSize = size;
            float s = TitleStageScale(size.x, size.y);
            _titleStage.localScale = new Vector3(s, s, 1f);
            _titleStage.sizeDelta = new Vector2(Mathf.Max(TitleW, size.x / s), TitleH);
            // 左のロゴとメニューを、左の隠れる幅 (横向きのスマホのノッチ) だけ右へ
            _titleLeftInset = _titleSafeMin.x * size.x / s;
            if (_titleRow != null) _titleRow.anchoredPosition = new Vector2(MenuX + _titleLeftInset, -MenuY);
            if (_titleLogo != null)
            {
                _titleLogo.anchoredPosition = new Vector2(LogoLeft(_titleLeftInset), _titleLogo.anchoredPosition.y);
                foreach (var r in _titleReveals) if (r.Rt == _titleLogo) r.Base = new Vector2(LogoLeft(_titleLeftInset), r.Base.y);
            }
            if (_titleNote != null) _titleNote.rectTransform.anchoredPosition = new Vector2(MenuX + _titleLeftInset, 40f);
            if (_treeToast != null)
            {
                var trt = (RectTransform)_treeToast.transform;
                trt.anchoredPosition = new Vector2(MenuX + _titleLeftInset, trt.anchoredPosition.y);
            }
        }

        private static void ApplyReveal(Reveal r, float t)
        {
            float p = r.Length <= 0f ? 1f : Mathf.Clamp01((t - r.Start) / r.Length);
            if (r.Steps) p = Mathf.Floor(p * 6f) / 6f;
            float e = r.Steps ? p : 1f - (1f - p) * (1f - p) * (1f - p); // ease-out
            if (r.Group != null)
            {
                r.Group.alpha = e;
                bool on = p >= 1f;
                r.Group.blocksRaycasts = on;
                r.Group.interactable = on;
            }
            if (r.Rt != null) r.Rt.anchoredPosition = r.Base + new Vector2(0f, -r.Rise * (1f - e));
        }

        private static void AnimateFx(TitleFx f, float now, bool fx)
        {
            var d = f.Def;
            float dur = Mathf.Max(0.05f, d.dur);
            float p = Mathf.Repeat((now - d.delay) / dur, 1f);
            float a = d.o > 0f ? d.o : 1f;
            Vector2 off = Vector2.zero;
            float scale = 1f;
            switch (d.k)
            {
                case "tw": // またたき: 濃さ o → 0.08 → o
                    a = fx ? Mathf.Lerp(d.o, 0.08f, 0.5f - 0.5f * Mathf.Cos(p * Mathf.PI * 2f)) : d.o;
                    break;
                case "blink": a = !fx || p <= 0.5f ? 1f : 0.15f; break;
                case "weld": a = !fx || p < 0.5f ? 1f : 0.15f; break;
                case "padl": a = fx ? Mathf.Lerp(0.35f, 1f, 0.5f - 0.5f * Mathf.Cos(p * Mathf.PI * 2f)) : 0.7f; break;
                case "win": a = fx && p >= 0.83f && p < 0.91f ? 0.08f : d.o; break;
                case "cargo": off.x = fx ? d.L * p : 0f; break;
                case "vapor":
                    if (!fx) { a = 0f; break; }
                    a = p < 0.2f ? 0.6f * p / 0.2f : 0.6f * (1f - (p - 0.2f) / 0.8f);
                    off.y = 40f * p;
                    scale = Mathf.Lerp(0.5f, 2.4f, p);
                    break;
                case "puff":
                    if (!fx) { a = 0f; break; }
                    a = p < 0.12f ? 0.85f * p / 0.12f : 0.85f * (1f - (p - 0.12f) / 0.88f);
                    off = new Vector2(46f * p, 210f * p);
                    scale = Mathf.Lerp(0.4f, 3.2f, p);
                    break;
                case "meteor":
                {
                    if (!fx || p < 0.88f || p > 0.96f) { a = 0f; break; }
                    float q = (p - 0.88f) / 0.08f;
                    a = q < 0.125f ? q / 0.125f : 1f - (q - 0.125f) / 0.875f;
                    f.Rt.anchoredPosition = new Vector2(Mathf.Lerp(1100f, 640f, q), -Mathf.Lerp(120f, 300f, q));
                    f.Rt.localEulerAngles = new Vector3(0f, 0f, -158f);
                    var mc = f.G.color;
                    f.G.color = new Color(mc.r, mc.g, mc.b, a);
                    return;
                }
            }
            f.Rt.anchoredPosition = f.Base + off;
            f.Rt.localScale = new Vector3(scale, scale, 1f);
            var c = f.G.color;
            f.G.color = new Color(c.r, c.g, c.b, Mathf.Clamp01(a));
        }
    }

    /// <summary>
    /// タイトルの鉄板のボタンの手ざわり (Issue #163): 乗せると右へ少し出て明るく、押すと沈む。押せない間は暗いまま動かない。
    /// 動きは中身 (Body) だけ。外枠は並べ方と登場の演出が動かすので触らない。
    /// </summary>
    internal sealed class TitlePlateHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
    {
        private Button _button;
        private RectTransform _body;
        private Graphic _plate;
        private bool _hover, _pressed;
        /// <summary>板の色 (絵に掛ける。鍵付きなどで変える)。</summary>
        public Color Base = Color.white;

        public void Init(Button button, RectTransform body, Graphic plate, Color baseColor)
        {
            _button = button;
            _body = body;
            _plate = plate;
            Base = baseColor;
            Apply(1f);
        }

        public void OnPointerEnter(PointerEventData e) => _hover = true;
        public void OnPointerExit(PointerEventData e) { _hover = false; _pressed = false; }
        public void OnPointerDown(PointerEventData e) => _pressed = true;
        public void OnPointerUp(PointerEventData e) => _pressed = false;

        private void OnDisable()
        {
            _hover = _pressed = false;
            Apply(1f);
        }

        private void Update() => Apply(1f - Mathf.Exp(-18f * Time.unscaledDeltaTime));

        private void Apply(float k)
        {
            if (_body == null) return;
            bool on = _button == null || _button.interactable;
            var target = new Vector2(on && _hover && !MotionPrefs.Reduced ? 8f : 0f, on && _pressed ? -3f : 0f);
            _body.anchoredPosition = Vector2.Lerp(_body.anchoredPosition, target, k);
            if (_plate != null)
            {
                float lit = !on ? 0.55f : _pressed ? 0.8f : _hover ? 1f : 0.9f;
                _plate.color = new Color(Base.r * lit, Base.g * lit, Base.b * lit, Base.a);
            }
        }
    }
}

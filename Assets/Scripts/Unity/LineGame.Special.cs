using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 特殊イベント (Issue #94〜#117。モック Tools/design-mock-*)。決まりは Core の LineSpecial。
    ///
    /// - 来たとき: まず画面の真ん中に「来たよ」のポップアップ (名前と、よいこと／悪いこと)。出ている間は工場も酸素も止まり、
    ///   タップ 1 回で閉じると時間が動き出して演出が始まる (倍速でも同じ。変更前は演出だけで、倍速だと気づきにくかった)
    /// - そのあと: 画面の上の中央に知らせの札 (名前・説明・残り時間・「集めに行く」「あとで」など)
    /// - 効いている間: 小さな帯 (効き目・残り時間のバー。信号塔はエネルギー、停電は予備電源の連打、クジラは泡)
    /// - ミニゲーム (信号・結晶・賭博師・海賊団・ブラックホール) と店 (商船団・レア設備・怪しい宇宙人・怪しい商船団・闇市) を
    ///   開いている間は、工場も酸素も止まる (信号の解読だけは工場を止めない。Issue #96 の答え)
    /// - 怪しい宇宙人の品は持っておけて、右上の札から使う
    /// </summary>
    public sealed partial class LineGame
    {
        private const double SpecialStepSeconds = 0.25;
        private const float SpGameW = 1200, SpGameH = 760, SpPlayW = 1100, SpPlayH = 380;
        private const float SpShopW = 1440, SpShopH = 800, SpCardW = 316, SpCardH = 452, SpCardGap = 24;

        private RectTransform _spBanner, _spBand;
        private Image _spBannerEdge, _spBandEdge, _spBandFill, _spTint;
        private TextMeshProUGUI _spKicker, _spTitle, _spBody, _spTime, _spBandTitle, _spBandBody, _spBandTime;
        private Button _spGo, _spLater, _spBandBtn;
        private RectTransform _spBubbles;

        private GameObject _spGamePanel;
        private Image _spGameEdge;
        private TextMeshProUGUI _spGameTitle, _spGameDesc, _spGameScore, _spGameTime;
        private RectTransform _spPlay;
        private Button _spGameA;

        private GameObject _spShopPanel;
        private Image _spShopEdge;
        private TextMeshProUGUI _spShopTitle, _spShopSay, _spShopCredits, _spShopOx, _spShopHint;
        private readonly SpCardView[] _spCards = new SpCardView[4];
        private Button _spShopClose;
        private bool _spHeldOpen;
        private Image _bmShopBackdrop; // 闇市の店の背景 (Issue #271)

        // ---- 来たときのポップアップ (時間を止めて見せる) ----
        private GameObject _spIntro;
        private Image _spIntroEdge;
        private TextMeshProUGUI _spIntroKicker, _spIntroTitle, _spIntroLabel, _spIntroBody;
        private Action _spIntroAfter;
        private bool _spIntroProbe; // 確かめ用の命令 (sp:) で進めているあいだは、sp:intro が来るまで出さない (命令がポップアップで止まらないように)

        private Button _spHeldChip;
        private TextMeshProUGUI _spHeldLabel;
        private RectTransform _spForecast;
        private TextMeshProUGUI _spForecastLabel;
        private int _spForecastKey = int.MinValue;

        /// <summary>見本 (?core=2&amp;demo) で、確かめ用の命令 (sp) が来たか (来るまで特殊イベントを進めない)。</summary>
        private bool _spArmed;
        private string _spSeenId, _spBannerId, _spBandId;
        private LineSpecialPhase _spSeenPhase;

        // ---- ミニゲームの進み ----
        private string _spGame;
        private bool _spDone;
        private float _spT, _spDur, _spNeedle, _spZone0, _spZoneW = 0.16f, _spCatcher = 0.5f, _spSpawn, _spShield = 1f, _spFlash, _spNet = 1f;
        private int _spHits, _spNeed, _spSmall, _spMid, _spBig, _spSpawned, _spDowned, _spBetPick = 1;
        private bool _spHold, _spLeft, _spRight, _spHeads = true;
        private readonly List<SpObj> _spObjs = new List<SpObj>();
        private readonly System.Random _spRng = new System.Random();
        private RectTransform _spNeedleRt, _spZoneRt, _spCatcherRt;
        private Image _spZoneImg;
        private TextMeshProUGUI _spBetText;
        private readonly Button[] _spBetButtons = new Button[3];
        private Button _spHeadsBtn, _spTailsBtn;

        // ---- クジラの泡 ----
        private float _spBubbleAt;
        private int _spBubbleCount;

        private sealed class SpObj
        {
            public RectTransform Rt;
            public float X, Y, V;
            public int Kind;
            public bool Live = true;
        }

        private sealed class SpCardView
        {
            public Image Root, Edge;
            public TextMeshProUGUI Name, Plus, Minus, Extra, Own;
            public Button Buy;
            public string Id;
        }

        /// <summary>店・ミニゲーム・持っている怪しい品の画面を開いているか (工場と酸素を止める)。</summary>
        private bool SpecialOpen => _s != null && (LineSpecial.IsOpen(_s) || _spHeldOpen || SpecialIntroOpen
                                                   || (_spGamePanel != null && _spGamePanel.activeSelf));

        private bool SpecialIntroOpen => _spIntro != null && _spIntro.activeSelf;

        /// <summary>特殊イベントで工場を止めているか。信号の解読のミニゲームは生産を止めない (Issue #96 の答え。酸素は止まる)。</summary>
        private bool SpecialStopsFactory => SpecialOpen
            && !(_spGame != null && !_spHeldOpen && LineSpecial.FactoryRunsDuringGame(_spGame));

        // ================= 作る =================

        private void BuildSpecialLayers()
        {
            // ---- 日食の暗がり (工程の上・画面の下) ----
            // 暗い茶 #281400 の最大 0.16 (変更前 0.42 の紫黒 rgb(5,0,15))。そのぶんの暗さは日食の「UI に落ちる影」が受け持つ。色と濃さは日食の演出が毎フレーム入れる (LineGame.SpecialFx.Eclipse.cs。Issue #234)
            _spTint = S.Image(_fxLayer, "EclipseTint", null, EclipseFxDefs.ToneColor, false);
            S.Stretch(_spTint.rectTransform);
            _spTint.raycastTarget = false;
            _spTint.rectTransform.SetAsFirstSibling();
            _spTint.gameObject.SetActive(false);
            _spBubbles = S.Rect(_fxLayer, "WhaleBubbles");
            S.Stretch(_spBubbles);
            BuildSpecialFx(); // 来たときと効いている間の演出 (LineGame.SpecialFx.cs。Issue #194)

            // ---- 来たときの札 ----
            var banner = S.Panel(_root, "SpecialBanner", S.PanelFill, S.Teal, 14);
            _spBanner = banner.rectTransform;
            _spBanner.anchorMin = _spBanner.anchorMax = _spBanner.pivot = new Vector2(0.5f, 1);
            _spBanner.anchoredPosition = new Vector2(0, -(ColumnTop + 24));
            _spBanner.sizeDelta = new Vector2(860, 290);
            var b = banner.transform;
            _spBannerEdge = S.Image(b, "Edge", S.CutRing(14, 3), S.Teal);
            S.Stretch(_spBannerEdge.rectTransform);
            _spBannerEdge.raycastTarget = false;
            _spKicker = L(b, "Kicker", "", 22, S.Teal);
            S.Place(_spKicker.rectTransform, 32, 22, 420, 32);
            _spTime = L(b, "Time", "", 24, S.Text, TextAlignmentOptions.Right);
            S.Place(_spTime.rectTransform, 460, 22, 368, 32);
            S.Fit(_spTime, 14);
            _spTitle = L(b, "Title", "", 46, S.Text);
            S.Place(_spTitle.rectTransform, 32, 56, 796, 60);
            S.Fit(_spTitle, 24);
            _spBody = L(b, "Body", "", 22, S.Sub);
            _spBody.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_spBody.rectTransform, 32, 120, 796, 70);
            S.Fit(_spBody, 13);
            _spLater = S.Button(b, "SpLater", "あとで", S.ButtonKind.Normal, 26, OnSpecialLater, _font);
            S.Place((RectTransform)_spLater.transform, 32, 198, 300, 70);
            _spGo = S.Button(b, "SpGo", "", S.ButtonKind.Primary, 26, OnSpecialGo, _font);
            S.Place((RectTransform)_spGo.transform, 348, 198, 480, 70);
            banner.gameObject.SetActive(false);

            // ---- 効いている間の帯 ----
            var band = S.Panel(_root, "SpecialBand", S.PanelFill, S.Teal, 12);
            _spBand = band.rectTransform;
            _spBand.anchorMin = _spBand.anchorMax = _spBand.pivot = new Vector2(0.5f, 1);
            _spBand.anchoredPosition = new Vector2(0, -(ColumnTop + 12));
            _spBand.sizeDelta = new Vector2(860, 112);
            var d = band.transform;
            _spBandEdge = S.Image(d, "Edge", S.CutRing(12, 2), S.Teal);
            S.Stretch(_spBandEdge.rectTransform);
            _spBandEdge.raycastTarget = false;
            _spBandTitle = L(d, "Title", "", 30, S.Text);
            S.Place(_spBandTitle.rectTransform, 24, 12, 520, 40);
            S.Fit(_spBandTitle, 16);
            _spBandTime = L(d, "Time", "", 26, S.Text, TextAlignmentOptions.Right);
            S.Place(_spBandTime.rectTransform, 560, 12, 276, 40);
            S.Fit(_spBandTime, 14);
            _spBandBody = L(d, "Body", "", 20, S.Sub);
            S.Place(_spBandBody.rectTransform, 24, 54, 812, 28);
            S.Fit(_spBandBody, 12);
            var track = S.Image(d, "Track", S.Cut(4), S.Well);
            S.Place(track.rectTransform, 24, 88, 812, 12);
            _spBandFill = S.Image(track.transform, "Fill", S.Cut(4), S.Teal);
            var frt = _spBandFill.rectTransform;
            frt.anchorMin = new Vector2(0, 0);
            frt.anchorMax = new Vector2(0, 1);
            frt.pivot = new Vector2(0, 0.5f);
            frt.offsetMin = frt.offsetMax = Vector2.zero;
            frt.sizeDelta = new Vector2(0, 0);
            _spBandBtn = S.Button(d, "SpBandBtn", "", S.ButtonKind.Primary, 24, OnSpecialBandButton, _font);
            S.Place((RectTransform)_spBandBtn.transform, 560, 8, 276, 72);
            _spBandBtn.gameObject.SetActive(false);
            band.gameObject.SetActive(false);

            // ---- 怪しい品の札 (右上。持っているときだけ) ----
            _spHeldChip = S.Button(_root, "SpHeldChip", "", S.ButtonKind.Normal, 22, OpenHeldShady, _font);
            var crt = (RectTransform)_spHeldChip.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 1);
            crt.anchoredPosition = new Vector2(-(SideX + SideW + 16), -(ColumnTop + 76));
            crt.sizeDelta = new Vector2(300, 60);
            var hedge = S.Image(crt, "Edge", S.CutRing(8, 2), S.SlowRed);
            S.Stretch(hedge.rectTransform);
            hedge.raycastTarget = false;
            _spHeldLabel = L(crt, "Label", "", 22, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_spHeldLabel.rectTransform, 10, 2, 10, 2);
            S.Fit(_spHeldLabel, 12);
            _spHeldLabel.raycastTarget = false;
            _spHeldChip.gameObject.SetActive(false);

            // ---- イベントの予報 (開拓ツリー。30 秒前に分かる。怪しい品の札の下) ----
            var fc = S.Image(_root, "SpForecast", S.Cut(8), new Color(0.03f, 0.09f, 0.11f, 0.9f));
            _spForecast = fc.rectTransform;
            _spForecast.anchorMin = _spForecast.anchorMax = _spForecast.pivot = new Vector2(1, 1);
            _spForecast.sizeDelta = new Vector2(360, 60);
            fc.raycastTarget = false;
            var fedge = S.Image(_spForecast, "Edge", S.CutRing(8, 2), S.Teal);
            S.Stretch(fedge.rectTransform);
            fedge.raycastTarget = false;
            _spForecastLabel = L(_spForecast, "Label", "", 22, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_spForecastLabel.rectTransform, 10, 2, 10, 2);
            S.Fit(_spForecastLabel, 12);
            _spForecastLabel.raycastTarget = false;
            fc.gameObject.SetActive(false);

            BuildSpecialGamePanel();
            BuildSpecialShopPanel();
            BuildSpecialIntro();
        }

        /// <summary>来たときのポップアップ。どこをタップしても閉じる。</summary>
        private void BuildSpecialIntro()
        {
            _spIntro = Dim("SpecialIntro");
            var btn = _spIntro.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.onClick.AddListener(CloseSpecialIntro);
            var box = S.Panel(_spIntro.transform, "Box", S.PanelFill, S.Teal, 14);
            Center(box.rectTransform, 1000, 440);
            var t = box.transform;
            _spIntroEdge = S.Image(t, "Edge", S.CutRing(14, 3), S.Teal);
            S.Stretch(_spIntroEdge.rectTransform);
            _spIntroEdge.raycastTarget = false;
            _spIntroKicker = L(t, "Kicker", "", 26, S.Teal);
            S.Place(_spIntroKicker.rectTransform, 48, 32, 904, 36);
            _spIntroTitle = L(t, "Title", "", 60, S.Text);
            S.Place(_spIntroTitle.rectTransform, 48, 76, 904, 80);
            S.Fit(_spIntroTitle, 36);
            var line = S.Image(t, "Line", null, S.Line);
            S.Place(line.rectTransform, 48, 170, 904, 2);
            _spIntroLabel = L(t, "Label", "", 30, S.Teal);
            S.Place(_spIntroLabel.rectTransform, 48, 190, 904, 40);
            _spIntroBody = L(t, "Body", "", 30, S.Text, TextAlignmentOptions.TopLeft);
            _spIntroBody.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_spIntroBody.rectTransform, 48, 238, 904, 110);
            S.Fit(_spIntroBody, 24);
            var hint = L(t, "Hint", "タップで閉じる　<color=#9BB6B4>(閉じるまで時間は止まっている)</color>", 24, S.Sub, TextAlignmentOptions.Right);
            S.Place(hint.rectTransform, 48, 376, 904, 36);
            S.Fit(hint, 18);
            hint.raycastTarget = false;
            _spIntro.SetActive(false);
        }

        /// <summary>
        /// 特殊イベントが来たときのポップアップを出す (出ている間は <see cref="SpecialOpen"/> で工場も酸素も止まる)。
        /// 閉じたら after (画面の演出・お知らせ) を動かす。見本・読み直しの途中 (Open) は出さずにすぐ動かす。
        /// </summary>
        private void OpenSpecialIntro(LineSpecialDef def, Action after)
        {
            if (_spIntro == null || (_spArmed && !_spIntroProbe) || _s.SpecialPhase == LineSpecialPhase.Open) { after?.Invoke(); return; }
            Color tone = def.Plus ? S.Teal : S.SlowRed;
            _spIntroEdge.color = tone;
            _spIntroKicker.color = tone;
            _spIntroKicker.text = def.Plus ? "特殊イベント" : "▲ 特殊イベント";
            _spIntroTitle.text = def.Name;
            _spIntroLabel.color = tone;
            _spIntroLabel.text = def.Plus ? "★ よいこと" : "▲ 悪いこと";
            _spIntroBody.text = LineSpecial.SummaryOf(_s, def);
            _spIntroAfter = after;
            _spIntro.SetActive(true);
            _spIntro.transform.SetAsLastSibling();
        }

        private void CloseSpecialIntro()
        {
            if (!SpecialIntroOpen) return;
            _spIntro.SetActive(false);
            var after = _spIntroAfter;
            _spIntroAfter = null;
            after?.Invoke();
            Refresh();
        }

        private void BuildSpecialGamePanel()
        {
            _spGamePanel = Dim("SpecialGame");
            var box = S.Panel(_spGamePanel.transform, "Box", S.PanelFill, S.Teal, 14);
            Center(box.rectTransform, SpGameW, SpGameH);
            _spGameBox = box.rectTransform;
            var t = box.transform;
            _spGameEdge = S.Image(t, "Edge", S.CutRing(14, 3), S.Teal);
            S.Stretch(_spGameEdge.rectTransform);
            _spGameEdge.raycastTarget = false;
            _spGameTitle = L(t, "Title", "", 40, S.Text);
            S.Place(_spGameTitle.rectTransform, 40, 28, 700, 56);
            S.Fit(_spGameTitle, 22);
            var ox = L(t, "Ox", "<color=#46D6C8>●</color> 酸素 停止中", 22, S.Sub, TextAlignmentOptions.Right);
            S.Place(ox.rectTransform, SpGameW - 360, 36, 320, 40);
            _spGameOx = ox.gameObject;
            _spGameDesc = L(t, "Desc", "", 22, S.Sub);
            _spGameDesc.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_spGameDesc.rectTransform, 40, 92, SpGameW - 80, 64);
            S.Fit(_spGameDesc, 13);
            _spPlay = S.Rect(t, "Play");
            S.Place(_spPlay, 50, 166, SpPlayW, SpPlayH);
            var well = S.Image(_spPlay, "Well", S.Cut(12), S.Well);
            S.Stretch(well.rectTransform);
            well.raycastTarget = false;
            _spGameScore = L(t, "Score", "", 30, S.Text);
            S.Place(_spGameScore.rectTransform, 50, 562, 640, 44);
            S.Fit(_spGameScore, 16);
            _spGameTime = L(t, "Time", "", 30, S.Text, TextAlignmentOptions.Right);
            S.Place(_spGameTime.rectTransform, 700, 562, 450, 44);
            S.Fit(_spGameTime, 16);
            _spGameA = S.Button(t, "SpGameA", "工場へ戻る", S.ButtonKind.Primary, 28, OnSpecialGameA, _font);
            S.Place((RectTransform)_spGameA.transform, SpGameW - 400, SpGameH - 108, 360, 76);
            BuildBlackholeLayer(_spGameBox); // ブラックホール「全員を守れ」(Issue #253)。ふだんは隠れている
            _spGameA.transform.SetAsLastSibling();
            _spGamePanel.SetActive(false);
        }

        private void BuildSpecialShopPanel()
        {
            _spShopPanel = Dim("SpecialShop");
            var box = S.Panel(_spShopPanel.transform, "Box", S.PanelFill, S.Gold, 14);
            Center(box.rectTransform, SpShopW, SpShopH);
            var t = box.transform;
            _spShopEdge = S.Image(t, "Edge", S.CutRing(14, 3), S.Gold);
            S.Stretch(_spShopEdge.rectTransform);
            _spShopEdge.raycastTarget = false;
            _spShopTitle = L(t, "Title", "", 40, S.Text);
            S.Place(_spShopTitle.rectTransform, 32, 32, 520, 64);
            S.Fit(_spShopTitle, 22);
            var credits = S.Image(t, "Credits", S.Cut(8), S.Cell);
            S.Place(credits.rectTransform, 580, 38, 240, 52);
            _spShopCredits = L(credits.transform, "Value", "", 32, S.Text, TextAlignmentOptions.Right);
            S.Stretch(_spShopCredits.rectTransform, 12, 2, 16, 2);
            S.Fit(_spShopCredits, 18);
            var oxb = S.Image(t, "Oxygen", S.Cut(8), S.Cell);
            S.Place(oxb.rectTransform, 836, 38, 320, 52);
            _spShopOx = L(oxb.transform, "Value", "", 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_spShopOx.rectTransform, 10, 2, 10, 2);
            S.Fit(_spShopOx, 14);
            var hr = S.Image(t, "Line", null, S.Line);
            S.Place(hr.rectTransform, 32, 110, SpShopW - 64, 2);
            // 闇市だけの裏路地の背景 (波板の壁・赤いハザード帯・吊りの裸電球。Issue #271。ほかの店は出さない)
            _bmShopBackdrop = S.Image(t, "BmBackdrop", BlackmarketArt.ShopBackdrop((int)(SpShopW / 4), (int)(SpShopH / 4)), Color.white, false);
            S.Stretch(_bmShopBackdrop.rectTransform);
            _bmShopBackdrop.transform.SetSiblingIndex(0);
            _bmShopBackdrop.gameObject.SetActive(false);
            _spShopSay = L(t, "Say", "", 24, S.Gold);
            _spShopSay.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_spShopSay.rectTransform, 40, 126, SpShopW - 80, 70);
            S.Fit(_spShopSay, 14);
            float total = _spCards.Length * SpCardW + (_spCards.Length - 1) * SpCardGap;
            float x0 = (SpShopW - total) / 2f;
            for (int i = 0; i < _spCards.Length; i++) _spCards[i] = BuildSpecialCard(t, i, x0 + i * (SpCardW + SpCardGap), 206);
            _spShopClose = S.Button(t, "SpShopClose", "店を出る", S.ButtonKind.Primary, 28, OnSpecialShopClose, _font);
            S.Place((RectTransform)_spShopClose.transform, SpShopW - 332, SpShopH - 100, 300, 76);
            _spShopHint = L(t, "Hint", "", 22, S.Sub);
            S.Place(_spShopHint.rectTransform, 32, SpShopH - 86, SpShopW - 400, 48);
            S.Fit(_spShopHint, 13);
            _spShopPanel.SetActive(false);
        }

        private SpCardView BuildSpecialCard(Transform parent, int index, float x, float y)
        {
            var v = new SpCardView();
            v.Root = S.Image(parent, "SpCard" + index, S.Cut(14), S.Hex(0x0F2A33));
            S.Place(v.Root.rectTransform, x, y, SpCardW, SpCardH);
            v.Edge = S.Image(v.Root.transform, "Edge", S.CutRing(14, 2), S.Line);
            S.Stretch(v.Edge.rectTransform);
            v.Edge.raycastTarget = false;
            var c = v.Root.transform;
            float w = SpCardW - 40;
            v.Name = L(c, "Name", "", 28, S.Text, TextAlignmentOptions.Center);
            S.Place(v.Name.rectTransform, 20, 20, w, 44);
            S.Fit(v.Name, 15);
            v.Plus = L(c, "Plus", "", 22, S.Teal, TextAlignmentOptions.Center);
            v.Plus.textWrappingMode = TextWrappingModes.Normal;
            S.Place(v.Plus.rectTransform, 20, 72, w, 80);
            S.Fit(v.Plus, 13);
            v.Minus = L(c, "Minus", "", 20, S.SlowRed, TextAlignmentOptions.Center);
            v.Minus.textWrappingMode = TextWrappingModes.Normal;
            S.Place(v.Minus.rectTransform, 20, 158, w, 84);
            S.Fit(v.Minus, 12);
            v.Extra = L(c, "Extra", "", 18, S.Gold, TextAlignmentOptions.Center);
            v.Extra.textWrappingMode = TextWrappingModes.Normal;
            S.Place(v.Extra.rectTransform, 20, 246, w, 92);
            S.Fit(v.Extra, 11);
            v.Own = L(c, "Own", "", 20, S.Dim, TextAlignmentOptions.Center);
            S.Place(v.Own.rectTransform, 20, 340, w, 28);
            int i = index;
            v.Buy = S.Button(c, "SpBuy" + index, "", S.ButtonKind.Primary, 24, () => OnSpecialCard(i), _font);
            S.Place((RectTransform)v.Buy.transform, 20, SpCardH - 84, w, 66);
            return v;
        }

        // ================= 毎フレーム =================

        private void UpdateSpecial(float dt, bool playing)
        {
            GuardBlackholeAudio(); // ブラックホールの BGM のゆがみが残らないように (Issue #253)
            if (_s == null || _spBanner == null) return;
            if (playing && !OxygenPaused && !LineOxygen.Out(_s) && (!_demo || _spArmed))
            {
                // 倍速で dt が大きいとき、来たイベントの時間を先に進めてしまわないよう、0.25 秒ずつ進めて
                // 種類か段階が変わった (来た・前ぶれが終わった・終わった) ところで止める (変更前: dt をまとめて 1 回で進めた)
                string idBefore = _s.SpecialId;
                var phaseBefore = _s.SpecialPhase;
                for (double left = dt; left > 1e-9;)
                {
                    double step = Math.Min(left, SpecialStepSeconds);
                    LineSpecial.Advance(_s, step);
                    left -= step;
                    if (_s.SpecialPhase != phaseBefore || _s.SpecialId != idBefore) break;
                }
            }
            NoticeSpecialChange();

            bool blocked = EscapeOpen || LineOxygen.Out(_s);
            var def = LineSpecial.Current(_s);
            // 開いている画面 (Core が Open なのに画面が無ければ開く。読み直しなど)
            bool wantGame = !blocked && (_spGame != null || (LineSpecial.IsOpen(_s) && def != null && def.Kind == LineSpecialKind.Game));
            bool wantShop = !blocked && (_spHeldOpen || (LineSpecial.IsOpen(_s) && def != null && def.Kind == LineSpecialKind.Shop));
            if (wantGame && _spGame == null && def != null) StartSpecialGame(def.Id);
            if (_spGamePanel.activeSelf != wantGame)
            {
                _spGamePanel.SetActive(wantGame);
                if (wantGame) _spGamePanel.transform.SetAsLastSibling();
            }
            if (_spShopPanel.activeSelf != wantShop)
            {
                _spShopPanel.SetActive(wantShop);
                if (wantShop) { _spShopPanel.transform.SetAsLastSibling(); RefreshSpecialShop(); }
            }
            if (wantGame) UpdateSpecialGame(Mathf.Min(Time.unscaledDeltaTime, 0.1f)); // 止まったフレームでミニゲームの時間が飛ばないように
            if (wantShop) _spShopOx.text = $"<size=80%><color=#46D6C8>酸素</color></size>  {LineOxygen.Text(_s.OxygenLeft)}  <size=70%><color=#46D6C8>停止中</color></size>";

            bool modal = wantGame || wantShop || SpecialIntroOpen || ShopOpen || UfoTradeOpen || ProtocolOpen || CodexOpen || FrontierOpen || BoostOpen;
            bool banner = !blocked && !modal && def != null && _s.SpecialPhase == LineSpecialPhase.Notice && def.Id != "song" && (def.Id != "convoy" || ConvoyBannerReady()); // 惑星の歌の前兆の札はヒントバーの右端 (Issue #358)
            bool band = !blocked && !modal && def != null && _s.SpecialPhase == LineSpecialPhase.Active;
            if (_spBanner.gameObject.activeSelf != banner || (banner && _spBannerId != def.Id))
            {
                _spBanner.gameObject.SetActive(banner);
                _spBannerId = banner ? def.Id : null;
                if (banner) { _spBanner.SetAsLastSibling(); SetupSpecialBanner(def); }
            }
            if (_spBand.gameObject.activeSelf != band || (band && _spBandId != def.Id))
            {
                _spBand.gameObject.SetActive(band);
                _spBandId = band ? def.Id : null;
                if (band) { _spBand.SetAsLastSibling(); SetupSpecialBand(def); }
            }
            if (banner)
                _spTime.text = def.Id == "blackhole" && _s.SpecialLeft <= 0
                    ? "<color=#9BB6B4>押すまで待っている</color>" // 前ぶれのあと、札で「設備を守る」を押すまで待つ (Issue #272)
                    : $"<color=#9BB6B4>{NoticeWord(def)}</color> {ShopClock(Math.Max(0, _s.SpecialLeft))}";
            if (band) RefreshSpecialBand(def);
            UpdateWhaleBubbles(def != null && LineSpecial.IsActive(_s, "whale") && !modal && !blocked);

            UpdateEclipseFx(def, !blocked); // 日食の前兆・来た・効いている・終わりの絵と、全画面の茶の覆い (LineGame.SpecialFx.Eclipse.cs。Issue #234)

            int held = 0;
            foreach (var g in LineSpecial.ShadyGoods) held += LineSpecial.ShadyCount(_s, g.Id);
            bool chip = held > 0 && !blocked && !modal;
            if (_spHeldChip.gameObject.activeSelf != chip) _spHeldChip.gameObject.SetActive(chip);
            if (chip)
            {
                ((RectTransform)_spHeldChip.transform).anchoredPosition = new Vector2(-(SideX + (_sidesCollapsed ? RailW : SideW) + 16), -(ColumnTop + 76));
                _spHeldLabel.text = $"<color=#FF8F84>●</color> 怪しい品 ×{held} <size=80%><color=#9BB6B4>使う</color></size>";
            }
            UpdateSpecialForecast(!blocked && !modal, chip);
            // 効いている間 (と前ぶれ) の画面の様子。画面を開いている間・脱出中は出さない
            UpdateSpecialFx(def, !blocked && !modal && def != null && _s.SpecialPhase != LineSpecialPhase.None && (_s.SpecialPhase == LineSpecialPhase.Active || def.Id == "comet" || def.Id == "gravity" || def.Id == "gamble"));
            UpdateBlackmarketFx(!blocked, playing); // 闇市の前兆・前ぶれ・据え付け (LineGame.SpecialFx.Blackmarket.cs。Issue #271)
            UpdatePlanetSongFx(!blocked && !modal); // 惑星の歌の前兆・来たとき・効いている間・終わり (LineGame.SpecialFx.PlanetSong.cs。Issue #358)
            UpdateConvoyFx(!blocked && !modal); // 商船団の前兆・船・取引・出発 (LineGame.SpecialFx.Convoy.cs。Issue #266)
            UpdateCommonOmenFx(!blocked && !modal); // 共通の前兆 (オーロラ・時空のゆがみ・地震・凍結。LineGame.SpecialFx.Omen.cs。Issue #384 の3)
            UpdateBlackholeFx(!blocked && !modal); // ブラックホールの前ぶれ・結果の演出 (LineGame.SpecialFx.Blackhole.cs。Issue #272)
            UpdateGravityFx(!blocked && !modal); // 重力異常の前兆・本編の演出 (LineGame.SpecialFx.Gravity.cs。Issue #236)
        }

        /// <summary>イベントの予報の札: 30 秒以内に来る特殊イベントを出す (酸素の秒が変わったときだけ計算し直す)。</summary>
        private void UpdateSpecialForecast(bool canShow, bool belowChip)
        {
            var f = canShow ? LineSpecial.Forecast(_s) : null;
            bool on = f.HasValue;
            if (_spForecast.gameObject.activeSelf != on) _spForecast.gameObject.SetActive(on);
            if (!on) { _spForecastKey = int.MinValue; return; }
            _spForecast.anchoredPosition = new Vector2(-(SideX + (_sidesCollapsed ? RailW : SideW) + 16), -(ColumnTop + 76 + (belowChip ? 68 : 0)));
            int sec = (int)Math.Ceiling(f.Value.seconds);
            int key = sec * 256 + f.Value.def.Issue;
            if (key == _spForecastKey) return;
            _spForecastKey = key;
            var d = f.Value.def;
            string mark = d.Plus ? "<color=#45D6C7>★</color>" : "<color=#FF8F84>▲</color>";
            _spForecastLabel.text = $"{mark} 予報: {d.Name} <size=80%><color=#9BB6B4>あと</color></size> {sec / 60}:{sec % 60:00}";
        }

        private static string NoticeWord(LineSpecialDef d) => d.Kind switch
        {
            LineSpecialKind.Timed or LineSpecialKind.Instant => "はじまるまで",
            LineSpecialKind.Tap when d.Active > 0 => "到着まで",
            _ when d.Id == "raid" => "到着まで",
            _ when d.Id == "blackhole" => "はじまるまで",
            _ => "消えるまで",
        };

        /// <summary>段階が変わったときの音とお知らせ。</summary>
        private void NoticeSpecialChange()
        {
            // 前ぶれなしですぐ終わるもの (オーロラ・惑星の歌): 結果だけ残っている。オーロラは前兆 (Issue #384 の3) のあとに終わるので、前兆の段階から来る場合も入れる
            if (_s.SpecialPhase == LineSpecialPhase.None && (_spSeenId == null || _spSeenPhase == LineSpecialPhase.Omen) && _spGame == null && !string.IsNullOrEmpty(_s.LastResult))
            {
                var d0 = LineSpecial.Find(_s.SpecialId);
                string res0 = _s.LastResult;
                _s.LastResult = null;
                if (d0 != null)
                {
                    Sound(Sfx.Star);
                    OpenSpecialIntro(d0, () => { SpecialEntranceFx(d0); ShowToast(d0.Name, res0, null, d0.Plus ? S.Teal : S.SlowRed, 3.4f); });
                }
                Save();
                Refresh();
            }
            string id = _s.SpecialPhase == LineSpecialPhase.None ? null : _s.SpecialId;
            var phase = _s.SpecialPhase;
            if (id == _spSeenId && phase == _spSeenPhase) return;
            var was = _spSeenId;
            var wasPhase = _spSeenPhase;
            _spSeenId = id;
            _spSeenPhase = phase;
            var def = LineSpecial.Find(id ?? was);
            if (def == null) return;
            Color tone = def.Plus ? S.Teal : S.SlowRed;
            if (def.Id == "convoy" && ConvoyNoticeChange(def, id, phase, wasPhase)) return; // 商船団の前兆・来た・出発 (Issue #266)
            if (def.Id == "song" && id == null && wasPhase == LineSpecialPhase.Notice && _s.SongNext)
            {
                // 惑星の歌の前兆が終わって効いた (Issue #358): 「来た」ポップアップ → 閉じたら ① 来たときの演出と本編の曲
                string res = _s.LastResult;
                _s.LastResult = null;
                PlanetSongArriving();
                Sound(Sfx.Star);
                OpenSpecialIntro(def, () =>
                {
                    PlanetSongArrived();
                    SpecialEntranceFx(def);
                    ShowToast(def.Name, string.IsNullOrEmpty(res) ? LineSpecial.SummaryOf(_s, def) : res, null, tone, 3.4f);
                });
                Save();
                Refresh();
                return;
            }
            // 前兆 (日食。Issue #234) のあいだは「来た」のポップアップも音も出さない (時間を止めず、空の兆しだけ。LineGame.SpecialFx.Eclipse.cs)。
            // 前兆が終わって前ぶれ (Notice) になったところで、ほかのイベントの「来た」と同じ流れを始める
            if (phase == LineSpecialPhase.Omen) { Save(); Refresh(); return; }
            if (id != null && was != id && def.Id == "song")
            {
                // 惑星の歌の前兆: ポップアップも札 (中央の帯) も出さない。絵・札・前兆の曲は UpdatePlanetSongFx (ヒントバー右端の札)
                ClearSelectionQuiet();
                PlanetSongOmenStarted();
                if (_audio != null) _audio.PreparePlanetSong();
            }
            else if (id != null && (was != id || wasPhase == LineSpecialPhase.Omen))
            {
                ClearSelectionQuiet();
                if (def.Plus) Sound(Sfx.Star); else if (def.Id != "blackhole") Alarm(Sfx.Countdown); // 悪いものは警告音 (設定「警告音」の音量)。ブラックホールは専用の前ぶれの音 (Issue #272)
                // ポップアップで時間を止めて知らせ、閉じたら画面の演出 (LineGame.SpecialFx.cs。Issue #194) とお知らせを始める。
                // 前ぶれなしで始まるもの (流星群・停電・凍結など) はお知らせも出す
                bool active0 = phase == LineSpecialPhase.Active;
                if (def.Id == "gravity")
                {
                    // 重力異常: 前ぶれの頭の入場はやめて (赤の入場は前ぶれが終わって Active になる瞬間)、前兆の絵 (LineGame.SpecialFx.Gravity.cs) で知らせる。
                    // ポップアップ・お知らせを出すかは未決 (Issue #236 の spec「決めてほしいこと」3・4。既定は出さない)
                    if (GravityFxDefs.ShowIntroPopup)
                        OpenSpecialIntro(def, () => { if (active0 && GravityFxDefs.ShowArriveToast) ShowToast("▲ " + def.Name, LineSpecial.SummaryOf(_s, def), null, tone, 3f); });
                }
                else
                {
                    OpenSpecialIntro(def, () =>
                    {
                        SpecialEntranceFx(def);
                        if (active0) ShowToast((def.Plus ? "" : "▲ ") + def.Name, LineSpecial.SummaryOf(_s, def), null, tone, 3f);
                    });
                }
            }
            else if (id != null && wasPhase == LineSpecialPhase.Notice && phase == LineSpecialPhase.Active)
            {
                if (def.Id == "gravity")
                {
                    SpecialEntranceFx(def); // 来た: 赤の入場 (閃光・角・走査線) と ∨ の筋。変更前は前ぶれの頭で出していた
                    if (GravityFxDefs.ShowArriveToast) ShowToast("▲ " + def.Name, LineSpecial.SummaryOf(_s, def), null, tone, 2.6f);
                }
                else ShowToast((def.Plus ? "" : "▲ ") + def.Name, LineSpecial.SummaryOf(_s, def), null, tone, 2.6f);
            }
            if (id == null && was != null && _spGame == null && !string.IsNullOrEmpty(_s.LastResult))
            {
                if (def.Id != "blackhole") Sound(def.Plus ? Sfx.Collect : Sfx.Fail); // ブラックホールは専用の結果の音 (Issue #272)
                ShowToast(def.Name, _s.LastResult, null, tone, 3.4f);
                _s.LastResult = null;
            }
            else if (id == null && was != null && _spGame == null)
                Say(def.Id == "gravity" ? "重力異常が終わった。工場が元の速さにもどった" : $"{def.Name}が終わった");
            Save();
            Refresh();
        }

        private void SetupSpecialBanner(LineSpecialDef d)
        {
            Color tone = d.Plus ? S.Teal : S.SlowRed;
            _spBannerEdge.color = tone;
            _spKicker.color = tone;
            _spKicker.text = d.Plus ? "特殊イベント" : "▲ 特殊イベント";
            _spTitle.text = d.Name;
            string body = LineSpecial.SummaryOf(_s, d);
            if (d.Kind == LineSpecialKind.Game || d.Kind == LineSpecialKind.Shop)
                body += LineSpecial.FactoryRunsDuringGame(d.Id) ? "\n<size=88%>解読中も工場は動く。酸素タイマーは止まる</size>" : "\n<size=88%>開いているあいだは酸素タイマーが止まる</size>";
            if (d.Id == "raid") body = $"海賊船 12 隻が工場に向かっている。迎え撃つ (10 秒)\n<size=88%>追い払えば落とし物 +Cr。破られると持っている Cr の 25% (−{Num(LineSpecial.RaidToll(_s))} Cr) を持っていかれる</size>";
            if (d.Id == "blackhole")
            {
                string st = LineSpecial.BlackholeTarget(_s);
                body = $"{(st == null ? "設備" : StageName(st))}が引き寄せられている。20 秒、全員を守りきれ。1 台でも吸われたらアウト (吸われた 1 台をうしなう)";
                if (_audio != null) _audio.PrepareBgmWarp(); // ゆがみ版の BGM を先に作っておく (Issue #253)
            }
            _spBody.text = body;
            SetupEclipseBanner(d); // 日食は札に小さな絵 (LineGame.SpecialFx.Eclipse.cs)
            string go = d.Id switch
            {
                "signal" => "解読する",
                "crystal" => "集めに行く",
                "gamble" => "話を聞く",
                "raid" => "迎え撃つ",
                "blackhole" => "設備を守る",
                "pirate" => "宝箱を開ける",
                _ => d.Kind == LineSpecialKind.Shop ? "品物を見る" : "",
            };
            bool choose = go.Length > 0;
            _spGo.gameObject.SetActive(choose);
            _spLater.gameObject.SetActive(choose && d.Id != "blackhole" && d.Id != "raid"); // 海賊団はいつも迎え撃つ (Issue #109 の答え)
            if (choose) S.SetLabel(_spGo, go);
            S.SetLabel(_spLater, "あとで");
            _spBanner.sizeDelta = new Vector2(860, choose ? 290 : 206);
        }

        private void SetupSpecialBand(LineSpecialDef d)
        {
            Color tone = d.Plus ? S.Teal : S.SlowRed;
            _spBandEdge.color = tone;
            _spBandFill.color = d.Id == "tower" ? S.Gold : tone;
            _spBandTitle.text = (d.Plus ? "" : "<color=#FF8F84>▲</color> ") + d.Name;
            bool btn = d.Id == "blackout" || d.Id == "debris";
            _spBandBtn.gameObject.SetActive(btn);
            _spBandTime.gameObject.SetActive(!btn);
            if (btn) S.SetLabel(_spBandBtn, d.Id == "debris" ? "ゴミを片付ける" : "予備電源 連打！");
            _spBubbleCount = 0;
            _spBubbleAt = 0.4f;
        }

        private void RefreshSpecialBand(LineSpecialDef d)
        {
            float frac = d.Active > 0 ? (float)(Math.Max(0, _s.SpecialLeft) / d.Active) : 0;
            string body = SpecialEffectLine(d);
            if (d.Id == "tower")
            {
                frac = (float)LineSpecial.TowerEnergy(_s);
                body = $"出荷するたびにエネルギー {frac * 100:0}%　<color=#FFD36B>開拓データ +{_s.TowerTier}</color> <color=#9BB6B4>(33% ごとに +1)</color>";
            }
            else if (d.Id == "blackout")
            {
                frac = (float)_s.SpecialScore;
                body = $"予備電源 {frac * 100:0}%　<color=#9BB6B4>何もしなくても復旧まで {ShopClock(Math.Max(0, _s.SpecialLeft))}</color>";
            }
            else if (d.Id == "debris")
                body = $"ゴミ のこり {LineSpecial.DebrisLeft(_s)} 個　1 個 +{Num(LineSpecial.DebrisCredits(_s))} Cr　<color=#FFD36B>+{Num(_s.SpecialTotal)} Cr</color>　<color=#9BB6B4>のこり {ShopClock(Math.Max(0, _s.SpecialLeft))}</color>";
            else if (d.Id == "whale")
                body = $"泡をタップ　{_s.SpecialScore:0} / {LineSpecial.WhaleBubbles}　<color=#FFD36B>+{Num(_s.SpecialTotal)} Cr</color>";
            _spBandBody.text = body;
            _spBandTime.text = $"<color=#9BB6B4>のこり</color> {ShopClock(Math.Max(0, _s.SpecialLeft))}";
            _spBandFill.rectTransform.sizeDelta = new Vector2(812 * Mathf.Clamp01(frac), 0);
        }

        private string SpecialEffectLine(LineSpecialDef d) => d.Id switch
        {
            "meteor" => $"マージ倍率 +{LineSpecial.MeteorMergeBonus * LineSpecial.Amp(_s):0} (マージした設備がいつもより速い)",
            "comet" => $"全工程の速さ +{(LineSpecial.CometSpeedOf(_s) - 1) * 100:0}%",
            "eclipse" => $"出荷の売値 ×{LineSpecial.EclipseSaleOf(_s):0.##}",
            "gravity" => $"全工程の速さ −{(1 - LineSpecial.GravitySpeedOf(_s)) * 100:0}%",
            "quake" => $"設備が故障しやすい (直ってから次まで {LineSpecial.QuakeFaultGap:0} 秒)",
            "freeze" => "マージできない (生産はそのまま)",
            "debris" => $"盤のマスがゴミで使えない ({LineSpecial.DebrisLeft(_s)} マス)",
            _ => LineSpecial.SummaryOf(_s, d),
        };

        // ================= クジラの泡 =================

        private void UpdateWhaleBubbles(bool on)
        {
            if (!on)
            {
                if (_spBubbles.childCount > 0) for (int i = _spBubbles.childCount - 1; i >= 0; i--) Destroy(_spBubbles.GetChild(i).gameObject);
                return;
            }
            _spBubbleAt -= Time.unscaledDeltaTime;
            if (_spBubbleAt <= 0 && _spBubbleCount < LineSpecial.WhaleBubbles && _s.SpecialScore + _spBubbles.childCount < LineSpecial.WhaleBubbles)
            {
                _spBubbleAt = 1.4f;
                bool big = _spBubbleCount == 4;
                _spBubbleCount++;
                float size = big ? 150 : 96;
                var img = S.Image(_spBubbles, "Bubble", S.Disc(), big ? new Color(1f, 0.83f, 0.42f, 0.85f) : new Color(0.27f, 0.84f, 0.78f, 0.75f), false);
                img.raycastTarget = true;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = new Vector2((float)(_spRng.NextDouble() * 900 - 450), (float)(_spRng.NextDouble() * 360 - 220));
                rt.sizeDelta = new Vector2(size, size);
                var label = L(rt, "Cr", "+" + Num(LineSpecial.BubbleCredits(_s, big)), big ? 30 : 22, S.Bg, TextAlignmentOptions.Center);
                S.Stretch(label.rectTransform);
                label.raycastTarget = false;
                var btn = img.gameObject.AddComponent<Button>();
                btn.targetGraphic = img;
                btn.transition = Selectable.Transition.None;
                var go = img.gameObject;
                btn.onClick.AddListener(() => OnBubble(go, big));
                AddFx(rt, 3.2f, u =>
                {
                    if (rt == null) return;
                    float k = 1f + 0.06f * Mathf.Sin(u * 18f);
                    rt.localScale = new Vector3(k, k, 1);
                });
            }
        }

        private void OnBubble(GameObject go, bool big)
        {
            double cr = LineSpecial.WhaleTap(_s, big);
            if (go != null) Destroy(go);
            if (cr <= 0) return;
            Sound(Sfx.Collect);
            Say($"光の泡 +{Num(cr)} Cr");
            Refresh();
        }

        // ================= 操作 =================

        private void OnSpecialGo()
        {
            var d = LineSpecial.Current(_s);
            if (d == null) return;
            Sound(Sfx.Click);
            if (d.Id == "pirate")
            {
                string r = LineSpecial.PirateOpen(_s);
                if (r != null) { Sound(Sfx.Collect); ShowToast("宝箱を開けた！", r, null, S.Gold, 3.4f); _s.LastResult = null; _spSeenId = null; _spSeenPhase = LineSpecialPhase.None; }
                Save();
                Refresh();
                return;
            }
            if (!LineSpecial.Accept(_s)) return;
            ClearSelectionQuiet();
            if (d.Kind == LineSpecialKind.Game) StartSpecialGame(d.Id);
            Save();
        }

        private void OnSpecialLater()
        {
            var d = LineSpecial.Current(_s);
            if (d == null) return;
            Sound(Sfx.Click);
            ConvoyOnLater();
            LineSpecial.Dismiss(_s);
            _s.LastResult = null;
            Save();
            Refresh();
        }

        private void OnSpecialBandButton()
        {
            if (LineSpecial.IsActive(_s, "debris"))
            {
                double cr = LineSpecial.DebrisClear(_s); // 片付けたら Cr (Issue #114 の答え)
                if (cr <= 0) return;
                Sound(Sfx.Collect);
                Say($"ゴミを片付けた　+{Num(cr)} Cr");
                Save();
                Refresh();
                return;
            }
            if (!LineSpecial.IsActive(_s, "blackout")) return;
            Sound(Sfx.Tap);
            if (LineSpecial.BlackoutCharge(_s, LineSpecial.BlackoutTapOf(_s))) Sound(Sfx.Boost);
        }

        private void OnSpecialShopClose()
        {
            Sound(Sfx.Click);
            if (_spHeldOpen) { _spHeldOpen = false; return; }
            var d = LineSpecial.Current(_s);
            if (d != null && d.Id == "blackmarket") BmStartInstall(); // 買った品を置いた工程へ飛ばす (Issue #271)
            ConvoyOnShopClose(); // 買った品があるか覚える (出発の動きが取引成立かどうか。Issue #266)
            LineSpecial.Dismiss(_s);
            if (d != null) Say($"{d.Name}は去っていった");
            _spSeenId = null;
            _spSeenPhase = LineSpecialPhase.None;
            Save();
            Refresh();
        }

        private void OpenHeldShady()
        {
            Sound(Sfx.Click);
            ClearSelectionQuiet();
            _spHeldOpen = true;
            RefreshSpecialShop();
        }

        // ================= 店 =================

        private IReadOnlyList<LineSpecialGood> SpecialShopGoods() => _spHeldOpen ? LineSpecial.ShadyGoods : LineSpecial.GoodsOf(_s);

        private void RefreshSpecialShop()
        {
            if (_spShopPanel == null || _s == null) return;
            var d = LineSpecial.Current(_s);
            bool held = _spHeldOpen;
            bool minus = held || (d != null && !d.Plus);
            Color tone = minus ? S.SlowRed : S.Gold;
            bool bmShop = !held && d != null && d.Id == "blackmarket";
            if (_bmShopBackdrop != null && _bmShopBackdrop.gameObject.activeSelf != bmShop) _bmShopBackdrop.gameObject.SetActive(bmShop);
            _spShopEdge.color = tone;
            _spShopTitle.text = held ? "<color=#FF8F84>●</color> 持っている怪しい品" : $"<color=#{(minus ? "FF8F84" : "FFD36B")}>◆</color> {d?.Name ?? ""}";
            _spShopCredits.text = Num(_s.Credits) + "<size=58%><color=#9BB6B4> Cr</color></size>";
            _spShopSay.color = tone;
            _spShopSay.text = held ? "使うとすぐ効く。副作用 (赤) もいっしょに来る" : d?.Id switch
            {
                "convoy" => "「よい品をそろえてますよ」　重ねて買うと時間がのびる",
                "rareshop" => "レア設備だけの専門店。ショップの 1.5 倍の値段（形が大きいほど高い）。買った設備は手持ちへ入る",
                "shady" => "「ヒヒ… よく効くよ。ちょっとクセがあるけどね」　買った品は持っておいて、あとで使える",
                "shadyfleet" => "よく効くけど副作用つき。重ねて買うと効く時間だけのびる (副作用は 1 回分)",
                "blackmarket" => $"「ここだけの話だ……」　困りもの付きの設備。この惑星のあいだ効く ({(_s.BlackStage == null ? "律速の工程に置く" : StageName(_s.BlackStage) + "に置く")})。同じ困りごとを 2 つそろえると逆手でプラスに",
                _ => d?.Summary ?? "",
            };
            _spShopHint.text = held ? "工場は止まっている。閉じると再開する" : "店を出ると、この店は去る。開いているあいだは工場も酸素も止まる";
            S.SetLabel(_spShopClose, held ? "閉じる" : "店を出る");
            var goods = SpecialShopGoods();
            for (int i = 0; i < _spCards.Length; i++)
            {
                var v = _spCards[i];
                var g = i < goods.Count ? goods[i] : null;
                v.Root.gameObject.SetActive(g != null);
                if (g == null) { v.Id = null; continue; }
                v.Id = g.Id;
                bool rare = g.Stage != null;
                v.Name.text = rare ? $"<color=#FFD36B>{LineUnit.Diamonds(g.Rarity)}</color> {LineUnit.RarityName(g.Rarity)} {g.Name}" : g.Name;
                // 形の表示は文字だけの仮 (#265 の専用演出・モックで見た目を決める。レア度で形が偏る #286)
                if (rare) { var gs = LineBoardOps.GoodShape(_s, g.Id); v.Plus.text = $"{g.Name} の Lv1 設備 1 台\n形 {LineShapes.Name(gs)}（{LineShapes.CellCount(gs)}マス）／速さ ×{LineUnit.RareMultiplier(g.Rarity):0.#}"
                    + (LineStore.CanMergeOnBoard(_s, g.Stage, gs) ? "\n<color=#46D6C8>→ 盤に同じ形がある。マージできる</color>" : ""); } // 値段は形の係数つき (#287)
                else v.Plus.text = g.Plus;
                v.Minus.text = g.Minus == null ? "" : (g.MinusWhen != null ? $"<size=80%>【{g.MinusWhen}】</size>\n" : "▼ ") + g.Minus;
                v.Extra.text = g.Tag == null ? "" : $"困りごと「{g.Tag}」 {LineSpecial.TagCount(_s, g.Tag)}/2\n<size=90%>逆手: {LineSpecial.ReversalText(g.Tag, 2)}</size>";
                if (held)
                {
                    int own = LineSpecial.ShadyCount(_s, g.Id);
                    v.Own.text = own > 0 ? $"持っている ×{own}" : "持っていない";
                    v.Edge.color = own > 0 ? S.SlowRed : S.Line;
                    S.SetLabel(v.Buy, own > 0 ? "使う" : "—");
                    S.SetEnabled(v.Buy, own > 0);
                    continue;
                }
                bool sold = _s.SpecialSold.Contains(g.Id);
                bool can = LineSpecial.CanBuy(_s, g);
                double price = LineSpecial.PriceOf(_s, g);
                int count = d?.Id == "shady" ? LineSpecial.ShadyCount(_s, g.Id) : d?.Id == "blackmarket" ? LineSpecial.BlackCount(_s, g.Id) : 0;
                double left = _s.Boosts.TryGetValue(g.Id, out var bl) ? bl : 0;
                v.Own.text = count > 0 ? $"持っている ×{count}" : left > 0 ? $"効いている あと {ShopClock(left)}" : "";
                v.Edge.color = can ? (bmShop && g.Tag != null && LineSpecial.TagCount(_s, g.Tag) >= 1 ? S.Teal : minus ? S.SlowRed : S.Gold) : sold ? S.Teal : S.Line;
                v.Root.color = sold && !can ? S.Hex(0x0C2229) : S.Hex(0x0F2A33);
                string label;
                if (can) label = $"{Num(price)} Cr で買う";
                else if (sold && (d?.Id == "blackmarket" || d?.Id == "shady" || rare)) label = "購入済み";
                else if (rare && !LineBoardOps.CanStore(_s, LineBoardOps.GoodShape(_s, g.Id))) label = "置く場所がない";
                else label = $"{Num(price)} Cr  <size=80%><color=#FF8F84>あと {Num(Math.Max(0, price - _s.Credits))}</color></size>";
                S.SetLabel(v.Buy, label);
                S.SetEnabled(v.Buy, can);
            }
        }

        private void OnSpecialCard(int index)
        {
            var v = _spCards[index];
            if (v?.Id == null) return;
            // 設定「危ない操作の確認」: 副作用 (困りごと) のある品を買う・使う前に確かめる
            var risky = _spHeldOpen ? LineSpecial.FindShady(v.Id) : LineSpecial.FindGood(_s, v.Id);
            if (risky != null && !string.IsNullOrEmpty(risky.Minus))
            {
                string id = v.Id;
                ConfirmDanger(_spHeldOpen ? $"{risky.Name}を使いますか？" : $"{risky.Name}を買いますか？", risky.Plus ?? "",
                    $"{(string.IsNullOrEmpty(risky.MinusWhen) ? "困りごと" : risky.MinusWhen)}：{risky.Minus}", _spHeldOpen ? "使う" : "買う",
                    () => { if (index < _spCards.Length && _spCards[index]?.Id == id) SpecialCard(index); });
                return;
            }
            SpecialCard(index);
        }

        private void SpecialCard(int index)
        {
            var v = _spCards[index];
            if (v?.Id == null) return;
            if (_spHeldOpen)
            {
                var g = LineSpecial.FindShady(v.Id);
                if (LineSpecial.UseShady(_s, v.Id))
                {
                    Sound(Sfx.Boost);
                    ShowToast($"{g?.Name ?? v.Id}を使った", g?.Plus ?? "", g?.Minus == null ? null : $"<color=#FF8F84>{g.MinusWhen}: {g.Minus}</color>", S.SlowRed, 3.2f);
                    _spToastOnRoot();
                }
                if (LineSpecial.ShadyCount(_s, "sh_oil") + LineSpecial.ShadyCount(_s, "sh_o2") + LineSpecial.ShadyCount(_s, "sh_coin") == 0) _spHeldOpen = false;
                Save();
                Refresh();
                RefreshSpecialShop();
                return;
            }
            var good = LineSpecial.FindGood(_s, v.Id);
            if (LineSpecial.Buy(_s, v.Id))
            {
                Sound(Sfx.Purchase);
                ConvoyOnBought(good?.Name);
                Say($"{good?.Name ?? v.Id} を買った");
                Save();
                Refresh();
            }
            else Sound(Sfx.Fail);
            RefreshSpecialShop();
        }

        /// <summary>店を開いているときのお知らせは、店の上に出す。</summary>
        private void _spToastOnRoot()
        {
            if (_toast == null) return;
            _toast.SetParent(_root, false);
            _toast.SetAsLastSibling();
        }

        // ================= ミニゲーム =================

        private void StartSpecialGame(string id)
        {
            if (_bhLayoutOn) SpecialBlackholeLayout(false); // ほかのミニゲームの前に、ブラックホールの大きな箱を元に戻す
            _spGame = id;
            _spDone = false;
            _spT = 0;
            _spHits = _spSmall = _spMid = _spBig = _spSpawned = _spDowned = 0;
            _spShield = 1f;
            _spHold = _spLeft = _spRight = false;
            _spFlash = 0;
            _spObjs.Clear();
            for (int i = _spPlay.childCount - 1; i >= 1; i--) Destroy(_spPlay.GetChild(i).gameObject); // 0 は下地
            var d = LineSpecial.Find(id);
            Color tone = d != null && !d.Plus ? S.SlowRed : S.Teal;
            _spGameEdge.color = tone;
            _spGameTitle.color = tone;
            _spGameA.gameObject.SetActive(false);
            _spGameScore.text = _spGameTime.text = "";
            switch (id)
            {
                case "signal":
                    _spDur = (float)LineSpecial.SignalTime(_s); _spNeed = 5;
                    _spGameTitle.text = "信号を解読する";
                    _spGameDesc.text = $"光の線が枠に入った瞬間にタップ (5 回)。成功すると次のスキルショップのカード +{LineSpecial.SignalCardsOf(_s)} 枚。失敗しても損はない";
                    BuildSignalPlay();
                    break;
                case "crystal":
                    _spDur = 10;
                    _spGameTitle.text = "結晶を集める";
                    _spGameDesc.text = "← → を押しているあいだ受け皿が動く。落ちてくる結晶を受け止めよう (小 ・中 ×3・大 ×10)";
                    BuildCrystalPlay();
                    break;
                case "raid":
                    _spDur = 10; _spNeed = 12;
                    _spGameTitle.text = "▲ 宇宙海賊団 襲来";
                    _spGameDesc.text = "海賊船をタップして撃つ。通り抜けられるとシールドが減る。シールドが 0 になる前に追い払おう";
                    BuildRaidPlay();
                    break;
                case "blackhole":
                    BlackholeHoldStarted(); // 前ぶれの音を切って、発生の音 (LineGame.SpecialFx.Blackhole.cs。Issue #272)
                    // 全員を守れ (Issue #253)。変更前は 6 秒の針バー (長押しで逆噴射)
                    _spGameTitle.text = "▲ ブラックホール";
                    _spGameDesc.text = "";
                    StartBlackholeGame();
                    break;
                case "gamble":
                    _spDur = 0;
                    _spGameTitle.text = "宇宙人の賭博師";
                    _spGameDesc.text = $"「ひとつ勝負しないか？ 当たれば {(LineSpecial.Amplified(_s) ? 3 : 2)} 倍、はずれたら 0 だ」　1 回だけの勝負 (持っている Cr の{(LineFrontier.Level(_s, "ev_gamble") > 0 ? " 6 割" : "半分")}まで)";
                    BuildGamblePlay();
                    break;
                default:
                    _spDone = true;
                    _spGameA.gameObject.SetActive(true);
                    break;
            }
        }

        private void UpdateSpecialGame(float dt)
        {
            if (_spGame == null || _spDone) return;
            if (_spGame == "gamble") return;
            if (_spGame == "blackhole") { UpdateBlackhole(dt); return; }
            _spT += dt;
            float left = Math.Max(0, _spDur - _spT);
            _spGameTime.text = $"<color=#9BB6B4>のこり</color> {left:0.0} <size=70%>秒</size>";
            switch (_spGame)
            {
                case "signal":
                {
                    _spNeedle = PingPong01(_spT * 0.85f);
                    _spNeedleRt.anchoredPosition = new Vector2(30 + _spNeedle * (SpPlayW - 60), _spNeedleRt.anchoredPosition.y);
                    _spFlash = Math.Max(0, _spFlash - dt * 3);
                    _spZoneImg.color = Color.Lerp(new Color(0.27f, 0.84f, 0.78f, 0.35f), new Color(1f, 0.83f, 0.42f, 0.9f), _spFlash);
                    _spGameScore.text = $"解読 {_spHits} / {_spNeed}";
                    if (_spHits >= _spNeed) FinishSpecialGame(true);
                    else if (left <= 0) FinishSpecialGame(false);
                    break;
                }
                case "crystal":
                {
                    _spCatcher = Mathf.Clamp01(_spCatcher + ((_spRight ? 1 : 0) - (_spLeft ? 1 : 0)) * dt * 1.3f);
                    float cx = 70 + _spCatcher * (SpPlayW - 140);
                    _spCatcherRt.anchoredPosition = new Vector2(cx, _spCatcherRt.anchoredPosition.y);
                    _spSpawn -= dt;
                    if (_spSpawn <= 0 && left > 0.8f) { _spSpawn = 0.32f; SpawnCrystal(); }
                    foreach (var o in _spObjs)
                    {
                        if (!o.Live) continue;
                        o.Y += o.V * dt;
                        o.Rt.anchoredPosition = new Vector2(o.X, -o.Y);
                        if (o.Y >= SpPlayH - 52 && o.Y <= SpPlayH - 20 && Math.Abs(o.X - cx) < 100 * _spNet)
                        {
                            o.Live = false;
                            Destroy(o.Rt.gameObject);
                            if (o.Kind == 0) _spSmall++; else if (o.Kind == 1) _spMid++; else _spBig++;
                            Sound(Sfx.Tap);
                        }
                        else if (o.Y > SpPlayH) { o.Live = false; Destroy(o.Rt.gameObject); }
                    }
                    double unit = LineSpecial.CrystalUnit(_s);
                    _spGameScore.text = $"集めた <color=#FFD36B>+{Num(unit * (_spSmall + 3 * _spMid + 10 * _spBig))} Cr</color>  <size=70%><color=#9BB6B4>小 ×{_spSmall}・中 ×{_spMid}・大 ×{_spBig}</color></size>";
                    if (left <= 0) FinishSpecialGame(true);
                    break;
                }
                case "raid":
                {
                    _spSpawn -= dt;
                    if (_spSpawn <= 0 && _spSpawned < _spNeed) { _spSpawn = 0.62f; SpawnRaider(); }
                    int live = 0;
                    foreach (var o in _spObjs)
                    {
                        if (!o.Live) continue;
                        o.X += o.V * dt;
                        o.Rt.anchoredPosition = new Vector2(o.X, -o.Y);
                        if (o.X > SpPlayW + 40)
                        {
                            o.Live = false;
                            Destroy(o.Rt.gameObject);
                            _spShield -= (float)LineSpecial.RaidShieldHitOf(_s); // 迎撃の照準で減りが少ない
                            Sound(Sfx.Fail);
                        }
                        else live++;
                    }
                    _spGameScore.text = $"撃墜 {_spDowned} / {_spNeed}　<size=80%><color=#9BB6B4>工場のシールド</color> {Math.Max(0, _spShield) * 100:0}%</size>";
                    if (_spShield <= 0.001f) FinishSpecialGame(false);
                    else if ((_spSpawned >= _spNeed && live == 0) || left <= 0) FinishSpecialGame(true);
                    break;
                }
            }
        }

        private static float PingPong01(float t)
        {
            float u = t - 2f * (float)Math.Floor(t / 2f);
            return u <= 1f ? u : 2f - u;
        }

        private void FinishSpecialGame(bool ok)
        {
            if (_spDone) return;
            _spDone = true;
            foreach (var o in _spObjs) if (o.Live && o.Rt != null) Destroy(o.Rt.gameObject);
            _spObjs.Clear();
            string title;
            switch (_spGame)
            {
                case "signal":
                    LineSpecial.SignalResult(_s, ok);
                    title = ok ? "解読成功！" : "信号を見失った";
                    break;
                case "crystal":
                    LineSpecial.CrystalResult(_s, _spSmall, _spMid, _spBig);
                    title = "雨がやんだ";
                    break;
                case "raid":
                    LineSpecial.RaidResult(_s, ok, _spDowned);
                    title = ok ? "撃退！" : "シールドが破られた";
                    break;
                case "blackhole":
                {
                    // 吸われた 1 台 (ミニゲームの LostUnit) をうしなう。台が分からなければ目印の工程の一番低い台 (Issue #272)
                    if (!ok && _bh?.LostUnit != null) BlackholeHoldLost(_bh.LostUnit.Stage, _bh.LostUnit.Tier, _bh.LostUnit.PieceId);
                    var lostUnit = BlackholeHoldFinished(ok);
                    LineSpecial.BlackholeResult(_s, ok, lostUnit.stage, lostUnit.tier, _bhLostPieceId);
                    title = ok ? "全員守りきった！" : "アウト！"; // (変更前 逃げ切った！／吸い込まれた……)
                    break;
                }
                case "gamble":
                    title = _s.SpecialScore > 0 ? "当たり！" : "はずれ……";
                    break;
                default:
                    title = "";
                    break;
            }
            bool good = ok && !(_spGame == "gamble" && _s.SpecialScore <= 0);
            if (_spGame != "blackhole") Sound(good ? Sfx.Fanfare : Sfx.Fail); // ブラックホールは結果の音を ShowBlackholeResult で鳴らす
            _spGameTitle.text = title;
            _spGameTitle.color = good ? S.Gold : S.SlowRed;
            _spGameDesc.text = _s.LastResult ?? "";
            _spGameTime.text = "";
            _spGameA.gameObject.SetActive(true);
            S.SetLabel(_spGameA, "工場へ戻る");
            // 負けの題名の色は未決 (モックは灰色・ここは赤のまま)
            if (_spGame == "blackhole") ShowBlackholeResult(ok, title, good ? S.Gold : S.SlowRed);
            _s.LastResult = null;
            _spSeenId = null;
            _spSeenPhase = LineSpecialPhase.None;
            Save();
            Refresh();
        }

        private void OnSpecialGameA()
        {
            Sound(Sfx.Click);
            if (!_spDone) return;
            bool blackhole = _spGame == "blackhole";
            if (blackhole) EndBlackholeGame();
            _spGame = null;
            _spDone = false;
            if (LineSpecial.IsOpen(_s)) LineSpecial.End(_s);
            _spGamePanel.SetActive(false);
            if (blackhole) BlackholeHoldClosed(); // 工場へ戻ったら、逃げ切った／吸い込まれたの演出 (Issue #272)
            Refresh();
        }

        // ---- 信号 ----

        private void BuildSignalPlay()
        {
            var bar = S.Image(_spPlay, "Bar", S.Cut(8), S.Cell);
            S.Place(bar.rectTransform, 30, 90, SpPlayW - 60, 90);
            _spZoneW = 0.14f;
            _spZone0 = 0.3f;
            _spZoneImg = S.Image(_spPlay, "Zone", S.Cut(6), new Color(0.27f, 0.84f, 0.78f, 0.35f));
            _spZoneRt = _spZoneImg.rectTransform;
            PlaceSignalZone();
            _spNeedleRt = S.Image(_spPlay, "Needle", null, S.Gold, false).rectTransform;
            S.Place(_spNeedleRt, 30, 70, 8, 130);
            _spNeedleRt.pivot = new Vector2(0.5f, 1);
            var tap = S.Button(_spPlay, "SignalTap", "タップ！", S.ButtonKind.Primary, 34, OnSignalTap, _font);
            S.Place((RectTransform)tap.transform, (SpPlayW - 420) / 2f, 236, 420, 100);
        }

        private void PlaceSignalZone()
        {
            S.Place(_spZoneRt, 30 + _spZone0 * (SpPlayW - 60), 84, _spZoneW * (SpPlayW - 60), 102);
        }

        private void OnSignalTap()
        {
            if (_spGame != "signal" || _spDone) return;
            if (_spNeedle >= _spZone0 - 0.01f && _spNeedle <= _spZone0 + _spZoneW + 0.01f)
            {
                _spHits++;
                _spFlash = 1;
                Sound(Sfx.Tap);
                _spZone0 = (float)(0.05 + _spRng.NextDouble() * (0.95 - _spZoneW - 0.05));
                PlaceSignalZone();
            }
            else Sound(Sfx.Fail);
        }

        // ---- 結晶 ----

        private void BuildCrystalPlay()
        {
            _spCatcher = 0.5f;
            _spSpawn = 0.2f;
            _spNet = (float)LineSpecial.CrystalNet(_s); // 開拓ツリー「結晶の網」で受け皿が広い
            var c = S.Image(_spPlay, "Catcher", S.Cut(6), S.Teal);
            _spCatcherRt = c.rectTransform;
            S.Place(_spCatcherRt, 0, SpPlayH - 44, 200 * _spNet, 22);
            _spCatcherRt.pivot = new Vector2(0.5f, 1);
            var lb = S.Button(_spPlay, "CrLeft", "←", S.ButtonKind.Normal, 40, null, _font);
            S.Place((RectTransform)lb.transform, 0, SpPlayH + 10, 260, 80);
            var lr = lb.gameObject.AddComponent<HoldRelay>();
            lr.Down = () => _spLeft = true;
            lr.Up = () => _spLeft = false;
            var rb = S.Button(_spPlay, "CrRight", "→", S.ButtonKind.Normal, 40, null, _font);
            S.Place((RectTransform)rb.transform, SpPlayW - 260, SpPlayH + 10, 260, 80);
            var rr = rb.gameObject.AddComponent<HoldRelay>();
            rr.Down = () => _spRight = true;
            rr.Up = () => _spRight = false;
            _spGameScore.rectTransform.anchoredPosition = new Vector2(330, _spGameScore.rectTransform.anchoredPosition.y);
        }

        private void SpawnCrystal()
        {
            double r = _spRng.NextDouble();
            int kind = r < 0.64 ? 0 : r < 0.92 ? 1 : 2;
            float size = kind == 0 ? 30 : kind == 1 ? 42 : 58;
            Color col = kind == 0 ? S.Teal : kind == 1 ? S.Gold : new Color(1f, 0.62f, 0.9f, 1f);
            var img = S.Image(_spPlay, "Crystal", S.Cut(4), col, false);
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            rt.localRotation = Quaternion.Euler(0, 0, 45);
            var o = new SpObj { Rt = rt, X = (float)(60 + _spRng.NextDouble() * (SpPlayW - 120)), Y = 0, V = (float)(230 + _spRng.NextDouble() * 120), Kind = kind };
            rt.anchoredPosition = new Vector2(o.X, 0);
            _spObjs.Add(o);
        }

        // ---- 海賊団 ----

        private void BuildRaidPlay()
        {
            _spSpawn = 0.1f;
        }

        private void SpawnRaider()
        {
            _spSpawned++;
            var b = S.Button(_spPlay, "Raider", "●", S.ButtonKind.Normal, 30, null, _font);
            var rt = (RectTransform)b.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(96, 64);
            var edge = S.Image(rt, "Edge", S.CutRing(10, 3), S.SlowRed);
            S.Stretch(edge.rectTransform);
            edge.raycastTarget = false;
            var o = new SpObj { Rt = rt, X = -40, Y = (float)(50 + _spRng.NextDouble() * (SpPlayH - 100)), V = (float)(150 + _spRng.NextDouble() * 70) };
            rt.anchoredPosition = new Vector2(o.X, -o.Y);
            b.onClick.AddListener(() =>
            {
                if (!o.Live || _spDone) return;
                o.Live = false;
                _spDowned++;
                Sound(Sfx.Drop);
                Destroy(o.Rt.gameObject);
            });
            _spObjs.Add(o);
        }

        // ---- 賭博師 ----

        private void BuildGamblePlay()
        {
            double max = LineSpecial.GambleMax(_s);
            var h1 = L(_spPlay, "Step1", $"1. 賭ける Cr <size=80%><color=#9BB6B4>(持っている {Num(_s.Credits)} Cr の半分まで)</color></size>", 24, S.Text);
            S.Place(h1.rectTransform, 30, 20, 800, 36);
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                _spBetButtons[i] = S.Button(_spPlay, "Bet" + i, "", S.ButtonKind.Normal, 24, () => { _spBetPick = k; RefreshGamble(); }, _font);
                S.Place((RectTransform)_spBetButtons[i].transform, 30 + i * 280, 64, 260, 76);
            }
            var h2 = L(_spPlay, "Step2", "2. 表か裏を選ぶ", 24, S.Text);
            S.Place(h2.rectTransform, 30, 160, 800, 36);
            _spHeadsBtn = S.Button(_spPlay, "Heads", "", S.ButtonKind.Normal, 26, () => { _spHeads = true; RefreshGamble(); }, _font);
            S.Place((RectTransform)_spHeadsBtn.transform, 30, 204, 400, 80);
            _spTailsBtn = S.Button(_spPlay, "Tails", "", S.ButtonKind.Normal, 26, () => { _spHeads = false; RefreshGamble(); }, _font);
            S.Place((RectTransform)_spTailsBtn.transform, 450, 204, 400, 80);
            _spBetText = L(_spPlay, "Bet", "", 24, S.Gold);
            S.Place(_spBetText.rectTransform, 30, 300, 820, 40);
            var flip = S.Button(_spPlay, "Flip", "投げる！", S.ButtonKind.Primary, 30, OnGambleFlip, _font);
            S.Place((RectTransform)flip.transform, SpPlayW - 230, 200, 210, 90);
            var skip = S.Button(_spPlay, "NoBet", "賭けない", S.ButtonKind.Ghost, 22, OnGambleSkip, _font);
            S.Place((RectTransform)skip.transform, SpPlayW - 230, 300, 210, 60);
            _spBetPick = 1;
            _spHeads = true;
            if (max <= 0) _spBetPick = 0;
            RefreshGamble();
        }

        private double GambleBet(int pick)
        {
            double max = LineSpecial.GambleMax(_s);
            return pick switch { 0 => Math.Floor(max * 0.15), 1 => Math.Floor(max * 0.5), _ => max };
        }

        private void RefreshGamble()
        {
            string[] names = { "少し", "ふつう", "半分" };
            for (int i = 0; i < 3; i++)
                S.SetLabel(_spBetButtons[i], $"{(i == _spBetPick ? "● " : "")}{Num(GambleBet(i))} <size=80%><color=#9BB6B4>{names[i]}</color></size>");
            S.SetLabel(_spHeadsBtn, (_spHeads ? "● " : "") + "表 <size=80%><color=#9BB6B4>星</color></size>");
            S.SetLabel(_spTailsBtn, (!_spHeads ? "● " : "") + "裏 <size=80%><color=#9BB6B4>惑星</color></size>");
            double bet = GambleBet(_spBetPick);
            _spBetText.text = $"{(_spHeads ? "表" : "裏")}に {Num(bet)} Cr　<size=80%><color=#9BB6B4>当たり +{Num(bet * LineSpecial.Amp(_s))} / はずれ −{Num(bet)}　確率 1/2</color></size>";
        }

        private void OnGambleFlip()
        {
            if (_spGame != "gamble" || _spDone) return;
            for (int i = _spPlay.childCount - 1; i >= 1; i--) Destroy(_spPlay.GetChild(i).gameObject);
            LineSpecial.GambleFlip(_s, GambleBet(_spBetPick), _spHeads);
            FinishSpecialGame(true);
        }

        private void OnGambleSkip()
        {
            if (_spGame != "gamble" || _spDone) return;
            _s.LastResult = "「また来るよ、ヒヒ」　賭けずに帰ってもらった";
            LineSpecial.End(_s);
            for (int i = _spPlay.childCount - 1; i >= 1; i--) Destroy(_spPlay.GetChild(i).gameObject);
            _s.SpecialScore = 1; // はずれの音を鳴らさない
            FinishSpecialGame(true);
            _spGameTitle.text = "勝負しなかった";
        }

        // ================= 確かめ用 =================

        /// <summary>
        /// sp:start:id / sp:accept / sp:later / sp:game:ok|ng / sp:buy:id / sp:held / sp:use:id / sp:close / sp:end / sp:tick:秒 /
        /// sp:charge / sp:tap (クジラの泡を 1 つ) / sp:ship:割合 (信号塔のエネルギー)。
        /// </summary>
        private void ProbeSpecial(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            _spArmed = true;
            switch (a)
            {
                case "start":
                    if (p.Length > 2 && LineSpecial.Find(p[2]) != null)
                    {
                        if (_spGame != null) { _spGame = null; _spDone = false; }
                        _spHeldOpen = false;
                        LineSpecial.End(_s);
                        _spSeenId = null;
                        _spSeenPhase = LineSpecialPhase.None;
                        LineSpecial.Start(_s, p[2]);
                    }
                    break;
                case "intro": _spIntroProbe = true; break; // 来たときのポップアップを出す (写真用)
                case "ok": _spIntroProbe = false; CloseSpecialIntro(); break;
                case "accept": OnSpecialGo(); break;
                case "later": OnSpecialLater(); break;
                case "game":
                    if (_spGame != null && !_spDone)
                    {
                        bool ok = p.Length > 2 && p[2] == "ok";
                        if (_spGame == "crystal") { _spSmall = ok ? 14 : 2; _spMid = ok ? 9 : 0; _spBig = ok ? 2 : 0; }
                        if (_spGame == "raid") _spDowned = ok ? 11 : 4;
                        if (_spGame == "signal") _spHits = ok ? 5 : 2;
                        if (_spGame == "gamble") { LineSpecial.GambleFlip(_s, GambleBet(1), ok); FinishSpecialGame(true); }
                        else FinishSpecialGame(ok);
                    }
                    break;
                case "at": // ミニゲームを途中の秒で止めた見た目 (写真用)
                    if (_spGame != null && !_spDone && p.Length > 2 && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float at))
                        for (float t = 0; t < at; t += 0.05f) UpdateSpecialGame(0.05f);
                    break;
                case "close": if (_spDone) OnSpecialGameA(); else if (_spShopPanel.activeSelf) OnSpecialShopClose(); break;
                case "buy":
                    if (p.Length > 2)
                        for (int i = 0; i < _spCards.Length; i++)
                            if (_spCards[i].Id == p[2]) { OnSpecialCard(i); break; }
                    break;
                case "held": OpenHeldShady(); break;
                case "use":
                    if (p.Length > 2 && _spHeldOpen)
                        for (int i = 0; i < _spCards.Length; i++)
                            if (_spCards[i].Id == p[2]) { OnSpecialCard(i); break; }
                    break;
                case "end": LineSpecial.End(_s); break;
                case "forecast": // イベントの予報を買って、20 秒ほど先に来る酸素の位置まで進める (写真用)
                    _s.FrontierTree["ev_forecast"] = 1;
                    LineSpecial.End(_s);
                    _s.SpecialNextAt = Math.Floor(_s.OxygenLeft);
                    for (int k = 0; k < 400 && _s.OxygenLeft > LineSpecial.LatestLeft + 40; k++)
                    {
                        var fc = LineSpecial.Forecast(_s);
                        if (fc.HasValue && fc.Value.seconds >= 15) break;
                        _s.OxygenLeft -= 1;
                    }
                    break;
                case "tick":
                    if (p.Length > 2 && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
                        for (double t = 0; t < sec; t += 1) LineSpecial.Advance(_s, Math.Min(1, sec - t));
                    break;
                case "charge": OnSpecialBandButton(); break;
                case "tap": if (LineSpecial.WhaleTap(_s, false) > 0) Refresh(); break;
                case "ship":
                    if (p.Length > 2 && LineSpecial.IsActive(_s, "tower") && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double fr))
                    {
                        _s.Shipped = Math.Max(_s.Shipped, _s.TowerStart + _s.TowerGoal * fr);
                        LineSpecial.Advance(_s, 0.01);
                    }
                    break;
            }
            Refresh();
        }

        private void AppendSpecialProbe(StringBuilder sb)
        {
            if (_s == null) return;
            sb.Append(",\"special\":{\"id\":\"").Append(_s.SpecialPhase == LineSpecialPhase.None ? "" : _s.SpecialId).Append('"')
              .Append(",\"phase\":\"").Append(_s.SpecialPhase.ToString()).Append('"')
              .Append(",\"left\":").Append(_s.SpecialLeft.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"nextAt\":").Append(_s.SpecialNextAt.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"count\":").Append(_s.SpecialCount)
              .Append(",\"forecast\":\"").Append(LineSpecial.Forecast(_s) is { } fc ? fc.def.Id + ":" + fc.seconds.ToString("0", CultureInfo.InvariantCulture) : "").Append('"')
              .Append(",\"forecastChip\":").Append(_spForecast != null && _spForecast.gameObject.activeSelf ? "true" : "false")
              .Append(",\"aurora\":").Append(_s.Aurora)
              .Append(",\"cards\":").Append(_s.ShopCardBonus)
              .Append(",\"song\":").Append(_s.SongNext ? "true" : "false")
              .Append(",\"tower\":").Append(_s.TowerTier)
              .Append(",\"black\":").Append(_s.Black.Count)
              .Append(",\"held\":").Append(LineSpecial.ShadyCount(_s, "sh_oil") + LineSpecial.ShadyCount(_s, "sh_o2") + LineSpecial.ShadyCount(_s, "sh_coin"))
              .Append(",\"game\":\"").Append(_spGame ?? "").Append('"')
              .Append(",\"shop\":").Append(_spShopPanel != null && _spShopPanel.activeSelf ? "true" : "false")
              .Append(",\"intro\":").Append(SpecialIntroOpen ? "true" : "false")
              .Append(",\"open\":").Append(SpecialOpen ? "true" : "false").Append('}');
        }
    }
}

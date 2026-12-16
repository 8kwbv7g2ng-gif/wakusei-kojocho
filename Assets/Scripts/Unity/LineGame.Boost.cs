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
    /// 施設ブースト (モック Tools/design-mock-facility-boost)。決まりは Core の LineFacilityBoost。
    ///
    /// - 1 分のラウンドで 1 回だけ。設備のタイルの右上の黄色い札 (稲妻) から選ぶ
    /// - 選ぶと確認 (やめる / 挑戦する)。挑戦すると、このラウンドのチャンスを使ってミニゲーム (設備の種類で決まる 5 種。Issue #188・難しさは惑星で Lv1〜5)
    /// - ミニゲームの画面を開いている間は工場も酸素も止まる。「はじめる」で時間が動き出す
    /// - クリアでその設備 1 台が ×3 (30 秒)。タイルは金の枠と「×3 0:24」。失敗は赤いお知らせだけ
    /// - 下の帯の右に、このラウンドのブーストの札 (残り 1 回 / 使った / 効いている設備と残り時間)
    /// </summary>
    public sealed partial class LineGame
    {
        private const float FbPickW = 960, FbPickH = 400;
        private const float FbW = 1240, FbH = 720, FbPlayW = 1160, FbPlayH = 440;

        private static readonly string[] IconBolt =
        {
            ".....XXXX",
            "....XXXX.",
            "...XXXX..",
            "..XXXX...",
            ".XXXXXXX.",
            "XXXXXXX..",
            "...XXX...",
            "..XXX....",
            ".XXX.....",
            ".XX......",
            "XX.......",
            "X........",
        };

        private static readonly Color[] FbColors =
        {
            S.Hex(0x46D6C8), S.Hex(0xFF8A3D), S.Hex(0xFFD36B), S.Hex(0x9CC4FF), S.Hex(0xFF8FB8), S.Hex(0xB6E36B),
        };
        private static readonly string[] FbShapes = { "●", "▲", "◆", "★", "▼", "○" };
        private static readonly string[] FbParts = { "●", "▲", "◆", "★" };

        // ---- 下の帯の札 ----
        private Image _fbChip, _fbChipEdge, _fbChipIcon;
        private TextMeshProUGUI _fbChipTop, _fbChipText;

        // ---- 選んだときの確認 ----
        private GameObject _fbPickPanel;
        private RectTransform _fbPickIconSlot;
        private TextMeshProUGUI _fbPickTitle, _fbPickLevel, _fbPickGame;
        private string _fbPickStage;
        private int _fbPickIdx = -1;

        // ---- ミニゲーム ----
        private GameObject _fbGamePanel;
        private RectTransform _fbPlay, _fbTimeFill;
        private Image _fbGameIcon;
        private TextMeshProUGUI _fbGameName, _fbGameHow, _fbGameInfo, _fbGameLevel, _fbTimeText, _fbStatus;
        private Button _fbStartBtn;
        private string _fbGame;
        private LineBoostGameParams _fbP;
        private bool _fbRunning, _fbDone;
        private float _fbLeft, _fbT, _fbTotal;
        private readonly System.Random _fbRng = new System.Random(Environment.TickCount);

        // 溶接
        private float _fbZoneX, _fbMarker;
        private int _fbGot;
        private RectTransform _fbZoneRt, _fbMarkerRt;
        // 配線
        private readonly List<int> _fbRight = new List<int>();
        private readonly HashSet<int> _fbWired = new HashSet<int>();
        private int _fbSelL = -1;
        private float _fbShuffleAt;
        private readonly List<Button> _fbLeftBtns = new List<Button>(), _fbRightBtns = new List<Button>();
        private RectTransform _fbLines;
        // 圧力
        private readonly List<float> _fbBands = new List<float>();
        private float _fbValue;
        private bool _fbHold;
        private RectTransform _fbBandRt, _fbFillRt, _fbNeedleRt;
        private const float FbGaugeY = 30, FbGaugeH = 380;
        // 順番
        private readonly List<int> _fbSeq = new List<int>();
        private readonly List<Image> _fbKeys = new List<Image>();
        private readonly List<float> _fbKeyLit = new List<float>();
        private bool _fbReady;
        private float _fbShowEnd;
        // 鉱石えらび (採掘機。変更前の名前は部品えらび)
        private int _fbTarget;
        private readonly List<int> _fbDecoys = new List<int>();
        private float _fbSpawn;
        private sealed class FbPart { public RectTransform Rt; public float X; public int Kind; public bool Live; }
        private readonly List<FbPart> _fbPartsLive = new List<FbPart>();

        private bool BoostOpen => _fbGamePanel != null && _fbGamePanel.activeSelf;
        /// <summary>
        /// 「挑戦する／やめる」の確かめを開いているか。ここでも酸素と工場を止める (ミニゲームの中と同じ。Issue #168。
        /// 開いて迷っているあいだに酸素とショップの時間が減っていた)。
        /// </summary>
        private bool BoostPickOpen => _fbPickPanel != null && _fbPickPanel.activeSelf;

        // ================= 作る =================

        private void BuildBoostLayers()
        {
            BuildBoostPickPanel();
            BuildBoostGamePanel();
        }

        /// <summary>下の帯の右 (フルラインの札の左): このラウンドの施設ブースト。</summary>
        private void BuildBoostChip(RectTransform hint)
        {
            _fbChip = S.Image(hint, "BoostChip", S.Cut(6), S.Hex(0x0B1F27, 0.8f));
            var rt = _fbChip.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 0.5f);
            rt.anchoredPosition = new Vector2(-556, 0);
            rt.sizeDelta = new Vector2(206, 60);
            _fbChipEdge = S.Image(rt, "Edge", S.CutRing(6, 1), S.Gold);
            S.Stretch(_fbChipEdge.rectTransform);
            _fbChipIcon = S.Image(rt, "Icon", MaskSprite("fb-bolt", IconBolt), S.Gold, false);
            S.Place(_fbChipIcon.rectTransform, 12, 16, 22, 28);
            _fbChipTop = L(rt, "Top", "施設ブースト", 15, S.Sub);
            S.Place(_fbChipTop.rectTransform, 42, 6, 158, 20);
            S.Fit(_fbChipTop, 10);
            _fbChipText = L(rt, "Text", "", 20, S.Gold);
            S.Place(_fbChipText.rectTransform, 42, 26, 158, 28);
            S.Fit(_fbChipText, 11);
        }

        private void BuildBoostPickPanel()
        {
            _fbPickPanel = Dim("BoostPick");
            var box = S.Panel(_fbPickPanel.transform, "Box", S.PanelFill, S.Gold, 14);
            Center(box.rectTransform, FbPickW, FbPickH);
            var t = box.transform;
            var edge = S.Image(t, "Edge", S.CutRing(14, 3), S.Gold);
            S.Stretch(edge.rectTransform);
            edge.raycastTarget = false;
            _fbPickIconSlot = S.Rect(t, "IconSlot");
            S.Place(_fbPickIconSlot, 36, 34, 92, 92);
            var bolt = S.Image(t, "Bolt", MaskSprite("fb-bolt", IconBolt), S.Gold, false);
            S.Place(bolt.rectTransform, 150, 32, 15, 20);
            var kick = L(t, "Kicker", "FACILITY BOOST", 18, S.Gold);
            S.Place(kick.rectTransform, 174, 30, 400, 24);
            _fbPickTitle = L(t, "Title", "", 36, S.Text);
            S.Place(_fbPickTitle.rectTransform, 150, 60, FbPickW - 190, 52);
            S.Fit(_fbPickTitle, 20);
            var desc = L(t, "Desc", "ミニゲームをクリアすると、この設備の速さ <color=#FFD36B>×3（30 秒）</color>。\n失敗するとブーストなしで、このラウンドのチャンスは終わり。", 23, S.Sub);
            desc.textWrappingMode = TextWrappingModes.Normal;
            S.Place(desc.rectTransform, 40, 140, FbPickW - 80, 74);
            S.Fit(desc, 14);
            // 設備の種類でミニゲームが決まるので名前を出す (Issue #188。変更前「ミニゲーム ？？？」)
            _fbPickGame = PickChip(t, "ChipGame", "", 40, 236, 230, S.Sub, S.Line);
            _fbPickLevel = PickChip(t, "ChipLevel", "", 282, 236, 200, S.Sub, S.Line);
            PickChip(t, "ChipOx", "いまも酸素は止まっている", 494, 236, 330, S.Teal, S.TealDeep);
            var cancel = S.Button(t, "BoostCancel", "やめる", S.ButtonKind.Normal, 28, OnBoostCancel, _font);
            S.Place((RectTransform)cancel.transform, FbPickW - 600, FbPickH - 104, 260, 72);
            var go = S.Button(t, "BoostGo", "挑戦する", S.ButtonKind.Primary, 30, OnBoostGo, _font);
            S.Place((RectTransform)go.transform, FbPickW - 320, FbPickH - 104, 280, 72);
            _fbPickPanel.SetActive(false);
        }

        private TextMeshProUGUI PickChip(Transform parent, string name, string text, float x, float y, float w, Color tone, Color edge)
        {
            var c = S.Image(parent, name, S.Cut(4), S.Cell);
            S.Place(c.rectTransform, x, y, w, 40);
            var e = S.Image(c.transform, "Edge", S.CutRing(4, 1), edge);
            S.Stretch(e.rectTransform);
            var l = L(c.transform, "Label", text, 20, tone, TextAlignmentOptions.Center);
            S.Stretch(l.rectTransform, 8, 0, 8, 0);
            S.Fit(l, 11);
            return l;
        }

        private void BuildBoostGamePanel()
        {
            _fbGamePanel = Dim("BoostGame");
            var box = S.Panel(_fbGamePanel.transform, "Box", S.PanelFill, S.Gold, 14);
            Center(box.rectTransform, FbW, FbH);
            var t = box.transform;
            var edge = S.Image(t, "Edge", S.CutRing(14, 3), S.Gold);
            S.Stretch(edge.rectTransform);
            edge.raycastTarget = false;
            _fbGameIcon = S.Image(t, "Icon", MaskSprite("fb-bolt", IconBolt), S.Gold, false);
            S.Place(_fbGameIcon.rectTransform, 40, 34, 42, 56);
            var kick = L(t, "Kicker", "BOOST MINIGAME", 18, S.Gold);
            S.Place(kick.rectTransform, 100, 28, 400, 24);
            _fbGameName = L(t, "Name", "", 40, S.Text);
            S.Place(_fbGameName.rectTransform, 100, 52, 600, 52);
            S.Fit(_fbGameName, 22);
            var ox = S.Image(t, "Ox", S.Cut(4), S.Cell);
            S.Place(ox.rectTransform, FbW - 340, 34, 300, 38);
            var oxe = S.Image(ox.transform, "Edge", S.CutRing(4, 1), S.TealDeep);
            S.Stretch(oxe.rectTransform);
            var oxl = L(ox.transform, "Label", "● 酸素は止まっている", 19, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(oxl.rectTransform, 6, 0, 6, 0);
            S.Fit(oxl, 11);
            _fbGameLevel = L(t, "Level", "", 20, S.Sub, TextAlignmentOptions.Right);
            S.Place(_fbGameLevel.rectTransform, FbW - 340, 76, 300, 28);
            S.Fit(_fbGameLevel, 12);
            _fbGameHow = L(t, "How", "", 24, S.Text);
            S.Place(_fbGameHow.rectTransform, 40, 118, 700, 40);
            S.Fit(_fbGameHow, 14);
            var tb = S.Image(t, "TimeBar", S.Cut(3), S.Cell);
            S.Place(tb.rectTransform, FbW - 440, 132, 300, 14);
            _fbTimeFill = S.Image(tb.transform, "Fill", S.Cut(3), S.Gold).rectTransform;
            _fbTimeFill.anchorMin = new Vector2(0, 0);
            _fbTimeFill.anchorMax = new Vector2(1, 1);
            _fbTimeFill.pivot = new Vector2(0, 0.5f);
            _fbTimeFill.offsetMin = _fbTimeFill.offsetMax = Vector2.zero;
            _fbTimeText = L(t, "Time", "", 28, S.Text, TextAlignmentOptions.Right);
            S.Place(_fbTimeText.rectTransform, FbW - 130, 116, 90, 44);
            _fbPlay = S.Rect(t, "Play");
            S.Place(_fbPlay, 40, 170, FbPlayW, FbPlayH);
            var well = S.Image(_fbPlay, "Well", S.Cut(12), S.Well);
            S.Stretch(well.rectTransform);
            well.raycastTarget = false;
            var wedge = S.Image(well.transform, "Edge", S.CutRing(12, 1), S.Line);
            S.Stretch(wedge.rectTransform);
            _fbGameInfo = L(t, "Info", "", 21, S.Sub);
            S.Place(_fbGameInfo.rectTransform, 40, FbH - 92, 760, 40);
            S.Fit(_fbGameInfo, 12);
            _fbStartBtn = S.Button(t, "BoostStart", "はじめる", S.ButtonKind.Primary, 30, OnBoostStart, _font);
            S.Place((RectTransform)_fbStartBtn.transform, FbW - 360, FbH - 104, 320, 76);
            _fbGamePanel.SetActive(false);
        }

        // ================= 選ぶ =================

        /// <summary>タイルの札を押した: その設備をブーストするか確かめる。</summary>
        private void OpenBoostPick(string stage, int idx)
        {
            if (!LineFacilityBoost.CanPick(_s, stage, idx)) { Sound(Sfx.Fail); return; }
            Sound(Sfx.Click);
            ClearSelectionQuiet();
            _fbPickStage = stage;
            _fbPickIdx = idx;
            var def = _s.Layout.Get(stage);
            int tier = LineShop.Tiers(_s, stage)[idx];
            for (int i = _fbPickIconSlot.childCount - 1; i >= 0; i--) Destroy(_fbPickIconSlot.GetChild(i).gameObject);
            if (def != null)
            {
                var icon = MachineIcon(_fbPickIconSlot, def, 92);
                S.Stretch(icon);
            }
            _fbPickTitle.text = $"{StageName(stage)}の設備（Lv{tier}）をブースト";
            _fbPickLevel.text = $"難しさ Lv{LineFacilityBoost.Level(_s)}";
            _fbPickGame.text = LineFacilityBoost.GameName(LineFacilityBoost.GameForStage(_s, stage));
            _fbPickPanel.SetActive(true);
            _fbPickPanel.transform.SetAsLastSibling();
            Refresh();
        }

        private void OnBoostCancel()
        {
            Sound(Sfx.Click);
            _fbPickStage = null;
            _fbPickIdx = -1;
            _fbPickPanel.SetActive(false);
            Refresh();
        }

        private void OnBoostGo() => BeginBoost(null);

        /// <summary>挑戦する: このラウンドのチャンスを使って、ミニゲームの画面を開く (force は確かめ用にミニゲームを決める)。</summary>
        private void BeginBoost(string force)
        {
            string stage = _fbPickStage;
            int idx = _fbPickIdx;
            _fbPickStage = null;
            _fbPickIdx = -1;
            _fbPickPanel.SetActive(false);
            string game = LineFacilityBoost.Begin(_s, stage, idx);
            if (game == null) { Sound(Sfx.Fail); Refresh(); return; }
            if (force != null && LineFacilityBoost.IsGame(force)) { game = force; _s.BoostLastGame = force; }
            Sound(Sfx.Click);
            Save();
            OpenBoostGame(game);
        }

        // ================= ミニゲーム =================

        private void OpenBoostGame(string game)
        {
            _fbGame = game;
            _fbP = LineFacilityBoost.ParamsOf(game, LineFacilityBoost.Level(_s));
            _fbRunning = _fbDone = false;
            _fbT = 0;
            _fbLeft = _fbTotal = (float)_fbP.Time;
            ClearBoostPlay();
            _fbGameName.text = LineFacilityBoost.GameName(game);
            _fbGameHow.text = LineFacilityBoost.GameHowTo(game);
            _fbGameInfo.text = LineFacilityBoost.ParamsText(_fbP);
            _fbGameLevel.text = $"難しさ Lv{_fbP.Level}";
            _fbStartBtn.gameObject.SetActive(true);
            _fbStatus = L(_fbPlay, "Status", "「はじめる」を押すと時間が動き出す", 26, S.Sub, TextAlignmentOptions.Center);
            S.Place(_fbStatus.rectTransform, 0, FbPlayH / 2f - 22, FbPlayW, 44);
            UpdateBoostTime();
            _fbGamePanel.SetActive(true);
            _fbGamePanel.transform.SetAsLastSibling();
            Refresh();
        }

        private void ClearBoostPlay()
        {
            for (int i = _fbPlay.childCount - 1; i >= 1; i--) Destroy(_fbPlay.GetChild(i).gameObject); // 0 は下地
            _fbPartsLive.Clear();
            _fbLeftBtns.Clear();
            _fbRightBtns.Clear();
            _fbKeys.Clear();
            _fbKeyLit.Clear();
            _fbHold = false;
        }

        private void OnBoostStart()
        {
            if (_fbGame == null || _fbRunning || _fbDone) return;
            Sound(Sfx.Click);
            _fbRunning = true;
            _fbStartBtn.gameObject.SetActive(false);
            ClearBoostPlay();
            _fbStatus = L(_fbPlay, "Status", "", 28, S.Text, TextAlignmentOptions.Center);
            switch (_fbGame)
            {
                case LineFacilityBoost.Weld: BuildWeld(); break;
                case LineFacilityBoost.Wire: BuildWire(); break;
                case LineFacilityBoost.Press: BuildPress(); break;
                case LineFacilityBoost.Seq: BuildSeq(); break;
                default: BuildCatch(); break;
            }
        }

        private void UpdateBoostTime()
        {
            float u = _fbTotal > 0 ? Mathf.Clamp01(_fbLeft / _fbTotal) : 0;
            _fbTimeFill.anchorMax = new Vector2(u, 1);
            _fbTimeText.text = Mathf.Max(0, _fbLeft).ToString("0.0", CultureInfo.InvariantCulture);
            _fbTimeText.color = _fbLeft <= 2f && _fbRunning ? S.SlowRed : S.Text;
        }

        /// <summary>毎フレーム (LineGame.Update)。工場が止まっていても進む。</summary>
        private void UpdateBoost(float dt)
        {
            if (_fbChip != null) RefreshBoostChip();
            // 確認を開いている間にショップが開いた・酸素が切れたなどで選べなくなったら閉じる
            if (_fbPickPanel != null && _fbPickPanel.activeSelf && (ShopOpen || !LineFacilityBoost.CanPick(_s, _fbPickStage, _fbPickIdx)))
            {
                _fbPickStage = null;
                _fbPickIdx = -1;
                _fbPickPanel.SetActive(false);
            }
            if (!BoostOpen || !_fbRunning || _fbDone) return;
            _fbT += dt;
            _fbLeft -= dt;
            switch (_fbGame)
            {
                case LineFacilityBoost.Weld: StepWeld(); break;
                case LineFacilityBoost.Wire: StepWire(); break;
                case LineFacilityBoost.Press: StepPress(dt); break;
                case LineFacilityBoost.Seq: StepSeq(dt); break;
                default: StepCatch(dt); break;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (_fbGame == LineFacilityBoost.Weld) OnWeldTap();
                if (_fbGame == LineFacilityBoost.Press) _fbHold = true;
            }
            if (Input.GetKeyUp(KeyCode.Space) && _fbGame == LineFacilityBoost.Press) OnPressRelease();
#endif
            UpdateBoostTime();
            if (!_fbDone && _fbLeft <= 0) FinishBoost(false);
        }

        /// <summary>ミニゲームの結果: Core に知らせ、画面を閉じてお知らせを出す。</summary>
        private void FinishBoost(bool ok)
        {
            if (_fbDone || _fbGame == null) return;
            _fbDone = true;
            _fbRunning = false;
            string stage = _s.BoostPickStage;
            bool boosted = LineFacilityBoost.Finish(_s, ok);
            ClearBoostPlay();
            _fbGamePanel.SetActive(false);
            _fbGame = null;
            if (boosted)
            {
                Sound(Sfx.Fanfare);
                Haptics.Buzz(); // 設定「振動」: ブースト成功
                ShowToast("ブースト！", $"{StageName(stage)}の設備 ×{LineFacilityBoost.Multiplier:0}", $"{LineFacilityBoost.Seconds:0} 秒・酸素が動き出す", S.Gold, 3f);
                Say($"{StageName(stage)}の設備 1 台が {LineFacilityBoost.Seconds:0} 秒のあいだ ×{LineFacilityBoost.Multiplier:0}");
            }
            else
            {
                Sound(Sfx.Fail);
                ShowToast("ブースト失敗", "このラウンドのチャンスは終わり", "次のラウンド（次のショップのあと）でまた挑戦できる", S.SlowRed, 3.4f);
            }
            Save();
            Refresh();
        }

        // ---- タイミング溶接: 動く印が緑に入った瞬間に押す (はずすと数え直し) ----

        private void BuildWeld()
        {
            _fbGot = 0;
            var bar = S.Image(_fbPlay, "Bar", S.Cut(6), S.Cell);
            S.Place(bar.rectTransform, 40, 110, FbPlayW - 80, 80);
            _fbZoneRt = S.Image(_fbPlay, "Zone", S.Cut(4), new Color(0.27f, 0.84f, 0.55f, 0.55f)).rectTransform;
            _fbZoneX = (float)(_fbRng.NextDouble() * (1 - _fbP.Zone));
            PlaceWeldZone();
            _fbMarkerRt = S.Image(_fbPlay, "Marker", null, S.Gold, false).rectTransform;
            S.Place(_fbMarkerRt, 40, 94, 10, 112);
            var tap = S.Button(_fbPlay, "WeldTap", "押す", S.ButtonKind.Primary, 34, OnWeldTap, _font);
            S.Place((RectTransform)tap.transform, (FbPlayW - 360) / 2f, 300, 360, 100);
            S.Place(_fbStatus.rectTransform, 0, 220, FbPlayW, 44);
            _fbStatus.text = $"成功 0 / {_fbP.Hits}";
        }

        private void PlaceWeldZone() => S.Place(_fbZoneRt, 40 + _fbZoneX * (FbPlayW - 80), 104, (float)_fbP.Zone * (FbPlayW - 80), 92);

        private void StepWeld()
        {
            _fbMarker = PingPong01(_fbT * (float)_fbP.Speed);
            _fbMarkerRt.anchoredPosition = new Vector2(40 + _fbMarker * (FbPlayW - 80) - 5, _fbMarkerRt.anchoredPosition.y);
            if (_fbP.Move)
            {
                _fbZoneX = Mathf.Clamp(_fbZoneX + Mathf.Sin(_fbT * 2.2f) * 0.0035f, 0, 1 - (float)_fbP.Zone);
                PlaceWeldZone();
            }
        }

        private void OnWeldTap()
        {
            if (_fbGame != LineFacilityBoost.Weld || !_fbRunning || _fbDone) return;
            if (_fbMarker >= _fbZoneX - 0.005f && _fbMarker <= _fbZoneX + _fbP.Zone + 0.005f)
            {
                _fbGot++;
                Sound(Sfx.Tap);
                if (_fbGot >= _fbP.Hits) { FinishBoost(true); return; }
                _fbZoneX = (float)(_fbRng.NextDouble() * (1 - _fbP.Zone));
                PlaceWeldZone();
                _fbStatus.text = $"成功 {_fbGot} / {_fbP.Hits}";
                _fbStatus.color = S.Text;
            }
            else
            {
                _fbGot = 0;
                Sound(Sfx.Fail);
                _fbStatus.text = $"はずれ！ 成功 0 / {_fbP.Hits}";
                _fbStatus.color = S.SlowRed;
            }
        }

        // ---- 配線つなぎ: 左を選んで、右の同じ色・形を押す (まちがえると −1 秒) ----

        private void BuildWire()
        {
            int n = _fbP.Pairs;
            _fbWired.Clear();
            _fbSelL = -1;
            _fbShuffleAt = (float)_fbP.Shuffle;
            _fbRight.Clear();
            for (int i = 0; i < n; i++) _fbRight.Add(i);
            Shuffle(_fbRight);
            _fbLines = S.Rect(_fbPlay, "Lines");
            S.Stretch(_fbLines);
            for (int i = 0; i < n; i++)
            {
                int k = i;
                var b = WireTerm("WireL" + i, k, () => OnWireLeft(k));
                _fbLeftBtns.Add(b);
                var r = WireTerm("WireR" + i, k, () => OnWireRight(k));
                _fbRightBtns.Add(r);
            }
            PlaceWire();
            S.Place(_fbStatus.rectTransform, 0, FbPlayH - 50, FbPlayW, 40);
            _fbStatus.text = $"0 / {n} 組";
        }

        private Button WireTerm(string name, int kind, UnityEngine.Events.UnityAction onClick)
        {
            var b = S.Button(_fbPlay, name, FbShapes[kind], S.ButtonKind.Normal, 40, onClick, _font);
            var label = b.transform.Find("Label")?.GetComponent<TextMeshProUGUI>();
            if (label != null) label.color = FbColors[kind];
            return b;
        }

        private float WireY(int row)
        {
            int n = _fbP.Pairs;
            float step = Mathf.Min(70, (FbPlayH - 80) / n);
            float top = (FbPlayH - 60 - step * n) / 2f;
            return top + row * step + 4;
        }

        private const float WireLX = 240, WireRX = FbPlayW - 240 - 110, WireW = 110;

        private void PlaceWire()
        {
            int n = _fbP.Pairs;
            float h = Mathf.Min(62, (FbPlayH - 80) / n - 8);
            for (int i = 0; i < n; i++)
            {
                S.Place((RectTransform)_fbLeftBtns[i].transform, WireLX, WireY(i), WireW, h);
                int row = _fbRight.IndexOf(i);
                S.Place((RectTransform)_fbRightBtns[i].transform, WireRX, WireY(row), WireW, h);
                bool done = _fbWired.Contains(i);
                SetWireLook(_fbLeftBtns[i], done ? 0.35f : 1f, _fbSelL == i);
                SetWireLook(_fbRightBtns[i], done ? 0.35f : 1f, false);
            }
            for (int i = _fbLines.childCount - 1; i >= 0; i--) Destroy(_fbLines.GetChild(i).gameObject);
            foreach (int k in _fbWired)
            {
                float y0 = WireY(k) + h / 2f, y1 = WireY(_fbRight.IndexOf(k)) + h / 2f;
                WireLine(WireLX + WireW, y0, WireRX, y1, FbColors[k]);
            }
        }

        private void SetWireLook(Button b, float alpha, bool sel)
        {
            var g = b.GetComponent<CanvasGroup>() ?? b.gameObject.AddComponent<CanvasGroup>();
            g.alpha = alpha;
            var img = b.GetComponent<Image>();
            if (img != null) img.color = sel ? S.Gold : Color.white;
        }

        private void WireLine(float x0, float y0, float x1, float y1, Color c)
        {
            var rt = S.Image(_fbLines, "Line", null, c, false).rectTransform;
            rt.GetComponent<Image>().raycastTarget = false;
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.pivot = new Vector2(0, 0.5f);
            float dx = x1 - x0, dy = y1 - y0;
            rt.anchoredPosition = new Vector2(x0, -y0);
            rt.sizeDelta = new Vector2(Mathf.Sqrt(dx * dx + dy * dy), 6);
            rt.localRotation = Quaternion.Euler(0, 0, -Mathf.Atan2(dy, dx) * Mathf.Rad2Deg);
        }

        private void OnWireLeft(int k)
        {
            if (!_fbRunning || _fbDone || _fbWired.Contains(k)) return;
            Sound(Sfx.Click);
            _fbSelL = k;
            PlaceWire();
        }

        private void OnWireRight(int k)
        {
            if (!_fbRunning || _fbDone || _fbWired.Contains(k) || _fbSelL < 0) return;
            if (k == _fbSelL)
            {
                _fbWired.Add(k);
                _fbSelL = -1;
                Sound(Sfx.Tap);
                _fbStatus.text = $"{_fbWired.Count} / {_fbP.Pairs} 組";
                _fbStatus.color = S.Text;
                if (_fbWired.Count >= _fbP.Pairs) { FinishBoost(true); return; }
            }
            else
            {
                _fbLeft -= 1f;
                Sound(Sfx.Fail);
                _fbStatus.text = $"ちがう！ −1 秒　{_fbWired.Count} / {_fbP.Pairs} 組";
                _fbStatus.color = S.SlowRed;
            }
            PlaceWire();
        }

        private void StepWire()
        {
            if (_fbP.Shuffle <= 0 || _fbT < _fbShuffleAt) return;
            _fbShuffleAt = _fbT + (float)_fbP.Shuffle;
            Shuffle(_fbRight);
            PlaceWire();
        }

        private void Shuffle(List<int> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = _fbRng.Next(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        // ---- 炉の温度調整 (精錬炉。Issue #188。変更前の名前は圧力調整): 押しているあいだ上がる。帯の中で離す (はずすと 0 から) ----

        private void BuildPress()
        {
            _fbBands.Clear();
            float w = (float)_fbP.Width * 100f;
            for (int i = 0; i < _fbP.Bands; i++) _fbBands.Add(15f + (float)_fbRng.NextDouble() * (70f - w));
            _fbGot = 0;
            _fbValue = 0;
            _fbHold = false;
            var gauge = S.Image(_fbPlay, "Gauge", S.Cut(6), S.Cell);
            S.Place(gauge.rectTransform, 360, FbGaugeY, 130, FbGaugeH);
            _fbBandRt = S.Image(_fbPlay, "Band", S.Cut(3), new Color(0.27f, 0.84f, 0.55f, 0.5f)).rectTransform;
            _fbFillRt = S.Image(_fbPlay, "Fill", S.Cut(3), new Color(0.27f, 0.84f, 0.78f, 0.35f)).rectTransform;
            _fbNeedleRt = S.Image(_fbPlay, "Needle", null, S.Gold, false).rectTransform;
            PlacePressBand();
            var hold = S.Button(_fbPlay, "PressHold", "押しつづける", S.ButtonKind.Primary, 32, null, _font);
            S.Place((RectTransform)hold.transform, 580, 250, 440, 110);
            var relay = hold.gameObject.AddComponent<HoldRelay>();
            relay.Down = () => { if (_fbRunning && !_fbDone) _fbHold = true; };
            relay.Up = OnPressRelease;
            S.Place(_fbStatus.rectTransform, 580, 120, 440, 44);
            _fbStatus.text = $"帯 1 / {_fbP.Bands}";
            StepPress(0);
        }

        private float GaugeY(float pct) => FbGaugeY + FbGaugeH * (1 - pct / 100f); // 上からの位置

        private void PlacePressBand()
        {
            float b = _fbBands[Mathf.Min(_fbGot, _fbBands.Count - 1)], w = (float)_fbP.Width * 100f;
            S.Place(_fbBandRt, 352, GaugeY(b + w), 146, FbGaugeH * w / 100f);
        }

        private void StepPress(float dt)
        {
            if (_fbHold) _fbValue = Mathf.Min(100, _fbValue + dt * (float)_fbP.Fill * 45f);
            float wob = _fbP.Wobble ? Mathf.Sin(_fbT * 1000f / 90f) * 3f : 0;
            float shown = Mathf.Clamp(_fbValue + wob, 0, 100);
            S.Place(_fbFillRt, 366, GaugeY(_fbValue), 118, FbGaugeH * _fbValue / 100f);
            S.Place(_fbNeedleRt, 340, GaugeY(shown) - 4, 170, 8);
        }

        private void OnPressRelease()
        {
            if (!_fbHold) return;
            _fbHold = false;
            if (_fbGame != LineFacilityBoost.Press || !_fbRunning || _fbDone) return;
            float b = _fbBands[_fbGot], w = (float)_fbP.Width * 100f;
            if (_fbValue >= b && _fbValue <= b + w)
            {
                _fbGot++;
                Sound(Sfx.Tap);
                if (_fbGot >= _fbP.Bands) { FinishBoost(true); return; }
                _fbStatus.text = $"帯 {_fbGot + 1} / {_fbP.Bands}";
                _fbStatus.color = S.Text;
            }
            else
            {
                Sound(Sfx.Fail);
                _fbStatus.text = $"はずれ！ 帯 {_fbGot + 1} / {_fbP.Bands}";
                _fbStatus.color = S.SlowRed;
            }
            _fbValue = 0;
            PlacePressBand();
            StepPress(0);
        }

        // ---- 発送の手順 (出荷ポート。Issue #188。変更前の名前は順番起動): 光った順にスイッチを押す (まちがえるとすぐ失敗) ----

        private void BuildSeq()
        {
            int n = _fbP.Keys, steps = _fbP.Steps;
            _fbSeq.Clear();
            for (int i = 0; i < steps; i++) _fbSeq.Add(_fbRng.Next(n));
            _fbGot = 0;
            _fbReady = false;
            float flash = (float)_fbP.Flash;
            _fbShowEnd = 0.4f + steps * flash;
            _fbLeft += _fbShowEnd; // 見ている間は時間に入れない
            _fbTotal += _fbShowEnd;
            int cols = n <= 4 ? 2 : 3, rows = (n + cols - 1) / cols;
            const float key = 104, gap = 16;
            float gw = cols * key + (cols - 1) * gap, gh = rows * key + (rows - 1) * gap;
            float x0 = (FbPlayW - gw) / 2f, y0 = Mathf.Max(16, (FbPlayH - 70 - gh) / 2f);
            for (int i = 0; i < n; i++)
            {
                int k = i;
                var b = S.Image(_fbPlay, "Key" + i, S.Cut(10), S.Cell);
                b.raycastTarget = true;
                S.Place(b.rectTransform, x0 + (i % cols) * (key + gap), y0 + (i / cols) * (key + gap), key, key);
                var e = S.Image(b.transform, "Edge", S.CutRing(10, 2), S.TealDeep);
                S.Stretch(e.rectTransform);
                var btn = b.gameObject.AddComponent<Button>();
                btn.transition = Selectable.Transition.None;
                btn.navigation = new Navigation { mode = Navigation.Mode.None };
                btn.onClick.AddListener(() => OnSeqKey(k));
                _fbKeys.Add(b);
                _fbKeyLit.Add(0);
            }
            S.Place(_fbStatus.rectTransform, 0, FbPlayH - 58, FbPlayW, 44);
            _fbStatus.text = "よく見て…";
        }

        private void StepSeq(float dt)
        {
            float flash = (float)_fbP.Flash;
            for (int i = 0; i < _fbKeys.Count; i++)
            {
                bool lit = _fbKeyLit[i] > 0;
                if (!_fbReady)
                    for (int j = 0; j < _fbSeq.Count; j++)
                        if (_fbSeq[j] == i && _fbT >= 0.4f + j * flash && _fbT < 0.4f + j * flash + flash * 0.7f) lit = true;
                _fbKeyLit[i] = Mathf.Max(0, _fbKeyLit[i] - dt);
                _fbKeys[i].color = lit ? S.Gold : S.Cell;
            }
            if (!_fbReady && _fbT >= _fbShowEnd)
            {
                _fbReady = true;
                _fbStatus.text = $"0 / {_fbSeq.Count}　同じ順に押す";
            }
        }

        private void OnSeqKey(int k)
        {
            if (_fbGame != LineFacilityBoost.Seq || !_fbRunning || _fbDone || !_fbReady) return;
            _fbKeyLit[k] = 0.15f;
            if (k == _fbSeq[_fbGot])
            {
                _fbGot++;
                Sound(Sfx.Tap);
                _fbStatus.text = $"{_fbGot} / {_fbSeq.Count}";
                if (_fbGot >= _fbSeq.Count) FinishBoost(true);
            }
            else FinishBoost(false);
        }

        // ---- 鉱石えらび (採掘機。Issue #188): 流れてくる石から、指定の鉱石だけ押す (ちがう石は −1 秒) ----

        private void BuildCatch()
        {
            _fbTarget = _fbRng.Next(FbParts.Length);
            _fbDecoys.Clear();
            for (int i = 0; i < FbParts.Length && _fbDecoys.Count < _fbP.Decoys; i++) if (i != _fbTarget) _fbDecoys.Add(i);
            _fbGot = 0;
            _fbSpawn = 0;
            var tg = L(_fbPlay, "Target", $"押す鉱石：<size=130%><color=#FFD36B>{FbParts[_fbTarget]}</color></size>", 30, S.Text, TextAlignmentOptions.Center);
            S.Place(tg.rectTransform, 0, 24, FbPlayW, 56);
            var belt = S.Image(_fbPlay, "Belt", S.BeltStripes(), Color.white);
            belt.type = Image.Type.Tiled;
            belt.raycastTarget = false;
            S.Place(belt.rectTransform, 20, 160, FbPlayW - 40, 120);
            S.Place(_fbStatus.rectTransform, 0, 330, FbPlayW, 44);
            _fbStatus.text = $"0 / {_fbP.Need}";
        }

        private void StepCatch(float dt)
        {
            _fbSpawn -= dt;
            if (_fbSpawn <= 0)
            {
                _fbSpawn = 0.7f / (float)_fbP.Speed;
                int kind = _fbRng.NextDouble() < 0.45 || _fbDecoys.Count == 0 ? _fbTarget : _fbDecoys[_fbRng.Next(_fbDecoys.Count)];
                var part = new FbPart { X = -90, Kind = kind, Live = true };
                var b = S.Button(_fbPlay, "Part", FbParts[kind], S.ButtonKind.Normal, 44, null, _font);
                part.Rt = (RectTransform)b.transform;
                S.Place(part.Rt, part.X, 172, 96, 96);
                b.onClick.AddListener(() => OnCatchPart(part));
                _fbPartsLive.Add(part);
            }
            float v = 248f * (float)_fbP.Speed;
            for (int i = _fbPartsLive.Count - 1; i >= 0; i--)
            {
                var p = _fbPartsLive[i];
                if (!p.Live) { _fbPartsLive.RemoveAt(i); continue; }
                p.X += v * dt;
                p.Rt.anchoredPosition = new Vector2(p.X, p.Rt.anchoredPosition.y);
                if (p.X > FbPlayW + 10) { p.Live = false; Destroy(p.Rt.gameObject); _fbPartsLive.RemoveAt(i); }
            }
        }

        private void OnCatchPart(FbPart p)
        {
            if (_fbGame != LineFacilityBoost.Catch || !_fbRunning || _fbDone || !p.Live) return;
            if (p.Kind == _fbTarget)
            {
                p.Live = false;
                Destroy(p.Rt.gameObject);
                _fbGot++;
                Sound(Sfx.Tap);
                _fbStatus.text = $"{_fbGot} / {_fbP.Need}";
                _fbStatus.color = S.Text;
                if (_fbGot >= _fbP.Need) FinishBoost(true);
            }
            else
            {
                _fbLeft -= 1f;
                Sound(Sfx.Fail);
                _fbStatus.text = $"ちがう石！ −1 秒　{_fbGot} / {_fbP.Need}";
                _fbStatus.color = S.SlowRed;
            }
        }

        // ================= タイルと札 =================

        /// <summary>タイルに、ブーストの札 (右上の稲妻) と、効いている間の金の枠・残り時間を足す (盤の設備の絵を作るとき。LineGame.BoardView.cs)。</summary>
        private void AddBoostBits(TileView t, string stage, int idx, bool compact)
        {
            var hit = t.Rect;
            t.BoostRing = S.Image(hit, "BoostRing", S.CutRing(10, 3), S.Gold);
            S.Stretch(t.BoostRing.rectTransform, -2, -2, -2, -2);
            t.BoostRing.raycastTarget = false;
            t.BoostRing.gameObject.SetActive(false);

            t.BoostTag = S.Image(hit, "BoostTag", S.Cut(3), S.Gold);
            var trt = t.BoostTag.rectTransform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0, 1);
            trt.anchoredPosition = compact ? new Vector2(3, -3) : new Vector2(6, -6);
            trt.sizeDelta = compact ? new Vector2(44, 22) : new Vector2(112, 30);
            t.BoostTag.raycastTarget = false;
            t.BoostTagText = L(t.BoostTag.transform, "Text", "", compact ? 15 : 20, S.Bg, TextAlignmentOptions.Center);
            S.Stretch(t.BoostTagText.rectTransform, 2, 0, 2, 0);
            S.Fit(t.BoostTagText, 10);
            t.BoostTag.gameObject.SetActive(false);

            var b = S.Image(hit, "BoostBadge", S.Cut(4), S.Gold);
            var brt = b.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(1, 1);
            brt.anchoredPosition = compact ? new Vector2(-3, -3) : new Vector2(-6, -6);
            brt.sizeDelta = compact ? new Vector2(26, 26) : new Vector2(40, 40);
            b.raycastTarget = true;
            var bolt = S.Image(b.transform, "Bolt", MaskSprite("fb-bolt", IconBolt), S.Bg, false);
            S.Stretch(bolt.rectTransform, compact ? 7 : 11, compact ? 5 : 8, compact ? 7 : 11, compact ? 5 : 8);
            bolt.raycastTarget = false;
            t.BoostBtn = b.gameObject.AddComponent<Button>();
            t.BoostBtn.transition = Selectable.Transition.None;
            t.BoostBtn.navigation = new Navigation { mode = Navigation.Mode.None };
            t.BoostBtn.onClick.AddListener(() => OpenBoostPick(stage, idx));
            b.gameObject.SetActive(false);
        }

        /// <summary>タイルの札・枠を今の様子にする (RefreshBlock)。</summary>
        private void RefreshBoostTile(TileView t, string stage, int idx, bool selecting)
        {
            if (t.BoostBtn == null) return;
            // 案内のあいだは出さない (施設ブーストの手順だけ見せる。押せば挑戦もできる)
            bool tutOk = _tutCountdown <= 0 && (!LineTutorial.Active(_tutStep) || _tutStep == LineTutorial.Boost);
            bool can = !selecting && tutOk && LineFacilityBoost.CanPick(_s, stage, idx);
            if (t.BoostBtn.gameObject.activeSelf != can) t.BoostBtn.gameObject.SetActive(can);
            bool on = LineFacilityBoost.ActiveIndex(_s, stage) == idx;
            if (t.BoostRing.gameObject.activeSelf != on) t.BoostRing.gameObject.SetActive(on);
            if (t.BoostTag.gameObject.activeSelf != on) t.BoostTag.gameObject.SetActive(on);
            if (on)
            {
                bool compact = t.BoostTag.rectTransform.sizeDelta.x < 60;
                t.BoostTagText.text = compact ? $"×{LineFacilityBoost.Multiplier:0}" : $"×{LineFacilityBoost.Multiplier:0}  {ShopClock(_s.BoostLeft)}";
                if (t.Glow != null) t.Glow.color = new Color(S.Gold.r, S.Gold.g, S.Gold.b, 0.55f); // 盤の設備の絵には光が無い
            }
        }

        /// <summary>下の帯の札: このラウンドの残り 1 回 / 使った / 効いている設備と残り時間。</summary>
        private void RefreshBoostChip()
        {
            if (_s == null) return;
            string text;
            Color tone;
            if (LineFacilityBoost.Active(_s))
            {
                text = $"×{LineFacilityBoost.Multiplier:0} {StageName(_s.BoostStage)} {ShopClock(_s.BoostLeft)}";
                tone = S.Gold;
            }
            else if (LineFacilityBoost.CanStart(_s))
            {
                text = "1 回 このラウンド";
                tone = S.Gold;
            }
            else if (LineFacilityBoost.UsedThisRound(_s))
            {
                text = "使った <size=75%>次のショップのあと</size>";
                tone = S.Dim;
            }
            else
            {
                text = "—";
                tone = S.Dim;
            }
            if (_fbChipText.text != text) _fbChipText.text = text;
            _fbChipText.color = tone;
            bool gold = LineFacilityBoost.Active(_s) || LineFacilityBoost.CanStart(_s);
            _fbChipEdge.color = gold ? S.Gold : S.Line;
            _fbChipIcon.color = tone;
        }

        // ================= 確かめ用 =================

        /// <summary>
        /// fb:pick:工程:番号 (確認を開く) / fb:go[:ミニゲーム] (挑戦する) / fb:cancel / fb:start (はじめる) / fb:at:秒 (途中で止めた見た目) /
        /// fb:win / fb:lose / fb:reset (このラウンドのチャンスを戻す) / fb:tick:秒 (効いている残りを進める)。
        /// </summary>
        private void ProbeBoost(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            switch (a)
            {
                case "pick":
                    if (p.Length > 3 && int.TryParse(p[3], out int idx)) OpenBoostPick(p[2], idx);
                    else
                    {
                        // 工程だけ: その工程の一番下の設備。工程も無し: 設備が 2 台以上ある最初の工程 (無ければ設備のある最初の工程)
                        string st = p.Length > 2 ? p[2] : null;
                        if (st == null)
                            foreach (var d in _s.Layout.Stages)
                            {
                                int c = LineShop.Count(_s, d.Id);
                                if (c >= 2) { st = d.Id; break; }
                                if (c > 0 && st == null) st = d.Id;
                            }
                        int n = st != null ? LineShop.Count(_s, st) : 0;
                        if (n > 0) OpenBoostPick(st, n - 1);
                    }
                    break;
                case "go": if (_fbPickStage != null) BeginBoost(p.Length > 2 ? p[2] : null); break;
                case "cancel": if (_fbPickPanel.activeSelf) OnBoostCancel(); break;
                case "start": OnBoostStart(); break;
                case "at":
                    if (_fbRunning && p.Length > 2 && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float at))
                        for (float t = 0; t < at && _fbRunning; t += 0.05f) UpdateBoost(0.05f);
                    break;
                case "win": if (_fbGame != null) FinishBoost(true); break;
                case "lose": if (_fbGame != null) FinishBoost(false); break;
                case "reset": _s.BoostRoundUsed = 0; break;
                case "tick":
                    if (p.Length > 2 && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
                        LineFacilityBoost.Tick(_s, sec);
                    break;
            }
            Refresh();
        }

        private void AppendBoostProbe(StringBuilder sb)
        {
            if (_s == null) return;
            sb.Append(",\"boost\":{\"can\":").Append(LineFacilityBoost.CanStart(_s) ? "true" : "false")
              .Append(",\"used\":").Append(LineFacilityBoost.UsedThisRound(_s) ? "true" : "false")
              .Append(",\"level\":").Append(LineFacilityBoost.Level(_s))
              .Append(",\"last\":\"").Append(_s.BoostLastGame ?? "").Append('"')
              .Append(",\"game\":\"").Append(_fbGame ?? "").Append('"')
              .Append(",\"running\":").Append(_fbRunning ? "true" : "false")
              .Append(",\"pick\":").Append(_fbPickPanel != null && _fbPickPanel.activeSelf ? "true" : "false")
              .Append(",\"open\":").Append(BoostOpen ? "true" : "false")
              .Append(",\"stage\":\"").Append(LineFacilityBoost.Active(_s) ? _s.BoostStage : "").Append('"')
              .Append(",\"left\":").Append(_s.BoostLeft.ToString("0.##", CultureInfo.InvariantCulture)).Append('}');
        }
    }
}

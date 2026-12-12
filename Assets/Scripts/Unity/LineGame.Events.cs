using System;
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
    /// 天気 (Issue #82) と設備の障害 (Issue #83)。決まりは Core の LineEvents。
    ///
    /// - 天気: ヘッダーの札に今の天気と効き目。悪い天気のときに札をタップすると10秒のミニゲーム。成功でその天気は晴れる
    /// - 障害: 工程の枠の下に「▲ 障害 −50% タップして直す」。タップで10秒のミニゲーム。成功で元の速さ。失敗してもすぐもう一度
    /// - ミニゲームの間も工場と酸素は動いたまま (モック Tools/design-mock-fault の時計が進んでいる)
    /// </summary>
    public sealed partial class LineGame
    {
        private const float MgW = 1120, MgH = 720, MgPlayY = 210, MgPlayH = 300;

        private enum MiniSource { None, Weather, Fault }

        private Button _wxChip;
        private Image _wxChipEdge;
        private TextMeshProUGUI _wxChipLabel;
        private string _wxChipText = "";

        private GameObject _miniPanel;
        private TextMeshProUGUI _miniKicker, _miniTitle, _miniTask, _miniTime, _miniProgress, _miniRate;
        private RectTransform _miniTimeFill, _miniPlay;
        private GameObject _miniResult;
        private TextMeshProUGUI _miniResTitle, _miniResBody, _miniResNote;
        private Button _miniRetry, _miniResClose, _miniLater;

        private MiniSource _miniSrc;
        private LineMiniKind _miniKind;
        private string _miniStage;
        private int _miniSpan = -1;
        private float _miniLeft;
        private int _miniHits, _miniNeed;
        private bool _miniDone, _miniWon;
        private double _miniBefore, _miniAfter;

        // 叩く (Mash)
        private RectTransform _mashGear;
        private TextMeshProUGUI _mashPop;
        private float _mashShake, _mashPopUntil;
        // 止める (Timing)
        private RectTransform _timingTrack, _timingBand, _timingNeedle;
        private TextMeshProUGUI _timingNote;
        private float _timingPhase, _bandLo, _bandHi;
        // つなぐ (Match)
        private readonly Button[] _matchButtons = new Button[6];
        private readonly Image[] _matchFills = new Image[6];
        private readonly TextMeshProUGUI[] _matchMarks = new TextMeshProUGUI[6];
        private readonly int[] _matchColor = new int[6];
        private readonly bool[] _matchDone = new bool[6];
        private int _matchPick = -1;
        private static readonly Color[] MatchColors = { S.Hex(0x46D6C8), S.Hex(0xFFD36B), S.Hex(0xFF7FB0) };

        private bool _eventsArmed;

        private bool MiniOpen => _miniPanel != null && _miniPanel.activeSelf;

        // ================= 作る =================

        /// <summary>ヘッダーの天気の札 (惑星名の右)。</summary>
        private void BuildWeatherChip(Transform header)
        {
            _wxChip = S.Button(header, "WeatherChip", "", S.ButtonKind.Normal, 22, OnWeatherChip, _font);
            S.Place((RectTransform)_wxChip.transform, 520, 8, 156, 56); // 惑星名 (282〜510) とショップの札の間
            _wxChipEdge = S.Image(_wxChip.transform, "WxEdge", S.CutRing(10, 2), S.Line);
            S.Stretch(_wxChipEdge.rectTransform);
            _wxChipEdge.raycastTarget = false;
            _wxChipLabel = L(_wxChip.transform, "WxLabel", "", 22, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_wxChipLabel.rectTransform, 6, 2, 6, 2);
            _wxChipLabel.lineSpacing = -18;
            S.Fit(_wxChipLabel, 12);
            _wxChipLabel.raycastTarget = false;
            var label = _wxChip.transform.Find("Label");
            if (label != null) label.gameObject.SetActive(false);
        }

        /// <summary>工程の枠の下の「直す」札 (障害のときだけ。下の札と同じ場所)。</summary>
        private void BuildFaultTag(BlockView v, float pillH)
        {
            string id = v.Id;
            v.FaultTag = S.Button(v.Fill.transform, "Fault-" + id, "", S.ButtonKind.Normal, v.Compact ? 16 : 20, () => OpenFaultMini(id), _font);
            var rt = (RectTransform)v.FaultTag.transform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(8, 4);
            rt.offsetMax = new Vector2(-8, 12 + pillH);
            var edge = S.Image(rt, "FaultEdge", S.CutRing(10, 2), S.SlowRed);
            S.Stretch(edge.rectTransform);
            edge.raycastTarget = false;
            S.SetLabel(v.FaultTag, v.Compact ? "<color=#FF8F84>▲ 障害 −50%</color>  直す" : "<color=#FF8F84>▲ 障害 −50%</color>  タップして直す");
            v.FaultTag.gameObject.SetActive(false);
        }

        /// <summary>ミニゲームの画面 (叩く・止める・つなぐ の3種と、結果)。</summary>
        private void BuildMiniPanel()
        {
            _miniPanel = Dim("Mini");
            var box = S.Panel(_miniPanel.transform, "Box", S.PanelFill, S.SlowRed, 14);
            Center(box.rectTransform, MgW, MgH);
            var t = box.transform;
            _miniKicker = L(t, "Kicker", "", 22, S.SlowRed);
            S.Place(_miniKicker.rectTransform, 36, 28, 400, 30);
            _miniTitle = L(t, "Title", "", 42, S.Text);
            S.Place(_miniTitle.rectTransform, 36, 60, 700, 56);
            S.Fit(_miniTitle, 22);
            _miniTime = L(t, "Time", "", 34, S.Text, TextAlignmentOptions.Right);
            S.Place(_miniTime.rectTransform, MgW - 336, 60, 300, 56);
            S.Fit(_miniTime, 18);
            var track = S.Image(t, "TimeTrack", S.Cut(4), S.Cell);
            S.Place(track.rectTransform, 36, 128, MgW - 72, 12);
            var fill = S.Image(track.transform, "Fill", S.Cut(4), S.SlowRed);
            _miniTimeFill = fill.rectTransform;
            _miniTimeFill.anchorMin = Vector2.zero;
            _miniTimeFill.anchorMax = Vector2.one;
            _miniTimeFill.offsetMin = _miniTimeFill.offsetMax = Vector2.zero;
            _miniTask = L(t, "Task", "", 26, S.Sub);
            S.Place(_miniTask.rectTransform, 36, 154, MgW - 72, 40);
            S.Fit(_miniTask, 15);

            _miniPlay = S.Rect(t, "Play");
            S.Place(_miniPlay, 36, MgPlayY, MgW - 72, MgPlayH);
            BuildMash(_miniPlay, MgW - 72);
            BuildTiming(_miniPlay, MgW - 72);
            BuildMatch(_miniPlay, MgW - 72);

            _miniProgress = L(t, "Progress", "", 28, S.Text, TextAlignmentOptions.Center);
            S.Place(_miniProgress.rectTransform, 36, MgPlayY + MgPlayH + 12, MgW - 72, 40);
            S.Fit(_miniProgress, 16);
            var hr = S.Image(t, "Line", null, S.Line);
            S.Place(hr.rectTransform, 36, MgH - 148, MgW - 72, 2);
            _miniRate = L(t, "Rate", "", 24, S.Sub);
            _miniRate.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_miniRate.rectTransform, 36, MgH - 130, MgW - 360, 110);
            S.Fit(_miniRate, 14);
            _miniLater = S.Button(t, "MiniLater", "あとで", S.ButtonKind.Normal, 26, () => CloseMini(true), _font);
            S.Place((RectTransform)_miniLater.transform, MgW - 296, MgH - 104, 260, 72);

            // ---- 結果 (遊ぶ場所の上に重ねる) ----
            var res = S.Panel(t, "Result", S.Hex(0x081820), S.Line, 12);
            S.Place(res.rectTransform, 36, MgPlayY - 50, MgW - 72, MgPlayH + 110);
            _miniResult = res.gameObject;
            var rt = res.transform;
            float rw = MgW - 72;
            _miniResTitle = L(rt, "ResTitle", "", 52, S.Teal, TextAlignmentOptions.Center);
            S.Place(_miniResTitle.rectTransform, 24, 34, rw - 48, 70);
            S.Fit(_miniResTitle, 26);
            _miniResBody = L(rt, "ResBody", "", 28, S.Text, TextAlignmentOptions.Center);
            _miniResBody.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_miniResBody.rectTransform, 24, 112, rw - 48, 110);
            S.Fit(_miniResBody, 16);
            _miniRetry = S.Button(rt, "MiniRetry", "もう一度直す", S.ButtonKind.Primary, 28, OnMiniRetry, _font);
            S.Place((RectTransform)_miniRetry.transform, rw / 2f - 330, 246, 320, 76);
            _miniResClose = S.Button(rt, "MiniClose", "閉じる", S.ButtonKind.Normal, 28, () => CloseMini(false), _font);
            S.Place((RectTransform)_miniResClose.transform, rw / 2f + 10, 246, 320, 76);
            _miniResNote = L(rt, "ResNote", "", 22, S.Sub, TextAlignmentOptions.Center);
            S.Place(_miniResNote.rectTransform, 24, 332, rw - 48, 34);
            S.Fit(_miniResNote, 13);
            _miniResult.SetActive(false);
            _miniPanel.SetActive(false);
        }

        private void BuildMash(RectTransform play, float w)
        {
            var btn = S.Button(play, "MashGear", "", S.ButtonKind.Ghost, 20, OnMashTap, _font);
            var label = btn.transform.Find("Label");
            if (label != null) label.gameObject.SetActive(false);
            _mashGear = (RectTransform)btn.transform;
            _mashGear.anchorMin = _mashGear.anchorMax = _mashGear.pivot = new Vector2(0.5f, 0.5f);
            _mashGear.anchoredPosition = new Vector2(0, -10);
            _mashGear.sizeDelta = new Vector2(240, 240);
            // 歯車: 歯 8 本 + 円盤 + 軸
            for (int i = 0; i < 8; i++)
            {
                var tooth = S.Image(_mashGear, "Tooth" + i, S.Cut(4), S.TealDeep, false);
                var trt = tooth.rectTransform;
                trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(0.5f, 0.5f);
                trt.sizeDelta = new Vector2(46, 236);
                trt.localRotation = Quaternion.Euler(0, 0, i * 22.5f);
                tooth.raycastTarget = false;
            }
            var disc = S.Image(_mashGear, "Disc", S.Disc(), S.Teal, false);
            var drt = disc.rectTransform;
            drt.anchorMin = drt.anchorMax = drt.pivot = new Vector2(0.5f, 0.5f);
            drt.sizeDelta = new Vector2(176, 176);
            disc.raycastTarget = false;
            var hub = S.Image(_mashGear, "Hub", S.Disc(), S.Bg, false);
            var hrt = hub.rectTransform;
            hrt.anchorMin = hrt.anchorMax = hrt.pivot = new Vector2(0.5f, 0.5f);
            hrt.sizeDelta = new Vector2(64, 64);
            hub.raycastTarget = false;
            _mashPop = L(play, "MashPop", "ガン！", 56, S.Gold, TextAlignmentOptions.Center);
            S.Place(_mashPop.rectTransform, w / 2f + 110, 10, 260, 70);
            _mashPop.raycastTarget = false;
            _mashPop.gameObject.SetActive(false);
        }

        private void BuildTiming(RectTransform play, float w)
        {
            float tw = 820;
            var track = S.Image(play, "TimingTrack", S.Cut(8), S.Cell);
            _timingTrack = track.rectTransform;
            S.Place(_timingTrack, (w - tw) / 2f, 70, tw, 64);
            var edge = S.Image(_timingTrack, "Edge", S.CutRing(8, 2), S.Line);
            S.Stretch(edge.rectTransform);
            var band = S.Image(_timingTrack, "Band", S.Cut(4), new Color(0.27f, 0.84f, 0.5f, 0.55f));
            _timingBand = band.rectTransform;
            _timingBand.anchorMin = new Vector2(0.4f, 0);
            _timingBand.anchorMax = new Vector2(0.6f, 1);
            _timingBand.offsetMin = new Vector2(0, 4);
            _timingBand.offsetMax = new Vector2(0, -4);
            var needle = S.Image(_timingTrack, "Needle", S.Cut(2), S.Text, false);
            _timingNeedle = needle.rectTransform;
            _timingNeedle.anchorMin = _timingNeedle.anchorMax = new Vector2(0, 0.5f);
            _timingNeedle.pivot = new Vector2(0.5f, 0.5f);
            _timingNeedle.sizeDelta = new Vector2(10, 96);
            var lo = L(_timingTrack, "Lo", "低", 20, S.Dim);
            S.Place(lo.rectTransform, 0, -30, 60, 26);
            var hi = L(_timingTrack, "Hi", "高", 20, S.Dim, TextAlignmentOptions.Right);
            S.Place(hi.rectTransform, tw - 60, -30, 60, 26);
            _timingNote = L(play, "TimingNote", "", 26, S.Sub, TextAlignmentOptions.Center);
            S.Place(_timingNote.rectTransform, 0, 146, w, 36);
            var stop = S.Button(play, "TimingStop", "止める！", S.ButtonKind.Primary, 32, OnTimingTap, _font);
            S.Place((RectTransform)stop.transform, (w - 320) / 2f, 196, 320, 88);
        }

        private void BuildMatch(RectTransform play, float w)
        {
            for (int i = 0; i < 6; i++)
            {
                int k = i;
                bool left = i < 3;
                var b = S.Button(play, "Match" + i, "", S.ButtonKind.Ghost, 24, () => OnMatchTap(k), _font);
                var rt = (RectTransform)b.transform;
                S.Place(rt, left ? w / 2f - 320 : w / 2f + 120, 14 + (i % 3) * 96, 200, 80);
                var fill = S.Image(rt, "Plug", S.Cut(10), Color.white, true);
                S.Stretch(fill.rectTransform, 6, 6, 6, 6);
                fill.raycastTarget = false;
                _matchFills[i] = fill;
                var mark = L(rt, "Mark", "", 30, S.Bg, TextAlignmentOptions.Center);
                S.Stretch(mark.rectTransform);
                mark.raycastTarget = false;
                _matchMarks[i] = mark;
                _matchButtons[i] = b;
            }
            var mid = L(play, "MatchMid", "― つなぐ ―", 24, S.Dim, TextAlignmentOptions.Center);
            S.Place(mid.rectTransform, w / 2f - 120, 120, 240, 40);
            mid.raycastTarget = false;
        }

        // ================= 毎フレーム =================

        private void UpdateEvents(float dt, bool playing)
        {
            if (_s == null) return;
            // 見本 (?core=2&demo。確かめ用の写真) では、確かめ用の命令 (weather / fault) が来るまで天気も障害も進めない
            if (playing && !OxygenPaused && !LineOxygen.Out(_s) && (!_demo || _eventsArmed))
            {
                var f = LineEvents.Tick(_s, dt);
                if (f != LineEventFlags.None) OnEventFlags(f);
            }
            RefreshWeatherChip();
            if (!MiniOpen) return;

            // 元が無くなった (自然に直った・天気が変わった) ら閉じる
            if (!_miniDone)
            {
                bool gone = _miniSrc == MiniSource.Fault ? !(LineEvents.HasFault(_s) && _s.FaultStage == _miniStage)
                    : LineEvents.SpanIndex(_s) != _miniSpan || LineEvents.Weather(_s) == LineWeather.Clear;
                if (gone || EscapeOpen || ShopOpen || UfoTradeOpen || LineOxygen.Out(_s)) { CloseMini(false); return; }
                _miniLeft -= Time.deltaTime;
                float frac = Mathf.Clamp01(_miniLeft / (float)LineEvents.MiniSeconds);
                _miniTimeFill.anchorMax = new Vector2(frac, 1);
                _miniTime.text = $"<size=60%><color=#9BB6B4>残り</color></size> {Mathf.Max(0, _miniLeft):0.0}<size=60%>秒</size>";
                AnimateMiniGame(dt);
                if (_miniLeft <= 0) FinishMini(false);
            }
            else if (_miniSrc == MiniSource.Fault && !_miniWon)
            {
                if (!LineEvents.HasFault(_s)) { CloseMini(false); return; }
                _miniResNote.text = $"自然に直るまで {ShopClock(_s.FaultLeft)}";
            }
            else if (_miniSrc == MiniSource.Weather && !_miniWon)
            {
                if (LineEvents.SpanIndex(_s) != _miniSpan) { CloseMini(false); return; }
                _miniResNote.text = $"天気が変わるまで {ShopClock(LineEvents.WeatherSecondsLeft(_s))}";
            }
        }

        private void OnEventFlags(LineEventFlags f)
        {
            if ((f & LineEventFlags.WeatherChanged) != 0)
            {
                var w = LineEvents.Weather(_s);
                if (w != LineWeather.Clear)
                {
                    Sound(Sfx.Countdown);
                    ShowToast($"{LineEvents.WeatherName(w)}が来た", $"{LineEvents.WeatherEffect(w)}。天気の札をタップして対処できる", null, S.SlowRed, 3f);
                }
                else Say("天気が晴れた。元の速さに戻った");
            }
            if ((f & LineEventFlags.FaultStarted) != 0)
            {
                Sound(Sfx.Fail);
                ShowToast($"▲ 障害：{StageName(_s.FaultStage)}の設備", $"{LineEvents.FaultName(_s.FaultKind)}で速さ −50%。工程の「直す」をタップ", null, S.SlowRed, 3f);
            }
            if ((f & LineEventFlags.FaultRecovered) != 0) Say("障害が自然に直った。元の速さに戻った");
            Save();
            Refresh();
        }

        private void RefreshWeatherChip()
        {
            if (_wxChip == null) return;
            var w = LineEvents.Weather(_s);
            string text;
            if (w == LineWeather.Clear)
                text = LineEvents.WeatherClearedNow(_s) ? "晴れ\n<size=72%><color=#46D6C8>対処ずみ</color></size>" : "晴れ";
            else
                text = $"<color=#FF8F84>▼</color> {LineEvents.WeatherName(w)} <size=80%><color=#9BB6B4>{ShopClock(LineEvents.WeatherSecondsLeft(_s))}</color></size>\n<size=72%><color=#FF8F84>{LineEvents.WeatherEffect(w).Replace(" ", "")}</color></size>";
            if (text == _wxChipText) return;
            _wxChipText = text;
            _wxChipLabel.text = text;
            _wxChipEdge.color = w == LineWeather.Clear ? S.Line : S.SlowRed;
            _wxChipEdge.sprite = S.CutRing(10, w == LineWeather.Clear ? 2 : 3);
        }

        /// <summary>工程の枠に天気・障害を出す (RefreshBlock の最後から)。</summary>
        private void RefreshEventTag(BlockView v)
        {
            if (v.FaultTag == null) return;
            bool fault = LineEvents.HasFault(_s) && _s.FaultStage == v.Id;
            if (v.FaultTag.gameObject.activeSelf != fault) v.FaultTag.gameObject.SetActive(fault);
            if (fault)
            {
                v.PillFill.gameObject.SetActive(false);
                v.Edge.color = S.SlowRed;
            }
            double wm = LineEvents.WeatherMultiplier(_s, v.Id);
            if (wm < 1 - 1e-9)
            {
                string name = v.Compact ? "" : " " + LineEvents.WeatherName(LineEvents.Weather(_s));
                v.Rate.text += $"<size=42%><color=#FF8F84>  ▼−{(1 - wm) * 100:0}%{name}</color></size>";
            }
        }

        // ================= 開く・閉じる =================

        private void OnWeatherChip()
        {
            var w = LineEvents.Weather(_s);
            if (w == LineWeather.Clear)
            {
                Sound(Sfx.Click);
                Say(LineEvents.WeatherClearedNow(_s) ? "この天気はもう片付けた。次の天気までそのまま" : "いまは晴れ。悪い天気のときにこの札をタップすると対処できる");
                return;
            }
            OpenMini(MiniSource.Weather, LineEvents.MiniOf(w), null);
        }

        private void OpenFaultMini(string stage)
        {
            if (!LineEvents.HasFault(_s) || _s.FaultStage != stage) return;
            OpenMini(MiniSource.Fault, LineEvents.MiniOf(_s.FaultKind), stage);
        }

        private void OpenMini(MiniSource src, LineMiniKind kind, string stage)
        {
            if (_miniPanel == null || EscapeOpen || ShopOpen || UfoTradeOpen || LineOxygen.Out(_s)) return;
            Sound(Sfx.Click);
            ClearSelectionQuiet();
            _miniSrc = src;
            _miniKind = kind;
            _miniStage = stage;
            _miniSpan = LineEvents.SpanIndex(_s);
            var w = LineEvents.Weather(_s);
            _miniKicker.text = src == MiniSource.Fault ? "障害" : "天気";
            _miniTitle.text = src == MiniSource.Fault
                ? $"{StageName(stage)}の設備：<color=#FF8F84>{LineEvents.FaultName(_s.FaultKind)}</color>"
                : $"<color=#FF8F84>{LineEvents.WeatherName(w)}</color>  <size=60%><color=#9BB6B4>{LineEvents.WeatherEffect(w)}</color></size>";
            string task = src == MiniSource.Fault ? LineEvents.FaultTask(_s.FaultKind) : LineEvents.WeatherTask(w);
            _miniTask.text = $"{task} ― " + kind switch
            {
                LineMiniKind.Mash => "歯車を5回タップ",
                LineMiniKind.Timing => "針が緑の帯に来たら「止める！」",
                _ => "同じ色どうしを順にタップ",
            };
            // 直したあとの速さ (写しで試す)
            var r = LineAnalysis.Report(_s);
            var copy = _s.Clone();
            if (src == MiniSource.Fault) LineEvents.FixFault(copy); else LineEvents.ClearWeather(copy);
            var r2 = LineAnalysis.Report(copy);
            if (src == MiniSource.Fault)
            {
                _miniBefore = StageCapacityPerMin(r, stage);
                _miniAfter = StageCapacityPerMin(r2, stage);
                _miniRate.text = $"{StageName(stage)}  {Num(_miniBefore)} → <color=#46D6C8>{Num(_miniAfter)}</color> /分\n<size=85%>直すと元の速さ。直さなくても {ShopClock(_s.FaultLeft)} で自然に直る</size>";
            }
            else
            {
                _miniBefore = r.LineProductsPerMin;
                _miniAfter = r2.LineProductsPerMin;
                _miniRate.text = $"ライン全体  {Num(_miniBefore)} → <color=#46D6C8>{Num(_miniAfter)}</color> /分\n<size=85%>うまくいくと、この天気はすぐ晴れる (あと {ShopClock(LineEvents.WeatherSecondsLeft(_s))} で変わる)</size>";
            }
            StartMiniRound();
            _miniPanel.SetActive(true);
            _miniPanel.transform.SetAsLastSibling();
        }

        private static double StageCapacityPerMin(LineReport r, string stage)
        {
            foreach (var sr in r.Stages) if (sr.Id == stage) return sr.CapacityPerMin;
            return 0;
        }

        private void StartMiniRound()
        {
            _miniDone = _miniWon = false;
            _miniLeft = (float)LineEvents.MiniSeconds;
            _miniHits = 0;
            _miniResult.SetActive(false);
            _miniLater.gameObject.SetActive(true);
            _miniTimeFill.anchorMax = Vector2.one;
            _mashGear.gameObject.SetActive(_miniKind == LineMiniKind.Mash);
            _mashPop.gameObject.SetActive(false);
            bool timing = _miniKind == LineMiniKind.Timing;
            _timingTrack.parent.Find("TimingStop").gameObject.SetActive(timing);
            _timingTrack.gameObject.SetActive(timing);
            _timingNote.gameObject.SetActive(timing);
            bool match = _miniKind == LineMiniKind.Match;
            _miniPlay.Find("MatchMid").gameObject.SetActive(match);
            foreach (var b in _matchButtons) b.gameObject.SetActive(match);
            switch (_miniKind)
            {
                case LineMiniKind.Mash:
                    _miniNeed = 5;
                    _mashGear.localRotation = Quaternion.identity;
                    break;
                case LineMiniKind.Timing:
                    _miniNeed = 1;
                    float width = 0.18f;
                    _bandLo = UnityEngine.Random.Range(0.15f, 0.85f - width);
                    _bandHi = _bandLo + width;
                    _timingBand.anchorMin = new Vector2(_bandLo, 0);
                    _timingBand.anchorMax = new Vector2(_bandHi, 1);
                    _timingPhase = UnityEngine.Random.Range(0f, 1f);
                    _timingNote.text = "<color=#9BB6B4>温度</color> 不安定";
                    break;
                default:
                    _miniNeed = 3;
                    int[] left = { 0, 1, 2 }, right = { 0, 1, 2 };
                    Shuffle(left);
                    Shuffle(right);
                    for (int i = 0; i < 6; i++)
                    {
                        _matchColor[i] = i < 3 ? left[i] : right[i - 3];
                        _matchDone[i] = false;
                    }
                    _matchPick = -1;
                    RefreshMatch();
                    break;
            }
            RefreshMiniProgress();
        }

        private static void Shuffle(int[] a)
        {
            for (int i = a.Length - 1; i > 0; i--)
            {
                int j = UnityEngine.Random.Range(0, i + 1);
                (a[i], a[j]) = (a[j], a[i]);
            }
        }

        private void RefreshMiniProgress()
        {
            _miniProgress.text = _miniKind switch
            {
                LineMiniKind.Mash => $"<color=#9BB6B4>叩いた</color> {_miniHits}/{_miniNeed}",
                LineMiniKind.Timing => "",
                _ => $"<color=#9BB6B4>進み</color> {_miniHits}/{_miniNeed}",
            };
        }

        private void AnimateMiniGame(float dt)
        {
            if (_miniKind == LineMiniKind.Mash)
            {
                _mashShake = Mathf.Max(0, _mashShake - dt * 5f);
                float a = Mathf.Sin(Time.unscaledTime * 60f) * 8f * _mashShake;
                _mashGear.localRotation = Quaternion.Euler(0, 0, _miniHits * 22.5f * 0.5f + a);
                if (_mashPop.gameObject.activeSelf && Time.unscaledTime > _mashPopUntil) _mashPop.gameObject.SetActive(false);
            }
            else if (_miniKind == LineMiniKind.Timing)
            {
                _timingPhase += dt / 1.5f; // 1.5秒で端から端へ
                float x = Mathf.PingPong(_timingPhase, 1f);
                _timingNeedle.anchorMin = _timingNeedle.anchorMax = new Vector2(x, 0.5f);
                _timingNeedle.anchoredPosition = Vector2.zero;
            }
        }

        private float NeedleX => Mathf.PingPong(_timingPhase, 1f);

        private void FinishMini(bool won)
        {
            if (_miniDone) return;
            _miniDone = true;
            _miniWon = won;
            _miniLater.gameObject.SetActive(false);
            _miniResult.SetActive(true);
            if (won)
            {
                Sound(Sfx.Fanfare);
                if (_miniSrc == MiniSource.Fault)
                {
                    LineEvents.FixFault(_s);
                    _miniResTitle.text = "修理完了！";
                    _miniResBody.text = $"{StageName(_miniStage)}は元の速さに戻った\n{Num(_miniBefore)} → <color=#46D6C8>{Num(_miniAfter)}</color> /分";
                }
                else
                {
                    var w = LineEvents.ScheduledWeather(_s);
                    LineEvents.ClearWeather(_s);
                    _miniResTitle.text = "対処できた！";
                    _miniResBody.text = $"{LineEvents.WeatherName(w)}はおさまった。次の天気まで晴れ\nライン全体 {Num(_miniBefore)} → <color=#46D6C8>{Num(_miniAfter)}</color> /分";
                }
                _miniResTitle.color = S.Teal;
                _miniResNote.text = "";
                _miniRetry.gameObject.SetActive(false);
                ((RectTransform)_miniResClose.transform).anchoredPosition = new Vector2(((MgW - 72) - 320) / 2f, -246);
                Save();
                Refresh();
            }
            else
            {
                Sound(Sfx.Fail);
                _miniResTitle.text = "うまく直せなかった";
                _miniResTitle.color = S.SlowRed;
                _miniResBody.text = _miniSrc == MiniSource.Fault ? "障害は続く（−50%）。すぐにもう一度直せる" : "天気はそのまま。すぐにもう一度やれる";
                _miniRetry.gameObject.SetActive(true);
                S.SetLabel(_miniRetry, _miniSrc == MiniSource.Fault ? "もう一度直す" : "もう一度");
                ((RectTransform)_miniResClose.transform).anchoredPosition = new Vector2((MgW - 72) / 2f + 10, -246);
                _miniResNote.text = _miniSrc == MiniSource.Fault ? $"自然に直るまで {ShopClock(_s.FaultLeft)}"
                    : $"天気が変わるまで {ShopClock(LineEvents.WeatherSecondsLeft(_s))}";
            }
        }

        private void CloseMini(bool sound)
        {
            if (_miniPanel == null || !_miniPanel.activeSelf) return;
            if (sound) Sound(Sfx.Click);
            _miniPanel.SetActive(false);
            _miniSrc = MiniSource.None;
            Refresh();
        }

        private void OnMiniRetry()
        {
            Sound(Sfx.Click);
            StartMiniRound();
        }

        // ================= 遊ぶ =================

        private void OnMashTap()
        {
            if (_miniDone || _miniKind != LineMiniKind.Mash) return;
            _miniHits++;
            _mashShake = 1f;
            Sound(Sfx.Tap);
            _mashPop.text = _miniSrc == MiniSource.Weather ? "バサッ！" : "ガン！";
            _mashPop.gameObject.SetActive(true);
            _mashPopUntil = Time.unscaledTime + 0.35f;
            RefreshMiniProgress();
            if (_miniHits >= _miniNeed) FinishMini(true);
        }

        private void OnTimingTap()
        {
            if (_miniDone || _miniKind != LineMiniKind.Timing) return;
            float x = NeedleX;
            if (x >= _bandLo && x <= _bandHi)
            {
                _miniHits = 1;
                _timingNote.text = "<color=#9BB6B4>温度</color> <color=#46D6C8>ちょうどいい</color>";
                FinishMini(true);
            }
            else
            {
                Sound(Sfx.Fail);
                _timingNote.text = x < _bandLo ? "<color=#FF8F84>低すぎる</color>  もう一度" : "<color=#FF8F84>高すぎる</color>  もう一度";
            }
        }

        private void OnMatchTap(int i)
        {
            if (_miniDone || _miniKind != LineMiniKind.Match || _matchDone[i]) return;
            if (_matchPick < 0 || (_matchPick < 3) == (i < 3))
            {
                _matchPick = i; // 1つ目 (同じ側をもう一度なら選び直し)
                Sound(Sfx.Click);
            }
            else if (_matchColor[_matchPick] == _matchColor[i])
            {
                _matchDone[_matchPick] = _matchDone[i] = true;
                _matchPick = -1;
                _miniHits++;
                Sound(Sfx.Place);
                if (_miniHits >= _miniNeed) { RefreshMatch(); RefreshMiniProgress(); FinishMini(true); return; }
            }
            else
            {
                _matchPick = -1;
                Sound(Sfx.Fail);
            }
            RefreshMatch();
            RefreshMiniProgress();
        }

        private void RefreshMatch()
        {
            for (int i = 0; i < 6; i++)
            {
                var c = MatchColors[_matchColor[i]];
                _matchFills[i].color = _matchDone[i] ? new Color(c.r, c.g, c.b, 0.35f) : c;
                _matchMarks[i].text = _matchDone[i] ? "OK" : i == _matchPick ? "●" : "";
                _matchFills[i].transform.localScale = i == _matchPick ? new Vector3(1.08f, 1.08f, 1) : Vector3.one;
            }
        }

        // ================= 確かめ用 =================

        /// <summary>
        /// weather:bad (次の悪い天気まで酸素を進める。ショップ・UFO は飛ばす) / weather:clear (今の天気を片付ける) /
        /// weather:open (札をタップ)。
        /// </summary>
        private void ProbeWeather(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            _eventsArmed = true;
            if (a == "bad")
            {
                var spans = LineEvents.Schedule(_s);
                int now = LineEvents.SpanIndex(_s, spans);
                for (int i = Math.Max(0, now); i < spans.Count; i++)
                {
                    if (spans[i].Weather == LineWeather.Clear || (i == now && LineEvents.Weather(_s) != LineWeather.Clear)) continue;
                    _s.OxygenLeft = Math.Min(_s.OxygenLeft, spans[i].Start - 0.5);
                    break;
                }
                _s.ShopVisits = Math.Max(_s.ShopVisits, LineStore.ShopsDue(_s));
                if (_s.UfoState == LineUfoState.Waiting) _s.UfoAt = -1;
                if (_s.FaultNextAt > _s.OxygenLeft) _s.FaultNextAt = Math.Max(1, _s.OxygenLeft - 120);
                var f = LineEvents.Tick(_s, 0);
                if (f != LineEventFlags.None) OnEventFlags(f);
            }
            else if (a == "clear") { LineEvents.ClearWeather(_s); Refresh(); }
            else if (a == "open") OnWeatherChip();
        }

        /// <summary>fault:start:工程:種類(1-3) / fault:open / fault:fix。</summary>
        private void ProbeFault(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            _eventsArmed = true;
            if (a == "start" && p.Length > 3 && _s.Layout.Get(p[2]) != null && int.TryParse(p[3], out int k) && k >= 1 && k <= 3)
            {
                LineEvents.StartFault(_s, p[2], (LineFaultKind)k);
                OnEventFlags(LineEventFlags.FaultStarted);
            }
            else if (a == "open" && LineEvents.HasFault(_s)) OpenFaultMini(_s.FaultStage);
            else if (a == "fix") { LineEvents.FixFault(_s); Refresh(); }
        }

        /// <summary>mini:win / mini:fail / mini:tap (いまのゲームを1手) / mini:retry / mini:close / mini:time:秒。</summary>
        private void ProbeMini(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (!MiniOpen) return;
            if (a == "win") FinishMini(true);
            else if (a == "fail") FinishMini(false);
            else if (a == "retry") OnMiniRetry();
            else if (a == "close") CloseMini(false);
            else if (a == "time" && p.Length > 2 && float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float t)) _miniLeft = t;
            else if (a == "tap")
            {
                if (_miniKind == LineMiniKind.Mash) OnMashTap();
                else if (_miniKind == LineMiniKind.Timing) OnTimingTap();
                else
                {
                    // まだの左の1つと、同じ色の右をつなぐ
                    for (int i = 0; i < 3; i++)
                    {
                        if (_matchDone[i]) continue;
                        for (int j = 3; j < 6; j++)
                            if (!_matchDone[j] && _matchColor[j] == _matchColor[i]) { _matchPick = -1; OnMatchTap(i); OnMatchTap(j); return; }
                    }
                }
            }
            else if (a == "pick" && p.Length > 2 && int.TryParse(p[2], out int idx) && idx >= 0 && idx < 6) OnMatchTap(idx);
        }

        private void AppendEventsJson(StringBuilder sb)
        {
            if (_s == null) return;
            var w = LineEvents.Weather(_s);
            sb.Append(",\"weather\":{\"now\":\"").Append(w.ToString()).Append('"')
              .Append(",\"scheduled\":\"").Append(LineEvents.ScheduledWeather(_s).ToString()).Append('"')
              .Append(",\"cleared\":").Append(LineEvents.WeatherClearedNow(_s) ? "true" : "false")
              .Append(",\"left\":").Append(LineEvents.WeatherSecondsLeft(_s).ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"span\":").Append(LineEvents.SpanIndex(_s)).Append('}');
            sb.Append(",\"fault\":{\"stage\":\"").Append(_s.FaultStage ?? "").Append('"')
              .Append(",\"kind\":\"").Append(_s.FaultKind.ToString()).Append('"')
              .Append(",\"left\":").Append(_s.FaultLeft.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"nextAt\":").Append(_s.FaultNextAt.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"count\":").Append(_s.FaultCount).Append('}');
            sb.Append(",\"mini\":{\"open\":").Append(MiniOpen ? "true" : "false")
              .Append(",\"source\":\"").Append(_miniSrc.ToString()).Append('"')
              .Append(",\"kind\":\"").Append(_miniKind.ToString()).Append('"')
              .Append(",\"hits\":").Append(_miniHits)
              .Append(",\"done\":").Append(_miniDone ? "true" : "false")
              .Append(",\"won\":").Append(_miniWon ? "true" : "false").Append('}');
        }
    }
}

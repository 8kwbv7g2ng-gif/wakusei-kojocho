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
    /// - 天気: ヘッダーの札に今の天気・効き目・変わるまでの時間。効いている工程は速さの横に「▼−40% 砂嵐」
    /// - 障害: 工程の枠の下に「▲ 障害 −50% あと 0:32」。時間がたてば自然に直る
    /// - 対処のミニゲームは入れない (2026-12-12 の指示)。どちらも時間で自然になくなる
    /// </summary>
    public sealed partial class LineGame
    {
        private Image _wxChipEdge;
        private TextMeshProUGUI _wxChipLabel;
        private string _wxChipText = "";
        /// <summary>見本 (?core=2&amp;demo) で、確かめ用の命令 (weather / fault) が来たか。</summary>
        private bool _eventsArmed;

        // ================= 作る =================

        /// <summary>ヘッダーの天気の札 (惑星名とショップの札の間。見るだけ)。</summary>
        private void BuildWeatherChip(Transform header)
        {
            var chip = S.Image(header, "WeatherChip", S.Cut(10), S.Cell);
            S.Place(chip.rectTransform, 284, 8, 150, 56); // 右は速さの段位の札 (Issue #129)
            _wxChipEdge = S.Image(chip.transform, "WxEdge", S.CutRing(10, 2), S.Line);
            S.Stretch(_wxChipEdge.rectTransform);
            _wxChipEdge.raycastTarget = false;
            _wxChipLabel = L(chip.transform, "WxLabel", "", 22, S.Text, TextAlignmentOptions.Center);
            S.Stretch(_wxChipLabel.rectTransform, 6, 2, 6, 2);
            _wxChipLabel.lineSpacing = -18;
            S.Fit(_wxChipLabel, 12);
            _wxChipLabel.raycastTarget = false;
        }

        /// <summary>工程の枠の下の障害の札 (障害のときだけ。下の札と同じ場所。見るだけ)。</summary>
        private void BuildFaultTag(BlockView v, float pillH)
        {
            var tag = S.Image(v.Fill.transform, "Fault-" + v.Id, S.Cut(6), S.SlowFill);
            var rt = tag.rectTransform;
            rt.anchorMin = new Vector2(0, 0);
            rt.anchorMax = new Vector2(1, 0);
            rt.pivot = new Vector2(0.5f, 0);
            rt.offsetMin = new Vector2(12, 8);
            rt.offsetMax = new Vector2(-12, 8 + pillH);
            tag.raycastTarget = false;
            var edge = S.Image(rt, "FaultEdge", S.CutRing(6, 2), S.SlowRed);
            S.Stretch(edge.rectTransform);
            edge.raycastTarget = false;
            v.FaultText = L(rt, "FaultLabel", "", v.Compact ? 16 : 20, S.SlowRed, TextAlignmentOptions.Center);
            S.Stretch(v.FaultText.rectTransform, 4, 0, 4, 0);
            S.Fit(v.FaultText, 11);
            v.FaultText.raycastTarget = false;
            v.FaultTag = tag.gameObject;
            v.FaultTag.SetActive(false);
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
        }

        private void OnEventFlags(LineEventFlags f)
        {
            if ((f & LineEventFlags.WeatherChanged) != 0)
            {
                var w = LineEvents.Weather(_s);
                if (w != LineWeather.Clear)
                {
                    Sound(Sfx.Countdown);
                    ShowToast($"{LineEvents.WeatherName(w)}が来た", $"{LineEvents.WeatherEffect(w)}。しばらくすると晴れる", null, S.SlowRed, 3f);
                }
                else Say("天気が晴れた。元の速さに戻った");
            }
            if ((f & LineEventFlags.FaultStarted) != 0)
            {
                Sound(Sfx.Fail);
                ShowToast($"▲ 障害：{StageName(_s.FaultStage)}の設備",
                    $"{LineEvents.FaultName(_s.FaultKind)}で速さ −50%。{LineEvents.FaultNaturalSeconds:0}秒ほどで自然に直る", null, S.SlowRed, 3f);
            }
            if ((f & LineEventFlags.FaultRecovered) != 0) Say("障害が自然に直った。元の速さに戻った");
            Save();
            Refresh();
        }

        private void RefreshWeatherChip()
        {
            if (_wxChipLabel == null) return;
            var w = LineEvents.Weather(_s);
            string text = w == LineWeather.Clear ? "晴れ"
                : $"<color=#FF8F84>▼</color> {LineEvents.WeatherName(w)} <size=80%><color=#9BB6B4>{ShopClock(LineEvents.WeatherSecondsLeft(_s))}</color></size>\n<size=72%><color=#FF8F84>{LineEvents.WeatherEffect(w).Replace(" ", "")}</color></size>";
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
            if (v.FaultTag.activeSelf != fault) v.FaultTag.SetActive(fault);
            if (fault)
            {
                v.PillFill.gameObject.SetActive(false);
                v.Edge.color = S.SlowRed;
                string left = ShopClock(Math.Max(0, _s.FaultLeft));
                v.FaultText.text = v.Compact ? $"▲ 障害 −50%  {left}" : $"▲ 障害 −50%  <color=#9BB6B4>あと</color> {left}";
            }
            double wm = LineEvents.WeatherMultiplier(_s, v.Id);
            if (wm < 1 - 1e-9)
            {
                string name = v.Compact ? "" : " " + LineEvents.WeatherName(LineEvents.Weather(_s));
                v.Rate.text += $"<size=42%><color=#FF8F84>  ▼−{(1 - wm) * 100:0}%{name}</color></size>";
            }
        }

        // ================= 確かめ用 =================

        /// <summary>weather:bad (次の悪い天気まで酸素を進める。ショップ・UFO・障害は飛ばす)。</summary>
        private void ProbeWeather(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            _eventsArmed = true;
            if (a != "bad") return;
            var spans = LineEvents.Schedule(_s);
            int now = LineEvents.SpanIndex(_s, spans);
            for (int i = Math.Max(0, now); i < spans.Count; i++)
            {
                if (spans[i].Weather == LineWeather.Clear || i == now) continue;
                _s.OxygenLeft = Math.Min(_s.OxygenLeft, spans[i].Start - 0.5);
                break;
            }
            _s.ShopVisits = Math.Max(_s.ShopVisits, LineStore.ShopsDue(_s));
            if (_s.UfoState == LineUfoState.Waiting) _s.UfoAt = -1;
            if (_s.FaultNextAt > _s.OxygenLeft) _s.FaultNextAt = Math.Max(1, _s.OxygenLeft - 120);
            var f = LineEvents.Tick(_s, 0);
            if (f != LineEventFlags.None) OnEventFlags(f);
        }

        /// <summary>fault:start:工程:種類(1-3) / fault:left:秒 / fault:end (自然に直ったのと同じ)。</summary>
        private void ProbeFault(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            _eventsArmed = true;
            if (a == "start" && p.Length > 3 && _s.Layout.Get(p[2]) != null && int.TryParse(p[3], out int k) && k >= 1 && k <= 3)
            {
                LineEvents.StartFault(_s, p[2], (LineFaultKind)k);
                OnEventFlags(LineEventFlags.FaultStarted);
            }
            else if (a == "left" && p.Length > 2 && LineEvents.HasFault(_s)
                     && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
            {
                _s.FaultLeft = Math.Max(0.01, sec);
                Refresh();
            }
            else if (a == "end" && LineEvents.EndFault(_s)) OnEventFlags(LineEventFlags.FaultRecovered);
        }

        private void AppendEventsJson(StringBuilder sb)
        {
            if (_s == null) return;
            var w = LineEvents.Weather(_s);
            sb.Append(",\"weather\":{\"now\":\"").Append(w.ToString()).Append('"')
              .Append(",\"left\":").Append(LineEvents.WeatherSecondsLeft(_s).ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"span\":").Append(LineEvents.SpanIndex(_s)).Append('}');
            sb.Append(",\"fault\":{\"stage\":\"").Append(_s.FaultStage ?? "").Append('"')
              .Append(",\"kind\":\"").Append(_s.FaultKind.ToString()).Append('"')
              .Append(",\"left\":").Append(_s.FaultLeft.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"nextAt\":").Append(_s.FaultNextAt.ToString("0.##", CultureInfo.InvariantCulture))
              .Append(",\"count\":").Append(_s.FaultCount).Append('}');
        }
    }
}

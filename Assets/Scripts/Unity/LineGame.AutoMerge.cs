using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 自動マージの入／切のボタン (Issue #198)。最初から入っていて、押すと切れる (もう一度で入る)。
    /// 決まりは Core の <see cref="LineProtocols.AutoMergeAll"/>:
    /// 同じ Lv の2台がそろうと全部の工程で自動でマージする。レア設備は手動に任せる (着陸プロトコル「自動マージ」を持っているときだけレアも対象)。
    /// 入のあいだも手動でマージできる。入／切はセーブに入り、惑星をまたいで残る (LineState.AutoMergeOff)。
    /// ボタンは「残り酸素」の箱の倍速ボタンの下と、畳んだ右の帯の倍速ボタンの上。
    /// </summary>
    public sealed partial class LineGame
    {
        private Button _autoBtn, _autoRailBtn;

        /// <summary>「残り酸素」の箱の倍速ボタンの下に置く (BuildOxygenBlock から)。</summary>
        private void BuildAutoMergeButton(RectTransform box)
        {
            _autoBtn = S.Button(box, "AutoMerge", "", S.ButtonKind.Normal, 20, ToggleAutoMerge, _font);
            S.Place((RectTransform)_autoBtn.transform, BoxPad, 116, 112, 44);
        }

        /// <summary>畳んだ右の帯の、倍速ボタンの上に置く (BuildRails から)。</summary>
        private void BuildAutoMergeRailButton(RectTransform rail)
        {
            _autoRailBtn = S.Button(rail, "AutoMerge", "", S.ButtonKind.Normal, 18, ToggleAutoMerge, _font);
            var rt = (RectTransform)_autoRailBtn.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(0, 112);
            rt.sizeDelta = new Vector2(RailW - 8, 44);
        }

        private void ToggleAutoMerge()
        {
            if (_s == null) return;
            _s.AutoMergeOff = !_s.AutoMergeOff;
            Sound(Sfx.Click);
            if (_s.AutoMergeOff) Say("自動マージを切った。マージは手で");
            else
            {
                Say("自動マージを入れた。同じ Lv が2台そろうと自動でマージする (レアは手動)");
                if (LineProtocols.AutoMergeAll(_s) > 0) Sound(Sfx.Boost); // 入れた時点でそろっている分はすぐ
            }
            if (!_demo) Save();
            Refresh();
        }

        /// <summary>ボタンの文字 (Refresh から)。</summary>
        private void RefreshAutoMerge()
        {
            if (_s == null) return;
            bool on = !_s.AutoMergeOff;
            string state = on ? "<color=#46D6C8>入</color>" : "切";
            if (_autoBtn != null) S.SetLabel(_autoBtn, "<size=70%>自動マージ</size> " + state);
            if (_autoRailBtn != null) S.SetLabel(_autoRailBtn, "<size=70%>自動</size>\n" + state);
        }
    }
}

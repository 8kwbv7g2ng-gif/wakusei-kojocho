using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 倍速のボタン (×1 → ×2 → ×4 → ×8 → ×1。Issue #191: 最初から使える。変更前は ×2 だけで、1回遊び終えたら解放)。
    /// 決まりは Core の <see cref="LineSpeed"/>。
    ///
    /// - ボタンは「残り酸素」の箱の左 (倍速のあいだは酸素も一緒に速く減るので、酸素の隣に置く)。
    ///   右の欄を畳んでいるときは、畳んだ帯の下に小さく。
    /// - 倍速のあいだは LineGame.Update がゲームの時間を N 倍で進める (工場・酸素・ショップまでの時間・天気と障害・特殊イベント)。
    ///   ミニゲーム・カウントダウン・演出はふつうの速さ。
    /// - 選んだ倍率は端末に覚える (PlayerPrefs。セーブには入れない)。前の版の「倍速 ON」(wk_core2_speed = 1) は ×2 として読む。
    /// </summary>
    public sealed partial class LineGame
    {
        private const string SpeedPref = "wk_core2_speed"; // 前の版: 0 / 1 (×2)
        private const string SpeedXPref = "wk_core2_speed_x"; // 1・2・4・8 (Issue #191)

        private int _speedWant = 1;
        private bool _speedLoaded;
        private Button _speedBtn, _speedRailBtn;

        /// <summary>いまの倍率 (1・2・4・8)。</summary>
        private int GameSpeed
        {
            get
            {
                LoadSpeed();
                return _demo && !_speedProbe ? 1 : LineSpeed.Factor(_s, _speedWant);
            }
        }

        private void LoadSpeed()
        {
            if (_speedLoaded) return;
            _speedLoaded = true;
            int old = PlayerPrefs.GetInt(SpeedPref, 0) == 1 ? LineSpeed.Fast : 1;
            _speedWant = LineSpeed.Clamp(PlayerPrefs.GetInt(SpeedXPref, old));
        }

        private bool _speedProbe; // 見本 (?core=2&demo) では、確かめ用の命令 (speed) が来るまで ×1

        /// <summary>「残り酸素」の箱の左に置く (BuildOxygenBlock から)。</summary>
        private void BuildSpeedButton(RectTransform box)
        {
            _speedBtn = S.Button(box, "Speed", "", S.ButtonKind.Normal, 26, ToggleSpeed, _font);
            S.Place((RectTransform)_speedBtn.transform, BoxPad, 64, 112, 48); // (変更前 y 68・高さ 56。下に自動マージのボタンを置いた)
        }

        /// <summary>畳んだ右の帯の下に置く (BuildRails から)。</summary>
        private void BuildSpeedRailButton(RectTransform rail)
        {
            _speedRailBtn = S.Button(rail, "Speed", "", S.ButtonKind.Normal, 22, ToggleSpeed, _font);
            var rt = (RectTransform)_speedRailBtn.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(0, 54);
            rt.sizeDelta = new Vector2(RailW - 8, 52);
        }

        /// <summary>押すたびに ×1 → ×2 → ×4 → ×8 → ×1。</summary>
        private void ToggleSpeed() => SetSpeed(LineSpeed.Next(GameSpeed), true);

        private void SetSpeed(int x, bool tell)
        {
            LoadSpeed();
            _speedWant = LineSpeed.Clamp(x);
            PlayerPrefs.SetInt(SpeedXPref, _speedWant);
            PlayerPrefs.SetInt(SpeedPref, _speedWant > 1 ? 1 : 0); // 前の版に戻しても倍速の ON/OFF は合うように
            PlayerPrefs.Save();
            if (tell)
            {
                Sound(Sfx.Click);
                Say(_speedWant > 1 ? $"倍速 ×{_speedWant}: 工場も酸素も {_speedWant} 倍の速さで進む" : "ふつうの速さに戻した");
            }
            RefreshSpeed();
        }

        /// <summary>ボタンの文字 (Refresh から)。</summary>
        private void RefreshSpeed()
        {
            if (_s == null) return;
            int x = GameSpeed;
            string col = x >= LineSpeed.Max ? "#FF5D5D" : "#FF8A3D"; // ×8 は酸素がとても速く減るので赤で知らせる
            if (_speedBtn != null)
                S.SetLabel(_speedBtn, x > 1 ? $"<size=70%>倍速</size> <color={col}>×{x}</color>" : "<size=70%>倍速</size> ×1");
            if (_speedRailBtn != null)
                S.SetLabel(_speedRailBtn, x > 1 ? $"<color={col}>×{x}</color>" : "×1");
        }
    }
}

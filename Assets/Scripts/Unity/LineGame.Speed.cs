using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 倍速 (×2) のボタン。決まりは Core の <see cref="LineSpeed"/>: 1回遊び終えたら (脱出・酸素切れでやり直し) 使える。
    ///
    /// - ボタンは「残り酸素」の箱の左 (倍速のあいだは酸素も一緒に速く減るので、酸素の隣に置く)。
    ///   右の欄を畳んでいるときは、畳んだ帯の下に小さく。解放前は出さない。
    /// - 倍速のあいだは LineGame.Update がゲームの時間を2倍で進める (工場・酸素・ショップまでの時間・天気と障害・特殊イベント)。
    ///   ミニゲーム・カウントダウン・演出はふつうの速さ。
    /// - 押した状態は端末に覚える (PlayerPrefs。セーブには入れない)。解放前のスロットでは ×1。
    /// </summary>
    public sealed partial class LineGame
    {
        private const string SpeedPref = "wk_core2_speed";

        private bool _speedWant;
        private bool _speedLoaded;
        private const string SpeedToldPref = "wk_core2_speed_told"; // 解放を知らせた (端末で一度だけ)
        private Button _speedBtn, _speedRailBtn;

        /// <summary>いまの倍率 (1 か 2)。</summary>
        private int GameSpeed
        {
            get
            {
                if (!_speedLoaded) { _speedLoaded = true; _speedWant = PlayerPrefs.GetInt(SpeedPref, 0) == 1; }
                return _demo && !_speedProbe ? 1 : LineSpeed.Factor(_s, _speedWant);
            }
        }

        private bool _speedProbe; // 見本 (?core=2&demo) では、確かめ用の命令 (speed) が来るまで ×1

        /// <summary>「残り酸素」の箱の左に置く (BuildOxygenBlock から)。</summary>
        private void BuildSpeedButton(RectTransform box)
        {
            _speedBtn = S.Button(box, "Speed", "", S.ButtonKind.Normal, 26, ToggleSpeed, _font);
            S.Place((RectTransform)_speedBtn.transform, BoxPad, 68, 112, 56);
            _speedBtn.gameObject.SetActive(false);
        }

        /// <summary>畳んだ右の帯の下に置く (BuildRails から)。</summary>
        private void BuildSpeedRailButton(RectTransform rail)
        {
            _speedRailBtn = S.Button(rail, "Speed", "", S.ButtonKind.Normal, 22, ToggleSpeed, _font);
            var rt = (RectTransform)_speedRailBtn.transform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = new Vector2(0, 54);
            rt.sizeDelta = new Vector2(RailW - 8, 52);
            _speedRailBtn.gameObject.SetActive(false);
        }

        private void ToggleSpeed()
        {
            if (!LineSpeed.Unlocked(_s)) return;
            _ = GameSpeed; // 覚えている値を読んでから切り替える
            _speedWant = !_speedWant;
            PlayerPrefs.SetInt(SpeedPref, _speedWant ? 1 : 0);
            PlayerPrefs.Save();
            Sound(Sfx.Click);
            Say(_speedWant ? "倍速: 工場も酸素も 2 倍の速さで進む" : "ふつうの速さに戻した");
            RefreshSpeed();
        }

        /// <summary>ボタンの出し入れと文字 (Refresh から)。</summary>
        private void RefreshSpeed()
        {
            if (_s == null) return;
            bool unlocked = LineSpeed.Unlocked(_s);
            // 解放を一度だけ知らせる (脱出・やり直しのあとの画面で、上に何も開いていないとき)
            if (unlocked && !_demo && PlayerPrefs.GetInt(SpeedToldPref, 0) == 0
                && !ProtocolOpen && !EscapeOpen && !ShopOpen && !ShopHolding && !LineOxygen.Out(_s) && !TutorialHolding && _toast == null) // 前のお知らせが消えてから
            {
                PlayerPrefs.SetInt(SpeedToldPref, 1);
                PlayerPrefs.Save();
                ShowToast("倍速が使えるようになった", "「残り酸素」の左のボタンで ×2", "工場も酸素も一緒に速く進む", S.Teal, 5f);
            }
            bool fast = GameSpeed > 1;
            if (_speedBtn != null)
            {
                if (_speedBtn.gameObject.activeSelf != unlocked) _speedBtn.gameObject.SetActive(unlocked);
                S.SetLabel(_speedBtn, fast ? "<size=70%>倍速</size> <color=#FF8A3D>×2</color>" : "<size=70%>倍速</size> ×1");
            }
            if (_speedRailBtn != null)
            {
                if (_speedRailBtn.gameObject.activeSelf != unlocked) _speedRailBtn.gameObject.SetActive(unlocked);
                S.SetLabel(_speedRailBtn, fast ? "<color=#FF8A3D>×2</color>" : "×1");
            }
        }
    }
}

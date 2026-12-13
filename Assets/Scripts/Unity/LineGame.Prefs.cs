using TMPro;
using UnityEngine;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 設定「ショップのあとのカウントダウン」: ショップを閉じたあと、酸素と工場が動き出す前に 3・2・1 (または 1) を数え、
    /// 数え終わりに「発進」を出す。音は Design のカウントダウン音 (Tools/countdown → Resources/Sounds、Core の CountdownSound):
    /// 3・2 は低いピッ、1 は高いピッ (数字も金色で少し大きく)、発進は発進の音。
    /// 数えているあいだは止めておく (OxygenPaused・工場の Tick)。「発進」を出しているあいだはもう動いている。
    /// 「なし」ならすぐ動く (これまでどおり)。案内のあいだ (案内が自分で止めている) は数えない。
    /// </summary>
    public sealed partial class LineGame
    {
        private float _shopHold;
        private int _shopBeat;   // 音を鳴らした数字 (0 = まだ)
        private float _shopGo;   // 「発進」を出している残り秒
        private RectTransform _shopHoldLayer;
        private TextMeshProUGUI _shopHoldCount;
        private TextMeshProUGUI _shopHoldNote;

        private bool ShopHolding => _shopHold > 0;

        private void StartShopHold()
        {
            int sec = MotionPrefs.CountdownSeconds;
            if (sec <= 0 || _demo || TutorialHolding || _s == null || LineOxygen.Out(_s) || _s.ShipComplete) return;
            _shopHold = sec;
            _shopBeat = 0;
            _shopGo = 0;
            if (_shopHoldLayer == null) BuildShopHold();
            _shopHoldNote.gameObject.SetActive(true);
            _shopHoldLayer.gameObject.SetActive(true);
            _shopHoldLayer.SetAsLastSibling();
        }

        private void BuildShopHold()
        {
            _shopHoldLayer = S.Rect(_root, "ShopCountdown");
            S.Stretch(_shopHoldLayer);
            var count = L(_shopHoldLayer, "Count", "3", 200, S.Teal, TextAlignmentOptions.Center);
            var crt = count.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
            crt.anchoredPosition = new Vector2(0, 30);
            crt.sizeDelta = new Vector2(720, 240);
            count.raycastTarget = false;
            _shopHoldCount = count;
            var note = L(_shopHoldLayer, "Note", "酸素が動き出すまで", 30, S.Text, TextAlignmentOptions.Center);
            var nrt = note.rectTransform;
            nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(0.5f, 0.5f);
            nrt.anchoredPosition = new Vector2(0, -120);
            nrt.sizeDelta = new Vector2(600, 44);
            note.raycastTarget = false;
            _shopHoldNote = note;
            _shopHoldLayer.gameObject.SetActive(false);
        }

        /// <summary>毎フレーム: カウントダウンを進める (設定・確認を開いているあいだは待つ)。</summary>
        private void UpdateShopHold()
        {
            if (_shopGo > 0) UpdateShopGo();
            if (_shopHold <= 0) return;
            if (_s == null || ShopOpen || LineOxygen.Out(_s)) { EndShopHold(); return; }
            bool wait = SettingsOpen || DangerConfirmOpen || ProtocolOpen || SpecialOpen || UfoTradeOpen || FrontierOpen || BoostOpen;
            if (_shopHoldLayer != null) _shopHoldLayer.gameObject.SetActive(!wait);
            if (wait) return;
            int now = Mathf.CeilToInt(_shopHold);
            if (now != _shopBeat) { _shopBeat = now; Countdown(now); } // 数字が出た瞬間に鳴らす (最初の 3 も)
            _shopHold -= Time.unscaledDeltaTime;
            if (_shopHold <= 0) { StartShopGo(); return; }
            int n = Mathf.CeilToInt(_shopHold);
            if (n != _shopBeat) { _shopBeat = n; Countdown(n); }
            bool last = n == 1;
            var c = last ? S.Gold : S.Teal;
            _shopHoldCount.text = n.ToString();
            float frac = n - _shopHold; // 0 → 1 でその秒が過ぎる
            _shopHoldCount.color = new Color(c.r, c.g, c.b, 1f - frac * 0.6f);
            float big = last ? 1.15f : 1f;
            _shopHoldCount.rectTransform.localScale = Vector3.one * big * (MotionPrefs.Reduced ? 1f : 1.2f - 0.2f * Mathf.Clamp01(frac * 3f));
        }

        /// <summary>数え終わり: 工場と酸素が動き出す。「発進」を少しだけ出して発進の音を鳴らす。</summary>
        private void StartShopGo()
        {
            _shopHold = 0;
            _shopBeat = 0;
            _shopGo = CountdownSound.GoSeconds;
            Countdown(0);
            if (_shopHoldLayer == null) return;
            _shopHoldNote.gameObject.SetActive(false);
            _shopHoldCount.text = CountdownSound.GoLabel;
            UpdateShopGo(true);
        }

        private void UpdateShopGo(bool first = false)
        {
            // 重いフレームでも「発進」が一瞬で消えないように、1 フレームで進めるのは 0.1 秒まで (出した最初のフレームは進めない)
            if (!first) _shopGo -= Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            if (_shopGo <= 0 || ShopOpen || _shopHoldLayer == null) { EndShopHold(); return; }
            float t = 1f - _shopGo / CountdownSound.GoSeconds; // 0 → 1
            var c = S.Orange;
            _shopHoldCount.color = new Color(c.r, c.g, c.b, 1f - Mathf.Clamp01((t - 0.5f) * 2f)); // 後半で消える
            _shopHoldCount.rectTransform.localScale = Vector3.one * (MotionPrefs.Reduced ? 1f : 1.25f - 0.25f * Mathf.Clamp01(t * 4f));
            _shopHoldLayer.gameObject.SetActive(true);
        }

        private void Countdown(int n) { if (_audio != null) _audio.PlayCountdown(n); }

        private void EndShopHold()
        {
            _shopHold = 0;
            _shopBeat = 0;
            _shopGo = 0;
            if (_shopHoldLayer != null) _shopHoldLayer.gameObject.SetActive(false);
        }
    }
}

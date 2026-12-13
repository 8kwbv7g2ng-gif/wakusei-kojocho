using TMPro;
using UnityEngine;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 設定「ショップのあとのカウントダウン」: ショップを閉じたあと、酸素と工場が動き出す前に 3・2・1 (または 1) を数える。
    /// 数えているあいだは止めておく (OxygenPaused・工場の Tick)。「なし」ならすぐ動く (これまでどおり)。
    /// 案内のあいだ (案内が自分で止めている) は数えない。
    /// </summary>
    public sealed partial class LineGame
    {
        private float _shopHold;
        private RectTransform _shopHoldLayer;
        private TextMeshProUGUI _shopHoldCount;

        private bool ShopHolding => _shopHold > 0;

        private void StartShopHold()
        {
            int sec = MotionPrefs.CountdownSeconds;
            if (sec <= 0 || _demo || TutorialHolding || _s == null || LineOxygen.Out(_s) || _s.ShipComplete) return;
            _shopHold = sec;
            if (_shopHoldLayer == null) BuildShopHold();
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
            crt.sizeDelta = new Vector2(400, 240);
            count.raycastTarget = false;
            _shopHoldCount = count;
            var note = L(_shopHoldLayer, "Note", "酸素が動き出すまで", 30, S.Text, TextAlignmentOptions.Center);
            var nrt = note.rectTransform;
            nrt.anchorMin = nrt.anchorMax = nrt.pivot = new Vector2(0.5f, 0.5f);
            nrt.anchoredPosition = new Vector2(0, -120);
            nrt.sizeDelta = new Vector2(600, 44);
            note.raycastTarget = false;
            _shopHoldLayer.gameObject.SetActive(false);
        }

        /// <summary>毎フレーム: カウントダウンを進める (設定・確認を開いているあいだは待つ)。</summary>
        private void UpdateShopHold()
        {
            if (_shopHold <= 0) return;
            if (_s == null || ShopOpen || LineOxygen.Out(_s)) { EndShopHold(); return; }
            bool wait = SettingsOpen || DangerConfirmOpen || ProtocolOpen || SpecialOpen || UfoTradeOpen || FrontierOpen || BoostOpen;
            if (_shopHoldLayer != null) _shopHoldLayer.gameObject.SetActive(!wait);
            if (wait) return;
            float before = _shopHold;
            _shopHold -= Time.unscaledDeltaTime;
            if (_shopHold <= 0) { EndShopHold(); return; }
            int n = Mathf.CeilToInt(_shopHold);
            if (n != Mathf.CeilToInt(before)) Sound(Sfx.Click);
            _shopHoldCount.text = n.ToString();
            float frac = n - _shopHold; // 0 → 1 でその秒が過ぎる
            _shopHoldCount.color = new Color(S.Teal.r, S.Teal.g, S.Teal.b, 1f - frac * 0.6f);
            _shopHoldCount.rectTransform.localScale = Vector3.one * (MotionPrefs.Reduced ? 1f : 1.2f - 0.2f * Mathf.Clamp01(frac * 3f));
        }

        private void EndShopHold()
        {
            _shopHold = 0;
            if (_shopHoldLayer != null) _shopHoldLayer.gameObject.SetActive(false);
        }
    }
}

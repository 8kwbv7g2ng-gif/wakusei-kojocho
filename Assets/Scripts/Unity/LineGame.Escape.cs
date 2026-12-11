using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 脱出 (Issue #76)。船の完成度が 100% になったら「脱出する」→ 確認 (もらえる開拓データ・引き継ぐもの・リセットされるもの)
    /// → 演出 (BGM 10「Escape Clear」を1回) → 次の惑星の紹介 →「着陸する」で次の惑星の工場を始める。
    /// 100% でも脱出は強制しない (完成の知らせの「続けて遊ぶ」・確認の「やめる」)。決まりは Core の LineEscape。
    /// 見た目は仮 (航法コンソールの部品)。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float EscapeShowSeconds = 6f, EscapeShowReducedSeconds = 2f, EscapeSkipAfter = 1f;

        private Button _escapeButton;
        private GameObject _escapeConfirm, _escapeShow, _escapeIntro;
        private TextMeshProUGUI _escapeReward, _introTitle, _introBody, _introFrontier;
        private RectTransform _escapeShip, _escapeStars;
        private Image _escapeFlash;
        private float _escapeShowAt = -1f;
        private LineState _escaped; // 脱出した後の状態 (保存は済み。着陸で画面を作り直す)
        private bool EscapeOpen => (_escapeConfirm != null && _escapeConfirm.activeSelf) || (_escapeShow != null && _escapeShow.activeSelf)
                                   || (_escapeIntro != null && _escapeIntro.activeSelf);

        /// <summary>ステータスの列の「脱出する」(完成したときだけ。完成まで の欄の上に出す)。</summary>
        private void BuildEscapeButton(Transform status, float w)
        {
            _escapeButton = S.Button(status, "Escape", "脱出する", S.ButtonKind.Primary, 28, () => { Sound(Sfx.Click); OpenEscapeConfirm(); }, _font);
            S.Place((RectTransform)_escapeButton.transform, 20, 514, w, 72);
            _escapeButton.gameObject.SetActive(false);
        }

        private void RefreshEscapeButton()
        {
            if (_escapeButton == null) return;
            bool on = LineEscape.CanEscape(_s);
            if (_escapeButton.gameObject.activeSelf != on) _escapeButton.gameObject.SetActive(on);
            // 完成したら「完成まで」の欄は脱出のボタンに譲る
            if (_etaValue != null) _etaValue.transform.parent.Find("EtaLabel")?.gameObject.SetActive(!on);
            if (_etaValue != null) _etaValue.gameObject.SetActive(!on);
            if (_etaAfter != null) _etaAfter.gameObject.SetActive(!on);
        }

        private void BuildEscapeLayers()
        {
            // ---- 確認 ----
            _escapeConfirm = Dim("EscapeConfirm");
            var box = S.Panel(_escapeConfirm.transform, "Box", S.PanelFill, S.Orange, 14);
            Center(box.rectTransform, 1180, 760);
            var b = box.transform;
            var title = L(b, "Title", "脱出しますか？", 44, S.Text);
            S.Place(title.rectTransform, 48, 36, 1084, 60);
            _escapeReward = L(b, "Reward", "", 30, S.Orange);
            S.Place(_escapeReward.rectTransform, 48, 98, 1084, 76);
            S.Fit(_escapeReward, 18);
            Column(b, "Kept", "引き継ぐ", S.Teal, LineEscape.Kept, 48);
            Column(b, "Reset", "リセットされる", S.Orange, LineEscape.Reset, 610);
            var note = L(b, "Note", "100% のまま続けて遊ぶこともできます。", 20, S.Sub);
            S.Place(note.rectTransform, 48, 590, 1084, 30);
            var go = S.Button(b, "EscapeGo", "脱出する", S.ButtonKind.Primary, 30, StartEscape, _font);
            S.Place((RectTransform)go.transform, 1180 - 48 - 360, 650, 360, 76);
            var cancel = S.Button(b, "EscapeCancel", "やめる", S.ButtonKind.Normal, 26, CloseEscapeConfirm, _font);
            S.Place((RectTransform)cancel.transform, 1180 - 48 - 360 - 24 - 240, 650, 240, 76);
            _escapeConfirm.SetActive(false);

            // ---- 演出 (星が流れ、船が上へ抜ける。押すと1秒後から飛ばせる) ----
            _escapeShow = new GameObject("EscapeShow", typeof(RectTransform));
            _escapeShow.transform.SetParent(_canvasRoot, false);
            S.Stretch((RectTransform)_escapeShow.transform);
            var sky = _escapeShow.AddComponent<Image>();
            sky.color = new Color(0.01f, 0.02f, 0.05f, 1f);
            var skip = _escapeShow.AddComponent<Button>();
            skip.transition = Selectable.Transition.None;
            skip.onClick.AddListener(SkipEscapeShow);
            _escapeStars = S.Rect(_escapeShow.transform, "Stars");
            S.Stretch(_escapeStars);
            var rng = new System.Random(76);
            for (int i = 0; i < 60; i++)
            {
                var st = S.Image(_escapeStars, "Star", null, new Color(0.8f, 0.95f, 1f, 0.35f + 0.5f * (float)rng.NextDouble()), false);
                float size = 2 + 4 * (float)rng.NextDouble();
                st.rectTransform.anchorMin = st.rectTransform.anchorMax = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
                st.rectTransform.sizeDelta = new Vector2(size, size * 6);
                st.raycastTarget = false;
            }
            _escapeShip = S.Rect(_escapeShow.transform, "Ship");
            _escapeShip.anchorMin = _escapeShip.anchorMax = _escapeShip.pivot = new Vector2(0.5f, 0.5f);
            _escapeShip.sizeDelta = new Vector2(120, 260);
            var glow = S.Image(_escapeShip, "Glow", S.Glow(), new Color(1f, 0.54f, 0.24f, 0.55f));
            S.Place(glow.rectTransform, -60, 200, 240, 200);
            glow.raycastTarget = false;
            var hull = S.Image(_escapeShip, "Hull", S.Cut(30), S.Teal);
            S.Place(hull.rectTransform, 20, 0, 80, 220);
            hull.raycastTarget = false;
            var shout = L(_escapeShow.transform, "Text", "脱出！", 96, S.Text, TextAlignmentOptions.Center);
            shout.rectTransform.anchorMin = new Vector2(0, 0.08f);
            shout.rectTransform.anchorMax = new Vector2(1, 0.24f);
            shout.rectTransform.offsetMin = shout.rectTransform.offsetMax = Vector2.zero;
            _escapeFlash = S.Image(_escapeShow.transform, "Flash", null, new Color(1, 1, 1, 0), false);
            S.Stretch(_escapeFlash.rectTransform);
            _escapeFlash.raycastTarget = false;
            _escapeShow.SetActive(false);

            // ---- 次の惑星の紹介 ----
            _escapeIntro = Dim("EscapeIntro");
            var ibox = S.Panel(_escapeIntro.transform, "Box", S.PanelFill, S.Teal, 14);
            Center(ibox.rectTransform, 1180, 620);
            var ib = ibox.transform;
            var next = L(ib, "Next", "次の惑星", 26, S.Teal);
            S.Place(next.rectTransform, 48, 36, 600, 40);
            _introTitle = L(ib, "Title", "", 64, S.Text);
            S.Place(_introTitle.rectTransform, 48, 84, 1084, 84);
            S.Fit(_introTitle, 30);
            _introBody = L(ib, "Body", "", 28, S.Sub, TextAlignmentOptions.TopLeft);
            _introBody.textWrappingMode = TextWrappingModes.Normal;
            S.Place(_introBody.rectTransform, 48, 190, 1084, 220);
            S.Fit(_introBody, 16);
            _introFrontier = L(ib, "Frontier", "", 26, S.Orange);
            S.Place(_introFrontier.rectTransform, 48, 420, 1084, 40);
            S.Fit(_introFrontier, 16);
            var land = S.Button(ib, "Land", "着陸する", S.ButtonKind.Primary, 30, Land, _font);
            S.Place((RectTransform)land.transform, 1180 - 48 - 360, 510, 360, 76);
            _escapeIntro.SetActive(false);
        }

        private GameObject Dim(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(_root, false);
            S.Stretch((RectTransform)go.transform);
            var img = go.AddComponent<Image>();
            img.color = DimColor;
            return go;
        }

        private static void Center(RectTransform rt, float w, float h)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(w, h);
        }

        private void Column(Transform box, string name, string head, Color color, System.Collections.Generic.IReadOnlyList<string> items, float x)
        {
            var h = L(box, name + "Head", head, 26, color);
            S.Place(h.rectTransform, x, 176, 520, 38);
            var line = S.Image(box, name + "Line", null, color);
            S.Place(line.rectTransform, x, 216, 520, 2);
            var list = L(box, name + "List", "・" + string.Join("\n・", items), 24, S.Text, TextAlignmentOptions.TopLeft);
            list.textWrappingMode = TextWrappingModes.Normal;
            S.Place(list.rectTransform, x, 228, 520, 350);
            S.Fit(list, 14);
        }

        // ---------------- 流れ ----------------

        private void OpenEscapeConfirm()
        {
            if (!LineEscape.CanEscape(_s) || _escapeConfirm == null) return;
            if (_completePanel != null) _completePanel.SetActive(false);
            if (_treePanel != null) _treePanel.SetActive(false);
            CloseFrontier();
            ClearSelectionQuiet();
            // 内訳 (Issue #80): 船の完成度・多く出荷した分・最高のマージ・残りの酸素ボーナス
            var parts = new System.Text.StringBuilder();
            foreach (var r in LineOxygen.Breakdown(_s, true))
                parts.Append(parts.Length > 0 ? "・" : "").Append(r.Label).Append(" +").Append(Num(r.Points));
            _escapeReward.text = $"開拓データ +{LineEscape.EscapeTotal(_s):0} を獲得　→　{LineEscape.IntroTitle(_s.Planet + 1)} へ\n<size=70%><color=#9BB6B4>{parts}</color></size>";
            _escapeConfirm.SetActive(true);
            _escapeConfirm.transform.SetAsLastSibling();
        }

        private void CloseEscapeConfirm()
        {
            Sound(Sfx.Click);
            if (_escapeConfirm != null) _escapeConfirm.SetActive(false);
        }

        /// <summary>「脱出する」(確認): 次の惑星の状態を作ってすぐ保存し (演出の途中で閉じても脱出は済む)、演出を始める。</summary>
        private void StartEscape()
        {
            var next = LineEscape.Escape(_s);
            if (next == null) return;
            _escapeConfirm.SetActive(false);
            if (!_demo)
            {
                _s = next;
                if (!Save()) { Say("保存できなかったので、脱出をやめた"); return; } // 書けないなら画面は元の惑星のまま
            }
            _escaped = next;
            _s = null; // 演出と紹介の間は工場を止める (Update・自動保存はしない)
            _escapeShow.transform.SetAsLastSibling();
            _escapeShow.SetActive(true);
            _escapeShowAt = Time.unscaledTime;
            if (_audio != null) { _audio.SetBgmPitch(1f); _audio.PlayEscape(); } // BGM 10「Escape Clear」を1回 (終わると本編の曲へ)
            else Sound(Sfx.Fanfare);
        }

        /// <summary>演出 (Update から。工場が止まっている間も動かす)。</summary>
        private void UpdateEscapeShow()
        {
            if (_escapeShowAt < 0f || _escapeShow == null || !_escapeShow.activeSelf) return;
            bool reduced = MotionPrefs.Reduced;
            float length = reduced ? EscapeShowReducedSeconds : EscapeShowSeconds;
            float t = Mathf.Clamp01((Time.unscaledTime - _escapeShowAt) / length);
            if (!reduced)
            {
                // 船は下から上へ加速して抜け、星は下へ流れる。最後に白く光って紹介へ
                float y = Mathf.Lerp(-700f, 900f, t * t);
                _escapeShip.anchoredPosition = new Vector2(Mathf.Sin(t * 40f) * 3f * (1 - t), y);
                _escapeStars.anchoredPosition = new Vector2(0, -Mathf.Repeat((Time.unscaledTime - _escapeShowAt) * 900f, 1080f));
                _escapeFlash.color = new Color(1, 1, 1, Mathf.Clamp01((t - 0.85f) / 0.15f) * 0.8f);
            }
            else
            {
                _escapeShip.anchoredPosition = Vector2.zero;
                _escapeFlash.color = new Color(1, 1, 1, 0);
            }
            if (t >= 1f) ShowIntro();
        }

        private void SkipEscapeShow()
        {
            if (_escapeShowAt >= 0f && Time.unscaledTime - _escapeShowAt >= EscapeSkipAfter) ShowIntro();
        }

        private void ShowIntro()
        {
            _escapeShowAt = -1f;
            _escapeShow.SetActive(false);
            var n = _escaped;
            if (n == null) return;
            _introTitle.text = LineEscape.IntroTitle(n.Planet);
            _introBody.text = LineEscape.IntroBody(n.Planet, LineFrontier.Level(n, LineFrontier.Hull), LineFrontier.SlotBonus(n));
            _introFrontier.text = $"開拓データ {n.Frontier:0}（脱出 {n.Escapes} 回目）　クレジットは {n.Credits:0} Cr から";
            _escapeIntro.SetActive(true);
            _escapeIntro.transform.SetAsLastSibling();
        }

        /// <summary>「着陸する」: 保存してある次の惑星で、画面を作り直す (この部品を外して付け直す)。</summary>
        private void Land()
        {
            Sound(Sfx.Click);
            _escaped = null;
            if (_canvasRoot != null) Destroy(_canvasRoot.gameObject);
            enabled = false;
            var host = gameObject;
            int slot = _slot;
            Destroy(this);
            Attach(host, slot, false); // 同じスロットを読み直す。見本 (core2demo) は保存しないので、見本の惑星に戻る
        }
    }
}

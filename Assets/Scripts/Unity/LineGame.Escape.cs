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
    /// → 演出 (BGM 10「Escape Clear」を1回) → 星図 (Issue #182。LineGame.Starmap.cs) → 次の惑星の紹介 →「着陸する」で次の惑星の工場を始める。
    /// 100% でも、酸素が残っているうちは脱出を強制しない (完成の知らせの「続けて遊ぶ」・確認の「やめる」)。
    /// 完成したまま酸素が尽きたら、警告を出してからロケットを強制発射する (Issue #192)。決まりは Core の LineEscape。
    /// 見た目は仮 (航法コンソールの部品)。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float EscapeShowSeconds = 6f, EscapeShowReducedSeconds = 2f, EscapeSkipAfter = 1f;

        private Button _escapeButton;
        private GameObject _escapeConfirm, _escapeShow, _escapeIntro;
        private TextMeshProUGUI _escapeReward, _introTitle, _introBody, _introFrontier, _escapeTitle;
        private Button _escapeCancel;
        private Image _escapeFlash;
        private float _escapeShowAt = -1f;
        private LineState _escaped; // 脱出した後の状態 (保存は済み。着陸で画面を作り直す)
        private bool EscapeOpen => (_escapeConfirm != null && _escapeConfirm.activeSelf) || (_escapeShow != null && _escapeShow.activeSelf)
                                   || (_escapeIntro != null && _escapeIntro.activeSelf) || StarmapOpen;

        /// <summary>ステータスの列の「脱出する」(完成したときだけ。完成まで の欄の上に出す)。</summary>
        /// <summary>船の箱の「脱出する」(完成したら、目標・完成までの2行に重ねて出す)。</summary>
        private void BuildEscapeButton(Transform ship, float iw)
        {
            _escapeButton = S.Button(ship, "Escape", "脱出する", S.ButtonKind.Primary, 28, () => { Sound(Sfx.Click); OpenEscapeConfirm(); }, _font);
            S.Place((RectTransform)_escapeButton.transform, BoxPad, 100, iw, 66);
            _escapeButton.gameObject.SetActive(false);
        }

        private void RefreshEscapeButton()
        {
            if (_escapeButton == null) return;
            bool on = LineEscape.CanEscape(_s);
            if (_escapeButton.gameObject.activeSelf != on) _escapeButton.gameObject.SetActive(on);
            // 完成したら「目標」「完成まで」の2行は脱出のボタンに譲る
            foreach (var t in new[] { _shipGoal, _shipNow, _etaLabel, _etaValue })
                if (t != null && t.gameObject.activeSelf == on) t.gameObject.SetActive(!on);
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
            S.Fit(title, 24);
            _escapeTitle = title;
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
            _escapeCancel = cancel;
            _escapeConfirm.SetActive(false);

            // ---- 演出 (打ち上げ。押すと1秒後から飛ばせる。LineGame.EscapeShow.cs) ----
            BuildEscapeShow();
            BuildStarmap(); // 打ち上げのあとの星図 (Issue #182。LineGame.Starmap.cs)

            // ---- 次の惑星の紹介 ----
            _escapeIntro = Dim("EscapeIntro");
            // 後ろの (離れた惑星の) 工場は見せない (Issue #171。ヘッダーのクレジットが止まったまま紹介の数字とずれて見えた)
            _escapeIntro.GetComponent<Image>().color = new Color(2 / 255f, 8 / 255f, 12 / 255f, 0.97f);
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

        // ---------------- 強制発射 (Issue #192) ----------------

        /// <summary>強制発射の警告を出してから、発射するまでの秒数 (演出の前ぶれ)。</summary>
        private const float ForcedLaunchDelay = 1.8f;
        private float _forcedLaunchAt = -1f;
        private bool _forcedLaunch;

        /// <summary>
        /// 毎フレーム (UpdateOxygen から): 船が完成したまま酸素が尽きたら、赤い警告「酸素切れ 強制発射」を出し、
        /// 少し待ってから脱出の演出へ。待つ間に自分で「脱出する」を押してもよい (同じ脱出になる)。
        /// 設定などを開いていれば閉じるまで待つ (開いている間は酸素が止まるので、ふつうは開いていない)。
        /// </summary>
        private void UpdateForcedLaunch()
        {
            if (_s == null || _demo && !_forcedProbe || !LineEscape.MustLaunch(_s) || StarmapOpen
                || (_escapeShow != null && _escapeShow.activeSelf) || (_escapeIntro != null && _escapeIntro.activeSelf))
            {
                if (_s != null && !LineEscape.MustLaunch(_s)) _forcedLaunchAt = -1f; // 確かめ用に酸素を戻したとき
                return;
            }
            if (_forcedLaunchAt < 0f)
            {
                _forcedLaunchAt = Time.unscaledTime + ForcedLaunchDelay;
                ClearSelectionQuiet();
                Alarm(Sfx.Fail);
                ShowToast("酸素切れ！ ロケットを強制発射", "船は完成している。このまま次の惑星へ", null, S.SlowRed, ForcedLaunchDelay + 0.4f);
                if (_toast != null) { _toast.SetParent(_root, false); _toast.SetAsLastSibling(); } // ほかの画面の上にも見える所へ
                return;
            }
            if (Time.unscaledTime < _forcedLaunchAt) return;
            bool confirm = _escapeConfirm != null && _escapeConfirm.activeSelf;
            if (OxygenPaused && !confirm) return; // ほかの画面を閉じるまで待つ
            if (confirm) _escapeConfirm.SetActive(false);
            if (_completePanel != null) _completePanel.SetActive(false);
            if (_treePanel != null) _treePanel.SetActive(false);
            _forcedLaunchAt = -1f;
            _forcedLaunch = true;
            StartEscape();
        }

        private bool _forcedProbe; // 見本 (?core=2&demo) では、確かめ用の命令が来たときだけ強制発射する

        // ---------------- 流れ ----------------

        /// <summary>
        /// 脱出の確かめを開く。justCompleted は船が完成した瞬間 (Issue #171): 見出しを「船が完成した！」にして遊んだ時間とマージの回数を添え、
        /// 「やめる」を「続けて遊ぶ」にする (完成の知らせと確かめを 1 つにした)。
        /// </summary>
        private void OpenEscapeConfirm() => OpenEscapeConfirm(false);

        private void OpenEscapeConfirm(bool justCompleted)
        {
            if (!LineEscape.CanEscape(_s) || _escapeConfirm == null) return;
            if (_completePanel != null) _completePanel.SetActive(false);
            if (_treePanel != null) _treePanel.SetActive(false);
            CloseFrontier();
            ClearSelectionQuiet();
            // 内訳 (Issue #80): 船の完成度・多く稼いだ分・最高のマージ・残りの酸素ボーナス
            var parts = new System.Text.StringBuilder();
            foreach (var r in LineOxygen.Breakdown(_s, true))
                parts.Append(parts.Length > 0 ? "・" : "").Append(r.Label).Append(" +").Append(Num(r.Points));
            _escapeReward.text = $"開拓データ +{LineEscape.EscapeTotal(_s):0} を獲得　→　{LineEscape.IntroTitle(_s.Planet + 1)} へ\n<size=70%><color=#9BB6B4>{parts}</color></size>";
            if (_escapeTitle != null)
                _escapeTitle.text = justCompleted
                    ? $"船が完成した！ 脱出しますか？  <size=55%><color=#9BB6B4>遊んだ時間 {Math.Floor(_s.PlaySeconds / 60):0}分{Math.Floor(_s.PlaySeconds % 60):00}秒・マージ {_s.Merges}回</color></size>"
                    : "脱出しますか？";
            if (_escapeCancel != null) S.SetLabel(_escapeCancel, justCompleted ? "続けて遊ぶ" : "やめる");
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
            string from = LineLayouts.PlanetName(_s.Planet);
            _smPlan = LineStarmap.Before(_s); // 星図は脱出する前の惑星と最遠の記録で描く (案B。次の状態にする前に控える)
            _escapeConfirm.SetActive(false);
            RememberEscapeAchievements(_s, next); // 脱出の仕方の実績は着陸してから知らせる (LineGame.Achievements.cs)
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
            BeginEscapeShow(from, _forcedLaunch);
            _forcedLaunch = false;
            _forcedLaunchAt = -1f;
            if (_audio != null) { _audio.SetBgmUrgent(false); _audio.PlayEscape(); } // BGM 10「Escape Clear」を1回 (終わると本編の曲へ)
            else Sound(Sfx.Fanfare);
        }

        /// <summary>演出 (Update から。工場が止まっている間も動かす)。</summary>
        private void UpdateEscapeShow()
        {
            if (_escapeShowAt < 0f || _escapeShow == null || !_escapeShow.activeSelf) return;
            bool reduced = MotionPrefs.Reduced;
            float length = reduced ? EscapeShowReducedSeconds : EscapeShowSeconds;
            float sec = _escapeFreeze >= 0f ? _escapeFreeze : Time.unscaledTime - _escapeShowAt;
            PoseEscapeShow(sec, reduced);
            if (_escapeFreeze < 0f && sec >= length) OpenStarmap(false); // 白い光が真っ白になった所から星図へ (Issue #182)
        }

        /// <summary>打ち上げのタップ: 紹介ではなく星図の頭へ飛ぶ (星図は必ず見せる。Issue #182)。</summary>
        private void SkipEscapeShow()
        {
            if (_escapeShowAt >= 0f && Time.unscaledTime - _escapeShowAt >= EscapeSkipAfter) OpenStarmap(true);
        }

        private void ShowIntro()
        {
            _escapeShowAt = -1f;
            _escapeShow.SetActive(false);
            _smAt = -1f;
            if (_starmap != null) _starmap.SetActive(false);
            var n = _escaped;
            if (n == null) return;
            _introTitle.text = LineEscape.IntroTitle(n.Planet);
            _introBody.text = LineEscape.IntroBody(n.Planet, LineFrontier.HullMultiplier(n), n.Board.Cols, n.Board.Rows);
            string stored = LineEscape.StoredNote(n); // この工場に無い工程の設備はしまっておく (Issue #171)
            if (stored.Length > 0) _introBody.text += $"\n<size=80%><color=#46D6C8>{stored}</color></size>";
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

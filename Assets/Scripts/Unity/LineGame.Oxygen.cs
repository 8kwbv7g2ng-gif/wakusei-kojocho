using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 酸素タイマー (Issue #80、モック Tools/design-mock-oxygen)。決まりは Core の <see cref="LineOxygen"/>。
    ///
    /// - ステータスの列の2つめの箱 (船の完成度の下) に「残り酸素」: 大きな残り時間と、1分ごとの目盛り10個 (モック Tools/design-mock-status)。
    ///   スキルツリー・設定を開いている間は右上に「止まっている」の札 (工場は動き続ける)。
    /// - ラスト1分: 箱が赤くなって縁が点滅し、「♪ 速く」。上に警告の帯を4秒、BGM を同じ音程のままテンポ 1.25 倍の急ぎ版に (Issue #123)。
    /// - ラスト10秒: チェーンの上に大きな数字で数える。
    /// - 酸素切れ: 工場を止めて結果の画面 (開拓データの内訳・持っている量の前後)。「もう一度挑む」で同じ惑星を最初から。
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>急ぎ版の BGM を作り始める、ラスト1分の何秒前か (作るのに数秒かかる)。</summary>
        private const double BgmPrepareAhead = 30;

        private TextMeshProUGUI _oxValue, _oxBadge, _oxCount;
        private readonly Image[] _oxTicks = new Image[10];
        private GameObject _oxWarn, _oxResult;
        private RectTransform _oxBox; // 案内の手順5で囲む
        private Image _oxPanel, _oxEdge, _oxTag;
        private TextMeshProUGUI _oxLabel;
        private float _oxWarnUntil = -1f;
        private bool _oxWarned;
        private int _oxLastCount = -1;
        private TextMeshProUGUI _oxResultRows, _oxResultPoints, _oxResultTotal, _oxResultHave;

        /// <summary>買い物・メニューの画面を開いている間は酸素を止める (Issue #80 のコメント)。</summary>
        private bool OxygenPaused =>
            (_treePanel != null && _treePanel.activeSelf) || SettingsOpen || OpeningMovie.Playing ||
            ShopOpen || ShopHolding || DangerConfirmOpen || EscapeOpen || FrontierOpen || (_completePanel != null && _completePanel.activeSelf) ||
            CodexOpen || UfoTradeOpen || ProtocolOpen || SpecialOpen || // 特殊イベントの店・ミニゲーム (LineGame.Special.cs)
            BoostOpen || BoostPickOpen || // 施設ブーストのミニゲームと、その前の確かめ (LineGame.Boost.cs。Issue #168)
            TutorialHolding; // 最初の案内のあいだと、終わってから動き出すまでの 3 秒 (LineGame.Tutorial.cs)

        /// <summary>やり直したあと、作り直した画面で開拓ツリーを開く (「開拓ツリーを見る」)。</summary>
        private static bool s_frontierAfterRetry;

        /// <summary>次に工場の画面を作ったとき、開拓ツリーを開く (タイトルの「開拓ツリー」から。Issue #122)。</summary>
        public static void OpenFrontierOnStart() { s_frontierAfterRetry = true; s_frontierBuyable = true; }

        /// <summary>開いた開拓ツリーで買えるか。買えるのはタイトルの「開拓ツリー」からだけ (Issue #183。酸素切れの「開拓ツリーを見る」は見るだけ)。</summary>
        private static bool s_frontierBuyable;

        /// <summary>ステータスの列の「残り酸素」(y600 から)。</summary>
        /// <summary>ステータスの2つめの箱「残り酸素」(太いティールの縁。ラスト1分は赤く点滅)。</summary>
        private void BuildOxygenBlock(Image panel, float iw)
        {
            var box = panel.rectTransform;
            _oxBox = box;
            _oxPanel = panel;
            _oxEdge = panel.transform.Find("Edge").GetComponent<Image>();
            _oxEdge.sprite = S.CutRing(10, 3);
            _oxEdge.color = S.Teal;
            _oxLabel = L(box, "Label", "残り酸素", 22, S.Teal);
            S.Place(_oxLabel.rectTransform, BoxPad, 14, 160, 30);
            // 右上の札 (「♪ 速く」「止まっている」など。無いときは隠す)
            _oxTag = S.Image(box, "Tag", S.CutRing(2, 1), S.Hex(0x2E7E78));
            var trt = _oxTag.rectTransform;
            trt.anchorMin = trt.anchorMax = trt.pivot = new Vector2(1, 1);
            trt.anchoredPosition = new Vector2(-BoxPad, -16);
            trt.sizeDelta = new Vector2(120, 26);
            _oxBadge = L(_oxTag.transform, "Badge", "", 16, S.Teal, TextAlignmentOptions.Center);
            S.Stretch(_oxBadge.rectTransform, 6, 0, 6, 0);
            _oxTag.gameObject.SetActive(false);
            _oxValue = L(box, "Value", "", 88, S.Text, TextAlignmentOptions.Right);
            S.Place(_oxValue.rectTransform, BoxPad + 120, 46, iw - 120, 100); // 左は倍速のボタン (LineGame.Speed.cs)
            S.Fit(_oxValue, 40);
            float gap = 4, tw = (iw - gap * 9) / 10f;
            for (int i = 0; i < 10; i++)
            {
                _oxTicks[i] = S.Image(box, "Tick" + i, null, S.Teal);
                S.Place(_oxTicks[i].rectTransform, BoxPad + i * (tw + gap), 164, tw, 10);
            }
            BuildSpeedButton(box); // 倍速 (LineGame.Speed.cs)
            BuildAutoMergeButton(box); // 自動マージの入／切 (LineGame.AutoMerge.cs。Issue #198)
        }

        /// <summary>ラスト1分の警告の帯・ラスト10秒の数字・酸素切れの結果。</summary>
        private void BuildOxygenLayers()
        {
            // 警告の帯 (上の中央)
            var warn = S.Panel(_root, "OxygenWarn", new Color(0.25f, 0.06f, 0.05f, 0.94f), S.SlowRed, 12);
            var wrt = warn.rectTransform;
            wrt.anchorMin = wrt.anchorMax = wrt.pivot = new Vector2(0.5f, 1);
            wrt.anchoredPosition = new Vector2(0, -110);
            wrt.sizeDelta = new Vector2(860, 120);
            var wt = L(warn.transform, "Title", "酸素が残りわずか！", 40, S.SlowRed, TextAlignmentOptions.Center);
            S.Place(wt.rectTransform, 20, 12, 820, 52);
            S.Fit(wt, 20);
            var wb = L(warn.transform, "Body", "あと 1 分。船の完成を急ごう（音楽のテンポが上がる）", 24, S.Text, TextAlignmentOptions.Center);
            S.Place(wb.rectTransform, 20, 66, 820, 38);
            S.Fit(wb, 14);
            _oxWarn = warn.gameObject;
            _oxWarn.SetActive(false);

            // ラスト10秒の大きな数字 (押せない)
            _oxCount = L(_root, "OxygenCount", "", 260, S.SlowRed, TextAlignmentOptions.Center);
            var crt = _oxCount.rectTransform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(600, 320);
            var sh = _oxCount.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0, 0, 0, 0.8f);
            sh.effectDistance = new Vector2(4, -4);
            _oxCount.gameObject.SetActive(false);

            // 酸素切れの結果
            _oxResult = Dim("OxygenResult");
            var box = S.Panel(_oxResult.transform, "Box", S.PanelFill, S.SlowRed, 14);
            Center(box.rectTransform, 980, 700);
            var b = box.transform;
            var title = L(b, "Title", "酸素切れ", 52, S.SlowRed, TextAlignmentOptions.Center);
            S.Place(title.rectTransform, 40, 32, 900, 66);
            var sub = L(b, "Sub", "船は完成しなかったが、集めた記録は残る", 26, S.Sub, TextAlignmentOptions.Center);
            S.Place(sub.rectTransform, 40, 102, 900, 38);
            S.Fit(sub, 16);
            var head = L(b, "Head", "開拓ポイント", 24, S.Teal);
            S.Place(head.rectTransform, 80, 168, 400, 34);
            var line = S.Image(b, "HeadLine", null, S.Line);
            S.Place(line.rectTransform, 80, 204, 820, 2);
            _oxResultRows = L(b, "Rows", "", 28, S.Text);
            _oxResultRows.textWrappingMode = TextWrappingModes.NoWrap;
            _oxResultRows.lineSpacing = 18;
            S.Place(_oxResultRows.rectTransform, 80, 218, 560, 180);
            _oxResultPoints = L(b, "Points", "", 28, S.Teal, TextAlignmentOptions.Right);
            _oxResultPoints.lineSpacing = 18;
            S.Place(_oxResultPoints.rectTransform, 640, 218, 260, 180);
            var line2 = S.Image(b, "TotalLine", null, S.Line);
            S.Place(line2.rectTransform, 80, 408, 820, 2);
            _oxResultTotal = L(b, "Total", "", 36, S.Gold, TextAlignmentOptions.Right);
            S.Place(_oxResultTotal.rectTransform, 80, 418, 820, 50);
            _oxResultHave = L(b, "Have", "", 24, S.Sub, TextAlignmentOptions.Right);
            S.Place(_oxResultHave.rectTransform, 80, 470, 820, 36);
            S.Fit(_oxResultHave, 14);
            var tree = S.Button(b, "OxygenFrontier", "開拓ツリーを見る", S.ButtonKind.Normal, 28, () => RetryPlanet(true), _font);
            S.Place((RectTransform)tree.transform, 80, 560, 400, 88);
            var retry = S.Button(b, "OxygenRetry", "もう一度挑む", S.ButtonKind.Primary, 32, () => RetryPlanet(false), _font);
            S.Place((RectTransform)retry.transform, 500, 560, 400, 88);
            _oxResult.SetActive(false);
            if (s_frontierAfterRetry)
            {
                s_frontierAfterRetry = false;
                bool buyable = s_frontierBuyable;
                s_frontierBuyable = false;
                if (LineFrontier.Unlocked(_s)) ShowFrontier(buyable); // タイトルからだけ買える。酸素切れのあとは見るだけ (Issue #183)
                else Say("開拓ツリー (1回挑むと解放): 脱出するか酸素が切れると開拓データが手に入り、惑星をまたいで残る強化を買えるようになる"); // 黙ってゲームに入らない
            }
        }

        /// <summary>毎フレーム: 酸素を減らし、表示と BGM の速さを合わせる。尽きたら結果を出す。</summary>
        private void UpdateOxygen(float dt, bool playing)
        {
            if (_s == null || _oxValue == null) return;
            if (playing && LineOxygen.Tick(_s, dt, OxygenPaused))
            {
                if (LineOxygen.Out(_s)) Sound(Sfx.Fail); // 船が完成したあとに尽きたときは失敗ではない (Issue #185)
                Save();
            }
            UpdateForcedLaunch(); // 完成したまま尽きたら強制発射 (Issue #192。LineGame.Escape.cs)
            if (_s == null) return; // 発射して工場を止めた
            bool outNow = LineOxygen.Out(_s);
            if (outNow && !_oxResult.activeSelf) ShowOxygenResult();
            else if (!outNow && _oxResult.activeSelf) _oxResult.SetActive(false); // 確かめ用に酸素を戻したとき

            double left = _s.OxygenLeft;
            bool warn = LineOxygen.Warning(_s);
            // 船が完成したあとも酸素は減る (Issue #185)。止まっている・ラスト1分の見た目は完成の前と同じに出す
            bool spent = LineOxygen.SpentAfterComplete(_s);
            bool paused = OxygenPaused && !outNow && !spent;
            _oxValue.text = LineOxygen.Text(left);
            // ラスト1分: 箱を赤くして縁を点滅 (モックの .o2.last)。止まっているあいだは目盛りを暗く
            bool last = warn && !outNow;
            bool blink = last && !MotionPrefs.Reduced && Mathf.Repeat(Time.unscaledTime, 1f) >= 0.5f;
            float flashK = MotionPrefs.FlashScale; // 設定「光の点滅: 弱く」は暗くなる幅を小さく
            _oxPanel.color = last ? new Color(60 / 255f, 10 / 255f, 10 / 255f, 0.85f) : BoxFill;
            _oxEdge.sprite = S.CutRing(10, last ? 4 : 3);
            _oxEdge.color = last ? new Color(1f, 0.365f, 0.365f, blink ? 1f - 0.6f * flashK : 1f) : S.Teal;
            _oxLabel.color = last ? S.Hex(0xFFB0A8) : S.Teal;
            _oxValue.color = outNow || spent ? S.SlowRed : last ? S.Hex(0xFFD0CC) : _s.ShipComplete ? S.Teal : S.Text;
            string tag = spent ? "すぐ発射" // 完成のまま尽きた (強制発射は Issue #192)
                : paused && _tutCountdown > 0 ? $"{Mathf.CeilToInt(_tutCountdown)} 秒後に動き出す"
                : paused && LineTutorial.Active(_tutStep) ? "案内中は止まっている"
                : paused ? "止まっている"
                : last ? "♪ 速く"
                : _s.ShipComplete ? "発射できる" : ""; // (変更前 "完成で停止")
            bool showTag = tag.Length > 0;
            if (_oxTag.gameObject.activeSelf != showTag) _oxTag.gameObject.SetActive(showTag);
            if (showTag)
            {
                _oxBadge.text = tag;
                _oxBadge.color = last || spent ? S.Hex(0xFFD0CC) : S.Teal;
                _oxTag.color = last || spent ? S.Hex(0xFF5D5D) : S.Hex(0x2E7E78);
                var trt = _oxTag.rectTransform;
                trt.sizeDelta = new Vector2(Mathf.Min(220f, _oxBadge.preferredWidth + 14f), trt.sizeDelta.y);
            }
            int lit = LineOxygen.Ticks(left);
            Color on = last ? S.Hex(0xFF5D5D) : paused ? S.Hex(0x2E6A66) : S.Teal;
            for (int i = 0; i < 10; i++)
                _oxTicks[i].color = i < lit ? on : BarBack;

            // ラスト1分の警告 (1回だけ。1分を切ったところで読み込んだときも出す)
            if (warn && !_oxWarned)
            {
                _oxWarned = true;
                _oxWarnUntil = Time.unscaledTime + 4f;
                Alarm(Sfx.Fail);
            }
            if (!warn) _oxWarned = false;
            bool showWarn = Time.unscaledTime < _oxWarnUntil && warn && !OxygenPaused;
            if (_oxWarn.activeSelf != showWarn) _oxWarn.SetActive(showWarn);
            if (showWarn) _oxWarn.transform.SetAsLastSibling();

            // ラスト10秒
            bool count = warn && left <= LineOxygen.CountdownSeconds && !OxygenPaused;
            if (_oxCount.gameObject.activeSelf != count) _oxCount.gameObject.SetActive(count);
            if (count)
            {
                int n = Mathf.CeilToInt((float)left);
                float frac = (float)(n - left); // 0 → 1 でその秒が過ぎる
                _oxCount.text = n.ToString();
                _oxCount.color = new Color(S.SlowRed.r, S.SlowRed.g, S.SlowRed.b, 1f - frac * 0.7f);
                _oxCount.rectTransform.localScale = Vector3.one * (MotionPrefs.Reduced ? 1f : 1.25f - 0.25f * Mathf.Clamp01(frac * 3f));
                _oxCount.transform.SetAsLastSibling();
                if (n != _oxLastCount) { _oxLastCount = n; Alarm(Sfx.Click); }
            }

            // BGM: ラスト1分は急ぎ版 (同じ音程でテンポだけ速い) へ。少し前から作っておく。止まっている間・それ以外は元の曲
            if (_audio != null)
            {
                if (left > 0 && left <= LineOxygen.WarnSeconds + BgmPrepareAhead) _audio.PrepareBgmUrgent();
                _audio.SetBgmUrgent(warn && !OxygenPaused);
            }
        }

        private void ShowOxygenResult()
        {
            ClearSelectionQuiet();
            if (_treePanel != null) _treePanel.SetActive(false);
            var rows = LineOxygen.Breakdown(_s, false);
            var names = new System.Text.StringBuilder();
            var pts = new System.Text.StringBuilder();
            foreach (var r in rows)
            {
                names.Append(r.Label).Append("  <color=#9BB6B4>").Append(r.Value).Append("</color>\n");
                pts.Append('+').Append(Num(r.Points)).Append('\n');
            }
            double total = LineOxygen.Total(_s, false);
            _oxResultRows.text = names.ToString();
            _oxResultPoints.text = pts.ToString();
            _oxResultTotal.text = $"<size=70%><color=#9BB6B4>合計</color></size>  +{Num(total)}";
            _oxResultHave.text = $"持っている開拓データ  {Num(_s.Frontier)} → <color=#FFD36B>{Num(_s.Frontier + total)}</color>";
            _oxResult.SetActive(true);
            _oxResult.transform.SetAsLastSibling();
        }

        /// <summary>「もう一度挑む」/「開拓ツリーを見る」: 開拓データを持って同じ惑星を最初から (保存してから画面を作り直す)。</summary>
        private void RetryPlanet(bool openFrontier)
        {
            var next = LineOxygen.Retry(_s);
            if (next == null) return;
            Sound(Sfx.Click);
            if (!_demo)
            {
                var before = _s;
                _s = next;
                if (!Save()) { _s = before; Say("保存できなかったので、やり直せなかった"); return; }
            }
            if (_audio != null) _audio.SetBgmUrgent(false);
            if (_canvasRoot != null) Destroy(_canvasRoot.gameObject);
            enabled = false;
            var host = gameObject;
            int slot = _slot;
            s_frontierAfterRetry = openFrontier;
            Destroy(this);
            Attach(host, slot, false); // 同じスロットを読み直す (見本は保存しないので、見本に戻る)
        }
    }
}

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 新核の留守中の進行 (段3)。GameUI の旧核と同じく、閉じていた・裏に回っていた間も工場が半分の速さで動く (LineOffline)。
    /// - 起動したとき: 前に保存した時刻からの時間だけ進める
    /// - 遊んでいる途中で裏に回った (ブラウザがフレームを止めた) とき: 戻ったフレームで、止まっていた時間だけ進める
    /// - 5分以上の留守なら「留守の間に」の知らせを出す (それより短ければ黙って進める)
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>これより長くフレームが空いたら、裏に回っていたとみなして留守の進め方で埋める (秒)。</summary>
        private const double BackgroundGapSeconds = 1.5;

        private double _lastWallSeconds;
        private GameObject _awayPanel;
        private TextMeshProUGUI _awayTitle, _awayBody;

        private static double WallSeconds() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        private static long NowUnix() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        /// <summary>起動したとき: 前の保存から今までの留守を進める (画面を組んだ後に呼ぶ)。</summary>
        private void ApplyAbsenceAtStart()
        {
            _lastWallSeconds = WallSeconds();
            if (_demo || _s == null) return;
            ApplyAbsence(LineOffline.AwaySeconds(_s.SavedUnix, NowUnix()));
        }

        /// <summary>
        /// 毎フレームの最初に: 前のフレームから時計で 1.5 秒より空いていたら (裏に回っていた)、その分を留守として進める。
        /// 進めたら true (このフレームの普通の Tick はしない)。
        /// </summary>
        private bool CatchUpBackgroundGap()
        {
            double now = WallSeconds();
            double gap = now - _lastWallSeconds;
            _lastWallSeconds = now;
            if (_demo || _s == null || gap <= BackgroundGapSeconds) return false;
            ApplyAbsence(gap);
            return true;
        }

        private void ApplyAbsence(double seconds)
        {
            if (seconds <= 0) return;
            var r = LineOffline.Run(_s, seconds);
            if (r.AppliedSeconds <= 0) return;
            Save();
            Refresh();
            if (r.AwaySeconds >= LineOffline.ReportThresholdSeconds) ShowAwayReport(r);
        }

        // ================= 知らせ =================

        private void BuildAwayPanel()
        {
            var dim = S.Image(_root, "AwayDim", null, S.Scrim);
            dim.raycastTarget = true; // 後ろを押させない
            S.Stretch(dim.rectTransform);
            _awayPanel = dim.gameObject;
            var p = S.Panel(dim.transform, "AwayPanel", S.PanelFill, S.Teal, 14);
            var rt = p.rectTransform;
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(760, 470);
            _awayTitle = L(p.transform, "Title", "留守の間に", 36, S.Teal);
            S.Place(_awayTitle.rectTransform, 36, 28, 688, 48);
            _awayBody = L(p.transform, "Body", "", 26, S.Text);
            S.Place(_awayBody.rectTransform, 36, 96, 688, 250);
            _awayBody.textWrappingMode = TextWrappingModes.Normal;
            _awayBody.lineSpacing = 18;
            S.Fit(_awayBody, 16);
            var ok = S.Button(p.transform, "AwayOk", "受け取った", S.ButtonKind.Primary, 28, CloseAwayReport, _font);
            S.Place((RectTransform)ok.transform, 230, 370, 300, 72);
            _awayPanel.SetActive(false);
        }

        private void ShowAwayReport(LineOfflineReport r)
        {
            if (_awayPanel == null) return;
            _awayBody.text = AwayText(r, LineSim.SalePrice(_s) > 0);
            _awayPanel.transform.SetAsLastSibling(); // 完成の表示より手前 (先に留守の結果を見せる)
            _awayPanel.SetActive(true);
            Sound(Sfx.Click);
        }

        private void CloseAwayReport()
        {
            if (_awayPanel != null) _awayPanel.SetActive(false);
            Sound(Sfx.Click);
        }

        private bool AwayOpen => _awayPanel != null && _awayPanel.activeSelf;

        /// <summary>知らせの本文 (留守の長さ・速さ・売れた数・クレジット・完成度は進まないこと)。</summary>
        internal static string AwayText(LineOfflineReport r, bool sells)
        {
            string time = LineOffline.DurationText(r.AwaySeconds);
            string capped = r.Capped
                ? $"<color=#9BB6B4> (進むのは {LineOffline.DurationText(r.CapSeconds)}まで)</color>" : "";
            return $"留守にしていた時間　{time}{capped}\n" +
                   (r.Efficiency >= 0.5 - 1e-9 && r.Efficiency <= 0.5 + 1e-9 ? "<color=#9BB6B4>工場は、いつもの半分の速さで動いていた</color>\n" : $"<color=#9BB6B4>工場は、いつもの {r.Efficiency * 100:0}% の速さで動いていた</color>\n") +
                   (sells ? $"売れた数　<color=#46D6C8>{Num(Math.Floor(r.Sold))}個</color>　クレジット　<color=#FF8A3D>+{Num(Math.Floor(r.Earned))} Cr</color>\n" : "") +
                   $"途中の置き場に在庫が貯まっている\n" +
                   $"<color=#9BB6B4>船の完成度は留守の間は進まない（いま {r.Completion * 100:0}%）</color>";
        }
    }
}

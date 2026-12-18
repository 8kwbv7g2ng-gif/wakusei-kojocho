using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 新核の実績 (LineAchievements。28件 (盤面の4件を足した。変更前 24件。「もう一度」は #225 で無くした)、達成すると開拓データ +1〜25)。
    /// - 表示の更新 (Refresh) のたびに <see cref="LineAchievements.Check"/> を呼び、新しく達成した分をお知らせに出して保存する
    /// - 脱出の仕方の実績は脱出のときに Core が次の惑星へ足すので、着陸して画面を作り直したあとにお知らせを出す
    /// - 一覧は開拓ツリーの上の帯の「実績 n/28」から開く (7つの分類を3列に)
    /// 字体 (PixelMplus12) に ◈ が無いので、文字では「開拓データ +n」と書く。
    /// </summary>
    public sealed partial class LineGame
    {
        private const float AchW = 1560, AchH = 1000, AchColW = 480, AchRowH = 70, AchHeadH = 44;

        private GameObject _achPanel;
        private Button _achButton;
        private TextMeshProUGUI _achSummary;
        private readonly Dictionary<string, AchRowView> _achRows = new Dictionary<string, AchRowView>();
        /// <summary>脱出で新しく達成した実績 (着陸して画面を作り直したあとに知らせる)。</summary>
        private static readonly List<string> s_achAfterLand = new List<string>();

        private sealed class AchRowView
        {
            public Image Fill, Edge, Box;
            public TextMeshProUGUI Mark, Name, Cond, Reward, Progress;
        }

        private bool AchievementsOpen => _achPanel != null && _achPanel.activeSelf;

        // ================= 判定とお知らせ =================

        /// <summary>Refresh から: いつでも判定する実績を見て、新しく達成した分を知らせて保存する。</summary>
        private void CheckAchievements()
        {
            if (_s == null) return;
            var got = LineAchievements.Check(_s);
            // 案内のあいだは知らせを待たせる (案内の箱に重なるので。達成と保存はそのまま。Issue #167)
            if (TutorialHolding)
            {
                if (got.Count == 0) return;
                _achHeld.AddRange(got);
                Save();
                return;
            }
            if (_achHeld.Count > 0)
            {
                _achHeld.AddRange(got);
                got = new List<LineAchievementDef>(_achHeld);
                _achHeld.Clear();
                ToastAchievements(got);
                Save();
                return;
            }
            if (got.Count == 0) return;
            ToastAchievements(got);
            Save();
        }

        /// <summary>案内のあいだに達成して、知らせを待たせている実績 (Issue #167)。</summary>
        private readonly List<LineAchievementDef> _achHeld = new List<LineAchievementDef>();

        /// <summary>着陸のあと (画面を作り直した直後): 脱出のときに達成した実績を知らせる。</summary>
        private void ShowPendingAchievements()
        {
            if (s_achAfterLand.Count == 0) return;
            var list = new List<LineAchievementDef>();
            foreach (var id in s_achAfterLand)
            {
                var a = LineAchievements.Find(id);
                if (a != null) list.Add(a);
            }
            s_achAfterLand.Clear();
            if (list.Count > 0) ToastAchievements(list);
        }

        /// <summary>脱出の前後の状態を比べ、脱出で新しく達成した実績を覚えておく (着陸のあとに知らせる)。</summary>
        private static void RememberEscapeAchievements(LineState before, LineState after)
        {
            s_achAfterLand.Clear();
            if (before == null || after == null) return;
            foreach (var a in LineAchievements.All)
                if (LineAchievements.Has(after, a.Id) && !LineAchievements.Has(before, a.Id)) s_achAfterLand.Add(a.Id);
        }

        private void ToastAchievements(List<LineAchievementDef> got)
        {
            double sum = 0;
            foreach (var a in got) sum += a.Reward;
            string data = $"<color=#FFD36B>開拓データ +{sum:0}</color>";
            if (!LineFrontier.Unlocked(_s)) data += "<color=#9BB6B4>　(開拓ツリーが開くと使える)</color>";
            Sound(Sfx.Star);
            if (got.Count == 1)
                ShowToast($"★ 実績：{got[0].Name}", got[0].Condition, data, S.Gold, 3.6f);
            else
            {
                var names = new StringBuilder();
                for (int i = 0; i < got.Count; i++) names.Append(i > 0 ? "・" : "").Append(got[i].Name);
                ShowToast($"★ 実績を {got.Count}つ達成", names.ToString(), data, S.Gold, 4f);
            }
            // 開拓ツリー・実績の一覧を開いていても見えるように、その上へ出す (演出の層と同じ広さの _root へ移す)
            if (_toast != null && (FrontierOpen || AchievementsOpen))
            {
                _toast.SetParent(_root, false);
                _toast.SetAsLastSibling();
            }
            RefreshAchievementsButton();
        }

        // ================= 開拓ツリーの帯の入口 =================

        /// <summary>開拓ツリーの上の帯に「実績 n/28」(x は帯の中の左端)。</summary>
        private void BuildAchievementsButton(Transform top, float x, float w)
        {
            _achButton = S.Button(top, "OpenAchievements", "実績", S.ButtonKind.Chip, 20, () => { Sound(Sfx.Click); ShowAchievements(); }, _font);
            S.Place((RectTransform)_achButton.transform, x, 12, w, 48);
            RefreshAchievementsButton();
        }

        private void RefreshAchievementsButton()
        {
            if (_achButton == null || _s == null) return;
            var (done, total) = LineAchievements.Count(_s);
            S.SetLabel(_achButton, $"★ 実績 <color=#FFD36B>{done}</color>/{total}");
        }

        // ================= 一覧 =================

        private void BuildAchievementsPanel()
        {
            var scrim = S.Image(_root, "AchievementsDim", null, new Color(2 / 255f, 8 / 255f, 11 / 255f, 0.86f));
            scrim.raycastTarget = true;
            S.Stretch(scrim.rectTransform);
            _achPanel = scrim.gameObject;

            var panel = S.Panel(scrim.transform, "AchievementsPanel", S.PanelFill, S.Gold, 16);
            var prt = panel.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.sizeDelta = new Vector2(AchW, AchH);
            var b = panel.transform;

            var title = L(b, "Title", "★ 実績", 36, S.Gold);
            S.Place(title.rectTransform, 40, 22, 260, 52);
            _achSummary = L(b, "Summary", "", 24, S.Sub);
            S.Place(_achSummary.rectTransform, 250, 30, 900, 40);
            S.Fit(_achSummary, 14);
            var close = S.Button(b, "AchievementsClose", "× 閉じる", S.ButtonKind.Normal, 24, () => { Sound(Sfx.Click); CloseAchievements(); }, _font);
            S.Place((RectTransform)close.transform, AchW - 40 - 170, 20, 170, 52);

            // 3列 (9 + 9 + 10 行): 旅 + 開拓 / マージ + 盤面 / レア + 速さ + 脱出の仕方
            // (変更前: 旅 + 速さ / マージ + 脱出の仕方 / レア + 開拓。盤面の4件を足して、一番長い列を 10 行にそろえた。#293)
            LineAchievementGroup[][] cols =
            {
                new[] { LineAchievementGroup.Journey, LineAchievementGroup.Frontier },
                new[] { LineAchievementGroup.Merge, LineAchievementGroup.Board },
                new[] { LineAchievementGroup.Rare, LineAchievementGroup.Speed, LineAchievementGroup.Escape },
            };
            float gap = (AchW - 80 - 3 * AchColW) / 2f;
            for (int c = 0; c < cols.Length; c++)
            {
                float x = 40 + c * (AchColW + gap), y = 96;
                foreach (var g in cols[c])
                {
                    var head = L(b, "Head-" + g, LineAchievements.GroupName(g), 22, S.Teal);
                    head.characterSpacing = 8;
                    S.Place(head.rectTransform, x + 4, y + 6, AchColW, 32);
                    y += AchHeadH;
                    foreach (var a in LineAchievements.All)
                    {
                        if (a.Group != g) continue;
                        BuildAchievementRow(b, a, x, y);
                        y += AchRowH;
                    }
                    y += 14;
                }
            }
            _achPanel.SetActive(false);
        }

        private void BuildAchievementRow(Transform parent, LineAchievementDef a, float x, float y)
        {
            var v = new AchRowView();
            v.Fill = S.Image(parent, "Ach-" + a.Id, S.Cut(6), S.Cell);
            S.Place(v.Fill.rectTransform, x, y, AchColW, AchRowH - 8);
            var r = v.Fill.transform;
            v.Edge = S.Image(r, "Edge", S.CutRing(6, 1), S.Line);
            S.Stretch(v.Edge.rectTransform);
            v.Box = S.Image(r, "Box", S.CutRing(2, 2), S.Line);
            S.Place(v.Box.rectTransform, 14, 17, 28, 28);
            v.Mark = L(v.Box.transform, "Mark", "", 20, S.Bg, TextAlignmentOptions.Center);
            S.Stretch(v.Mark.rectTransform);
            v.Name = L(r, "Name", a.Name, 22, S.Text);
            S.Place(v.Name.rectTransform, 54, 4, 280, 30);
            S.Fit(v.Name, 14);
            v.Cond = L(r, "Cond", a.Condition, 16, S.Sub);
            S.Place(v.Cond.rectTransform, 54, 34, 300, 24);
            S.Fit(v.Cond, 11);
            v.Reward = L(r, "Reward", $"+{a.Reward:0}", 22, S.Gold, TextAlignmentOptions.Right);
            S.Place(v.Reward.rectTransform, AchColW - 126, 4, 112, 30);
            v.Progress = L(r, "Progress", "", 16, S.Sub, TextAlignmentOptions.Right);
            S.Place(v.Progress.rectTransform, AchColW - 126, 34, 112, 24);
            S.Fit(v.Progress, 11);
            _achRows[a.Id] = v;
        }

        private void ShowAchievements()
        {
            if (_achPanel == null || _s == null) return;
            _achPanel.SetActive(true);
            _achPanel.transform.SetAsLastSibling();
            RefreshAchievements();
        }

        private void CloseAchievements()
        {
            if (_achPanel != null) _achPanel.SetActive(false);
        }

        private void RefreshAchievements()
        {
            RefreshAchievementsButton();
            if (!AchievementsOpen || _s == null) return;
            var (done, total) = LineAchievements.Count(_s);
            double all = 0;
            foreach (var a in LineAchievements.All) all += a.Reward;
            _achSummary.text = $"達成 <color=#E8F3F1>{done}</color> / {total}　　もらった開拓データ <color=#FFD36B>{LineAchievements.Earned(_s):0}</color> / {all:0}";
            foreach (var a in LineAchievements.All)
            {
                if (!_achRows.TryGetValue(a.Id, out var v)) continue;
                bool has = LineAchievements.Has(_s, a.Id);
                v.Fill.color = has ? S.Hex(0x2A2614) : S.Cell;
                v.Edge.color = has ? S.Gold : S.Line;
                v.Box.sprite = has ? S.Cut(2) : S.CutRing(2, 2);
                v.Box.color = has ? S.Gold : S.Line;
                v.Mark.text = has ? "★" : "";
                v.Name.color = has ? S.Text : S.Sub;
                v.Reward.color = has ? S.Gold : S.Dim;
                if (has) v.Progress.text = "<color=#FFD36B>達成</color>";
                else if (a.Progress != null)
                {
                    var (now, goal) = a.Progress(_s);
                    v.Progress.text = $"{Math.Min(now, goal):0} / {goal:0}";
                }
                else v.Progress.text = a.OnEscape ? "脱出のとき" : "まだ";
            }
        }

        // ================= プローブ =================

        /// <summary>ach:open / close / check / grant:&lt;id&gt; (達成にして知らせる) / escape:&lt;id&gt; (着陸後のお知らせを真似る)。</summary>
        private void ProbeAchievements(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            if (a == "open") ShowAchievements();
            else if (a == "close") CloseAchievements();
            else if (a == "check") CheckAchievements();
            else if (a == "grant" && p.Length > 2)
            {
                var d = LineAchievements.Find(p[2]);
                if (d != null && !LineAchievements.Has(_s, d.Id))
                {
                    LineAchievements.Grant(_s, d);
                    ToastAchievements(new List<LineAchievementDef> { d });
                }
            }
            else if (a == "escape" && p.Length > 2)
            {
                s_achAfterLand.Clear();
                for (int i = 2; i < p.Length; i++) s_achAfterLand.Add(p[i]);
                ShowPendingAchievements();
            }
            RefreshAchievements();
        }

        private void AppendAchievementsProbe(StringBuilder sb)
        {
            var (done, total) = LineAchievements.Count(_s);
            sb.Append(",\"ach\":{\"done\":").Append(done).Append(",\"total\":").Append(total)
              .Append(",\"earned\":").Append(F(LineAchievements.Earned(_s)))
              .Append(",\"open\":").Append(AchievementsOpen ? "true" : "false").Append('}');
        }
    }
}

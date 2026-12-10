using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 依頼ボードと到達チャレンジの表示と操作 (第5弾、Issue #44)。GameUI の続き (partial)。
    /// - 右カラム「次の目標」の下に「依頼」のミニ表示 (いちばん進んでいる依頼1件と進捗バー)。タップで依頼ボードを開く
    /// - 依頼ボード (パネル): タブ2つ (依頼 / チャレンジ)。依頼は対象のアイコン・必要数・現在数・報酬・納品 / 見送るボタン
    /// - 生産の依頼の完了とチャレンジの達成はバナーで知らせる (目標達成などの大事なバナーを出している間は待つ)
    /// ルール (生成・進み・納品・報酬・見送り・チャレンジ) は Core の Quests / Challenges にあり、ここは表示と入力だけ。
    /// </summary>
    public sealed partial class GameUI
    {
        private static readonly Color QuestColor = new Color(0.55f, 0.85f, 1f);
        private static readonly Color ShortColor = new Color(1f, 0.62f, 0.42f);

        private sealed class QuestRowView
        {
            public TextMeshProUGUI Progress;
            public TextMeshProUGUI Note;
            public RectTransform Fill;
            public Button Deliver;
            public Button Reroll;
            public TextMeshProUGUI RerollLabel;
        }

        private Button _questMini;
        private TextMeshProUGUI _questMiniText;
        private RectTransform _questMiniFill;
        private GameObject _questPanel;
        private Transform _questList;
        private ScrollRect _questScroll;
        private Button _questTabQuests, _questTabChallenges;
        private TextMeshProUGUI _questTabChallengesLabel;
        private bool _questTabIsChallenges;
        private string _questPanelKey = "";
        private readonly List<QuestRowView> _questRows = new List<QuestRowView>();
        private readonly List<Quest> _pendingQuestBanners = new List<Quest>();
        private readonly List<Challenge> _pendingChallengeBanners = new List<Challenge>();

        private bool IsQuestPanelOpen() => _questPanel != null && _questPanel.activeSelf;

        // ---------------- 右カラムのミニ表示 ----------------

        /// <summary>「次の目標」の下の「依頼」のミニ表示 (カード全体がボタン)。</summary>
        private void BuildQuestMini(Transform rightBody)
        {
            var go = new GameObject("QuestMini", typeof(RectTransform));
            go.transform.SetParent(rightBody, false);
            var img = go.AddComponent<Image>();
            UiSkin.StyleCard(img);
            _questMini = go.AddComponent<Button>();
            _questMini.targetGraphic = img;
            _questMini.navigation = new Navigation { mode = Navigation.Mode.None };
            _questMini.onClick.AddListener(OpenQuestPanel);
            var vl = go.AddComponent<VerticalLayoutGroup>();
            vl.padding = new RectOffset(12, 12, 6, 8);
            vl.spacing = 4;
            vl.childControlWidth = true;
            vl.childControlHeight = true;
            vl.childForceExpandWidth = true;
            vl.childForceExpandHeight = false;
            _questMiniText = MakeText(go.transform, "", 19);
            _questMiniText.color = QuestColor;
            _questMiniText.raycastTarget = false;
            FitOneLine(_questMiniText, 13, 19);
            var bar = MakePanel(go.transform, new Color(0f, 0f, 0f, 0.45f));
            UiSkin.Round(bar.GetComponent<Image>(), 4);
            bar.GetComponent<Image>().raycastTarget = false;
            var ble = bar.AddComponent<LayoutElement>();
            ble.minHeight = ble.preferredHeight = 10;
            var fill = MakePanel(bar.transform, QuestColor);
            fill.GetComponent<Image>().raycastTarget = false;
            _questMiniFill = (RectTransform)fill.transform;
            SetAnchors(_questMiniFill, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1));
            go.SetActive(false);
        }

        private void RefreshQuestMini(GameState s)
        {
            if (_questMini == null) return;
            bool open = Quests.IsOpen(s);
            if (_questMini.gameObject.activeSelf != open) _questMini.gameObject.SetActive(open);
            if (!open) return;
            var q = Quests.MostAdvanced(s);
            int claim = Challenges.ClaimableCount(s);
            var sb = new StringBuilder("依頼  ");
            if (q != null) sb.Append(Quests.Title(q)).Append("  ").Append(Quests.ProgressText(s, q));
            else sb.Append("いまは無い");
            if (claim > 0) sb.Append($"  <color=#FFD27A>★ 受取 {claim}</color>");
            SetTextIfChanged(_questMiniText, sb.ToString());
            float r = q != null ? (float)Quests.Ratio(s, q) : 0f;
            _questMiniFill.anchorMax = new Vector2(r, 1f);
            bool showFill = r >= 0.005f;
            if (_questMiniFill.gameObject.activeSelf != showFill) _questMiniFill.gameObject.SetActive(showFill);
        }

        // ---------------- 定期の判定 (0.25 秒ごと) ----------------

        /// <summary>
        /// 依頼ボードを埋め、生産の依頼の完了とチャレンジの達成を調べてバナーで知らせる。
        /// 目標達成・実績などの大事なバナーを出している間は待ち、終わってから1本ずつ出す (重なったら1本にまとめる)。
        /// </summary>
        private void CheckQuests(GameState s)
        {
            if (Quests.IsOpen(s))
            {
                Quests.EnsureBoard(s);
                var done = Quests.CompleteReady(s);
                if (done.Count > 0)
                {
                    _pendingQuestBanners.AddRange(done);
                    foreach (var q in done) if (q.RewardOrnament >= 0) MaybeQueueOrnamentHint(s);
                }
                _pendingChallengeBanners.AddRange(Challenges.Check(s));
            }
            RefreshQuestMini(s);
            if (IsQuestPanelOpen()) RefreshQuestPanel();
            if (Time.time < _importantBannerUntil) return;
            if (_pendingQuestBanners.Count > 0)
            {
                ShowBanner($"{Glyph.Sparkle} {Quests.BannerText(_pendingQuestBanners)}", 4f, important: true);
                Sound(Sfx.Purchase);
                _pendingQuestBanners.Clear();
            }
            else if (_pendingChallengeBanners.Count > 0)
            {
                ShowBanner($"{Glyph.Sparkle} {Challenges.BannerText(_pendingChallengeBanners)}", 4f, important: true);
                Sound(Sfx.Fanfare);
                _pendingChallengeBanners.Clear();
            }
        }

        // ---------------- 依頼ボード (パネル) ----------------

        private void BuildQuestPanel(Transform root)
        {
            _questPanel = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)_questPanel.transform, new Vector2(0.2f, 0.04f), new Vector2(0.8f, 0.96f), Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(_questPanel, PanelColor, OverlayPanelAlpha);
            var layout = _questPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(OverlayPad, OverlayPad, OverlayPad, OverlayPad);
            layout.spacing = 9;
            layout.childForceExpandHeight = false;
            MakeText(_questPanel.transform, "依頼ボード", 30);
            var desc = MakeText(_questPanel.transform,
                $"発注元：{Quests.Issuer}。依頼は同時に{Quests.BoardSize}件まで。終えると新しい依頼が届く (「見送る」は{Quests.RerollCooldownSeconds / 60:0}分に1回)。\n" +
                "チャレンジは一回きりの大きな目標。達成したらここで報酬を受け取る", 16);
            desc.color = DimTextColor;

            var tabs = new GameObject("QuestTabs", typeof(RectTransform));
            tabs.transform.SetParent(_questPanel.transform, false);
            var th = tabs.AddComponent<HorizontalLayoutGroup>();
            th.spacing = 10;
            th.childControlWidth = true;
            th.childControlHeight = true;
            th.childForceExpandWidth = true;
            th.childForceExpandHeight = false;
            _questTabQuests = MakeButton(tabs.transform, "依頼", AccentTeal, () => SetQuestTab(false), 20, 46);
            _questTabChallenges = MakeButton(tabs.transform, "チャレンジ", CellColor, () => SetQuestTab(true), 20, 46);
            _questTabChallengesLabel = _questTabChallenges.GetComponentInChildren<TextMeshProUGUI>();

            _questList = MakeScrollList(_questPanel.transform, 8, out _questScroll);
            MakeButton(_questPanel.transform, "閉じる", CellColor, CloseQuestPanel, 20, 48);
            _questPanel.SetActive(false);
        }

        private void OpenQuestPanel()
        {
            if (_questPanel == null || State == null) return;
            CancelAttach(silent: true);
            HideTooltip();
            // パネルは同時に1枚だけ
            if (_upgradePanel != null) _upgradePanel.SetActive(false);
            if (_ornamentPanel != null) _ornamentPanel.SetActive(false);
            // 受け取れるチャレンジがあればそちらのタブで開く
            _questTabIsChallenges = Challenges.ClaimableCount(State) > 0;
            _questPanelKey = "";
            RefreshQuestPanel();
            _questPanel.SetActive(true);
            ScrollToTop(_questScroll);
            _questPanel.transform.SetAsLastSibling();
            if (_tooltip != null) _tooltip.SetAsLastSibling();
        }

        private void CloseQuestPanel()
        {
            if (_questPanel != null) _questPanel.SetActive(false);
        }

        private void SetQuestTab(bool challenges)
        {
            _questTabIsChallenges = challenges;
            _questPanelKey = "";
            RefreshQuestPanel();
            ScrollToTop(_questScroll);
        }

        /// <summary>中身が変わったら作り直し、変わっていなければ数字とボタンの状態だけ更新する (押している最中のボタンを消さない)。</summary>
        private void RefreshQuestPanel()
        {
            var s = State;
            if (s == null || _questList == null) return;
            int claim = Challenges.ClaimableCount(s);
            _questTabQuests.GetComponent<Image>().color = _questTabIsChallenges ? CellColor : AccentTeal;
            _questTabChallenges.GetComponent<Image>().color = _questTabIsChallenges ? AccentTeal : CellColor;
            SetTextIfChanged(_questTabChallengesLabel, claim > 0 ? $"チャレンジ ★{claim}" : "チャレンジ");

            string key = PanelKey(s);
            if (key != _questPanelKey)
            {
                _questPanelKey = key;
                foreach (Transform child in _questList) Destroy(child.gameObject);
                _questRows.Clear();
                if (_questTabIsChallenges) BuildChallengeRows(s);
                else BuildQuestRows(s);
            }
            if (!_questTabIsChallenges) UpdateQuestRows(s);
        }

        private string PanelKey(GameState s)
        {
            var sb = new StringBuilder(_questTabIsChallenges ? "C" : "Q");
            if (_questTabIsChallenges)
            {
                foreach (var c in Challenges.All)
                    sb.Append(Challenges.IsClaimed(s, c) ? '2' : Challenges.IsReached(s, c) ? '1' : '0');
            }
            else
            {
                sb.Append(Quests.IsOpen(s) ? 'o' : 'x');
                foreach (var q in s.Quests) sb.Append('|').Append((int)q.Kind).Append(':').Append((int)q.Target).Append(':').Append(q.Amount).Append(':').Append(q.RewardCredits);
            }
            return sb.ToString();
        }

        private void BuildQuestRows(GameState s)
        {
            if (!Quests.IsOpen(s))
            {
                MakeText(_questList, "チュートリアルを終えると、司令部から依頼が届く。", 18);
                return;
            }
            if (s.Quests.Count == 0) MakeText(_questList, "いまは依頼が無い。", 18);
            for (int i = 0; i < s.Quests.Count; i++) _questRows.Add(BuildQuestCard(s, i));
        }

        private QuestRowView BuildQuestCard(GameState s, int index)
        {
            var q = s.Quests[index];
            var card = MakeCard(_questList, 6);
            var v = new QuestRowView();

            var head = new GameObject("Head", typeof(RectTransform));
            head.transform.SetParent(card, false);
            var hh = head.AddComponent<HorizontalLayoutGroup>();
            hh.spacing = 12;
            hh.childAlignment = TextAnchor.MiddleLeft;
            hh.childControlWidth = true;
            hh.childControlHeight = true;
            hh.childForceExpandWidth = false;
            hh.childForceExpandHeight = false;
            var iconGo = new GameObject("Icon", typeof(RectTransform));
            iconGo.transform.SetParent(head.transform, false);
            var icon = iconGo.AddComponent<Image>();
            var sprite = IconLibrary.Resource(q.Target);
            icon.sprite = sprite != null ? sprite : UiSkin.Circle();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var ile = iconGo.AddComponent<LayoutElement>();
            ile.minWidth = ile.preferredWidth = 40;
            ile.minHeight = ile.preferredHeight = 40;
            var title = MakeText(head.transform, Quests.Title(q), 22);
            title.fontStyle = FontStyles.Bold;
            title.raycastTarget = false;
            title.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            FitOneLine(title, 15, 22);
            var tag = MakeText(head.transform, q.Kind == QuestKind.Deliver ? "納品" : "生産", 17, TextAlignmentOptions.Right);
            tag.color = QuestColor;
            tag.raycastTarget = false;

            var barRow = new GameObject("Bar", typeof(RectTransform));
            barRow.transform.SetParent(card, false);
            var bh = barRow.AddComponent<HorizontalLayoutGroup>();
            bh.spacing = 10;
            bh.childAlignment = TextAnchor.MiddleLeft;
            bh.childControlWidth = true;
            bh.childControlHeight = true;
            bh.childForceExpandWidth = false;
            bh.childForceExpandHeight = false;
            var bar = MakePanel(barRow.transform, new Color(0f, 0f, 0f, 0.45f));
            UiSkin.Round(bar.GetComponent<Image>(), 4);
            bar.GetComponent<Image>().raycastTarget = false;
            var ble = bar.AddComponent<LayoutElement>();
            ble.minHeight = ble.preferredHeight = 14;
            ble.flexibleWidth = 1;
            var fill = MakePanel(bar.transform, QuestColor);
            fill.GetComponent<Image>().raycastTarget = false;
            v.Fill = (RectTransform)fill.transform;
            SetAnchors(v.Fill, Vector2.zero, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -1));
            v.Progress = MakeText(barRow.transform, "", 19, TextAlignmentOptions.Right);
            v.Progress.raycastTarget = false;
            v.Progress.gameObject.AddComponent<LayoutElement>().minWidth = 120;

            v.Note = MakeText(card, "", 16);
            v.Note.raycastTarget = false;
            var reward = MakeText(card, $"報酬: {Quests.RewardText(q)}", 18);
            reward.color = new Color(1f, 0.92f, 0.55f);
            reward.raycastTarget = false;

            var buttons = new GameObject("Buttons", typeof(RectTransform));
            buttons.transform.SetParent(card, false);
            var bth = buttons.AddComponent<HorizontalLayoutGroup>();
            bth.spacing = 10;
            bth.childAlignment = TextAnchor.MiddleRight;
            bth.childControlWidth = true;
            bth.childControlHeight = true;
            bth.childForceExpandWidth = false;
            bth.childForceExpandHeight = false;
            var spacer = new GameObject("Spacer", typeof(RectTransform));
            spacer.transform.SetParent(buttons.transform, false);
            spacer.AddComponent<LayoutElement>().flexibleWidth = 1;
            int captured = index;
            if (q.Kind == QuestKind.Deliver)
            {
                v.Deliver = MakeButton(buttons.transform, "納品する", AccentTeal, () => OnDeliver(captured), 18, 42);
                SetMinWidth(v.Deliver, 150, flexible: false);
            }
            v.Reroll = MakeButton(buttons.transform, "見送る", CellColor, () => OnReroll(captured), 18, 42);
            SetMinWidth(v.Reroll, 150, flexible: false);
            v.RerollLabel = v.Reroll.GetComponentInChildren<TextMeshProUGUI>();
            return v;
        }

        private void UpdateQuestRows(GameState s)
        {
            for (int i = 0; i < _questRows.Count && i < s.Quests.Count; i++)
            {
                var q = s.Quests[i];
                var v = _questRows[i];
                SetTextIfChanged(v.Progress, Quests.ProgressText(s, q));
                float r = (float)Quests.Ratio(s, q);
                v.Fill.anchorMax = new Vector2(r, 1f);
                if (v.Fill.gameObject.activeSelf != r >= 0.005f) v.Fill.gameObject.SetActive(r >= 0.005f);
                string note;
                if (q.Kind == QuestKind.Deliver)
                {
                    double lack = Quests.Shortfall(s, q);
                    note = lack > 0 ? $"<color=#FF9E6B>在庫が {Quests.Count(lack)} 個足りない</color>" : "在庫から一括で渡せる";
                    bool can = Quests.CanDeliver(s, i);
                    if (v.Deliver.interactable != can) v.Deliver.interactable = can;
                }
                else note = "受注してから作った数 (届いたら自動で報酬)";
                SetTextIfChanged(v.Note, note);
                bool reroll = Quests.CanReroll(s);
                if (v.Reroll.interactable != reroll) v.Reroll.interactable = reroll;
                SetTextIfChanged(v.RerollLabel, reroll ? "見送る" : $"見送る ({Quests.CooldownText(s)})");
            }
        }

        private void OnDeliver(int index)
        {
            var s = State;
            if (s == null) return;
            var q = Quests.TryDeliver(s, index);
            if (q == null)
            {
                Sound(Sfx.Fail);
                return;
            }
            ShowBanner($"{Glyph.Sparkle} {Quests.BannerText(new[] { q })}", 4f, important: true);
            Sound(Sfx.Purchase);
            if (q.RewardOrnament >= 0) MaybeQueueOrnamentHint(s);
            _questPanelKey = "";
            RefreshQuestPanel();
            RefreshQuestMini(s);
            RefreshResources(force: true);
        }

        private void OnReroll(int index)
        {
            var s = State;
            if (s == null) return;
            if (!Quests.TryReroll(s, index))
            {
                Sound(Sfx.Fail);
                return;
            }
            Sound(Sfx.Tap);
            _questPanelKey = "";
            RefreshQuestPanel();
            RefreshQuestMini(s);
        }

        private void BuildChallengeRows(GameState s)
        {
            foreach (var c in Challenges.All)
            {
                var card = MakeCard(_questList, 4);
                bool claimed = Challenges.IsClaimed(s, c), reached = Challenges.IsReached(s, c);
                var head = new GameObject("Head", typeof(RectTransform));
                head.transform.SetParent(card, false);
                var hh = head.AddComponent<HorizontalLayoutGroup>();
                hh.spacing = 12;
                hh.childAlignment = TextAnchor.MiddleLeft;
                hh.childControlWidth = true;
                hh.childControlHeight = true;
                hh.childForceExpandWidth = false;
                hh.childForceExpandHeight = false;
                var col = new GameObject("Text", typeof(RectTransform));
                col.transform.SetParent(head.transform, false);
                var cv = col.AddComponent<VerticalLayoutGroup>();
                cv.spacing = 2;
                cv.childControlWidth = true;
                cv.childControlHeight = true;
                cv.childForceExpandWidth = true;
                cv.childForceExpandHeight = false;
                col.AddComponent<LayoutElement>().flexibleWidth = 1;
                var name = MakeText(col.transform, c.Name, 20);
                name.fontStyle = FontStyles.Bold;
                name.color = claimed ? DimTextColor : reached ? new Color(1f, 0.85f, 0.45f) : TextColor;
                name.raycastTarget = false;
                var prog = MakeText(col.transform, Challenges.ProgressText(s, c), 16);
                prog.color = DimTextColor;
                prog.raycastTarget = false;
                var reward = MakeText(col.transform, $"報酬: {Challenges.RewardText(c)}", 16);
                reward.color = new Color(1f, 0.92f, 0.55f);
                reward.raycastTarget = false;
                string label = claimed ? "受取済み" : reached ? "受け取る" : "未達成";
                var captured = c.Id;
                var btn = MakeButton(head.transform, label, reached && !claimed ? AccentOrange : CellColor, () => OnClaim(captured), 18, 42);
                SetMinWidth(btn, 140, flexible: false);
                btn.interactable = reached && !claimed;
            }
        }

        private void OnClaim(string id)
        {
            var s = State;
            if (s == null) return;
            var c = Challenges.Find(id);
            if (c == null || !Challenges.TryClaim(s, id, out var orn))
            {
                Sound(Sfx.Fail);
                return;
            }
            string extra = orn.HasValue ? $"「{orn.Value.Name}」" : "";
            ShowBanner($"{Glyph.Sparkle} チャレンジの報酬：「{c.Name}」 {Challenges.RewardText(c)} {extra}".TrimEnd(), 5f, important: true);
            Sound(Sfx.Fanfare);
            if (orn.HasValue) MaybeQueueOrnamentHint(s);
            _questPanelKey = "";
            RefreshQuestPanel();
            RefreshQuestMini(s);
        }

        /// <summary>確かめ用 (touchprobe): 依頼ボードの状態の一言。</summary>
        private string ProbeQuestJson()
        {
            var s = State;
            if (s == null) return "null";
            var sb = new StringBuilder("{");
            sb.Append("\"open\":").Append(Quests.IsOpen(s) ? "true" : "false");
            sb.Append(",\"count\":").Append(s.Quests.Count);
            sb.Append(",\"panel\":").Append(IsQuestPanelOpen() ? "true" : "false");
            sb.Append(",\"tab\":\"").Append(_questTabIsChallenges ? "challenge" : "quest").Append('"');
            sb.Append(",\"mini\":").Append(_questMini != null && _questMini.gameObject.activeInHierarchy ? "true" : "false");
            sb.Append(",\"claimable\":").Append(Challenges.ClaimableCount(s));
            sb.Append('}');
            return sb.ToString();
        }
    }
}

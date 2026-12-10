using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 誤操作の防止と案内。GameUI の続き (partial)。
    /// - 船部品が必要数に届いた瞬間のバナーと、その組立機へのレシピ切替の促し (生産は止めない)
    /// - 高額設備の撤去の2段階確認 (右クリック・撤去ボタン共通)
    /// - Esc / Android の戻るボタンの階層 (パネルを閉じる → モードを解除 → 終了の確認)
    /// ルール (完了の判定・切替先・確認が要る設備) は Core にあり、ここは表示と入力だけ。
    /// </summary>
    public sealed partial class GameUI
    {
        // ---------------- 船部品の完成 ----------------

        private const string SwitchFrameName = "SwitchFrame";
        private static readonly Color SwitchFrameColor = new Color(0.56f, 0.84f, 0.81f, 1f); // 内訳の「完了」の色 (#8FD6CF)
        private const float CompletionBannerSeconds = 6f;

        private readonly ShipPartCompletionTracker _completionTracker = new ShipPartCompletionTracker();
        // 必要数に届いた船部品 -> 切替先のおすすめ (0.25 秒ごとに作り直す。マスごとに内訳を計算し直さないため)
        private readonly Dictionary<ResourceId, ResourceId> _switchSuggest = new Dictionary<ResourceId, ResourceId>();
        private float _importantBannerUntil; // この時刻までは「ライン復旧！」などの軽いバナーで上書きしない

        private void ShowBanner(string text, float seconds, bool important = false)
        {
            _bannerText = text;
            _bannerUntil = Time.time + seconds;
            if (important) _importantBannerUntil = _bannerUntil;
        }

        private void RefreshSwitchSuggestions(GameState s)
        {
            _switchSuggest.Clear();
            foreach (var part in FactorySim.ShipRequirementBreakdown(s))
            {
                if (!part.Done) continue;
                var to = FactorySim.SuggestRecipeSwitch(s, part.Part);
                if (to.HasValue) _switchSuggest[part.Part] = to.Value;
            }
        }

        /// <summary>この設備に勧めるレシピ切替先 (組立機が必要数に届いた船部品を作っているときだけ)。</summary>
        private ResourceId? SwitchSuggestion(PlacedFacility f)
        {
            if (f == null || f.Kind != FacilityKind.Assembler || !f.Recipe.HasValue) return null;
            return _switchSuggest.TryGetValue(f.Recipe.Value, out var to) ? to : (ResourceId?)null;
        }

        /// <summary>マスの状態欄に出す一言 (切替を勧めるときだけ)。</summary>
        private string SwitchHint(PlacedFacility f) => SwitchSuggestion(f).HasValue ? "必要数到達→切替" : "";

        /// <summary>
        /// 船部品が必要数に届いた瞬間にバナーで知らせる。まだ未完成の部品があれば切替先も添える
        /// (ロケット部品・船体パネルの片方だけが届いたときも同じ)。全部届いたら脱出の案内にする。
        /// </summary>
        private void CheckShipPartCompletion(GameState s)
        {
            var newly = _completionTracker.Poll(s);
            if (newly.Count == 0) return;
            if (FactorySim.CanEscape(s))
            {
                ShowBanner("船の部品がすべて揃った！「脱出する」で次の惑星へ", CompletionBannerSeconds, important: true);
                Sound(Sfx.Fanfare);
                return;
            }
            var names = new List<string>();
            foreach (var id in newly) names.Add(ResourceCatalog.All[id].Name);
            var to = FactorySim.SuggestRecipeSwitch(s, newly[0]);
            string next = to.HasValue
                ? $"作っている組立機は「{ResourceCatalog.All[to.Value].Name}」へのレシピ切替がおすすめ (枠の付いた組立機)。"
                : "";
            ShowBanner($"{string.Join("・", names)}が必要数に届いた！ {next}作り続けた分は通常の製品として出荷される",
                CompletionBannerSeconds, important: true);
        }

        // ---------------- 撤去の確認 ----------------

        private const float RemoveConfirmSeconds = 3f;
        private int _removeArmCell = -1;
        private float _removeArmUntil = -1f;

        private bool IsRemoveArmed(int cell) => _removeArmCell == cell && Time.time <= _removeArmUntil;

        /// <summary>確認待ちの時間切れ: 撤去ボタンの文言を戻す。</summary>
        private void ExpireRemoveArm()
        {
            if (_removeArmCell < 0 || Time.time <= _removeArmUntil) return;
            int cell = _removeArmCell;
            _removeArmCell = -1;
            if (_selectedCell == cell) RefreshInfo();
        }

        private void CancelRemoveArm()
        {
            if (_removeArmCell < 0) return;
            int cell = _removeArmCell;
            _removeArmCell = -1;
            if (_selectedCell == cell) RefreshInfo();
        }

        /// <summary>
        /// 撤去の入口 (右クリック・撤去ボタン共通)。高額な設備 (FactorySim.RemovalNeedsConfirm) は
        /// 1回目で確認待ちにして、数秒以内に同じ設備へもう一度で撤去する。安い設備は即撤去。
        /// again は確認の文言に入れる操作名 (例: 「もう一度右クリック」)。撤去したら true。
        /// </summary>
        private bool RequestRemove(int cell, string again)
        {
            var s = State;
            if (s == null || !s.Facilities.TryGetValue(cell, out var fac)) return false;
            string name = KindName(fac.Kind) + (fac.Recipe.HasValue ? $" ({ResourceCatalog.All[fac.Recipe.Value].Name})" : "");
            if (FactorySim.RemovalNeedsConfirm(fac) && !IsRemoveArmed(cell))
            {
                _removeArmCell = cell;
                _removeArmUntil = Time.time + RemoveConfirmSeconds;
                ShowBanner($"{again}で撤去: {name}  戻るのは {NumFormat.Jp(fac.PaidAmount / 2)} Cr (払った額の50%。強化費は戻らない)",
                    RemoveConfirmSeconds);
                if (_selectedCell == cell) RefreshInfo(); // 撤去ボタンの文言を「もう一度で撤去」に
                return false;
            }
            _removeArmCell = -1;
            double refund = RemoveFacility(cell);
            if (refund < 0) return false;
            HideTooltip();
            ShowBanner($"撤去: {name}  +{NumFormat.Jp(refund)} Cr (払った額の50%)", 2f);
            Sound(Sfx.Remove);
            return true;
        }

        // ---------------- Esc / 戻るボタン ----------------

        /// <summary>Esc / 戻るボタン1回でやること (上から1つだけ)。</summary>
        internal enum BackAction
        {
            CloseQuitDialog, CloseSharedPanel, CloseReport, CloseUpgrade, CloseOrnaments, // ① 開いているパネルを閉じる
            CancelBuildMode, CancelAttach, CancelConfirm, HideCursor,    // ② モードを解除する
            AskQuit,                                             // ③ 終了の確認を出す
            None                                                 // 終了できない環境 (WebGL・iOS) で何も開いていない
        }

        /// <summary>
        /// Esc / 戻るの階層: ① パネル (終了の確認・設定/実績・不在中レポート・アップグレード・装飾品) を閉じる
        /// → ② 配置モード・装飾品の装着モード・撤去や脱出の確認待ち・キーボードのカーソルを解除 → ③ 終了の確認を出す。
        /// 設定と実績のパネルはほかのパネルより手前に出るので、終了の確認の次に閉じる。
        /// </summary>
        internal static BackAction ResolveBack(bool quitDialogOpen, bool reportOpen, bool upgradeOpen,
            bool buildMode, bool confirmArmed, bool cursorVisible, bool quitSupported,
            bool ornamentPanelOpen = false, bool attachMode = false, bool sharedPanelOpen = false)
        {
            if (quitDialogOpen) return BackAction.CloseQuitDialog;
            if (sharedPanelOpen) return BackAction.CloseSharedPanel;
            if (reportOpen) return BackAction.CloseReport;
            if (upgradeOpen) return BackAction.CloseUpgrade;
            if (ornamentPanelOpen) return BackAction.CloseOrnaments;
            if (buildMode) return BackAction.CancelBuildMode;
            if (attachMode) return BackAction.CancelAttach;
            if (confirmArmed) return BackAction.CancelConfirm;
            if (cursorVisible) return BackAction.HideCursor;
            return quitSupported ? BackAction.AskQuit : BackAction.None;
        }

        /// <summary>
        /// アプリを自分で閉じてよい環境か。WebGL は Application.Quit が効かず、iOS は自分で終了しない決まりなので出さない。
        /// </summary>
        private static bool QuitSupported()
            => Application.platform != RuntimePlatform.WebGLPlayer && Application.platform != RuntimePlatform.IPhonePlayer;

        private bool IsQuitDialogOpen() => _quitPanel != null && _quitPanel.activeSelf;

        /// <summary>Esc (PC) / 戻るボタン (Android。旧 Input Manager では Esc として届く)。</summary>
        private void OnEscapeKey()
        {
            // 惑星の命名ダイアログ (いちばん手前) は Esc で閉じるだけ (名前は変えない)
            if (IsNamePanelOpen()) { CloseNamePanel(); return; }
            bool armed = (_removeArmCell >= 0 && Time.time <= _removeArmUntil) || Time.time <= _escapeArmUntil;
            switch (ResolveBack(IsQuitDialogOpen(), _reportPanel != null && _reportPanel.activeSelf,
                        _upgradePanel != null && _upgradePanel.activeSelf, _buildMode, armed, _cursorVisible, QuitSupported(),
                        IsOrnamentPanelOpen() || IsQuestPanelOpen(), IsAttachMode, IsSharedPanelOpen()))
            {
                case BackAction.CloseQuitDialog: _quitPanel.SetActive(false); break;
                case BackAction.CloseSharedPanel: CloseTopSharedPanel(); break;
                case BackAction.CloseReport: _reportPanel.SetActive(false); break;
                case BackAction.CloseUpgrade: _upgradePanel.SetActive(false); break;
                case BackAction.CloseOrnaments: _ornamentPanel.SetActive(false); CloseQuestPanel(); break; // 依頼ボードも同じ段で閉じる
                case BackAction.CancelBuildMode: CancelBuildMode(); break;
                case BackAction.CancelAttach: CancelAttach(); break;
                case BackAction.CancelConfirm:
                    CancelRemoveArm();
                    _escapeArmUntil = -1;
                    ShowBanner("確認を取り消した", 1.5f);
                    break;
                case BackAction.HideCursor:
                    _cursorVisible = false;
                    RefreshSelectionVisuals();
                    break;
                case BackAction.AskQuit: OpenQuitDialog(); break;
            }
        }

        private GameObject _quitPanel;

        private void BuildQuitPanel(Transform root)
        {
            _quitPanel = MakePanel(root, PanelColor);
            SetAnchors((RectTransform)_quitPanel.transform, new Vector2(0.33f, 0.35f), new Vector2(0.67f, 0.65f), Vector2.zero, Vector2.zero);
            UiSkin.StylePanel(_quitPanel, PanelColor, OverlayPanelAlpha);
            var layout = _quitPanel.AddComponent<VerticalLayoutGroup>();
            // 21:9 では枠の高さが 259 しかないので、余白は他のオーバーレイと同じまでに留める
            layout.padding = new RectOffset(OverlayPad, OverlayPad, OverlayPad, OverlayPad); // 変更前 20
            layout.spacing = 12; // 変更前 10
            layout.childForceExpandHeight = false;
            MakeText(_quitPanel.transform, "ゲームを終了しますか？", 28, TextAlignmentOptions.Center);
            MakeText(_quitPanel.transform, "進行は保存されます。終了中も工場はオフラインで動きます", 18, TextAlignmentOptions.Center);
            MakeButton(_quitPanel.transform, "終了する", AccentOrange, QuitGame, 20, 52);
            MakeButton(_quitPanel.transform, "続ける", AccentTeal, () => _quitPanel.SetActive(false), 20, 52);
            _quitPanel.SetActive(false);
        }

        private void OpenQuitDialog()
        {
            if (_quitPanel == null) return;
            HideTooltip();
            _quitPanel.SetActive(true);
            _quitPanel.transform.SetAsLastSibling();
        }

        private void QuitGame()
        {
            if (bootstrap != null) bootstrap.SaveNow(); // 遊んでいるスロットとプロフィール (タイトル画面では何もしない)
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---------------- 一度だけの案内 (その場ヒント) ----------------

        /// <summary>案内1件: 文面と、閉じるボタンの文言・押したときの導線 (無ければ閉じるだけ)。</summary>
        private sealed class Hint
        {
            public string Text;
            public string ButtonLabel = "わかった";
            public System.Action OnClose;
            public bool Urgent; // チュートリアルの途中でも待たずに出す (セーブの知らせ)
        }

        // 出す順に積む。チュートリアルの吹き出しを借りて1件ずつ出し、ボタンで閉じる
        private readonly Queue<Hint> _hintQueue = new Queue<Hint>();
        private Hint _hintOpen; // 表示中の案内 (無ければ null)
        private TextMeshProUGUI _tutorialAckLabel;

        /// <summary>
        /// 案内を1件積む。表示済みフラグの管理は呼び出し側 (セーブに持つ)。
        /// urgent はチュートリアルの途中でも待たずに出し、待っている案内より先に並べる (セーブの知らせだけが使う)。
        /// </summary>
        private void QueueHint(string text, string buttonLabel = null, System.Action onClose = null, bool urgent = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            var hint = new Hint { Text = text, ButtonLabel = buttonLabel ?? "わかった", OnClose = onClose, Urgent = urgent };
            if (!urgent)
            {
                _hintQueue.Enqueue(hint);
                return;
            }
            var waiting = _hintQueue.ToArray();
            _hintQueue.Clear();
            _hintQueue.Enqueue(hint);
            foreach (var h in waiting) _hintQueue.Enqueue(h);
        }

        /// <summary>
        /// 案内をチュートリアルが終わるまで待たせるか。途中 (導入〜整備の説明) は吹き出しの指示と進み具合
        /// (「いま 40/60 Cr」) を隠さないよう待つ。急ぎの案内 (セーブの知らせ) だけは待たない。
        /// 第10弾レビュー: 手掘り300回までに必ず出る最初の装飾品の案内が、チュートリアルの途中 (採掘機をポートに繋ぐあたり) で
        /// 吹き出しを乗っ取り、指示と進み具合が「わかった」を押すまで見えなくなっていた。まだ付ける設備も無いうちに
        /// 付け方を説明していた。見つけたことはその場のバナーで知らせ、付け方の案内はチュートリアルの後に出す。
        /// </summary>
        internal static bool HintWaitsForTutorial(TutorialStep step, bool urgent)
            => !urgent && step != TutorialStep.Done && step != TutorialStep.EscapeReady;

        /// <summary>
        /// 一度だけの案内 (ごほうびゲージ・在庫・初めての脱出) を調べて積む。
        /// 案内を出している間・待っている間は調べない (1件ずつ出し、表示済みは出すと決めた時点でセーブに残る)。
        /// </summary>
        private void CheckOneTimeHints(GameState s)
        {
            // チュートリアルの間は吹き出しに出せない (HintWaitsForTutorial)。ここで取り出すと表示済みになったまま待つので、
            // その間にアプリを閉じると案内が出ないまま失われる。チュートリアルが終わってから調べる
            if (_hintOpen != null || _hintQueue.Count > 0 || HintWaitsForTutorial(s.TutorialStep, urgent: false)) return;
            // チュートリアルの間に見つけていた最初の装飾品の付け方 (見つけた時点では積まずに待っていた)
            if (s.HasFoundOrnament && !s.OrnamentHintShown)
            {
                MaybeQueueOrnamentHint(s);
                return;
            }
            string id = OneTimeHints.TakeDue(s);
            if (id == null) return;
            if (id == OneTimeHints.FirstEscape)
                QueueHint(OneTimeHints.Lines[id], "開拓ツリーを開く", OpenFrontierTreePanel); // 開拓ツリーはアップグレード画面のタブ
            else
                QueueHint(OneTimeHints.Lines[id]);
        }

        /// <summary>
        /// 中間目標の達成を調べ、達成したらバナーで知らせる (星のかけらは Core が渡す)。
        /// 同時に複数達成したとき (版4以前のセーブを読んだ直後など) は1本のバナーにまとめる
        /// (1件ずつ出すと最後の1件で上書きされ、ほかの達成と報酬が見えなかった)。
        /// </summary>
        private void CheckMilestones(GameState s)
        {
            var reached = Milestones.CheckAndReward(s);
            if (reached.Count == 0) return;
            ShowBanner(MilestoneBannerText(reached), 4f + 1.5f * (reached.Count - 1), important: true);
            Sound(Sfx.Fanfare);
        }

        internal static string MilestoneBannerText(IReadOnlyList<Milestone> reached)
        {
            int stars = 0;
            var titles = new List<string>();
            foreach (var m in reached) { stars += m.StarReward; titles.Add($"「{m.Title}」"); }
            return $"{Glyph.Sparkle} 目標達成！{string.Join("", titles)}  星のかけら +{stars}";
        }

        /// <summary>
        /// 吹き出しに案内を出すか。出していれば true (RefreshTutorial はそれ以上何もしない)。
        /// チュートリアルの間は待つ (急ぎの案内を除く。HintWaitsForTutorial)。
        /// </summary>
        private bool ShowHintIfAny(GameState s)
        {
            if (_hintOpen == null)
            {
                if (_hintQueue.Count == 0 || HintWaitsForTutorial(s.TutorialStep, _hintQueue.Peek().Urgent)) return false;
                _hintOpen = _hintQueue.Dequeue();
            }
            _tutorialBubble.SetActive(true);
            _tutorialText.text = _hintOpen.Text;
            if (_tutorialAckLabel != null) _tutorialAckLabel.text = _hintOpen.ButtonLabel;
            _tutorialAckButton.gameObject.SetActive(true);
            return true;
        }

        /// <summary>ボタンで案内を閉じる (導線があれば続けて開く)。閉じたら true。</summary>
        private bool CloseHint()
        {
            if (_hintOpen == null) return false;
            var closing = _hintOpen;
            _hintOpen = null;
            if (_tutorialAckLabel != null) _tutorialAckLabel.text = "わかった";
            closing.OnClose?.Invoke();
            return true;
        }
    }
}

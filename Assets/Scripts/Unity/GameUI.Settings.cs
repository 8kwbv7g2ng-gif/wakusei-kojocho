using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 右カラムの下端: バージョン表示と「セーブを消して最初から」(テスター配布の準備)。
    /// バージョンは「どの版で起きた問題か」を報告で分かるようにするため、常に小さく出す。
    /// </summary>
    public partial class GameUI
    {
        // 撤去・脱出と同じ流儀の2段階確認 (1回目で文言が変わり、この秒数以内にもう一度で実行)
        private const float ResetConfirmSeconds = 4f;
        private const string ResetLabel = "セーブを消して最初から";
        private const string ResetArmedLabel = "もう一度押すと消えます (元に戻せません)";
        private float _resetArmUntil = -1f;
        private TextMeshProUGUI _resetLabel;
        private bool _saveFailing; // 自動保存が失敗し続けているか (バナーは失敗し始めたときと直ったときだけ出す)

        /// <summary>
        /// 表示するバージョン (例: 「v0.1.0 / save 6」)。Application.version が空・未設定でも壊れない (「v? / save 6」)。
        /// </summary>
        internal static string VersionLabel(string appVersion, int saveVersion)
        {
            string v = string.IsNullOrWhiteSpace(appVersion) ? "?" : appVersion.Trim();
            if (!v.StartsWith("v") && !v.StartsWith("V")) v = "v" + v;
            return $"{v} / save {saveVersion}";
        }

        private void BuildSettingsFooter(Transform right)
        {
            // 余った高さを吸う空き (下の2行を右カラムの下端に寄せる)
            var spacer = new GameObject("Spacer");
            spacer.transform.SetParent(right, false);
            spacer.AddComponent<RectTransform>();
            spacer.AddComponent<LayoutElement>().flexibleHeight = 1;

            var version = MakeText(right, VersionLabel(Application.version, SaveFormat.CurrentVersion), 13, TextAlignmentOptions.Right);
            version.color = DimTextColor;
            version.raycastTarget = false;

            var reset = MakeButton(right, ResetLabel, CellColor, OnResetPressed, 14, 32);
            _resetLabel = reset.GetComponentInChildren<TextMeshProUGUI>();
            FitOneLine(_resetLabel, 10, 14); // 確認中の長い文言も1行に縮める
        }

        private bool IsResetArmed => Time.time <= _resetArmUntil;

        private void RefreshResetButton()
        {
            if (_resetLabel != null && !IsResetArmed && _resetLabel.text != ResetLabel) _resetLabel.text = ResetLabel;
        }

        private void CancelResetArm()
        {
            _resetArmUntil = -1f;
            RefreshResetButton();
        }

        private void OnResetPressed()
        {
            if (bootstrap == null || State == null) return;
            if (!IsResetArmed)
            {
                _resetArmUntil = Time.time + ResetConfirmSeconds;
                _resetLabel.text = ResetArmedLabel;
                ShowBanner($"セーブを消して最初から始めます。元に戻せません。{ResetConfirmSeconds:0}秒以内にもう一度押すと消えます", ResetConfirmSeconds, important: true);
                return;
            }
            _resetArmUntil = -1f;
            bootstrap.ResetToNewGame();
            ResetUiForNewGame();
            ShowBanner("セーブを消して、最初から始めた", 2.5f, important: true);
        }

        /// <summary>新規ゲームに差し替えたあと、前のゲームの選択・確認待ち・開いているパネルなどを片付ける。</summary>
        private void ResetUiForNewGame()
        {
            if (_painting) FinishPaint(false);
            CancelAttach(silent: true);
            CancelBuildMode();
            CancelRemoveArm();
            _escapeArmUntil = -1;
            _sellAllArmed = null;
            _selectedCell = -1;
            _hintQueue.Clear();
            _hintOpen = null;
            _escapeTutorialOpen = false;
            _fxShippedSeen = -1;
            _upgradeSignature = null;
            _lastSortAt = -10f;
            foreach (var panel in new[] { _upgradePanel, _reportPanel, _ornamentPanel, _quitPanel })
                if (panel != null) panel.SetActive(false);
            HideTooltip();
            _gridDirty = true;
            _saveTimer = 15f;
            RefreshResources(force: true);
            RefreshSelectionVisuals();
        }

        // ---------------- セーブの知らせ (第10弾レビュー) ----------------

        /// <summary>
        /// 起動時に一度だけ: セーブが読めずに最初から始めた・1世代前から再開したことを吹き出しで知らせる。
        /// チュートリアルの途中 (読めずに新規で始めた直後の導入) でも待たずに出す。
        /// 以前はどちらも Debug.LogWarning だけで、テスターには黙って最初から始まったように見えていた。
        /// </summary>
        private void ShowLoadNotice()
        {
            string text = SaveNotice.LoadText(SaveSystem.LastLoadOutcome);
            if (text.Length > 0) QueueHint(text, urgent: true);
        }

        /// <summary>自動保存の結果を知らせる。失敗し始めたときと、また保存できたときに一度ずつバナーを出す。</summary>
        private void ReportSaveResult(bool saved)
        {
            if (saved && _saveFailing)
            {
                _saveFailing = false;
                ShowBanner(SaveNotice.SaveRecoveredText, 3f);
            }
            else if (!saved && !_saveFailing)
            {
                _saveFailing = true;
                ShowBanner(SaveNotice.SaveFailedText, 8f, important: true);
            }
        }
    }
}

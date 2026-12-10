using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 右カラムの下端 (設定のフッター): バージョン表示と「設定」「実績」「タイトルに戻る」。
    /// フェーズ1から3つはアイコンだけのボタン (歯車・トロフィー・ドア。UiIcons)。右カラムをたたんでいるときは帯の下端に縦に並べる。
    /// バージョンは「どの版で起きた問題か」を報告で分かるようにするため、常に小さく出す。
    /// 「セーブを消して最初から」(PR #24) は、セーブがスロットごとになったので廃止した
    /// (最初からやり直すのはタイトル画面の「はじめから」、データを消すのはスロット一覧の「消す」)。
    /// 設定と実績のパネルはタイトル画面と共用 (GameUI.Title.cs)。
    /// </summary>
    public partial class GameUI
    {
        private bool _saveFailing; // 自動保存が失敗し続けているか (バナーは失敗し始めたときと直ったときだけ出す)

        /// <summary>タイトルに戻る前の保存に失敗したときのバナー (戻らない)。</summary>
        internal const string ReturnToTitleFailedText = "保存できなかったので、タイトルに戻るのをやめた (進行が消えないように)。空き容量などを確かめて、もう一度押してほしい";

        /// <summary>
        /// 表示するバージョン (例: 「v0.1.0 / save 7」)。Application.version が空・未設定でも壊れない (「v? / save 7」)。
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
            // (UI 修正 第3弾: 右カラムの中身はスクロールする一覧が余りの高さを全部使うので、空きは置かない)
            if (_rightScroll == null)
            {
                var spacer = new GameObject("Spacer");
                spacer.transform.SetParent(right, false);
                spacer.AddComponent<RectTransform>();
                spacer.AddComponent<LayoutElement>().flexibleHeight = 1;
            }

            var version = MakeText(right, VersionLabel(Application.version, SaveFormat.CurrentVersion), 13, TextAlignmentOptions.Right);
            version.color = DimTextColor;
            version.raycastTarget = false;

            // 3つを右寄せで横に並べる。UI 修正 第2弾で見た目を 0.7 倍に (変更前: 高さ 44 で右カラムの幅いっぱい、1つ約 137 x 44)。
            // 押せる範囲は見た目の外側に透明な面を足して、変更前の高さ (44) を保つ (MakeIconButton)
            var row = new GameObject("FooterButtons", typeof(RectTransform));
            row.transform.SetParent(right, false);
            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = FooterIconSpacing;
            layout.childAlignment = TextAnchor.MiddleRight;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            var le = row.AddComponent<LayoutElement>();
            le.minHeight = FooterIconHitHeight;
            le.preferredHeight = FooterIconHitHeight;
            AddFooterIcons(row.transform, FooterIconHeight);
        }

        /// <summary>右下のアイコンボタンの見た目の高さ (変更前 44 の 0.7 倍)。</summary>
        private const float FooterIconHeight = 31f;
        /// <summary>見た目の幅 (ピル型。アイコンは高さの 70%)。</summary>
        private const float FooterIconWidth = 58f;
        /// <summary>押せる範囲の高さ (変更前のボタンの高さ。小さくしても押し間違えないように)。</summary>
        private const float FooterIconHitHeight = 44f;
        /// <summary>ボタンの間。押せる範囲 (見た目の外側に左右 7 ずつ) が隣と重ならない幅。</summary>
        private const float FooterIconSpacing = 16f;

        /// <summary>設定 (歯車)・実績 (トロフィー)・タイトルに戻る (ドア) のアイコンボタンを parent に足す。</summary>
        private void AddFooterIcons(Transform parent, float height)
        {
            MakeIconButton(parent, UiIcons.Gear(), "Settings", OpenSettingsPanel, height);
            MakeIconButton(parent, UiIcons.Trophy(), "Achievements", OpenAchievementsPanel, height);
            MakeIconButton(parent, UiIcons.Door(), "ReturnToTitle", OnReturnToTitlePressed, height);
        }

        /// <summary>
        /// アイコンだけのボタン (ピル型の地に、ボタンの高さの 70% のアイコンを真ん中に)。
        /// 見た目の外側に透明な面 (HitArea) を足し、押せる範囲を高さ FooterIconHitHeight まで広げる
        /// (子の面を押してもイベントは親のボタンに届く)。
        /// </summary>
        private Button MakeIconButton(Transform parent, Sprite icon, string name, UnityEngine.Events.UnityAction onClick, float height)
        {
            var btn = MakeButton(parent, "", CellColor, onClick, 14, height);
            btn.gameObject.name = name + "Button";
            var ble = btn.GetComponent<LayoutElement>();
            ble.minWidth = ble.preferredWidth = FooterIconWidth;
            float inset = height * 0.15f;
            var img = MakeImage(btn.transform, "Icon", icon, UiIcons.TintFor(icon, UiSkin.TealLight), Vector2.zero, Vector2.one); // 確定版のドット絵は色つきのまま
            var rt = (RectTransform)img.transform;
            rt.offsetMin = new Vector2(inset, inset);
            rt.offsetMax = new Vector2(-inset, -inset);
            float padY = Mathf.Max(0f, (FooterIconHitHeight - height) * 0.5f);
            var hit = new GameObject("HitArea", typeof(RectTransform));
            hit.transform.SetParent(btn.transform, false);
            var hitImg = hit.AddComponent<Image>();
            hitImg.color = new Color(0f, 0f, 0f, 0f); // 透明 (押せる範囲だけ広げる)
            SetAnchors((RectTransform)hit.transform, Vector2.zero, Vector2.one, new Vector2(-7f, -padY), new Vector2(7f, padY));
            return btn;
        }

        /// <summary>
        /// 「タイトルに戻る」: 遊んでいるスロットとプロフィールを保存してからタイトル画面へ。
        /// 保存に失敗したら戻らずに知らせる (戻ると最後の保存より後の進行が消えるため)。
        /// </summary>
        private void OnReturnToTitlePressed()
        {
            if (bootstrap == null || bootstrap.InTitle) return;
            if (!bootstrap.ReturnToTitle())
            {
                _saveFailing = true; // 自動保存の「保存できなかった」を重ねて出さない (直ったら「保存できるようになった」)
                ShowBanner(ReturnToTitleFailedText, 6f, important: true);
                return;
            }
            EnterTitleScreen();
        }

        /// <summary>
        /// 遊ぶデータが切り替わったとき (スロットを始めた・タイトルに戻った) に、前のデータの選択・確認待ち・
        /// 開いているパネル・バナーなどを片付ける。State が null (タイトル画面) でも呼べる。
        /// </summary>
        private void ResetUiForNewGame()
        {
            ResetFieldView(); // ステージ・ズーム・ピッケルの長押し (GameUI.Field.cs)
            CancelAttach(silent: true);
            CancelBuildMode();
            CancelRemoveArm();
            _escapeArmUntil = -1;
            _sellAllArmed = null;
            _selectedCell = -1;
            _cursorVisible = false; // キーボードのカーソルの位置は前のデータの盤面のもの
            _hintQueue.Clear();
            _hintOpen = null;
            _escapeTutorialOpen = false;
            _fxShippedSeen = -1;
            _upgradeSignature = null;
            _lastSortAt = -10f;
            _shortageSeen.Clear();
            _bannerText = "";
            _bannerUntil = 0f;
            _importantBannerUntil = 0f;
            foreach (var panel in new[] { _upgradePanel, _reportPanel, _ornamentPanel, _quitPanel })
                if (panel != null) panel.SetActive(false);
            HideTooltip();
            CloseNamePanel();
            ClearFx(); // 前のデータのタップの数字・光を残さない
            _gridDirty = true;
            _saveTimer = 15f;
            RefreshResources(force: true);
            RefreshSelectionVisuals();
        }

        // ---------------- セーブの知らせ (第10弾レビュー) ----------------

        /// <summary>
        /// スロットを始めたときに一度だけ: そのスロットのセーブが読めずに最初から始めた・1世代前から再開したことを
        /// 吹き出しで知らせる (「スロット2のセーブが…」とどのデータか分かる文面)。
        /// チュートリアルの途中 (読めずに新規で始めた直後の導入) でも待たずに出す。
        /// 以前はどちらも Debug.LogWarning だけで、テスターには黙って最初から始まったように見えていた。
        /// </summary>
        private void ShowLoadNotice()
        {
            if (bootstrap == null) return;
            string text = SaveNotice.LoadText(bootstrap.SlotLoadOutcome, bootstrap.CurrentSlot);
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

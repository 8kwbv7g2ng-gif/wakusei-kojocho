using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 惑星の命名 (フェーズ1)。GameUI の続き (partial)。
    /// - ヘッダーの惑星名をタップすると、名前を入れるダイアログを開く
    /// - 既定の名前 (プロメテウス／グレイシア／ヴォルカン／テンペスト…) が初期値。空にして決めると既定の名前に戻る
    /// - 名前は惑星ごとにセーブに残る (GameState.CustomPlanetNames。セーブ版8)。整え方 (長さ・使えない字) は PlanetSetup.SanitizeName
    /// - 入力中はキーボードの操作 (数字キーのパレットなど) を止める (IsModalOpen に入れている)
    /// - UI 修正 第3弾: 「はじめから」で本編に入った直後にも同じダイアログを出す (初期値は既定の名前。
    ///   そのまま決定・空で決定・「このままで始める」は既定の名前のまま)。「続きから」では出さない
    /// </summary>
    public sealed partial class GameUI
    {
        private GameObject _namePanel;
        private TMP_InputField _nameInput;
        private TextMeshProUGUI _namePlaceholder;
        private int _namingPlanet = -1;
        private bool _namingAtStart;          // 「はじめから」の直後に出しているか (文言とボタンが少し変わる)
        private TextMeshProUGUI _nameTitle, _nameNote;
        private TextMeshProUGUI _nameResetLabel, _nameCancelLabel;

        private bool IsNamePanelOpen() => _namePanel != null && _namePanel.activeSelf;

        /// <summary>ヘッダーの惑星名を押せるようにし、命名ダイアログを作る (BuildUI から)。</summary>
        private void BuildPlanetNameUI(Transform root)
        {
            _planetText.raycastTarget = true;
            var tap = _planetText.gameObject.AddComponent<Button>();
            tap.targetGraphic = _planetText;
            tap.navigation = new Navigation { mode = Navigation.Mode.None };
            tap.onClick.AddListener(() => OpenNamePanel(atStart: false));
            tap.onClick.AddListener(OnAnyButtonClicked); // ほかのボタンと同じクリック音 (MakeButton を通らないボタン)

            _namePanel = MakeScrim(root, "PlanetNamePanel");
            var box = MakeOverlayBox(_namePanel.transform, new Vector2(0.32f, 0.30f), new Vector2(0.68f, 0.70f), 14);
            _nameTitle = MakeOverlayTitle(box.transform, "惑星の名前");
            _nameNote = MakeText(box.transform, "", 18);
            _nameNote.color = DimTextColor;

            // 入力欄 (TMP_InputField を部品から組む: 地の Image + 文字の表示域 (はみ出しを切る) + 本文 + 空のときの見本)
            var field = new GameObject("NameInput", typeof(RectTransform));
            field.transform.SetParent(box.transform, false);
            var fieldBg = field.AddComponent<Image>();
            fieldBg.color = new Color(0f, 0f, 0f, 0.45f);
            UiSkin.Round(fieldBg, 8);
            var fle = field.AddComponent<LayoutElement>();
            fle.minHeight = fle.preferredHeight = 56;
            var area = new GameObject("TextArea", typeof(RectTransform));
            area.transform.SetParent(field.transform, false);
            area.AddComponent<RectMask2D>();
            SetAnchors((RectTransform)area.transform, Vector2.zero, Vector2.one, new Vector2(14, 6), new Vector2(-14, -6));
            var text = MakeText(area.transform, "", 26);
            text.color = Color.white;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.richText = false;
            SetAnchors((RectTransform)text.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _namePlaceholder = MakeText(area.transform, "", 26);
            _namePlaceholder.color = DimTextColor;
            _namePlaceholder.alignment = TextAlignmentOptions.MidlineLeft;
            SetAnchors((RectTransform)_namePlaceholder.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            _nameInput = field.AddComponent<TMP_InputField>();
            _nameInput.targetGraphic = fieldBg;
            _nameInput.textViewport = (RectTransform)area.transform;
            _nameInput.textComponent = text;
            _nameInput.placeholder = _namePlaceholder;
            _nameInput.lineType = TMP_InputField.LineType.SingleLine;
            _nameInput.characterLimit = PlanetSetup.MaxCustomNameLength;
            _nameInput.richText = false;
            _nameInput.onSubmit.AddListener(_ => ConfirmName());

            var row = new GameObject("NameButtons", typeof(RectTransform));
            row.transform.SetParent(box.transform, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 10;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = true;
            hl.childForceExpandHeight = true;
            var rle = row.AddComponent<LayoutElement>();
            rle.minHeight = rle.preferredHeight = 52;
            MakeButton(row.transform, "決定", AccentTeal, ConfirmName, 20, 52);
            _nameResetLabel = MakeButton(row.transform, "元の名前に戻す", CellColor, () => { _nameInput.text = ""; ConfirmName(); }, 18, 52)
                .GetComponentInChildren<TextMeshProUGUI>();
            _nameCancelLabel = MakeButton(row.transform, "やめる", CellColor, CancelName, 20, 52)
                .GetComponentInChildren<TextMeshProUGUI>();
            _namePanel.SetActive(false);
        }

        /// <summary>命名ダイアログを開く。atStart = 「はじめから」の直後 (始める前の一言とボタンの文言を変える)。</summary>
        private void OpenNamePanel(bool atStart)
        {
            var s = State;
            if (s == null || _namePanel == null) return;
            _namingPlanet = s.PlanetIndex;
            _namingAtStart = atStart;
            string def = PlanetSetup.DisplayName(_namingPlanet);
            if (_nameTitle != null) _nameTitle.text = atStart ? "降り立つ惑星の名前" : "惑星の名前";
            if (_nameNote != null)
                _nameNote.text = atStart
                    ? $"この惑星に名前を付けよう ({PlanetSetup.MaxCustomNameLength}文字まで)。そのまま決定すると「{def}」。あとでヘッダーの名前をタップして変えられる"
                    : $"好きな名前を付けられる ({PlanetSetup.MaxCustomNameLength}文字まで)。空にすると元の名前に戻る";
            if (_nameResetLabel != null) _nameResetLabel.text = atStart ? $"「{def}」で始める" : "元の名前に戻す";
            if (_nameCancelLabel != null) _nameCancelLabel.text = atStart ? "あとで決める" : "やめる";
            _namePlaceholder.text = PlanetSetup.DisplayName(_namingPlanet); // 空のときは既定の名前を薄く見せる
            _nameInput.text = PlanetSetup.DisplayName(s);
            _namePanel.transform.SetAsLastSibling();
            _namePanel.SetActive(true);
            _nameInput.ActivateInputField();
            _nameInput.MoveTextEnd(false);
        }

        private void ConfirmName()
        {
            var s = State;
            if (s == null || _namingPlanet < 0 || !IsNamePanelOpen()) return;
            bool atStart = _namingAtStart;
            string shown = PlanetSetup.SetCustomName(s, _namingPlanet, _nameInput.text);
            CloseNamePanel();
            SetTextIfChanged(_planetText, PlanetSetup.DisplayName(s));
            ShowBanner(atStart ? $"惑星「{shown}」で工場を始めよう" : $"この惑星を「{shown}」と呼ぶことにした", 2.5f);
        }

        /// <summary>「やめる」(はじめからの直後は「あとで決める」= 既定の名前のまま始める)。</summary>
        private void CancelName()
        {
            bool atStart = _namingAtStart;
            var s = State;
            CloseNamePanel();
            if (atStart && s != null) ShowBanner($"惑星「{PlanetSetup.DisplayName(s)}」で工場を始めよう", 2.5f);
        }

        private void CloseNamePanel()
        {
            _namingPlanet = -1;
            _namingAtStart = false;
            if (_nameInput != null) _nameInput.DeactivateInputField();
            if (_namePanel != null) _namePanel.SetActive(false);
        }
    }
}

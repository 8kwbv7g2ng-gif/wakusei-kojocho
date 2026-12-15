using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Bgm;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>設定パネルを開いた側 (ゲームの中・タイトル) がする仕事。</summary>
    public sealed class SettingsHost
    {
        /// <summary>タイトルから開いた (データのグループが「保存中のラン」の見るだけになる)。</summary>
        public bool Title;
        /// <summary>出すラン (ゲームの中ならいまのラン、タイトルなら保存中のラン。無ければ null)。</summary>
        public Func<LineState> Run;
        /// <summary>ゲームの中: 「最後の保存 40 秒前」の秒数 (まだなら負)。</summary>
        public Func<float> SecondsSinceSave;
        /// <summary>設定を変えた (数値の表記・文字の大きさなど。画面を合わせ直す)。</summary>
        public Action Changed;
        /// <summary>ゲームの中: いまのランをやめる (確認はパネルが出す)。</summary>
        public Action QuitRun;
        /// <summary>ゲームの中: タイトルへ戻る。</summary>
        public Action ToTitle;
        /// <summary>すべてのデータを消す (確認はパネルが出す)。</summary>
        public Action WipeAll;
        /// <summary>タイトル・PC 版だけ: ゲームを終わる。</summary>
        public Action QuitGame;
        /// <summary>閉じた。</summary>
        public Action Closed;
        /// <summary>「オープニングをもう一度見る」(設定は開いたまま、その上で流す)。</summary>
        public Action PlayOpening;
    }

    /// <summary>
    /// 設定 (見直し版。モック Tools/design-mock-settings と Tools/design-mock-settings-title)。ゲームの中とタイトルで同じパネルを使う。
    /// 左にグループ (ゲーム・画面・サウンドと振動・データ)、右にその項目。変更はすぐ反映して自動で保存する (保存ボタンは置かない)。
    /// 座標はモックの 1920×1080 のまま。親の大きさに合わせて拡大・縮小する (DesignStage)。
    ///
    /// - ゲーム: ショップのあとのカウントダウン・ヒントの表示・危ない操作の確認・案内をもう一度見る (次のランで)・オープニングをもう一度見る
    /// - 画面: 演出の動き・画面のゆれ・光の点滅・文字の大きさ・色を見分けるサポート・数値の表記・フレームレート
    /// - サウンドと振動: BGM・効果音・警告音の音量・音を出さない・裏にしたら止める・振動・曲を選ぶ (曲のリストは今のまま)
    /// - データ: いまのラン (やめる)・記録 (ランが終わっても残る)・タイトルへ戻る・すべてのデータを消す・バージョン。
    ///   タイトル版は「保存中のラン」(見るだけ)・すべてのデータを消す・ゲームを終わる (PC 版だけ)・バージョン
    /// </summary>
    public sealed class SettingsPanel : MonoBehaviour
    {
        // ---- 寸法 (モックの値) ----
        private const float PanelW = 1728, PanelH = 984, Pad = 32;
        private const float BodyTop = Pad + 64 + 16 + 20;
        private const float LeftW = 360, CatH = 104, CatGap = 12;
        private const float RightX = Pad + LeftW + 24 + 1 + 24;
        private const float RightW = PanelW - RightX - Pad;
        private const float PageH = PanelH - BodyTop - Pad - 32;
        private const float RowH = 72, ChipW = 120, ChipH = 52, ChipGap = 8, WideW = 260, WideH = 64;
        private const float SongListH = 600, SongRowH = 76, SongGap = 8, SongBarW = 8, SongBarGap = 24;

        internal static readonly Color PanelFill = new Color(9 / 255f, 26 / 255f, 34 / 255f, 0.97f);
        internal static readonly Color RowFill = S.Hex(0x0F2A33);
        internal static readonly Color RowSelFill = S.Hex(0x11404A);
        private static readonly Color RowPreviewFill = S.Hex(0x12303A);
        private static readonly Color PreviewEdge = S.Hex(0xCFE9E6);
        internal static readonly Color DangerRed = S.Hex(0xFF6B5E);
        internal static readonly Color DangerFill = S.Hex(0x2A1414);
        private static readonly Color BoxFill = S.Hex(0x0A1A22);

        private TMP_FontAsset _font;
        private GameAudio _audio;
        private SettingsHost _host;
        private RectTransform _stage;
        private SettingsCategory _cat;
        private readonly Dictionary<SettingsCategory, (Image fill, Image edge, Image band, Image icon, TextMeshProUGUI name)> _catViews
            = new Dictionary<SettingsCategory, (Image, Image, Image, Image, TextMeshProUGUI)>();
        private readonly Dictionary<SettingsCategory, GameObject> _pages = new Dictionary<SettingsCategory, GameObject>();
        private readonly List<(Action refresh, Func<bool> visible)> _refreshers = new List<(Action, Func<bool>)>();
        private ConfirmDialog _confirm;
        private float _eqTime;

        // サウンド
        private GameObject _soundMain, _songPage;
        private readonly List<SongRow> _songRows = new List<SongRow>();
        private ScrollRect _songScroll;
        private TextMeshProUGUI _songNow;
        private static readonly float[] EqRest = { 0.5f, 0.8f, 0.4f, 0.65f };

        // データ
        private RunCard _runCard;
        private readonly TextMeshProUGUI[] _recordValues = new TextMeshProUGUI[4];

        public bool IsOpen => gameObject.activeSelf;
        public SettingsCategory Category => _cat;
        public bool SongListOpen => _songPage != null && _songPage.activeSelf;
        public bool ConfirmOpen => _confirm != null && _confirm.IsOpen;
        public string ConfirmKind { get; private set; }

        private sealed class ChipView
        {
            public Button Button;
            public Image Edge, Fill;
            public TextMeshProUGUI Label;
        }

        private sealed class SongRow
        {
            public BgmTrack Track;
            public Image Fill, Edge, PlayFill, PlayIcon;
            public GameObject UsedTag, PlayingTag, PreviewBox;
            public TextMeshProUGUI PlayingText, PreviewTime;
            public readonly List<Image> EqBars = new List<Image>();
            public RectTransform PreviewBar;
            public ChipView Choose;
        }

        private sealed class RunCard
        {
            public GameObject Filled, Empty;
            public Image Edge, Dashed;
            public TextMeshProUGUI Planet, Percent, Oxygen, Saved, NoteA;
            public RectTransform Bar;
        }

        // ================= 作る =================

        /// <summary>parent (画面全体) に設定パネルを作る (閉じた状態)。</summary>
        public static SettingsPanel Create(Transform parent, TMP_FontAsset font, GameAudio audio, SettingsHost host)
        {
            var scrim = S.Image(parent, host.Title ? "TitleSettings" : "Settings", null, S.Scrim);
            scrim.raycastTarget = true;
            S.Stretch(scrim.rectTransform);
            var p = scrim.gameObject.AddComponent<SettingsPanel>();
            p._font = font;
            p._audio = audio;
            p._host = host;
            p.Build();
            scrim.gameObject.SetActive(false);
            MotionPrefs.Changed += p.OnPrefsChanged;
            return p;
        }

        private void OnDestroy() => MotionPrefs.Changed -= OnPrefsChanged;

        private void OnPrefsChanged()
        {
            if (this == null || _stage == null) return;
            TextScaler.Apply(transform);
        }

        private TextMeshProUGUI L(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left) => S.Label(parent, name, text, size, color, align, _font);

        private void Build()
        {
            _stage = DesignStage.Make(transform, "Stage");
            var panel = S.Panel(_stage, "SettingsPanel", PanelFill, S.TealDeep, 16);
            var prt = panel.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero;
            prt.sizeDelta = new Vector2(PanelW, PanelH);
            panel.transform.Find("Corner").GetComponent<Image>().color = S.Orange;
            panel.raycastTarget = true;
            var t = panel.transform;

            var title = L(t, "Title", "設定", 32, S.Text);
            S.Place(title.rectTransform, Pad, Pad, 120, 64);
            if (_host.Title)
            {
                // 「タイトル」の札 (タイトルから開いた)
                var tag = S.Image(t, "TitleTag", S.CutRing(2, 1), S.Teal);
                S.Place(tag.rectTransform, Pad + 112, Pad + 18, 84, 30);
                var tt = L(tag.transform, "Text", "タイトル", 16, S.Teal, TextAlignmentOptions.Center);
                S.Stretch(tt.rectTransform);
            }
            var close = S.Button(t, "SettingsClose", "× 閉じる", S.ButtonKind.Normal, 26, () => { Click(); Close(); }, _font);
            var crt = (RectTransform)close.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 1);
            crt.anchoredPosition = new Vector2(-Pad, -(Pad + 4));
            crt.sizeDelta = new Vector2(160, 56);
            var sep = S.Image(t, "Sep", null, S.Line);
            var srt = sep.rectTransform;
            srt.anchorMin = new Vector2(0, 1);
            srt.anchorMax = new Vector2(1, 1);
            srt.offsetMin = new Vector2(Pad, -(Pad + 64 + 17));
            srt.offsetMax = new Vector2(-Pad, -(Pad + 64 + 16));

            BuildCategory(t, SettingsCategory.Game, 0, "ゲーム", "案内・カウントダウン・確認", LineGame.IconPlay);
            BuildCategory(t, SettingsCategory.Screen, 1, "画面", "演出・文字・見やすさ", LineGame.IconMonitor);
            BuildCategory(t, SettingsCategory.Sound, 2, "サウンドと振動", "BGM・効果音・振動", LineGame.IconSpeaker);
            // 「データを消す」がここにあると分かるように、見出しの説明に「初期化」を入れる (Issue #190。変更前「記録・バージョン」「ラン・記録・バージョン」)
            BuildCategory(t, SettingsCategory.Data, 3, "データ", _host.Title ? "記録・初期化・バージョン" : "ラン・記録・初期化", LineGame.IconGear);
            var vline = S.Image(t, "ColumnLine", null, S.Line);
            S.Place(vline.rectTransform, Pad + LeftW + 24, BodyTop, 1, PanelH - BodyTop - Pad);

            _pages[SettingsCategory.Game] = BuildGamePage(t);
            _pages[SettingsCategory.Screen] = BuildScreenPage(t);
            _pages[SettingsCategory.Sound] = BuildSoundPage(t);
            _pages[SettingsCategory.Data] = BuildDataPage(t);

            var note = L(t, "AutoSaveNote", "変更はすぐに反映され、自動で保存されます", 16, S.Dim);
            S.Place(note.rectTransform, RightX, PanelH - Pad - 24, RightW, 24);

            _confirm = ConfirmDialog.Build(transform, _font);
        }

        private void BuildCategory(Transform t, SettingsCategory cat, int index, string name, string desc, string[] icon)
        {
            var root = S.Image(t, "Cat-" + cat, S.Cut(10), S.Line);
            root.raycastTarget = true;
            S.Place(root.rectTransform, Pad, BodyTop + index * (CatH + CatGap), LeftW, CatH);
            var fill = S.Image(root.transform, "Fill", S.Cut(9), RowFill);
            S.Stretch(fill.rectTransform, 1, 1, 1, 1);
            var edge = S.Image(root.transform, "Edge", S.CutRing(10, 3), S.Teal);
            S.Stretch(edge.rectTransform);
            var band = S.Image(root.transform, "Band", null, S.Teal);
            S.Place(band.rectTransform, 0, 0, 8, CatH);
            var label = S.Rect(root.transform, "Body");
            S.Stretch(label);
            var box = S.Image(label, "IconBox", null, BoxFill);
            S.Place(box.rectTransform, 24, 22, 60, 60);
            var boxEdge = S.Image(box.transform, "Edge", S.CutRing(4, 1), S.Line);
            S.Stretch(boxEdge.rectTransform);
            var ic = S.Image(box.transform, "Icon", LineGame.MaskSprite("ic-" + cat, icon), S.Sub, false);
            S.Place(ic.rectTransform, 12, 12, 36, 36);
            var n = L(label, "Name", name, 28, S.Sub);
            S.Place(n.rectTransform, 104, 18, LeftW - 120, 40);
            S.Fit(n, 18);
            var d = L(label, "Desc", desc, 16, S.Dim);
            S.Place(d.rectTransform, 104, 62, LeftW - 120, 24);
            S.Fit(d, 12);
            var btn = root.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => { Click(); ShowCategory(cat); });
            root.gameObject.AddComponent<PressSink>().Target = label;
            _catViews[cat] = (fill, edge, band, ic, n);
        }

        private RectTransform Page(Transform t, string name)
        {
            var p = S.Rect(t, name);
            S.Place(p, RightX, BodyTop, RightW, PageH);
            return p;
        }

        /// <summary>小見出し: 20px ティール＋右へ伸びる線、右端に補足 16px。</summary>
        private void Heading(RectTransform page, string name, float y, string text, string note)
        {
            var h = L(page, name, text, 20, S.Teal);
            S.Place(h.rectTransform, 0, y, 300, 28);
            float textW = text.Length * 20 + 16;
            float noteW = string.IsNullOrEmpty(note) ? 0 : 560;
            var line = S.Image(page, name + "-Line", null, S.Line);
            S.Place(line.rectTransform, textW, y + 14, RightW - textW - noteW - (noteW > 0 ? 16 : 0), 1);
            if (noteW > 0)
            {
                var n = L(page, name + "-Note", note, 16, S.Sub, TextAlignmentOptions.Right);
                S.Place(n.rectTransform, RightW - noteW, y + 2, noteW, 24);
                S.Fit(n, 12);
            }
        }

        /// <summary>1行: 見出し 26px・説明 16px・下に線。右に選ぶもの (呼んだ側が置く)。</summary>
        private RectTransform Row(RectTransform page, string name, float y, string title, string desc, float rightW)
        {
            var row = S.Rect(page, name);
            S.Place(row, 0, y, RightW, RowH);
            var tt = L(row, "Title", title, 26, S.Text);
            S.Place(tt.rectTransform, 4, 4, RightW - rightW - 24, 36);
            S.Fit(tt, 18);
            if (!string.IsNullOrEmpty(desc))
            {
                var dd = L(row, "Desc", desc, 16, S.Sub);
                S.Place(dd.rectTransform, 4, 42, RightW - rightW - 24, 24);
                S.Fit(dd, 12);
            }
            RowLine(row);
            return row;
        }

        private static void RowLine(RectTransform row)
        {
            var line = S.Image(row, "Line", null, S.Line);
            var lrt = line.rectTransform;
            lrt.anchorMin = new Vector2(0, 0); lrt.anchorMax = new Vector2(1, 0); lrt.pivot = new Vector2(0.5f, 0);
            lrt.offsetMin = Vector2.zero; lrt.offsetMax = new Vector2(0, 1);
        }

        /// <summary>右寄せの選択肢 (2〜3 個)。selected() が選ばれている番号を返す。</summary>
        private void Choices(RectTransform row, string name, string[] labels, Func<int> selected, Action<int> pick)
        {
            var chips = new ChipView[labels.Length];
            for (int i = 0; i < labels.Length; i++)
            {
                int k = i;
                float x = RightW - (labels.Length - i) * (ChipW + ChipGap) + ChipGap;
                chips[i] = Chip(row, name + "-" + i, labels[i], x, 10, ChipW, ChipH, () =>
                {
                    Click();
                    pick(k);
                    RefreshAll();
                });
            }
            _refreshers.Add((() =>
            {
                int sel = selected();
                for (int i = 0; i < chips.Length; i++) SetChip(chips[i], i == sel, true);
            }, null));
        }

        private float ChoicesW(int n) => n * (ChipW + ChipGap) - ChipGap;

        private Button Wide(RectTransform parent, string name, string label, float x, float y, bool danger, Action onClick)
        {
            var b = S.Button(parent, name, label, S.ButtonKind.Normal, 26, () => { Click(); onClick(); }, _font);
            S.Place((RectTransform)b.transform, x, y, WideW, WideH);
            if (danger) PaintDanger(b);
            return b;
        }

        /// <summary>赤い枠の危ないボタン (消す・やめる)。</summary>
        internal static void PaintDanger(Button b)
        {
            var cb = b.GetComponent<ConsoleButton>();
            if (cb != null) cb.enabled = false;
            b.GetComponent<Image>().color = DangerRed;
            b.transform.Find("Fill").GetComponent<Image>().color = DangerFill;
            b.transform.Find("Label").GetComponent<TextMeshProUGUI>().color = DangerRed;
        }

        // ---------------- ゲーム ----------------

        private GameObject BuildGamePage(Transform t)
        {
            var page = Page(t, "Page-Game");
            Heading(page, "FlowHead", 0, "進め方", null);
            var cd = Row(page, "Countdown", 36, "ショップのあとのカウントダウン", "酸素が動き出す前の 3・2・1", ChoicesW(3));
            Choices(cd, "Countdown", new[] { "3 秒", "1 秒", "なし" }, () => (int)MotionPrefs.Countdown, i => MotionPrefs.SetInt(MotionPrefs.CountdownKey, i));
            var hint = Row(page, "Hints", 108, "ヒントの表示", "画面の下の「同じ設備を 2 台タップでマージ」などのひとこと", ChoicesW(2));
            Choices(hint, "Hints", new[] { "出す", "出さない" }, () => MotionPrefs.Hints ? 0 : 1, i => MotionPrefs.SetInt(MotionPrefs.HintsKey, i == 0 ? 1 : 0));
            var conf = Row(page, "Confirm", 180, "危ない操作の確認", "デメリット設備を置く・代償つきを選ぶ・ランをやめるときに確認を出す", ChoicesW(2));
            Choices(conf, "Confirm", new[] { "出す", "出さない" }, () => MotionPrefs.ConfirmDanger ? 0 : 1, i => MotionPrefs.SetInt(MotionPrefs.ConfirmKey, i == 0 ? 1 : 0));

            Heading(page, "AgainHead", 284, "もう一度見る", null);
            var tut = Row(page, "Tutorial", 320, "案内をもう一度見る", $"次のランの始めに、案内（{LineTutorial.ShownCount} つ）をもう一度出す", WideW);
            var tutChip = Chip(tut, "TutorialNext", "次のランで見る", RightW - WideW, 4, WideW, WideH, () =>
            {
                Click();
                bool on = PlayerPrefs.GetInt(MotionPrefs.TutorialNextKey, 0) == 1;
                MotionPrefs.SetInt(MotionPrefs.TutorialNextKey, on ? 0 : 1);
                RefreshAll();
            });
            tutChip.Label.fontSize = ConsoleSkin.PixelSize(26);
            var tutDesc = tut.Find("Desc").GetComponent<TextMeshProUGUI>();
            _refreshers.Add((() =>
            {
                bool on = PlayerPrefs.GetInt(MotionPrefs.TutorialNextKey, 0) == 1;
                SetChip(tutChip, on, true);
                tutChip.Label.text = on ? "次のランで出す" : "次のランで見る";
                tutDesc.text = on ? "次のランの始めに出す（もう一度押すと取りやめ）" : $"次のランの始めに、案内（{LineTutorial.ShownCount} つ）をもう一度出す";
            }, null));
            var op = Row(page, "Opening", 392, "オープニングをもう一度見る", "30 秒のオープニングムービー（タップ 2 回でスキップ）", WideW);
            var watch = Wide(op, "Watch", "見る", RightW - WideW, 4, false, () => _host.PlayOpening?.Invoke());
            var watchIcon = S.Image(watch.transform, "Icon", LineGame.MaskSprite("play", LineGame.IconPlay), S.Text, false);
            S.Place(watchIcon.rectTransform, 84, 22, 20, 20);
            var watchLabel = watch.transform.Find("Label");
            if (watchLabel != null) S.Stretch((RectTransform)watchLabel, 40, 2, 10, 2);
            S.SetEnabled(watch, _host.PlayOpening != null);
            return page.gameObject;
        }

        // ---------------- 画面 ----------------

        private GameObject BuildScreenPage(Transform t)
        {
            var page = Page(t, "Page-Screen");
            Heading(page, "FxHead", 0, "演出", null);
            var motion = Row(page, "Motion", 36, "演出の動き", "控えめ：背景の動き・光の点滅・揺れをまとめて抑える", ChoicesW(2));
            Choices(motion, "Motion", new[] { "標準", "控えめ" }, () => MotionPrefs.Reduced ? 1 : 0, i =>
            {
                MotionPrefs.SetMotion(i == 1 ? MotionLevel.Reduced : MotionLevel.Standard);
                MotionPrefs.NotifyChanged();
            });
            var shake = Row(page, "Shake", 108, "画面のゆれ", "段位アップ・発進・衝撃のときのゆれ", ChoicesW(3));
            Choices(shake, "Shake", new[] { "ふつう", "弱く", "切る" }, () => (int)MotionPrefs.Shake, i => MotionPrefs.SetInt(MotionPrefs.ShakeKey, i));
            var flash = Row(page, "Flash", 180, "光の点滅", "ラスト 1 分の赤い点滅・知らせの光", ChoicesW(2));
            Choices(flash, "Flash", new[] { "ふつう", "弱く" }, () => (int)MotionPrefs.Flash, i => MotionPrefs.SetInt(MotionPrefs.FlashKey, i));

            Heading(page, "SeeHead", 284, "見やすさ", null);
            var text = Row(page, "TextSize", 320, "文字の大きさ", "スマホで読みにくいとき（枠に収まる範囲で大きく）", ChoicesW(2));
            Choices(text, "TextSize", new[] { "ふつう", "大きい" }, () => (int)MotionPrefs.Text, i => MotionPrefs.SetInt(MotionPrefs.TextKey, i));
            var color = Row(page, "ColorAssist", 392, "色を見分けるサポート", "色だけで分けているところに形・記号を足す（効果・デメリット・ミニゲームの色）", ChoicesW(2));
            Choices(color, "ColorAssist", new[] { "切る", "入れる" }, () => MotionPrefs.ColorAssist ? 1 : 0, i => MotionPrefs.SetInt(MotionPrefs.ColorAssistKey, i));
            var num = Row(page, "Numbers", 464, "数値の表記", "大きな数の書き方", ChoicesW(2));
            Choices(num, "Numbers", new[] { "1.2万", "12,000" }, () => MotionPrefs.Numbers == NumberStyle.Comma ? 1 : 0, i =>
            {
                MotionPrefs.SetNumbers(i == 1 ? NumberStyle.Comma : NumberStyle.Man);
                MotionPrefs.NotifyChanged();
            });

            Heading(page, "MoveHead", 568, "動き", null);
            var fps = Row(page, "Fps", 604, "フレームレート", "30 にすると電池が長持ち", ChoicesW(2));
            Choices(fps, "Fps", new[] { "60", "30" }, () => MotionPrefs.FrameRate == 30 ? 1 : 0, i => MotionPrefs.SetInt(MotionPrefs.FpsKey, i == 1 ? 30 : 60));
            return page.gameObject;
        }

        // ---------------- サウンドと振動 ----------------

        private GameObject BuildSoundPage(Transform t)
        {
            var page = Page(t, "Page-Sound");
            var main = S.Rect(page, "Main");
            S.Stretch(main);
            _soundMain = main.gameObject;
            Heading(main, "VolHead", 0, "音量", null);
            Slider(main, "BgmVolume", 36, "BGM", () => _audio != null ? _audio.BgmVolume : GameAudio.DefaultBgmVolume, v =>
            {
                if (_audio == null) return;
                _audio.SetBgmVolume(v);
                _audio.NotifyUserAction();
            }, null);
            Slider(main, "SeVolume", 108, "効果音", () => _audio != null ? _audio.SeVolume : GameAudio.DefaultSeVolume,
                v => { if (_audio != null) _audio.SetSeVolume(v); },
                () => { if (_audio != null) _audio.Play(Sfx.Click); }); // 離したときに確認の音を1回
            Slider(main, "AlarmVolume", 180, "警告音", () => _audio != null ? _audio.AlarmVolume : GameSettings.DefaultAlarmVolume,
                v => { if (_audio != null) _audio.SetAlarmVolume(v); },
                () => { if (_audio != null) _audio.PlayAlarm(Sfx.Countdown); });
            var mute = Row(main, "Mute", 252, "音を出さない（ミュート）", "すべての音を止める。音量はそのまま残る", ChoicesW(2));
            Choices(mute, "Mute", new[] { "ON", "OFF" }, () => _audio != null && _audio.Muted ? 0 : 1, i => { if (_audio != null) _audio.SetMuted(i == 0); });
            var bg = Row(main, "Background", 324, "アプリを裏にしたら音を止める", "ほかのアプリを開いているあいだ", ChoicesW(2));
            Choices(bg, "Background", new[] { "止める", "止めない" }, () => _audio == null || _audio.BackgroundMute ? 0 : 1, i => { if (_audio != null) _audio.SetBackgroundMute(i == 0); });

            Heading(main, "VibHead", 428, "振動（スマホ）", null);
            var vib = Row(main, "Vibrate", 464, "振動", "マージ・ブースト成功・発進のときに震える（対応している端末だけ）", ChoicesW(3));
            Choices(vib, "Vibrate", new[] { "強い", "弱い", "切る" }, () => (int)MotionPrefs.Vibration, i =>
            {
                MotionPrefs.SetInt(MotionPrefs.VibrateKey, i);
                Haptics.Buzz();
            });

            Heading(main, "BgmHead", 568, "BGM", $"全 {BgmCatalog.Selectable.Count} 曲");
            var song = Row(main, "Song", 604, "曲", "", WideW);
            _songNow = L(song, "Now", "", 16, S.Sub);
            S.Place(_songNow.rectTransform, 4, 42, RightW - WideW - 24, 24);
            var pick = Wide(song, "ChooseSong", "曲を選ぶ", RightW - WideW, 4, false, OpenSongList);
            var chevron = S.Image(pick.transform, "Chevron", LineGame.MaskSprite("play", LineGame.IconPlay), S.Text, false);
            var cht = chevron.rectTransform;
            cht.anchorMin = cht.anchorMax = new Vector2(1, 0.5f);
            cht.pivot = new Vector2(1, 0.5f);
            cht.anchoredPosition = new Vector2(-28, 0);
            cht.sizeDelta = new Vector2(14, 12);
            _refreshers.Add((() =>
            {
                var tr = _audio != null ? BgmCatalog.FindKey(_audio.SelectedBgm) : null;
                _songNow.text = "いまの曲：" + (tr != null ? tr.Name : "—");
            }, null));

            BuildSongList(page);
            return page.gameObject;
        }

        private void Slider(RectTransform page, string name, float y, string title, Func<float> value, Action<float> onChange, Action onRelease)
        {
            var row = S.Rect(page, name);
            S.Place(row, 0, y, RightW, RowH);
            var tt = L(row, "Title", title, 26, S.Text);
            S.Place(tt.rectTransform, 4, 18, 300, 36);
            float sx = 328, sw = RightW - sx - 96 - 24;
            var area = S.Rect(row, "Slider");
            S.Place(area, sx, 14, sw, 44);
            var track = S.Image(area, "Track", null, BoxFill);
            var trt = track.rectTransform;
            trt.anchorMin = new Vector2(0, 0.5f); trt.anchorMax = new Vector2(1, 0.5f); trt.pivot = new Vector2(0.5f, 0.5f);
            trt.offsetMin = new Vector2(0, -6); trt.offsetMax = new Vector2(0, 6);
            track.raycastTarget = true;
            var fillArea = S.Rect(area, "FillArea");
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f);
            fillArea.offsetMin = new Vector2(0, -6); fillArea.offsetMax = new Vector2(0, 6);
            var fill = S.Image(fillArea, "Fill", null, S.Teal);
            fill.rectTransform.anchorMin = Vector2.zero; fill.rectTransform.anchorMax = new Vector2(0, 1);
            fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = S.Rect(area, "HandleArea");
            S.Stretch(handleArea, 14, 0, 14, 0);
            var knobEdge = S.Image(handleArea, "Knob", S.Cut(4), S.Teal);
            knobEdge.raycastTarget = true;
            var krt = knobEdge.rectTransform;
            krt.anchorMin = new Vector2(0, 0.5f); krt.anchorMax = new Vector2(0, 0.5f);
            krt.sizeDelta = new Vector2(28, 44);
            var knob = S.Image(knobEdge.transform, "Face", S.Cut(3), S.Text);
            S.Stretch(knob.rectTransform, 3, 3, 3, 3);

            var slider = area.gameObject.AddComponent<UnityEngine.UI.Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = krt;
            slider.targetGraphic = knob;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = 0; slider.maxValue = 1;
            slider.transition = Selectable.Transition.None;
            slider.navigation = new Navigation { mode = Navigation.Mode.None };
            var box = S.Image(row, "ValueBox", S.Cut(4), BoxFill);
            S.Place(box.rectTransform, RightW - 96, 10, 96, 52);
            var vEdge = S.Image(box.transform, "Edge", S.CutRing(4, 1), S.Line);
            S.Stretch(vEdge.rectTransform);
            var val = L(box.transform, "Value", "", 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(val.rectTransform);
            slider.SetValueWithoutNotify(value());
            val.text = Mathf.RoundToInt(value() * 100).ToString();
            slider.onValueChanged.AddListener(x =>
            {
                onChange(x); // ドラッグ中もすぐ反映
                val.text = Mathf.RoundToInt(x * 100).ToString();
            });
            if (onRelease != null) area.gameObject.AddComponent<PointerUpRelay>().OnUp = onRelease;
            RowLine(row);
            _refreshers.Add((() =>
            {
                float v = value();
                if (Mathf.Abs(slider.value - v) > 0.0001f) slider.SetValueWithoutNotify(v);
                val.text = Mathf.RoundToInt(v * 100).ToString();
            }, null));
        }

        // 曲のリスト (前の設定の曲リストをそのまま。「曲を選ぶ」で開き、「もどる」で閉じる)
        private void BuildSongList(RectTransform page)
        {
            var sp = S.Rect(page, "SongPage");
            S.Stretch(sp);
            _songPage = sp.gameObject;
            int count = BgmCatalog.Selectable.Count;
            Heading(sp, "SongHead", 0, "曲を選ぶ", $"全 {count} 曲　再生ボタンで試聴（{BgmCatalog.PreviewSeconds:0} 秒）");
            var back = S.Button(sp, "SongBack", "もどる", S.ButtonKind.Normal, 22, () => { Click(); CloseSongList(); }, _font);
            S.Place((RectTransform)back.transform, 0, PageH - 56, 180, 52);

            var list = S.Rect(sp, "SongList");
            S.Place(list, 0, 40, RightW, SongListH);
            var vp = S.Rect(list, "Viewport");
            S.Stretch(vp, 0, 0, SongBarW + SongBarGap, 0);
            vp.gameObject.AddComponent<RectMask2D>();
            var hit = vp.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            var content = S.Rect(vp, "Content");
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = new Vector2(1, 1);
            content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = content.offsetMax = Vector2.zero;
            content.sizeDelta = new Vector2(0, count * (SongRowH + SongGap) - SongGap);
            float rowW = RightW - SongBarW - SongBarGap;
            for (int i = 0; i < count; i++) _songRows.Add(BuildSongRow(content, BgmCatalog.Selectable[i], i, rowW));

            var barBg = S.Image(list, "ScrollTrack", null, BoxFill);
            var brt = barBg.rectTransform;
            brt.anchorMin = new Vector2(1, 0); brt.anchorMax = new Vector2(1, 1); brt.pivot = new Vector2(1, 0.5f);
            brt.offsetMin = new Vector2(-SongBarW, 0); brt.offsetMax = Vector2.zero;
            var sb = barBg.gameObject.AddComponent<Scrollbar>();
            sb.direction = Scrollbar.Direction.BottomToTop;
            var handleArea = S.Rect(barBg.transform, "Area");
            S.Stretch(handleArea);
            var handle = S.Image(handleArea, "Handle", null, S.TealDeep);
            S.Stretch(handle.rectTransform);
            handle.raycastTarget = true;
            sb.handleRect = handle.rectTransform;
            sb.targetGraphic = handle;
            _songScroll = list.gameObject.AddComponent<ScrollRect>();
            _songScroll.viewport = vp;
            _songScroll.content = content;
            _songScroll.horizontal = false;
            _songScroll.vertical = true;
            _songScroll.movementType = ScrollRect.MovementType.Clamped;
            _songScroll.scrollSensitivity = 30;
            _songScroll.inertia = true;
            _songScroll.verticalScrollbar = sb;
            _songScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            _songPage.SetActive(false);
        }

        private SongRow BuildSongRow(RectTransform content, BgmTrack track, int i, float w)
        {
            var r = new SongRow { Track = track };
            var root = S.Image(content, "Song-" + track.Id, S.Cut(8), S.Line);
            S.Place(root.rectTransform, 0, i * (SongRowH + SongGap), w, SongRowH);
            r.Fill = S.Image(root.transform, "Fill", S.Cut(7), RowFill);
            S.Stretch(r.Fill.rectTransform, 1, 1, 1, 1);
            r.Edge = S.Image(root.transform, "Edge", S.CutRing(8, 3), S.Teal);
            S.Stretch(r.Edge.rectTransform);

            var play = S.Image(root.transform, "Preview", S.Cut(6), S.TealDeep);
            play.raycastTarget = true;
            S.Place(play.rectTransform, 12, 12, 52, 52);
            r.PlayFill = S.Image(play.transform, "Fill", S.Cut(5), BoxFill);
            S.Stretch(r.PlayFill.rectTransform, 2, 2, 2, 2);
            r.PlayIcon = S.Image(play.transform, "Icon", LineGame.MaskSprite("play", LineGame.IconPlay), S.Text, false);
            S.Place(r.PlayIcon.rectTransform, 14, 14, 24, 24);
            var pb = play.gameObject.AddComponent<Button>();
            pb.transition = Selectable.Transition.None;
            pb.navigation = new Navigation { mode = Navigation.Mode.None };
            var id = track.Id;
            pb.onClick.AddListener(() => { if (_audio != null) _audio.TogglePreview(id); RefreshSongs(); });
            play.gameObject.AddComponent<PressSink>().Target = r.PlayIcon.rectTransform;

            var num = L(root.transform, "Number", track.Id, 20, S.Dim);
            S.Place(num.rectTransform, 76, 24, 36, 28);
            var name = L(root.transform, "Name", track.Name, 24, S.Text);
            S.Place(name.rectTransform, 124, 8, 620, 34);
            S.Fit(name, 16);
            var len = L(root.transform, "Length", track.LengthText, 16, S.Sub);
            S.Place(len.rectTransform, 124, 44, 200, 24);

            r.Choose = Chip(root.transform, "Choose", "これにする", w - 12 - 160, 12, 160, 52, () =>
            {
                Click();
                if (_audio != null) _audio.SelectBgm(id);
                RefreshAll();
            });
            var used = S.Image(root.transform, "UsedTag", S.Cut(6), S.Teal);
            S.Place(used.rectTransform, w - 12 - 132, 18, 132, 40);
            var usedText = L(used.transform, "Text", "使用中", 20, S.Hex(0x06222A), TextAlignmentOptions.Center);
            S.Stretch(usedText.rectTransform);
            r.UsedTag = used.gameObject;

            var playing = S.Image(root.transform, "PlayingTag", S.CutRing(6, 1), S.TealDeep);
            S.Place(playing.rectTransform, w - 12 - 132 - 12 - 168, 18, 168, 40);
            for (int k = 0; k < 4; k++)
            {
                var bar = S.Image(playing.transform, "Eq" + k, null, S.Teal);
                var b = bar.rectTransform;
                b.anchorMin = b.anchorMax = new Vector2(0, 0);
                b.pivot = new Vector2(0.5f, 0);
                b.anchoredPosition = new Vector2(16 + k * 7, 9);
                b.sizeDelta = new Vector2(4, 22);
                r.EqBars.Add(bar);
            }
            r.PlayingText = L(playing.transform, "Text", "再生中", 20, S.Teal, TextAlignmentOptions.Left);
            S.Place(r.PlayingText.rectTransform, 50, 4, 112, 32);
            S.Fit(r.PlayingText, 14);
            r.PlayingTag = playing.gameObject;

            var pv = S.Rect(root.transform, "PreviewBox");
            S.Place(pv, w - 12 - 160 - 20 - 220, 12, 220, 52);
            var pvLabel = L(pv, "Label", "試聴中", 16, S.Text);
            S.Place(pvLabel.rectTransform, 0, 4, 100, 24);
            r.PreviewTime = L(pv, "Time", "0:00 / 0:30", 16, S.Sub, TextAlignmentOptions.Right);
            S.Place(r.PreviewTime.rectTransform, 80, 4, 140, 24);
            var track0 = S.Image(pv, "Track", null, BoxFill);
            S.Place(track0.rectTransform, 0, 34, 220, 6);
            var fill = S.Image(track0.transform, "Fill", null, PreviewEdge);
            var frt = fill.rectTransform;
            frt.anchorMin = new Vector2(0, 0); frt.anchorMax = new Vector2(0, 1); frt.pivot = new Vector2(0, 0.5f);
            frt.anchoredPosition = Vector2.zero; frt.sizeDelta = Vector2.zero;
            r.PreviewBar = frt;
            r.PreviewBox = pv.gameObject;
            return r;
        }

        // ---------------- データ ----------------

        private GameObject BuildDataPage(Transform t)
        {
            var page = Page(t, "Page-Data");
            if (_host.Title) Heading(page, "RunHead", 0, "保存中のラン", "見るだけ");
            else Heading(page, "RunHead", 0, "いまのラン", "15 秒ごとに自動で保存");
            _runCard = BuildRunCard(page, 36);

            Heading(page, "RecordHead", 172, "記録", "ランが終わっても残る");
            string[] labels = { "開拓ポイント", "開拓ツリー", "実績", "いちばん遠く" };
            float bw = (RightW - 16 * 3) / 4f;
            for (int i = 0; i < 4; i++)
            {
                var box = S.Image(page, "Record" + i, S.Cut(6), RowFill);
                S.Place(box.rectTransform, i * (bw + 16), 208, bw, 96);
                var e = S.Image(box.transform, "Edge", S.CutRing(6, 1), S.Line);
                S.Stretch(e.rectTransform);
                var lb = L(box.transform, "Label", labels[i], 16, S.Sub);
                S.Place(lb.rectTransform, 16, 12, bw - 32, 24);
                _recordValues[i] = L(box.transform, "Value", "", 32, S.Text);
                S.Place(_recordValues[i].rectTransform, 16, 42, bw - 32, 44);
                S.Fit(_recordValues[i], 18);
            }
            _recordValues[0].color = S.Teal;

            Heading(page, "OtherHead", 336, "そのほか", "データの初期化はここ"); // Issue #190
            float y = 372;
            if (!_host.Title)
            {
                var title = Row(page, "ToTitle", y, "タイトルへ戻る", "いまのランは保存され、タイトルの「再開」で続きから遊べる", WideW);
                Wide(title, "ToTitleButton", "タイトルへ戻る", RightW - WideW, 4, false, () => _host.ToTitle?.Invoke());
                y += RowH;
            }
            var wipe = Row(page, "Wipe", y, "すべてのデータを消す",
                _host.Title ? "保存中のラン・開拓ツリー・実績・記録・設定もすべて消える" : "開拓ツリー・実績・記録・設定もすべて消える", WideW);
            Wide(wipe, "WipeButton", "消す…", RightW - WideW, 4, true, AskWipe);
            y += RowH;
            if (_host.Title && _host.QuitGame != null && CanQuitGame)
            {
                var quit = Row(page, "QuitGame", y, "ゲームを終わる", "PC 版だけ", WideW);
                Wide(quit, "QuitGameButton", "終わる", RightW - WideW, 4, false, () => _host.QuitGame?.Invoke());
                y += RowH;
            }
            var ver = S.Rect(page, "VersionRow");
            S.Place(ver, 0, y, RightW, RowH);
            var vl = L(ver, "Title", "バージョン", 26, S.Text);
            S.Place(vl.rectTransform, 4, 18, 300, 36);
            var vv = L(ver, "Version", VersionText(), 24, S.Sub);
            S.Place(vv.rectTransform, 328, 18, RightW - 328, 36);
            S.Fit(vv, 16);
            return page.gameObject;
        }

        /// <summary>「ゲームを終わる」を出すか (PC 版 = スタンドアロンだけ。ブラウザ・スマホでは出さない)。</summary>
        public static bool CanQuitGame =>
            Application.platform == RuntimePlatform.WindowsPlayer || Application.platform == RuntimePlatform.OSXPlayer ||
            Application.platform == RuntimePlatform.LinuxPlayer;

        /// <summary>「v0.9.0（save 9）」。</summary>
        public static string VersionText()
        {
            string v = string.IsNullOrWhiteSpace(Application.version) ? "?" : Application.version.Trim();
            if (!v.StartsWith("v") && !v.StartsWith("V")) v = "v" + v;
            return $"{v}（save {LineSave.CurrentVersion}）";
        }

        private RunCard BuildRunCard(RectTransform page, float y)
        {
            var c = new RunCard();
            var root = S.Image(page, "RunCard", S.Cut(8), RowSelFill);
            S.Place(root.rectTransform, 0, y, RightW, 104);
            c.Edge = S.Image(root.transform, "Edge", S.CutRing(8, 3), S.Teal);
            S.Stretch(c.Edge.rectTransform);
            c.Dashed = S.Image(root.transform, "Dashed", S.Dashed(), S.EmptyDash);
            c.Dashed.type = Image.Type.Tiled;
            S.Stretch(c.Dashed.rectTransform);

            var filled = S.Rect(root.transform, "Filled");
            S.Stretch(filled);
            c.Filled = filled.gameObject;
            c.Planet = L(filled, "Planet", "", 30, S.Text);
            S.Place(c.Planet.rectTransform, 20, 12, 540, 42);
            S.Fit(c.Planet, 18);
            var ship = L(filled, "ShipLabel", "船", 16, S.Sub);
            S.Place(ship.rectTransform, 20, 64, 30, 24);
            var barBg = S.Image(filled, "BarBg", null, BoxFill);
            S.Place(barBg.rectTransform, 72, 72, 400, 8);
            var bar = S.Image(barBg.transform, "Bar", null, S.Orange);
            c.Bar = bar.rectTransform;
            c.Bar.anchorMin = new Vector2(0, 0); c.Bar.anchorMax = new Vector2(0, 1); c.Bar.pivot = new Vector2(0, 0.5f);
            c.Bar.anchoredPosition = Vector2.zero; c.Bar.sizeDelta = Vector2.zero;
            c.Percent = L(filled, "Percent", "", 20, S.Text, TextAlignmentOptions.Right);
            S.Place(c.Percent.rectTransform, 470, 60, 70, 28);
            c.Oxygen = L(filled, "Oxygen", "", 22, S.Text);
            S.Place(c.Oxygen.rectTransform, 584, 16, 420, 32);
            c.Saved = L(filled, "Saved", "", 22, S.Text);
            S.Place(c.Saved.rectTransform, 584, 54, 420, 32);
            if (_host.Title)
            {
                c.NoteA = L(filled, "Note", "続きはタイトルの「再開」\n消すのは「新しく発進」から", 16, S.Dim, TextAlignmentOptions.Right);
                S.Place(c.NoteA.rectTransform, RightW - 20 - 320, 26, 320, 52);
            }
            else
            {
                var quit = S.Button(filled, "QuitRun", "いまのランをやめる", S.ButtonKind.Normal, 26, () => { Click(); AskQuitRun(); }, _font);
                S.Place((RectTransform)quit.transform, RightW - 20 - 280, 20, 280, 64);
                PaintDanger(quit);
            }

            var empty = S.Rect(root.transform, "Empty");
            S.Stretch(empty);
            c.Empty = empty.gameObject;
            var et = L(empty, "Text", "保存中のランはありません", 26, S.Dim);
            S.Place(et.rectTransform, 24, 18, 700, 36);
            var en = L(empty, "Note", "「発進」で新しいランが始まります", 16, S.Dim);
            S.Place(en.rectTransform, 24, 60, 700, 24);
            return c;
        }

        private static string PlanetName(LineState s) => LineLayouts.PlanetName(s.Planet);

        private void RefreshData()
        {
            var s = _host.Run?.Invoke();
            bool has = s != null && !s.RunOver;
            _runCard.Filled.SetActive(has);
            _runCard.Empty.SetActive(!has);
            _runCard.Dashed.gameObject.SetActive(!has);
            _runCard.Edge.gameObject.SetActive(has);
            if (has)
            {
                _runCard.Planet.text = $"{PlanetName(s)}（惑星 {Math.Max(0, s.Planet)}）";
                _runCard.Bar.sizeDelta = new Vector2(400f * (float)s.Completion, 0);
                _runCard.Percent.text = $"{Math.Floor(s.Completion * 100):0}%";
                _runCard.Oxygen.text = $"<size=75%><color=#9BB6B4>残り酸素</color></size>　{LineOxygen.Text(s.OxygenLeft)}";
                if (_host.Title)
                {
                    long saved = s.SavedUnix;
                    _runCard.Saved.text = $"<size=75%><color=#9BB6B4>保存した日時</color></size>　{(saved > 0 ? DateTimeOffset.FromUnixTimeSeconds(saved).ToLocalTime().ToString("M/d HH:mm") : "—")}";
                }
                else
                {
                    float ago = _host.SecondsSinceSave != null ? _host.SecondsSinceSave() : -1;
                    _runCard.Saved.text = $"<size=75%><color=#9BB6B4>最後の保存</color></size>　{(ago < 0 ? "まだ" : ago < 60 ? $"{Mathf.FloorToInt(ago)} 秒前" : $"{Mathf.FloorToInt(ago / 60)} 分前")}";
                }
            }
            var r = LineRun.Records(s);
            _recordValues[0].text = $"◆ {LineNumbers.Format(Math.Floor(r.Points))}";
            _recordValues[1].text = $"{r.TreeLevels} / {r.TreeTotal} 段";
            _recordValues[2].text = $"{r.Achievements} / {r.AchievementTotal}";
            _recordValues[3].text = $"惑星 {r.Farthest}";
        }

        // ---------------- 確認 ----------------

        private void AskQuitRun()
        {
            var s = _host.Run?.Invoke();
            if (s == null) return;
            if (!MotionPrefs.ConfirmDanger) { DoQuitRun(); return; }
            ConfirmKind = "quit";
            _confirm.Show("いまのランをやめますか？", $"{PlanetName(s)}（惑星 {Math.Max(0, s.Planet)}）・船 {Math.Floor(s.Completion * 100):0}%",
                "このランは終わりになり、続きからは遊べません。\n" + LineRun.CreditNote(s), null, "ランをやめる", true, DoQuitRun);
        }

        private void DoQuitRun()
        {
            ConfirmKind = null;
            _host.QuitRun?.Invoke();
        }

        /// <summary>
        /// 「すべてのデータを消す」の確かめ。消えるものを1行ずつ並べる (Issue #190: 初期化の対象を画面に明示する。
        /// 変更前は「保存中のラン・開拓ツリー・実績・記録・設定もすべて消えます。」の1行)。
        /// 新核のセーブ (全スロット。開拓ツリー・開拓データ・実績・記録はセーブの中)・案内の進み具合・設定を消す。旧核のセーブは消さない。
        /// </summary>
        private void AskWipe()
        {
            ConfirmKind = "wipe";
            _confirm.Show("すべてのデータを消しますか？", null,
                $"保存中のラン（スロット 1〜{LineGame.SlotCount}）・開拓ツリー・開拓データ\n実績・記録（いちばん遠くなど）・案内の進み具合\n設定（音量・見やすさなど）",
                "もう一度「消す」を押すと消えます（元に戻せません）", "もう一度で消す", true, () =>
                {
                    ConfirmKind = null;
                    _host.WipeAll?.Invoke();
                    if (_audio != null) _audio.ReloadPrefs();
                    RefreshAll();
                });
        }

        // ================= 開く・閉じる・表示の更新 =================

        public void Open()
        {
            gameObject.SetActive(true);
            transform.SetAsLastSibling();
            _confirm.Hide();
            ConfirmKind = null;
            CloseSongList();
            TextScaler.Apply(transform);
            ShowCategory(MotionPrefs.LastCategory);
        }

        public void Close()
        {
            if (_audio != null) _audio.StopPreview();
            _confirm.Hide();
            ConfirmKind = null;
            gameObject.SetActive(false);
            _host.Closed?.Invoke();
        }

        public void ShowCategory(SettingsCategory cat)
        {
            if (_audio != null && cat != _cat) _audio.StopPreview();
            if (cat != SettingsCategory.Sound) CloseSongList();
            _cat = cat;
            MotionPrefs.LastCategory = cat;
            foreach (var kv in _catViews)
            {
                bool sel = kv.Key == cat;
                var v = kv.Value;
                v.fill.color = sel ? RowSelFill : RowFill;
                v.edge.gameObject.SetActive(sel);
                v.band.gameObject.SetActive(sel);
                v.icon.color = sel ? S.Teal : S.Sub;
                v.name.color = sel ? Color.white : S.Sub;
            }
            foreach (var kv in _pages) kv.Value.SetActive(kv.Key == cat);
            RefreshAll();
        }

        public void OpenSongList()
        {
            if (_songPage == null) return;
            _songPage.SetActive(true);
            _soundMain.SetActive(false);
            RefreshSongs();
            ScrollToUsedSong();
        }

        public void CloseSongList()
        {
            if (_songPage == null) return;
            if (_audio != null) _audio.StopPreview();
            _songPage.SetActive(false);
            _soundMain.SetActive(true);
            RefreshAll();
        }

        private void ScrollToUsedSong()
        {
            if (_songScroll == null || _audio == null) return;
            int idx = _songRows.FindIndex(r => r.Track.Id == _audio.SelectedBgm);
            float total = _songRows.Count * (SongRowH + SongGap) - SongGap;
            float max = Mathf.Max(0, total - SongListH);
            if (idx < 0 || max <= 0) return;
            float top = idx * (SongRowH + SongGap);
            _songScroll.content.anchoredPosition = new Vector2(0, Mathf.Clamp(top - (SongListH - SongRowH) / 2, 0, max));
        }

        public void RefreshAll()
        {
            if (_stage == null) return;
            foreach (var (refresh, _) in _refreshers) refresh();
            if (_cat == SettingsCategory.Data) RefreshData();
            if (SongListOpen) RefreshSongs();
            _host.Changed?.Invoke();
        }

        private void Update()
        {
            if (_cat == SettingsCategory.Data && Time.frameCount % 15 == 0) RefreshData(); // 残り酸素・最後の保存
            if (SongListOpen)
            {
                RefreshSongs();
                if (!MotionPrefs.Reduced) _eqTime += Time.unscaledDeltaTime;
            }
        }

        private void RefreshSongs()
        {
            if (_audio == null) return;
            string used = _audio.SelectedBgm, preview = _audio.PreviewBgm;
            bool mainPaused = _audio.MainPausedForPreview || preview != null;
            foreach (var r in _songRows)
            {
                bool isUsed = r.Track.Id == used, isPreview = r.Track.Id == preview;
                r.Fill.color = isPreview ? RowPreviewFill : isUsed ? RowSelFill : RowFill;
                r.Edge.gameObject.SetActive(isUsed || isPreview);
                r.Edge.color = isPreview ? PreviewEdge : S.Teal;
                r.Edge.sprite = S.CutRing(8, isPreview ? 2 : 3);
                r.PlayFill.color = isPreview ? PreviewEdge : BoxFill;
                r.PlayIcon.sprite = isPreview ? LineGame.MaskSprite("stop", LineGame.IconStop) : LineGame.MaskSprite("play", LineGame.IconPlay);
                r.PlayIcon.color = isPreview ? BoxFill : S.Text;
                r.UsedTag.SetActive(isUsed && !isPreview);
                r.PlayingTag.SetActive(isUsed && !isPreview);
                r.Choose.Button.gameObject.SetActive(!isUsed || isPreview);
                SetChip(r.Choose, false, true);
                r.PreviewBox.SetActive(isPreview);
                if (isUsed)
                {
                    r.PlayingText.text = mainPaused ? "一時停止中" : "再生中";
                    r.PlayingText.color = mainPaused ? S.Dim : S.Teal;
                    for (int k = 0; k < r.EqBars.Count; k++)
                    {
                        var b = r.EqBars[k];
                        b.color = mainPaused ? S.Dim : S.Teal;
                        float h = mainPaused || MotionPrefs.Reduced ? EqRest[k % EqRest.Length]
                            : 0.3f + 0.7f * Mathf.Abs(Mathf.Sin(_eqTime * (5.1f + k * 1.7f) + k));
                        b.rectTransform.localScale = new Vector3(1, h, 1);
                    }
                }
                if (isPreview)
                {
                    float el = _audio.PreviewElapsed;
                    r.PreviewTime.text = _audio.PreviewLoading ? "準備中…" : $"{BgmCatalog.Clock(el)} / {BgmCatalog.Clock(BgmCatalog.PreviewSeconds)}";
                    r.PreviewBar.sizeDelta = new Vector2(220f * Mathf.Clamp01(el / (float)BgmCatalog.PreviewSeconds), 0);
                }
            }
        }

        private void Click() { if (_audio != null) _audio.Play(Sfx.Click); }

        // ================= 確かめ用 (プローブ) =================

        /// <summary>
        /// set:… の確かめ用。cat:game|screen|sound|data / songs / back / preview:id / stop / choose:id /
        /// set:キー:値 (countdown・hints・confirm・shake・flash・text・color・fps・vibrate・motion・numbers・mute・bgmute・tutnext) /
        /// ask:quit|wipe / cancel / yes / opening (オープニングを流す)。
        /// </summary>
        public void RunProbe(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            string b = p.Length > 2 ? p[2] : "";
            string c = p.Length > 3 ? p[3] : "";
            switch (a)
            {
                case "open": Open(); break;
                case "close": Close(); break;
                case "cat":
                    if (!IsOpen) Open();
                    ShowCategory(b == "screen" || b == "video" ? SettingsCategory.Screen : b == "sound" ? SettingsCategory.Sound
                        : b == "data" || b == "system" ? SettingsCategory.Data : SettingsCategory.Game);
                    break;
                case "songs": if (!IsOpen) Open(); ShowCategory(SettingsCategory.Sound); OpenSongList(); break;
                case "back": CloseSongList(); break;
                case "opening": _host.PlayOpening?.Invoke(); break; // 「オープニングをもう一度見る」の「見る」
                case "preview": if (_audio != null) _audio.StartPreview(b); RefreshSongs(); break;
                case "stop": if (_audio != null) _audio.StopPreview(); RefreshSongs(); break;
                case "choose": if (_audio != null) _audio.SelectBgm(b); RefreshAll(); break;
                case "set":
                    int.TryParse(c, out int v);
                    switch (b)
                    {
                        case "countdown": MotionPrefs.SetInt(MotionPrefs.CountdownKey, v); break;
                        case "hints": MotionPrefs.SetInt(MotionPrefs.HintsKey, v); break;
                        case "confirm": MotionPrefs.SetInt(MotionPrefs.ConfirmKey, v); break;
                        case "shake": MotionPrefs.SetInt(MotionPrefs.ShakeKey, v); break;
                        case "flash": MotionPrefs.SetInt(MotionPrefs.FlashKey, v); break;
                        case "text": MotionPrefs.SetInt(MotionPrefs.TextKey, v); break;
                        case "color": MotionPrefs.SetInt(MotionPrefs.ColorAssistKey, v); break;
                        case "fps": MotionPrefs.SetInt(MotionPrefs.FpsKey, v); break;
                        case "vibrate": MotionPrefs.SetInt(MotionPrefs.VibrateKey, v); break;
                        case "tutnext": MotionPrefs.SetInt(MotionPrefs.TutorialNextKey, v); break;
                        case "motion": MotionPrefs.SetMotion(v == 1 ? MotionLevel.Reduced : MotionLevel.Standard); MotionPrefs.NotifyChanged(); break;
                        case "numbers": MotionPrefs.SetNumbers(v == 1 ? NumberStyle.Comma : NumberStyle.Man); MotionPrefs.NotifyChanged(); break;
                        case "mute": if (_audio != null) _audio.SetMuted(v == 1); break;
                        case "bgmute": if (_audio != null) _audio.SetBackgroundMute(v == 1); break;
                    }
                    RefreshAll();
                    break;
                case "ask":
                    if (!IsOpen) Open();
                    ShowCategory(SettingsCategory.Data);
                    if (b == "quit") AskQuitRun(); else if (b == "wipe") AskWipe();
                    break;
                case "cancel": _confirm.Hide(); ConfirmKind = null; break;
                case "yes": _confirm.Yes(); break;
            }
        }

        /// <summary>プローブの JSON の中身 ("settings":{...})。</summary>
        public string ProbeJson()
        {
            string cat = _cat switch { SettingsCategory.Screen => "screen", SettingsCategory.Sound => "sound", SettingsCategory.Data => "data", _ => "game" };
            return $"{{\"open\":{(IsOpen ? "true" : "false")},\"cat\":\"{cat}\",\"songs\":{(SongListOpen ? "true" : "false")}," +
                   $"\"confirm\":\"{(ConfirmOpen ? ConfirmKind ?? "?" : "")}\",\"countdown\":{MotionPrefs.CountdownSeconds},\"hints\":{(MotionPrefs.Hints ? "true" : "false")}," +
                   $"\"shake\":{(int)MotionPrefs.Shake},\"text\":{(int)MotionPrefs.Text},\"fps\":{MotionPrefs.FrameRate},\"mute\":{(_audio != null && _audio.Muted ? "true" : "false")}," +
                   $"\"tutnext\":{(PlayerPrefs.GetInt(MotionPrefs.TutorialNextKey, 0) == 1 ? "true" : "false")}}}";
        }

        // ================= 部品 =================

        private ChipView Chip(Transform parent, string name, string label, float x, float y, float w, float h, Action onClick)
        {
            var v = new ChipView();
            var edge = S.Image(parent, name, S.Cut(8), S.Line);
            edge.raycastTarget = true;
            S.Place(edge.rectTransform, x, y, w, h);
            v.Edge = edge;
            v.Fill = S.Image(edge.transform, "Fill", S.Cut(7), RowFill);
            S.Stretch(v.Fill.rectTransform, 1, 1, 1, 1);
            v.Label = L(edge.transform, "Label", label, 22, S.Sub, TextAlignmentOptions.Center);
            S.Stretch(v.Label.rectTransform, 6, 0, 6, 0);
            S.Fit(v.Label, 14);
            v.Button = edge.gameObject.AddComponent<Button>();
            v.Button.transition = Selectable.Transition.None;
            v.Button.navigation = new Navigation { mode = Navigation.Mode.None };
            v.Button.onClick.AddListener(() => onClick());
            edge.gameObject.AddComponent<PressSink>().Target = v.Label.rectTransform;
            return v;
        }

        /// <summary>選択中 = ティールの縁と塗り・白い文字。無効 = 灰色。</summary>
        private static void SetChip(ChipView v, bool selected, bool enabled)
        {
            if (v == null) return;
            v.Button.interactable = enabled;
            v.Edge.color = !enabled ? S.Hex(0x2E4A50) : selected ? S.Teal : S.Line;
            v.Fill.color = selected ? S.Hex(0x15565C) : RowFill;
            v.Label.color = !enabled ? S.Dim : selected ? Color.white : S.Sub;
        }
    }

    /// <summary>
    /// 確認のダイアログ (720×400。モックの「いまのランをやめますか？」「すべてのデータを消しますか？」「新しく発進しますか？」)。
    /// 画面全体の暗幕の上に出す。赤い行 (warn) と、その下の灰色の行 (note) は無ければ詰める。
    /// </summary>
    public sealed class ConfirmDialog
    {
        private GameObject _layer;
        private Image _corner;
        private TextMeshProUGUI _title, _info, _warn, _note;
        private Button _yes;
        private Action _action;

        public bool IsOpen => _layer != null && _layer.activeSelf;

        public static ConfirmDialog Build(Transform parent, TMP_FontAsset font)
        {
            var d = new ConfirmDialog();
            var layer = S.Image(parent, "ConfirmDim", null, S.Scrim);
            layer.raycastTarget = true;
            S.Stretch(layer.rectTransform);
            d._layer = layer.gameObject;
            var stage = DesignStage.Make(layer.transform, "Stage");
            var box = S.Panel(stage, "ConfirmPanel", SettingsPanel.PanelFill, S.TealDeep, 16);
            box.raycastTarget = true;
            var brt = box.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(720, 400);
            d._corner = box.transform.Find("Corner").GetComponent<Image>();
            d._title = S.Label(box.transform, "Title", "", 34, S.Text, TextAlignmentOptions.Center, font);
            S.Fit(d._title, 20);
            d._info = S.Label(box.transform, "Info", "", 20, S.Sub, TextAlignmentOptions.Center, font);
            S.Fit(d._info, 14);
            d._warn = S.Label(box.transform, "Warn", "", 21, SettingsPanel.DangerRed, TextAlignmentOptions.Center, font);
            d._warn.lineSpacing = 18;
            d._note = S.Label(box.transform, "Note", "", 19, S.Sub, TextAlignmentOptions.Center, font);
            S.Fit(d._note, 14);
            var cancel = S.Button(box.transform, "ConfirmCancel", "やめる", S.ButtonKind.Normal, 26, () => d.Hide(), font);
            S.Place((RectTransform)cancel.transform, 80, 300, 240, 64);
            d._yes = S.Button(box.transform, "ConfirmYes", "", S.ButtonKind.Normal, 26, () => d.Yes(), font);
            S.Place((RectTransform)d._yes.transform, 340, 296, 300, 72);
            SettingsPanel.PaintDanger(d._yes);
            d._layer.SetActive(false);
            return d;
        }

        /// <summary>出す。info・warn・note は null なら詰める。danger なら角を赤く。</summary>
        public void Show(string title, string info, string warn, string note, string yes, bool danger, Action action)
        {
            float y = 60;
            _title.text = title;
            S.Place(_title.rectTransform, 40, y, 640, 48);
            y += 60;
            Line(_info, info, ref y, 32);
            int warnLines = string.IsNullOrEmpty(warn) ? 0 : warn.Split('\n').Length;
            Line(_warn, warn, ref y, 34 * warnLines);
            Line(_note, note, ref y, 32);
            _corner.color = danger ? SettingsPanel.DangerRed : S.Orange;
            S.SetLabel(_yes, yes);
            _action = action;
            _layer.SetActive(true);
            _layer.transform.SetAsLastSibling();
        }

        private static void Line(TextMeshProUGUI t, string text, ref float y, float h)
        {
            bool on = !string.IsNullOrEmpty(text);
            t.gameObject.SetActive(on);
            if (!on) return;
            t.text = text;
            S.Place(t.rectTransform, 40, y, 640, h);
            y += h + 8;
        }

        public void Hide() { if (_layer != null) _layer.SetActive(false); }

        public void Yes()
        {
            if (!IsOpen) return;
            Hide();
            var a = _action;
            _action = null;
            a?.Invoke();
        }
    }

    /// <summary>
    /// 1920×1080 の設計の座標の入れ物。親の大きさに合わせて拡大・縮小する (縦か横の足りない方に合わせる)。
    /// </summary>
    public sealed class DesignStage : MonoBehaviour
    {
        public const float W = 1920, H = 1080;
        private RectTransform _rt, _parent;
        private Vector2 _last;

        public static RectTransform Make(Transform parent, string name)
        {
            var rt = S.Rect(parent, name);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(W, H);
            var d = rt.gameObject.AddComponent<DesignStage>();
            d._rt = rt;
            d._parent = parent as RectTransform;
            d.Fit();
            return rt;
        }

        private void LateUpdate() => Fit();

        private void Fit()
        {
            if (_parent == null || _rt == null) return;
            var size = _parent.rect.size;
            if (size == _last || size.x <= 0 || size.y <= 0) return;
            _last = size;
            float k = Mathf.Min(size.x / W, size.y / H);
            _rt.localScale = new Vector3(k, k, 1);
        }
    }

    /// <summary>
    /// 設定「文字の大きさ」: 大きい = 文字を枠に収まる範囲で、ひとつ上の段 (12 足す) まで大きくする (Issue #196。変更前: 最大 1.2 倍)。枠は変えない (並びは崩れない)。
    /// 最初に見たときの大きさを覚えておき、ふつうに戻すとその大きさに戻す。
    /// </summary>
    public static class TextScaler
    {
        private sealed class Memo : MonoBehaviour
        {
            public bool Auto;
            public float Size, Min, Max;
        }

        public static void Apply(Transform root)
        {
            if (root == null) return;
            bool large = MotionPrefs.Text == TextSize.Large;
            foreach (var t in root.GetComponentsInChildren<TextMeshProUGUI>(true))
            {
                var m = t.GetComponent<Memo>();
                if (m == null)
                {
                    if (!large) continue; // まだ一度も大きくしていない文字は、そのまま
                    m = t.gameObject.AddComponent<Memo>();
                    m.Auto = t.enableAutoSizing;
                    m.Size = t.fontSize;
                    m.Min = t.enableAutoSizing ? t.fontSizeMin : t.fontSize;
                    m.Max = t.enableAutoSizing ? t.fontSizeMax : t.fontSize;
                }
                if (large)
                {
                    t.enableAutoSizing = true;
                    t.fontSizeMin = m.Min;
                    t.fontSizeMax = ConsoleSkin.PixelSize(m.Max) + GameSettings.LargeTextStep; // ひとつ上の段 (Issue #196。変更前: 1.2 倍)
                }
                else
                {
                    t.enableAutoSizing = m.Auto;
                    t.fontSizeMin = m.Min;
                    t.fontSizeMax = ConsoleSkin.PixelSize(m.Max);
                    if (!m.Auto) t.fontSize = ConsoleSkin.PixelSize(m.Size);
                }
            }
        }
    }
}

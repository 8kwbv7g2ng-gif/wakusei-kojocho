using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using WakuseiKojocho.Core;
using WakuseiKojocho.Core.Bgm;
using WakuseiKojocho.Core.Line;
using S = WakuseiKojocho.UnitySide.ConsoleSkin;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 設定パネル (Issue #60。モック Tools/design-mock-settings)。チェーン画面の上に重ね、左にカテゴリ (システム・ビデオ・サウンド)、
    /// 右にその項目を出す。変更はすぐ反映して自動で保存する (保存ボタンは置かない)。座標はモックの 1920×1080 のまま。
    ///
    /// - サウンド: BGM の曲リスト (曲数から作る。高さ固定で縦スクロール)・試聴 30 秒・「これにする」・BGM 音量・効果音 ON/OFF・効果音音量
    /// - システム: 新しい工場のセーブ (いまはスロット1だけを使う)・ほかのスロットの削除・タイトルへ戻る・バージョン
    /// - ビデオ: 演出の動き (標準 / 控えめ)・数値の表記 (1.2万 / 12,000)
    /// 試聴中に閉じた・カテゴリを変えたときは試聴を止め、使用中の曲を続きから再開する。
    /// </summary>
    public sealed partial class LineGame
    {
        // ---- 寸法 (モックの値) ----
        private const float SetPanelW = 1728, SetPanelH = 984, SetPad = 32;
        private const float SetBodyTop = SetPad + 64 + 16 + 20; // 見出し 64・区切り線の上 16・下 20
        private const float SetLeftW = 360, SetCatH = 104, SetCatGap = 12;
        private const float SetRightX = SetPad + SetLeftW + 24 + 1 + 24;
        private const float SetRightW = SetPanelW - SetRightX - SetPad;
        private const float SongListH = 440, SongRowH = 76, SongGap = 8, SongBarW = 8, SongBarGap = 24;
        private const float VolRowH = 80;
        private const int CoreSlotCount = 3;

        private static readonly Color SetFill = new Color(9 / 255f, 26 / 255f, 34 / 255f, 0.97f);
        private static readonly Color RowFill = S.Hex(0x0F2A33);
        private static readonly Color RowSelFill = S.Hex(0x11404A);
        private static readonly Color RowPreviewFill = S.Hex(0x12303A);
        private static readonly Color PreviewEdge = S.Hex(0xCFE9E6);
        private static readonly Color DangerRed = S.Hex(0xFF6B5E);
        private static readonly Color DangerFill = S.Hex(0x2A1414);

        private GameObject _settingsPanel;
        private SettingsCategory _setCat;
        private readonly Dictionary<SettingsCategory, (Image fill, Image edge, Image band, Image icon, TextMeshProUGUI name, TextMeshProUGUI desc, RectTransform label)> _catViews
            = new Dictionary<SettingsCategory, (Image, Image, Image, Image, TextMeshProUGUI, TextMeshProUGUI, RectTransform)>();
        private readonly Dictionary<SettingsCategory, GameObject> _catPages = new Dictionary<SettingsCategory, GameObject>();

        // サウンド
        private readonly List<SongRow> _songRows = new List<SongRow>();
        private ScrollRect _songScroll;
        private SliderView _bgmVol, _seVol;
        private ChipView _seOn, _seOff;
        private float _eqTime;
        private static readonly float[] EqRest = { 0.5f, 0.8f, 0.4f, 0.65f }; // 止めたときの棒の高さ

        // システム
        private readonly List<SlotRow> _slotRows = new List<SlotRow>();
        private GameObject _confirmLayer;
        private Image _confirmCorner;
        private TextMeshProUGUI _confirmTitle, _confirmInfo, _confirmWarn;
        private Button _confirmYes;
        private Action _confirmAction;

        // ビデオ
        private ChipView _motionStd, _motionLow, _numMan, _numComma;

        private sealed class ChipView
        {
            public Button Button;
            public Image Edge, Fill;
            public TextMeshProUGUI Label;
        }

        private sealed class SliderView
        {
            public Slider Slider;
            public Image Track, Fill, Knob, KnobEdge;
            public TextMeshProUGUI Title, Value;
            public Image ValueEdge;
        }

        private sealed class SongRow
        {
            public BgmTrack Track;
            public RectTransform Rect;
            public Image Fill, Edge;
            public Button PlayButton;
            public Image PlayFill, PlayIcon;
            public TextMeshProUGUI Number, Name, Length;
            public GameObject PlayingTag, UsedTag, PreviewBox;
            public TextMeshProUGUI PlayingText, PreviewTime;
            public readonly List<Image> EqBars = new List<Image>();
            public RectTransform PreviewBar;
            public ChipView Choose;
        }

        private sealed class SlotRow
        {
            public int Slot;
            public Image Fill, Edge, Dashed;
            public GameObject Filled, Empty;
            public TextMeshProUGUI Planet, Percent, Time, Saved;
            public RectTransform Bar;
            public GameObject PlayingTag;
            public ChipView Delete;
        }

        // ================= 作る =================

        private void BuildSettingsPanel()
        {
            var scrim = S.Image(_root, "SettingsDim", null, S.Scrim);
            scrim.raycastTarget = true;
            S.Stretch(scrim.rectTransform);
            _settingsPanel = scrim.gameObject;

            var panel = S.Panel(scrim.transform, "SettingsPanel", SetFill, S.TealDeep, 16);
            var prt = panel.rectTransform;
            prt.anchorMin = prt.anchorMax = prt.pivot = new Vector2(0.5f, 0.5f);
            prt.anchoredPosition = Vector2.zero; // 21:9 でも幅は 1728 のまま中央 (増えた分は暗幕だけ)
            prt.sizeDelta = new Vector2(SetPanelW, SetPanelH);
            panel.transform.Find("Corner").GetComponent<Image>().color = S.Orange;
            panel.raycastTarget = true;
            var t = panel.transform;

            var title = L(t, "Title", "設定", 32, S.Text);
            S.Place(title.rectTransform, SetPad, SetPad, 300, 64);
            var close = S.Button(t, "SettingsClose", "× 閉じる", S.ButtonKind.Normal, 26, () => { Sound(Sfx.Click); CloseSettings(); }, _font);
            var crt = (RectTransform)close.transform;
            crt.anchorMin = crt.anchorMax = crt.pivot = new Vector2(1, 1);
            crt.anchoredPosition = new Vector2(-SetPad, -(SetPad + 4));
            crt.sizeDelta = new Vector2(160, 56);
            var sep = S.Image(t, "Sep", null, S.Line);
            var srt = sep.rectTransform;
            srt.anchorMin = new Vector2(0, 1);
            srt.anchorMax = new Vector2(1, 1);
            srt.offsetMin = new Vector2(SetPad, -(SetPad + 64 + 17));
            srt.offsetMax = new Vector2(-SetPad, -(SetPad + 64 + 16));

            // 左のカテゴリ (モックの並び: システム・ビデオ・サウンド)
            BuildCategory(t, SettingsCategory.System, 0, "システム", "セーブ・タイトル・バージョン", IconGear);
            BuildCategory(t, SettingsCategory.Video, 1, "ビデオ", "画面の表示", IconMonitor);
            BuildCategory(t, SettingsCategory.Sound, 2, "サウンド", "BGM・効果音", IconSpeaker);
            var vline = S.Image(t, "ColumnLine", null, S.Line);
            S.Place(vline.rectTransform, SetPad + SetLeftW + 24, SetBodyTop, 1, SetPanelH - SetBodyTop - SetPad);

            _catPages[SettingsCategory.Sound] = BuildSoundPage(t);
            _catPages[SettingsCategory.System] = BuildSystemPage(t);
            _catPages[SettingsCategory.Video] = BuildVideoPage(t);

            var note = L(t, "AutoSaveNote", "変更はすぐに反映され、自動で保存されます", 16, S.Dim);
            S.Place(note.rectTransform, SetRightX, SetPanelH - SetPad - 24, SetRightW, 24);

            BuildConfirmDialog(scrim.transform);
            _settingsPanel.SetActive(false);
        }

        private void BuildCategory(Transform t, SettingsCategory cat, int index, string name, string desc, string[] icon)
        {
            var root = S.Image(t, "Cat-" + cat, S.Cut(10), S.Line);
            root.raycastTarget = true;
            S.Place(root.rectTransform, SetPad, SetBodyTop + index * (SetCatH + SetCatGap), SetLeftW, SetCatH);
            var fill = S.Image(root.transform, "Fill", S.Cut(9), RowFill);
            S.Stretch(fill.rectTransform, 1, 1, 1, 1);
            var edge = S.Image(root.transform, "Edge", S.CutRing(10, 3), S.Teal);
            S.Stretch(edge.rectTransform);
            var band = S.Image(root.transform, "Band", null, S.Teal);
            S.Place(band.rectTransform, 0, 0, 8, SetCatH);
            var label = S.Rect(root.transform, "Body");
            S.Stretch(label);
            var box = S.Image(label, "IconBox", null, S.Hex(0x0A1A22));
            S.Place(box.rectTransform, 24, 22, 60, 60);
            var boxEdge = S.Image(box.transform, "Edge", S.CutRing(4, 1), S.Line);
            S.Stretch(boxEdge.rectTransform);
            var ic = S.Image(box.transform, "Icon", MaskSprite("ic-" + cat, icon), S.Sub, false);
            S.Place(ic.rectTransform, 12, 12, 36, 36);
            var n = L(label, "Name", name, 28, S.Sub);
            S.Place(n.rectTransform, 104, 18, SetLeftW - 120, 40);
            var d = L(label, "Desc", desc, 16, S.Dim);
            S.Place(d.rectTransform, 104, 62, SetLeftW - 120, 24);
            S.Fit(d, 12);
            var btn = root.gameObject.AddComponent<Button>();
            btn.transition = Selectable.Transition.None;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(() => { Sound(Sfx.Click); ShowCategory(cat); });
            root.gameObject.AddComponent<PressSink>().Target = label; // 押した瞬間に下へ 2px
            _catViews[cat] = (fill, edge, band, ic, n, d, label);
        }

        private RectTransform Page(Transform t, string name)
        {
            var p = S.Rect(t, name);
            S.Place(p, SetRightX, SetBodyTop, SetRightW, SetPanelH - SetBodyTop - SetPad - 32);
            return p;
        }

        /// <summary>小見出し: 20px ティール＋右へ伸びる線、右端に補足 16px。</summary>
        private void SubHeading(RectTransform page, string name, float y, string text, string note)
        {
            var h = L(page, name, text, 20, S.Teal);
            S.Place(h.rectTransform, 0, y, 200, 28);
            float textW = text.Length * 20 + 16;
            float noteW = string.IsNullOrEmpty(note) ? 0 : 520;
            var line = S.Image(page, name + "-Line", null, S.Line);
            S.Place(line.rectTransform, textW, y + 14, SetRightW - textW - noteW - (noteW > 0 ? 16 : 0), 1);
            if (noteW > 0)
            {
                var n = L(page, name + "-Note", note, 16, S.Sub, TextAlignmentOptions.Right);
                S.Place(n.rectTransform, SetRightW - noteW, y + 2, noteW, 24);
                S.Fit(n, 12);
            }
        }

        // ---------------- サウンド ----------------

        private GameObject BuildSoundPage(Transform t)
        {
            var page = Page(t, "Page-Sound");
            int count = BgmCatalog.Selectable.Count;
            SubHeading(page, "BgmHead", 0, "BGM", $"全 {count} 曲　再生ボタンで試聴（{BgmCatalog.PreviewSeconds:0} 秒）　選んだ曲が流れます");

            // 曲リスト (高さ固定・縦スクロール。右にスクロールバー、下端は薄くフェード)
            var list = S.Rect(page, "SongList");
            S.Place(list, 0, 40, SetRightW, SongListH);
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
            float rowW = SetRightW - SongBarW - SongBarGap;
            for (int i = 0; i < count; i++) _songRows.Add(BuildSongRow(content, BgmCatalog.Selectable[i], i, rowW));

            var barBg = S.Image(list, "ScrollTrack", null, S.Hex(0x0A1A22));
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

            var fade = S.Image(list, "BottomFade", S.VerticalGradient(new Color(SetFill.r, SetFill.g, SetFill.b, 0f), SetFill), Color.white);
            var frt = fade.rectTransform;
            frt.anchorMin = new Vector2(0, 0); frt.anchorMax = new Vector2(1, 0); frt.pivot = new Vector2(0.5f, 0);
            frt.offsetMin = Vector2.zero; frt.offsetMax = new Vector2(-(SongBarW + SongBarGap), 36);

            // 音量
            float vy = 40 + SongListH + 24;
            SubHeading(page, "VolHead", vy, "音量", null);
            _bgmVol = BuildVolumeRow(page, "BgmVolume", "BGM 音量", vy + 36, _audio != null ? _audio.BgmVolume : GameAudio.DefaultBgmVolume, v =>
            {
                if (_audio == null) return;
                _audio.SetBgmVolume(v);
                _audio.NotifyUserAction();
            }, null);
            var seRow = S.Rect(page, "SeOnOff");
            S.Place(seRow, 0, vy + 36 + VolRowH, SetRightW, VolRowH);
            var seLabel = L(seRow, "Title", "効果音", 24, S.Text);
            S.Place(seLabel.rectTransform, 4, 22, 300, 36);
            _seOn = Chip(seRow, "SeOn", "ON", 328, 14, 120, 52, () => SetSe(true));
            _seOff = Chip(seRow, "SeOff", "OFF", 328 + 128, 14, 120, 52, () => SetSe(false));
            RowLine(seRow);
            _seVol = BuildVolumeRow(page, "SeVolume", "効果音 音量", vy + 36 + VolRowH * 2, _audio != null ? _audio.SeVolume : GameAudio.DefaultSeVolume,
                v => { if (_audio != null) _audio.SetSeVolume(v); },
                () => { if (_audio != null && _audio.SeEnabled) _audio.Play(Sfx.Click); }); // 離したときに確認の音を1回
            return page.gameObject;
        }

        private SongRow BuildSongRow(RectTransform content, BgmTrack track, int i, float w)
        {
            var r = new SongRow { Track = track };
            var root = S.Image(content, "Song-" + track.Id, S.Cut(8), S.Line);
            r.Rect = root.rectTransform;
            S.Place(r.Rect, 0, i * (SongRowH + SongGap), w, SongRowH);
            r.Fill = S.Image(root.transform, "Fill", S.Cut(7), RowFill);
            S.Stretch(r.Fill.rectTransform, 1, 1, 1, 1);
            r.Edge = S.Image(root.transform, "Edge", S.CutRing(8, 3), S.Teal);
            S.Stretch(r.Edge.rectTransform);

            // 試聴ボタン 52×52
            var play = S.Image(root.transform, "Preview", S.Cut(6), S.TealDeep);
            play.raycastTarget = true;
            S.Place(play.rectTransform, 12, 12, 52, 52);
            r.PlayFill = S.Image(play.transform, "Fill", S.Cut(5), S.Hex(0x0A1A22));
            S.Stretch(r.PlayFill.rectTransform, 2, 2, 2, 2);
            r.PlayIcon = S.Image(play.transform, "Icon", MaskSprite("play", IconPlay), S.Text, false);
            S.Place(r.PlayIcon.rectTransform, 14, 14, 24, 24);
            r.PlayButton = play.gameObject.AddComponent<Button>();
            r.PlayButton.transition = Selectable.Transition.None;
            r.PlayButton.navigation = new Navigation { mode = Navigation.Mode.None };
            var id = track.Id;
            r.PlayButton.onClick.AddListener(() => { if (_audio != null) _audio.TogglePreview(id); RefreshSound(); });
            play.gameObject.AddComponent<PressSink>().Target = r.PlayIcon.rectTransform;

            r.Number = L(root.transform, "Number", track.Id, 20, S.Dim);
            S.Place(r.Number.rectTransform, 76, 24, 36, 28);
            r.Name = L(root.transform, "Name", track.Name, 24, S.Text);
            S.Place(r.Name.rectTransform, 124, 8, 620, 34);
            S.Fit(r.Name, 16);
            r.Length = L(root.transform, "Length", track.LengthText, 16, S.Sub);
            S.Place(r.Length.rectTransform, 124, 44, 200, 24);

            // 右端: 「これにする」160×52
            r.Choose = Chip(root.transform, "Choose", "これにする", w - 12 - 160, 12, 160, 52, () =>
            {
                Sound(Sfx.Click);
                if (_audio != null) _audio.SelectBgm(id);
                RefreshSound();
            });

            // 使用中のタグ (ティールの塗り)
            var used = S.Image(root.transform, "UsedTag", S.Cut(6), S.Teal);
            S.Place(used.rectTransform, w - 12 - 132, 18, 132, 40);
            var usedText = L(used.transform, "Text", "使用中", 20, S.Hex(0x06222A), TextAlignmentOptions.Center);
            S.Stretch(usedText.rectTransform);
            r.UsedTag = used.gameObject;

            // 再生中 / 一時停止中 (イコライザーの棒4本)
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

            // 試聴中: 「試聴中 0:12 / 0:30」と進みバー (幅 220)
            var pv = S.Rect(root.transform, "PreviewBox");
            S.Place(pv, w - 12 - 160 - 20 - 220, 12, 220, 52);
            var pvLabel = L(pv, "Label", "試聴中", 16, S.Text);
            S.Place(pvLabel.rectTransform, 0, 4, 100, 24);
            r.PreviewTime = L(pv, "Time", "0:00 / 0:30", 16, S.Sub, TextAlignmentOptions.Right);
            S.Place(r.PreviewTime.rectTransform, 80, 4, 140, 24);
            var track0 = S.Image(pv, "Track", null, S.Hex(0x0A1A22));
            S.Place(track0.rectTransform, 0, 34, 220, 6);
            var fill = S.Image(track0.transform, "Fill", null, PreviewEdge);
            var frt = fill.rectTransform;
            frt.anchorMin = new Vector2(0, 0); frt.anchorMax = new Vector2(0, 1); frt.pivot = new Vector2(0, 0.5f);
            frt.anchoredPosition = Vector2.zero; frt.sizeDelta = new Vector2(0, 0);
            r.PreviewBar = frt;
            r.PreviewBox = pv.gameObject;
            return r;
        }

        private SliderView BuildVolumeRow(RectTransform page, string name, string title, float y, float value, Action<float> onChange, Action onRelease)
        {
            var v = new SliderView();
            var row = S.Rect(page, name);
            S.Place(row, 0, y, SetRightW, VolRowH);
            v.Title = L(row, "Title", title, 24, S.Text);
            S.Place(v.Title.rectTransform, 4, 22, 300, 36);

            float sx = 328, sw = SetRightW - sx - 96 - 24;
            var area = S.Rect(row, "Slider");
            S.Place(area, sx, 18, sw, 44);
            v.Track = S.Image(area, "Track", null, S.Hex(0x0A1A22));
            var trt = v.Track.rectTransform;
            trt.anchorMin = new Vector2(0, 0.5f); trt.anchorMax = new Vector2(1, 0.5f); trt.pivot = new Vector2(0.5f, 0.5f);
            trt.offsetMin = new Vector2(0, -6); trt.offsetMax = new Vector2(0, 6);
            v.Track.raycastTarget = true;
            var fillArea = S.Rect(area, "FillArea");
            fillArea.anchorMin = new Vector2(0, 0.5f); fillArea.anchorMax = new Vector2(1, 0.5f);
            fillArea.offsetMin = new Vector2(0, -6); fillArea.offsetMax = new Vector2(0, 6);
            v.Fill = S.Image(fillArea, "Fill", null, S.Teal);
            v.Fill.rectTransform.anchorMin = Vector2.zero; v.Fill.rectTransform.anchorMax = new Vector2(0, 1);
            v.Fill.rectTransform.sizeDelta = Vector2.zero;
            var handleArea = S.Rect(area, "HandleArea");
            S.Stretch(handleArea, 14, 0, 14, 0);
            v.KnobEdge = S.Image(handleArea, "Knob", S.Cut(4), S.Teal);
            v.KnobEdge.raycastTarget = true;
            var krt = v.KnobEdge.rectTransform;
            krt.anchorMin = new Vector2(0, 0.5f); krt.anchorMax = new Vector2(0, 0.5f);
            krt.sizeDelta = new Vector2(28, 44);
            v.Knob = S.Image(v.KnobEdge.transform, "Face", S.Cut(3), S.Text);
            S.Stretch(v.Knob.rectTransform, 3, 3, 3, 3);

            v.Slider = area.gameObject.AddComponent<Slider>();
            v.Slider.fillRect = v.Fill.rectTransform;
            v.Slider.handleRect = krt;
            v.Slider.targetGraphic = v.Knob;
            v.Slider.direction = Slider.Direction.LeftToRight;
            v.Slider.minValue = 0; v.Slider.maxValue = 1;
            v.Slider.transition = Selectable.Transition.None;
            v.Slider.navigation = new Navigation { mode = Navigation.Mode.None };
            v.Slider.SetValueWithoutNotify(value);
            v.Slider.onValueChanged.AddListener(x =>
            {
                onChange(x); // ドラッグ中もすぐ反映
                v.Value.text = Mathf.RoundToInt(x * 100).ToString();
            });
            if (onRelease != null) area.gameObject.AddComponent<PointerUpRelay>().OnUp = onRelease;

            var box = S.Image(row, "ValueBox", S.Cut(4), S.Hex(0x0A1A22));
            S.Place(box.rectTransform, SetRightW - 96, 14, 96, 52);
            v.ValueEdge = S.Image(box.transform, "Edge", S.CutRing(4, 1), S.Line);
            S.Stretch(v.ValueEdge.rectTransform);
            v.Value = L(box.transform, "Value", Mathf.RoundToInt(value * 100).ToString(), 24, S.Text, TextAlignmentOptions.Center);
            S.Stretch(v.Value.rectTransform);
            RowLine(row);
            return v;
        }

        private void RowLine(RectTransform row)
        {
            var line = S.Image(row, "Line", null, S.Line);
            var lrt = line.rectTransform;
            lrt.anchorMin = new Vector2(0, 0); lrt.anchorMax = new Vector2(1, 0); lrt.pivot = new Vector2(0.5f, 0);
            lrt.offsetMin = Vector2.zero; lrt.offsetMax = new Vector2(0, 1);
        }

        private void SetSe(bool on)
        {
            if (_audio == null) return;
            _audio.SetSeEnabled(on);
            if (on) _audio.Play(Sfx.Click);
            RefreshSound();
        }

        // ---------------- システム ----------------

        private GameObject BuildSystemPage(Transform t)
        {
            var page = Page(t, "Page-System");
            SubHeading(page, "SaveHead", 0, "セーブデータ", "進行は自動で保存されます");
            for (int i = 0; i < CoreSlotCount; i++) _slotRows.Add(BuildSlotRow(page, i + 1, 40 + i * (112 + 10)));

            float gy = 40 + CoreSlotCount * 122 + 10;
            SubHeading(page, "GameHead", gy, "ゲーム", null);
            var tt = L(page, "TitleLabel", "タイトルへ戻る", 24, S.Text);
            S.Place(tt.rectTransform, 4, gy + 44, 600, 34);
            var td = L(page, "TitleDesc", "ここまでの進行は保存されます", 16, S.Sub);
            S.Place(td.rectTransform, 4, gy + 80, 600, 24);
            var back = S.Button(page, "ToTitle", "タイトルへ戻る", S.ButtonKind.Normal, 26, () => { Sound(Sfx.Click); AskReturnToTitle(); }, _font);
            S.Place((RectTransform)back.transform, SetRightW - 300, gy + 44, 300, 64);
            var backIcon = S.Image(back.transform, "Icon", MaskSprite("exit", IconExit), S.Text, false);
            S.Place(backIcon.rectTransform, 30, 20, 24, 24);
            var lbl = back.transform.Find("Label").GetComponent<TextMeshProUGUI>();
            S.Stretch(lbl.rectTransform, 50, 2, 10, 2);
            var line = S.Image(page, "GameLine", null, S.Line);
            S.Place(line.rectTransform, 0, gy + 120, SetRightW, 1);

            float iy = gy + 140;
            SubHeading(page, "InfoHead", iy, "情報", null);
            var vl = L(page, "VersionLabel", "バージョン", 24, S.Text);
            S.Place(vl.rectTransform, 4, iy + 44, 300, 36);
            var vv = L(page, "Version", $"{GameUI.VersionLabel(Application.version, SaveFormat.CurrentVersion)}　新しい工場のセーブ {LineSave.CurrentVersion}", 24, S.Sub);
            S.Place(vv.rectTransform, 328, iy + 44, SetRightW - 328, 36);
            S.Fit(vv, 16);
            return page.gameObject;
        }

        private SlotRow BuildSlotRow(RectTransform page, int slot, float y)
        {
            var r = new SlotRow { Slot = slot };
            var root = S.Image(page, "Slot-" + slot, S.Cut(8), S.Line);
            S.Place(root.rectTransform, 0, y, SetRightW, 112);
            r.Fill = S.Image(root.transform, "Fill", S.Cut(7), RowFill);
            S.Stretch(r.Fill.rectTransform, 1, 1, 1, 1);
            r.Edge = S.Image(root.transform, "Edge", S.CutRing(8, 3), S.Teal);
            S.Stretch(r.Edge.rectTransform);
            r.Dashed = S.Image(root.transform, "Dashed", S.Dashed(), S.EmptyDash);
            r.Dashed.type = Image.Type.Tiled;
            S.Stretch(r.Dashed.rectTransform);

            var no = S.Image(root.transform, "NoBox", null, S.Hex(0x0A1A22));
            S.Place(no.rectTransform, 16, 20, 72, 72);
            var noEdge = S.Image(no.transform, "Edge", S.CutRing(4, 1), S.Line);
            S.Stretch(noEdge.rectTransform);
            var noLabel = L(no.transform, "Label", "スロット", 16, S.Sub, TextAlignmentOptions.Center);
            S.Place(noLabel.rectTransform, 0, 6, 72, 22);
            var noNum = L(no.transform, "Num", slot.ToString(), 28, S.Text, TextAlignmentOptions.Center);
            S.Place(noNum.rectTransform, 0, 30, 72, 36);

            var filled = S.Rect(root.transform, "Filled");
            S.Stretch(filled);
            r.Filled = filled.gameObject;
            r.Planet = L(filled, "Planet", "", 28, S.Text);
            S.Place(r.Planet.rectTransform, 108, 16, 420, 40);
            S.Fit(r.Planet, 18);
            var ship = L(filled, "ShipLabel", "船", 16, S.Sub);
            S.Place(ship.rectTransform, 108, 66, 30, 24);
            var barBg = S.Image(filled, "BarBg", null, S.Hex(0x0A1A22));
            S.Place(barBg.rectTransform, 160, 74, 300, 8);
            var bar = S.Image(barBg.transform, "Bar", null, S.Orange);
            r.Bar = bar.rectTransform;
            r.Bar.anchorMin = new Vector2(0, 0); r.Bar.anchorMax = new Vector2(0, 1); r.Bar.pivot = new Vector2(0, 0.5f);
            r.Bar.anchoredPosition = Vector2.zero; r.Bar.sizeDelta = Vector2.zero;
            r.Percent = L(filled, "Percent", "", 20, S.Text, TextAlignmentOptions.Right);
            S.Place(r.Percent.rectTransform, 470, 62, 70, 28);
            r.Time = L(filled, "Time", "", 20, S.Text);
            S.Place(r.Time.rectTransform, 566, 22, 460, 30);
            r.Saved = L(filled, "Saved", "", 20, S.Text);
            S.Place(r.Saved.rectTransform, 566, 58, 460, 30);

            var playing = S.Image(filled, "PlayingTag", S.Cut(6), S.Teal);
            S.Place(playing.rectTransform, SetRightW - 20 - 136, 34, 136, 44);
            var pt = L(playing.transform, "Text", "プレイ中", 20, S.Hex(0x06222A), TextAlignmentOptions.Center);
            S.Stretch(pt.rectTransform);
            r.PlayingTag = playing.gameObject;
            r.Delete = Chip(filled, "Delete", "削除", SetRightW - 20 - 120, 30, 120, 52, () => { Sound(Sfx.Click); AskDelete(slot); });

            var empty = S.Rect(root.transform, "Empty");
            S.Stretch(empty);
            r.Empty = empty.gameObject;
            var et = L(empty, "Text", "空き", 28, S.Dim);
            S.Place(et.rectTransform, 108, 36, 200, 40);
            var en = L(empty, "Note", "新しい工場は、いまはスロット1だけで遊べます", 16, S.Dim, TextAlignmentOptions.Right);
            S.Place(en.rectTransform, SetRightW - 20 - 600, 44, 600, 24);
            return r;
        }

        // ---------------- ビデオ ----------------

        private GameObject BuildVideoPage(Transform t)
        {
            var page = Page(t, "Page-Video");
            SubHeading(page, "ScreenHead", 0, "画面", null);
            VideoRow(page, "Motion", 36, "演出の動き", "控えめ：背景の動き・光の点滅・揺れを抑える", "標準", "控えめ",
                out _motionStd, out _motionLow, () => SetMotion(MotionLevel.Standard), () => SetMotion(MotionLevel.Reduced));
            VideoRow(page, "Numbers", 36 + VolRowH, "数値の表記", "大きな数の書き方", "1.2万", "12,000",
                out _numMan, out _numComma, () => SetNumbers(NumberStyle.Man), () => SetNumbers(NumberStyle.Comma));
            return page.gameObject;
        }

        private void VideoRow(RectTransform page, string name, float y, string title, string desc, string a, string b,
            out ChipView ca, out ChipView cb, Action onA, Action onB)
        {
            var row = S.Rect(page, name);
            S.Place(row, 0, y, SetRightW, VolRowH);
            var tt = L(row, "Title", title, 24, S.Text);
            S.Place(tt.rectTransform, 4, 8, 520, 34);
            var dd = L(row, "Desc", desc, 16, S.Sub);
            S.Place(dd.rectTransform, 4, 46, 520, 24);
            ca = Chip(row, name + "-A", a, SetRightW - 248, 14, 120, 52, onA);
            cb = Chip(row, name + "-B", b, SetRightW - 120, 14, 120, 52, onB);
            RowLine(row);
        }

        private void SetMotion(MotionLevel m)
        {
            Sound(Sfx.Click);
            MotionPrefs.SetMotion(m);
            RefreshVideo();
        }

        private void SetNumbers(NumberStyle n)
        {
            Sound(Sfx.Click);
            MotionPrefs.SetNumbers(n);
            RefreshVideo();
            Refresh(); // 画面の数をすぐ書き直す
        }

        // ---------------- 確認のダイアログ ----------------

        private void BuildConfirmDialog(Transform scrimParent)
        {
            var layer = S.Image(scrimParent, "ConfirmDim", null, S.Scrim);
            layer.raycastTarget = true;
            S.Stretch(layer.rectTransform);
            _confirmLayer = layer.gameObject;
            var box = S.Panel(layer.transform, "ConfirmPanel", SetFill, S.TealDeep, 16);
            box.raycastTarget = true;
            var brt = box.rectTransform;
            brt.anchorMin = brt.anchorMax = brt.pivot = new Vector2(0.5f, 0.5f);
            brt.anchoredPosition = Vector2.zero;
            brt.sizeDelta = new Vector2(720, 400);
            _confirmCorner = box.transform.Find("Corner").GetComponent<Image>();
            _confirmTitle = L(box.transform, "Title", "", 32, S.Text, TextAlignmentOptions.Center);
            S.Place(_confirmTitle.rectTransform, 40, 76, 640, 48);
            S.Fit(_confirmTitle, 20);
            _confirmInfo = L(box.transform, "Info", "", 20, S.Sub, TextAlignmentOptions.Center);
            S.Place(_confirmInfo.rectTransform, 40, 134, 640, 32);
            S.Fit(_confirmInfo, 14);
            _confirmWarn = L(box.transform, "Warn", "", 20, DangerRed, TextAlignmentOptions.Center);
            S.Place(_confirmWarn.rectTransform, 40, 178, 640, 32);
            var cancel = S.Button(box.transform, "ConfirmCancel", "やめる", S.ButtonKind.Normal, 26, () => { Sound(Sfx.Click); _confirmLayer.SetActive(false); }, _font);
            S.Place((RectTransform)cancel.transform, 110, 254, 240, 64);
            _confirmYes = S.Button(box.transform, "ConfirmYes", "", S.ButtonKind.Primary, 26, () =>
            {
                Sound(Sfx.Click);
                _confirmLayer.SetActive(false);
                _confirmAction?.Invoke();
            }, _font);
            S.Place((RectTransform)_confirmYes.transform, 370, 250, 300, 72);
            _confirmLayer.SetActive(false);
        }

        private void ShowConfirm(string title, string info, string warn, string yes, bool danger, Action action)
        {
            _confirmTitle.text = title;
            _confirmInfo.text = info;
            _confirmWarn.text = warn;
            _confirmWarn.gameObject.SetActive(!string.IsNullOrEmpty(warn));
            _confirmCorner.color = danger ? DangerRed : S.Orange;
            S.SetLabel(_confirmYes, yes);
            var yrt = (RectTransform)_confirmYes.transform;
            // 削除は赤い枠の 240×72、タイトルへ戻るはオレンジ (主要) の 300×72
            S.Place(yrt, 370, 250, danger ? 240 : 300, 72);
            var cb = _confirmYes.GetComponent<ConsoleButton>();
            if (cb != null) cb.enabled = !danger;
            if (danger)
            {
                _confirmYes.GetComponent<Image>().color = DangerRed;
                _confirmYes.transform.Find("Fill").GetComponent<Image>().color = DangerFill;
                _confirmYes.transform.Find("Label").GetComponent<TextMeshProUGUI>().color = DangerRed;
            }
            else if (cb != null) { cb.SetEnabled(false); cb.SetEnabled(true); } // 主要ボタンの色に戻す
            _confirmAction = action;
            _confirmLayer.SetActive(true);
            _confirmLayer.transform.SetAsLastSibling();
        }

        private void AskReturnToTitle()
            => ShowConfirm("タイトルへ戻りますか？", "ここまでの進行は保存されています。", null, "タイトルへ戻る", false, ReturnToTitle);

        private void AskDelete(int slot)
        {
            if (slot == 1) return; // プレイ中のスロットは消せない
            var s = PeekSlot(slot);
            if (s == null) return;
            string planet = PlanetSetup.PlanetNames[Math.Max(0, s.Planet) % PlanetSetup.PlanetNames.Length];
            ShowConfirm($"スロット{slot} を削除しますか？", $"{planet}（船 {s.Completion * 100:0}%・プレイ時間 {PlayClock(s.PlaySeconds)}）",
                "削除すると元に戻せません。", "削除する", true, () =>
                {
                    try { SlotFile(slot).DeleteAll(); }
                    catch (Exception e) { Debug.LogWarning("新核のセーブを消せなかった: " + e.Message); }
                    RefreshSystem();
                });
        }

        /// <summary>
        /// タイトルへ戻る: 保存して新しい工場の画面を片付け、タイトル画面 (旧核と共用) に切り替える。
        /// ?core=2 のタイトルの「はじめから」「続きから」は、また新しい工場に入る (Issue #68)。
        /// </summary>
        private void ReturnToTitle()
        {
            if (_audio != null) _audio.StopPreview();
            Save();
            _settingsPanel.SetActive(false);
            var boot = GetComponent<GameBootstrap>();
            if (boot == null)
            {
#if UNITY_2023_1_OR_NEWER
                boot = FindFirstObjectByType<GameBootstrap>();
#else
                boot = FindObjectOfType<GameBootstrap>();
#endif
            }
            if (boot == null) { Say("タイトル画面が見つからなかった"); return; }
            if (_canvasRoot != null) Destroy(_canvasRoot.gameObject);
            else if (_root != null) Destroy(_root.gameObject);
            _s = null;
            enabled = false;
            boot.ResumeFromLineGame();
            Destroy(this);
        }

        // ================= 開く・閉じる・表示の更新 =================

        private void OpenSettings()
        {
            Sound(Sfx.Click);
            _settingsPanel.SetActive(true);
            _settingsPanel.transform.SetAsLastSibling();
            _confirmLayer.SetActive(false);
            ShowCategory(MotionPrefs.LastCategory);
        }

        private void CloseSettings()
        {
            if (_audio != null) _audio.StopPreview();
            _confirmLayer.SetActive(false);
            _settingsPanel.SetActive(false);
        }

        private void ShowCategory(SettingsCategory cat)
        {
            if (_audio != null && cat != _setCat) _audio.StopPreview(); // カテゴリを変えたら試聴をやめる
            _setCat = cat;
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
            foreach (var kv in _catPages) kv.Value.SetActive(kv.Key == cat);
            if (cat == SettingsCategory.Sound) { RefreshSound(); ScrollToUsedSong(); }
            if (cat == SettingsCategory.System) RefreshSystem();
            if (cat == SettingsCategory.Video) RefreshVideo();
        }

        /// <summary>曲リストを開いたら、使用中の曲が見える位置までスクロールしておく。</summary>
        private void ScrollToUsedSong()
        {
            if (_songScroll == null || _audio == null) return;
            int idx = _songRows.FindIndex(r => r.Track.Id == _audio.SelectedBgm);
            float total = _songRows.Count * (SongRowH + SongGap) - SongGap;
            float max = Mathf.Max(0, total - SongListH);
            if (idx < 0 || max <= 0) return;
            float top = idx * (SongRowH + SongGap);
            float y = Mathf.Clamp(top - (SongListH - SongRowH) / 2, 0, max);
            _songScroll.content.anchoredPosition = new Vector2(0, y);
        }

        /// <summary>毎フレーム (設定が開いている間): 試聴の進み・イコライザー。</summary>
        private void UpdateSettings()
        {
            if (_settingsPanel == null || !_settingsPanel.activeSelf || _setCat != SettingsCategory.Sound) return;
            RefreshSound();
            if (!MotionPrefs.Reduced) _eqTime += Time.unscaledDeltaTime;
        }

        private void RefreshSound()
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
                r.PlayFill.color = isPreview ? PreviewEdge : S.Hex(0x0A1A22);
                r.PlayIcon.sprite = MaskSprite(isPreview ? "stop" : "play", isPreview ? IconStop : IconPlay);
                r.PlayIcon.color = isPreview ? S.Hex(0x0A1A22) : S.Text;
                r.UsedTag.SetActive(isUsed && !isPreview);
                r.PlayingTag.SetActive(isUsed && !isPreview);
                r.Choose.Button.gameObject.SetActive(!isUsed || isPreview);
                SetChip(r.Choose, false, true);
                r.PreviewBox.SetActive(isPreview);
                if (isUsed)
                {
                    bool paused = mainPaused;
                    r.PlayingText.text = paused ? "一時停止中" : "再生中";
                    r.PlayingText.color = paused ? S.Dim : S.Teal;
                    for (int k = 0; k < r.EqBars.Count; k++)
                    {
                        var b = r.EqBars[k];
                        b.color = paused ? S.Dim : S.Teal;
                        // 動きは縦の伸び縮みだけ (控えめ・一時停止中は止める)
                        float h = paused || MotionPrefs.Reduced ? EqRest[k % EqRest.Length]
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
            bool seOn = _audio.SeEnabled;
            SetChip(_seOn, seOn, true);
            SetChip(_seOff, !seOn, true);
            SetSlider(_seVol, seOn);
            SetSlider(_bgmVol, true);
        }

        private void SetSlider(SliderView v, bool on)
        {
            if (v == null) return;
            v.Slider.interactable = on;
            var grey = S.Hex(0x2E4A50);
            v.Fill.color = on ? S.Teal : grey;
            v.KnobEdge.color = on ? S.Teal : grey;
            v.Knob.color = on ? S.Text : S.Hex(0x3C5458);
            v.Title.color = on ? S.Text : S.Dim;
            v.Value.color = on ? S.Text : S.Dim;
        }

        private void RefreshVideo()
        {
            bool low = MotionPrefs.Reduced;
            SetChip(_motionStd, !low, true);
            SetChip(_motionLow, low, true);
            bool comma = MotionPrefs.Numbers == NumberStyle.Comma;
            SetChip(_numMan, !comma, true);
            SetChip(_numComma, comma, true);
        }

        private void RefreshSystem()
        {
            foreach (var r in _slotRows)
            {
                LineState s = r.Slot == 1 ? _s : PeekSlot(r.Slot);
                bool current = r.Slot == 1 && !_demo;
                bool has = s != null && (current || r.Slot != 1);
                r.Filled.SetActive(has);
                r.Empty.SetActive(!has);
                r.Dashed.gameObject.SetActive(!has);
                r.Fill.gameObject.SetActive(has);
                r.Edge.gameObject.SetActive(has && current);
                r.Fill.color = current ? RowSelFill : RowFill;
                if (!has) continue;
                r.Planet.text = PlanetSetup.PlanetNames[Math.Max(0, s.Planet) % PlanetSetup.PlanetNames.Length];
                r.Bar.sizeDelta = new Vector2(300f * (float)s.Completion, 0);
                r.Percent.text = $"{s.Completion * 100:0}%";
                r.Time.text = $"<size=80%><color=#9BB6B4>プレイ時間</color></size>　{PlayClock(s.PlaySeconds)}";
                long saved = current ? NowUnix() : s.SavedUnix;
                r.Saved.text = $"<size=80%><color=#9BB6B4>最終保存</color></size>　{(saved > 0 ? DateTimeOffset.FromUnixTimeSeconds(saved).ToLocalTime().ToString("yyyy/MM/dd HH:mm") : "—")}";
                r.PlayingTag.SetActive(current);
                r.Delete.Button.gameObject.SetActive(!current);
                SetChip(r.Delete, false, true);
                r.Delete.Edge.color = DangerRed;
                r.Delete.Label.color = DangerRed;
            }
        }

        private static string PlayClock(double seconds)
        {
            int m = (int)Math.Floor(Math.Max(0, seconds) / 60);
            return $"{m / 60}:{m % 60:00}";
        }

        private static SafeJsonFile SlotFile(int slot) => new SafeJsonFile(Application.persistentDataPath, "core2_slot" + slot);

        private static LineState PeekSlot(int slot)
        {
            try
            {
                var f = SlotFile(slot);
                if (!f.AnyExists) return null;
                return f.Peek(ParseSave, out LineState s) ? s : null;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"新核のスロット{slot}を読めなかった: " + e.Message);
                return null;
            }
        }

        // ================= 確かめ用 (プローブ) =================

        private void RunSettingsProbe(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "";
            string b = p.Length > 2 ? p[2] : "";
            switch (a)
            {
                case "open": OpenSettings(); break;
                case "close": CloseSettings(); break;
                case "cat":
                    if (!_settingsPanel.activeSelf) OpenSettings();
                    ShowCategory(b == "system" ? SettingsCategory.System : b == "video" ? SettingsCategory.Video : SettingsCategory.Sound);
                    break;
                case "preview": if (_audio != null) _audio.StartPreview(b); RefreshSound(); break;
                case "stop": if (_audio != null) _audio.StopPreview(); RefreshSound(); break;
                case "choose": if (_audio != null) _audio.SelectBgm(b); RefreshSound(); break;
                case "numbers": MotionPrefs.SetNumbers(b == "comma" ? NumberStyle.Comma : NumberStyle.Man); RefreshVideo(); break;
                case "motion": MotionPrefs.SetMotion(b == "low" ? MotionLevel.Reduced : MotionLevel.Standard); RefreshVideo(); break;
                case "seoff": SetSe(false); break;
                case "seon": SetSe(true); break;
                case "confirm": if (b == "title") AskReturnToTitle(); break;
                case "cancel": _confirmLayer.SetActive(false); break;
                case "yes": _confirmLayer.SetActive(false); _confirmAction?.Invoke(); break;
            }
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
            v.Edge.color = selected ? S.Teal : S.Line;
            v.Fill.color = selected ? S.Hex(0x14605C) : RowFill;
            v.Label.color = !enabled ? S.Dim : selected ? Color.white : S.Sub;
        }

        // ---- ドット絵のアイコン (16×16 前後。X が塗り) ----

        private static readonly string[] IconGear =
        {
            "......XXXX......",
            "......XXXX......",
            "..XX.XXXXXX.XX..",
            "..XXXXXXXXXXXX..",
            "...XXXX..XXXX...",
            "..XXX......XXX..",
            "XXXXX......XXXXX",
            "XXXX........XXXX",
            "XXXX........XXXX",
            "XXXXX......XXXXX",
            "..XXX......XXX..",
            "...XXXX..XXXX...",
            "..XXXXXXXXXXXX..",
            "..XX.XXXXXX.XX..",
            "......XXXX......",
            "......XXXX......",
        };

        private static readonly string[] IconMonitor =
        {
            "................",
            "XXXXXXXXXXXXXXXX",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "X..............X",
            "XXXXXXXXXXXXXXXX",
            ".......XX.......",
            ".......XX.......",
            "....XXXXXXXX....",
            "................",
            "................",
        };

        private static readonly string[] IconSpeaker =
        {
            "................",
            ".......X........",
            "......XX.....X..",
            ".....XXX..X...X.",
            "XXXXXXXX...X..X.",
            "XXXXXXXX...X...X",
            "XXXXXXXX...X...X",
            "XXXXXXXX...X...X",
            "XXXXXXXX...X..X.",
            ".....XXX..X...X.",
            "......XX.....X..",
            ".......X........",
            "................",
            "................",
            "................",
            "................",
        };

        private static readonly string[] IconPlay =
        {
            "..XX..........",
            "..XXXX........",
            "..XXXXXX......",
            "..XXXXXXXX....",
            "..XXXXXXXXXX..",
            "..XXXXXXXXXXXX",
            "..XXXXXXXXXXXX",
            "..XXXXXXXXXX..",
            "..XXXXXXXX....",
            "..XXXXXX......",
            "..XXXX........",
            "..XX..........",
        };

        private static readonly string[] IconStop =
        {
            "............",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            ".XXXXXXXXXX.",
            "............",
        };

        private static readonly string[] IconExit =
        {
            "XXXXXXXX....",
            "X......X....",
            "X......X....",
            "X......X..X.",
            "X.....XXXXXX",
            "X......X..X.",
            "X......X....",
            "X......X....",
            "XXXXXXXX....",
        };

        private static readonly Dictionary<string, Sprite> s_masks = new Dictionary<string, Sprite>();

        /// <summary>X の並び → 白のドット絵 (色は Image の color で付ける。ぼかさない)。</summary>
        private static Sprite MaskSprite(string key, string[] rows)
        {
            if (s_masks.TryGetValue(key, out var s)) return s;
            int h = rows.Length, w = 0;
            foreach (var r in rows) w = Math.Max(w, r.Length);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                string row = rows[h - 1 - y]; // 画像は下から
                bool on = x < row.Length && row[x] == 'X';
                px[y * w + x] = new Color32(255, 255, 255, (byte)(on ? 255 : 0));
            }
            s = S.Make(px, w, h, Vector4.zero, FilterMode.Point);
            s_masks[key] = s;
            return s;
        }
    }

    /// <summary>押した瞬間に Target を下へ 2px (カテゴリボタン・チップ・試聴ボタン)。</summary>
    public sealed class PressSink : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public RectTransform Target;
        private bool _down;
        private Vector2 _base;

        public void OnPointerDown(PointerEventData e)
        {
            if (Target == null || _down) return;
            _down = true;
            _base = Target.anchoredPosition;
            Target.anchoredPosition = _base + new Vector2(0, -2);
        }

        public void OnPointerUp(PointerEventData e) => Release();
        public void OnPointerExit(PointerEventData e) => Release();

        private void Release()
        {
            if (!_down || Target == null) return;
            _down = false;
            Target.anchoredPosition = _base;
        }
    }

    /// <summary>指を離したとき (効果音の音量スライダーの確認の音)。</summary>
    public sealed class PointerUpRelay : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public Action OnUp;
        public void OnPointerDown(PointerEventData e) { }
        public void OnPointerUp(PointerEventData e) => OnUp?.Invoke();
    }
}

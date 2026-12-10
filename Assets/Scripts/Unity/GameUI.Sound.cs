using TMPro;
using UnityEngine;
using UnityEngine.UI;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 音の入口 (GameUI の続き)。鳴らす場面は既存のフックに合わせる:
    /// タップの結果 (PopTap と同じ時)・配置/撤去/購入の成功と失敗のバナー・目標/実績のバナー・ボタンの共通生成 (MakeButton)。
    /// 音そのもの (波形・音量・鳴らしすぎ防止・BGM) は GameAudio.cs。判定には関わらない (鳴らすだけ)。
    /// 設定パネル (タイトル・本編共用) の「音」の段: BGM と効果音の音量スライダー (0〜100%)。
    /// </summary>
    public sealed partial class GameUI
    {
        /// <summary>効果音のスライダーを動かしたときの試し鳴らしの間隔 (秒)。</summary>
        private const float SePreviewInterval = 0.12f;

        private GameAudio _audio;
        private Slider _bgmSlider, _seSlider;
        private TextMeshProUGUI _bgmPercent, _sePercent;
        private float _sePreviewAt = -1f;

        /// <summary>BuildUI から: 音の部品を GameBootstrap の GameObject に付ける (無ければこの GameObject に)。</summary>
        private void SetupAudio()
        {
            _audio = GameAudio.Attach(bootstrap != null ? bootstrap.gameObject : gameObject);
        }

        /// <summary>効果音を鳴らす (音の部品が無ければ何もしない)。</summary>
        private void Sound(Sfx id)
        {
            if (_audio != null) _audio.Play(id);
        }

        /// <summary>MakeButton のボタン共通: ごく小さいクリック音 (同じ操作でほかの音が鳴ったら鳴らない。SfxGate)。</summary>
        private void OnAnyButtonClicked() => Sound(Sfx.Click);

        /// <summary>
        /// ピッケルの1振りの音 (UI 修正 第3弾): 段に合わせた掘る音 (ドリルの段はドリルの音) を毎回鳴らし、
        /// クリティカルなら明るい音、星のかけらならキラキラを重ねる。連打・押しっぱなしでも割れないよう、
        /// 同じ音の最小間隔と同時に鳴らす数の上限は SfxGate が守る。
        /// </summary>
        private void PlaySwingSound(TapResult tap, int pickaxeLevel)
        {
            Sound(SwingSoundFor(pickaxeLevel));
            if (tap.IsCritical) Sound(Sfx.Critical);
            if (tap.GotStarFragment) Sound(Sfx.Star);
        }

        /// <summary>ピッケルの段 → 掘る音 (最終段階のドリルだけドリルの音)。</summary>
        internal static Sfx SwingSoundFor(int pickaxeLevel) => pickaxeLevel >= TapSystem.PickaxeMaxLevel ? Sfx.Drill : Sfx.Dig;

        /// <summary>
        /// 購入ボタンを押した前後の所持 (クレジット・星のかけら・開拓データ) から、買えたか (どれかが減った) を見る。
        /// 買えたらコインの音、買えなかったら失敗の音。
        /// </summary>
        internal static bool Spent(double creditsBefore, double starsBefore, double dataBefore, GameState after)
            => after != null && (after.Credits < creditsBefore - 1e-9 || after.StarFragments < starsBefore - 1e-9 || after.FrontierData < dataBefore - 1e-9);

        /// <summary>資源の手動売却 (x10・全部)。売れたらコインの音、在庫が無くて売れなければ失敗の音。</summary>
        private void SellWithSound(GameState s, ResourceId id, double amount)
        {
            double earned = Economy.SellResource(s, id, amount);
            Sound(earned > 0 ? Sfx.Purchase : Sfx.Fail);
        }

        // ---------------- 設定パネルの「音」 ----------------

        /// <summary>設定パネル (GameUI.Title.cs の BuildSettingsPanel) に「音」の見出しと BGM / 効果音のスライダーを足す。</summary>
        private void BuildSoundSettings(Transform box)
        {
            var head = MakeText(box, "音", 22);
            head.fontStyle = FontStyles.Bold;
            float bgm = _audio != null ? _audio.BgmVolume : GameAudio.LoadVolume(GameAudio.BgmVolumeKey, GameAudio.DefaultBgmVolume);
            float se = _audio != null ? _audio.SeVolume : GameAudio.LoadVolume(GameAudio.SeVolumeKey, GameAudio.DefaultSeVolume);
            (_bgmSlider, _bgmPercent) = MakeVolumeRow(box, "BGM", bgm, OnBgmSliderChanged);
            (_seSlider, _sePercent) = MakeVolumeRow(box, "効果音", se, OnSeSliderChanged);
        }

        private void OnBgmSliderChanged(float v)
        {
            if (_audio == null) return;
            _audio.SetBgmVolume(v);
            _audio.NotifyUserAction(); // 動かしたらすぐ聞こえるように (まだ鳴っていなければ鳴らし始める)
            if (_bgmPercent != null) _bgmPercent.text = GameAudio.PercentText(_audio.BgmVolume);
        }

        private void OnSeSliderChanged(float v)
        {
            if (_audio == null) return;
            _audio.SetSeVolume(v);
            if (_sePercent != null) _sePercent.text = GameAudio.PercentText(_audio.SeVolume);
            // 試しにタップの音を1回 (ドラッグ中は間を空けて)
            if (Time.unscaledTime - _sePreviewAt >= SePreviewInterval || _sePreviewAt < 0f)
            {
                _sePreviewAt = Time.unscaledTime;
                Sound(Sfx.Tap);
            }
        }

        /// <summary>設定パネルの音量の表示を合わせる (開いたとき)。</summary>
        private void RefreshSoundSettings()
        {
            if (_audio == null) return;
            if (_bgmSlider != null) _bgmSlider.SetValueWithoutNotify(_audio.BgmVolume);
            if (_seSlider != null) _seSlider.SetValueWithoutNotify(_audio.SeVolume);
            if (_bgmPercent != null) _bgmPercent.text = GameAudio.PercentText(_audio.BgmVolume);
            if (_sePercent != null) _sePercent.text = GameAudio.PercentText(_audio.SeVolume);
        }

        /// <summary>「BGM [━━━●──] 50%」の1行。</summary>
        private (Slider, TextMeshProUGUI) MakeVolumeRow(Transform box, string name, float value, UnityEngine.Events.UnityAction<float> onChange)
        {
            var row = new GameObject(name + "Row", typeof(RectTransform));
            row.transform.SetParent(box, false);
            var hl = row.AddComponent<HorizontalLayoutGroup>();
            hl.spacing = 14;
            hl.childAlignment = TextAnchor.MiddleLeft;
            hl.childControlWidth = true;
            hl.childControlHeight = true;
            hl.childForceExpandWidth = false;
            hl.childForceExpandHeight = false;
            var rle = row.AddComponent<LayoutElement>();
            rle.minHeight = 44;
            rle.preferredHeight = 44;

            var label = MakeText(row.transform, name, 20);
            var lle = label.gameObject.AddComponent<LayoutElement>();
            lle.minWidth = 96;
            lle.preferredWidth = 96;

            var slider = MakeSlider(row.transform, value, onChange);

            var pct = MakeText(row.transform, GameAudio.PercentText(value), 20, TextAlignmentOptions.Right);
            var ple = pct.gameObject.AddComponent<LayoutElement>();
            ple.minWidth = 76;
            ple.preferredWidth = 76;
            return (slider, pct);
        }

        /// <summary>
        /// 横向きのスライダー (0..1) をコードで組む: 溝・塗り (ティール)・つまみ (オレンジ)。
        /// つまみは指で掴みやすいよう行の高さいっぱいにする。
        /// </summary>
        private Slider MakeSlider(Transform parent, float value, UnityEngine.Events.UnityAction<float> onChange)
        {
            const float handleWidth = 28f;
            var go = new GameObject("Slider", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.minWidth = 160;
            le.flexibleWidth = 1;
            le.minHeight = 40;
            le.preferredHeight = 40;

            // 溝 (ここを押してもつまみが飛んでくる)
            var track = MakeImage(go.transform, "Background", UiSkin.Rounded(6), new Color(0.10f, 0.14f, 0.17f, 1f),
                new Vector2(0f, 0.36f), new Vector2(1f, 0.64f), preserveAspect: false);
            track.type = Image.Type.Sliced;
            track.raycastTarget = true;

            var fillArea = new GameObject("FillArea", typeof(RectTransform));
            fillArea.transform.SetParent(go.transform, false);
            SetAnchors((RectTransform)fillArea.transform, new Vector2(0f, 0.36f), new Vector2(1f, 0.64f),
                new Vector2(handleWidth / 2f, 0f), new Vector2(-handleWidth / 2f, 0f));
            var fill = MakeImage(fillArea.transform, "Fill", UiSkin.Rounded(6), AccentTeal, Vector2.zero, Vector2.one, preserveAspect: false);
            fill.type = Image.Type.Sliced;

            var handleArea = new GameObject("HandleArea", typeof(RectTransform));
            handleArea.transform.SetParent(go.transform, false);
            SetAnchors((RectTransform)handleArea.transform, new Vector2(0f, 0.08f), new Vector2(1f, 0.92f),
                new Vector2(handleWidth / 2f, 0f), new Vector2(-handleWidth / 2f, 0f));
            var handle = MakeImage(handleArea.transform, "Handle", UiSkin.Rounded(8), AccentOrange, Vector2.zero, new Vector2(0f, 1f), preserveAspect: false);
            handle.type = Image.Type.Sliced;
            handle.raycastTarget = true;
            handle.rectTransform.sizeDelta = new Vector2(handleWidth, 0f);

            var slider = go.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.navigation = new Navigation { mode = Navigation.Mode.None }; // 矢印キーはグリッドのカーソルに使う
            slider.SetValueWithoutNotify(GameAudio.ClampVolume(value, 0f));
            slider.onValueChanged.AddListener(onChange);
            return slider;
        }
    }
}

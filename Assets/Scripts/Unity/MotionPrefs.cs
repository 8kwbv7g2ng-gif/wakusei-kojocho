using UnityEngine;
using WakuseiKojocho.Core;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 設定の「演出の動き」と「数値の表記」(Issue #60。全スロット共通、PlayerPrefs)。
    /// - 演出の動き: 控えめ = 背景の動き・光の点滅・画面の揺れを止める。まだ選んでいなければ、端末の「視差効果を減らす」に合わせる
    /// - 数値の表記: 1.2万 / 12,000。読み込んだら Core の LineNumbers.Current に入れる (新核の画面の数はすべてそこを通す)
    /// </summary>
    public static class MotionPrefs
    {
        public const string MotionKey = "wk_motion";
        public const string NumbersKey = "wk_numbers";
        public const string CategoryKey = "wk_settings_group"; // 4 グループにしたので前の "wk_settings_tab" とは別
        public const string CountdownKey = "wk_shop_countdown";
        public const string HintsKey = "wk_hints";
        public const string ConfirmKey = "wk_confirm_danger";
        public const string ShakeKey = "wk_shake";
        public const string FlashKey = "wk_flash";
        public const string TextKey = "wk_text_size";
        public const string ColorAssistKey = "wk_color_assist";
        public const string FpsKey = "wk_fps";
        public const string VibrateKey = "wk_vibrate";
        /// <summary>「案内をもう一度見る」(次のランで見る)。次に新しいランを始めたとき、案内を手順1から出す。</summary>
        public const string TutorialNextKey = "wk_core2_tutorial_next";

        /// <summary>設定を変えたとき (開いている画面が見た目を合わせ直す)。</summary>
        public static event System.Action Changed;

        private static bool s_loaded;
        private static MotionLevel s_motion;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern int WakuseiPrefersReducedMotion();
        private static bool SystemPrefersReduced() { try { return WakuseiPrefersReducedMotion() != 0; } catch { return false; } }
#else
        private static bool SystemPrefersReduced() => false;
#endif

        private static void Load()
        {
            if (s_loaded) return;
            s_loaded = true;
            s_motion = GameSettings.Motion(PlayerPrefs.GetInt(MotionKey, -1), SystemPrefersReduced());
            LineNumbers.Current = GameSettings.Numbers(PlayerPrefs.GetInt(NumbersKey, -1));
        }

        /// <summary>演出の動きが「控えめ」か。</summary>
        public static bool Reduced { get { Load(); return s_motion == MotionLevel.Reduced; } }

        public static MotionLevel Motion { get { Load(); return s_motion; } }

        public static NumberStyle Numbers { get { Load(); return LineNumbers.Current; } }

        public static void SetMotion(MotionLevel m)
        {
            Load();
            s_motion = m;
            PlayerPrefs.SetInt(MotionKey, (int)m);
            PlayerPrefs.Save();
        }

        public static void SetNumbers(NumberStyle n)
        {
            Load();
            LineNumbers.Current = n;
            PlayerPrefs.SetInt(NumbersKey, (int)n);
            PlayerPrefs.Save();
        }

        /// <summary>設定を最後に見ていたグループ (初回はゲーム)。</summary>
        public static SettingsCategory LastCategory
        {
            get => GameSettings.Category(PlayerPrefs.GetInt(CategoryKey, -1));
            set { PlayerPrefs.SetInt(CategoryKey, (int)value); PlayerPrefs.Save(); }
        }

        // ---- 設定の見直しで足した項目 (どれも全スロット共通・PlayerPrefs) ----

        public static ShopCountdown Countdown => GameSettings.Countdown(PlayerPrefs.GetInt(CountdownKey, -1));
        public static int CountdownSeconds => GameSettings.CountdownSeconds(Countdown);
        public static bool Hints => GameSettings.Flag(PlayerPrefs.GetInt(HintsKey, -1), true);
        public static bool ConfirmDanger => GameSettings.Flag(PlayerPrefs.GetInt(ConfirmKey, -1), true);
        public static ShakeLevel Shake => GameSettings.Shake(PlayerPrefs.GetInt(ShakeKey, -1));
        public static FlashLevel Flash => GameSettings.Flash(PlayerPrefs.GetInt(FlashKey, -1));
        public static TextSize Text => GameSettings.Text(PlayerPrefs.GetInt(TextKey, -1));
        public static bool ColorAssist => GameSettings.Flag(PlayerPrefs.GetInt(ColorAssistKey, -1), false);
        public static int FrameRate => GameSettings.FrameRate(PlayerPrefs.GetInt(FpsKey, -1));
        public static VibrationLevel Vibration => GameSettings.Vibration(PlayerPrefs.GetInt(VibrateKey, -1));

        /// <summary>画面のゆれの倍率 (演出の動き「控えめ」なら 0)。</summary>
        public static float ShakeScale => GameSettings.ShakeScale(Shake, Reduced);

        /// <summary>光の点滅の倍率 (弱く・控えめなら小さく)。</summary>
        public static float FlashScale => GameSettings.FlashScale(Flash, Reduced);

        /// <summary>数で持つ設定を書く (読み出しは上のプロパティ)。書いたら Changed で知らせる。</summary>
        public static void SetInt(string key, int value)
        {
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
            if (key == FpsKey) ApplyFrameRate();
            Changed?.Invoke();
        }

        /// <summary>フレームレートを合わせる (起動時と、設定を変えたとき)。</summary>
        public static void ApplyFrameRate() => Application.targetFrameRate = FrameRate;

        /// <summary>演出の動き・数値の表記を変えたとき (SetMotion・SetNumbers の後)。</summary>
        public static void NotifyChanged() => Changed?.Invoke();

        /// <summary>
        /// 「すべてのデータを消す」: 設定もすべて初期値に戻す (ここの項目と音量・曲。旧核のセーブなどほかのキーには触らない)。
        /// オープニングを見たことも消す (次の起動でまた自動で流れる)。音 (GameAudio) は呼んだ側が読み直す。
        /// </summary>
        public static void ResetAll()
        {
            foreach (var k in new[] { MotionKey, NumbersKey, CategoryKey, CountdownKey, HintsKey, ConfirmKey, ShakeKey, FlashKey, TextKey,
                ColorAssistKey, FpsKey, VibrateKey, TutorialNextKey, GameAudio.BgmVolumeKey, GameAudio.SeVolumeKey, GameAudio.BgmTrackKey,
                GameAudio.SeOnKey, GameAudio.AlarmVolumeKey, GameAudio.MuteKey, GameAudio.BackgroundMuteKey, OpeningMovie.SeenKey })
                PlayerPrefs.DeleteKey(k);
            PlayerPrefs.Save();
            s_loaded = false;
            Load();
            ApplyFrameRate();
            Changed?.Invoke();
        }
    }

    /// <summary>設定「振動」(スマホ。マージ・ブースト成功・発進)。WebGL の navigator.vibrate (対応していない端末では何もしない)。</summary>
    public static class Haptics
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void WakuseiVibrate(int ms);
#endif

        /// <summary>震わせる。big = 大きな出来事 (発進) で長め。</summary>
        public static void Buzz(bool big = false)
        {
            int ms = GameSettings.VibrateMs(MotionPrefs.Vibration, big);
            if (ms <= 0) return;
#if UNITY_WEBGL && !UNITY_EDITOR
            try { WakuseiVibrate(ms); } catch (System.Exception) { }
#endif
        }
    }
}

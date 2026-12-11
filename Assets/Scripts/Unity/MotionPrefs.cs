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
        public const string CategoryKey = "wk_settings_tab";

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

        /// <summary>設定を最後に見ていたカテゴリ (初回はサウンド)。</summary>
        public static SettingsCategory LastCategory
        {
            get => GameSettings.Category(PlayerPrefs.GetInt(CategoryKey, -1));
            set { PlayerPrefs.SetInt(CategoryKey, (int)value); PlayerPrefs.Save(); }
        }
    }
}

using System;
using System.IO;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// GameState の JSON セーブ/ロード (ファイルと JsonUtility だけ)。
    /// DTO の形と GameState との変換は Core の SaveData / SaveFormat.ToData・FromData にある。
    /// </summary>
    public static class SaveSystem
    {
        private static string SavePath => Path.Combine(Application.persistentDataPath, "save.json");
        public const string LastSavedKey = "wk_last_saved_unix";

        public static void Save(GameState s)
        {
            var d = SaveFormat.ToData(s);
            File.WriteAllText(SavePath, JsonUtility.ToJson(d));
            PlayerPrefs.SetString(LastSavedKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            PlayerPrefs.Save();
        }

        public static bool TryLoad(out GameState state)
        {
            state = null;
            if (!File.Exists(SavePath)) return false;
            var d = JsonUtility.FromJson<SaveData>(File.ReadAllText(SavePath));
            if (d == null) return false;

            if (SaveFormat.IsNewerThanCurrent(d.version))
                Debug.LogWarning($"セーブの版 {d.version} はこのアプリ ({SaveFormat.CurrentVersion}) より新しい。分かる項目だけ読み込む");
            state = SaveFormat.FromData(d); // DTO → GameState と版の移行 (Core 側。テストあり)
            return true;
        }

        /// <summary>前回保存からの経過秒 (オフライン進行用)。</summary>
        public static double SecondsSinceLastSave()
        {
            var raw = PlayerPrefs.GetString(LastSavedKey, "");
            if (!long.TryParse(raw, out var last)) return 0;
            return Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - last);
        }
    }
}

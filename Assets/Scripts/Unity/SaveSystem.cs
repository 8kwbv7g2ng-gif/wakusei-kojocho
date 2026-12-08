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
        private static string TempPath => SavePath + ".tmp";
        private static string BackupPath => Path.Combine(Application.persistentDataPath, "save.json.bak");
        private static string CorruptPath => Path.Combine(Application.persistentDataPath, "save.corrupt.json");
        public const string LastSavedKey = "wk_last_saved_unix";

        /// <summary>
        /// 保存する。書き込み中にアプリが落ちても前のセーブが壊れないよう、
        /// 一時ファイルに書き切ってから差し替える (差し替え前のセーブは .bak に1世代残す)。
        /// </summary>
        public static void Save(GameState s)
        {
            var json = JsonUtility.ToJson(SaveFormat.ToData(s));
            File.WriteAllText(TempPath, json);
            if (File.Exists(SavePath))
            {
                File.Copy(SavePath, BackupPath, true);
                File.Delete(SavePath);
            }
            File.Move(TempPath, SavePath);
            PlayerPrefs.SetString(LastSavedKey, DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 読み込む。本体が壊れていたら (JSON が読めない・途中で切れている)、
        /// 調査用に save.corrupt.json へ写してから、一時ファイル → 1世代前 (.bak) の順に試す。
        /// どれも読めなければ false (新規ゲームで始まる。起動できなくなるよりよい)。
        /// </summary>
        public static bool TryLoad(out GameState state)
        {
            // 本体 → 差し替え途中で落ちたときの一時ファイル (書き切ってから差し替えるので完全) → 1世代前
            if (TryLoadFile(SavePath, keepCorruptCopy: true, out state)) return true;
            if (TryLoadFile(TempPath, keepCorruptCopy: false, out state)) return true;
            if (TryLoadFile(BackupPath, keepCorruptCopy: false, out state))
            {
                Debug.LogWarning("セーブが読めなかったので、1世代前のセーブ (save.json.bak) から再開する");
                return true;
            }
            return false;
        }

        private static bool TryLoadFile(string path, bool keepCorruptCopy, out GameState state)
        {
            state = null;
            if (!File.Exists(path)) return false;
            try
            {
                var d = JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                if (d == null) throw new FormatException("空のセーブ");
                if (SaveFormat.IsNewerThanCurrent(d.version))
                    Debug.LogWarning($"セーブの版 {d.version} はこのアプリ ({SaveFormat.CurrentVersion}) より新しい。分かる項目だけ読み込む");
                state = SaveFormat.FromData(d); // DTO → GameState と版の移行 (Core 側。テストあり)
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"セーブ {Path.GetFileName(path)} を読めなかった: {e.Message}");
                if (keepCorruptCopy)
                {
                    try { File.Copy(path, CorruptPath, true); } catch (Exception) { /* 調査用の写しなので失敗しても続ける */ }
                }
                state = null;
                return false;
            }
        }

        /// <summary>
        /// セーブを消す (「セーブを消して最初から」)。本体・書きかけの一時ファイル・1世代前 (.bak)・調査用の写しと、
        /// 前回保存の時刻 (オフライン進行の起点) を消す。演出 ON/OFF などの設定 (PlayerPrefs の他のキー) は残す。
        /// </summary>
        public static void DeleteAll()
        {
            foreach (var path in new[] { SavePath, TempPath, BackupPath, CorruptPath })
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch (Exception e) { Debug.LogWarning($"{Path.GetFileName(path)} を消せなかった: {e.Message}"); }
            }
            PlayerPrefs.DeleteKey(LastSavedKey);
            PlayerPrefs.Save();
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

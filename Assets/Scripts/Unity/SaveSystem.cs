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

        /// <summary>直近の起動で TryLoad がセーブをどう読んだか (画面の知らせ用。GameUI が起動時に一度だけ見る)。</summary>
        public static SaveLoadOutcome LastLoadOutcome { get; private set; } = SaveLoadOutcome.NoSave;

        /// <summary>
        /// 保存する。書き込み中にアプリが落ちても前のセーブが壊れないよう、
        /// 一時ファイルに書き切ってから差し替える (差し替え前のセーブは .bak に1世代残す)。
        /// 保存できたら true。失敗しても例外は外に出さない (空き容量不足や、Windows でほかのソフトがファイルを
        /// 掴んでいるときなど。以前は Update の途中で例外が出たまま、プレイヤーには何も知らされなかった)。
        /// どの段階で止まっても、本体・一時ファイル・.bak のどれかに読めるセーブが残る (TryLoad の順に読む)。
        /// WebGL ではファイルはメモリ上にあり、PlayerPrefs.Save() が IndexedDB への書き出しの引き金になる
        /// (persistentDataPath と PlayerPrefs は同じ /idbfs の下)。PlayerPrefs.Save() は必ず最後に呼ぶ。
        /// </summary>
        public static bool Save(GameState s)
        {
            try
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
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"保存できなかった: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// 読み込む。本体が壊れていたら (JSON が読めない・途中で切れている)、
        /// 調査用に save.corrupt.json へ写してから、一時ファイル → 1世代前 (.bak) の順に試す。
        /// どれも読めなければ false (新規ゲームで始まる。起動できなくなるよりよい)。
        /// </summary>
        public static bool TryLoad(out GameState state)
        {
            bool anyFile = File.Exists(SavePath) || File.Exists(TempPath) || File.Exists(BackupPath);
            // 本体 → 差し替え途中で落ちたときの一時ファイル (書き切ってから差し替えるので完全) → 1世代前
            if (TryLoadFile(SavePath, keepCorruptCopy: true, out state))
            {
                LastLoadOutcome = SaveLoadOutcome.Loaded;
                return true;
            }
            if (TryLoadFile(TempPath, keepCorruptCopy: false, out state))
            {
                LastLoadOutcome = SaveLoadOutcome.RestoredFromTemp;
                SetAsideBrokenMain();
                return true;
            }
            if (TryLoadFile(BackupPath, keepCorruptCopy: false, out state))
            {
                Debug.LogWarning("セーブが読めなかったので、1世代前のセーブ (save.json.bak) から再開する");
                LastLoadOutcome = SaveLoadOutcome.RestoredFromBackup;
                SetAsideBrokenMain();
                return true;
            }
            // どれも無ければ初めての起動。あったのに読めなければ、黙って新規にせず画面で知らせる (GameUI)
            LastLoadOutcome = anyFile ? SaveLoadOutcome.Unreadable : SaveLoadOutcome.NoSave;
            return false;
        }

        /// <summary>
        /// 本体が読めずに一時ファイルか .bak から再開したとき、壊れた本体をどける。
        /// 残しておくと、次の保存で「壊れた本体」が .bak (いま読めた最後のセーブ) を上書きしてしまう。
        /// 調査用の写し (save.corrupt.json) は読み込みに失敗した時点で作ってあるので消してよい。写しが無ければ写しの名前に移す。
        /// </summary>
        private static void SetAsideBrokenMain()
        {
            try
            {
                if (!File.Exists(SavePath)) return; // 差し替えの途中で落ちた (本体が無い) だけなら何もしない
                if (File.Exists(CorruptPath)) File.Delete(SavePath);
                else File.Move(SavePath, CorruptPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"読めなかったセーブをどけられなかった: {e.Message}");
            }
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

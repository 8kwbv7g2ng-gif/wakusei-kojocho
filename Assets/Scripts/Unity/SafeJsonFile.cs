using System;
using System.IO;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 壊れにくい JSON ファイル1組: 本体・書きかけの一時ファイル (.tmp)・1世代前 (.bak)・調査用の写し (.corrupt)。
    /// スロットのセーブ (save_slotN.json) とプロフィール (profile.json) が同じ流儀で使う
    /// (第10弾レビューでセーブに入れた堅牢化を、そのまま共通にしたもの)。
    ///   書く: 一時ファイルに書き切ってから差し替える (差し替え前の本体は .bak に1世代残す)。
    ///         どの段階で止まっても、本体・一時ファイル・.bak のどれかに読めるものが残る。
    ///   読む: 本体 → 一時ファイル → .bak の順。本体が読めなければ調査用の写しを残し、
    ///         一時ファイルか .bak から読めたら壊れた本体をどける (次の書き込みで .bak を壊れた本体で上書きしないように)。
    /// </summary>
    internal sealed class SafeJsonFile
    {
        public readonly string MainPath;
        public readonly string TempPath;
        public readonly string BackupPath;
        public readonly string CorruptPath;

        /// <summary>baseName が "save_slot1" なら save_slot1.json / .json.tmp / .json.bak / save_slot1.corrupt.json。</summary>
        public SafeJsonFile(string directory, string baseName)
        {
            MainPath = Path.Combine(directory, baseName + ".json");
            TempPath = MainPath + ".tmp";
            BackupPath = MainPath + ".bak";
            CorruptPath = Path.Combine(directory, baseName + ".corrupt.json");
        }

        /// <summary>読めるかもしれないファイル (本体・一時ファイル・.bak) が1つでもあるか。調査用の写しは数えない。</summary>
        public bool AnyExists => File.Exists(MainPath) || File.Exists(TempPath) || File.Exists(BackupPath);

        /// <summary>一式のどれか (調査用の写しも含む) があるか。</summary>
        public bool AnyFileAtAll => AnyExists || File.Exists(CorruptPath);

        /// <summary>書く。失敗したら例外 (呼び出し側で受けて知らせる)。</summary>
        public void Write(string json)
        {
            File.WriteAllText(TempPath, json);
            if (File.Exists(MainPath))
            {
                File.Copy(MainPath, BackupPath, true);
                File.Delete(MainPath);
            }
            File.Move(TempPath, MainPath);
            SyncToStorage();
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern void WakuseiSyncFiles();
#endif

        /// <summary>
        /// WebGL: 書いたファイルをすぐに IndexedDB へ書き出す (SaveSync.jslib)。ほかの環境では何もしない。
        /// 書き出しは裏で進む (終わるのを待たない)。
        /// </summary>
        public static void SyncToStorage()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            try { WakuseiSyncFiles(); }
            catch (Exception e) { Debug.LogWarning("WakuseiSyncFiles: " + e.Message); }
#endif
        }

        /// <summary>
        /// 読む。parse は JSON から値を作る (読めなければ例外か null)。読めた場所を結果で返す。
        /// どれも無ければ NoSave、あったのにどれも読めなければ Unreadable。
        /// </summary>
        public SaveLoadOutcome Read<T>(Func<string, T> parse, out T value) where T : class
        {
            bool anyFile = AnyExists;
            if (TryRead(MainPath, parse, keepCorruptCopy: true, out value)) return SaveLoadOutcome.Loaded;
            // 差し替え途中で落ちたときの一時ファイル (書き切ってから差し替えるので完全) → 1世代前
            if (TryRead(TempPath, parse, keepCorruptCopy: false, out value))
            {
                SetAsideBrokenMain();
                return SaveLoadOutcome.RestoredFromTemp;
            }
            if (TryRead(BackupPath, parse, keepCorruptCopy: false, out value))
            {
                Debug.LogWarning($"{Path.GetFileName(MainPath)} が読めなかったので、1世代前 ({Path.GetFileName(BackupPath)}) から読んだ");
                SetAsideBrokenMain();
                return SaveLoadOutcome.RestoredFromBackup;
            }
            value = null;
            return anyFile ? SaveLoadOutcome.Unreadable : SaveLoadOutcome.NoSave;
        }

        /// <summary>
        /// 覗くだけ (タイトル画面のスロット一覧用): 本体 → 一時ファイル → .bak の順に、最初に読めたもの。
        /// 調査用の写しも作らず、壊れた本体もどけない (それは実際に始めるときの Read がやる)。
        /// </summary>
        public bool Peek<T>(Func<string, T> parse, out T value) where T : class
        {
            foreach (var path in new[] { MainPath, TempPath, BackupPath })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    value = parse(File.ReadAllText(path));
                    if (value != null) return true;
                }
                catch (Exception) { /* 次を試す */ }
            }
            value = null;
            return false;
        }

        /// <summary>
        /// 本体が読めずに一時ファイルか .bak から読んだとき、壊れた本体をどける。
        /// 残しておくと、次の保存で「壊れた本体」が .bak (いま読めた最後のもの) を上書きしてしまう。
        /// 調査用の写しは読み込みに失敗した時点で作ってあるので消してよい。写しが無ければ写しの名前に移す。
        /// </summary>
        private void SetAsideBrokenMain()
        {
            try
            {
                if (!File.Exists(MainPath)) return; // 差し替えの途中で落ちた (本体が無い) だけなら何もしない
                if (File.Exists(CorruptPath)) File.Delete(MainPath);
                else File.Move(MainPath, CorruptPath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"読めなかった {Path.GetFileName(MainPath)} をどけられなかった: {e.Message}");
            }
        }

        private bool TryRead<T>(string path, Func<string, T> parse, bool keepCorruptCopy, out T value) where T : class
        {
            value = null;
            if (!File.Exists(path)) return false;
            try
            {
                value = parse(File.ReadAllText(path));
                if (value == null) throw new FormatException("空のファイル");
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"{Path.GetFileName(path)} を読めなかった: {e.Message}");
                if (keepCorruptCopy)
                {
                    try { File.Copy(path, CorruptPath, true); } catch (Exception) { /* 調査用の写しなので失敗しても続ける */ }
                }
                value = null;
                return false;
            }
        }

        /// <summary>一式 (本体・一時ファイル・.bak・調査用の写し) を消す。消せなかったものは警告だけ。全部消えたら true。</summary>
        public bool DeleteAll()
        {
            bool ok = true;
            foreach (var path in new[] { MainPath, TempPath, BackupPath, CorruptPath })
            {
                try { if (File.Exists(path)) File.Delete(path); }
                catch (Exception e)
                {
                    ok = false;
                    Debug.LogWarning($"{Path.GetFileName(path)} を消せなかった: {e.Message}");
                }
            }
            return ok;
        }

        /// <summary>
        /// 一式を別の名前 (to) へ移す (旧セーブ → スロット1)。移す先に同じ名前のファイルがあれば例外
        /// (上書きはしない。呼び出し側は移す先が空のときだけ呼ぶ)。
        /// 途中で失敗したら、移せた分を元の名前に戻してから例外を投げる (一式がばらばらに残ると、次の起動で
        /// 「移す先にもう何かある」とみなされ、残りを移せなくなるため)。
        /// </summary>
        public void MoveAllTo(SafeJsonFile to)
        {
            var pairs = new[]
            {
                (MainPath, to.MainPath), (TempPath, to.TempPath), (BackupPath, to.BackupPath), (CorruptPath, to.CorruptPath)
            };
            var moved = new System.Collections.Generic.List<(string From, string To)>();
            try
            {
                foreach (var (from, dest) in pairs)
                {
                    if (!File.Exists(from)) continue;
                    File.Move(from, dest);
                    moved.Add((from, dest));
                }
            }
            catch (Exception)
            {
                for (int i = moved.Count - 1; i >= 0; i--)
                {
                    try { File.Move(moved[i].To, moved[i].From); }
                    catch (Exception e) { Debug.LogWarning($"{Path.GetFileName(moved[i].To)} を元の名前に戻せなかった: {e.Message}"); }
                }
                throw;
            }
        }
    }
}

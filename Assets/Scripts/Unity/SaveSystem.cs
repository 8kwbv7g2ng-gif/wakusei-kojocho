using System;
using System.IO;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// GameState の JSON セーブ/ロード (ファイルと JsonUtility だけ)。セーブはスロットごと (1〜3)。
    /// DTO の形と GameState との変換は Core の SaveData / SaveFormat.ToData・FromData にある。
    ///
    /// ファイルはスロットごとに分ける: save_slot1.json (本体)・save_slot1.json.tmp (書きかけ)・save_slot1.json.bak (1世代前)・
    /// save_slot1.corrupt.json (読めなかった本体の写し)。書き方・読み方の堅牢化は SafeJsonFile (第10弾レビューの流儀のまま)。
    /// 前回保存の時刻 (オフライン進行の起点) もスロットごとの PlayerPrefs キーに持つ (スロット間でオフライン計算が混ざらないように)。
    /// スロット化する前の1本だけのセーブ (save.json 一式) は、初めての起動でスロット1へ移す (MigrateLegacySave。一度だけ)。
    ///
    /// WebGL ではファイルはメモリ上にあり、PlayerPrefs.Save() が IndexedDB への書き出しの引き金になる
    /// (persistentDataPath と PlayerPrefs は同じ /idbfs の下)。ファイルを書いたら PlayerPrefs.Save() を必ず最後に呼ぶ。
    /// </summary>
    public static class SaveSystem
    {
        public const int SlotCount = Profile.SlotCount;

        /// <summary>スロット化する前の「前回保存の時刻」のキー。移行でスロット1のキーへ移す。</summary>
        public const string LegacyLastSavedKey = "wk_last_saved_unix";
        /// <summary>旧セーブの移行を済ませたか (1 = 済み)。</summary>
        public const string SlotsMigratedKey = "wk_slots_migrated";

        /// <summary>スロットごとの前回保存の時刻 (Unix 秒) のキー。</summary>
        public static string LastSavedKey(int slot) => $"wk_last_saved_unix_slot{slot}";

        /// <summary>直近の TryLoad がスロットのセーブをどう読んだか (スロットを始めたときの知らせ用)。</summary>
        public static SaveLoadOutcome LastLoadOutcome { get; private set; } = SaveLoadOutcome.NoSave;

        public static bool IsValidSlot(int slot) => Profile.IsValidSlot(slot);

        private static SafeJsonFile SlotFile(int slot) => new SafeJsonFile(Application.persistentDataPath, $"save_slot{slot}");
        private static SafeJsonFile LegacyFile => new SafeJsonFile(Application.persistentDataPath, "save");

        /// <summary>スロットの本体のパス (確認用)。</summary>
        public static string SlotPath(int slot) => SlotFile(slot).MainPath;

        /// <summary>
        /// 保存する。書き込み中にアプリが落ちても前のセーブが壊れないよう、一時ファイルに書き切ってから差し替える
        /// (差し替え前のセーブは .bak に1世代残す)。保存できたら true。失敗しても例外は外に出さない
        /// (空き容量不足や、Windows でほかのソフトがファイルを掴んでいるときなど)。
        /// </summary>
        public static bool Save(int slot, GameState s)
        {
            if (!IsValidSlot(slot) || s == null) return false;
            try
            {
                SlotFile(slot).Write(JsonUtility.ToJson(SaveFormat.ToData(s)));
                PlayerPrefs.SetString(LastSavedKey(slot), DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());
                PlayerPrefs.Save();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"スロット{slot}を保存できなかった: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// スロットを読み込む。本体が壊れていたら (JSON が読めない・途中で切れている)、調査用に save_slotN.corrupt.json へ写してから、
        /// 一時ファイル → 1世代前 (.bak) の順に試す。どれも読めなければ false (呼び出し側が新規ゲームで始める)。
        /// 結果は LastLoadOutcome に残る。
        /// </summary>
        public static bool TryLoad(int slot, out GameState state)
        {
            state = null;
            if (!IsValidSlot(slot))
            {
                LastLoadOutcome = SaveLoadOutcome.NoSave;
                return false;
            }
            LastLoadOutcome = SlotFile(slot).Read(ParseSave, out state);
            return state != null;
        }

        private static GameState ParseSave(string json)
        {
            var d = JsonUtility.FromJson<SaveData>(json);
            if (d == null) throw new FormatException("空のセーブ");
            if (SaveFormat.IsNewerThanCurrent(d.version))
                Debug.LogWarning($"セーブの版 {d.version} はこのアプリ ({SaveFormat.CurrentVersion}) より新しい。分かる項目だけ読み込む");
            return SaveFormat.FromData(d); // DTO → GameState と版の移行 (Core 側。テストあり)
        }

        /// <summary>
        /// スロットにデータがあるか (本体・一時ファイル・.bak のどれか。読めるかどうかは問わない)。
        /// タイトル画面の「続きから」と、スロット一覧の「空き」の判定に使う。
        /// </summary>
        public static bool HasData(int slot) => IsValidSlot(slot) && SlotFile(slot).AnyExists;

        /// <summary>データのあるスロットが1つでもあるか。</summary>
        public static bool AnySlotHasData()
        {
            for (int slot = 1; slot <= SlotCount; slot++) if (HasData(slot)) return true;
            return false;
        }

        /// <summary>
        /// スロットの中身を覗く (タイトル画面の一覧・起動時の実績の集計用)。TryLoad と同じ順に読むが、
        /// 調査用の写しを作ったり壊れた本体をどけたりはしない。読めなければ false。
        /// </summary>
        public static bool TryPeek(int slot, out GameState state)
        {
            state = null;
            if (!IsValidSlot(slot)) return false;
            return SlotFile(slot).Peek(json =>
            {
                var d = JsonUtility.FromJson<SaveData>(json);
                return d == null ? null : SaveFormat.FromData(d);
            }, out state);
        }

        /// <summary>
        /// スロットのファイル一式 (本体・一時ファイル・.bak・調査用の写し) と前回保存の時刻を消す。
        /// 演出 ON/OFF などの設定 (PlayerPrefs の他のキー) とプロフィール (実績) は残す。全部消せたら true。
        /// </summary>
        public static bool DeleteSlot(int slot)
        {
            if (!IsValidSlot(slot)) return false;
            bool ok = SlotFile(slot).DeleteAll();
            PlayerPrefs.DeleteKey(LastSavedKey(slot));
            PlayerPrefs.Save();
            return ok;
        }

        /// <summary>スロットを最後に保存した時刻 (Unix 秒)。分からなければファイルの更新時刻、それも無ければ 0。</summary>
        public static long LastSavedUnix(int slot)
        {
            if (!IsValidSlot(slot)) return 0;
            if (long.TryParse(PlayerPrefs.GetString(LastSavedKey(slot), ""), out var last) && last > 0) return last;
            try
            {
                var f = SlotFile(slot);
                foreach (var path in new[] { f.MainPath, f.TempPath, f.BackupPath })
                    if (File.Exists(path)) return new DateTimeOffset(File.GetLastWriteTimeUtc(path)).ToUnixTimeSeconds();
            }
            catch (Exception) { /* 表示用なので分からなければ 0 */ }
            return 0;
        }

        /// <summary>スロットの前回保存からの経過秒 (オフライン進行用)。前回保存の時刻が無ければ 0 (進めない)。</summary>
        public static double SecondsSinceLastSave(int slot)
        {
            if (!IsValidSlot(slot)) return 0;
            if (!long.TryParse(PlayerPrefs.GetString(LastSavedKey(slot), ""), out var last)) return 0;
            return Math.Max(0, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - last);
        }

        /// <summary>
        /// 旧セーブ (スロット化する前の save.json 一式) をスロット1へ移す。起動時に呼ぶ。移行は一度だけ:
        /// スロット1が空で旧セーブがあればファイル一式 (本体・一時ファイル・.bak・調査用の写し) と前回保存の時刻を移し、
        /// 済んだ印 (SlotsMigratedKey) を残す。スロット1にすでに何かあれば、旧セーブは消さずにそのまま置いておく
        /// (プレイヤーのセーブを消さない)。移す途中で失敗したら印を残さず、次の起動でもう一度試す。移したら true。
        /// </summary>
        public static bool MigrateLegacySave()
        {
            if (PlayerPrefs.GetInt(SlotsMigratedKey, 0) == 1) return false;
            bool moved = false;
            try
            {
                var legacy = LegacyFile;
                var slot1 = SlotFile(1);
                if (legacy.AnyFileAtAll && !slot1.AnyFileAtAll)
                {
                    legacy.MoveAllTo(slot1);
                    string last = PlayerPrefs.GetString(LegacyLastSavedKey, "");
                    if (last.Length > 0) PlayerPrefs.SetString(LastSavedKey(1), last);
                    PlayerPrefs.DeleteKey(LegacyLastSavedKey);
                    moved = true;
                }
                else if (legacy.AnyFileAtAll)
                {
                    Debug.LogWarning("スロット1にデータがあるので、旧セーブ (save.json) は移さずにそのまま残した");
                }
                PlayerPrefs.SetInt(SlotsMigratedKey, 1);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"旧セーブをスロット1へ移せなかった (次の起動でもう一度試す): {e.Message}");
            }
            PlayerPrefs.Save();
            return moved;
        }
    }
}

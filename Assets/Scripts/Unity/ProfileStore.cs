using System;
using UnityEngine;
using WakuseiKojocho.Core;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// プロフィール (実績と生涯統計。全スロット共通) の保存先 profile.json。
    /// セーブと同じ「一時ファイル → 差し替え + .bak」の流儀 (SafeJsonFile)。中身と版の変換は Core の ProfileFormat。
    /// 読めなかったときは空のプロフィールで始める。そのときもスロットのセーブは無事なので、次にスロットを集計したときに
    /// 生涯統計と実績は数え直される (消したスロットの分だけは戻らない)。
    /// </summary>
    public static class ProfileStore
    {
        private static SafeJsonFile ProfileFile => new SafeJsonFile(Application.persistentDataPath, "profile");

        /// <summary>直近の Load がどう読んだか。</summary>
        public static SaveLoadOutcome LastLoadOutcome { get; private set; } = SaveLoadOutcome.NoSave;

        /// <summary>プロフィールの本体のパス (確認用)。</summary>
        public static string ProfilePath => ProfileFile.MainPath;

        public static Profile Load()
        {
            LastLoadOutcome = ProfileFile.Read(Parse, out var profile);
            return profile ?? new Profile();
        }

        private static Profile Parse(string json)
        {
            var d = JsonUtility.FromJson<ProfileData>(json);
            if (d == null) throw new FormatException("空のプロフィール");
            if (ProfileFormat.IsNewerThanCurrent(d.version))
                Debug.LogWarning($"プロフィールの版 {d.version} はこのアプリ ({ProfileFormat.CurrentVersion}) より新しい。分かる項目だけ読み込む");
            return ProfileFormat.FromData(d);
        }

        /// <summary>保存する。失敗しても例外は外に出さない (保存できたら true)。</summary>
        public static bool Save(Profile p)
        {
            if (p == null) return false;
            try
            {
                ProfileFile.Write(JsonUtility.ToJson(ProfileFormat.ToData(p)));
                PlayerPrefs.Save(); // WebGL: IndexedDB への書き出しの引き金 (SaveSystem と同じ)
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"プロフィールを保存できなかった: {e.Message}");
                return false;
            }
        }
    }
}

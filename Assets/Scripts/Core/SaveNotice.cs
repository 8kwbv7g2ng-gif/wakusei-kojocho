namespace WakuseiKojocho.Core
{
    /// <summary>起動時にセーブを読んだ結果 (Unity 側の SaveSystem.TryLoad が決め、画面の知らせに使う)。</summary>
    public enum SaveLoadOutcome
    {
        NoSave,             // セーブが無い (初めての起動)
        Loaded,             // 本体 (save.json) を読めた
        RestoredFromTemp,   // 本体が無い・読めないので、差し替え前の一時ファイルから再開した (書き切ってから差し替えるので最新)
        RestoredFromBackup, // 本体も一時ファイルも読めないので、1世代前 (.bak) から再開した
        Unreadable,         // セーブはあったが、どれも読めなかった (新規ゲームで始める)
    }

    /// <summary>
    /// セーブの読み込み・保存の結果をプレイヤーに知らせる文面 (表示は Unity 側)。
    /// 第10弾レビュー: セーブが読めないと黙って新規ゲームで始まり、テスターは何が起きたか分からず、開発者にも伝えられなかった。
    /// </summary>
    public static class SaveNotice
    {
        /// <summary>起動時に一度だけ出す文面。知らせることが無ければ空 (読めた・最新の一時ファイルから再開した・初めての起動)。</summary>
        public static string LoadText(SaveLoadOutcome outcome)
        {
            switch (outcome)
            {
                case SaveLoadOutcome.RestoredFromBackup:
                    return "セーブが壊れていたので、ひとつ前の保存から再開した。直前の少しの進行が戻っていることがある。";
                case SaveLoadOutcome.Unreadable:
                    return "セーブを読み込めなかったので、最初から始めた。読めなかったデータは別の名前で残してある。よければ開発者に知らせてほしい。";
                default:
                    return "";
            }
        }

        /// <summary>保存に失敗し始めたときのバナー (続けて失敗している間は出し直さない)。</summary>
        public const string SaveFailedText = "保存できなかった (空き容量などを確かめてほしい)。このままだと進行が残らないことがある";

        /// <summary>失敗していた保存がまたできたときのバナー。</summary>
        public const string SaveRecoveredText = "保存できるようになった";
    }
}

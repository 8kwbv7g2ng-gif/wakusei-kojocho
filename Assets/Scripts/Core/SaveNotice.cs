namespace WakuseiKojocho.Core
{
    /// <summary>セーブ (スロット) を読んだ結果 (Unity 側の SaveSystem.TryLoad が決め、画面の知らせに使う)。</summary>
    public enum SaveLoadOutcome
    {
        NoSave,             // セーブが無い (空きスロット)
        Loaded,             // 本体 (save_slotN.json) を読めた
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
        /// <summary>
        /// スロットを始めたときに一度だけ出す文面。知らせることが無ければ空 (読めた・最新の一時ファイルから再開した・空きスロット)。
        /// slot (1 始まり) を渡すと「スロット2のセーブが…」と、どのデータの話か分かる文面にする (0 ならスロット名を付けない)。
        /// </summary>
        public static string LoadText(SaveLoadOutcome outcome, int slot = 0)
        {
            string which = slot > 0 ? $"スロット{slot}の" : "";
            switch (outcome)
            {
                case SaveLoadOutcome.RestoredFromBackup:
                    return $"{which}セーブが壊れていたので、ひとつ前の保存から再開した。直前の少しの進行が戻っていることがある。";
                case SaveLoadOutcome.Unreadable:
                    return slot > 0
                        ? $"{which}セーブが読めなかったので、このスロットで最初から始めた。読めなかったデータは別の名前で残してある。よければ開発者に知らせてほしい。"
                        : "セーブを読み込めなかったので、最初から始めた。読めなかったデータは別の名前で残してある。よければ開発者に知らせてほしい。";
                default:
                    return "";
            }
        }

        /// <summary>
        /// 起動時にプロフィール (実績と生涯統計。profile.json) をどう読んだかの一言 (タイトル画面に出す)。
        /// 知らせることが無ければ空。読めなくてもスロットのセーブは無事で、いまあるセーブから数え直す。
        /// </summary>
        public static string ProfileLoadText(SaveLoadOutcome outcome)
        {
            switch (outcome)
            {
                case SaveLoadOutcome.RestoredFromBackup:
                    return "実績の記録が壊れていたので、ひとつ前の保存から読み直した。";
                case SaveLoadOutcome.Unreadable:
                    return "実績の記録が読めなかったので、いまあるセーブから数え直した (消したデータの分は戻らない)。読めなかった記録は別の名前で残してある。";
                default:
                    return "";
            }
        }

        /// <summary>スロット化する前の1本だけのセーブを、スロット1へ引き継いだとき (起動直後のタイトル画面に一度だけ)。</summary>
        public const string MigratedText = "前のバージョンのセーブをスロット1に引き継いだ。「続きから」で遊べる。";

        /// <summary>保存に失敗し始めたときのバナー (続けて失敗している間は出し直さない)。</summary>
        public const string SaveFailedText = "保存できなかった (空き容量などを確かめてほしい)。このままだと進行が残らないことがある";

        /// <summary>失敗していた保存がまたできたときのバナー。</summary>
        public const string SaveRecoveredText = "保存できるようになった";
    }
}

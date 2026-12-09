using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 第10弾レビュー (テスター配布前) の修正: セーブが読めなかったとき・1世代前から再開したときに、
    /// 黙って始めずに知らせる文面と、チュートリアルの最後の一言 (次に何をするか)。
    /// </summary>
    public class SaveNoticeTests
    {
        [Theory]
        [InlineData(SaveLoadOutcome.NoSave)]          // 初めての起動
        [InlineData(SaveLoadOutcome.Loaded)]          // いつもどおり
        [InlineData(SaveLoadOutcome.RestoredFromTemp)] // 差し替えの途中で落ちた: 一時ファイルは書き切ってあるので最新 (失ったものは無い)
        public void LoadText_IsSilent_WhenNothingWasLost(SaveLoadOutcome outcome)
        {
            Assert.Equal("", SaveNotice.LoadText(outcome));
        }

        [Fact]
        public void LoadText_TellsThePlayer_WhenProgressMayHaveBeenLost()
        {
            string backup = SaveNotice.LoadText(SaveLoadOutcome.RestoredFromBackup);
            Assert.Contains("ひとつ前の保存から再開", backup);

            string unreadable = SaveNotice.LoadText(SaveLoadOutcome.Unreadable);
            Assert.Contains("最初から始めた", unreadable);
            Assert.Contains("開発者に知らせて", unreadable); // テスターが報告できるように
        }

        [Fact]
        public void LoadText_NamesTheSlot()
        {
            // スロットごとのセーブ: どのデータが読めなかったのか分かる文面にする
            string unreadable = SaveNotice.LoadText(SaveLoadOutcome.Unreadable, 2);
            Assert.StartsWith("スロット2のセーブが読めなかった", unreadable);
            Assert.Contains("最初から始めた", unreadable);
            Assert.Contains("開発者に知らせて", unreadable);
            Assert.StartsWith("スロット3のセーブが壊れていた", SaveNotice.LoadText(SaveLoadOutcome.RestoredFromBackup, 3));
            Assert.Equal("", SaveNotice.LoadText(SaveLoadOutcome.Loaded, 1));
            Assert.Equal("", SaveNotice.LoadText(SaveLoadOutcome.NoSave, 1));
        }

        [Fact]
        public void SaveFailureTexts_AreNotEmpty()
        {
            Assert.False(string.IsNullOrWhiteSpace(SaveNotice.SaveFailedText));
            Assert.False(string.IsNullOrWhiteSpace(SaveNotice.SaveRecoveredText));
        }

        [Fact]
        public void TutorialDoneLine_SaysWhichFacilityMakesParts_AndHowManyUnlockTheAssembler()
        {
            // 最初の目標は「組立機の解放まで 部品あと 500 個」。部品を作るのが加工機だと、どこにも書かれていなかった
            string done = TutorialDirector.Lines[TutorialStep.Done];
            Assert.Contains("加工機", done);
            Assert.Contains($"{FactorySim.AssemblerUnlockParts:0}個", done);
            Assert.Contains("組立機", done);
            Assert.Contains("船の完成度", done); // 最終目標は画面の言葉で残す
            Assert.Contains("目標", done); // 右の「目標」への案内も残す
        }
    }
}

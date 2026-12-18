using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>長押しで選ぶ (Issue #342): タップ・長押し・キャンセルの区別 (LinePressGesture) と、押したあとの振り分け (LineBoardPress)。</summary>
    public class LinePressTests
    {
        private const float Long = LinePressDefs.LongPressSeconds;

        private static LinePressGesture Gesture(float slop = 20f) => new LinePressGesture(slop);

        // ---- 数値 (仮) ----

        [Fact]
        public void LongPressSecondsIsInTheProposedRange()
        {
            // 案は 0.3〜0.5 秒 (Issue #342)。仮の値がこの範囲を外れたら気づけるようにしておく
            Assert.InRange(LinePressDefs.LongPressSeconds, 0.3f, 0.5f);
            Assert.InRange(LinePressDefs.RingShowAfterSeconds, 0f, LinePressDefs.LongPressSeconds);
        }

        // ---- タップと長押しの区別 ----

        [Fact]
        public void ShortPressIsTap()
        {
            var g = Gesture();
            g.Begin(100, 100, 0f, longPressable: true);
            Assert.Equal(LinePressEvent.None, g.Tick(0.1f));
            Assert.Equal(LinePressEvent.Tap, g.End(100, 100, 0.15f));
            Assert.False(g.Active);
        }

        [Fact]
        public void HoldingPastTheTimeFiresLongPressOnceWhileStillDown()
        {
            var g = Gesture();
            g.Begin(100, 100, 0f, true);
            Assert.Equal(LinePressEvent.None, g.Tick(Long - 0.01f));
            Assert.Equal(LinePressEvent.LongPress, g.Tick(Long));
            Assert.True(g.Fired);
            Assert.Equal(LinePressEvent.None, g.Tick(Long + 0.5f)); // 2 回目は出ない
        }

        [Fact]
        public void ReleaseAfterLongPressIsNotATap()
        {
            // 長押しで選んだ直後に離しても、「選んでいる設備をもう一度タップ = 解除」が効いてはいけない
            var g = Gesture();
            g.Begin(100, 100, 0f, true);
            Assert.Equal(LinePressEvent.LongPress, g.Tick(Long));
            Assert.Equal(LinePressEvent.None, g.End(100, 100, Long + 0.3f));
            Assert.False(g.Active);
        }

        [Fact]
        public void ReleaseWithoutATickPastTheTimeIsStillLongPress()
        {
            // 描画が止まって Tick が来なかった場合でも、長押しの時間を過ぎて離せばタップではなく長押し
            var g = Gesture();
            g.Begin(100, 100, 0f, true);
            Assert.Equal(LinePressEvent.LongPress, g.End(100, 100, Long + 0.05f));
        }

        [Fact]
        public void PressThatCannotBeLongPressedStaysATapNoMatterHowLong()
        {
            // 設備の無いマスなど: 長押しにならない。長く押してから離してもタップ (今までのタップと同じ)
            var g = Gesture();
            g.Begin(100, 100, 0f, longPressable: false);
            Assert.Equal(LinePressEvent.None, g.Tick(5f));
            Assert.Equal(0f, g.Progress(5f));
            Assert.Equal(LinePressEvent.Tap, g.End(100, 100, 5f));
        }

        // ---- 誤操作を防ぐ: スクロール・ドラッグ・ほかの指・盤の外 ----

        [Fact]
        public void MovingBeyondSlopCancelsAndNeverBecomesTapOrLongPress()
        {
            var g = Gesture(20f);
            g.Begin(100, 100, 0f, true);
            Assert.Equal(LinePressEvent.None, g.Move(110, 100, 0.1f)); // 10px はぶれの内
            Assert.Equal(LinePressEvent.Cancelled, g.Move(100, 130, 0.2f)); // 30px はずらした
            Assert.Equal(LinePressEvent.None, g.Move(100, 100, 0.3f)); // 戻しても復活しない
            Assert.Equal(LinePressEvent.None, g.Tick(Long + 1f));       // 時間がたっても長押しにならない
            Assert.Equal(LinePressEvent.None, g.End(100, 100, Long + 1f)); // 離してもタップにならない
        }

        [Fact]
        public void SlopIsMeasuredFromWhereThePressStarted()
        {
            var g = Gesture(20f);
            g.Begin(100, 100, 0f, true);
            // 少しずつずれて 25px 離れる: 1 回ごとは小さくても、押し始めから離れたらキャンセル
            Assert.Equal(LinePressEvent.None, g.Move(108, 100, 0.05f));
            Assert.Equal(LinePressEvent.None, g.Move(116, 100, 0.10f));
            Assert.Equal(LinePressEvent.Cancelled, g.Move(125, 100, 0.15f));
        }

        [Fact]
        public void MovingAfterLongPressFiredDoesNotCancelTheSelection()
        {
            var g = Gesture(20f);
            g.Begin(100, 100, 0f, true);
            Assert.Equal(LinePressEvent.LongPress, g.Tick(Long));
            Assert.Equal(LinePressEvent.None, g.Move(300, 300, Long + 0.1f)); // 決まったあとは指が動いても取り消さない
            Assert.Equal(LinePressEvent.None, g.End(300, 300, Long + 0.2f));
        }

        [Fact]
        public void MovingExactlyToTheSlopIsStillWithinIt()
        {
            var g = Gesture(20f);
            g.Begin(0, 0, 0f, true);
            Assert.Equal(LinePressEvent.None, g.Move(20, 0, 0.1f));
            Assert.Equal(LinePressEvent.Tap, g.End(20, 0, 0.12f));
        }

        [Fact]
        public void DriftAtTheMomentOfReleaseCancels()
        {
            // 離す直前に大きくずれた (Move が間に合わなかった) ときも、タップにしない
            var g = Gesture(20f);
            g.Begin(100, 100, 0f, true);
            Assert.Equal(LinePressEvent.Cancelled, g.End(160, 100, 0.1f));
        }

        [Fact]
        public void ExternalCancelWhilePressingCancels()
        {
            // 盤の外へ出た・ほかの指が触れた・Esc・アプリが裏へ回った
            var g = Gesture();
            g.Begin(100, 100, 0f, true);
            Assert.Equal(LinePressEvent.Cancelled, g.Cancel());
            Assert.Equal(LinePressEvent.None, g.Tick(Long + 1f));
            Assert.Equal(LinePressEvent.None, g.End(100, 100, Long + 1f));
        }

        [Fact]
        public void ExternalCancelAfterLongPressDoesNotReportCancelled()
        {
            // もう選んだあとのキャンセルは、選びを取り消さない (Cancelled にしない)。離しても何も起きない
            var g = Gesture();
            g.Begin(100, 100, 0f, true);
            g.Tick(Long);
            Assert.Equal(LinePressEvent.None, g.Cancel());
            Assert.Equal(LinePressEvent.None, g.End(100, 100, Long + 0.1f));
        }

        [Fact]
        public void CancelWhenNotPressingDoesNothing()
        {
            var g = Gesture();
            Assert.Equal(LinePressEvent.None, g.Cancel());
            Assert.Equal(LinePressEvent.None, g.End(0, 0, 1f));
        }

        [Fact]
        public void BeginAgainStartsOver()
        {
            var g = Gesture();
            g.Begin(100, 100, 0f, true);
            g.Move(500, 500, 0.1f); // キャンセルされた
            g.Begin(200, 200, 1f, true);
            Assert.Equal(LinePressEvent.None, g.Tick(1.1f));
            Assert.Equal(LinePressEvent.LongPress, g.Tick(1.5f));
        }

        // ---- 押している輪 ----

        [Fact]
        public void RingStaysHiddenForQuickTapsThenFillsToLongPress()
        {
            var g = Gesture();
            g.Begin(0, 0, 10f, true);
            Assert.Equal(0f, g.Progress(10f));
            Assert.Equal(0f, g.Progress(10f + LinePressDefs.RingShowAfterSeconds * 0.9f)); // 速いタップでは出ない
            float mid = (LinePressDefs.RingShowAfterSeconds + Long) / 2f;
            Assert.InRange(g.Progress(10f + mid), 0.45f, 0.55f);
            Assert.InRange(g.Progress(10f + Long), 0.99f, 1f); // 時間ぴったりで 1 (浮動小数の誤差の分だけ幅をとる)
            Assert.Equal(1f, g.Progress(10f + Long + 5f)); // 1 を超えない
        }

        [Fact]
        public void RingGoesAwayWhenCancelledOrReleased()
        {
            var g = Gesture(20f);
            g.Begin(0, 0, 0f, true);
            Assert.True(g.Progress(0.3f) > 0f);
            g.Move(100, 0, 0.3f);
            Assert.Equal(0f, g.Progress(0.3f));

            g.Begin(0, 0, 1f, true);
            g.End(0, 0, 1.2f);
            Assert.Equal(0f, g.Progress(1.3f));
        }

        // ---- 盤を押したときの振り分け ----

        [Fact]
        public void TapKeepsTheExistingBehaviourFromPr341()
        {
            // 何も選んでいない: 設備をタップで選ぶ / 空きマスは使い方のひとこと
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.None, true, false, false));
            Assert.Equal(LineBoardPressAction.Hint, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.None, false, false, false));
            // 盤の設備を選んでいる: 同じ設備をタップで解除 / マージできる相手でマージ / できない設備は選び直し / 空きマスは置く場所の指定
            Assert.Equal(LineBoardPressAction.ClearSelection, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.Piece, true, true, false));
            Assert.Equal(LineBoardPressAction.StartMerge, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.Piece, true, false, true));
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.Piece, true, false, false));
            Assert.Equal(LineBoardPressAction.MoveGhost, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.Piece, false, false, false));
            // 手持ちを選んでいる: 盤のどこをタップしても置く場所の指定 (設備の上でもそう)
            Assert.Equal(LineBoardPressAction.MoveGhost, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.Hand, false, false, false));
            Assert.Equal(LineBoardPressAction.MoveGhost, LineBoardPress.OnBoard(LinePressKind.Tap, LinePickKind.Hand, true, false, false));
        }

        [Fact]
        public void LongPressOnAPieceSelectsItWithoutStartingAMerge()
        {
            // マージできる相手の上でも、長押しはマージを始めずその設備を選ぶ
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnBoard(LinePressKind.LongPress, LinePickKind.Piece, true, false, true));
            // 手持ちを選んでいる最中でも、設備の長押しはその設備を選び直す (置く場所の指定にならない)
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnBoard(LinePressKind.LongPress, LinePickKind.Hand, true, false, false));
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnBoard(LinePressKind.LongPress, LinePickKind.None, true, false, false));
        }

        [Fact]
        public void LongPressOnThePickedPieceKeepsTheSelection()
        {
            // 選んでいる設備の長押しは解除ではなく、選びも動かさない (動かしたゴーストを元に戻さない)
            Assert.Equal(LineBoardPressAction.KeepSelection, LineBoardPress.OnBoard(LinePressKind.LongPress, LinePickKind.Piece, true, true, false));
        }

        [Theory]
        [InlineData(LinePickKind.None)]
        [InlineData(LinePickKind.Hand)]
        [InlineData(LinePickKind.Piece)]
        public void LongPressOnAnEmptyCellDoesNothing(LinePickKind pick)
        {
            // 設備の無いマスの長押しは、選びを変えない・ゴーストを動かさない (長押しにもならないので、実際はタップになる)
            Assert.Equal(LineBoardPressAction.None, LineBoardPress.OnBoard(LinePressKind.LongPress, pick, false, false, false));
        }

        [Fact]
        public void RightClickSelectsWhenNothingIsPickedAndRotatesOtherwise()
        {
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnBoard(LinePressKind.RightClick, LinePickKind.None, true, false, false));
            Assert.Equal(LineBoardPressAction.None, LineBoardPress.OnBoard(LinePressKind.RightClick, LinePickKind.None, false, false, false));
            // 選んでいるときは今までどおり「回す」 (設備の上でも空きマスでも)。ゴーストを動かしているマウスの下に設備があっても回せる
            foreach (var pick in new[] { LinePickKind.Hand, LinePickKind.Piece })
                foreach (bool onPiece in new[] { false, true })
                    Assert.Equal(LineBoardPressAction.Rotate, LineBoardPress.OnBoard(LinePressKind.RightClick, pick, onPiece, false, false));
        }

        // ---- 手持ちのカードを押したときの振り分け ----

        [Fact]
        public void HandCardTapStillTogglesSelection()
        {
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnHandCard(LinePressKind.Tap, LinePickKind.None, false));
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnHandCard(LinePressKind.Tap, LinePickKind.Hand, false)); // 別のカードへ
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnHandCard(LinePressKind.Tap, LinePickKind.Piece, false));
            Assert.Equal(LineBoardPressAction.ClearSelection, LineBoardPress.OnHandCard(LinePressKind.Tap, LinePickKind.Hand, true));
        }

        [Fact]
        public void HandCardLongPressSelectsAndNeverClears()
        {
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnHandCard(LinePressKind.LongPress, LinePickKind.None, false));
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnHandCard(LinePressKind.LongPress, LinePickKind.Piece, false));
            Assert.Equal(LineBoardPressAction.KeepSelection, LineBoardPress.OnHandCard(LinePressKind.LongPress, LinePickKind.Hand, true));
        }

        [Fact]
        public void HandCardRightClickSelectsWhenNothingIsPickedAndRotatesOtherwise()
        {
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnHandCard(LinePressKind.RightClick, LinePickKind.None, false));
            Assert.Equal(LineBoardPressAction.Rotate, LineBoardPress.OnHandCard(LinePressKind.RightClick, LinePickKind.Hand, false));
        }

        // ---- 通し: 指の動きから選ぶ・解除するまで ----

        [Fact]
        public void LongPressThenReleaseSelectsAndAFollowUpTapOnTheSamePieceClears()
        {
            var g = Gesture();
            var pick = LinePickKind.None;

            // 設備を長押し → 選ぶ。離しても解除されない
            g.Begin(50, 50, 0f, true);
            Assert.Equal(LinePressEvent.LongPress, g.Tick(Long));
            Assert.Equal(LineBoardPressAction.Select, LineBoardPress.OnBoard(LinePressKind.LongPress, pick, true, false, false));
            pick = LinePickKind.Piece;
            Assert.Equal(LinePressEvent.None, g.End(50, 50, Long + 0.2f));

            // 同じ設備を短くタップ → 解除
            g.Begin(50, 50, 2f, true);
            Assert.Equal(LinePressEvent.Tap, g.End(50, 50, 2.1f));
            Assert.Equal(LineBoardPressAction.ClearSelection, LineBoardPress.OnBoard(LinePressKind.Tap, pick, true, true, false));
        }
    }
}

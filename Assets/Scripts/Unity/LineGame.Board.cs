using System;
using System.Text;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 配置システムの入力 (Issue #280)。盤・手持ち・置ける場所の判定はすべて Core (LineBoard / LineBoardOps) にあり、ここは呼ぶだけ。
    /// 盤の見た目と置く操作 (ゴースト・回す・手持ち) は #290 (LineGame.BoardView.cs・LineGame.BoardPick.cs)。ここに残るのは:
    /// - <see cref="PlaceHandForNow"/>: 手持ちを「置ける一番前の場所」へ自動で置く。いまは最初の案内の「置く・回す・つなぐ」より後の手順 (残りの手順を詰まらせないため) と、確かめ用の命令だけが使う
    ///   (ふだんと、案内の「置く・回す・つなぐ」までの手順は、遊ぶ人が自分で置く。Issue #294)
    /// - <see cref="ProbeBoard"/>: 確かめ用の命令で、置く・動かす・回す・外すを直接呼ぶ
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>手持ちを、置ける場所へ自動で置く (最初の案内の「置く・回す・つなぐ」より後の手順と確かめ用)。置けた数。</summary>
        private int PlaceHandForNow() => LineBoardOps.AutoPlaceHand(_s);

        /// <summary>確かめ用: 設備の 1 マス目を押す (画面の座標を使わずに、押し方の振り分けだけを通す)。</summary>
        private void PressPieceCell(int id, LinePressKind kind)
        {
            var p = _s?.Board.Find(id);
            if (p == null) return;
            foreach (var c in p.Cells())
            {
                PressCell(c.X, c.Y, kind);
                return;
            }
        }

        /// <summary>
        /// 確かめ用: board:show (盤の絵と手持ちを出す) / board:auto (手持ちを自動で置く) /
        /// board:pick:手持ちの番号 (選ぶ) / board:piece:設備の番号 (盤の設備を選ぶ) / board:rot[:回数] (選んだ設備を回す) / board:ghost:x:y (ゴーストを動かす) / board:ok (置く) / board:clear (選びを外す) /
        /// board:tapcell:x:y (マスをタップ) / board:holdcell:x:y (マスを長押し。決まったあと) / board:rclickcell:x:y (右クリック) / board:tappiece:設備の番号 / board:holdpiece:設備の番号 (設備の1マス目を押す) / board:handtap:手持ちの番号 / board:handhold:手持ちの番号 (Issue #342。押し方の振り分けを確かめる) /
        /// board:place:手持ちの番号:x:y:向き / board:move:設備の番号:x:y / board:rotate:設備の番号[:回数。負で反時計回り] / board:remove:設備の番号 (手持ちへ戻す) / board:sell:設備の番号 / board:sellhand:手持ちの番号。
        /// </summary>
        private void ProbeBoard(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "show";
            int N(int i, int def = 0) => p.Length > i && int.TryParse(p[i], out int v) ? v : def;
            bool ok = true;
            switch (a)
            {
                case "pick": PickHand(N(2)); return;
                case "piece": SelectPiece(N(2)); return;
                case "rot": RotatePick(N(2, 1)); return;
                case "ghost":
                    if (_pickKind != PickKind.None) { _ghostX = N(2); _ghostY = N(3); }
                    Refresh();
                    return;
                case "ok": ConfirmPick(); return;
                case "clear": ClearSelection(); return;
                case "tapcell": PressCell(N(2), N(3), LinePressKind.Tap); return;
                case "holdcell": PressCell(N(2), N(3), LinePressKind.LongPress); return;
                case "rclickcell": PressCell(N(2), N(3), LinePressKind.RightClick); return;
                case "tappiece": PressPieceCell(N(2), LinePressKind.Tap); return;
                case "holdpiece": PressPieceCell(N(2), LinePressKind.LongPress); return;
                case "handtap": OnHandPress(N(2), LinePressKind.Tap); return;
                case "handhold": OnHandPress(N(2), LinePressKind.LongPress); return;
                case "auto": PlaceHandForNow(); break;
                case "place": ok = LineBoardOps.TryPlaceFromHand(_s, N(2), N(3), N(4), N(5)); break;
                case "move": ok = LineBoardOps.TryMove(_s, N(2), N(3), N(4)); break;
                case "rotate": ok = LineBoardOps.TryRotate(_s, N(2), N(3, 1)); break;
                case "remove": ok = LineBoardOps.TryRemove(_s, N(2)); break; // 手持ちへ (ストック)
                case "sell": ok = LineBoardOps.TrySell(_s, N(2)); break; // 盤の設備を売る
                case "discardhand": ok = LineBoardOps.TryDiscardHand(_s, N(2)); break; // 手持ちの設備を捨てる (払い戻しなし)
                case "sellhand": ok = LineBoardOps.TrySellHand(_s, N(2)); break; // 手持ちの設備を売る
            }
            var sb = new StringBuilder();
            sb.Append(a == "show" || ok ? "盤" : "できない").Append($" 手持ち {_s.Hand.Count}/{LineDefs.HandCap}");
            for (int i = 0; i < _s.Hand.Count; i++) sb.Append($" [{i}]{LineShapes.Name(_s.Hand[i].Shape)}");
            Say(sb.ToString());
            Sound(ok ? Sfx.Click : Sfx.Fail);
            Save();
            Refresh();
        }
    }
}

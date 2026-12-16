using System;
using System.Text;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 配置システムの入力 (Issue #280)。盤・手持ち・置ける場所の判定はすべて Core (LineBoard / LineBoardOps) にあり、ここは呼ぶだけ。
    /// 盤の見た目と置く操作 (ゴースト・回す・手持ち) は #290 (LineGame.BoardView.cs・LineGame.BoardPick.cs)。ここに残るのは:
    /// - <see cref="PlaceHandForNow"/>: 手持ちを「置ける一番前の場所」へ自動で置く。いまは最初の案内のあいだだけ使う
    ///   (案内の作り直し #294 までは、買った設備がすぐ動かないと案内が進まないため。ふだんは遊ぶ人が自分で置く)
    /// - <see cref="ProbeBoard"/>: 確かめ用の命令で、置く・動かす・回す・外すを直接呼ぶ
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>手持ちを、置ける場所へ自動で置く (最初の案内のあいだだけ。#294 で案内を作り直したら不要になる)。置けた数。</summary>
        private int PlaceHandForNow() => LineBoardOps.AutoPlaceHand(_s);

        /// <summary>
        /// 確かめ用: board:show (盤の絵と手持ちを出す) / board:auto (手持ちを自動で置く) /
        /// board:pick:手持ちの番号 (選ぶ) / board:piece:設備の番号 (盤の設備を選ぶ) / board:rot[:回数] (選んだ設備を回す) / board:ghost:x:y (ゴーストを動かす) / board:ok (置く) / board:clear (選びを外す) /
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

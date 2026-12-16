using System;
using System.Text;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 配置システムの入力 (Issue #280)。盤・手持ち・置ける場所の判定はすべて Core (LineBoard / LineBoardOps) にあり、ここは呼ぶだけ。
    /// 盤の見た目 (ゴースト表示・ドラッグ・ボタン) は #290。それまでの仮の入口は2つ:
    /// - <see cref="PlaceHandForNow"/>: 買ったり、マージでマスが空いたりしたら、手持ちを「置ける一番前の場所」へ自動で置く
    ///   (盤の画面が無い間に、買った設備が手持ちで止まって動かないのを防ぐ。置ける場所が無ければ手持ちのまま)
    /// - <see cref="ProbeBoard"/>: 確かめ用の命令で、置く・動かす・回す・外すを直接呼ぶ
    /// </summary>
    public sealed partial class LineGame
    {
        /// <summary>手持ちを、置ける場所へ自動で置く (仮。#290 で盤の画面ができたら、遊ぶ人が自分で置く)。置けた数。</summary>
        private int PlaceHandForNow() => LineBoardOps.AutoPlaceHand(_s);

        /// <summary>
        /// 確かめ用: board:show (盤の絵と手持ちを出す) / board:auto (手持ちを自動で置く) /
        /// board:place:手持ちの番号:x:y:向き / board:move:設備の番号:x:y / board:rotate:設備の番号[:回数。負で反時計回り] / board:remove:設備の番号 (手持ちへ戻す) / board:sell:設備の番号 / board:sellhand:手持ちの番号。
        /// </summary>
        private void ProbeBoard(string[] p)
        {
            string a = p.Length > 1 ? p[1] : "show";
            int N(int i, int def = 0) => p.Length > i && int.TryParse(p[i], out int v) ? v : def;
            bool ok = true;
            switch (a)
            {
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

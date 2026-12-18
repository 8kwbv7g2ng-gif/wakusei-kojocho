using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// キャラクターの能力 (Issue #350)。番号は強さの順 (1 が一番弱く、20 が一番強い)。解放が難しいほど強い、という並びに合わせる。
    /// 0 (None) は能力なし: このとき既存の数値・挙動は 1 つも変わらない。
    /// </summary>
    public enum LineAbility
    {
        None = 0,
        /// <summary>1. 特殊イベントの発生間隔が長くなる。</summary>
        EventSlow = 1,
        /// <summary>2. パズルの形状を一度だけランダムで変える。</summary>
        Reshape = 2,
        /// <summary>3. 設備を破棄した (売った) 時の金額が大幅に増える。</summary>
        Scrap = 3,
        /// <summary>4. ギャンブルイベントが発生しやすくなり、運が上がる。ただし設備を回転できなくなる。</summary>
        Gambler = 4,
        /// <summary>5. レア設備の出現率アップ。</summary>
        RareUp = 5,
        /// <summary>6. 故障が発生するたびに速度が上がる。</summary>
        FaultBoost = 6,
        /// <summary>7. ストック (手持ち) の空きが多いほど速度が上がる。</summary>
        StockSpace = 7,
        /// <summary>8. 余っているマス (盤の空きマス) が多いほど速度が上がる。</summary>
        EmptyCells = 8,
        /// <summary>9. 空きマスが少ないほど (盤が埋まっているほど) 速度が上がる。</summary>
        FullBoard = 9,
        /// <summary>10. 同じ形状の設備があるたびに速度が上がる。</summary>
        SameShape = 10,
        /// <summary>11. ミニゲームを失敗せずに成功するたび速度が上がる。</summary>
        MiniStreak = 11,
        /// <summary>12. 良い特殊イベントが出やすくなり、効果時間が 2 倍になる。ただし悪い特殊イベントも出やすくなる。</summary>
        GoodEvents = 12,
        /// <summary>13. 消費アイテムの効果が 2 倍になる。ただし消費アイテムスロットが 2 減る。</summary>
        ItemDouble = 13,
        /// <summary>14. 消費アイテムスロット +2、ストック +2、ショップの項目 +2。</summary>
        Hoarder = 14,
        /// <summary>15. ショップ系イベントが発生しやすくなり、ショップの選択がひとつ増える。</summary>
        ShopEvents = 15,
        /// <summary>16. 天候不調イベントが発生すると逆にプラス効果が着く。ただし悪いイベントが起きやすくなる。</summary>
        Weatherproof = 16,
        /// <summary>17. 盤面が一行一列増える。</summary>
        BigBoard = 17,
        /// <summary>18. 1 分ごとのショップに、酸素と引き換えに目標クレジットの割合分の Cr へ変換する項目が増える。</summary>
        OxygenExchange = 18,
        /// <summary>19. 1 分毎に所持 Cr の割合分もらえる。ただし、ショップの金額が増える。</summary>
        Dividend = 19,
        /// <summary>20. 1 分前まで時を巻き戻せる。それ以降起きるイベントは同じ。</summary>
        Rewind = 20,
    }

    /// <summary>
    /// キャラクター 1 体の定義 (Issue #323 の置き場所の最小版)。見た目は画像のキー (Unity 側が読む) だけ持つ。
    /// 名前・説明・解放条件は Design の spec.md (#311)・#329 が決まるまで仮。
    /// </summary>
    public sealed class LineCharacterDef
    {
        public string Id;
        /// <summary>表示名 (仮。#311 で決まる)。</summary>
        public string Name;
        /// <summary>能力の説明 (1 行)。</summary>
        public string Description;
        public LineAbility Ability;
        /// <summary>見た目の参照キー (画像の名前。Unity 側が Resources から読む。仮)。</summary>
        public string Art;
    }

    /// <summary>
    /// キャラクターの一覧。#323 (定義の置き場所) の最小版を、#350 の 20 能力ぶん先に置いたもの。#323 が入ったらそちらの型へ寄せる。
    /// 並びは能力の番号 (弱い順) = 表示順。解放条件は #329 で決める (ここには持たない)。
    /// </summary>
    public static class LineCharacters
    {
        public static readonly IReadOnlyList<LineCharacterDef> All = Build();

        private static List<LineCharacterDef> Build()
        {
            var list = new List<LineCharacterDef>();
            for (int i = 1; i <= 20; i++)
            {
                var a = (LineAbility)i;
                // 名前は仮 (キャラ 01〜20)。決まったら差し替える
                list.Add(new LineCharacterDef { Id = "c" + i.ToString("00"), Name = "キャラ" + i.ToString("00") + " (仮)", Ability = a, Description = LineAbilities.Describe(a), Art = "character_" + i.ToString("00") });
            }
            return list;
        }

        public static LineCharacterDef Find(string id)
        {
            if (id == null) return null;
            foreach (var d in All) if (d.Id == id) return d;
            return null;
        }

        public static LineCharacterDef ByAbility(LineAbility a)
        {
            foreach (var d in All) if (d.Ability == a) return d;
            return null;
        }
    }
}

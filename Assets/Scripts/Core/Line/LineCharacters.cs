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

    /// <summary>解放条件の種類 (Tools/design-mock-characters/spec.md「アンロックの考え方」)。</summary>
    public enum LineUnlockKind
    {
        /// <summary>最初から持っている。</summary>
        Start,
        /// <summary>惑星を指定の番号までクリア (Value = 惑星番号 0 始まり。エリュシオン = 4 が初めての脱出)。</summary>
        PlanetClear,
        /// <summary>実績を Value 件解放。</summary>
        Achievements,
        /// <summary>図鑑を Value 枠うめる。</summary>
        Codex,
        /// <summary>脱出を Value 回。</summary>
        Escapes,
        /// <summary>実績 Value 件 (=全部) と、脱出 Value2 回の両方。</summary>
        AchievementsAndEscapes,
    }

    /// <summary>
    /// 解放条件のデータ。数えるのは #329 (入手の仕組み)。ここは「何をいくつ」の定義だけで、プロフィールは読まない。
    /// </summary>
    public sealed class LineUnlock
    {
        public LineUnlockKind Kind;
        public int Value;
        public int Value2;
        /// <summary>表示用の 1 行 (例「実績を4件解放」)。</summary>
        public string Text;
    }

    /// <summary>
    /// キャラクター 1 体の定義 (Issue #323)。見た目は画像のキー (Unity 側が読む) だけ持つ。
    /// 名前・解放条件は spec.md (#311・2026-12-18 決定) のとおり。能力の中身は #350 / #332 側。
    /// </summary>
    public sealed class LineCharacterDef
    {
        public string Id;
        public string Name;
        /// <summary>能力の説明 (1 行)。</summary>
        public string Description;
        public LineAbility Ability;
        /// <summary>見た目の参照キー (画像の名前。Unity 側が Resources から読む。画像の置き場は別 Issue)。</summary>
        public string Art;
        /// <summary>解放条件。</summary>
        public LineUnlock Unlock;
    }

    /// <summary>
    /// キャラクターの一覧。並びは能力の番号 (弱い順) = 表示順。
    /// 件数は 20 に固定しない (テストも件数を決め打ちしない。#311 の結果で変わりうる)。Id は保存データに使うので変えない。
    /// </summary>
    public static class LineCharacters
    {
        private static LineUnlock U(LineUnlockKind k, int v, string text, int v2 = 0) => new LineUnlock { Kind = k, Value = v, Value2 = v2, Text = text };

        /// <summary>spec.md の一覧 (名前・解放条件)。要素 i = 能力 i+1。</summary>
        private static readonly string[] Names =
        {
            "コロ", "ダイ", "スクラ", "ギャン", "ナリキン", "ナオシ", "ヒラリ", "ヒロ", "セイリ", "ペア",
            "ゲマ", "ジェミ", "ダブ", "ハコ", "ショッパ", "カサ", "クレ", "デビ", "チョキン", "クロノ",
        };

        private static readonly LineUnlock[] Unlocks =
        {
            U(LineUnlockKind.Start, 0, "最初から持っている"),
            U(LineUnlockKind.PlanetClear, 0, "プロメテウスをクリア"),
            U(LineUnlockKind.PlanetClear, 1, "グレイシアをクリア"),
            U(LineUnlockKind.PlanetClear, 2, "ヴォルカンをクリア"),
            U(LineUnlockKind.PlanetClear, 3, "テンペストをクリア"),
            U(LineUnlockKind.PlanetClear, 4, "エリュシオンをクリア（初めての脱出）"),
            U(LineUnlockKind.Achievements, 4, "実績を4件解放"),
            U(LineUnlockKind.Codex, 3, "図鑑を3枠うめる"),
            U(LineUnlockKind.Achievements, 8, "実績を8件解放"),
            U(LineUnlockKind.Escapes, 2, "脱出を2回"),
            U(LineUnlockKind.Codex, 6, "図鑑を6枠うめる"),
            U(LineUnlockKind.Achievements, 12, "実績を12件解放"),
            U(LineUnlockKind.Escapes, 3, "脱出を3回"),
            U(LineUnlockKind.Codex, 9, "図鑑を9枠うめる"),
            U(LineUnlockKind.Achievements, 16, "実績を16件解放"),
            U(LineUnlockKind.Escapes, 5, "脱出を5回"),
            U(LineUnlockKind.Codex, 12, "図鑑を12枠すべてうめる"),
            U(LineUnlockKind.Achievements, 20, "実績を20件解放"),
            U(LineUnlockKind.Escapes, 8, "脱出を8回"),
            U(LineUnlockKind.AchievementsAndEscapes, 24, "実績24件すべて＋脱出を10回", 10),
        };

        public static readonly IReadOnlyList<LineCharacterDef> All = Build();

        private static List<LineCharacterDef> Build()
        {
            var list = new List<LineCharacterDef>();
            for (int i = 1; i <= Names.Length; i++)
            {
                var a = (LineAbility)i;
                list.Add(new LineCharacterDef
                {
                    Id = "c" + i.ToString("00"), Name = Names[i - 1], Ability = a, Description = LineAbilities.Describe(a),
                    Art = "character_" + i.ToString("00"), Unlock = Unlocks[i - 1],
                });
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

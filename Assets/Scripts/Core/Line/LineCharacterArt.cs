using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// キャラクターの絵の種類。いまは spec.md (#311) に書かれた動きに要るものだけ
    /// (ふだんは浮いてまばたき、タッチでうれしい目)。種類の数は未決定なので、決まったら足す。
    /// </summary>
    public enum LineCharacterPose
    {
        /// <summary>待機。これだけは必ず置く (ほかの絵が無いときの代わりに使う)。</summary>
        Idle,
        /// <summary>まばたき (目をとじた絵)。</summary>
        Blink,
        /// <summary>リアクション中 (うれしい目)。</summary>
        React,
    }

    /// <summary>
    /// キャラクターの絵の置き場と名前 (Issue #330)。<b>案 (未決定)</b>: 決まりの説明は docs/character-art.md。
    ///   Resources/Characters/{Id}/{Art}_{種類}.png (例: Characters/c01/character_01_idle.png)
    /// 決まりが変わっても直すのがここだけで済むように、Unity 側は文字列を組み立てず、必ずここを通す。
    /// 名前の間違いを Unity なしのテストで見つけられるように、Core に置く。
    /// </summary>
    public static class LineCharacterArt
    {
        /// <summary>Resources からの相対の置き場。</summary>
        public const string Folder = "Characters/";

        /// <summary>1 枚の Resources のパス (拡張子なし)。</summary>
        public static string Path(LineCharacterDef def, LineCharacterPose pose)
        {
            if (def == null) throw new ArgumentNullException(nameof(def));
            return Folder + def.Id + "/" + def.Art + "_" + pose.ToString().ToLowerInvariant();
        }

        /// <summary>
        /// 探す順のパス。絵が欠けていても動くように、指定の種類の次に待機を見る。
        /// 知らない Id (null・消えたキャラの古い記録など) は空: 呼び出し側は仮の絵を出す。
        /// </summary>
        public static IReadOnlyList<string> Candidates(string id, LineCharacterPose pose)
        {
            var def = LineCharacters.Find(id);
            if (def == null) return Array.Empty<string>();
            if (pose == LineCharacterPose.Idle) return new[] { Path(def, pose) };
            return new[] { Path(def, pose), Path(def, LineCharacterPose.Idle) };
        }
    }
}

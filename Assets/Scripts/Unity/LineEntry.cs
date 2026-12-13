using UnityEngine;
using WakuseiKojocho.Core.Line;

namespace WakuseiKojocho.UnitySide
{
    /// <summary>
    /// 新核の縦切り (試作) の隠し入口。URL の後ろに <c>?core=2</c> を付けて開いたときだけ、旧核のタイトル・本編の代わりに
    /// 縦切りの画面 (LineGame) を出す。いつもの URL では何も変わらない。URL は読むだけで、ゲームに URL は書かない。
    /// </summary>
    public static class LineEntry
    {
        private static bool? s_requested;
        private static bool? s_demo;

        /// <summary>URL に core=2 があるか (起動中は変わらないので最初の1回だけ読む)。</summary>
        public static bool Requested => s_requested ??= HasParam(Application.absoluteURL, "core", "2");

        /// <summary>確かめ用: URL に core2demo=1 があれば、途中の状態から始めて保存しない (プローブの撮影用)。</summary>
        public static bool Demo => s_demo ??= HasParam(Application.absoluteURL, "core2demo", "1");

        /// <summary>確かめ用: 途中の状態 (core2demo=1) で、どの惑星の工場を見せるか (core2planet=1〜4。無ければ惑星0)。</summary>
        public static int DemoPlanet
        {
            get
            {
                for (int p = 1; p < LineLayouts.PlanetOrder.Count; p++)
                    if (HasParam(Application.absoluteURL, "core2planet", p.ToString())) return p;
                return 0;
            }
        }

        /// <summary>URL のクエリに name=value があるか (中身は Core の QueryParam。テストあり)。</summary>
        internal static bool HasParam(string url, string name, string value) => QueryParam.Has(url, name, value);
    }
}

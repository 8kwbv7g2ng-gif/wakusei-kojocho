using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>星図での惑星の見え方 (Issue #182。仕様 Tools/design-mock-escape-starmap/spec.md「惑星」の表)。</summary>
    public enum StarmapPlanetState
    {
        /// <summary>まだ行っていない (「？」の暗い枠・名前は「？？？」)。</summary>
        Fog,
        /// <summary>前のランや前の周の記録だけで知っている (Dim の枠・絵は暗め)。</summary>
        Record,
        /// <summary>今の周で通った (Teal の枠)。</summary>
        Own,
        /// <summary>いまいる (着いた) 惑星 (Orange の点滅枠)。</summary>
        Current,
    }

    /// <summary>
    /// 脱出したあとに出す星図の中身 (Issue #182)。何本目の線を引くか・記録の線を何本敷くか・各惑星の見え方・★を出すか。
    /// 5 惑星を家の形に並べた輪 (惑星 i → i+1、最後は 4 → 0) を周ごとにくり返す。
    /// 酸素切れでやり直したあとは「最遠到達まで薄く残す」(案B。2026-12-14 決定): 記録の線は脱出前の
    /// <see cref="LineRun.Farthest"/> で決まり、2 周目以降の「前の周の輪」と同じ描き方 (Dim の実線) にそろえた。
    /// 画面に依らない決まりだけを置き、時間・座標・色は Unity 側 (LineGame.Starmap.cs) に置く。
    /// </summary>
    public sealed class LineStarmap
    {
        /// <summary>輪の惑星の数 (= 線の本数)。</summary>
        public static int Count => LineLayouts.PlanetOrder.Count;

        /// <summary>出発した惑星 (通し番号。2 周目なら 5 以上)。</summary>
        public readonly int From;
        /// <summary>着いた惑星 (通し番号。From + 1)。</summary>
        public readonly int To;
        /// <summary>今回伸ばす線 (0..4。線 i は惑星 i → i+1、線 4 は 4 → 0)。</summary>
        public readonly int Edge;
        /// <summary>何周目か (1 から)。見出しのチップと下の字に使う。</summary>
        public readonly int Lap;
        /// <summary>記録として下に敷く線の本数 (線 0..Records-1)。2 周目以降は輪ぜんぶ。</summary>
        public readonly int Records;
        /// <summary>記録で知っている惑星の数 (惑星 0..RecordPlanets-1)。</summary>
        public readonly int RecordPlanets;
        /// <summary>今回の線で輪が閉じる (エリュシオン → プロメテウス)。</summary>
        public readonly bool ClosesLoop;
        /// <summary>★3 つを出す (初めてエリュシオンから脱出した回だけ。記録が 5 未満で、着いたのが惑星 5)。</summary>
        public readonly bool FirstStar;

        public LineStarmap(int from, int farthestBefore)
        {
            From = Math.Max(0, from);
            To = From + 1;
            Edge = From % Count;
            Lap = From / Count + 1;
            int fb = Math.Max(0, farthestBefore);
            Records = Lap > 1 ? Count : Math.Min(Count, fb);
            RecordPlanets = Lap > 1 ? Count : Math.Min(Count, fb + 1);
            ClosesLoop = Edge == Count - 1;
            FirstStar = fb < Count && To == Count;
        }

        /// <summary>脱出する前の状態から作る (StartEscape の中、次の状態にする前に)。</summary>
        public static LineStarmap Before(LineState s) => new LineStarmap(s == null ? 0 : s.Planet, LineRun.Farthest(s));

        /// <summary>線 e の始まりと終わりの惑星 (0..4)。</summary>
        public static int EdgeStart(int e) => ((e % Count) + Count) % Count;
        public static int EdgeEnd(int e) => (EdgeStart(e) + 1) % Count;

        /// <summary>着いた惑星 (0..4)。</summary>
        public int ToIndex => EdgeEnd(Edge);
        /// <summary>出発した惑星 (0..4)。</summary>
        public int FromIndex => EdgeStart(Edge);

        /// <summary>線 e が今の周で引いてある (今回の線は arrived のときだけ)。</summary>
        public bool EdgeOwn(int e, bool arrived) => e < Edge || (e == Edge && arrived);

        /// <summary>線 e が記録として下に敷かれる。</summary>
        public bool EdgeRecord(int e) => e >= 0 && e < Records;

        /// <summary>
        /// 予告の破線を出す線 (無ければ -1)。1 周目で、記録にない線だけ。
        /// 伸びている間は今回の線、着いたあとは次の 1 本 (輪が閉じたら無し)。
        /// </summary>
        public int PreviewEdge(bool arrived)
        {
            if (Lap > 1) return -1;
            int e = arrived ? Edge + 1 : Edge;
            if (e >= Count || EdgeRecord(e)) return -1;
            return e;
        }

        /// <summary>惑星 p (0..4) の見え方。arrived は今回の線が着いたあと。</summary>
        public StarmapPlanetState Planet(int p, bool arrived)
        {
            if (arrived && p == ToIndex) return StarmapPlanetState.Current;
            if (!arrived && p == FromIndex) return StarmapPlanetState.Current;
            // 今の周で通った惑星: 線 0..Edge-1 の両端 (= 惑星 0..Edge)。輪が閉じたあとは全部
            bool own = p <= Edge || (arrived && ClosesLoop);
            if (own) return StarmapPlanetState.Own;
            return p < RecordPlanets ? StarmapPlanetState.Record : StarmapPlanetState.Fog;
        }

        /// <summary>着いた惑星が初めて見る所 (「？」から絵が出る 4 コマ)。1 周目で記録にもないときだけ。</summary>
        public bool Reveals => Lap == 1 && !ClosesLoop && ToIndex >= RecordPlanets;

        /// <summary>今の周でつながった線の本数 (着いたあと)。</summary>
        public int Connected => Edge + 1;

        /// <summary>下の字 (「つながった線 3 / 5」。2 周目以降は頭に「2周目　」)。</summary>
        public string Caption => (Lap > 1 ? $"{Lap}周目　" : "") + $"つながった線 {Connected} / {Count}";

        /// <summary>輪が閉じたときの字 (「1周つながった」)。</summary>
        public string LoopText => $"{Lap}周つながった";

        /// <summary>見出し (「出発 → 到着」)。着く前で行き先を知らないなら「？？？」。</summary>
        public string Heading(bool arrived)
        {
            string to = arrived || !Reveals ? LineLayouts.PlanetName(To) : "？？？";
            return $"{LineLayouts.PlanetName(From)} → {to}";
        }
    }
}

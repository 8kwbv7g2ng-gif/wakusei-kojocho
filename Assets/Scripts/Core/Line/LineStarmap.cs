using System;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>脱出のあとに見せる星図 1 回ぶんの中身 (表示に渡す値)。</summary>
    public struct LineStarmapView
    {
        /// <summary>出発・到着の惑星番号 (到着 = 出発 + 1)。</summary>
        public int From, To;
        /// <summary>何周目か (1 から。1 周 = 5 惑星)。</summary>
        public int Lap;
        /// <summary>今の周で引き終えた線の本数 (今回の線を含む。1〜5)。5 本目は最後の惑星から最初の惑星へ戻る線。</summary>
        public int LinesDrawn;
        /// <summary>今回の線で輪が閉じるか (エリュシオンから脱出する回)。</summary>
        public bool RingCloses;
        /// <summary>輪が閉じる回のうち、初めてエリュシオンから脱出した回か (ゴールドの ★ を出す唯一の回。shared-decisions の「脱出演出の色」)。</summary>
        public bool FirstRing;
        /// <summary>これまでの記録 (最遠到達) で通ったことのある線の本数と、知っている惑星の数 (Dim の実線で下に敷く)。最大 5。</summary>
        public int RecordLines, RecordPlanets;
    }

    /// <summary>
    /// 脱出後の星図 (Issue #182 の土台 C1。提案 Tools/design-mock-escape-starmap/spec.md)。
    /// 脱出は必ず「惑星 n → n+1」なので、脱出の履歴をセーブに持たなくても、惑星番号と最遠到達だけで線が決まる (セーブの形は変えない)。
    /// 惑星 0〜4 を 1 周とし、線 i は惑星 (i % 5) → (i + 1) % 5。
    /// </summary>
    public static class LineStarmap
    {
        /// <summary>
        /// 惑星 from から脱出するときの星図。farthestBefore は脱出する前の <see cref="LineRun.Farthest"/>。
        /// 記録の線 (RecordLines) は「前のランで通った所を薄く残す」案 B の値 (案 A なら使わない。どちらにするかはユーザーの決定待ち)。
        /// </summary>
        public static LineStarmapView Describe(int from, int farthestBefore)
        {
            from = Math.Max(0, from);
            farthestBefore = Math.Max(from, farthestBefore);
            int n = LineLayouts.PlanetOrder.Count;
            int index = from % n;
            return new LineStarmapView
            {
                From = from,
                To = from + 1,
                Lap = from / n + 1,
                LinesDrawn = index + 1,
                RingCloses = index == n - 1,
                FirstRing = index == n - 1 && farthestBefore < n,
                RecordLines = Math.Min(n, farthestBefore),
                RecordPlanets = Math.Min(n, farthestBefore + 1),
            };
        }

        /// <summary>脱出する前の状態から星図を作る (LineEscape.Escape の前に呼ぶ)。</summary>
        public static LineStarmapView Describe(LineState s)
            => s == null ? default : Describe(s.Planet, LineRun.Farthest(s));
    }
}

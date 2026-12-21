using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 盤 (<see cref="LineBoard"/>)・手持ち (LineState.Hand)・生産の台数 (LineState.Units) をつなぐ操作 (Issue #280)。
    ///
    /// つなぎ方: 生産の計算は今までどおり LineState.Units (工程ごとの段位+レア度の並び) で行い、
    /// <b>Units に入っている設備 = 盤に置いてある設備</b>。手持ち (Hand) に入っている設備は置くまで動かない (Units に入っていない)。
    /// 買う → 手持ち、置く → 盤 + Units、外す → Units から抜いて手持ち、動かす・回す → 盤だけ。
    /// Units をほかの処理 (マージ・イベント・試験) が直接変えたときは <see cref="Reconcile"/> で盤をそれに合わせる
    /// (消えた台は盤から外し、増えた台は空いているところへ自動で置く。置けない台は Units に残したまま盤の外)。
    /// 設備の形は Units が持たないので、Reconcile で自動で置くときは、買ったとき・もらったときと同じ決まり方で決める (<see cref="ShapeFor"/>)。
    /// </summary>
    public static class LineBoardOps
    {
        /// <summary>宇宙ゴミ (特殊イベント #114) が使えなくした盤のマスの印。</summary>
        public const int DebrisTag = 1;
        /// <summary>一点集中 (P27) の代償で使えなくした盤の外周のマスの印 (Issue #291)。</summary>
        public const int RingTag = 2;

        // ---- 盤の拡張 (Issue #291) ----

        /// <summary>
        /// 盤の拡張の回数 (行か列を 1 つ足す単位): 着陸プロトコル「増設許可」(1〜3) ＋ スキル「増設」(1) ＋ 開拓ツリー「盤の拡張」(0〜4)。
        /// (変更前: 工程ごとの台数の上限 +1。惑星が進むごとの +1 は盤を広げず無くした。2026-12-16 ユーザー決定)
        /// </summary>
        public static int ExpansionCount(LineState s)
            => s == null ? 0 : LineProtocols.BoardExpansion(s) + LineTree.BoardExpansion(s) + LineFrontier.BoardExpansion(s) + LineAbilities.BoardExpansion(s); // キャラクターの能力 17: 一行一列

        /// <summary>拡張 units 回ぶんの盤の大きさ。奇数回目は列、偶数回目は行を足す (6×7 → 7×7 → 7×8 → …)。上限は LineDefs.BoardMax*。</summary>
        public static (int Cols, int Rows) SizeFor(int units)
        {
            int u = Math.Max(0, units);
            return (Math.Min(LineDefs.BoardMaxCols, LineBoard.DefaultCols + (u + 1) / 2),
                    Math.Min(LineDefs.BoardMaxRows, LineBoard.DefaultRows + u / 2));
        }

        /// <summary>
        /// 盤の大きさと外周の使えないマスを、持っているプロトコル・スキル・開拓ツリーに合わせる (何度呼んでもよい。盤は減らさない)。
        /// 一点集中 (P27) の間は、空いている外周のマスを使えなくする (設備が載っている外周は残し、外れたら次の呼び出しで塞ぐ)。
        /// </summary>
        public static void SyncSize(LineState s)
        {
            if (s == null) return;
            var board = s.Board;
            var (cols, rows) = SizeFor(ExpansionCount(s));
            board.Grow(cols, rows);
            SyncRing(s);
        }

        /// <summary>一点集中 (P27) の外周の使えないマスだけを合わせる (盤の大きさは変えない。Reconcile が毎回呼ぶ。設備が外れた外周のマスはここで塞がる)。</summary>
        public static void SyncRing(LineState s)
        {
            if (s == null) return;
            var board = s.Board;
            bool ring = LineProtocols.FocusRing(s);
            foreach (var c in board.BlockedCells(RingTag))
                if (!ring || !board.OnRing(c.X, c.Y)) board.Unblock(c.X, c.Y); // 広がって外周でなくなったマス・一点集中でなくなったとき
            if (!ring) return;
            for (int y = 0; y < board.Rows; y++)
                for (int x = 0; x < board.Cols; x++)
                    if (board.OnRing(x, y)) board.Block(x, y, RingTag);
        }

        // ---- 形・設備の決め方 (乱数の状態はセーブしない。持っている値から決まる) ----

        /// <summary>種 (ラン・惑星・番号) から形を1つ選ぶ (重みつき。LineShapes.Pick)。同じ値なら同じ形。</summary>
        public static LineShape ShapeFor(LineState s, int a, int b = 0, int rarity = 0)
            => LineGen.ShapeAt(s, a, b, rarity); // 生成の入口は LineGen (Issue #279)

        /// <summary>直接購入・照合用の購入で届く形: 工程ごとに買った台数で決まる (次に買う1台)。</summary>
        public static LineShape NextBuyShape(LineState s, string stage)
            => ShapeFor(s, s != null && s.Bought.TryGetValue(stage ?? "", out var b) ? b : 0, StageSalt(stage));

        /// <summary>ショップの i 枚目のカードの形 (ショップの回数・入れ替えの回数・カードの番号で決まる。セーブしなくても開き直して同じ)。</summary>
        public static LineShape OfferShape(LineState s, int index)
            => ShapeFor(s, (s?.ShopVisits ?? 0) * 1009 + (s?.Rerolls ?? 0) * 31 + 7, index,
                s != null && index >= 0 && index < s.Offers.Count && s.Offers[index].IsUnit ? s.Offers[index].Rarity : 0); // カードのレア度で重みが変わる (#286)

        public static LineShape OfferShape(LineState s, LineOffer o)
        {
            int i = s?.Offers.IndexOf(o) ?? -1;
            return OfferShape(s, Math.Max(0, i));
        }

        /// <summary>特殊イベントの店 (レア設備ショップ) の品の形。</summary>
        public static LineShape GoodShape(LineState s, string goodId)
            => ShapeFor(s, StageSalt(goodId), 4099, LineSpecial.FindGood(s, goodId)?.Rarity ?? 0); // 品のレア度で重みが変わる (#286)

        private static int StageSalt(string text)
        {
            unchecked
            {
                int h = 17;
                foreach (char c in text ?? "") h = h * 31 + c;
                return h;
            }
        }

        /// <summary>工程の Id (Mine など) から設備の種類。工程が無ければ false。</summary>
        public static bool TryKindOf(LineState s, string stage, out LineKind kind)
        {
            var def = s?.Layout?.Get(stage);
            kind = def != null ? def.Kind : LineKind.Mine;
            return def != null;
        }

        private static string StageIdOf(LineState s, LineKind kind)
        {
            foreach (var def in s.Layout.Stages) if (def.Kind == kind) return def.Id;
            return null;
        }

        // ---- 買えるか (置ける場所がある or 手持ちに空きがある) ----

        /// <summary>手持ちに空きがあるか。</summary>
        public static bool HandHasRoom(LineState s) => s != null && s.Hand.Count < HandCapOf(s);

        /// <summary>手持ちの上限 (<see cref="LineDefs.HandCap"/> + キャラクターの能力 14)。</summary>
        public static int HandCapOf(LineState s) => LineDefs.HandCap + LineAbilities.HandBonus(s);

        /// <summary>この形の設備が盤に置ける場所があるか (SlotCap・HasFreeSlot の代わり)。</summary>
        public static bool CanPlaceAnywhere(LineState s, LineShape shape)
        {
            if (s == null) return false;
            Reconcile(s);
            return s.Board.HasPlacement(shape);
        }

        /// <summary>
        /// この形の設備を買って受け取れるか: 盤に置ける場所がある、または手持ちに空きがある (置き場所が無いときのストック)。
        /// 買うと手持ちに入る (盤にはすぐ置かない) ので、手持ちが満杯のときは盤に置ける場所が無いと買えない。
        /// </summary>
        public static bool CanStore(LineState s, LineShape shape) => s != null && (HandHasRoom(s) || CanPlaceAnywhere(s, shape));

        /// <summary>その工程の手持ちの数 (置き待ち)。</summary>
        public static int HandCount(LineState s, string stage)
        {
            int n = 0;
            if (s != null && TryKindOf(s, stage, out var kind)) foreach (var eq in s.Hand) if (eq.Kind == kind) n++;
            return n;
        }

        /// <summary>その工程に盤の上で置いてある台数 (Units の数。手持ちは入らない)。</summary>
        public static int PlacedCount(LineState s, string stage) => s != null && s.Units.TryGetValue(stage ?? "", out var u) ? u.Count : 0;

        // ---- 手持ち ----

        /// <summary>設備を手持ちに入れる (買った・もらったとき)。手持ちの数の上限は買うとき (<see cref="CanStore"/>) にだけ見る。</summary>
        public static void AddToHand(LineState s, string stage, LineShape shape, int unit)
        {
            if (s == null || !TryKindOf(s, stage, out var kind)) return;
            s.Hand.Add(LineEquipment.FromUnit(kind, shape, unit));
            s.BestTier = Math.Max(s.BestTier, LineUnit.Tier(unit));
        }

        /// <summary>もらった設備の行き先 (<see cref="GrantTo"/>)。</summary>
        public enum GrantResult
        {
            /// <summary>盤に置いた (すぐ動く)。</summary>
            Placed = 0,
            /// <summary>置き場所が無いので手持ちに入れた。</summary>
            Hand = 1,
            /// <summary>置き場所も手持ちの空きも無いので、売値ぶんの Cr に換えた。</summary>
            Credits = 2,
            /// <summary>もらえなかった (工程が無いなど)。</summary>
            None = 3,
        }

        /// <summary>
        /// 設備をもらう (イベントの宝箱・闇市・熟練工など。買い物ではない)。置き場所が無いときの共通ルール (Issue #292。2026-12-16 ユーザー決定):
        /// 盤に置ける場所があれば置く → 無ければ手持ちへ → 手持ちも満杯なら売値 (<see cref="SellValue"/>) ぶんの Cr に換える。
        /// (変更前: 手持ちが満杯でも手持ちへ入れていた。上限を超えて持てた。)
        /// </summary>
        public static GrantResult GrantTo(LineState s, string stage, LineShape shape, int unit)
        {
            if (s == null || !TryKindOf(s, stage, out var kind)) return GrantResult.None;
            Reconcile(s);
            var eq = LineEquipment.FromUnit(kind, shape, unit);
            s.BestTier = Math.Max(s.BestTier, eq.Tier);
            if (LineAdjacency.FirstPlacementFor(s, shape, kind, out var at)) // つながる場所を先に (Issue #281)
            {
                PlaceOnBoard(s, stage, eq, at);
                return GrantResult.Placed;
            }
            if (HandHasRoom(s))
            {
                s.Hand.Add(eq);
                return GrantResult.Hand;
            }
            s.Credits += SellValue(s, eq);
            return GrantResult.Credits;
        }

        /// <summary><see cref="GrantTo"/> で盤に置けたら true (手持ち・Cr換算は false)。</summary>
        public static bool Grant(LineState s, string stage, LineShape shape, int unit) => GrantTo(s, stage, shape, unit) == GrantResult.Placed;

        private static void PlaceOnBoard(LineState s, string stage, LineEquipment eq, LinePlacement at)
        {
            s.Board.Place(eq, at.X, at.Y, at.Rotation);
            if (!s.Units.TryGetValue(stage, out var list)) s.Units[stage] = list = new List<int>();
            list.Add(eq.Unit);
            LineUnit.SortDesc(list);
        }

        /// <summary>手持ちの i 番目を、左上 (x, y)・向き rotation で盤に置く。置けなければ false (何も変わらない)。置くと工程が動き出す。</summary>
        public static bool TryPlaceFromHand(LineState s, int handIndex, int x, int y, int rotation)
        {
            if (s == null || handIndex < 0 || handIndex >= s.Hand.Count) return false;
            Reconcile(s);
            var eq = s.Hand[handIndex];
            string stage = StageIdOf(s, eq.Kind);
            if (stage == null) return false;
            int rot = LineShapes.CanonicalRotation(eq.Shape, rotation);
            if (!s.Board.CanPlace(eq.Shape, x, y, rot)) return false;
            s.Hand.RemoveAt(handIndex);
            PlaceOnBoard(s, stage, eq, new LinePlacement(x, y, rot));
            return true;
        }

        /// <summary>手持ちの i 番目を、置く場所の第一候補へ置く (前の工程の設備に接する場所を先に。無ければ置ける一番前。Issue #281)。置ける場所が無ければ false。</summary>
        public static bool TryAutoPlaceFromHand(LineState s, int handIndex)
        {
            if (s == null || handIndex < 0 || handIndex >= s.Hand.Count) return false;
            Reconcile(s);
            return LineAdjacency.FirstPlacementFor(s, s.Hand[handIndex].Shape, s.Hand[handIndex].Kind, out var at) && TryPlaceFromHand(s, handIndex, at.X, at.Y, at.Rotation);
        }

        /// <summary>手持ちを置ける限り自動で置く。置けた数。試算・照合用 (遊ぶ人は自分で置く)。</summary>
        public static int AutoPlaceHand(LineState s)
        {
            int n = 0;
            for (int i = 0; s != null && i < s.Hand.Count;)
            {
                if (TryAutoPlaceFromHand(s, i)) n++;
                else i++;
            }
            return n;
        }

        // ---- 動かす・回す・外す ----

        public static bool TryMove(LineState s, int pieceId, int x, int y)
        {
            if (s == null) return false;
            Reconcile(s);
            return s.Board.Move(pieceId, x, y);
        }

        public static bool TryRotate(LineState s, int pieceId, int steps = 1)
        {
            if (s == null || !LineAbilities.CanRotate(s)) return false; // キャラクターの能力 4: 回せない
            Reconcile(s);
            return s.Board.Rotate(pieceId, steps);
        }

        /// <summary>動かす + 回す (ドラッグして置き直す)。</summary>
        public static bool TryReposition(LineState s, int pieceId, int x, int y, int rotation)
        {
            if (s == null) return false;
            Reconcile(s);
            var cur = s.Board.Find(pieceId);
            if (cur != null && !LineAbilities.CanRotate(s)) rotation = cur.Rotation; // キャラクターの能力 4: 向きは変えられない (動かすだけ)
            return s.Board.Reposition(pieceId, x, y, rotation);
        }

        /// <summary>外せるか: 盤にあって、手持ちに空きがある (外した設備は手持ちに戻る。売らない)。</summary>
        public static bool CanRemove(LineState s, int pieceId) => s != null && HandHasRoom(s) && s.Board.Find(pieceId) != null;

        /// <summary>
        /// 設備を盤から外して手持ちに戻す (売るかストックするかは選べる。売るのは <see cref="TrySell"/>)。
        /// 外すと、その台の分だけ工程が遅くなる (Units から抜ける)。手持ちが満杯なら外せない。
        /// </summary>
        public static bool TryRemove(LineState s, int pieceId)
        {
            if (s == null) return false;
            Reconcile(s);
            if (!CanRemove(s, pieceId)) return false;
            var piece = s.Board.Find(pieceId);
            string stage = StageIdOf(s, piece.Equipment.Kind);
            if (stage == null || !s.Units.TryGetValue(stage, out var list) || !list.Remove(piece.Equipment.Unit)) return false;
            s.Board.Remove(pieceId, out var eq);
            s.Hand.Add(eq);
            return true;
        }

        // ---- マージ・強化のあと ----

        /// <summary>
        /// マージできる2台 (同じ工程・<b>同じ形</b>。回しただけで同じ形になる向き違いはよい。レベル・レア度・位置は問わない。Issue #283・#284)。
        /// tier が 1 以上なら、その段位どうしの2台だけ (画面の「同じ Lv を2台タップ」用)。0 以下なら、段位の違う組も含めて一番よい1組。
        /// 段位は <see cref="LineDefs.MergeMaxTier"/> 未満だけ (Lv5 から先は強化)。plainOnly ならレア設備を入れない。
        /// 組の優先順位 (決定的。同じ盤なら同じ結果):
        /// ①段位が上がる組 (差が1以内) を、上がらない組 (差が2以上。低いほうを吸収するだけ) より先、
        /// ②残る台の段位が低い組から、③差が小さい組、④形の並び (LineShapes.All) の先、⑤盤の番号 (Id) の小さい組。
        /// 1組の中では、段位の高い台が hi (残る台。位置・向きがそのまま残る。同じ段位ならレア度の高いほう、それも同じなら Id の小さいほう)、もう1台が lo (消える台)。
        /// 盤に置いてある台だけが対象 (置いていない台・手持ちは組めない)。状態は変えない (盤を Units に合わせるだけ)。
        /// 接続や隣接ボーナスを壊すかどうかは見ない (決定 2026-12-16: レベルの高いほうに残す)。
        /// </summary>
        public static bool TryFindMergePair(LineState s, string stage, int tier, bool plainOnly, out LinePiece hi, out LinePiece lo)
        {
            hi = lo = null;
            if (s == null || !TryKindOf(s, stage, out var kind)) return false;
            Reconcile(s);
            long bestScore = long.MaxValue;
            var group = new List<LinePiece>();
            foreach (var shape in LineShapes.All)
            {
                group.Clear();
                foreach (var p in s.Board.Pieces)
                {
                    var e = p.Equipment;
                    if (e.Kind != kind || e.Shape != shape || e.Tier >= LineDefs.MergeMaxTier) continue;
                    if (plainOnly && e.Rarity > 0) continue;
                    if (tier > 0 && e.Tier != tier) continue;
                    group.Add(p);
                }
                if (group.Count < 2) continue;
                group.Sort((x, y) => x.Id.CompareTo(y.Id));
                for (int i = 0; i < group.Count; i++)
                    for (int j = i + 1; j < group.Count; j++)
                    {
                        var keep = group[i]; var gone = group[j];
                        if (KeepsFirst(group[j], group[i])) { keep = group[j]; gone = group[i]; }
                        int diff = keep.Equipment.Tier - gone.Equipment.Tier;
                        long score = ((diff <= 1 ? 0L : 1L) * 100 + keep.Equipment.Tier) * 100 + diff;
                        if (score >= bestScore) continue; // 同点は先に見つけたほう (形の並び→Id の順)
                        bestScore = score; hi = keep; lo = gone;
                    }
            }
            return hi != null;
        }

        /// <summary>
        /// 盤の上に、この種類・この形 (回しただけの向き違いはよい) の、マージの相手になれる台 (Lv5 未満) があるか (Issue #287。カードの「マージできる」印)。
        /// 状態は変えない (盤を Units に合わせるだけ)。
        /// </summary>
        public static bool HasMergePartner(LineState s, LineKind kind, LineShape shape)
        {
            if (s == null) return false;
            Reconcile(s);
            foreach (var p in s.Board.Pieces)
            {
                var e = p.Equipment;
                if (e.Kind == kind && e.Shape == shape && e.Tier < LineDefs.MergeMaxTier) return true;
            }
            return false;
        }

        /// <summary>
        /// 盤の2台がマージできる組か調べ、できれば残る台 (hi) と消える台 (lo) を返す (Issue #290。画面で選んだ「この2台」用)。
        /// 条件は <see cref="TryFindMergePair"/> と同じ (同じ工程・同じ形・どちらも Lv5 未満。凍結中は不可)。状態は変えない (盤を Units に合わせるだけ)。
        /// </summary>
        public static bool TryResolveMergePair(LineState s, int pieceA, int pieceB, out string stage, out LinePiece hi, out LinePiece lo)
        {
            stage = null; hi = lo = null;
            if (s == null || pieceA == pieceB || LineSpecial.MergeBlocked(s)) return false;
            Reconcile(s);
            var a = s.Board.Find(pieceA);
            var b = s.Board.Find(pieceB);
            if (a == null || b == null) return false;
            var ea = a.Equipment; var eb = b.Equipment;
            if (ea.Kind != eb.Kind || ea.Shape != eb.Shape) return false;
            if (ea.Tier >= LineDefs.MergeMaxTier || eb.Tier >= LineDefs.MergeMaxTier) return false;
            stage = StageIdOf(s, ea.Kind);
            if (stage == null || !s.Units.ContainsKey(stage)) return false;
            // 同じ段位・同じレア度なら Id の小さいほうが残る (TryFindMergePair と同じ)
            bool aFirst = KeepsFirst(a, b) || (!KeepsFirst(b, a) && a.Id < b.Id);
            hi = aFirst ? a : b;
            lo = aFirst ? b : a;
            return true;
        }

        /// <summary>a が b より先に「残る台」になるか (段位が高い→レア度が高い。同じなら false = Id の小さいほうが残る)。</summary>
        private static bool KeepsFirst(LinePiece a, LinePiece b)
        {
            if (a.Equipment.Tier != b.Equipment.Tier) return a.Equipment.Tier > b.Equipment.Tier;
            return a.Equipment.Rarity > b.Equipment.Rarity;
        }

        /// <summary>マージのあとの盤: 消える台 (lo) を外し、残る台 (hi) の中身を新しい値にする (位置・向き・形はそのまま。同じ形どうしなので必ず置ける)。</summary>
        public static void AfterMerge(LineState s, string stage, LinePiece hi, LinePiece lo, int made)
        {
            if (s == null || hi == null || lo == null || !TryKindOf(s, stage, out var kind)) return;
            LineFacilityBoost.Handover(s, lo.Id, hi.Id); // 施設ブーストは残る台に移る (Issue #292)
            s.Board.Remove(lo.Id);
            s.Board.Replace(hi.Id, LineEquipment.FromUnit(kind, hi.Equipment.Shape, made));
            Reconcile(s);
        }

        // ---- 売る ----

        /// <summary>設備1台の売値 (Cr)。工程の基本の値段 × 段位ごとの台数 (Lv5 まで) × レアの倍率 × <see cref="LineDefs.SellRate"/>。買った値段より高くならないよう、値上がり前の基本の値段で数える。</summary>
        public static double SellValue(LineState s, LineEquipment eq)
        {
            string stage = StageIdOf(s, eq.Kind);
            var def = stage == null ? null : s.Layout.Get(stage);
            if (def == null) return 0;
            double v = def.BasePrice * LineStore.UnitsOf(Math.Min(eq.Tier, LineDefs.MergeMaxTier)) * LineUnit.RareMultiplier(eq.Rarity) * LineDefs.SellRate * LineAbilities.SellMultiplier(s); // キャラクターの能力 3
            return Math.Max(1, Math.Round(v));
        }

        /// <summary>盤の上の設備を売る (盤から外し、工程の台も減らし、売値を Cr に足す)。売れたら true。</summary>
        public static bool TrySell(LineState s, int pieceId)
        {
            if (s == null) return false;
            Reconcile(s);
            var piece = s.Board.Find(pieceId);
            if (piece == null) return false;
            string stage = StageIdOf(s, piece.Equipment.Kind);
            if (stage == null || !s.Units.TryGetValue(stage, out var list) || !list.Remove(piece.Equipment.Unit)) return false;
            s.Board.Remove(pieceId);
            s.Credits += SellValue(s, piece.Equipment);
            return true;
        }

        /// <summary>
        /// 盤の上の設備を失わせる (ブラックホールに吸われるなど。Cr も手持ちも増えない)。Units の台も減らす。
        /// 施設ブーストが対象にしていたら終わらせる。失わせた設備の工程と値を返す。盤に無ければ false (Issue #292)。
        /// </summary>
        public static bool Destroy(LineState s, int pieceId, out string stage, out int unit)
        {
            stage = null; unit = -1;
            if (s == null) return false;
            Reconcile(s);
            var piece = s.Board.Find(pieceId);
            if (piece == null) return false;
            stage = StageIdOf(s, piece.Equipment.Kind);
            if (stage == null || !s.Units.TryGetValue(stage, out var list) || !list.Remove(piece.Equipment.Unit)) { stage = null; return false; }
            unit = piece.Equipment.Unit;
            s.Board.Remove(pieceId);
            if (s.BoostPieceId == pieceId) LineFacilityBoost.Clear(s);
            return true;
        }

        /// <summary>
        /// 手持ちの設備を捨てる (払い戻しは無い。Issue #279)。ショップを開いている間も捨てられる (ショップの開閉は見ない)。
        /// なぜ: 手持ち (上限 <see cref="LineDefs.HandCap"/>) が置けない設備で埋まっても、買い物の途中で空けられるようにするため。
        /// </summary>
        public static bool TryDiscardHand(LineState s, int handIndex)
        {
            if (s == null || handIndex < 0 || handIndex >= s.Hand.Count) return false;
            s.Hand.RemoveAt(handIndex);
            return true;
        }

        /// <summary>手持ちの設備を売る。</summary>
        public static bool TrySellHand(LineState s, int handIndex)
        {
            if (s == null || handIndex < 0 || handIndex >= s.Hand.Count) return false;
            s.Credits += SellValue(s, s.Hand[handIndex]);
            s.Hand.RemoveAt(handIndex);
            return true;
        }

        /// <summary>強化のあとの盤: 強化した台 (target) の中身を新しい値に差し替え、素材の台を外す。</summary>
        public static void AfterUpgrade(LineState s, string stage, int target, IEnumerable<int> materials, int made)
        {
            if (s == null || !TryKindOf(s, stage, out var kind)) return;
            var t = FindPiece(s.Board, kind, target, 0);
            if (t != null)
            {
                s.Board.Replace(t.Id, LineEquipment.FromUnit(kind, t.Equipment.Shape, made));
                foreach (int m in materials)
                {
                    var p = FindPiece(s.Board, kind, m, t.Id);
                    if (p == null) continue;
                    LineFacilityBoost.Handover(s, p.Id, t.Id); // 施設ブーストは強化した台について行く (Issue #292)
                    s.Board.Remove(p.Id);
                }
            }
            Reconcile(s);
        }

        private static LinePiece FindPiece(LineBoard board, LineKind kind, int unit, int exceptId)
        {
            foreach (var p in board.Pieces)
                if (p.Id != exceptId && p.Equipment.Kind == kind && p.Equipment.Unit == unit) return p;
            return null;
        }

        // ---- 盤を Units に合わせる ----

        /// <summary>盤に置けていない台の数 (Units にあるのに盤に無い台。旧セーブ・試験で Units を直接書いたときだけ起きる)。</summary>
        public static int Unplaced(LineState s)
        {
            if (s == null) return 0;
            int n = 0;
            foreach (var kv in s.Units) n += kv.Value?.Count ?? 0;
            return Math.Max(0, n - s.Board.Pieces.Count);
        }

        /// <summary>
        /// 盤を LineState.Units に合わせる (何度呼んでもよい)。
        /// 値が Units に無くなった台は、同じ工程に増えた値があればその値に差し替え (形・位置はそのまま)、無ければ盤から外す。
        /// Units に増えた台は、ドミノの形で空いている一番前に置く (置けなければ盤の外のまま)。
        /// 盤の大きさ・一点集中の外周・宇宙ゴミの使えないマスも合わせる。Units と手持ちは減らさない。
        /// </summary>
        public static void Reconcile(LineState s)
        {
            if (s?.Layout == null) return;
            s.EnsureShape();
            SyncRing(s); // 置き直す前に外周を塞ぐ (Issue #291。盤の大きさは拡張を買ったときなど SyncSize が変える)
            var board = s.Board;
            // 今の工場に無い種類の台は外す
            foreach (var p in new List<LinePiece>(board.Pieces))
                if (StageIdOf(s, p.Equipment.Kind) == null) board.Remove(p.Id);
            foreach (var def in s.Layout.Stages)
            {
                var pool = new List<int>(s.Units[def.Id]);
                var stale = new List<LinePiece>();
                foreach (var p in board.Pieces)
                {
                    if (p.Equipment.Kind != def.Kind) continue;
                    int at = pool.IndexOf(p.Equipment.Unit);
                    if (at >= 0) pool.RemoveAt(at); else stale.Add(p);
                }
                if (stale.Count == 0 && pool.Count == 0) continue;
                pool.Sort((a, b) => b.CompareTo(a));
                foreach (var p in stale)
                {
                    if (pool.Count > 0) { board.Replace(p.Id, LineEquipment.FromUnit(def.Kind, p.Equipment.Shape, pool[0])); pool.RemoveAt(0); }
                    else board.Remove(p.Id);
                }
                foreach (int u in pool)
                {
                    // 盤に無かった台 (最初の台・旧セーブ・Units を直接書いた試験) の形はドミノ (仮)。どれも同じ形なのでマージできる
                    var shape = s.ShapeOverride ?? LineShape.Domino;
                    if (LineAdjacency.FirstPlacementFor(s, shape, def.Kind, out var at)) board.Place(LineEquipment.FromUnit(def.Kind, shape, u), at.X, at.Y, at.Rotation);
                }
            }
            SyncDebris(s);
        }

        /// <summary>
        /// 同じ工程の設備どうしで、辺で接している組 (番号の小さい方が a)。どちらも稼働しているものだけ (Issue #343。盤の絵で、辺をまたぐ配管の橋をかける所)。
        /// 工程をまたぐ組は <see cref="LineAdjacencyMap.Links"/> にある。
        /// </summary>
        public static List<(int a, int b)> SameStageLinks(LineState s)
        {
            var list = new List<(int a, int b)>();
            if (s == null) return list;
            var pieces = s.Board.Pieces;
            for (int i = 0; i < pieces.Count; i++)
                for (int j = i + 1; j < pieces.Count; j++)
                {
                    var p = pieces[i];
                    var q = pieces[j];
                    if (p.Equipment.Kind != q.Equipment.Kind || !LineAdjacency.IsActive(s, p) || !LineAdjacency.IsActive(s, q)) continue;
                    if (LineAdjacency.Touches(p, q)) list.Add(p.Id < q.Id ? (p.Id, q.Id) : (q.Id, p.Id));
                }
            return list;
        }

        /// <summary>宇宙ゴミの数だけ、空きのマスを使えなくする (盤の後ろ → 前の順。ゴミが減ればその逆に戻す)。空きが足りなければあるだけ。</summary>
        public static void SyncDebris(LineState s)
        {
            if (s == null) return;
            var board = s.Board;
            int want = LineSpecial.DebrisLeft(s), have = board.BlockedCount(DebrisTag);
            if (have < want)
            {
                for (int i = board.CellTotal - 1; i >= 0 && have < want; i--)
                    if (board.Block(i % board.Cols, i / board.Cols, DebrisTag)) have++;
            }
            else if (have > want)
            {
                var cells = board.BlockedCells(DebrisTag);
                for (int i = cells.Count - 1; i >= 0 && have > want; i--)
                    if (board.Unblock(cells[i].X, cells[i].Y)) have--;
            }
        }
    }

    /// <summary>機械の絵のマスの役目 (Issue #343)。本体 = 形の中心に一番近い 1 マス / 端 = となりの設備マスが 1 つ / つなぎ = 2 つ以上。</summary>
    public enum LineMachinePart { Hero, End, Link }

    /// <summary>機械の絵の配管 1 本: 形の中で辺を接している 2 マス。From が本体から遠い側 (材料が From → To の向きに流れる)。</summary>
    public readonly struct LineMachineConduit
    {
        public readonly LineCell From, To;
        public LineMachineConduit(LineCell from, LineCell to) { From = from; To = to; }
    }

    /// <summary>
    /// 設備の見た目の配置 (Issue #343。デザインのモック Tools/design-mock-puzzle-board の「形に合わせて広げる」原則):
    /// 1 台の機械を「本体＋部品＋配管」に分けて、占めるマスに並べる。どの形・どの工程でも同じ決まりで 40 通りが描ける。
    /// Unity 側 (LineGame.BoardView.cs) はこの結果のとおりに絵を置くだけで、どのマスに何を置くかの判断は Core に持つ (テストできるように)。
    /// 本体のマスは、盤の絵が Lv の札・工程の絵を置くマスと同じ決め方 (重心に一番近いマス。同点なら上・左) なので、札の位置は回しても変わらない。
    /// </summary>
    public sealed class LineMachineLayout
    {
        /// <summary>占めるマスの並び (y, x の順)。</summary>
        public IReadOnlyList<LineCell> Cells { get; }
        /// <summary>本体のマス。</summary>
        public LineCell Hero { get; }
        /// <summary>となり合うマスの組 (形の中の接する辺ぜんぶ)。</summary>
        public IReadOnlyList<LineMachineConduit> Conduits { get; }
        private readonly Dictionary<LineCell, LineMachinePart> _parts = new Dictionary<LineCell, LineMachinePart>();

        private LineMachineLayout(IReadOnlyList<LineCell> cells, LineCell hero, IReadOnlyList<LineMachineConduit> conduits)
        {
            Cells = cells;
            Hero = hero;
            Conduits = conduits;
        }

        public LineMachinePart PartAt(LineCell c) => _parts.TryGetValue(c, out var p) ? p : LineMachinePart.End;

        /// <summary>形のマス (盤の座標でも形の座標でもよい。つながった 1 つの形) から配置を決める。マスが無いときは null。</summary>
        public static LineMachineLayout Build(IEnumerable<LineCell> cells)
        {
            var list = new List<LineCell>(cells);
            if (list.Count == 0) return null;
            list.Sort();
            double cx = 0, cy = 0;
            foreach (var c in list) { cx += c.X; cy += c.Y; }
            cx /= list.Count; cy /= list.Count;
            LineCell hero = list[0];
            double best = double.MaxValue;
            foreach (var c in list)
            {
                double d = (c.X - cx) * (c.X - cx) + (c.Y - cy) * (c.Y - cy);
                if (d < best - 1e-4) { best = d; hero = c; } // 同点は先に見た (上・左) マスのまま
            }
            var set = new HashSet<LineCell>(list);
            // 本体からの歩数 (材料は遠い方から近い方へ流れる)
            var dist = new Dictionary<LineCell, int> { { hero, 0 } };
            var queue = new Queue<LineCell>();
            queue.Enqueue(hero);
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                foreach (var n in Neighbors(c))
                    if (set.Contains(n) && !dist.ContainsKey(n)) { dist[n] = dist[c] + 1; queue.Enqueue(n); }
            }
            var conduits = new List<LineMachineConduit>();
            foreach (var c in list)
            {
                foreach (var n in new[] { new LineCell(c.X + 1, c.Y), new LineCell(c.X, c.Y + 1) }) // 右と下だけ (辺を 1 回ずつ)
                {
                    if (!set.Contains(n)) continue;
                    int dc = dist.TryGetValue(c, out var a) ? a : 0, dn = dist.TryGetValue(n, out var b) ? b : 0;
                    conduits.Add(dc >= dn ? new LineMachineConduit(c, n) : new LineMachineConduit(n, c));
                }
            }
            var layout = new LineMachineLayout(list, hero, conduits);
            foreach (var c in list)
            {
                int deg = 0;
                foreach (var n in Neighbors(c)) if (set.Contains(n)) deg++;
                layout._parts[c] = c.Equals(hero) ? LineMachinePart.Hero : deg >= 2 ? LineMachinePart.Link : LineMachinePart.End;
            }
            return layout;
        }

        /// <summary>2台の接している辺のマスの組 (最初に見つかった 1 辺。a が第 1 引数側)。接していなければ false。辺をまたぐ橋の位置と向きに使う。</summary>
        public static bool EdgeBetween(IEnumerable<LineCell> first, IEnumerable<LineCell> second, out LineCell a, out LineCell b)
        {
            var other = new List<LineCell>(second);
            foreach (var ca in first)
                foreach (var cb in other)
                    if (Math.Abs(ca.X - cb.X) + Math.Abs(ca.Y - cb.Y) == 1) { a = ca; b = cb; return true; }
            a = b = default;
            return false;
        }

        private static IEnumerable<LineCell> Neighbors(LineCell c)
        {
            yield return new LineCell(c.X + 1, c.Y);
            yield return new LineCell(c.X - 1, c.Y);
            yield return new LineCell(c.X, c.Y + 1);
            yield return new LineCell(c.X, c.Y - 1);
        }
    }
}

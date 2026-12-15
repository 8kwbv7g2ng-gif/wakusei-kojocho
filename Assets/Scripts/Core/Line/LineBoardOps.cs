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

        // ---- 形・設備の決め方 (乱数の状態はセーブしない。持っている値から決まる) ----

        /// <summary>種 (ラン・惑星・番号) から形を1つ選ぶ (重みつき。LineShapes.Pick)。同じ値なら同じ形。</summary>
        public static LineShape ShapeFor(LineState s, int a, int b = 0)
        {
            unchecked
            {
                int h = 40503;
                h = h * 31 + (s?.RunSeed ?? 0);
                h = h * 31 + (s?.Planet ?? 0);
                h = h * 31 + a;
                h = h * 31 + b;
                h ^= h >> 15; h *= 0x2c1b3c6d; h ^= h >> 12; h *= 0x297a2d39; h ^= h >> 15;
                return LineShapes.Pick((h & 0x7fffffff) / (double)0x80000000);
            }
        }

        /// <summary>直接購入・照合用の購入で届く形: 工程ごとに買った台数で決まる (次に買う1台)。</summary>
        public static LineShape NextBuyShape(LineState s, string stage)
            => ShapeFor(s, s != null && s.Bought.TryGetValue(stage ?? "", out var b) ? b : 0, StageSalt(stage));

        /// <summary>ショップの i 枚目のカードの形 (ショップの回数・入れ替えの回数・カードの番号で決まる。セーブしなくても開き直して同じ)。</summary>
        public static LineShape OfferShape(LineState s, int index)
            => ShapeFor(s, (s?.ShopVisits ?? 0) * 1009 + (s?.Rerolls ?? 0) * 31 + 7, index);

        public static LineShape OfferShape(LineState s, LineOffer o)
        {
            int i = s?.Offers.IndexOf(o) ?? -1;
            return OfferShape(s, Math.Max(0, i));
        }

        /// <summary>特殊イベントの店 (レア設備ショップ) の品の形。</summary>
        public static LineShape GoodShape(LineState s, string goodId) => ShapeFor(s, StageSalt(goodId), 4099);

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
        public static bool HandHasRoom(LineState s) => s != null && s.Hand.Count < LineDefs.HandCap;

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

        /// <summary>
        /// 設備をもらう (イベントの宝箱・熟練工など。買い物ではない): 盤に置ける場所があれば置き、無ければ手持ちに入れる
        /// (もらったものは手持ちが満杯でも入れる。無くさない)。盤に置けたら true。
        /// </summary>
        public static bool Grant(LineState s, string stage, LineShape shape, int unit)
        {
            if (s == null || !TryKindOf(s, stage, out var kind)) return false;
            Reconcile(s);
            var eq = LineEquipment.FromUnit(kind, shape, unit);
            s.BestTier = Math.Max(s.BestTier, eq.Tier);
            if (s.Board.FirstPlacement(shape, out var at))
            {
                PlaceOnBoard(s, stage, eq, at);
                return true;
            }
            s.Hand.Add(eq);
            return false;
        }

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

        /// <summary>手持ちの i 番目を、置ける一番前の場所へ置く (ゴーストの一番目)。置ける場所が無ければ false。</summary>
        public static bool TryAutoPlaceFromHand(LineState s, int handIndex)
        {
            if (s == null || handIndex < 0 || handIndex >= s.Hand.Count) return false;
            Reconcile(s);
            return s.Board.FirstPlacement(s.Hand[handIndex].Shape, out var at) && TryPlaceFromHand(s, handIndex, at.X, at.Y, at.Rotation);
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
            if (s == null) return false;
            Reconcile(s);
            return s.Board.Rotate(pieceId, steps);
        }

        /// <summary>動かす + 回す (ドラッグして置き直す)。</summary>
        public static bool TryReposition(LineState s, int pieceId, int x, int y, int rotation)
        {
            if (s == null) return false;
            Reconcile(s);
            return s.Board.Reposition(pieceId, x, y, rotation);
        }

        /// <summary>外せるか: 盤にあって、手持ちに空きがある (外した設備は手持ちに戻る。売らない)。</summary>
        public static bool CanRemove(LineState s, int pieceId) => s != null && HandHasRoom(s) && s.Board.Find(pieceId) != null;

        /// <summary>
        /// 設備を盤から外して手持ちに戻す (売却はしない。仮。2026-12-16 時点の未定: 売る値段・手持ちが満杯のときの扱い)。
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
        /// マージのあとの盤: 2台 (hi と lo。ともに Units の値) を外し、できた 1 台を「高いほうの台」の位置・向き・形に置く
        /// (仮。マージ後の位置と向きは #283 で決める)。高いほうの台の形がそのまま入るので、必ず置ける。
        /// LineShop.TryMerge が Units を変えたあとに呼ぶ。盤にその台が無ければ <see cref="Reconcile"/> に任せる。
        /// </summary>
        public static void AfterMerge(LineState s, string stage, int hi, int lo, int made)
        {
            if (s == null || !TryKindOf(s, stage, out var kind)) return;
            var a = FindPiece(s.Board, kind, hi, 0);
            var b = a == null ? null : FindPiece(s.Board, kind, lo, a.Id);
            if (a != null && b != null)
            {
                var shape = a.Equipment.Shape;
                int x = a.X, y = a.Y, rot = a.Rotation;
                s.Board.Remove(a.Id);
                s.Board.Remove(b.Id);
                s.Board.Place(LineEquipment.FromUnit(kind, shape, made), x, y, rot);
            }
            Reconcile(s);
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
                    if (p != null) s.Board.Remove(p.Id);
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
        /// Units に増えた台は、自動で決めた形 (<see cref="ShapeFor"/>) を空いている一番前に置く (置けなければ盤の外のまま)。
        /// 宇宙ゴミの使えないマスも合わせる。Units と手持ちは減らさない。
        /// </summary>
        public static void Reconcile(LineState s)
        {
            if (s?.Layout == null) return;
            s.EnsureShape();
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
                    var shape = ShapeFor(s, board.NextId, (int)def.Kind);
                    if (board.FirstPlacement(shape, out var at)) board.Place(LineEquipment.FromUnit(def.Kind, shape, u), at.X, at.Y, at.Rotation);
                }
            }
            SyncDebris(s);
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
}

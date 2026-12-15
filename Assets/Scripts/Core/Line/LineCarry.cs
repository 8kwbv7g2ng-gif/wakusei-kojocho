using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 次の惑星へ持っていく工場 (設備・買った台数・惑星のスキルツリー・在庫・クレジット・消費アイテム)。
    /// 脱出したときの工場をそのまま次の惑星に置き、着いたときの形として覚えておく
    /// (酸素切れのやり直しは、この形に戻す)。
    /// 次の工場に無い工程・物・ノードも捨てずに持つ (くり返しで同じ工場に戻ったときに使う)。
    /// 次の工場で新しく出てくる工程は、いつもどおり段位1を1台から。
    /// 値を変えたら Tools/line_sim.py の State.carry_from も合わせる。
    /// </summary>
    public sealed class LineCarry
    {
        public Dictionary<string, List<int>> Units = new Dictionary<string, List<int>>();
        public Dictionary<string, int> Bought = new Dictionary<string, int>();
        public Dictionary<string, int> Tree = new Dictionary<string, int>();
        public Dictionary<string, double> Buffer = new Dictionary<string, double>();
        /// <summary>持っている消費アイテム (Issue #81)。</summary>
        public Dictionary<string, int> Items = new Dictionary<string, int>();
        public double Credits;
        /// <summary>盤 (設備の位置と向き。Issue #280)。セーブから戻した持ち越し (版7の Landing) には無い (null) ので、置き直す。</summary>
        public LineBoard Board;
        /// <summary>手持ち (置き待ちの設備。盤に置かないまま次の惑星へ持っていく)。</summary>
        public List<LineEquipment> Hand = new List<LineEquipment>();

        /// <summary>今の工場を写す (元の状態は変えない)。</summary>
        public static LineCarry From(LineState s)
        {
            var c = new LineCarry();
            if (s == null) return c;
            c.Credits = s.Credits;
            c.Board = s.Board?.Clone();
            if (s.Hand != null) c.Hand.AddRange(s.Hand);
            foreach (var kv in s.Units) if (kv.Value != null && kv.Value.Count > 0) c.Units[kv.Key] = new List<int>(kv.Value);
            foreach (var kv in s.Bought) if (kv.Value > 0) c.Bought[kv.Key] = kv.Value;
            foreach (var kv in s.Tree) if (kv.Value > 0) c.Tree[kv.Key] = kv.Value;
            foreach (var kv in s.Buffer) if (kv.Value > 0) c.Buffer[kv.Key] = kv.Value;
            foreach (var kv in s.Items) if (kv.Value > 0) c.Items[kv.Key] = kv.Value;
            return c;
        }

        /// <summary>新しいゲーム (NewGame) の工場に置く。持っている工程は持っている設備に置き換え、無い工程は段位1を1台のまま。</summary>
        public void ApplyTo(LineState n)
        {
            if (n == null) return;
            foreach (var kv in Units)
            {
                var list = new List<int>(kv.Value);
                LineUnit.SortDesc(list);
                n.Units[kv.Key] = list;
                foreach (int u in list) n.BestTier = Math.Max(n.BestTier, LineUnit.Tier(u));
            }
            foreach (var kv in Bought) n.Bought[kv.Key] = kv.Value;
            // 着いたときの値段をどの工程も同じ段にそろえる (Issue #226。変更前: 前の惑星の買った台数をそのまま持ち越した)
            foreach (var def in n.Layout.Stages) n.Bought[def.Id] = LineDefs.StartBoughtPerPlanet * Math.Max(0, n.Planet);
            foreach (var kv in Tree) n.Tree[kv.Key] = kv.Value;
            foreach (var kv in Buffer) n.Buffer[kv.Key] = kv.Value;
            n.Items.Clear();
            foreach (var kv in Items) n.Items[kv.Key] = kv.Value;
            n.Credits = Credits;
            n.EnsureShape();
            // 盤と手持ちもそのまま持っていく (置き直さない)。盤が無い持ち越しは Units から自動で置く
            if (Board != null) n.Board = Board.Clone();
            n.Hand.Clear();
            n.Hand.AddRange(Hand);
            LineBoardOps.Reconcile(n);
        }
    }
}

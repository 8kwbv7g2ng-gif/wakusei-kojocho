using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>スキルツリー画面 (Issue #53) でのノードの見え方。</summary>
    public enum LineTreeLook
    {
        /// <summary>買える (オレンジの枠と光)。</summary>
        CanBuy,
        /// <summary>お金が足りない (ティールの細線、「あと○ Cr」)。</summary>
        NeedMoney,
        /// <summary>前提が足りない (暗く、鍵)。</summary>
        Locked,
        /// <summary>買い切り (ティールの塗りとチェック)。</summary>
        Maxed,
    }

    /// <summary>効き目の表の1行 (「精錬の処理量 +25% → +50%」)。After が空なら今の値だけ (買い切り)。</summary>
    public sealed class LineTreeEffectRow
    {
        public string Label;
        public string Now;
        public string After;
        public string Unit = "";
    }

    /// <summary>スキルツリー画面に出す数字の決め方。画面は並べるだけにし、式はここに置いてテストする。</summary>
    public static class LineTreeScreen
    {
        public static LineTreeLook Look(LineState s, LineTreeNode n)
        {
            var st = LineTree.StateOf(s, n);
            if (st == LineTreeNodeState.Maxed) return LineTreeLook.Maxed;
            if (st == LineTreeNodeState.Locked) return LineTreeLook.Locked;
            return s.Credits >= LineTree.NextCost(s, n) - 1e-9 ? LineTreeLook.CanBuy : LineTreeLook.NeedMoney;
        }

        /// <summary>路線の説明 (見出しの右の小さな文字)。</summary>
        public static string GroupNote(LineTreeGroup g) => g switch
        {
            LineTreeGroup.Speed => $"各工程の処理量 +{LineTree.SpeedPerLevel * 100:0}% ずつ",
            LineTreeGroup.Logistics => "置き場と売値",
            _ => "設備の調達とマージ",
        };

        /// <summary>路線ごとの、買った段の合計と全段の合計 (左の列の「6/15段」)。</summary>
        public static (int bought, int total) GroupProgress(LineState s, LineTreeGroup g)
        {
            int b = 0, t = 0;
            foreach (var n in LineTree.Nodes(s))
            {
                if (n.Group != g) continue;
                b += Math.Min(n.MaxLevel, LineTree.Level(s, n.Id));
                t += n.MaxLevel;
            }
            return (b, t);
        }

        /// <summary>路線の並び (ノードがある路線だけ、表の順)。</summary>
        public static List<LineTreeGroup> Groups(LineState s)
        {
            var list = new List<LineTreeGroup>();
            foreach (var n in LineTree.Nodes(s)) if (!list.Contains(n.Group)) list.Add(n.Group);
            return list;
        }

        /// <summary>この工程を速くするスキルが効く工程 (表の順)。</summary>
        public static List<LineStageDef> StagesOf(LineState s, string node)
        {
            var list = new List<LineStageDef>();
            foreach (var def in s.Layout.Stages) if (def.SpeedNode == node) list.Add(def);
            return list;
        }

        /// <summary>
        /// 効き目の表: 1行目は割合 (今 → 購入後)、2行目は今の工場の実際の数字 (無いスキルもある)。
        /// 買い切りのノードは今の値だけ。
        /// </summary>
        public static List<LineTreeEffectRow> Effect(LineState s, LineTreeNode n)
        {
            int lv = LineTree.Level(s, n.Id);
            bool maxed = lv >= n.MaxLevel;
            var after = s.Clone();
            if (!maxed) after.Tree[n.Id] = lv + 1;
            string A(string v) => maxed ? "" : v;
            string Cap(double v) => v >= LineTree.NoBufferCap ? "上限なし" : LineNumbers.Format(v);
            var rows = new List<LineTreeEffectRow>();
            switch (n.Id)
            {
                case LineTree.BufferNode:
                    rows.Add(new LineTreeEffectRow { Label = "置き場の上限", Now = Cap(LineTree.BufferCap(s)), After = A(Cap(LineTree.BufferCap(after))), Unit = LineProtocols.UnlimitedBuffer(s) ? "" : "個" });
                    break;
                case LineTree.SaleNode:
                    rows.Add(new LineTreeEffectRow { Label = "売値", Now = Pct(LineTree.SaleMultiplier(s) - 1), After = A(Pct(LineTree.SaleMultiplier(after) - 1)) });
                    rows.Add(new LineTreeEffectRow { Label = $"{s.Layout.ItemName(s.Layout.Product)}1個", Now = $"{LineNumbers.Format(LineSim.SalePrice(s))}", After = A($"{LineNumbers.Format(LineSim.SalePrice(after))}"), Unit = "Cr" });
                    break;
                case LineTree.DiscountNode:
                {
                    rows.Add(new LineTreeEffectRow { Label = "設備の値段", Now = Pct(LineTree.PriceMultiplier(s) - 1), After = A(Pct(LineTree.PriceMultiplier(after) - 1)) });
                    string bn = LineAnalysis.Bottleneck(s);
                    rows.Add(new LineTreeEffectRow { Label = $"次の{s.Layout.Get(bn).Name}の設備", Now = $"{LineNumbers.Format(LineShop.Price(s, bn))}", After = A($"{LineNumbers.Format(LineShop.Price(after, bn))}"), Unit = "Cr" });
                    break;
                }
                case LineTree.MergeTechNode:
                {
                    rows.Add(new LineTreeEffectRow { Label = "マージの倍率", Now = $"x{LineTree.MergeMultiplier(s):0.##}", After = A($"x{LineTree.MergeMultiplier(after):0.##}") });
                    string bn = LineAnalysis.Bottleneck(s);
                    rows.Add(new LineTreeEffectRow { Label = $"いまの{s.Layout.Get(bn).Name}", Now = PerMin(s, bn), After = A(PerMin(after, bn)), Unit = "/分" });
                    break;
                }
                case LineTree.ExtraSlotNode:
                {
                    // 台数の上限は無くなり、「増設」は盤の行か列を足す (Issue #291)
                    var (nc, nr) = LineBoardOps.SizeFor(LineBoardOps.ExpansionCount(s));
                    var (ac, ar) = LineBoardOps.SizeFor(LineBoardOps.ExpansionCount(after));
                    rows.Add(new LineTreeEffectRow { Label = "盤の広さ", Now = $"{nc}×{nr}", After = A($"{ac}×{ar}"), Unit = "マス" });
                    break;
                }
                default:
                {
                    var stages = StagesOf(s, n.Id);
                    string what = n.Name.EndsWith("の増速", StringComparison.Ordinal) ? n.Name.Substring(0, n.Name.Length - 3) : n.Name;
                    rows.Add(new LineTreeEffectRow { Label = $"{what}の処理量", Now = Pct(LineTree.SpeedPerLevel * lv), After = A(Pct(LineTree.SpeedPerLevel * (lv + 1))) });
                    if (stages.Count > 0)
                    {
                        var st = stages[0];
                        string label = stages.Count > 1 ? $"いまの{st.Name}ほか" : $"いまの{st.Name}";
                        rows.Add(new LineTreeEffectRow { Label = label, Now = PerMin(s, st.Id), After = A(PerMin(after, st.Id)), Unit = "/分" });
                    }
                    break;
                }
            }
            return rows;
        }

        private static string Pct(double v)
        {
            int p = (int)Math.Round(v * 100);
            return p > 0 ? $"+{p}%" : p < 0 ? $"−{-p}%" : "±0%";
        }

        private static string PerMin(LineState s, string stage)
        {
            var def = s.Layout.Get(stage);
            double v = LineSim.Capacity(s, stage) * 60 * (def?.OutputCount ?? 1);
            return LineNumbers.Format(v);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>工場の表の1行 = 工程1つ (データ)。工程の Id は文字列 (セーブにもこの名前で残る)。</summary>
    public sealed class LineStageDef
    {
        public string Id;
        public string Name;
        /// <summary>この工程が作る物の Id。出荷の工程は null (出荷品を売ってクレジットにし、船の完成度に足す)。</summary>
        public string Output;
        /// <summary>1回 (1サイクル) に作る個数 (導線のように1回で3本できる物もある)。</summary>
        public double OutputCount = 1;
        /// <summary>1回に使う物と個数。掘る工程は空。</summary>
        public IReadOnlyList<(string item, double count)> Inputs = Array.Empty<(string, double)>();
        /// <summary>段位1の設備1台の速さ (サイクル/秒)。</summary>
        public double BaseRate;
        /// <summary>1台目の値段 (Cr)。買うたびに LineDefs.PriceGrowth 倍。</summary>
        public double BasePrice;
        /// <summary>この工程を速くするスキル (LineLayout.SpeedGroups の NodeId)。</summary>
        public string SpeedNode;

        // ---- 表から自動で求める (LineLayout.Create) ----

        /// <summary>出荷品1個を作って出荷するのに、この工程が回る回数 (どこが一番遅いかの比較に使う)。</summary>
        public double CyclesPerProduct { get; internal set; }
        /// <summary>画面の列 (左から 0)。掘る工程が 0、ほかは材料を作る工程の一番右の列 + 1。</summary>
        public int Column { get; internal set; }
        /// <summary>同じ列の中の段 (上から 0) と、その列の段の数。</summary>
        public int Lane { get; internal set; }
        public int LaneCount { get; internal set; }
        public bool IsShip => Output == null;
        public bool IsRaw => Inputs.Count == 0;
    }

    /// <summary>工程を速くするスキル1つ (惑星の工場ごとに、表から並べる)。</summary>
    public sealed class LineSpeedGroup
    {
        public string NodeId;
        public string Name;
        /// <summary>効き目の説明に使う「何の工程か」(例「鉄板とパイプの工程」)。</summary>
        public string What;
    }

    /// <summary>
    /// 惑星1つの工場の表。工程の並び・レシピ・速さ・値段・出荷品・船の目標 (Cr)をここに書けば、
    /// 置き場・「出荷品1個あたりに回る回数」・画面の列と段・速さのスキルは表から自動で決まる。
    /// 作るときに表を確かめ、おかしければ例外 (どこがおかしいかの説明つき) を投げる。
    /// </summary>
    public sealed class LineLayout
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        /// <summary>出荷品の Id と1個の売値 (Cr)。</summary>
        public string Product { get; private set; }
        public double ProductPrice { get; private set; }
        /// <summary>船の目標 (Cr)。その惑星で出荷して稼ぐ額で、完成度ゲージの分母。</summary>
        public double ShipRequirement { get; private set; }
        /// <summary>
        /// 2周目の船の目標 (Cr。Issue #179)。3周目からは1周ごとに <see cref="LineFrontier.LapGrowth"/> 倍。
        /// 工場ごとに持つのは、1周目の目標の差 (プロメテウスとエリュシオンで約80倍) が大きく、同じ倍率では2周目の惑星ごとの重さがそろわないから。
        /// 指定しなければ1周目と同じ。
        /// </summary>
        public double ShipRequirementLap2 { get; private set; }
        public IReadOnlyList<LineStageDef> Stages { get; private set; }
        public LineStageDef ShipStage { get; private set; }
        /// <summary>工程の間に置き場がある物 (工程の表の順)。</summary>
        public IReadOnlyList<string> BufferItems { get; private set; }
        public IReadOnlyList<LineSpeedGroup> SpeedGroups { get; private set; }
        /// <summary>画面の列の数。</summary>
        public int Columns { get; private set; }

        private Dictionary<string, LineStageDef> _byId;
        private Dictionary<string, string> _itemNames;
        private IReadOnlyList<LineTreeNode> _treeNodes;

        public LineStageDef Get(string stageId) => stageId != null && _byId.TryGetValue(stageId, out var d) ? d : null;
        public bool HasStage(string stageId) => stageId != null && _byId.ContainsKey(stageId);

        /// <summary>物の名前。表に名前が無ければ、資源カタログ (旧核と共通) の名前、それも無ければ Id のまま。</summary>
        public string ItemName(string item)
        {
            if (item == null) return "";
            if (_itemNames.TryGetValue(item, out var n)) return n;
            if (Enum.TryParse<ResourceId>(item, out var r) && ResourceCatalog.All.TryGetValue(r, out var def)) return def.Name;
            return item;
        }

        /// <summary>この工場のスキルツリーのノード (速さのスキルは表から。一度作ったら使い回す)。</summary>
        public IReadOnlyList<LineTreeNode> TreeNodes => _treeNodes ??= LineTree.BuildNodes(this);

        /// <summary>2周目の船の目標を決める (表の後ろに付ける)。0 以下なら1周目と同じ。</summary>
        public LineLayout WithLap2(double shipRequirementLap2)
        {
            ShipRequirementLap2 = shipRequirementLap2 > 0 ? shipRequirementLap2 : ShipRequirement;
            return this;
        }

        /// <summary>表から工場を作る。表がおかしければ ArgumentException (説明つき)。</summary>
        public static LineLayout Create(string id, string name, string product, double productPrice, double shipRequirement,
            IReadOnlyList<LineStageDef> stages, IReadOnlyList<LineSpeedGroup> speedGroups,
            IReadOnlyDictionary<string, string> itemNames = null)
        {
            var errors = Check(product, productPrice, shipRequirement, stages, speedGroups);
            if (errors.Count > 0)
                throw new ArgumentException($"工場の表「{name}」がおかしい: " + string.Join(" / ", errors));
            var l = new LineLayout
            {
                Id = id, Name = name, Product = product, ProductPrice = productPrice, ShipRequirement = shipRequirement, ShipRequirementLap2 = shipRequirement,
                Stages = stages.ToList(), SpeedGroups = speedGroups.ToList(),
                _byId = stages.ToDictionary(s => s.Id),
                _itemNames = itemNames == null ? new Dictionary<string, string>() : new Dictionary<string, string>(itemNames.ToDictionary(k => k.Key, k => k.Value)),
            };
            l.ShipStage = stages.First(s => s.IsShip);
            l.BufferItems = stages.Where(s => !s.IsShip).Select(s => s.Output).ToList();
            l.Derive();
            return l;
        }

        /// <summary>表の確かめ。問題の説明の一覧 (無ければ空)。</summary>
        public static List<string> Check(string product, double productPrice, double shipRequirement,
            IReadOnlyList<LineStageDef> stages, IReadOnlyList<LineSpeedGroup> speedGroups)
        {
            var e = new List<string>();
            if (stages == null || stages.Count == 0) { e.Add("工程が無い"); return e; }
            if (string.IsNullOrEmpty(product)) e.Add("出荷品が無い");
            if (!(productPrice > 0)) e.Add("出荷品の売値が 0 以下");
            if (!(shipRequirement > 0)) e.Add("船の目標が 0 以下");
            var ids = new HashSet<string>();
            var producer = new Dictionary<string, LineStageDef>();
            foreach (var s in stages)
            {
                if (s == null || string.IsNullOrEmpty(s.Id)) { e.Add("Id の無い工程がある"); continue; }
                if (!ids.Add(s.Id)) e.Add($"工程 {s.Id} が2つある");
                if (!(s.BaseRate > 0)) e.Add($"工程 {s.Id} の速さが 0 以下");
                if (!(s.BasePrice > 0)) e.Add($"工程 {s.Id} の値段が 0 以下");
                if (!(s.OutputCount > 0)) e.Add($"工程 {s.Id} の1回に作る個数が 0 以下");
                foreach (var (item, count) in s.Inputs)
                    if (string.IsNullOrEmpty(item) || !(count > 0)) e.Add($"工程 {s.Id} の材料の書き方がおかしい");
                if (s.Output != null)
                {
                    if (producer.ContainsKey(s.Output)) e.Add($"{s.Output} を作る工程が2つある ({producer[s.Output].Id} と {s.Id})");
                    else producer[s.Output] = s;
                }
            }
            var ships = stages.Where(s => s != null && s.IsShip).ToList();
            if (ships.Count != 1) e.Add($"出荷の工程 (作る物が無い工程) は1つだけ (いま {ships.Count})");
            else if (ships[0].Inputs.Count != 1 || ships[0].Inputs[0].item != product)
                e.Add($"出荷の工程は出荷品 {product} だけを使う");
            foreach (var s in stages)
                if (s != null)
                    foreach (var (item, _) in s.Inputs)
                        if (item != null && !producer.ContainsKey(item)) e.Add($"工程 {s.Id} の材料 {item} を作る工程が無い");
            var groups = new HashSet<string>();
            if (speedGroups != null)
                foreach (var g in speedGroups)
                    if (g == null || string.IsNullOrEmpty(g.NodeId) || !groups.Add(g.NodeId)) e.Add("速さのスキルの Id が空か重なっている");
            foreach (var s in stages)
                if (s != null && !groups.Contains(s.SpeedNode ?? "")) e.Add($"工程 {s.Id} の速さのスキル {s.SpeedNode} が一覧に無い");
            if (e.Count > 0) return e;

            // 輪になっていないか (材料をたどって自分に戻らない) と、全工程が出荷品につながっているか
            var order = TopoOrder(stages, producer, e);
            if (order == null) return e;
            var need = NeedPerProduct(stages, producer, order, product);
            foreach (var s in stages)
                if (!(need.cycles.TryGetValue(s.Id, out var c) && c > 0))
                    e.Add($"工程 {s.Id} は出荷品に使われていない (作った物の行き先が無い)");
            return e;
        }

        /// <summary>上流から下流の順 (材料を作る工程が先)。輪があれば null。</summary>
        private static List<LineStageDef> TopoOrder(IReadOnlyList<LineStageDef> stages, Dictionary<string, LineStageDef> producer, List<string> errors)
        {
            var order = new List<LineStageDef>();
            var state = new Dictionary<string, int>(); // 1 = たどり中, 2 = 済み
            bool ok = true;
            void Visit(LineStageDef s)
            {
                if (!ok) return;
                state.TryGetValue(s.Id, out int st);
                if (st == 2) return;
                if (st == 1) { ok = false; errors.Add($"工程 {s.Id} の材料をたどると自分に戻る (輪になっている)"); return; }
                state[s.Id] = 1;
                foreach (var (item, _) in s.Inputs) Visit(producer[item]);
                state[s.Id] = 2;
                order.Add(s);
            }
            foreach (var s in stages) Visit(s);
            return ok ? order : null;
        }

        /// <summary>出荷品1個あたりの、工程ごとの回る回数と物ごとの要る数 (下流から上流へたどる)。</summary>
        private static (Dictionary<string, double> cycles, Dictionary<string, double> items) NeedPerProduct(
            IReadOnlyList<LineStageDef> stages, Dictionary<string, LineStageDef> producer, List<LineStageDef> order, string product)
        {
            var cycles = new Dictionary<string, double>();
            var items = new Dictionary<string, double>();
            for (int i = order.Count - 1; i >= 0; i--)
            {
                var s = order[i];
                double c;
                if (s.IsShip) c = 1.0 / s.Inputs[0].count; // 出荷品1個を出荷するのに回る回数
                else c = (items.TryGetValue(s.Output, out var n) ? n : 0) / s.OutputCount;
                cycles[s.Id] = c;
                foreach (var (item, count) in s.Inputs)
                    items[item] = (items.TryGetValue(item, out var m) ? m : 0) + count * c;
            }
            return (cycles, items);
        }

        private void Derive()
        {
            var producer = Stages.Where(s => !s.IsShip).ToDictionary(s => s.Output);
            var order = TopoOrder(Stages, producer, new List<string>());
            var need = NeedPerProduct(Stages, producer, order, Product);
            foreach (var s in Stages) s.CyclesPerProduct = need.cycles[s.Id];
            // 列: 掘る工程が 0、ほかは材料を作る工程の一番右の列 + 1 (上流から順に決まる)
            foreach (var s in order)
                s.Column = s.IsRaw ? 0 : s.Inputs.Max(x => producer[x.item].Column) + 1;
            Columns = Stages.Max(s => s.Column) + 1;
            foreach (var col in Stages.GroupBy(s => s.Column))
            {
                int lane = 0, count = col.Count();
                foreach (var s in col) { s.Lane = lane++; s.LaneCount = count; }
            }
        }
    }
}

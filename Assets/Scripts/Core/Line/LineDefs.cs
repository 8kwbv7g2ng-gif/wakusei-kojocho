using System;
using System.Collections.Generic;

namespace WakuseiKojocho.Core.Line
{
    /// <summary>
    /// 新核 (マージ＋インクリメンタル＋ボトルネック最適化) の工程。縦切りは鉄ラインだけ:
    /// 採掘 (鉄鉱石) → 精錬 (鉄) → 加工 (鉄板) と 加工 (パイプ) → 組立 (燃料タンク) → 出荷。
    /// 旧核 (グリッド・ベルト・収取場所。FactorySim) とは別の型で持ち、旧核のコードには触らない。
    /// </summary>
    public enum LineStageId { Mine, Smelt, Plate, Pipe, Assemble, Ship }

    /// <summary>工程1つの決まりごと (データ)。</summary>
    public sealed class LineStageDef
    {
        public LineStageId Id;
        public string Name;
        /// <summary>この工程が作る物。出荷は null (燃料タンクを売ってクレジットにする)。</summary>
        public ResourceId? Output;
        /// <summary>1回 (1サイクル) に使う物と個数。レシピは資源カタログ (ResourceCatalog) のものを使う。</summary>
        public IReadOnlyList<(ResourceId item, double count)> Inputs;
        /// <summary>段位1の設備1台の速さ (サイクル/秒)。</summary>
        public double BaseRate;
        /// <summary>1台目の値段 (Cr)。買うたびに LineDefs.PriceGrowth 倍。</summary>
        public double BasePrice;
        /// <summary>燃料タンク1個を作って出荷するのに、この工程が回る回数 (どこが一番遅いかの比較に使う)。</summary>
        public double CyclesPerTank;
    }

    /// <summary>新核の数字 (縦切り)。値を変えたら Tools/line_sim.py も合わせる (照合テストが落ちる)。</summary>
    public static class LineDefs
    {
        /// <summary>マージで1段上がるごとの速さの倍率。2台 (1+1) を1台 (2.5) にするので、合計は 1.25 倍になり枠が1つ空く。</summary>
        public const double MergeMultiplier = 2.5;
        /// <summary>設備を買うたびに、その工程の次の値段が何倍になるか。</summary>
        public const double PriceGrowth = 1.35;
        /// <summary>工程の間の置き場の上限 (個)。満杯なら前の工程が止まり、空なら後ろの工程が待つ。</summary>
        public const double BufferCap = 60;
        /// <summary>船の完成に要る燃料タンクの出荷数 (完成度ゲージの分母)。</summary>
        public const double ShipRequirement = 300;
        /// <summary>惑星0の1工程あたりの台数の上限。惑星が1つ進むごとに +1。置ける台数 N で、マージで届く段位も N まで。</summary>
        public const int BaseSlotCap = 3;

        /// <summary>出荷品 (燃料タンク)。</summary>
        public const ResourceId Product = ResourceId.FuelTank;

        /// <summary>工程の間に置き場がある物 (並び順は工程の順)。</summary>
        public static readonly ResourceId[] BufferItems =
            { ResourceId.IronOre, ResourceId.Iron, ResourceId.IronPlate, ResourceId.Pipe, ResourceId.FuelTank };

        public static readonly IReadOnlyList<LineStageDef> Stages = Build();

        private static IReadOnlyList<LineStageDef> Build()
        {
            var list = new List<LineStageDef>
            {
                Stage(LineStageId.Mine,     "採掘", ResourceId.IronOre,   1.0,    15,  4),
                Stage(LineStageId.Smelt,    "精錬", ResourceId.Iron,      0.25,   30,  4),
                Stage(LineStageId.Plate,    "鉄板", ResourceId.IronPlate, 0.125,  60,  2),
                Stage(LineStageId.Pipe,     "パイプ", ResourceId.Pipe,    0.125,  60,  1),
                Stage(LineStageId.Assemble, "組立", ResourceId.FuelTank,  0.0625, 150, 1),
                new LineStageDef
                {
                    Id = LineStageId.Ship, Name = "出荷", Output = null,
                    Inputs = new[] { (ResourceId.FuelTank, 1.0) },
                    BaseRate = 0.08, BasePrice = 120, CyclesPerTank = 1
                },
            };
            return list;
        }

        private static LineStageDef Stage(LineStageId id, string name, ResourceId output, double rate, double price, double perTank)
        {
            var inputs = new List<(ResourceId, double)>();
            foreach (var kv in ResourceCatalog.All[output].Recipe) inputs.Add((kv.Key, kv.Value));
            inputs.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return new LineStageDef
            {
                Id = id, Name = name, Output = output, Inputs = inputs,
                BaseRate = rate, BasePrice = price, CyclesPerTank = perTank
            };
        }

        public static LineStageDef Get(LineStageId id) => Stages[(int)id];

        /// <summary>燃料タンク1個の売値 (資源カタログの売値)。</summary>
        public static double ProductPrice => ResourceCatalog.All[Product].SellPrice;

        /// <summary>段位 tier の設備1台の速さの倍率 (段位1 = 1)。</summary>
        public static double TierMultiplier(int tier, double mergeMultiplier = MergeMultiplier)
            => Math.Pow(mergeMultiplier, Math.Max(0, tier - 1));
    }
}

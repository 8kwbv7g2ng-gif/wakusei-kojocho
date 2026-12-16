using System;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// ボトルネック検出 (Issue #288): 盤の配置・隣接ボーナス・つながっていない工程を考慮した律速と、画面に出す原因。
    /// 設備は全部ドミノ (向き 0 = 横 2 マス、1 = 縦 2 マス)。工場は鉄 (採掘 → 精錬 → 加工 → 組立)。
    /// 段位1のときの出荷品換算の速さ (出荷品/秒): 採掘 0.5・精錬 0.125・加工 0.0625・組立 0.0625。
    /// </summary>
    public class LineBottleneckTests
    {
        private static readonly string[] Stages = { "Mine", "Smelt", "Process", "Assemble" };

        private static LineState Build(params (string stage, int unit, int x, int y, int rot)[] items)
        {
            var s = LineState.NewGame(0, LineLayouts.Iron);
            s.ShapeOverride = LineShape.Domino;
            s.Board = new LineBoard(12, 12);
            s.Hand.Clear();
            foreach (var def in s.Layout.Stages) s.Units[def.Id].Clear();
            foreach (var (stage, unit, x, y, rot) in items)
            {
                int id = s.Board.Place(LineEquipment.FromUnit((LineKind)Array.IndexOf(Stages, stage), LineShape.Domino, unit), x, y, rot);
                Assert.True(id > 0, $"置けない: {stage} ({x},{y})");
                s.Units[stage].Add(unit);
            }
            foreach (var def in s.Layout.Stages) LineUnit.SortDesc(s.Units[def.Id]);
            return s;
        }

        private static readonly (string, int, int, int, int)[] Straight =
        {
            ("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0),
        };

        /// <summary>
        /// 加工 2 台・組立 2 台の盤。精錬は縦に置いて、加工 2 台がどちらも精錬に接する。
        /// adjacentProcess = true なら加工 2 台が接する (+10% ずつ)、false なら離す (ボーナスなし)。組立 2 台はどちらの盤でも離れている。
        /// 速さ: 加工 0.0625 × 2 台 = 0.125 (ボーナスで 0.1375)、組立 0.0625 × 2 台 = 0.125。精錬は段位2 (0.3125) で律速にならない。
        /// </summary>
        private static LineState TwoAndTwo(bool adjacentProcess)
        {
            var items = new System.Collections.Generic.List<(string, int, int, int, int)>
            {
                ("Mine", 1, 0, 0, 0), ("Smelt", 2, 2, 0, 1),
                ("Process", 1, 3, 0, 0),
                ("Assemble", 1, 5, 0, 0),
            };
            if (adjacentProcess) { items.Add(("Process", 1, 3, 1, 0)); items.Add(("Assemble", 1, 3, 2, 0)); } // 加工 2 台目は 1 台目の真下 (接する)
            else { items.Add(("Process", 1, 2, 2, 0)); items.Add(("Assemble", 1, 4, 2, 0)); }                  // 加工 2 台目は精錬の下の段 (1 台目から離れる)
            return Build(items.ToArray());
        }

        // ---- 隣接ボーナス込みの律速 (受け入れ条件 2) ----

        [Fact]
        public void BonusChangesWhichStageIsTheBottleneck()
        {
            var apart = TwoAndTwo(false);
            Assert.Equal(0.125, LineSim.ProductsPerSecond(apart, "Process"), 9);
            Assert.Equal(0.125, LineSim.ProductsPerSecond(apart, "Assemble"), 9);
            Assert.Equal("Process", LineAnalysis.Bottleneck(apart)); // 並んだら上流

            var touching = TwoAndTwo(true);
            Assert.Equal(0.125 * 1.1, LineSim.ProductsPerSecond(touching, "Process"), 9); // 隣接ボーナス +10%
            Assert.Equal(0.125, LineSim.ProductsPerSecond(touching, "Assemble"), 9);
            Assert.Equal("Assemble", LineAnalysis.Bottleneck(touching)); // ボーナスで順位が入れ替わる

            var r = LineAnalysis.Report(touching);
            Assert.Equal(LineBottleneckCause.Slow, r.Cause);
            Assert.Equal("Assemble", r.Stages.Single(x => x.IsBottleneck).Id);
            Assert.Equal(1.1, r.Stages.Single(x => x.IsBottleneck).GainIfFixed, 9); // 次に遅い加工 (0.1375) まで上げたとき
        }

        [Fact]
        public void BonusAndHeadroomAreReportedPerStage()
        {
            var r = LineAnalysis.Report(TwoAndTwo(true));
            var process = r.Stages.Single(x => x.Id == "Process");
            Assert.Equal(2, process.ActiveUnits);
            Assert.Equal(0, process.InactiveUnits);
            Assert.Equal(0.10, process.BonusNow, 9);
            Assert.Equal(LineDefs.AdjacencyBonusMax, process.BonusMax, 9);
            Assert.True(process.BonusHeadroom); // まだ +30% まで伸びる
            Assert.Equal(1.2 / 1.1, process.GainIfOneMoreNeighbor, 9); // 加工は +10% → +20%
            var assemble = r.Stages.Single(x => x.Id == "Assemble");
            Assert.Equal(0, assemble.BonusNow, 9);
            Assert.True(assemble.BonusHeadroom);
            Assert.Equal(1.1, assemble.GainIfOneMoreNeighbor, 9);
            var mine = r.Stages.Single(x => x.Id == "Mine");
            Assert.False(mine.BonusHeadroom); // 1 台だけでは同じ工程に接せない
            Assert.Equal(1.0, mine.GainIfOneMoreNeighbor, 9);
        }

        [Fact]
        public void WhatIfBonusGains_AreLineWide_AndDoNotChangeTheRealSpeed()
        {
            var s = TwoAndTwo(true);
            double before = LineSim.LineProductsPerSecond(s);
            var r = LineAnalysis.Report(s);
            Assert.Equal(before * 60, r.LineProductsPerMin, 9);
            // 組立 (ボーナスなし 0.125) がもう 1 台ずつ接すれば ×1.1 → 0.1375。加工は 0.15 になるので組立が律速のまま
            Assert.Equal(1.1, r.GainIfOneMoreNeighbor, 9);
            // 最大 (+30%) まで: 組立 0.1625・加工 0.1625 → 全体 ×1.3
            Assert.Equal(1.3, r.GainIfBonusMaxed, 9);
            Assert.Equal(before, LineSim.LineProductsPerSecond(s), 12); // 分析は盤も速さも変えない
        }

        // ---- つながっていない工程 (受け入れ条件 1) ----

        [Fact]
        public void BrokenChain_IsReportedAsDisconnected_NotAsAZeroSpeedBottleneck()
        {
            // 加工が離れている: 鎖は「精錬 → 加工」で切れる
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 8, 4, 0), ("Assemble", 1, 6, 0, 0));
            var r = LineAnalysis.Report(s);
            Assert.Equal(LineBottleneckCause.Disconnected, r.Cause);
            Assert.Equal(Stages.ToList(), r.DisconnectedStages);
            Assert.Equal("Process", r.BreakStage);
            Assert.DoesNotContain(r.Stages, x => x.IsBottleneck); // 律速の札は付けない (案)
            Assert.All(r.Stages, x => Assert.Equal(1.0, x.GainIfFixed, 9));
            Assert.False(LineScreen.HasJam(r));
            foreach (var sr in r.Stages)
            {
                Assert.True(sr.Disconnected);
                Assert.Equal(0, sr.ActiveUnits);
                Assert.Equal(sr.Units, sr.InactiveUnits);
                Assert.Equal(LineFlowState.Disconnected, LineScreen.FlowState(r, sr));
                Assert.Equal("つながっていない", LineAnalysis.StatusText(sr));
            }
            // 動き出す見込み: つなぎ直せば出荷品が出る (いまは 0 なので倍率は 0 とし、速さそのものを見る)
            Assert.Equal(0, r.LineProductsPerMin, 9);
            Assert.Equal(0, r.GainIfReconnected, 9);
            Assert.Equal(0.0625 * 60, r.LineProductsPerMinIfReconnected, 9);
        }

        [Fact]
        public void ReportDoesNotDisturbTheBoardOrTheConnectionCache()
        {
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 8, 4, 0), ("Assemble", 1, 6, 0, 0));
            var before = LineAdjacency.Of(s);
            int rebuilds = before.Rebuilds;
            int version = s.Board.Version;
            LineAnalysis.Report(s);
            Assert.False(s.AssumeConnected);
            Assert.Same(before, LineAdjacency.Of(s)); // 「つなぎ直したら」の見込みで盤のつながりを作り直さない
            Assert.Equal(rebuilds, LineAdjacency.Of(s).Rebuilds);
            Assert.Equal(version, s.Board.Version);
        }

        [Fact]
        public void MissingStage_IsTheBottleneck_NotADisconnection()
        {
            // 組立が 1 台も無い: 足りないのは設備 (買う)。配置のせいではない
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0));
            var r = LineAnalysis.Report(s);
            Assert.Equal(LineBottleneckCause.Slow, r.Cause);
            Assert.Empty(r.DisconnectedStages);
            Assert.Equal("Assemble", r.Bottleneck);
            Assert.Equal("Assemble", LineAnalysis.Bottleneck(s));
            Assert.All(r.Stages, x => Assert.False(x.Disconnected));
        }

        [Fact]
        public void IsolatedExtraUnits_AreInactive_AndReconnectingWouldSpeedUpTheLine()
        {
            // 加工と組立に、離れた 1 台ずつ (つながっていない)。全体は動いているので「つながっていない工程」ではなく、台ごとの話
            var s = Build(Straight.Concat(new[] { ("Process", 1, 0, 4, 0), ("Assemble", 1, 0, 6, 0) }).ToArray());
            var r = LineAnalysis.Report(s);
            Assert.Equal(LineBottleneckCause.Slow, r.Cause);
            Assert.Empty(r.DisconnectedStages);
            Assert.Equal(1, r.Stages.Single(x => x.Id == "Process").InactiveUnits);
            Assert.Equal(1, r.Stages.Single(x => x.Id == "Assemble").InactiveUnits);
            Assert.False(r.Stages.Single(x => x.Id == "Process").Disconnected);
            Assert.Equal(2.0, r.GainIfReconnected, 9); // 加工も組立も 2 台になって、律速が 0.0625 → 0.125 (精錬の 0.125 まで)
            Assert.Equal(0.125 * 60, r.LineProductsPerMinIfReconnected, 9);
        }

        // ---- 律速を手当てする仕組みが新しい速さで動く (受け入れ条件 3) ----

        [Fact]
        public void BottleneckFix_FollowsTheBonusIncludedSlowestStage()
        {
            var s = TwoAndTwo(true);
            s.Protocols[LineProtocols.BottleneckFix] = 1;
            s.ProtocolOrder.Add(LineProtocols.BottleneckFix);
            // ボーナス込みで一番遅いのは組立。加工 (ボーナスなしなら律速だった) には補正が掛からない
            Assert.True(LineSim.BottleneckFactor(s, "Assemble") > 1.0);
            Assert.Equal(1.0, LineSim.BottleneckFactor(s, "Process"), 12);
            var apart = TwoAndTwo(false);
            apart.Protocols[LineProtocols.BottleneckFix] = 1;
            apart.ProtocolOrder.Add(LineProtocols.BottleneckFix);
            Assert.True(LineSim.BottleneckFactor(apart, "Process") > 1.0);
            Assert.Equal(1.0, LineSim.BottleneckFactor(apart, "Assemble"), 12);
        }

        [Fact]
        public void BottleneckUpItem_UpgradesTheBonusIncludedBottleneck()
        {
            var s = TwoAndTwo(true);
            LineItems.Add(s, LineItems.BottleneckUp);
            Assert.True(LineItems.TryUse(s, LineItems.BottleneckUp));
            Assert.Equal(new[] { 2, 1 }, s.Units["Assemble"].Select(LineUnit.Tier).ToArray()); // 組立が 1 台上がる
            Assert.All(s.Units["Process"], u => Assert.Equal(1, LineUnit.Tier(u)));
        }

        [Fact]
        public void BottleneckItemsAreNotWastedOnADisconnectedLine()
        {
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 8, 4, 0), ("Assemble", 1, 6, 0, 0));
            s.Protocols[LineProtocols.BottleneckFix] = 1;
            s.ProtocolOrder.Add(LineProtocols.BottleneckFix);
            // 全部止まっているので、補正を 0 の工程に掛けて空振りさせない (どの工程にも掛からない)
            foreach (var st in Stages) Assert.Equal(1.0, LineSim.BottleneckFactor(s, st), 12);
        }

        // ---- 既存の表示 (受け入れ条件 4) ----

        [Fact]
        public void PlainLine_KeepsTheOldJamDisplay()
        {
            var s = Build(Straight);
            var r = LineAnalysis.Report(s);
            Assert.Equal(LineBottleneckCause.Slow, r.Cause);
            var bn = r.Stages.Single(x => x.IsBottleneck);
            Assert.Equal("Process", bn.Id); // 加工と組立が同じ速さ → 上流
            Assert.Equal(LineFlowState.Bottleneck == LineScreen.FlowState(r, bn), LineScreen.HasJam(r));
            Assert.All(r.Stages, x => Assert.False(x.Disconnected));
            Assert.Equal(1.0, r.GainIfReconnected, 9);
            Assert.Equal(0, r.LineProductsPerMinIfReconnected, 9);
        }
    }
}

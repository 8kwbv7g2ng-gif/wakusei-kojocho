using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 工程の隣接判定 (Issue #281): つながっていない工程は稼働しない。
    /// 盤の上の置き方を 1 台ずつ決めて、稼働する設備・工程の速さ・材料の流れ・キャッシュを確かめる。
    /// 設備は全部ドミノ (向き 0 = 横 2 マス、1 = 縦 2 マス)。工場は鉄 (採掘 → 精錬 → 加工 → 組立の順)。
    /// </summary>
    public class LineAdjacencyTests
    {
        private static readonly string[] Stages = { "Mine", "Smelt", "Process", "Assemble" };

        private static LineKind KindOf(string stage) => (LineKind)Array.IndexOf(Stages, stage);

        /// <summary>空の盤に、指定した設備だけを置いた状態 (工程名, 値, x, y, 向き)。設備の番号は並びの順 (1 から)。</summary>
        private static LineState Build(params (string stage, int unit, int x, int y, int rot)[] items)
        {
            var s = LineState.NewGame(0, LineLayouts.Iron);
            s.ShapeOverride = LineShape.Domino;
            s.Board = new LineBoard(12, 12);
            s.Hand.Clear();
            foreach (var def in s.Layout.Stages) s.Units[def.Id].Clear();
            foreach (var (stage, unit, x, y, rot) in items)
            {
                int id = s.Board.Place(LineEquipment.FromUnit(KindOf(stage), LineShape.Domino, unit), x, y, rot);
                Assert.True(id > 0, $"置けない: {stage} ({x},{y})");
                s.Units[stage].Add(unit);
            }
            foreach (var def in s.Layout.Stages) LineUnit.SortDesc(s.Units[def.Id]);
            return s;
        }

        // 一直線 (採掘・精錬・加工・組立が横に並ぶ)
        private static readonly (string, int, int, int, int)[] Straight =
        {
            ("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0),
        };

        private static (string, int, int, int, int)[] Plus(params (string, int, int, int, int)[] more) => Straight.Concat(more).ToArray();

        private static double Cap(LineState s, string stage) => LineSim.Capacity(s, stage);

        private static int ActiveCount(LineState s) => LineAdjacency.Of(s).ActivePieceIds.Count;

        // ---- 接続の形 ----

        [Fact]
        public void StraightLine_IsAllConnected()
        {
            var s = Build(Straight);
            Assert.Equal(4, ActiveCount(s));
            Assert.Equal(1.0, Cap(s, "Mine"), 9);
            Assert.Equal(0.0625, Cap(s, "Assemble"), 9);
        }

        [Fact]
        public void ElbowShape_IsAllConnected()
        {
            // 加工機は精錬炉の下の段、組立機はその下に縦置き (L字・折れ曲がり)
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 3, 1, 0), ("Assemble", 1, 3, 2, 1));
            Assert.Equal(4, ActiveCount(s));
            foreach (var st in Stages) Assert.True(Cap(s, st) > 0, st);
        }

        [Fact]
        public void PiecesPlacedApart_AreNotConnected_AndNothingRuns()
        {
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 8, 4, 0));
            Assert.Equal(0, ActiveCount(s)); // 組立が離れている → 採掘から組立まで届かないので、全体が止まる (大域の判定)
            foreach (var st in Stages) Assert.Equal(0, Cap(s, st), 12);
            Assert.Equal(0, LineSim.LineProductsPerSecond(s), 12);
        }

        [Fact]
        public void DiagonalTouchOnly_DoesNotConnect()
        {
            // 精錬炉 (2,1)-(3,1) は採掘機 (0,0)-(1,0) と斜めにしか接しない
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 1, 0), ("Process", 1, 4, 1, 0), ("Assemble", 1, 6, 1, 0));
            Assert.False(LineAdjacency.Touches(s.Board.PieceAt(0, 0), s.Board.PieceAt(2, 1)));
            Assert.Equal(0, ActiveCount(s));
            Assert.Equal(0, Cap(s, "Mine"), 12);
        }

        [Fact]
        public void OneIsolatedPiece_StopsOnlyThatPiece()
        {
            var s = Build(Plus(("Smelt", 2, 0, 4, 0)));
            Assert.Equal(4, ActiveCount(s));
            Assert.Equal(0.25, Cap(s, "Smelt"), 9); // 孤立した Lv2 の精錬炉 (2.5 台ぶん) は数えない
            var map = LineAdjacency.Of(s);
            Assert.DoesNotContain(s.Board.PieceAt(0, 4).Id, map.ActivePieceIds);
            Assert.Equal(new List<bool> { false, true }, LineAdjacency.ActiveFlags(s, "Smelt")); // Units は Lv2・Lv1 の順
        }

        [Fact]
        public void TouchingWithASkippedStage_IsInvalid()
        {
            // 採掘機が加工機に直接接していても、精錬炉を挟んでいなければつながらない
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 4, 4, 0), ("Process", 1, 2, 0, 0), ("Assemble", 1, 2, 1, 0));
            Assert.Equal(0, ActiveCount(s));
        }

        [Fact]
        public void SameStageContact_DoesNotCarryToTheNextStage()
        {
            // 離れた採掘機 2 台が互いに接していても、それだけでは精錬炉につながらない
            var s = Build(Plus(("Mine", 3, 0, 5, 0), ("Mine", 2, 2, 5, 0)));
            Assert.Equal(4, ActiveCount(s));
            Assert.Equal(1.0, Cap(s, "Mine"), 9);
        }

        [Fact]
        public void BrokenMiddle_StopsUpstreamAndDownstreamToo()
        {
            // 精錬と加工の間が切れている: 採掘・精錬も (行き先が無いので) 稼働しない
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 6, 0, 0), ("Assemble", 1, 8, 0, 0));
            Assert.Equal(0, ActiveCount(s));
        }

        [Fact]
        public void ExtraPieceTouchingBothNeighbours_Counts()
        {
            // 精錬炉の 2 台目を、採掘機と加工機の両方に接する場所に置く (扇の形)
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Smelt", 2, 0, 1, 0), ("Process", 1, 2, 1, 0), ("Assemble", 1, 4, 1, 0));
            Assert.Equal(5, ActiveCount(s));
            Assert.Equal(0.25 * 3.5, Cap(s, "Smelt"), 9);
        }

        [Fact]
        public void OtherLayoutsFollowTheSameRule()
        {
            foreach (var layout in LineLayouts.All.Where(l => l.Stages.Count == 4))
            {
                var s = LineState.NewGame(0, layout);
                Assert.Equal(4, ActiveCount(s)); // 新しいゲームの最初の 4 台は、置いたらすぐつながって動く
            }
        }

        [Fact]
        public void NewGame_StartsConnectedAndProducing()
        {
            var s = LineState.NewGame();
            Assert.Equal(4, ActiveCount(s));
            s.Credits = 0;
            for (int i = 0; i < 600; i++) LineSim.Tick(s, 0.5);
            Assert.True(s.Shipped > 0);
        }

        // ---- 材料・生産 ----

        [Fact]
        public void DisconnectedStage_DoesNotConsumeOrProduce()
        {
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 6, 0, 0), ("Assemble", 1, 8, 0, 0));
            s.Buffer["IronOre"] = 10; s.Buffer["Iron"] = 10; s.Buffer["IronPlate"] = 10;
            LineSim.Tick(s, 10.0);
            Assert.Equal(10, s.Stock("IronOre"), 12); // つながっていない精錬炉に素材は流れない (完全に止まる)
            Assert.Equal(10, s.Stock("Iron"), 12);
            Assert.Equal(10, s.Stock("IronPlate"), 12);
            Assert.Equal(0, s.Shipped, 12);
        }

        [Fact]
        public void Connecting_StartsProduction_AndTheBoardMovingStopsIt()
        {
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 8, 4, 0));
            for (int i = 0; i < 100; i++) LineSim.Tick(s, 0.5);
            Assert.Equal(0, s.Shipped, 12);
            var asm = s.Board.PieceAt(8, 4);
            Assert.True(LineBoardOps.TryReposition(s, asm.Id, 6, 0, 0)); // 加工機の隣へ動かす
            for (int i = 0; i < 400; i++) LineSim.Tick(s, 0.5);
            Assert.True(s.Shipped > 0);
            double shipped = s.Shipped;
            Assert.True(LineBoardOps.TryMove(s, asm.Id, 6, 3)); // 離すとまた止まる
            for (int i = 0; i < 100; i++) LineSim.Tick(s, 0.5);
            Assert.Equal(shipped, s.Shipped, 12);
        }

        [Fact]
        public void UnitsThatCannotBePlacedOnTheBoard_AreNotRunning()
        {
            var s = Build(Straight);
            foreach (int id in s.Board.Pieces.Select(p => p.Id).ToList()) s.Board.Remove(id);
            for (int y = 0; y < 12; y++) for (int x = 0; x < 12; x++) s.Board.Block(x, y, 9); // 盤が全部使えない: Units にあっても置けない
            Assert.Equal(0, ActiveCount(s));
            Assert.Equal(0, Cap(s, "Mine"), 12);
        }

        // ---- 稼働していない設備にブーストは効かない・障害の対象にならない ----

        [Fact]
        public void FacilityBoost_CannotPickOrAffectAnInactivePiece()
        {
            var s = Build(Plus(("Smelt", 2, 0, 4, 0)));
            s.Credits = 0; s.OxygenLeft = 100;
            Assert.True(LineFacilityBoost.CanPick(s, "Smelt", 1));  // つながっている Lv1 (Units は Lv2・Lv1 の順)
            Assert.False(LineFacilityBoost.CanPick(s, "Smelt", 0)); // 孤立した Lv2
            // 選んだあとにつながりが切れたら、クリアしても効かない
            Assert.NotNull(LineFacilityBoost.Begin(s, "Smelt", 1));
            Assert.True(LineBoardOps.TryMove(s, s.Board.PieceAt(2, 0).Id, 2, 6));
            Assert.False(LineFacilityBoost.Finish(s, true));
            Assert.False(LineFacilityBoost.Active(s));
        }

        [Fact]
        public void BoostMultiplier_AppliesOnlyToTheRunningCopy()
        {
            var s = Build(Plus(("Smelt", 1, 0, 4, 0)));
            s.BoostStage = "Smelt"; s.BoostPieceId = s.Board.PieceAt(2, 0).Id; s.BoostLeft = 10; // つながっている Lv1 の台
            Assert.Equal(0.25 * LineFacilityBoost.Multiplier, Cap(s, "Smelt"), 9); // 稼働している 1 台に ×3 (孤立した同じ値の 1 台は数えない)
        }

        [Fact]
        public void FaultOnlyTargetsConnectedStages()
        {
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0));
            s.OxygenLeft = 400;
            LineEvents.Plan(s);
            for (int k = 0; k < 20; k++)
            {
                // つながりを切って 1 台だけ残る形にはできない (全部止まる) ので、全部止まった状態では障害は起きず予定が先送りされる
                var t = s.Clone();
                LineBoardOps.TryMove(t, t.Board.PieceAt(6, 0).Id, 8, 4);
                t.FaultNextAt = 300; t.OxygenLeft = 299 - k;
                var flags = LineEvents.Tick(t, 0.1);
                Assert.Equal(LineEventFlags.None, flags & LineEventFlags.FaultStarted);
                Assert.False(LineEvents.HasFault(t));
            }
            Assert.False(LineEvents.WeatherHits(s.Clone().Also(c => LineBoardOps.TryMove(c, c.Board.PieceAt(6, 0).Id, 8, 4)), "Mine"));
        }

        // ---- 表示 (LineScreen の式が同じ判定を通る) ----

        [Fact]
        public void LineScreenNumbers_FollowTheSameRule()
        {
            var s = Build(Plus(("Smelt", 2, 0, 4, 0)));
            // 孤立した Lv2 の精錬炉: 1 台あたりの速さ・サイクルは出さない (止まっている)
            Assert.Equal(0, LineScreen.UnitPerMin(s, "Smelt", 2), 12);
            Assert.True(double.IsPositiveInfinity(LineScreen.CycleSeconds(s, "Smelt", 2)));
            // つながっている Lv1
            Assert.Equal(0.25 * 60, LineScreen.UnitPerMin(s, "Smelt", 1), 9);
            Assert.Equal(4.0, LineScreen.CycleSeconds(s, "Smelt", 1), 9);
            // 持っていない値 (これから買う設備の見込み) はそのまま計算する
            Assert.Equal(0.25 * LineDefs.TierMultiplier(3, LineTree.MergeMultiplier(s)) * 60, LineScreen.UnitPerMin(s, "Smelt", 3), 9);
            // 工程全体の速さと使用率も同じ判定
            var all = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 6, 6, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0));
            Assert.Equal(0, LineScreen.Utilization(all, "Mine"), 12);
        }

        [Fact]
        public void LineScreenUnitPerMin_MatchesCapacityWhenConnected()
        {
            var s = Build(Straight);
            foreach (var def in s.Layout.Stages)
                Assert.Equal(Cap(s, def.Id) * 60 * def.OutputCount, LineScreen.UnitPerMin(s, def.Id, 1) * LineSim.BottleneckFactor(s, def.Id), 6);
        }

        [Fact]
        public void Report_ShowsWhichPiecesAreRunning()
        {
            var s = Build(Plus(("Smelt", 2, 0, 4, 0)));
            var sr = LineAnalysis.Report(s).Stages.First(x => x.Id == "Smelt");
            Assert.Equal(2, sr.Units);
            Assert.Equal(1, sr.ActiveUnits);
            Assert.Equal(new List<int> { 2, 1 }, sr.UnitValues);
            Assert.Equal(new List<bool> { false, true }, sr.UnitActive);
            var dead = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 6, 6, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0));
            var rep = LineAnalysis.Report(dead);
            Assert.Equal("つながっていない", LineAnalysis.StatusText(rep.Stages.First(x => x.Id == "Smelt")));
        }

        [Fact]
        public void LinksListTheConnectedPairsForTheBelts()
        {
            var s = Build(Straight);
            var links = LineAdjacency.Of(s).Links;
            Assert.Equal(3, links.Count);
            Assert.Contains((1, 2), links);
            Assert.Contains((2, 3), links);
            Assert.Contains((3, 4), links);
        }

        // ---- 盤が変わったときだけ作り直す ----

        [Fact]
        public void IsRebuiltOnlyWhenTheBoardOrUnitsChange_NotEveryTick()
        {
            var s = Build(Straight);
            LineSim.Tick(s, 0.5);
            int n = LineAdjacency.Of(s).Rebuilds;
            for (int i = 0; i < 500; i++) LineSim.Tick(s, 0.5);
            Assert.Equal(n, LineAdjacency.Of(s).Rebuilds); // Tick では作り直さない
            Assert.Same(LineAdjacency.Of(s), LineAdjacency.Of(s));

            var mine = s.Board.PieceAt(0, 0);
            int r = LineAdjacency.Of(s).Rebuilds;
            Assert.True(LineBoardOps.TryMove(s, mine.Id, 0, 1)); LineSim.Tick(s, 0.5);
            Assert.True(LineAdjacency.Of(s).Rebuilds > r); r = LineAdjacency.Of(s).Rebuilds; // 動かす
            Assert.True(LineBoardOps.TryRotate(s, mine.Id)); LineSim.Tick(s, 0.5);
            Assert.True(LineAdjacency.Of(s).Rebuilds > r); r = LineAdjacency.Of(s).Rebuilds; // 回す
            Assert.True(LineBoardOps.TryRemove(s, mine.Id)); LineSim.Tick(s, 0.5);
            Assert.True(LineAdjacency.Of(s).Rebuilds > r); r = LineAdjacency.Of(s).Rebuilds; // 外す
            Assert.True(LineBoardOps.TryPlaceFromHand(s, 0, 0, 0, 0)); LineSim.Tick(s, 0.5);
            Assert.True(LineAdjacency.Of(s).Rebuilds > r); r = LineAdjacency.Of(s).Rebuilds; // 置く
            Assert.Equal(4, ActiveCount(s));

            // イベントで設備が消える (Units を直接減らす): 盤も合わせて判定し直す
            s.Units["Mine"].Clear();
            Assert.Equal(0, ActiveCount(s));
            Assert.True(LineAdjacency.Of(s).Rebuilds > r);
            Assert.Equal(0, Cap(s, "Mine"), 12);
        }

        [Fact]
        public void Merge_UpdatesTheJudgement()
        {
            var s = Build(("Mine", 1, 0, 0, 0), ("Smelt", 1, 2, 0, 0), ("Process", 1, 4, 0, 0), ("Assemble", 1, 6, 0, 0),
                          ("Mine", 1, 2, 1, 0));
            s.Credits = 0;
            Assert.Equal(5, ActiveCount(s));
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            Assert.Equal(4, ActiveCount(s));
            Assert.Equal(new List<int> { 2 }, LineShop.Tiers(s, "Mine"));
            Assert.Equal(2.5, Cap(s, "Mine"), 9);
        }

        [Fact]
        public void AdjacencyIsNotSaved_AndTheSaveVersionIsUnchanged()
        {
            Assert.Equal(10, LineSave.CurrentVersion); // 版は上げない (#289 で整理)
            var s = Build(Straight);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.NotNull(back);
            Assert.Equal(4, ActiveCount(back)); // 読み込んだあとも、盤を整えてつながって動く
        }

        // ---- line_sim.py との照合 ----

        public static IEnumerable<object[]> Cases()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath()));
            foreach (var c in doc.RootElement.GetProperty("adjacency").EnumerateArray())
                yield return new object[] { c.GetProperty("name").GetString() };
        }

        private static string FixturePath() => Path.Combine(AppContext.BaseDirectory, "Fixtures", "line_parity_expected.json");

        [Theory]
        [MemberData(nameof(Cases))]
        public void CoreMatchesLineSim(string name)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath()));
            JsonElement sc = default;
            foreach (var c in doc.RootElement.GetProperty("adjacency").EnumerateArray())
                if (c.GetProperty("name").GetString() == name) sc = c;
            var items = new List<(string, int, int, int, int)>();
            foreach (var p in sc.GetProperty("pieces").EnumerateArray())
                items.Add((p.GetProperty("stage").GetString(), p.GetProperty("unit").GetInt32(), p.GetProperty("x").GetInt32(), p.GetProperty("y").GetInt32(), p.GetProperty("rot").GetInt32()));
            var s = Build(items.ToArray());
            var exp = sc.GetProperty("expected");
            var wantActive = exp.GetProperty("active").EnumerateArray().Select(e => e.GetInt32()).OrderBy(i => i).ToList();
            Assert.Equal(wantActive, LineAdjacency.Of(s).ActivePieceIds.OrderBy(i => i).ToList());
            foreach (var kv in exp.GetProperty("capacity").EnumerateObject())
                Assert.Equal(kv.Value.GetDouble(), Cap(s, kv.Name), 9);
            // 律速と「つながっていない工程」 (Issue #288)
            Assert.Equal(exp.GetProperty("bottleneck").GetString(), LineAnalysis.Bottleneck(s));
            var wantDisconnected = exp.GetProperty("disconnected").EnumerateArray().Select(e => e.GetString()).ToList();
            Assert.Equal(wantDisconnected, LineAnalysis.Report(s).DisconnectedStages);
        }
    }
}

using System.Collections.Generic;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>セーブ版10の移行 (Issue #289): 旧セーブ (版9まで) の設備に形と盤の位置を与える・Id の保存・持ち越しの盤の保存。</summary>
    public class LineSaveMigrationTests
    {
        private static LineStageEntry Stage(string id, int bought, params int[] tiers) => new LineStageEntry { stage = id, tiers = tiers, bought = bought };

        /// <summary>版9の形のセーブ: 惑星ごとに違う旧の工程 Id・出荷・レア・手持ちの Cr・ブースト・ゴミ・闇市・図鑑 Port。</summary>
        private static LineSaveData LegacySave(int planet = 1)
        {
            var d = new LineSaveData { version = 9, planet = planet, credits = 500, bestTier = 3, runSeed = 7 };
            d.stages.Add(Stage("Mine", 2, 3, 1));
            d.stages.Add(Stage("MineIce", 1, 2));
            d.stages.Add(Stage("Smelt", 2, 2, 1));
            d.stages.Add(Stage("Plate", 3, 2, 1));
            d.stages.Add(Stage("Pipe", 2, 1, 1));
            d.stages.Add(Stage("Assemble", 2, 3 + 100 * 2, 1)); // レア度2の Lv3 と 普通の Lv1
            d.stages.Add(Stage("Ship", 1, 2));
            d.codex.AddRange(new[] { "Miner:1", "Port:1" });
            d.debris.Add(new LineTreeEntry { id = "Plate", level = 1 });
            d.blackStage = "Pipe";
            return d;
        }

        [Fact]
        public void LegacySaveKeepsEveryUnitOnBoardOrHand()
        {
            var s = LineSave.FromData(LegacySave());
            int total = 0;
            foreach (var kv in s.Units) total += kv.Value.Count;
            Assert.Equal(s.Board.Pieces.Count, total);
            Assert.Equal(11, total + s.Hand.Count); // 採掘3 + 精錬2 + 加工4 + 組立2 = 11 (出荷は Cr へ)
            Assert.Equal(4, s.Units["Process"].Count);
            Assert.Equal(5, s.Bought["Process"]); // 買った台数は足す
            Assert.Contains(3 + 100 * 2, s.Units["Assemble"]); // 段位・レア度はそのまま
        }

        [Fact]
        public void LegacyShipUnitsAreRefundedInCredits()
        {
            var s = LineSave.FromData(LegacySave());
            // 出荷 Lv2 = 2台ぶん × 基本 80 × 100%
            Assert.Equal(500 + 160, s.Credits);
            Assert.False(s.Units.ContainsKey("Ship"));
        }

        [Fact]
        public void LegacyCodexPortIsDroppedAndOthersKept()
        {
            var s = LineSave.FromData(LegacySave());
            Assert.Contains("Miner:1", s.Codex);
            Assert.DoesNotContain("Port:1", s.Codex);
        }

        [Fact]
        public void LegacyMigrationIsDeterministicAndStableAcrossSaves()
        {
            string a = LineSave.FromData(LegacySave()).Board.ToString();
            Assert.Equal(a, LineSave.FromData(LegacySave()).Board.ToString());
            var once = LineSave.FromData(LegacySave());
            var again = LineSave.FromData(LineSave.ToData(once));
            Assert.Equal(once.Board.ToString(), again.Board.ToString());
            Assert.Equal(once.Hand.Count, again.Hand.Count);
            Assert.Equal(once.Credits, again.Credits);
            Assert.Equal(once.Bought["Process"], again.Bought["Process"]);
        }

        [Fact]
        public void LegacyUnitsThatDoNotFitGoToHandBeyondTheCap()
        {
            var d = new LineSaveData { version = 9, planet = 0 };
            d.stages.Add(Stage("Mine", 0, Fill(30)));
            var s = LineSave.FromData(d);
            int placed = 0;
            foreach (var kv in s.Units) placed += kv.Value.Count;
            Assert.Equal(placed, s.Board.Pieces.Count);
            Assert.Equal(30, placed + s.Hand.Count); // 1台も失わない
            Assert.True(s.Hand.Count > LineDefs.HandCap); // 盤 (42マス) に収まらない分は上限を超えて手持ちへ
        }

        private static int[] Fill(int n) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = 1; return a; }

        [Fact]
        public void LegacyPlacementPrefersTouchingNeighbourStages()
        {
            var s = LineSave.FromData(LegacySave());
            foreach (var def in s.Layout.Stages) Assert.NotEmpty(s.Units[def.Id]);
            // 全工程が盤にあるので、つながっていて稼働する台がある
            Assert.NotEmpty(LineAdjacency.ActiveUnits(s, "Assemble"));
        }

        [Fact]
        public void LegacyLandingGetsBoardAndRoundTrips()
        {
            var d = LegacySave(0);
            d.landing.has = true;
            d.landing.credits = 40;
            d.landing.stages.Add(Stage("Mine", 0, 2, 1));
            d.landing.stages.Add(Stage("Plate", 0, 1));
            d.landing.stages.Add(Stage("Ship", 0, 1));
            var s = LineSave.FromData(d);
            Assert.NotNull(s.Landing);
            Assert.NotNull(s.Landing.Board);
            Assert.Equal(40 + 80, s.Landing.Credits);
            Assert.Equal(2, s.Landing.Units["Mine"].Count);
            Assert.Single(s.Landing.Units["Process"]);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(s.Landing.Board.ToString(), back.Landing.Board.ToString());
            Assert.Equal(s.Landing.Board.Pieces.Count, back.Landing.Board.Pieces.Count);
        }

        [Fact]
        public void VersionTenKeepsPieceIdsAndNextId()
        {
            var s = LineState.NewGame();
            LineBoardOps.AddToHand(s, "Mine", LineShape.Domino, 1);
            Assert.True(LineBoardOps.TryAutoPlaceFromHand(s, 0));
            var ids = new List<int>();
            foreach (var p in s.Board.Pieces) ids.Add(p.Id);
            s.Board.Remove(ids[1]); // 欠番ができても保たれる
            LineBoardOps.Reconcile(s);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(s.Board.ToString(), back.Board.ToString());
            foreach (var p in s.Board.Pieces) Assert.Equal(p.Equipment, back.Board.Find(p.Id).Equipment);
            Assert.Equal(s.Board.NextId, back.Board.NextId);
        }

        [Fact]
        public void BoostPointsAtSamePieceByIdAfterRoundTrip()
        {
            var s = LineState.NewGame();
            var ids = new List<int>();
            foreach (var p in s.Board.Pieces) ids.Add(p.Id);
            // 同じ工程・同じ値の台が2台あっても、Id で同じ設備を指す
            LineBoardOps.AddToHand(s, "Mine", LineShape.Domino, 1);
            Assert.True(LineBoardOps.TryAutoPlaceFromHand(s, 0));
            int target = -1;
            foreach (var p in s.Board.Pieces) if (p.Equipment.Kind == LineKind.Mine) target = p.Id; // 後から置いた台
            s.BoostStage = "Mine"; s.BoostPieceId = target; s.BoostLeft = 30;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(target, back.BoostPieceId);
            Assert.Equal("Mine", back.BoostStage);
        }

        [Fact]
        public void LandingBoardAndHandSurviveVersionTenSave()
        {
            var s = LineState.NewGame();
            LineBoardOps.AddToHand(s, "Smelt", LineShape.I3, 2);
            s.Landing = LineCarry.From(s);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.NotNull(back.Landing.Board);
            Assert.Equal(s.Landing.Board.ToString(), back.Landing.Board.ToString());
            Assert.Single(back.Landing.Hand);
            Assert.Equal(s.Landing.Hand[0], back.Landing.Hand[0]);
        }
    }
}

using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>新核の実績: 達成すると開拓データ (◈1〜25) がもらえる。セーブの枠ごとに持つ。</summary>
    public class LineAchievementsTests
    {
        [Fact]
        public void ListIsWellFormed()
        {
            Assert.Equal(LineAchievements.All.Count, LineAchievements.All.Select(a => a.Id).Distinct().Count());
            Assert.All(LineAchievements.All, a => Assert.InRange(a.Reward, 1, 25));
            Assert.Contains(LineAchievements.All, a => a.Reward == 25);
            Assert.All(LineAchievements.All, a => Assert.False(string.IsNullOrEmpty(a.Condition)));
            Assert.Empty(LineAchievements.Check(null));
        }

        [Fact]
        public void NewGameHasNothing_AndFirstMergeGivesData()
        {
            var s = LineState.NewGame();
            Assert.Empty(LineAchievements.Check(s));
            s.Units["Mine"].Add(1);
            Assert.Equal(2, LineShop.TryMerge(s, "Mine"));
            var got = LineAchievements.Check(s);
            Assert.Equal(new[] { "ach_merge1" }, got.Select(a => a.Id));
            Assert.Equal(1, s.Frontier);
            Assert.Equal(1, s.FrontierEarned);
            Assert.Empty(LineAchievements.Check(s)); // 2回はもらえない
            Assert.False(LineFrontier.Unlocked(s)); // 貯まるだけで、ツリーは脱出・酸素切れのあとに開く
        }

        [Fact]
        public void TiersRaritiesAndPlanetsUnlock()
        {
            var s = LineState.NewGame(8);
            foreach (var def in s.Layout.Stages) s.Units[def.Id].Add(LineUnit.Make(10, 3)); // Lv5〜10 は全工程で (#293)
            s.FullCount = 1;
            var ids = LineAchievements.Check(s).Select(a => a.Id).ToList();
            foreach (var id in new[] { "ach_planet3", "ach_lap1", "ach_planet6", "ach_lap2", "ach_tier5", "ach_tier8", "ach_tier10",
                                       "ach_rare", "ach_epic", "ach_legend", "ach_fullline" })
                Assert.Contains(id, ids);
            Assert.DoesNotContain("ach_planet12", ids);
            Assert.DoesNotContain("ach_spare", ids); // 脱出の仕方は脱出のときだけ
        }

        [Fact]
        public void EscapeStyleIsJudgedAtTheEscape()
        {
            var s = LineState.NewGame(0);
            s.Earned = s.ShipNeed * 4;
            s.OxygenLeft = 400;
            var n = LineEscape.Escape(s);
            Assert.True(LineAchievements.Has(n, "ach_spare"));
            Assert.True(LineAchievements.Has(n, "ach_over4"));
            Assert.False(LineAchievements.Has(n, "ach_close"));
            Assert.Equal(LineEscape.EscapeTotal(s) + 3 + 5, n.Frontier);
        }

        [Fact]
        public void CloseEscapeNeedsTheShipFinishedLate_NotJustWaitingAfterIt()
        {
            // Issue #185: 完成のあとも酸素が減る。早く完成させて 0:10 まで待っても取れない
            var s = LineState.NewGame(0);
            s.Earned = s.ShipNeed;
            s.CompleteOxygen = 300; // 残り 5:00 で完成
            s.OxygenLeft = 5;
            Assert.False(LineAchievements.Has(LineEscape.Escape(s), "ach_close"));
            var t = LineState.NewGame(0);
            t.Earned = t.ShipNeed;
            t.CompleteOxygen = 8; // 残り 0:08 で完成
            t.OxygenLeft = 2;
            Assert.True(LineAchievements.Has(LineEscape.Escape(t), "ach_close"));
        }

        [Fact]
        public void CompleteOxygenIsRecordedWhenTheShipFinishes_AndSurvivesSaving()
        {
            var s = LineState.NewGame(0);
            Assert.Equal(-1, s.CompleteOxygen);
            s.Earned = s.ShipNeed - 1;
            s.OxygenLeft = 123;
            for (int i = 0; i < 2000 && !s.ShipComplete; i++) LineSim.Tick(s, 0.1);
            if (s.ShipComplete) Assert.True(s.CompleteOxygen > 0 || s.OxygenLeft == 123);
            s.CompleteOxygen = 42;
            Assert.Equal(42, LineSave.FromData(LineSave.ToData(s)).CompleteOxygen);
            s.CompleteOxygen = -1;
            Assert.Equal(-1, LineSave.FromData(LineSave.ToData(s)).CompleteOxygen);
        }

        [Fact]
        public void MergesCountAcrossPlanetsAndGameOver()
        {
            var s = LineState.NewGame(0);
            s.Merges = 150;
            s.Earned = s.ShipNeed;
            var n = LineEscape.Escape(s);
            Assert.Equal(150, n.PastMerges);
            n.Merges = 49;
            n.OxygenLeft = 0;
            var r = LineRun.Abandon(LineOxygen.GameOver(n), 1);
            Assert.Equal(199, LineAchievements.TotalMerges(r));
            r.Merges = 1;
            Assert.Contains(LineAchievements.Check(r), a => a.Id == "ach_merges200");
        }

        [Fact]
        public void SaveRoundTripsAchievements()
        {
            var s = LineState.NewGame(3);
            LineAchievements.Check(s);
            s.PastMerges = 12;
            s.PlanetRetries = 2;
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(s.Achievements.OrderBy(x => x), back.Achievements.OrderBy(x => x));
            Assert.Equal(12, back.PastMerges);
            Assert.Equal(2, back.PlanetRetries);
            var d = LineSave.ToData(s);
            d.achievements.Add("nope");
            Assert.DoesNotContain("nope", LineSave.FromData(d).Achievements);
            var (done, total) = LineAchievements.Count(back);
            Assert.Equal(s.Achievements.Count, done);
            Assert.Equal(LineAchievements.All.Count, total);
        }

        [Fact]
        public void ListMatchesSharedDecisions_28Achievements_174Data()
        {
            // docs/shared-decisions.md: 実績28件・合計◈174 (#293。24件・146 に盤面の4件 2+6+8+12 を足した。Issue 本文の 25件・148 は #225 の前の数)
            Assert.Equal(28, LineAchievements.All.Count);
            Assert.Equal(174, LineAchievements.All.Sum(a => a.Reward));
            Assert.Equal(new[] { "ach_connected", "ach_adjacent", "ach_fill", "ach_shapes" },
                LineAchievements.All.Where(a => a.Group == LineAchievementGroup.Board).Select(a => a.Id));
            // 難しいほど多い
            var r = LineAchievements.All.Where(a => a.Group == LineAchievementGroup.Board).ToDictionary(a => a.Id, a => a.Reward);
            Assert.True(r["ach_connected"] < r["ach_adjacent"] && r["ach_adjacent"] < r["ach_fill"] && r["ach_fill"] < r["ach_shapes"]);
            // 脱出の仕方・段位の報酬は変えていない (◈2/5/10)
            Assert.Equal(new double[] { 2, 5, 10 }, new[] { "ach_tier5", "ach_tier8", "ach_tier10" }.Select(id => LineAchievements.Find(id).Reward));
        }

        [Fact]
        public void FirstMergeText_SaysSameShapeAndKind()
        {
            Assert.Equal("同じ形・同じ種類の設備を2台マージする", LineAchievements.Find("ach_merge1").Condition);
        }

        [Fact]
        public void CodexAchievementUsesTwelveSlots_AndStaysOnceDone()
        {
            Assert.Equal(12, LineCodex.Total);
            var s = LineState.NewGame();
            foreach (var k in LineCodex.Kinds)
                for (int r = 1; r <= LineUnit.MaxRarity; r++) s.Codex.Add(LineCodex.Key(k, r));
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_codex"); // 12枠で達成 (15枠のままなら届かない)
            Assert.Equal((12, 12), LineAchievements.Find("ach_codex").Progress(s));
            s.Codex.Clear(); // 図鑑が減っても、達成済みは取り消さない
            Assert.Empty(LineAchievements.Check(s));
            Assert.True(LineAchievements.Has(s, "ach_codex"));
        }

        [Fact]
        public void LegacySaveKeepsAchievementsMergesAndCodex()
        {
            // 版9の旧セーブ (#289の移行) でも、達成済みの実績・通算マージ数・図鑑は失われない
            var d = new LineSaveData { version = 9, planet = 2, bestTier = 4, merges = 30, pastMerges = 180 };
            d.achievements.AddRange(new[] { "ach_merge1", "ach_codex" });
            d.codex.AddRange(new[] { "Miner:1", "Smelter:2", "Port:3" });
            var s = LineSave.FromData(d);
            Assert.True(LineAchievements.Has(s, "ach_merge1"));
            Assert.True(LineAchievements.Has(s, "ach_codex")); // 図鑑が 2 枠でも取り消さない
            Assert.Equal(210, LineAchievements.TotalMerges(s));
            Assert.Contains("Miner:1", s.Codex);
            Assert.Contains("Smelter:2", s.Codex);
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_merges200");
        }

        [Fact]
        public void FrontierLevelsUnlock()
        {
            var s = LineState.NewGame(1);
            s.Escapes = 1;
            s.Frontier = 1e9;
            foreach (var n in LineFrontier.Nodes.Where(n => n.Requires == null && !n.Planned))
                while (LineFrontier.TryBuy(s, n.Id)) { }
            Assert.True(LineFrontier.LevelsBought(s) >= 10);
            s.FrontierTree[LineFrontier.Hull] = 10;
            s.FrontierTree[LineFrontier.Sale2] = 5;
            Assert.True(LineFrontier.LevelsBought(s) >= 20);
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_frontier20");
        }

        // ---- 段位 (Lv5・8・10) は全工程で (#293) ----

        private static LineState AllStagesAt(int tier, params string[] except)
        {
            var s = LineState.NewGame(0);
            foreach (var def in s.Layout.Stages)
                if (!except.Contains(def.Id)) s.Units[def.Id].Add(LineUnit.Make(tier, 0));
            return s;
        }

        [Fact]
        public void TierAchievementsNeedEveryStage_NotJustOneUnit()
        {
            var one = LineState.NewGame(0);
            one.Units["Mine"].Add(LineUnit.Make(10, 0)); // 変更前はこれ1台で Lv5・8・10 が全部取れた
            Assert.DoesNotContain(LineAchievements.Check(one), a => a.Id.StartsWith("ach_tier"));
            Assert.Equal((1, 4), LineAchievements.Find("ach_tier5").Progress(one));

            var three = AllStagesAt(10, "Assemble"); // 組立だけ届かない
            Assert.DoesNotContain(LineAchievements.Check(three), a => a.Id.StartsWith("ach_tier"));
            Assert.Equal((3, 4), LineAchievements.Find("ach_tier10").Progress(three));
        }

        [Theory]
        [InlineData(5, new[] { "ach_tier5" })]
        [InlineData(7, new[] { "ach_tier5" })]
        [InlineData(8, new[] { "ach_tier5", "ach_tier8" })]
        [InlineData(10, new[] { "ach_tier5", "ach_tier8", "ach_tier10" })]
        public void TierAchievementsUnlockInOrder_WhenEveryStageReaches(int tier, string[] expected)
        {
            var got = LineAchievements.Check(AllStagesAt(tier)).Select(a => a.Id).Where(id => id.StartsWith("ach_tier"));
            Assert.Equal(expected.OrderBy(x => x), got.OrderBy(x => x));
        }

        [Fact]
        public void TierAchievementsAlreadyDone_AreKept()
        {
            // 変更前の条件 (どれか1台) で取った人は、そのまま持っている (セーブ版は上げない)
            var s = LineState.NewGame(0);
            s.Achievements.Add("ach_tier5");
            s.Achievements.Add("ach_tier10");
            LineAchievements.Check(s);
            Assert.True(LineAchievements.Has(s, "ach_tier5"));
            Assert.True(LineAchievements.Has(LineSave.FromData(LineSave.ToData(s)), "ach_tier10"));
        }

        // ---- 通算マージ数: 強化 (Lv6 以上) も数える (現行のまま。#293) ----

        [Fact]
        public void UpgradeCountsAsAMerge()
        {
            var s = LineState.NewGame(0);
            foreach (var id in LineFrontier.TierCapNodes) s.FrontierTree[id] = 5; // 職人の上限 (Lv6 以上に強化できる)
            s.Units["Mine"] = new System.Collections.Generic.List<int> { LineUnit.Make(5, 0), LineUnit.Make(1, 0) };
            LineBoardOps.Reconcile(s);
            s.PastMerges = 4;
            Assert.Equal(0, LineAchievements.TotalMerges(s) - 4 - s.Merges);
            Assert.Equal(6, LineShop.TryUpgrade(s, "Mine", 5));
            Assert.Equal(1, s.Merges);
            Assert.Equal(5, LineAchievements.TotalMerges(s)); // 前の惑星まで 4 + 強化 1
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_merge1"); // 強化でも「はじめてのマージ」
        }

        // ---- 盤面の実績 (#293) ----

        private static readonly LineKind[] Kinds = { LineKind.Mine, LineKind.Smelt, LineKind.Process, LineKind.Assemble };

        private static string StageOf(LineState s, LineKind k) => s.Layout.Stages.First(d => d.Kind == k).Id;

        /// <summary>空の盤 (cols×rows) と空の Units から始める。</summary>
        private static LineState Empty(int cols = 6, int rows = 7)
        {
            var s = LineState.NewGame(0);
            s.Board = new LineBoard(cols, rows);
            s.Hand.Clear();
            foreach (var def in s.Layout.Stages) s.Units[def.Id].Clear();
            return s;
        }

        private static int Put(LineState s, LineKind kind, LineShape shape, int x, int y, int rot, int unit = 1)
        {
            int id = s.Board.Place(LineEquipment.FromUnit(kind, shape, unit), x, y, rot);
            Assert.True(id > 0, $"置けない: {kind} {shape} ({x},{y})");
            s.Units[StageOf(s, kind)].Add(unit);
            return id;
        }

        /// <summary>4工程 × 3台のドミノ。工程ごとに 1 行 (y=0〜3)、横に 3 台 (x=0,2,4)。上下の工程が接してつながる。</summary>
        private static LineState ThreePerStage()
        {
            var s = Empty();
            for (int row = 0; row < 4; row++)
                for (int i = 0; i < 3; i++) Put(s, Kinds[row], LineShape.Domino, i * 2, row, 0);
            return s;
        }

        [Fact]
        public void Connected_NeedsThreeActivePerStage_AndNothingCutOff()
        {
            var fresh = LineState.NewGame(0); // 開始直後から4工程はつながっている (それだけでは取れない)
            Assert.Empty(LineAchievements.Check(fresh));
            Assert.Equal((1, 3), LineAchievements.Find("ach_connected").Progress(fresh));

            var s = ThreePerStage();
            Assert.True(LineAchievements.Connected(s));
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_connected");

            // つながっていない台が1台でもあると取れない (採掘の1台を遠くへ)
            var cut = ThreePerStage();
            Put(cut, LineKind.Mine, LineShape.Domino, 0, 6, 0);
            Assert.False(LineAchievements.Connected(cut));
            Assert.DoesNotContain(LineAchievements.Check(cut), a => a.Id == "ach_connected");
        }

        [Fact]
        public void Fill_NeedsNoEmptyCell_AndIgnoresBlockedCells()
        {
            Assert.False(LineAchievements.BoardFilled(LineState.NewGame(0))); // 4台だけ
            var s = Empty(); // 6×7。横ドミノ 3台 × 7行 = 21台 で全マスが埋まる
            for (int y = 0; y < 7; y++)
                for (int i = 0; i < 3; i++) Put(s, Kinds[(y + i) % 4], LineShape.Domino, i * 2, y, 0);
            Assert.Equal((42, 42), LineAchievements.BoardCells(s));
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_fill");

            // 1台外すと空きができて届かない。その空きマスが使えないマス (ゴミなど) になれば、残りが全部埋まっていれば達成
            var t = Empty();
            for (int y = 0; y < 7; y++)
                for (int i = 0; i < 3; i++) if (!(y == 6 && i == 2)) Put(t, Kinds[(y + i) % 4], LineShape.Domino, i * 2, y, 0);
            Assert.False(LineAchievements.BoardFilled(t));
            Assert.Equal((40, 42), LineAchievements.BoardCells(t));
            // 使えないマスの印は、イベントが管理するもの (ゴミ・一点集中の外周) だと Reconcile が外すので、別の印 (7) で塞ぐ
            Assert.True(t.Board.Block(4, 6, 7) && t.Board.Block(5, 6, 7));
            Assert.True(LineAchievements.BoardFilled(t));
        }

        [Fact]
        public void Shapes_NeedEveryShapeOnTheBoard_HandDoesNotCount()
        {
            var s = Empty(16, 12);
            Assert.Equal(10, LineShapes.All.Length);
            int n = 0;
            foreach (var shape in LineShapes.All.Take(9))
            {
                var kind = Kinds[n++ % 4];
                bool placed = false;
                for (int y = 0; y < 12 && !placed; y += 4)
                    for (int x = 0; x < 12 && !placed; x += 4)
                        placed = s.Board.Place(LineEquipment.FromUnit(kind, shape, 1), x, y, 0) > 0;
                Assert.True(placed);
                s.Units[StageOf(s, kind)].Add(1);
            }
            Assert.Equal((9, 10), LineAchievements.Find("ach_shapes").Progress(s));
            Assert.DoesNotContain(LineAchievements.Check(s), a => a.Id == "ach_shapes");

            Put(s, LineKind.Mine, LineShapes.All[9], 12, 8, 0); // 10種類目 (9種類は 4マスおきの枠に置いた)
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_shapes");
        }
        /// <summary>
        /// 5台が隣接ボーナス +30% (同じ工程の別の設備が 3 台以上接する) になる置き方 (9×9 の盤。採掘 7・精錬 4・加工 3・組立 3 台)。
        /// 盤を探索して見つけた。実際に届く配置があることの確かめ (形は向きを回して、書いたマスに合う置き方を探す)。
        /// </summary>
        private static readonly (LineKind kind, LineShape shape, string cells)[] MasterLayout =
        {
            (LineKind.Mine, LineShape.Domino, "3,3 4,3"),
            (LineKind.Mine, LineShape.I3, "5,3 6,3 7,3"),
            (LineKind.Mine, LineShape.Z4, "2,0 3,0 3,1 4,1"),
            (LineKind.Mine, LineShape.I4, "2,4 3,4 4,4 5,4"),
            (LineKind.Mine, LineShape.O4, "6,4 6,5 7,4 7,5"),
            (LineKind.Mine, LineShape.Domino, "8,4 8,5"),
            (LineKind.Mine, LineShape.I3, "2,1 2,2 2,3"),
            (LineKind.Smelt, LineShape.Domino, "4,2 5,2"),
            (LineKind.Smelt, LineShape.I4, "1,3 1,4 1,5 1,6"),
            (LineKind.Smelt, LineShape.L3, "5,1 6,0 6,1"),
            (LineKind.Smelt, LineShape.I3, "6,6 7,6 8,6"),
            (LineKind.Process, LineShape.L3, "2,5 2,6 3,6"),
            (LineKind.Process, LineShape.I3, "6,2 7,2 8,2"),
            (LineKind.Process, LineShape.S4, "4,5 4,6 5,6 5,7"),
            (LineKind.Assemble, LineShape.I4, "4,8 5,8 6,8 7,8"),
            (LineKind.Assemble, LineShape.I4, "1,7 2,7 3,7 4,7"),
            (LineKind.Assemble, LineShape.Domino, "7,0 7,1"),
        };

        private static LineState FiveMasters()
        {
            var s = Empty(9, 9);
            foreach (var (kind, shape, text) in MasterLayout)
            {
                var want = text.Split(' ').Select(c => { var p = c.Split(','); return (x: int.Parse(p[0]), y: int.Parse(p[1])); }).OrderBy(c => c.y).ThenBy(c => c.x).ToList();
                int id = 0;
                for (int rot = 0; rot < 4 && id == 0; rot++)
                {
                    var cells = LineShapes.Cells(shape, rot);
                    var first = cells.OrderBy(c => c.Y).ThenBy(c => c.X).First();
                    int ox = want[0].x - first.X, oy = want[0].y - first.Y;
                    var got = cells.Select(c => (x: c.X + ox, y: c.Y + oy)).OrderBy(c => c.y).ThenBy(c => c.x).ToList();
                    if (got.SequenceEqual(want)) id = s.Board.Place(LineEquipment.FromUnit(kind, shape, 1), ox, oy, rot);
                }
                Assert.True(id > 0, $"置けない: {kind} {shape} {text}");
                s.Units[StageOf(s, kind)].Add(1);
            }
            return s;
        }

        [Fact]
        public void Adjacent_NeedsFiveMastersAtMaxBonus()
        {
            Assert.Equal(0, LineAchievements.MaxBonusCount(LineState.NewGame(0)));
            var s = FiveMasters();
            Assert.True(LineAchievements.MaxBonusCount(s) >= 5, $"+30% の台 {LineAchievements.MaxBonusCount(s)}");
            Assert.Contains(LineAchievements.Check(s), a => a.Id == "ach_adjacent");

            // 1台外すと 5台に届かなくなる (外した台は数えず、まわりの台のボーナスも下がる)
            var t = FiveMasters();
            var master = t.Board.Pieces.First(p => LineAdjacency.NeighborCount(t, p.Id) >= 3);
            t.Board.Remove(master.Id);
            t.Units[StageOf(t, master.Equipment.Kind)].Remove(master.Equipment.Unit);
            Assert.True(LineAchievements.MaxBonusCount(t) < 5);
            Assert.DoesNotContain(LineAchievements.Check(t), a => a.Id == "ach_adjacent");
        }
    }
}

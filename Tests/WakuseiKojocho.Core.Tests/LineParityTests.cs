using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// 新核の C# (Core/Line) と Tools/line_sim.py の照合。Fixtures/line_parity_expected.json は
    /// python3 Tools/line_sim.py --parity が作る (CI はテスト前に作り直す)。同じ手順 (買う・マージ・ツリー) を再生して、結果を比べる。
    /// </summary>
    public class LineParityTests
    {
        public static IEnumerable<object[]> Scenarios()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath()));
            foreach (var sc in doc.RootElement.GetProperty("scenarios").EnumerateArray())
                yield return new object[] { sc.GetProperty("name").GetString() };
        }

        private static bool AutoPlaced(LineState s)
        {
            LineBoardOps.AutoPlaceHand(s);
            return true;
        }

        private static string FixturePath()
            => Path.Combine(AppContext.BaseDirectory, "Fixtures", "line_parity_expected.json");

        [Theory]
        [MemberData(nameof(Scenarios))]
        public void CoreMatchesLineSim(string name)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath()));
            JsonElement sc = default;
            foreach (var e in doc.RootElement.GetProperty("scenarios").EnumerateArray())
                if (e.GetProperty("name").GetString() == name) sc = e;

            string layoutId = sc.TryGetProperty("layout", out var lay) ? lay.GetString() : "iron";
            var layout = LineLayouts.Find(layoutId);
            Assert.NotNull(layout);
            int planet = sc.TryGetProperty("planet", out var pl) ? pl.GetInt32() : 0;
            var s = LineState.NewGame(planet, layout);
            s.Credits = sc.GetProperty("credits").GetDouble();
            // 盤の広さの制限は外して比べる (line_sim.py は台数の近似。形のはまり具合は LineBoardTests が確かめる)
            s.Board = new LineBoard(30, 30);
            s.AssumeConnected = true; // line_sim.py の遊び手は「最適に置く」前提で台数だけを数える (つながりの判定そのものは LineAdjacencyTests が確かめる。Issue #281)
            s.ShapeOverride = LineShape.Domino; // line_sim.py はマージの形を見ない (同じ形にそろえて比べる。形が合う条件は LineBoardTests)
            LineBoardOps.Reconcile(s);
            double dt = sc.GetProperty("dt").GetDouble();
            int steps = sc.GetProperty("steps").GetInt32();
            var actions = new List<(int at, string kind, string arg)>();
            foreach (var a in sc.GetProperty("actions").EnumerateArray())
                actions.Add((a.GetProperty("at").GetInt32(), a.GetProperty("kind").GetString(), a.GetProperty("arg").GetString()));

            var ok = new List<bool>();
            for (int i = 0; i < steps; i++)
            {
                foreach (var (at, kind, arg) in actions)
                {
                    if (at != i) continue;
                    ok.Add(kind switch
                    {
                        // 買うと手持ちに入る (#280)。line_sim.py の遊び手は買ったらすぐ置くので、ここでも置く
                        "buy" => LineShop.TryBuy(s, arg) & AutoPlaced(s),
                        "direct" => LineShop.TryBuyDirect(s, arg) & AutoPlaced(s),
                        "merge" => LineShop.TryMerge(s, arg) > 0,
                        _ => LineTree.TryBuy(s, arg)
                    });
                }
                LineSim.Tick(s, dt);
            }

            var exp = sc.GetProperty("expected");
            Near(exp.GetProperty("credits").GetDouble(), s.Credits, "credits");
            Near(exp.GetProperty("shipped").GetDouble(), s.Shipped, "shipped");
            Near(exp.GetProperty("earned").GetDouble(), s.Earned, "earned");
            foreach (var b in exp.GetProperty("buffer").EnumerateObject())
                Near(b.Value.GetDouble(), s.Stock(b.Name), "buffer " + b.Name);
            foreach (var u in exp.GetProperty("units").EnumerateObject())
            {
                var want = new List<int>();
                foreach (var t in u.Value.EnumerateArray()) want.Add(t.GetInt32());
                Assert.Equal(want, LineShop.Tiers(s, u.Name));
            }
            var wantOk = new List<bool>();
            foreach (var o in exp.GetProperty("ok").EnumerateArray()) wantOk.Add(o.GetBoolean());
            Assert.Equal(wantOk, ok);
            Assert.Equal(exp.GetProperty("bottleneck").GetString(), LineAnalysis.Bottleneck(s));
        }

        [Fact]
        public void ShapeTableMatchesLineSim()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath()));
            var sh = doc.RootElement.GetProperty("shapes");
            foreach (var w in sh.GetProperty("weights").EnumerateArray())
                Assert.Equal(w.GetProperty("weight").GetInt32(), LineShapes.Weight((LineShape)w.GetProperty("shape").GetInt32()));
            Assert.Equal(LineShapes.All.Length, sh.GetProperty("weights").GetArrayLength());
            foreach (var p in sh.GetProperty("picks").EnumerateArray())
            {
                double u = p.GetProperty("u").GetDouble();
                Assert.Equal(p.GetProperty("shape").GetInt32(), (int)LineShapes.Pick(u));
                var rare = p.GetProperty("rare"); // レア度 1〜3 の偏り (Issue #286)
                for (int r = 1; r <= 3; r++) Assert.Equal(rare[r - 1].GetInt32(), (int)LineShapes.Pick(u, r));
            }
        }

        private static void Near(double expected, double actual, string what)
        {
            double tol = 1e-6 * Math.Max(1.0, Math.Abs(expected));
            Assert.True(Math.Abs(expected - actual) <= tol, $"{what}: 期待 {expected} / 実際 {actual}");
        }
    }
}

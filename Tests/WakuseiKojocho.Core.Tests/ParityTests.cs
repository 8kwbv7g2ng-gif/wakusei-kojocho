using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// C# Core と Tools/balance_sim.py のパリティ (一致) テスト。
    /// Fixtures/parity_expected.json は Tools/parity_scenario.py が作る (CI はテスト前に作り直す)。
    /// シミュレーションの隣接ボーナスは平均値の近似なので、Python 側は ADJ_FACTOR=1.0、
    /// C# 側は隣接ボーナスが付かない櫛形レイアウトで比べる。
    /// </summary>
    public class ParityTests
    {
        public static IEnumerable<object[]> Scenarios()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath()));
            foreach (var sc in doc.RootElement.GetProperty("scenarios").EnumerateArray())
                yield return new object[] { sc.GetProperty("name").GetString() };
        }

        private static string FixturePath()
            => Path.Combine(AppContext.BaseDirectory, "Fixtures", "parity_expected.json");

        private static JsonElement Find(JsonDocument doc, string name)
        {
            foreach (var sc in doc.RootElement.GetProperty("scenarios").EnumerateArray())
                if (sc.GetProperty("name").GetString() == name) return sc;
            throw new ArgumentException(name);
        }

        [Theory]
        [MemberData(nameof(Scenarios))]
        public void CoreMatchesBalanceSim(string name)
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(FixturePath()));
            var sc = Find(doc, name);

            var s = TestWorld.Empty(planet: sc.GetProperty("planet").GetInt32());
            var list = new List<(FacilityKind, ResourceId, int)>();
            foreach (var f in sc.GetProperty("facilities").EnumerateArray())
                list.Add((Enum.Parse<FacilityKind>(f.GetProperty("kind").GetString()),
                          Enum.Parse<ResourceId>(f.GetProperty("recipe").GetString()),
                          f.GetProperty("level").GetInt32()));
            bool belts = sc.GetProperty("belts").GetBoolean();
            TestWorld.Comb(s, list, connect: belts);
            // 第4弾のツリーの新しいノード (路線名 -> 段)。C# は段ごとのノード "<路線名>_<段>" を持つ
            if (sc.TryGetProperty("tree", out var tree))
                foreach (var kv in tree.EnumerateObject())
                    for (int lv = 1; lv <= kv.Value.GetInt32(); lv++)
                        s.PlanetTree[$"{kv.Name}_{lv}"] = 1;

            double dt = sc.GetProperty("dt").GetDouble();
            int steps = sc.GetProperty("steps").GetInt32();
            TestWorld.RunOnline(s, dt, steps);

            var exp = sc.GetProperty("expected");
            var expectedInv = new Dictionary<ResourceId, double>();
            foreach (var kv in exp.GetProperty("inventory").EnumerateObject())
                expectedInv[Enum.Parse<ResourceId>(kv.Name)] = kv.Value.GetDouble();

            foreach (ResourceId id in Enum.GetValues(typeof(ResourceId)))
            {
                double want = expectedInv.TryGetValue(id, out var v) ? v : 0;
                AssertClose(want, s.Get(id), $"{name}: inventory {id}");
            }
            AssertClose(exp.GetProperty("shipped_hull").GetDouble(), s.ShippedHullPanels, $"{name}: shipped hull");
            AssertClose(exp.GetProperty("shipped_rocket").GetDouble(), s.ShippedRocketParts, $"{name}: shipped rocket");
            AssertClose(exp.GetProperty("shipped_cold_hull").GetDouble(), s.ShippedColdHullPanels, $"{name}: shipped cold hull");
            AssertClose(exp.GetProperty("shipped_heat_rocket").GetDouble(), s.ShippedHeatRocketParts, $"{name}: shipped heat rocket");
            AssertClose(exp.GetProperty("shipped_total").GetDouble(), s.TotalShippedProducts, $"{name}: shipped total");
            AssertClose(exp.GetProperty("credits").GetDouble(), s.Credits, $"{name}: credits");
            AssertClose(exp.GetProperty("parts_produced").GetDouble(), s.TotalPartsProduced, $"{name}: parts produced");
            // 収取場所に貯まっている数 (レシピごとの合計)
            var expectedStock = new Dictionary<ResourceId, double>();
            foreach (var kv in exp.GetProperty("stock").EnumerateObject())
                expectedStock[Enum.Parse<ResourceId>(kv.Name)] = kv.Value.GetDouble();
            var stock = new Dictionary<ResourceId, double>();
            foreach (var kv in s.Facilities)
                if (kv.Value.Recipe.HasValue && kv.Value.Stock > 0)
                    stock[kv.Value.Recipe.Value] = (stock.TryGetValue(kv.Value.Recipe.Value, out var st) ? st : 0) + kv.Value.Stock;
            foreach (ResourceId id in Enum.GetValues(typeof(ResourceId)))
                AssertClose(expectedStock.TryGetValue(id, out var es) ? es : 0, stock.TryGetValue(id, out var cs) ? cs : 0, $"{name}: stock {id}");
        }

        private static void AssertClose(double expected, double actual, string what)
        {
            double tol = 1e-6 * Math.Max(1.0, Math.Abs(expected));
            Assert.True(Math.Abs(expected - actual) <= tol, $"{what}: C# {actual} vs Python {expected}");
        }
    }
}

using System.Linq;
using System.Text.Json;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// セーブ方針 (版6): 船の必要数は「惑星を始めた時点」の計算式で確定し、その惑星の間ずっと使う。
    /// 計算式の定数はコンパイル時の定数なのでテストの中では変えられない。代わりに
    /// 「今の式と違う確定値を持つセーブ」(= 式を変える前に始めた惑星) を作り、確定値が使われ続けることを確かめる。
    /// </summary>
    public class ShipRequirementLockTests
    {
        private static readonly JsonSerializerOptions Opt = new JsonSerializerOptions { IncludeFields = true };
        private static GameState Load(string json) => SaveFormat.FromData(JsonSerializer.Deserialize<SaveData>(json, Opt));

        private static GameState NewGame()
        {
            var s = new GameState();
            PlanetSetup.InitNewGame(s);
            return s;
        }

        [Fact]
        public void NewGame_LocksCurrentFormula()
        {
            var s = NewGame();
            Assert.Equal(FactorySim.ShipRequirementFormula(0), s.PlanetShipBase, 6);
            Assert.Equal(FactorySim.ExclusivePartShare, s.PlanetExclusiveShare, 6);
            Assert.Equal(FactorySim.BaseShipRequirement, FactorySim.ShipRequirement(s), 6);
        }

        [Fact]
        public void Escape_LocksNextPlanetsFormula()
        {
            var s = NewGame();
            s.ShippedRocketParts = s.ShippedHullPanels = 1e9;
            s.PlanetShipBase = 12345; // 式を変える前に始めた惑星だったとしても
            Assert.True(FactorySim.Escape(s) >= 0);
            Assert.Equal(1, s.PlanetIndex);
            // 次の惑星は脱出した時点の式で確定し直す
            Assert.Equal(FactorySim.ShipRequirementFormula(1), s.PlanetShipBase, 6);
            Assert.Equal(FactorySim.ExclusivePartShare, s.PlanetExclusiveShare, 6);
        }

        [Fact]
        public void Version5Save_LocksTodaysFormula_AndUpgradesToVersion6()
        {
            var s = Load("{\"version\":5,\"gridSize\":6,\"planetIndex\":2,\"shippedRocketParts\":900,\"shippedHullPanels\":1400,\"facilities\":[],\"veins\":[]}");
            Assert.Equal(FactorySim.ShipRequirementFormula(2), s.PlanetShipBase, 6);
            Assert.Equal(FactorySim.ExclusivePartShare, s.PlanetExclusiveShare, 6);
            Assert.Equal(900, s.ShippedRocketParts); // 出荷済みはそのまま
            var d = SaveFormat.ToData(s);
            Assert.True(d.version >= 6); // 確定値の欄を持つ版 (今の版) で書く
            Assert.Equal(SaveFormat.CurrentVersion, d.version);
            Assert.Equal(s.PlanetShipBase, d.planetShipBase, 6);
            Assert.Equal(s.PlanetExclusiveShare, d.planetExclusiveShare, 6);
        }

        [Fact]
        public void LockedValue_SurvivesSaveRoundTrip_EvenIfFormulaDiffers()
        {
            // 版6のセーブ: 惑星1を「必要数の基準 10,000・専用部品 25%」の式の頃に始めた
            var s = Load("{\"version\":6,\"gridSize\":6,\"planetIndex\":1,\"planetShipBase\":10000,\"planetExclusiveShare\":0.25,\"facilities\":[],\"veins\":[]}");
            Assert.NotEqual(10000.0, FactorySim.ShipRequirementFormula(1));
            Assert.Equal(10000, FactorySim.ShipRequirement(s), 6); // 今の式 (19,200) ではなく確定値
            var back = SaveFormat.FromData(SaveFormat.ToData(s));
            Assert.Equal(10000, back.PlanetShipBase, 6);
            Assert.Equal(0.25, back.PlanetExclusiveShare, 6);
            Assert.Equal(10000, back.Clone().PlanetShipBase, 6);
        }

        [Fact]
        public void EscapeDevelopmentAndBreakdown_UseLockedValue()
        {
            var s = Load("{\"version\":6,\"gridSize\":6,\"planetIndex\":1,\"planetShipBase\":10000,\"planetExclusiveShare\":0.25,\"facilities\":[],\"veins\":[]}");
            // 内訳: 船体側は 10,000 のうち 25% = 2,500 が耐寒船体パネル (惑星1はロケット側に専用部品なし)
            var parts = FactorySim.ShipRequirementBreakdown(s);
            Assert.Equal(new[] { ResourceId.RocketPart, ResourceId.HullPanel, ResourceId.ColdHullPanel }, parts.Select(p => p.Part).ToArray());
            Assert.Equal(10000, parts[0].Need, 6);
            Assert.Equal(7500, parts[1].Need, 6);
            Assert.Equal(2500, parts[2].Need, 6);

            // 確定値ちょうど出荷すれば脱出できる (今の式の 19,200 には届いていなくても)
            s.ShippedRocketParts = 10000; s.ShippedHullPanels = 7500; s.ShippedColdHullPanels = 2499;
            Assert.False(FactorySim.CanEscape(s));
            Assert.True(FactorySim.DevelopmentRate(s) < 1.0);
            s.ShippedColdHullPanels = 2500;
            Assert.True(FactorySim.CanEscape(s));
            Assert.Equal(1.0, FactorySim.DevelopmentRate(s), 6);
        }

        [Fact]
        public void FrontierDiscount_StillAppliesMidPlanet()
        {
            // ツリー「船体設計の最適化」はプレイヤーの購入なので、確定値に掛けてすぐ効く (従来どおり)
            var s = NewGame();
            double before = FactorySim.ShipRequirement(s);
            s.FrontierUpgrades["ship_optimization"] = 2;
            Assert.Equal(before * 0.96 * 0.96, FactorySim.ShipRequirement(s), 6);
            Assert.Equal(FactorySim.BaseShipRequirement, s.PlanetShipBase, 6); // 確定値そのものは変わらない
        }

        [Fact]
        public void MissingLock_IsFilledOnLoad()
        {
            // 版6なのに確定値が欠けている (手で書き換えた等) ときも、現行の式で確定する
            var s = Load("{\"version\":6,\"gridSize\":6,\"planetIndex\":3,\"facilities\":[],\"veins\":[]}");
            Assert.Equal(FactorySim.ShipRequirementFormula(3), s.PlanetShipBase, 6);
            Assert.Equal(FactorySim.ExclusivePartShare, s.PlanetExclusiveShare, 6);
        }
    }
}

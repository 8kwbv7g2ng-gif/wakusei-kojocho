using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>ステータスの「効いている効果」の一覧 (LineEffects)。</summary>
    public class LineEffectsTests
    {
        private static LineState Mid()
        {
            var s = LineDemo.MidGame(1);
            s.Credits = 5000;
            s.Boosts.Clear();
            return s;
        }

        [Fact]
        public void PlanetSong_ShowsATimelessRowWhileSongNextIsSet()
        {
            var s = Mid();
            Assert.DoesNotContain(LineEffects.Active(s), r => r.Key == "song");
            s.SongNext = true;
            var row = LineEffects.Active(s).Single(r => r.Key == "song");
            Assert.True(row.Timeless);
            Assert.False(row.Bad);
            Assert.Equal("次のショップが全部レア", row.Detail);
            s.SongNext = false;
            Assert.DoesNotContain(LineEffects.Active(s), r => r.Key == "song");
        }

        [Fact]
        public void NoTimedBoosts_NoBoostRows()
        {
            var s = Mid();
            var rows = LineEffects.Active(s);
            Assert.DoesNotContain(rows, r => r.Key == LineItems.LineBoost || r.Key.StartsWith("cv_"));
            Assert.Empty(LineEffects.Active(null));
        }

        [Fact]
        public void UsedLineBoost_ShowsRowWithTimeLeft()
        {
            var s = Mid();
            LineItems.Add(s, LineItems.LineBoost);
            Assert.True(LineItems.TryUse(s, LineItems.LineBoost));
            var row = LineEffects.Active(s).Single(r => r.Key == LineItems.LineBoost);
            Assert.False(row.Bad);
            Assert.Equal("×2", row.Badge);
            Assert.True(row.Left > 0);
            Assert.Equal(LineItems.BoostSeconds, row.Total, 6);
        }

        [Fact]
        public void ConvoyGoods_ShowNameAndDetail()
        {
            var s = Mid();
            s.Boosts["cv_boost"] = 42;
            s.Boosts["cv_sale"] = 18;
            var rows = LineEffects.Active(s);
            var a = rows.Single(r => r.Key == "cv_boost");
            Assert.Equal("全工程ブースト", a.Name);
            Assert.Equal("+30", a.Badge);
            Assert.Equal(42, a.Left, 6);
            Assert.Equal(60, a.Total, 6);
            // 残りの短い順
            Assert.True(rows.FindIndex(r => r.Key == "cv_sale") < rows.FindIndex(r => r.Key == "cv_boost"));
        }

        [Fact]
        public void BadEffectsComeFirst()
        {
            var s = Mid();
            s.Boosts["cv_boost"] = 5;
            LineEvents.StartFault(s, s.Layout.Stages[0].Id, LineFaultKind.Jam);
            var rows = LineEffects.Active(s);
            Assert.True(rows[0].Bad);
            Assert.Contains(rows, r => r.Key == "fault" && r.Name.Contains("詰まり"));
        }

        [Fact]
        public void TwoPhaseGoods_SwitchToBadAfterThePlus()
        {
            var s = Mid();
            s.Boosts["sh_oil"] = 80;
            var good = LineEffects.Active(s).Single(r => r.Key == "sh_oil");
            Assert.False(good.Bad);
            Assert.Equal(60, good.Left, 6);
            s.Boosts["sh_oil"] = 10;
            var bad = LineEffects.Active(s).Single(r => r.Key == "sh_oil");
            Assert.True(bad.Bad);
            Assert.Equal(10, bad.Left, 6);
        }

        [Fact]
        public void ActiveSpecialEvent_IsListed()
        {
            var s = Mid();
            LineSpecial.Start(s, "comet");
            while (s.SpecialPhase == LineSpecialPhase.Notice) LineSpecial.Advance(s, 1);
            var row = LineEffects.Active(s).Single(r => r.Key == "sp:comet");
            Assert.Equal("彗星接近", row.Name);
            Assert.Contains("+50%", row.Detail);
            Assert.False(row.Bad);
        }

        [Fact]
        public void ReadingTheList_DoesNotChangeState()
        {
            var s = Mid();
            s.Boosts["cv_guard"] = 100;
            s.Boosts["chain:unknown"] = 3; // 連鎖の勢いを持っていなければ出さない
            var before = s.Boosts.Count;
            var rows = LineEffects.Active(s);
            Assert.Equal(before, s.Boosts.Count);
            Assert.DoesNotContain(rows, r => r.Key == "chain:unknown");
            Assert.Contains(rows, r => r.Key == "cv_guard");
        }

        // ---- 闇市の行 (Issue #271 の決定 2) ----

        [Fact]
        public void BlackMarket_NothingBought_NoRow()
        {
            var s = LineDemo.MidGame(1);
            Assert.DoesNotContain(LineEffects.Active(s), r => r.Key == "bm");
        }

        [Fact]
        public void BlackMarket_OneGood_IsARedRowForThePlanet()
        {
            var s = LineDemo.MidGame(1);
            s.Black.Add("bm_crane");
            s.BlackStage = s.Layout.Stages[0].Id;
            var row = LineEffects.Active(s).Single(r => r.Key == "bm");
            Assert.True(row.Bad);
            Assert.Equal("闇市の困りもの", row.Name);
            Assert.Equal("惑星中", row.LeftText);
            Assert.Equal("×1", row.Badge);
            Assert.Contains(s.Layout.Stages[0].Name, row.Detail);
        }

        [Fact]
        public void BlackMarket_TwoOfTheSameTag_FlipsToTealReversalOne_ThreeIsTwo()
        {
            var s = LineDemo.MidGame(1);
            s.BlackStage = s.Layout.Stages[0].Id;
            s.Black.AddRange(new[] { "bm_crane", "bm_fan", "bm_crane" });
            var row = LineEffects.Active(s).Single(r => r.Key == "bm");
            Assert.False(row.Bad);
            Assert.Equal("逆手 I", row.Name);
            Assert.Equal("I", row.Badge);
            Assert.Contains("故障", row.Detail);
            s.Black.Add("bm_crane");
            row = LineEffects.Active(s).Single(r => r.Key == "bm");
            Assert.Equal("逆手 II", row.Name);
            Assert.Equal(LineSpecial.ReversalText("故障", 3), row.Detail.Substring(row.Detail.IndexOf('」') + 1));
        }

        [Fact]
        public void NormalRows_HaveNoLeftText()
        {
            var s = LineDemo.MidGame(1);
            s.Boosts[LineItems.LineBoost] = 30;
            Assert.All(LineEffects.Active(s), r => Assert.Null(r.LeftText));
        }
    }
}

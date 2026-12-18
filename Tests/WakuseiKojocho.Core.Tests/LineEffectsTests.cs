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
    }
}

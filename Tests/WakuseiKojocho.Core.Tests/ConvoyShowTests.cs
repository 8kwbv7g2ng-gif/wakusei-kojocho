using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using WakuseiKojocho.Core.Bgm;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>商船団の専用演出の「ルールと時間」(Issue #266)。前兆・船の位置・旋律の表・品物が効く列。</summary>
    public class ConvoyShowTests
    {
        private static LineState Mid()
        {
            var s = LineDemo.MidGame(1);
            s.Credits = 5000;
            return s;
        }

        [Fact]
        public void Convoy_OmenSixSecondsThenTheOldFlow()
        {
            var s = Mid();
            LineSpecial.Start(s, "convoy");
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.Equal(6.0, s.SpecialLeft, 6);
            Assert.False(LineSpecial.Accept(s)); // 前兆のあいだは店を開けない
            Assert.True(LineSpecial.IsOmen(s, "convoy"));
            Assert.False(LineSpecial.Advance(s, 5.9));
            Assert.Equal(LineSpecialPhase.Omen, s.SpecialPhase);
            Assert.True(LineSpecial.Advance(s, 0.2)); // 段階が変わった
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.Equal(30.0, s.SpecialLeft, 6); // 札の 30 秒は前兆が終わってから数える
            Assert.True(LineSpecial.Accept(s));
            Assert.Equal(LineSpecialPhase.Open, s.SpecialPhase);
        }

        [Fact]
        public void Convoy_OmenOnlyForConvoy_OtherShopsKeepTheirWindow()
        {
            Assert.Equal(LineSpecial.ConvoyOmenSeconds, LineSpecial.Find("convoy").Omen, 6);
            foreach (var d in LineSpecial.All.Where(d => d.Kind == LineSpecialKind.Shop && d.Id != "convoy" && d.Id != "blackmarket")) Assert.Equal(0, d.Omen); // 闇市は別の前兆を持つ
            var s = Mid();
            LineSpecial.Start(s, "shady");
            Assert.Equal(LineSpecialPhase.Notice, s.SpecialPhase);
            Assert.Equal(25, s.SpecialLeft, 6);
        }

        [Fact]
        public void Convoy_OmenResumesFromTheRemainingTimeAfterSaveAndLoad()
        {
            var s = Mid();
            LineSpecial.Start(s, "convoy");
            LineSpecial.Advance(s, 2.5);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(LineSpecialPhase.Omen, back.SpecialPhase);
            Assert.Equal("convoy", back.SpecialId);
            Assert.Equal(3.5, back.SpecialLeft, 6);
            Assert.Equal(2.5, ConvoyShow.OmenElapsed(back), 6);
            LineSpecial.Advance(back, 3.6);
            Assert.Equal(LineSpecialPhase.Notice, back.SpecialPhase);
        }

        [Fact]
        public void Convoy_OmenWithBrokenTimeFallsBackToTheFullOmen()
        {
            var s = Mid();
            LineSpecial.Start(s, "convoy");
            var d = LineSave.ToData(s);
            d.specialLeft = 0;
            Assert.Equal(LineSpecial.ConvoyOmenSeconds, LineSave.FromData(d).SpecialLeft, 6);
            d.specialLeft = 500;
            Assert.Equal(LineSpecial.ConvoyOmenSeconds, LineSave.FromData(d).SpecialLeft, 6);
        }

        [Fact]
        public void Convoy_ShipPositionComesFromTheRemainingTime_SameAfterReload()
        {
            var s = Mid();
            LineSpecial.Start(s, "convoy");
            LineSpecial.Advance(s, LineSpecial.ConvoyOmenSeconds);
            Assert.Equal(0, ConvoyShow.Elapsed(s), 6);
            LineSpecial.Advance(s, 12.25);
            Assert.Equal(12.25, ConvoyShow.Elapsed(s), 6);
            double before = ConvoyShow.Distance(ConvoyShow.Elapsed(s), -1);
            var back = LineSave.FromData(LineSave.ToData(s));
            Assert.Equal(before, ConvoyShow.Distance(ConvoyShow.Elapsed(back), -1), 6);
            // 前兆・ほかのイベントでは経過は無い
            Assert.Equal(-1, ConvoyShow.Elapsed(Mid()));
            Assert.Equal(-1, ConvoyShow.OmenElapsed(s));
        }

        [Fact]
        public void Convoy_DistanceFastAtFirstThenEightyFivePerSecondThenAccelerates()
        {
            Assert.Equal(0, ConvoyShow.Distance(0, -1), 6);
            Assert.Equal(520 + 85 * 3, ConvoyShow.Distance(3, -1), 6); // 入るのは最初の 3 秒
            Assert.Equal(85.0, ConvoyShow.Distance(20, -1) - ConvoyShow.Distance(19, -1), 6);
            double prev = -1;
            for (double t = 0; t <= 35; t += 0.25)
            {
                double d = ConvoyShow.Distance(t, 27);
                Assert.True(d >= prev);
                prev = d;
            }
            // 出発の 1 秒後は、出発しないときより大きく進んでいる (210·t²)
            Assert.Equal(210.0, ConvoyShow.Distance(28, 27) - ConvoyShow.Distance(28, -1), 6);
            Assert.Equal(210.0 * 3.5 * 3.5, ConvoyShow.Distance(27 + ConvoyShow.DepartSeconds, 27) - ConvoyShow.Distance(27 + ConvoyShow.DepartSeconds, -1), 6);
        }

        [Fact]
        public void Convoy_LeaveTime_BuyWaitsOneSecondLaterNeverPastTwentySeven()
        {
            Assert.Equal(10.0, ConvoyShow.LeaveAtOnDismiss(10, false), 6);
            Assert.Equal(11.0, ConvoyShow.LeaveAtOnDismiss(10, true), 6);
            Assert.Equal(27.0, ConvoyShow.LeaveAtOnDismiss(29, true), 6);
            Assert.Equal(27.0, ConvoyShow.LeaveAtOnDismiss(29, false), 6);
        }

        [Fact]
        public void Convoy_MelodyBeatsAreSortedAndFitInTheLoop()
        {
            var m = ConvoyShow.MelodyBeats;
            Assert.Equal(38, m.Length);
            for (int i = 1; i < m.Length; i++) Assert.True(m[i] > m[i - 1]);
            Assert.True(m[m.Length - 1] * ConvoyShow.Beat < ConvoyShow.LoopSeconds);
            Assert.Equal(2.0, ConvoyShow.MelodyTime(0, 0), 6);
            Assert.Equal(2.0 + 16.0 + 0.5, ConvoyShow.MelodyTime(1, 1), 6);
        }

        /// <summary>画面の荷の粒の時刻 (Core の表) が、曲を作る Python の MELODY_BEATS と同じこと (CV_MEL と Python の一致)。</summary>
        [Fact]
        public void Convoy_MelodyBeatsMatchTheBgmScript()
        {
            string dir = AppContext.BaseDirectory;
            string path = null;
            for (int i = 0; i < 10 && dir != null; i++, dir = Path.GetDirectoryName(dir))
            {
                string p = Path.Combine(dir, "Tools", "bgm-proto", "make_bgm_convoy.py");
                if (File.Exists(p)) { path = p; break; }
            }
            Assert.NotNull(path);
            string src = File.ReadAllText(path);
            var block = Regex.Match(src, @"MELODY_BEATS\s*=\s*\[(.*?)\n\]", RegexOptions.Singleline);
            Assert.True(block.Success);
            var beats = Regex.Matches(block.Groups[1].Value, @"\(\s*([0-9.]+)\s*,\s*\d+\s*,\s*[0-9.]+\s*\)")
                .Select(x => double.Parse(x.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(ConvoyShow.MelodyBeats, beats);
        }

        [Fact]
        public void Convoy_OmenTimesMatchTheBgmScript()
        {
            string dir = AppContext.BaseDirectory;
            string path = null;
            for (int i = 0; i < 10 && dir != null; i++, dir = Path.GetDirectoryName(dir))
            {
                string p = Path.Combine(dir, "Tools", "bgm-proto", "make_bgm_convoy.py");
                if (File.Exists(p)) { path = p; break; }
            }
            Assert.NotNull(path);
            string src = File.ReadAllText(path);
            var beacons = Regex.Match(src, @"OM_BEACONS\s*=\s*\[([^\]]*)\]").Groups[1].Value.Split(',')
                .Select(x => double.Parse(x.Trim(), System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(ConvoyShow.OmenBeacons, beacons);
            var horns = Regex.Matches(Regex.Match(src, @"OM_HORNS\s*=\s*\[([^\]]*)\]").Groups[1].Value, @"\(\s*([0-9.]+)\s*,")
                .Select(x => double.Parse(x.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            Assert.Equal(ConvoyShow.OmenHornTimes, horns);
            Assert.Equal(10, beacons.Length);
        }

        [Fact]
        public void Convoy_MainPositionLoopsFrom2To18()
        {
            Assert.Equal(0, ConvoyShow.MainPosition(-1), 6);
            Assert.Equal(1.5, ConvoyShow.MainPosition(1.5), 6);
            Assert.Equal(17.9, ConvoyShow.MainPosition(17.9), 6);
            Assert.Equal(ConvoyBgm.LoopStart, ConvoyShow.MainPosition(ConvoyBgm.LoopEnd), 6);
            Assert.Equal(ConvoyBgm.LoopStart + 1.0, ConvoyShow.MainPosition(ConvoyBgm.LoopEnd + 1.0), 6);
            Assert.Equal(ConvoyBgm.LoopStart + 1.0, ConvoyShow.MainPosition(ConvoyBgm.LoopEnd + 16.0 + 1.0), 6);
            Assert.Equal(ConvoyShow.Intro, ConvoyBgm.LoopStart);
            Assert.Equal(ConvoyShow.Length, ConvoyBgm.LoopEnd);
            Assert.Equal(-1, ConvoyShow.BeatIndex(1.9));
            Assert.Equal(0, ConvoyShow.BeatIndex(2.0));
            Assert.Equal(3, ConvoyShow.BeatIndex(3.6));
        }

        [Fact]
        public void Convoy_ItemFxColumns_BoostAllSaleShipCatalystMiningToAssembly()
        {
            foreach (int n in new[] { 3, 5 })
            {
                for (int i = 0; i < n; i++)
                {
                    Assert.True(ConvoyShow.AffectsStage("cv_boost", i, n));
                    Assert.Equal(i == n - 1, ConvoyShow.AffectsStage("cv_sale", i, n));
                    Assert.Equal(i < n - 1, ConvoyShow.AffectsStage("cv_catalyst", i, n));
                    Assert.False(ConvoyShow.AffectsStage("cv_guard", i, n)); // 障害よけは列ではなく工程の枠ぜんたい
                }
            }
            Assert.False(ConvoyShow.AffectsStage("cv_boost", 5, 5));
            Assert.Equal(ConvoyShow.ItemFx.Shield, ConvoyShow.ItemFxOf("cv_guard"));
            Assert.Equal(ConvoyShow.ItemFx.None, ConvoyShow.ItemFxOf("sf_fuel"));
        }

        [Fact]
        public void Convoy_ActiveItems_FollowTheBoostsThatAreLeft()
        {
            var s = Mid();
            Assert.Empty(ConvoyShow.ActiveItems(s));
            s.Boosts["cv_sale"] = 10;
            s.Boosts["cv_guard"] = 0;
            s.Boosts["sf_fuel"] = 5; // 怪しい商船団の品は絵の対象ではない
            Assert.Equal(new[] { "cv_sale" }, ConvoyShow.ActiveItems(s).ToArray());
        }
    }
}

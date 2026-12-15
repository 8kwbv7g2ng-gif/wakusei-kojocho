using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>ブラックホールのミニゲーム「全員を守れ」(Issue #253。数値は仮)。</summary>
    public class LineBlackholeHoldTests
    {
        private static LineState WithUnits(int count)
        {
            var s = LineDemo.MidGame(1);
            // 工程に Lv1 を足して台数をそろえる (置き場の上限は見ない。ミニゲームの設備の一覧だけ作る)
            int have = s.Layout.Stages.Sum(st => s.Units[st.Id].Count);
            var stages = s.Layout.Stages.ToList();
            int i = 0;
            while (have < count) { s.Units[stages[i++ % stages.Count].Id].Add(1 + i % 5); have++; }
            while (have > count)
            {
                var big = stages.OrderByDescending(st => s.Units[st.Id].Count).First();
                s.Units[big.Id].RemoveAt(s.Units[big.Id].Count - 1);
                have--;
            }
            return s;
        }

        /// <summary>毎秒 tapsPerSec 回、一番危ない設備を弾く (たまりが無いときは空振り)。</summary>
        private static LineBlackholeHold Play(int count, int seed, double tapsPerSec, double rope = 1.0)
        {
            var g = new LineBlackholeHold(WithUnits(count), seed);
            double dt = 1.0 / 60, next = 0;
            while (!g.Done)
            {
                if (tapsPerSec > 0 && g.T >= next)
                {
                    next += 1.0 / tapsPerSec;
                    var c = g.Closest();
                    if (c != null) g.Thrust(g.Units.IndexOf(c));
                }
                g.Step(dt);
            }
            return g;
        }

        [Fact]
        public void ShowsAllUnitsUpToTwelve()
        {
            Assert.Equal(8, new LineBlackholeHold(WithUnits(8), 1).Units.Count);
            var big = new LineBlackholeHold(WithUnits(15), 1);
            Assert.Equal(12, big.Units.Count);
            Assert.Equal(3, big.Hidden);
        }

        [Fact]
        public void TopTwelveByTierWhenTooMany()
        {
            var s = WithUnits(15);
            var all = s.Layout.Stages.SelectMany(st => s.Units[st.Id].Select(LineUnit.Tier)).OrderByDescending(x => x).ToList();
            var g = new LineBlackholeHold(s, 1);
            Assert.Equal(all.Take(12).Sum(), g.Units.Sum(u => u.Tier));
        }

        [Fact]
        public void IdleTwelveLosesAroundSixSeconds()
        {
            var g = Play(12, 3, 0);
            Assert.True(g.Done);
            Assert.False(g.Won);
            Assert.NotNull(g.LostUnit);
            Assert.InRange(g.T, 3.0, 9.0);
        }

        [Fact]
        public void SkilledPlayerHoldsEightUnits()
        {
            for (int seed = 1; seed <= 6; seed++)
            {
                var g = Play(8, seed, 4.5);
                Assert.True(g.Won, $"seed {seed} lost at {g.T:0.0}");
            }
        }

        [Fact]
        public void ThrustPushesOnlyOneUnitAndNeedsEnergy()
        {
            var g = new LineBlackholeHold(WithUnits(6), 2);
            double before1 = g.Units[1].R, before0 = g.Units[0].R;
            Assert.True(g.Thrust(0));
            Assert.Equal(System.Math.Min(LineBlackholeHold.Cap, before0 + LineBlackholeHold.Pulse), g.Units[0].R, 6);
            Assert.Equal(before1, g.Units[1].R, 6);
            for (int i = 0; i < 4; i++) Assert.True(g.Thrust(0));
            Assert.False(g.Thrust(0)); // たまりが 0
            g.Step(0.34); // 毎秒 3 つ → 1 つたまる
            Assert.True(g.Thrust(0));
        }

        [Fact]
        public void ThrustCannotPushPastTheWall()
        {
            var g = new LineBlackholeHold(WithUnits(4), 1);
            for (int i = 0; i < 5; i++) g.Thrust(0);
            Assert.True(g.Units[0].R <= LineBlackholeHold.Cap + 1e-9);
        }

        [Fact]
        public void SurgeAndWarnWindows()
        {
            Assert.False(LineBlackholeHold.IsWarn(3.9));
            Assert.True(LineBlackholeHold.IsWarn(4.2));
            Assert.True(LineBlackholeHold.IsSurge(5.5));
            Assert.False(LineBlackholeHold.IsSurge(6.3));
            Assert.True(LineBlackholeHold.IsSurge(17.5));
        }

        [Fact]
        public void EventsFireOnce()
        {
            var g = new LineBlackholeHold(WithUnits(4), 1);
            foreach (var u in g.Units) u.R = LineBlackholeHold.Cap; // 吸われない
            int warn = 0, surge = 0, pip = 0;
            while (!g.Done)
            {
                foreach (var u in g.Units) u.R = LineBlackholeHold.Cap;
                var e = g.Step(1.0 / 60);
                if (e.HasFlag(BlackholeEvent.Warn)) warn++;
                if (e.HasFlag(BlackholeEvent.Surge)) surge++;
                if (e.HasFlag(BlackholeEvent.Pip)) pip++;
            }
            Assert.True(g.Won);
            Assert.Equal(3, warn);
            Assert.Equal(3, surge);
            Assert.Equal(3, pip); // 17・18・19 秒
        }

        [Fact]
        public void NearnessGoesFromZeroToOne()
        {
            var g = new LineBlackholeHold(WithUnits(4), 1);
            foreach (var u in g.Units) u.R = 0.40;
            Assert.Equal(0, g.Nearness, 6);
            g.Units[0].R = 0.215;
            Assert.Equal(0.5, g.Nearness, 6);
            g.Units[0].R = 0.13;
            Assert.Equal(1, g.Nearness, 6);
        }

        [Fact]
        public void NearestRespectsHitRadius()
        {
            var g = new LineBlackholeHold(WithUnits(4), 1);
            var u = g.Units[2];
            double x = System.Math.Cos(u.Ang) * u.R * 500, y = System.Math.Sin(u.Ang) * u.R * 500;
            Assert.Equal(2, g.Nearest(x + 10, y - 10, 500));
            Assert.Equal(-1, g.Nearest(x + 2000, y, 500));
        }

        [Fact]
        public void SameSeedSameStart()
        {
            var a = new LineBlackholeHold(WithUnits(8), 5);
            var b = new LineBlackholeHold(WithUnits(8), 5);
            for (int i = 0; i < 8; i++) Assert.Equal(a.Units[i].R, b.Units[i].R);
        }
    }
}

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>BGM のゆがみ版 (Issue #253)。</summary>
    public class BgmWarpTests
    {
        private static float[] Tone(double hz, int frames, int rate)
        {
            var d = new float[frames * 2];
            for (int i = 0; i < frames; i++) d[2 * i] = d[2 * i + 1] = (float)(0.5 * System.Math.Sin(2 * System.Math.PI * hz * i / rate));
            return d;
        }

        private static double Rms(float[] d, int from)
        {
            double s = 0;
            for (int i = from; i < d.Length; i++) s += d[i] * d[i];
            return System.Math.Sqrt(s / (d.Length - from));
        }

        [Fact]
        public void HighToneIsMuffledLowToneStays()
        {
            var hi = new WakuseiKojocho.Core.Bgm.BgmWarpRender(Tone(6000, 44100, 44100), 44100).RunAll();
            var lo = new WakuseiKojocho.Core.Bgm.BgmWarpRender(Tone(100, 44100, 44100), 44100).RunAll();
            Assert.True(Rms(hi, 20000) < 0.02);
            Assert.True(Rms(lo, 20000) > 0.2);
        }

        [Fact]
        public void StaysInRangeAndStepsInChunks()
        {
            var r = new WakuseiKojocho.Core.Bgm.BgmWarpRender(Tone(300, 200000, 44100), 44100);
            int steps = 0;
            while (!r.StepFor(0)) steps++;
            Assert.True(steps > 3);
            foreach (var v in r.Result) Assert.InRange(v, -1f, 1f);
        }
    }
}

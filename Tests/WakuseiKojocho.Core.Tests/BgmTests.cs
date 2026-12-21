using System;
using System.Collections.Generic;
using System.Linq;
using WakuseiKojocho.Core.Bgm;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>
    /// BGM (Issue #60)。曲の一覧と、Tools/bgm-proto の試作 (numpy) と同じ波形になるか。
    /// 試作の値: ノイズを 0 にして試作のスクリプトを走らせた WAV (16bit) から、曲ごとに7か所を抜き出したもの。
    /// </summary>
    public class BgmTests
    {
        public static IEnumerable<object[]> Reference => Rows().Select(r => new object[] { r.id, r.n, r.samples });

        private static IEnumerable<(string id, int n, (int, int, int)[] samples)> Rows()
        {
            var t = new List<(string, int, (int, int, int)[])>
            {
                ("01", 846720, new[] { (123, 417, 422), (121083, 10745, 9935), (242043, -9520, -9802), (363003, 6105, 6630), (483963, 8473, 9209), (604923, 3234, 3225), (725883, -4838, -4428) }),
                ("02", 1176000, new[] { (123, 48, 35), (168123, -8285, -10276), (336123, -4510, -5190), (504123, 10154, 9943), (672123, -6601, -6443), (840123, 4702, 4366), (1008123, -507, -1897) }),
                ("03", 756000, new[] { (123, 430, 437), (108123, 3662, 4173), (216123, -3498, -3754), (324123, -4913, -4714), (432123, 2754, 3296), (540123, 3811, 3072), (648123, -2390, -1611) }),
                ("04", 661500, new[] { (123, 283, 280), (94623, -5010, -6090), (189123, 774, 535), (283623, -1242, -885), (378123, 4140, 4218), (472623, 3051, 2610), (567123, -3421, -3811) }),
                ("05", 1512000, new[] { (123, 686, 689), (216123, 8231, 8468), (432123, 13696, 12443), (648123, 7301, 7433), (864123, -12870, -14222), (1080123, 1827, 1496), (1296123, 6387, 6261) }),
                ("06", 1671157, new[] { (123, 391, 389), (238859, -2183, -2109), (477596, 3184, 3458), (716333, 2426, 2680), (955069, -4106, -4530), (1193806, 1871, 1786), (1432543, 7182, 6887) }),
                ("07", 1470000, new[] { (123, 53, 42), (210123, -732, -669), (420123, -4721, -4406), (630123, 9931, 9612), (840123, 8031, 8059), (1050123, -739, -996), (1260123, -4332, -4178) }),
                ("08", 1693440, new[] { (123, 101, 116), (242043, -4447, -4318), (483963, 2490, 2974), (725883, 11101, 11318), (967803, 5335, 5351), (1209723, 5667, 5971), (1451643, 2164, 2081) }),
                ("09", 1512000, new[] { (123, -76, -61), (216123, -2910, -3059), (432123, -9868, -9478), (648123, 5210, 4893), (864123, 4542, 4050), (1080123, 1887, 1471), (1296123, 8397, 7922) }),
                ("10", 1603636, new[] { (123, 339, 338), (229213, -5855, -5385), (458304, 867, 608), (687395, 153, 75), (916486, -623, -693), (1145577, -1958, -1669), (1374668, -2716, -2116) }),
            };
            return t;
        }

        [Theory]
        [MemberData(nameof(Reference))]
        public void WithoutNoiseTheWaveMatchesThePrototype(string id, int frames, (int, int, int)[] samples)
        {
            var track = BgmCatalog.Find(id);
            var wave = BgmSynth.RenderAll(track, wrapForLoop: false, noise: false);
            Assert.Equal(frames, wave.Length / 2);
            foreach (var (i, l, r) in samples)
            {
                Assert.InRange((int)(wave[2 * i] * 32767) - l, -1, 1);
                Assert.InRange((int)(wave[2 * i + 1] * 32767) - r, -1, 1);
            }
        }

        [Fact]
        public void EightSongsAreSelectableAndTitleAndEscapeAreNot()
        {
            Assert.Equal(new[] { "01", "02", "03", "04", "06", "07", "08", "09" }, BgmCatalog.Selectable.Select(t => t.Id));
            Assert.Equal(BgmUse.Title, BgmCatalog.Find(BgmCatalog.TitleId).Use);
            Assert.Equal(BgmUse.Escape, BgmCatalog.Find(BgmCatalog.EscapeId).Use);
            Assert.False(BgmCatalog.Find(BgmCatalog.EscapeId).Loop);
            Assert.All(BgmCatalog.All.Where(t => t.Id != BgmCatalog.EscapeId && t.Id != BgmCatalog.BlackmarketApproachId), t => Assert.True(t.Loop));
            Assert.Equal("01 MERGELINE Main（プロメテウス）", BgmCatalog.Find("01").Label);
        }

        [Fact]
        public void CatalogLengthIsTheRenderedLength()
        {
            foreach (var t in BgmCatalog.All)
            {
                var r = BgmSynth.Begin(t);
                while (!r.StepFor(50)) { }
                Assert.InRange(r.Result.Length / 2 / (double)BgmSynth.Rate - t.Seconds, -0.001, 0.001);
                Assert.InRange(t.PreviewStart, 0, t.Seconds - 1);
            }
        }

        [Fact]
        public void UrgentVersionIsFasterWithTheSamePitch()
        {
            foreach (var t in BgmCatalog.Selectable)
            {
                var u = BgmCatalog.Urgent(t);
                Assert.Equal(t.Id + BgmCatalog.UrgentSuffix, u.Key);
                Assert.Equal(t.Id, t.Key);
                Assert.Same(BgmCatalog.Find(t.Id), BgmCatalog.Find(BgmCatalog.FindKey(t.Key).Id));
                Assert.Equal(u.Seconds, BgmCatalog.FindKey(u.Key).Seconds, 6);
                var r = BgmSynth.Begin(u);
                while (!r.StepFor(50)) { }
                Assert.InRange(r.Result.Length / 2 / (double)BgmSynth.Rate - t.Seconds / BgmCatalog.UrgentTempo, -0.001, 0.001);
            }
            // 音の高さはそのまま: 曲の頭 (最初の和音が鳴っている所) の波の周期が元の曲と同じ (再生を速めると 1/1.25 になる)
            foreach (var id in new[] { "01", "03", "09" })
            {
                var t = BgmCatalog.Find(id);
                int a = Period(BgmSynth.RenderAll(t, noise: false)), b = Period(BgmSynth.RenderAll(BgmCatalog.Urgent(t), noise: false));
                Assert.InRange(b / (double)a, 0.97, 1.03);
            }
        }

        /// <summary>頭の 0.02〜0.1 秒の波がいちばんよく重なるずれ (サンプル数) = 波の周期。</summary>
        private static int Period(float[] wave)
        {
            int from = (int)(0.02 * BgmSynth.Rate), len = (int)(0.08 * BgmSynth.Rate);
            int best = 0; double bestScore = double.MinValue;
            for (int lag = 40; lag < 1200; lag++)
            {
                double sum = 0;
                for (int i = from; i < from + len; i++) sum += (wave[2 * i] + wave[2 * i + 1]) * (wave[2 * (i + lag)] + wave[2 * (i + lag) + 1]);
                if (sum > bestScore) { bestScore = sum; best = lag; }
            }
            return best;
        }

        [Fact]
        public void SameSeedSameSongAndPeakIsNormalized()
        {
            var t = BgmCatalog.Find("04");
            var a = BgmSynth.RenderAll(t);
            var b = BgmSynth.RenderAll(t);
            Assert.Equal(a, b);
            Assert.InRange(a.Max(Math.Abs), 0.819f, 0.821f);
        }

        [Fact]
        public void LoopSeamHasNoClick()
        {
            // ループする曲: 最後→最初のつなぎ目の段差が、曲の中のふつうの段差より大きくない
            foreach (var id in new[] { "01", "06", "08" })
            {
                var w = BgmSynth.RenderAll(BgmCatalog.Find(id));
                int n = w.Length / 2;
                float seam = Math.Max(Math.Abs(w[0] - w[2 * (n - 1)]), Math.Abs(w[1] - w[2 * (n - 1) + 1]));
                var steps = new List<float>();
                for (int i = 1; i < n; i += 7) steps.Add(Math.Abs(w[2 * i] - w[2 * (i - 1)]));
                steps.Sort();
                Assert.True(seam <= steps[(int)(steps.Count * 0.999)], $"{id}: つなぎ目 {seam}");
            }
        }

        [Fact]
        public void UnknownOrUnselectableSelectionFallsBackToDefault()
        {
            Assert.Equal("08", BgmCatalog.SanitizeSelection("08"));
            Assert.Equal(BgmCatalog.DefaultId, BgmCatalog.SanitizeSelection("05"));
            Assert.Equal(BgmCatalog.DefaultId, BgmCatalog.SanitizeSelection("10"));
            Assert.Equal(BgmCatalog.DefaultId, BgmCatalog.SanitizeSelection(null));
            Assert.Equal(BgmCatalog.DefaultId, BgmCatalog.SanitizeSelection("99"));
        }

        [Fact]
        public void ClockText()
        {
            Assert.Equal("0:00", BgmCatalog.Clock(0));
            Assert.Equal("0:12", BgmCatalog.Clock(12.9));
            Assert.Equal("1:05", BgmCatalog.Clock(65));
            Assert.Equal("0:19", BgmCatalog.Find("01").LengthText);
        }

        // ---- 闇市の曲 (Issue #271) ----

        [Fact]
        public void BlackmarketSongsAreEventOnly_NotInTheSettingsList()
        {
            var a = BgmCatalog.Find(BgmCatalog.BlackmarketApproachId);
            var b = BgmCatalog.Find(BgmCatalog.BlackmarketShopId);
            Assert.Equal(("13", "14"), (a.Id, b.Id));
            Assert.Equal(BgmUse.Event, a.Use);
            Assert.Equal(BgmUse.Event, b.Use);
            Assert.False(a.Loop); // 前兆 + 前ぶれは 1 回だけ
            Assert.True(b.Loop);  // 店の中はループ
            Assert.Equal(30, a.Seconds, 6);
            Assert.Equal(16, b.Seconds, 6);
            Assert.DoesNotContain(BgmCatalog.Selectable, t => t.Id == "13" || t.Id == "14");
            Assert.Equal("01", BgmCatalog.SanitizeSelection("13")); // 保存された選択が 13・14 でも、既定の曲に戻る
            Assert.Equal("01", BgmCatalog.SanitizeSelection("14"));
        }

        [Fact]
        public void BlackmarketSongs_NeverGetTheUrgentSpeedUp()
        {
            // 酸素ラスト 1 分の急ぎ版 (1.25 倍) は闇市の曲に掛けない (決定 10。6.0 秒の一撃がずれるため)
            var a = BgmCatalog.Find("13");
            var u = BgmCatalog.Urgent(a);
            Assert.Equal(1, u.Tempo);
            Assert.Equal(30, u.Seconds, 6);
            Assert.Equal("13", u.Key);
        }

        [Fact]
        public void BlackmarketBeat_MatchesTheScreenAndTheLineSpecialNumbers()
        {
            Assert.Equal(WakuseiKojocho.Core.Line.LineSpecial.BlackmarketOmen, BlackmarketBeat.Omen);
            Assert.Equal(BlackmarketBeat.Notice, WakuseiKojocho.Core.Line.LineSpecial.Find("blackmarket").Notice);
            Assert.Equal(30, BlackmarketBeat.ApproachSeconds);
            // 照明のちらつきは 1 秒に 3 回以下 (どの 1 秒の窓でも)
            var f = BlackmarketBeat.Flicker;
            foreach (double t0 in f) Assert.True(f.Count(x => x >= t0 && x < t0 + 1) <= 3);
            // 心音: 3.0 秒から。間隔 1.5 → 0.028 ずつ短く、0.74 が下限
            var hb = BlackmarketBeat.HeartTimes(30);
            Assert.Equal(3.0, hb[0], 6);
            Assert.Equal(1.5, hb[1] - hb[0], 6);
            Assert.Equal(1.5 - 0.028 * 1.5, hb[2] - hb[1], 6);
            for (int i = 1; i < hb.Count; i++) Assert.True(hb[i] - hb[i - 1] >= 0.74 - 1e-9);
            Assert.Equal(99, BlackmarketBeat.HeartSince(2.9), 6);
            Assert.Equal(0.1, BlackmarketBeat.HeartSince(3.1), 6);
            Assert.True(BlackmarketBeat.Pulse(3.0) > BlackmarketBeat.Pulse(3.15)); // ドクンで立ち上がり、下がる
            // 近さ: 前兆の 6 秒で 0.30、前ぶれの 18 秒で 0.85、残り 6 秒で 1
            Assert.Equal(0.30, BlackmarketBeat.Approach(6), 6);
            Assert.Equal(0.85, BlackmarketBeat.Approach(24), 6);
            Assert.Equal(1.0, BlackmarketBeat.Approach(30), 6);
        }

        [Theory]
        [InlineData("13", 1323000, false)]
        [InlineData("14", 705600, true)]
        public void BlackmarketSongsRenderToTheRightLength_QuietEnoughNotToClip(string id, int frames, bool loop)
        {
            var wave = BgmSynth.RenderAll(BgmCatalog.Find(id));
            Assert.Equal(frames, wave.Length / 2);
            double peak = 0, sum = 0;
            foreach (float x in wave) { peak = Math.Max(peak, Math.Abs(x)); sum += x * x; }
            Assert.InRange(peak, 0.3, 0.8);              // tanh で丸めてあるので 0.8 を超えない
            Assert.InRange(Math.Sqrt(sum / wave.Length), 0.09, 0.12); // 試作の rms 0.106・0.107 に近い
            if (!loop)
            {
                Assert.True(Math.Abs(wave[wave.Length - 2]) < 0.02); // 1 回だけの曲は尾で静かになる
                Assert.True(Math.Abs(wave[0]) < 0.02);
            }
        }

        [Fact]
        public void BlackmarketShop_LoopSeamHasNoJump()
        {
            var wave = BgmSynth.RenderAll(BgmCatalog.Find("14"));
            int n = wave.Length / 2;
            // 継ぎ目 (最後 → 最初) の差が、ふつうの隣り合う音の差の範囲内
            double maxStep = 0;
            for (int i = 1; i < 44100; i++) maxStep = Math.Max(maxStep, Math.Abs(wave[2 * i] - wave[2 * (i - 1)]));
            double seam = Math.Abs(wave[0] - wave[2 * (n - 1)]);
            Assert.True(seam <= Math.Max(maxStep, 0.02), $"seam {seam} maxStep {maxStep}");
        }

        [Fact]
        public void BlackmarketApproach_TheHitAtSixSecondsIsTheLoudestMoment()
        {
            // 6.0 秒 (来た) の低い一撃は、前兆のどの 0.1 秒より大きい
            var wave = BgmSynth.RenderAll(BgmCatalog.Find("13"));
            double Rms(double t0, double t1)
            {
                int a = (int)(t0 * 44100), b = (int)(t1 * 44100);
                double s = 0;
                for (int i = a; i < b; i++) s += wave[2 * i] * wave[2 * i];
                return Math.Sqrt(s / (b - a));
            }
            double hit = Rms(6.0, 6.3);
            for (double t = 0; t + 0.3 <= 5.9; t += 0.3) Assert.True(hit > Rms(t, t + 0.3) * 1.5, $"t={t}");
        }

        [Fact]
        public void PlanetSong_MainPositionLoopsFrom3_2To16()
        {
            Assert.Equal(0, PlanetSongBgm.MainPosition(-1), 6);
            Assert.Equal(2.0, PlanetSongBgm.MainPosition(2.0), 6);
            Assert.Equal(15.9, PlanetSongBgm.MainPosition(15.9), 6);
            Assert.Equal(PlanetSongBgm.LoopStart, PlanetSongBgm.MainPosition(PlanetSongBgm.LoopEnd), 6);
            Assert.Equal(PlanetSongBgm.LoopStart + 1.0, PlanetSongBgm.MainPosition(PlanetSongBgm.LoopEnd + 1.0), 6);
            Assert.Equal(PlanetSongBgm.LoopStart + 1.0, PlanetSongBgm.MainPosition(PlanetSongBgm.LoopEnd + 12.8 + 1.0), 6);
        }
    }
}

using System;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>重力異常の演出の時間割と曲線 (Issue #236)。画面は Unity 側だが、秒と段は Core で決める。</summary>
    public class GravityFxTests
    {
        [Fact]
        public void Clock_MatchesTheSpecialEventDef_OnNoticeAndActive()
        {
            var d = LineSpecial.Find("gravity");
            Assert.Equal(GravityFxDefs.OmenSeconds, (double)d.Notice);   // 前兆 = 今の前ぶれ 5 秒 (新しい段階は足さない)
            Assert.Equal(GravityFxDefs.ActiveSeconds, (double)d.Active); // 本編 = 今の 30 秒
            Assert.Equal(GravityFxDefs.ActiveSeconds, GravityFxDefs.Bars * GravityFxDefs.BarSeconds, 6); // 3.75 秒 × 8 小節
            Assert.Equal(28.8, GravityFxDefs.ReleaseFrom, 6);
        }

        [Fact]
        public void Stage_FollowsTheSpecialPhase()
        {
            Assert.Equal(GravityFxStage.Omen, GravityFx.StageOf(LineSpecialPhase.Notice));
            Assert.Equal(GravityFxStage.Active, GravityFx.StageOf(LineSpecialPhase.Active));
            Assert.Equal(GravityFxStage.None, GravityFx.StageOf(LineSpecialPhase.None));
        }

        [Theory]
        [InlineData(5.0, 0.0)]
        [InlineData(3.4, 1.6)]
        [InlineData(0.0, 5.0)]
        [InlineData(-1.0, 5.0)]  // 範囲の外は端に止める
        [InlineData(9.0, 0.0)]
        public void OmenElapsed_IsFiveMinusLeft(double left, double expected)
            => Assert.Equal(expected, GravityFx.OmenElapsed(left), 6);

        [Theory]
        [InlineData(30.0, 0.0)]
        [InlineData(1.2, 28.8)]
        [InlineData(0.0, 30.0)]
        public void ActiveElapsed_IsThirtyMinusLeft(double left, double expected)
            => Assert.Equal(expected, GravityFx.ActiveElapsed(left), 6);

        [Fact]
        public void OmenBeats_AreTheFiveTimesFromTheSpec_AndGetCloser()
        {
            Assert.Equal(new[] { 1.6, 2.8, 3.7, 4.3, 4.7 }, GravityFxDefs.OmenBeats);
            for (int i = 2; i < GravityFxDefs.OmenBeats.Length; i++)
                Assert.True(GravityFxDefs.OmenBeats[i] - GravityFxDefs.OmenBeats[i - 1] < GravityFxDefs.OmenBeats[i - 1] - GravityFxDefs.OmenBeats[i - 2]); // 間がつまる
        }

        [Fact]
        public void ChainSag_Omen_IsOneOrTwoPixelsAtEachBeat_AndZeroBetween()
        {
            Assert.Equal(0, GravityFx.ChainSag(GravityFxStage.Omen, 0.5));
            Assert.Equal(1, GravityFx.ChainSag(GravityFxStage.Omen, 1.6 + 0.12));
            Assert.Equal(0, GravityFx.ChainSag(GravityFxStage.Omen, 2.3));
            Assert.Equal(2, GravityFx.ChainSag(GravityFxStage.Omen, 4.3 + 0.12));
            Assert.Equal(2, GravityFx.ChainSag(GravityFxStage.Omen, 4.7 + 0.12));
            for (double t = 0; t <= 5; t += 0.01) Assert.InRange(GravityFx.ChainSag(GravityFxStage.Omen, t), 0, 2);
        }

        [Fact]
        public void ChainSag_Active_SinksToThreeAtEachBarHead_ThenReturnsSlowly()
        {
            for (int bar = 0; bar < GravityFxDefs.Bars; bar++)
            {
                double head = bar * GravityFxDefs.BarSeconds;
                if (head + 0.12 >= GravityFxDefs.ReleaseFrom) break; // 最後の頭は抜けはじめと重なる
                Assert.Equal(3, GravityFx.ChainSag(GravityFxStage.Active, head + GravityFxDefs.SlamDown));
                Assert.Equal(0, GravityFx.ChainSag(GravityFxStage.Active, head + 3.5)); // 次の頭の前には戻っている
            }
            // ゆっくり戻る (3 → 2 → 1 → 0 の段を踏む)
            var seen = new System.Collections.Generic.HashSet<int>();
            for (double t = 0.12; t < 3.7; t += 0.01) seen.Add(GravityFx.ChainSag(GravityFxStage.Active, t));
            Assert.Equal(new[] { 0, 1, 2, 3 }, new System.Collections.Generic.SortedSet<int>(seen));
        }

        [Fact]
        public void Release_StartsAt28_8_AndIsDoneAt30()
        {
            Assert.Equal(0, GravityFx.Release(28.8), 6);
            Assert.Equal(0, GravityFx.Release(10), 6);
            Assert.Equal(0.5, GravityFx.Release(29.4), 6);
            Assert.Equal(1, GravityFx.Release(30), 6);
            // 30 秒には全部 0
            Assert.Equal(0, GravityFx.ChainSag(GravityFxStage.Active, 30));
            Assert.Equal(0f, GravityFx.FloorHeight(GravityFxStage.Active, 30));
            Assert.Equal(0f, GravityFx.FloorAlpha(GravityFxStage.Active, 30));
            Assert.Equal(0f, GravityFx.VeilAlpha(GravityFxStage.Active, 30));
            Assert.Equal(0, GravityFx.SandRows(GravityFxStage.Active, 30));
        }

        [Fact]
        public void Floor_GrowsFromOmenToFortyPercent_AndPulsesAroundTheDensity()
        {
            Assert.Equal(70f, GravityFx.FloorHeight(GravityFxStage.Omen, 0), 3);
            Assert.Equal(240f, GravityFx.FloorHeight(GravityFxStage.Omen, 5), 3);
            Assert.Equal(432f, 1080f * GravityFxDefs.FloorFraction, 3);
            Assert.Equal(432f, GravityFx.FloorHeight(GravityFxStage.Active, 1.0), 3);
            Assert.Equal(240f, GravityFx.FloorHeight(GravityFxStage.Active, 0), 3);
            Assert.Equal(0f, GravityFx.FloorAlpha(GravityFxStage.Omen, 0), 4);
            Assert.InRange(GravityFx.FloorAlpha(GravityFxStage.Omen, 5), 0.31f, 0.33f); // 0.26 + 最後の 0.06
            // 本編: 0.44 ± 0.08 の範囲 (頭 +0.08、中ほど −0.06)
            for (double t = 1; t < 28; t += 0.05) Assert.InRange(GravityFx.FloorAlpha(GravityFxStage.Active, t), 0.44f - 0.06f - 0.001f, 0.44f + 0.08f + 0.001f);
            // 光の点滅 0% なら、頭の明滅なし (濃さは頭でも上がらない)
            Assert.True(GravityFx.FloorAlpha(GravityFxStage.Active, 3.75 + 0.12, 0f) < GravityFx.FloorAlpha(GravityFxStage.Active, 3.75 + 0.12, 1f));
        }

        [Fact]
        public void Veil_IsTenPercent_WithAPulseAtTheBarHead()
        {
            Assert.Equal(0.06f, GravityFx.VeilAlpha(GravityFxStage.Omen, 5), 4);
            Assert.Equal(0.10f, GravityFx.VeilAlpha(GravityFxStage.Active, 3.5), 3);
            Assert.Equal(0.14f, GravityFx.VeilAlpha(GravityFxStage.Active, 3.75 + 0.12), 3);
        }

        [Fact]
        public void DustInterval_StaysShortThenStretchesToThreeTimesAt29()
        {
            Assert.Equal(0.3, GravityFx.DustInterval(10), 6);
            Assert.Equal(0.3, GravityFx.DustInterval(25), 6);
            Assert.Equal(0.9, GravityFx.DustInterval(29), 6);
            Assert.Equal(0.9, GravityFx.DustInterval(30), 6);
        }

        [Fact]
        public void SandRows_GrowOneEveryEightSeconds_UpToFour()
        {
            Assert.Equal(0, GravityFx.SandRows(GravityFxStage.Omen, 2.0), 6);
            Assert.Equal(1, GravityFx.SandRows(GravityFxStage.Omen, 5.0), 6);
            Assert.Equal(1, GravityFx.SandRows(GravityFxStage.Active, 0), 6);
            Assert.Equal(2, GravityFx.SandRows(GravityFxStage.Active, 8.0), 6);
            Assert.Equal(3, GravityFx.SandRows(GravityFxStage.Active, 16.0), 6);
            Assert.Equal(4, GravityFx.SandRows(GravityFxStage.Active, 24.0), 6);
        }

        [Theory]
        [InlineData(GravityPartKind.Block, 18, 33)]
        [InlineData(GravityPartKind.Text, 7.5, 16.5)]
        [InlineData(GravityPartKind.Panel, 6, 9.75)]
        public void Omen_PartsRiseToThreeQuartersOfTheirHeight(GravityPartKind kind, double lo, double hi)
        {
            for (int i = 0; i < 12; i++)
            {
                var p = new GravityPart(kind, i);
                Assert.InRange(p.Lift * GravityFxDefs.OmenLiftRatio, lo - 0.01, hi + 0.01);
                GravityFx.PartMotion(p, GravityFxStage.Omen, 0, out int atStart, out _);
                Assert.Equal(0, atStart);                   // 始めは動いていない
                GravityFx.PartMotion(p, GravityFxStage.Omen, 5, out int atEnd, out double tilt);
                Assert.InRange(atEnd, (int)Math.Floor(p.Lift * 0.75 - 4), (int)Math.Ceiling(p.Lift * 0.75 + 4));
                Assert.InRange(Math.Abs(tilt), 0, GravityFxDefs.BlockTilt + 1e-9);
            }
        }

        [Fact]
        public void Parts_FallTogetherOnArrival_AndLandAtZeroOrBelow()
        {
            var p = new GravityPart(GravityPartKind.Block, 2);
            GravityFx.PartMotion(p, GravityFxStage.Active, 0.0, out int atArrive, out _);
            Assert.True(atArrive >= (int)Math.Round(p.Lift * 0.7)); // 来た瞬間はまだ浮いている
            double landed = p.ArriveDelay + GravityFxDefs.ArriveFall + GravityFxDefs.LandDown;
            GravityFx.PartMotion(p, GravityFxStage.Active, landed, out int atLand, out _);
            Assert.InRange(atLand, -(int)Math.Ceiling(GravityFxDefs.SinkMax), -(int)Math.Floor(GravityFxDefs.SinkMin) + 1); // 着地で 3〜6px 沈む
        }

        [Fact]
        public void Parts_SlamAtEachBarHead_ThenFloatUp_AndAreBackAtZeroAt30()
        {
            var p = new GravityPart(GravityPartKind.Block, 4);
            // 2 小節目の頭 (遅れのあと) に下へ叩きつけられる
            double head = GravityFxDefs.BarSeconds + p.SlamDelay;
            GravityFx.PartMotion(p, GravityFxStage.Active, head + GravityFxDefs.PartFall, out int slammed, out _);
            Assert.True(slammed < 0);
            GravityFx.PartMotion(p, GravityFxStage.Active, head + GravityFxDefs.PartFall + GravityFxDefs.PartBack + 0.01, out int back, out _);
            Assert.InRange(back, -1, 1);
            // 次の頭の直前は、浮いている (本編の浮き幅の近く)
            GravityFx.PartMotion(p, GravityFxStage.Active, 2 * GravityFxDefs.BarSeconds + p.SlamDelay - 0.01, out int floating, out double tilt);
            Assert.True(floating >= (int)Math.Round(p.Lift) - 2);
            Assert.NotEqual(0, tilt);
            // 抜ける: 28.8 秒を過ぎると小さくなり、30 秒で 0
            GravityFx.PartMotion(p, GravityFxStage.Active, 29.4, out int half, out _);
            GravityFx.PartMotion(p, GravityFxStage.Active, 30, out int end, out double endTilt);
            Assert.Equal(0, end);
            Assert.Equal(0, endTilt, 6);
            Assert.True(Math.Abs(half) <= Math.Ceiling(p.Lift * 0.5) + 1);
        }

        [Fact]
        public void PartMotion_IsDeterministic_AndStaticPartsDoNotTilt()
        {
            var a = new GravityPart(GravityPartKind.Text, 3);
            var b = new GravityPart(GravityPartKind.Text, 3);
            Assert.Equal(a.Lift, b.Lift);
            Assert.Equal(a.SlamDelay, b.SlamDelay);
            GravityFx.PartMotion(a, GravityFxStage.Active, 10, out _, out double tilt);
            Assert.Equal(0, tilt);                                   // 名前や数字は傾けない
            GravityFx.PartMotion(a, GravityFxStage.None, 10, out int none, out _);
            Assert.Equal(0, none);
        }

        [Fact]
        public void Sound_PositionFollowsTheScreenClock()
        {
            // 前兆の曲: 画面の「ずん」(1.6 秒など) と同じ位置
            Assert.Equal(0, GravitySound.OmenPosition(GravityFxStage.Omen, 0), 6);
            Assert.Equal(1.6, GravitySound.OmenPosition(GravityFxStage.Omen, 1.6), 6);
            Assert.Equal(-1, GravitySound.OmenPosition(GravityFxStage.None, 1), 6);
            // 前兆の曲の余韻 (5.0〜6.2 秒) は、本編の頭の 1.2 秒に重なる
            Assert.Equal(5.0, GravitySound.OmenPosition(GravityFxStage.Active, 0), 6);
            Assert.Equal(5.6, GravitySound.OmenPosition(GravityFxStage.Active, 0.6), 6);
            Assert.Equal(-1, GravitySound.OmenPosition(GravityFxStage.Active, 1.2), 6);
            // 本編の曲: 小節の頭 (3.75 秒) の一打と画面が同じ時刻、30 秒で止まる
            Assert.Equal(0, GravitySound.MainPosition(GravityFxStage.Active, 0), 6);
            Assert.Equal(3.75, GravitySound.MainPosition(GravityFxStage.Active, 3.75), 6);
            Assert.Equal(28.8, GravitySound.MainPosition(GravityFxStage.Active, 28.8), 6); // 昇る音 = 画面が抜けはじめる時刻
            Assert.Equal(-1, GravitySound.MainPosition(GravityFxStage.Active, 30), 6);
            Assert.Equal(-1, GravitySound.MainPosition(GravityFxStage.Omen, 2), 6);
            Assert.Equal(6.2, GravitySound.OmenSeconds + GravitySound.OmenTailSeconds, 6);
            Assert.Equal(GravityFxDefs.ActiveSeconds, GravitySound.MainSeconds, 6);
        }

        private static string Root()
        {
            var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "Assets", "Resources"))) dir = dir.Parent;
            return dir?.FullName ?? throw new System.IO.DirectoryNotFoundException("リポジトリの場所が見つからない");
        }

        [Theory]
        [InlineData("gravity_omen", 6.2)]  // 前兆 5.0 秒 + 余韻 1.2 秒
        [InlineData("gravity_main", 30.0)] // 本編 30 秒 (Active と同じ長さ)
        public void SoundFiles_AreMono16bit_WithTheSpecLength(string name, double seconds)
        {
            var bytes = System.IO.File.ReadAllBytes(System.IO.Path.Combine(Root(), "Assets", "Resources", CountdownSound.Folder, name + ".bytes"));
            Assert.True(WavPcm.TryDecode(bytes, out var s, out int ch, out int rate));
            Assert.Equal(1, ch);
            Assert.Equal(22050, rate);
            Assert.Equal(seconds, s.Length / (double)rate, 2);
            float peak = 0;
            foreach (var v in s) peak = Math.Max(peak, Math.Abs(v));
            Assert.InRange(peak, 0.2f, 1f);                       // 無音ではない・はみ出していない
            Assert.True(Math.Abs(s[0]) < 0.01f);                  // 先頭は 0 (つなぎ目の段差なし)
            Assert.True(Math.Abs(s[s.Length - 1]) < 0.01f);       // 末尾も 0
        }

        [Fact]
        public void EverySound_HasALevel()
        {
            foreach (var name in GravitySound.All) Assert.InRange(GravitySound.Level(name), 0.1f, 1f);
            Assert.Equal(0f, GravitySound.Level("nothing"));
        }
    }
}

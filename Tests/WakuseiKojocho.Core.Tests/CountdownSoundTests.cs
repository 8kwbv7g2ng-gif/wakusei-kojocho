using System;
using System.IO;
using System.Linq;
using WakuseiKojocho.Core;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>ショップのあとのカウントダウンの音 (Design のカウントダウン音、Tools/countdown)。</summary>
    public class CountdownSoundTests
    {
        private static string Root()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets", "Resources"))) d = d.Parent;
            Assert.NotNull(d);
            return d.FullName;
        }

        private static byte[] Game(string name) => File.ReadAllBytes(Path.Combine(Root(), "Assets", "Resources", CountdownSound.Folder, name + ".bytes"));
        private static byte[] Design(string name) => File.ReadAllBytes(Path.Combine(Root(), "Tools", "countdown", name + ".wav"));

        [Theory]
        [InlineData(3, "countdown_3")]
        [InlineData(2, "countdown_3")]
        [InlineData(1, "countdown_1")]
        [InlineData(0, "countdown_go")]
        public void ThreeTwoOneGo_UsesDesignSounds(int n, string cue)
            => Assert.Equal(cue, CountdownSound.Cue(n));

        [Fact]
        public void GameCopies_AreTheDesignFiles()
        {
            foreach (var name in CountdownSound.All) Assert.Equal(Design(name), Game(name));
        }

        [Theory]
        [InlineData("countdown_3", 0.16)]
        [InlineData("countdown_1", 0.16)]
        [InlineData("countdown_go", 0.55)]
        public void Decode_ReadsMono16bit(string name, double seconds)
        {
            Assert.True(WavPcm.TryDecode(Game(name), out var s, out int ch, out int rate));
            Assert.Equal(1, ch);
            Assert.Equal(44100, rate);
            Assert.Equal(seconds, s.Length / (double)rate, 2);
            float peak = s.Max(Math.Abs);
            Assert.InRange(peak, 0.1f, 1f); // 無音ではない・はみ出していない
        }

        [Fact]
        public void FullSequence_IsThreeTwoOneGo_0_7sApart()
        {
            // Design の通し (countdown_full) は 0.0 / 0.7 / 1.4 / 2.1 秒に 3・2・1・発進 を置いたもの
            Assert.True(WavPcm.TryDecode(Design("countdown_full"), out var full, out _, out int rate));
            string[] cues = { CountdownSound.Cue(3), CountdownSound.Cue(2), CountdownSound.Cue(1), CountdownSound.Cue(0) };
            for (int i = 0; i < cues.Length; i++)
            {
                Assert.True(WavPcm.TryDecode(Game(cues[i]), out var part, out _, out _));
                int at = (int)Math.Round(0.7 * i * rate);
                // 置き場所は 1 サンプルずれることがある (書き出しの丸め)。前後 2 サンプルで一番合うところを見る
                double best = Enumerable.Range(-2, 5).Where(d => at + d >= 0 && at + d + part.Length <= full.Length).Min(d => Enumerable.Range(0, part.Length).Max(k => (double)Math.Abs(part[k] - full[at + d + k])));
                Assert.True(best < 1e-4, $"{cues[i]} が {0.7 * i:0.0} 秒に無い (差 {best})");
            }
        }

        [Fact]
        public void Decode_RejectsNonWav()
        {
            Assert.False(WavPcm.TryDecode(null, out _, out _, out _));
            Assert.False(WavPcm.TryDecode(new byte[40], out _, out _, out _));
        }
    }
}

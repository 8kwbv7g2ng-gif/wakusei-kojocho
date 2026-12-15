using System;
using System.IO;
using System.Linq;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>ブラックホールの専用演出の音 (Issue #272)。</summary>
    public class BlackholeSoundTests
    {
        private static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Resources"))) dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("リポジトリの場所が見つからない");
        }

        [Theory]
        [InlineData("blackhole_notice", 5.0)]
        [InlineData("blackhole_occur", 3.8)]
        [InlineData("blackhole_ok", 1.8)]
        [InlineData("blackhole_ng", 2.6)]
        public void Decode_ReadsMono16bit_WithTheSpecLength(string name, double seconds)
        {
            var bytes = File.ReadAllBytes(Path.Combine(Root(), "Assets", "Resources", CountdownSound.Folder, name + ".bytes"));
            Assert.True(WavPcm.TryDecode(bytes, out var s, out int ch, out int rate));
            Assert.Equal(1, ch);
            Assert.Equal(22050, rate);
            Assert.Equal(seconds, s.Length / (double)rate, 2);
            Assert.InRange(s.Max(Math.Abs), 0.1f, 1f); // 無音ではない・はみ出していない
        }

        [Fact]
        public void EveryCue_HasALevel_AndAFile()
        {
            foreach (var name in BlackholeSound.All)
            {
                Assert.InRange(BlackholeSound.Level(name), 0.1f, 1f);
                Assert.True(File.Exists(Path.Combine(Root(), "Assets", "Resources", CountdownSound.Folder, name + ".bytes")));
            }
            Assert.Equal(0f, BlackholeSound.Level("nothing"));
        }
    }
}

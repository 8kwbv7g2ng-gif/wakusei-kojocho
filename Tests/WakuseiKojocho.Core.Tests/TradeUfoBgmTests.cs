using System;
using System.IO;
using System.Linq;
using WakuseiKojocho.Core.Bgm;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>交易UFOの専用曲 (Issue #268。Design の Tools/bgm-proto/make_bgm_tradeufo.js の wav)。</summary>
    public class TradeUfoBgmTests
    {
        private static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Resources"))) dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("リポジトリの場所が見つからない");
        }

        [Fact]
        public void EventTracks_FollowTheExistingNumbering_AndStayOutOfTheSongList()
        {
            Assert.Equal(new[] { "11", "12" }, BgmCatalog.Events.Select(t => t.Id));
            var used = BgmCatalog.All.Select(t => t.Id).ToHashSet();
            Assert.All(BgmCatalog.Events, t => Assert.DoesNotContain(t.Id, used)); // 01〜10 の続き
            Assert.DoesNotContain(BgmCatalog.Selectable, t => t.Id == "11" || t.Id == "12");
            Assert.Same(BgmCatalog.Events[0], BgmCatalog.FindEvent(BgmCatalog.TradeUfoOmenId));
            Assert.Null(BgmCatalog.FindEvent("01"));
        }

        [Fact]
        public void LoopPoints_AreTheSpec()
        {
            var omen = BgmCatalog.FindEvent(BgmCatalog.TradeUfoOmenId);
            var main = BgmCatalog.FindEvent(BgmCatalog.TradeUfoMainId);
            Assert.False(omen.Loops);
            Assert.Equal(1.2, omen.TailSeconds, 6);
            Assert.Equal(7.2, omen.Seconds, 6); // 前兆 6.0 秒 + 余韻 1.2 秒
            Assert.True(main.Loops);
            Assert.Equal(2.5, main.LoopStart, 6);
            Assert.Equal(12.5, main.LoopEnd, 6);
            Assert.Equal(main.Seconds, main.LoopEnd, 6); // ループの終わりはファイルの終わり (そこに来たら 2.5 秒へ戻る)
        }

        [Fact]
        public void Files_DecodeToTheCatalogLength_Stereo44k()
        {
            foreach (var t in BgmCatalog.Events)
            {
                var bytes = File.ReadAllBytes(Path.Combine(Root(), "Assets", "Resources", CountdownSound.Folder, t.Resource + ".bytes"));
                Assert.True(WavPcm.TryDecode(bytes, out var s, out int ch, out int rate));
                Assert.Equal(2, ch);
                Assert.Equal(44100, rate);
                Assert.Equal(t.Seconds, s.Length / ch / (double)rate, 3);
                Assert.InRange(s.Max(Math.Abs), 0.3f, 1f); // 無音ではない・はみ出していない (Design の確認: 前兆 0.50・本体 0.78)
            }
        }

        [Fact]
        public void MainLoop_SeamIsNoLouderThanTheMusicItself()
        {
            // ループの終わり → 始まりへ戻る所の段差が、曲の中のふだんの隣のサンプルとの差より大きくない (Design の確認と同じ見方)
            var t = BgmCatalog.FindEvent(BgmCatalog.TradeUfoMainId);
            var bytes = File.ReadAllBytes(Path.Combine(Root(), "Assets", "Resources", CountdownSound.Folder, t.Resource + ".bytes"));
            Assert.True(WavPcm.TryDecode(bytes, out var s, out _, out int rate));
            int from = (int)Math.Round(t.LoopStart * rate), end = (int)Math.Round(t.LoopEnd * rate);
            float typ = 0;
            for (int i = from + 1; i < end; i++) typ = Math.Max(typ, Math.Abs(s[2 * i] - s[2 * (i - 1)]));
            float seam = Math.Abs(s[2 * from] - s[2 * (end - 1)]);
            Assert.True(seam <= typ, $"継ぎ目 {seam} / ふだんの最大 {typ}");
        }
    }
}

using System;
using System.IO;
using System.Linq;
using WakuseiKojocho.Core.Bgm;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>特殊イベントの専用 BGM (Issue #267。古代の信号塔)。聞こえ方は耳でしか確かめられないので、ここは数値 (長さ・ループの継ぎ目) だけ。</summary>
    public class EventBgmTests
    {
        private static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Resources"))) dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("リポジトリの場所が見つからない");
        }

        private static float[] Load(EventBgmTrack t, out int rate)
        {
            var bytes = File.ReadAllBytes(Path.Combine(Root(), "Assets", "Resources", CountdownSound.Folder, t.Cue + ".bytes"));
            Assert.True(WavPcm.TryDecode(bytes, out var s, out int ch, out rate));
            Assert.Equal(1, ch);
            return s;
        }

        [Fact]
        public void TowerTracks_AreInTheEventList_NotInTheSelectableList()
        {
            Assert.Equal(new[] { "tower_omen", "tower_main", "tower_send" }, BgmCatalog.Events.Select(t => t.Cue).ToArray());
            Assert.DoesNotContain(BgmCatalog.All, t => BgmCatalog.Events.Any(e => e.Number == t.Id)); // 仮の番号 11〜13 が既存の曲と重ならない
            Assert.Null(BgmCatalog.FindEvent("nothing"));
        }

        [Fact]
        public void Main_LoopsFrom4To20_AndTheOthersDoNot()
        {
            var main = BgmCatalog.FindEvent(BgmCatalog.TowerMain);
            Assert.True(main.Loops);
            Assert.Equal(4.0, main.LoopStart);
            Assert.Equal(20.0, main.LoopEnd);
            Assert.False(BgmCatalog.FindEvent(BgmCatalog.TowerOmen).Loops);
            Assert.False(BgmCatalog.FindEvent(BgmCatalog.TowerSend).Loops);
            Assert.True(BgmCatalog.FindEvent(BgmCatalog.TowerSend).Overlay);
            Assert.False(main.Overlay);
        }

        [Fact]
        public void Files_HaveTheCatalogLength_AndStayInsideTheRange()
        {
            foreach (var t in BgmCatalog.Events)
            {
                var s = Load(t, out int rate);
                Assert.Equal(32000, rate);
                Assert.Equal(t.Seconds, s.Length / (double)rate, 3);
                Assert.InRange(s.Max(Math.Abs), 0.2f, 0.95f); // 無音ではない・はみ出していない
                Assert.InRange(t.Level, 0.1f, 1f);
            }
        }

        [Fact]
        public void Main_LoopSeamIsContinuous_AndTheStartIsSilent()
        {
            var t = BgmCatalog.FindEvent(BgmCatalog.TowerMain);
            var s = Load(t, out int rate);
            int a = (int)Math.Round(t.LoopStart * rate), b = (int)Math.Round(t.LoopEnd * rate);
            Assert.Equal(b, s.Length);
            Assert.Equal(0f, Math.Abs(s[0]), 4); // 頭は無音から (プチッと鳴らない)
            // ループの終わりの 1 つ先 = ループの頭。その段差が、ふつうの 1 サンプルの動きの範囲に収まっている
            float seam = Math.Abs(s[a] - s[b - 1]);
            float typical = 0;
            for (int i = a; i < a + 2000; i++) typical += Math.Abs(s[i + 1] - s[i]);
            typical /= 2000;
            Assert.True(seam <= typical * 3 + 0.002f, $"継ぎ目の段差 {seam} (ふつう {typical})");
            // 前兆と送った音は、頭と終わりが無音 (重ねても段差が出ない)
            foreach (var cue in new[] { BgmCatalog.TowerOmen, BgmCatalog.TowerSend })
            {
                var o = Load(BgmCatalog.FindEvent(cue), out _);
                Assert.Equal(0f, Math.Abs(o[0]), 4);
                Assert.Equal(0f, Math.Abs(o[o.Length - 1]), 3);
            }
        }
    }
}

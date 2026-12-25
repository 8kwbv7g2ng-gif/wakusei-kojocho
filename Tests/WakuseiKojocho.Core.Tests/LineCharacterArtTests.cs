using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>キャラクターの絵の置き場と名前 (Issue #330)。</summary>
    public sealed class LineCharacterArtTests
    {
        private static readonly LineCharacterPose[] Poses = (LineCharacterPose[])Enum.GetValues(typeof(LineCharacterPose));

        private static string ResourcesDir()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Resources"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return Path.Combine(dir.FullName, "Assets", "Resources");
        }

        private static HashSet<string> AllPaths()
            => new HashSet<string>(LineCharacters.All.SelectMany(d => Poses.Select(p => LineCharacterArt.Path(d, p))));

        [Fact]
        public void Path_FollowsTheRule_AndIsUnique()
        {
            Assert.Equal("Characters/c01/character_01_idle", LineCharacterArt.Path(LineCharacters.Find("c01"), LineCharacterPose.Idle));
            Assert.Equal(LineCharacters.All.Count * Poses.Length, AllPaths().Count);
        }

        [Fact]
        public void Candidates_FallBackToIdle()
        {
            Assert.Equal(new[] { "Characters/c01/character_01_react", "Characters/c01/character_01_idle" },
                LineCharacterArt.Candidates("c01", LineCharacterPose.React));
            Assert.Equal(new[] { "Characters/c01/character_01_idle" }, LineCharacterArt.Candidates("c01", LineCharacterPose.Idle));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("zzz")]
        public void Candidates_UnknownId_IsEmpty_NotAnError(string id)
        {
            foreach (var p in Poses) Assert.Empty(LineCharacterArt.Candidates(id, p));
        }

        /// <summary>名前を間違えた絵は、落ちずに仮の四角になって気づきにくい。置いてある絵がすべて読まれる名前かをここで見る。</summary>
        [Fact]
        public void EveryFileOnDisk_IsReachable()
        {
            string root = ResourcesDir();
            var known = AllPaths();
            var files = Directory.GetFiles(Path.Combine(root, LineCharacterArt.Folder), "*", SearchOption.AllDirectories)
                .Where(f => !f.EndsWith(".meta", StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(files);
            foreach (var f in files)
            {
                Assert.Equal(".png", Path.GetExtension(f));
                string rel = Path.GetRelativePath(root, f).Replace('\\', '/');
                Assert.Contains(rel.Substring(0, rel.Length - ".png".Length), known);
            }
        }

        /// <summary>待機はほかの種類の代わりにもなるので、絵を置くキャラには必ず要る。</summary>
        [Fact]
        public void CharactersWithArt_HaveIdle()
        {
            string root = ResourcesDir();
            foreach (var d in LineCharacters.All)
            {
                if (!Directory.Exists(Path.Combine(root, LineCharacterArt.Folder, d.Id))) continue;
                Assert.True(File.Exists(Path.Combine(root, LineCharacterArt.Path(d, LineCharacterPose.Idle) + ".png")), d.Id);
            }
        }
    }
}

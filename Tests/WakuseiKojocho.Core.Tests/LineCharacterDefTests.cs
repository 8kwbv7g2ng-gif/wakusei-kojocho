using System.Linq;
using WakuseiKojocho.Core.Line;
using Xunit;

namespace WakuseiKojocho.Core.Tests
{
    /// <summary>キャラクター定義の置き場所 (Issue #323)。件数は固定しない。</summary>
    public sealed class LineCharacterDefTests
    {
        [Fact]
        public void Ids_AreNonEmpty_AndUnique()
        {
            Assert.NotEmpty(LineCharacters.All);
            Assert.All(LineCharacters.All, d => Assert.False(string.IsNullOrWhiteSpace(d.Id)));
            Assert.Equal(LineCharacters.All.Count, LineCharacters.All.Select(d => d.Id).Distinct().Count());
        }

        [Fact]
        public void Find_ReturnsEachDef_ByItsId()
        {
            foreach (var d in LineCharacters.All) Assert.Same(d, LineCharacters.Find(d.Id));
            Assert.Null(LineCharacters.Find(null));
            Assert.Null(LineCharacters.Find("zzz"));
        }

        [Fact]
        public void EveryDef_HasNameArtAndUnlock()
        {
            Assert.All(LineCharacters.All, d =>
            {
                Assert.False(string.IsNullOrWhiteSpace(d.Name));
                Assert.False(string.IsNullOrWhiteSpace(d.Art));
                Assert.NotNull(d.Unlock);
                Assert.False(string.IsNullOrWhiteSpace(d.Unlock.Text));
            });
            Assert.Equal(LineCharacters.All.Count, LineCharacters.All.Select(d => d.Art).Distinct().Count());
        }

        [Fact]
        public void Order_FirstStartsUnlocked_AndAbilitiesAscend()
        {
            Assert.Equal(LineUnlockKind.Start, LineCharacters.All[0].Unlock.Kind);
            var abilities = LineCharacters.All.Select(d => (int)d.Ability).ToList();
            Assert.Equal(abilities.OrderBy(x => x), abilities);
        }
    }
}

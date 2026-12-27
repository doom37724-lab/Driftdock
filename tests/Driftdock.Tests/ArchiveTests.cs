using System.IO;
using System.IO.Compression;
using Driftdock.Files;
using Xunit;

namespace Driftdock.Tests;

public class ArchiveTests
{
    [Theory] [InlineData(@"C:\a\Mods.zip", "Mods")] [InlineData(@"C:\a\Big.part1.rar", "Big")] [InlineData(@"C:\a\Big.part01.rar", "Big")] [InlineData(@"C:\a\src.tar.gz", "src")] [InlineData(@"C:\a\v1.2.7z", "v1.2")] [InlineData(@"C:\a\odd .zip", "odd")] [InlineData(@"C:\a\.zip", "Extracted")]
    public void EveryArchiveGetsAGoodFolder(string path, string want) => Assert.Equal(want, Archives.NameFor(path));

    [Theory] [InlineData("a.ZIP", true)] [InlineData("a.rar", true)] [InlineData("a.txt", false)] [InlineData("zip", false)]
    public void KnowsArchives(string name, bool want) => Assert.Equal(want, Archives.Is(name));

    [Fact] public void ASplitArchiveIsUnpackedOnce() => Assert.Equal(["a.part1.rar", "b.zip", "c.part2.rar"], Archives.Whole(["a.part1.rar", "a.part2.rar", "A.part03.rar", "b.zip", "c.part2.rar"]));
    [Fact] public void ADiscStillOpensAsADrive() => Assert.False(Archives.ExplorersOwn(@"C:\a\game.ISO"));

    /// <summary>With whichever program this PC has; a PC without one has nothing to test.</summary>
    [Fact] public async Task UnpacksForReal()
    {
        if (Archives.Find() is not { } a) return; var d = Directory.CreateTempSubdirectory("driftdock zip (1) & ").FullName;
        try
        {
            var zip = Path.Combine(d, "My mods é.zip"); using (var z = ZipFile.Open(zip, ZipArchiveMode.Create)) foreach (var n in new[] { "one.txt", "in/two.txt" }) using (var w = new StreamWriter(z.CreateEntry(n).Open())) w.Write(n);
            var own = Path.Combine(d, Archives.NameFor(zip)); Assert.True(await a.Extract(zip, own)); Assert.Equal("in/two.txt", File.ReadAllText(Path.Combine(own, "in", "two.txt")));
            Assert.True(await a.Extract(zip, d)); Assert.True(File.Exists(Path.Combine(d, "one.txt")));
        }
        finally { Directory.Delete(d, true); }
    }
}

using System.IO;
using Driftdock.Files;

/// <summary>Only ever touches a made-up folder in Temp. Deleted test files are restored from the Recycle Bin again by the undo under test.</summary>
public class FileWorkTests : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("dd-files").FullName;
    string A => Path.Combine(_d, "a"); string B => Path.Combine(_d, "b");
    public FileWorkTests() { FileWork.NoWindows = true; Directory.CreateDirectory(A + "\\sub"); Directory.CreateDirectory(B); File.WriteAllText(A + "\\one.txt", "1"); File.WriteAllText(A + "\\two.txt", "2"); File.WriteAllText(A + "\\sub\\deep.txt", "d"); }
    public void Dispose() => Directory.Delete(_d, true);

    [Fact] public async Task CopyKeepsTheOriginal() { var r = await FileWork.Copy([A + "\\one.txt", A + "\\sub"], B, 0); Assert.True(r.Finished); Assert.Equal("1", File.ReadAllText(B + "\\one.txt")); Assert.True(File.Exists(B + "\\sub\\deep.txt")); Assert.True(File.Exists(A + "\\one.txt")); Assert.Empty(r.Steps); }
    [Fact] public async Task CopyInTheSameFolderMakesASecondOne() { await FileWork.Copy([A + "\\one.txt"], A, 0); Assert.Equal(3, Directory.GetFiles(A).Length); Assert.Equal("1", File.ReadAllText(A + "\\one.txt")); }
    [Fact] public async Task MoveAndBack()
    {
        var r = await FileWork.Move([A + "\\one.txt", A + "\\sub"], B, 0); Assert.True(r.Finished); Assert.Equal(2, r.Steps.Count); Assert.False(File.Exists(A + "\\one.txt")); Assert.True(File.Exists(B + "\\sub\\deep.txt"));
        Assert.True(await FileWork.Undo(r.Steps, 0)); Assert.Equal("1", File.ReadAllText(A + "\\one.txt")); Assert.True(File.Exists(A + "\\sub\\deep.txt")); Assert.Empty(Directory.GetFileSystemEntries(B));
    }
    [Fact] public async Task RenameAndBack()
    {
        var r = await FileWork.Rename(A + "\\one.txt", "eins.txt", 0); Assert.True(File.Exists(A + "\\eins.txt")); Assert.Equal(A + "\\eins.txt", r.Made.Single());
        Assert.True(await FileWork.Undo(r.Steps, 0)); Assert.True(File.Exists(A + "\\one.txt")); Assert.False(File.Exists(A + "\\eins.txt"));
    }
    [Fact] public async Task DeleteGoesToTheBinAndComesBack()
    {
        var r = await FileWork.Delete([A + "\\one.txt", A + "\\sub"], 0); Assert.False(File.Exists(A + "\\one.txt")); Assert.False(Directory.Exists(A + "\\sub"));
        Assert.Equal(2, r.Steps.Count); Assert.All(r.Steps, s => Assert.Contains("$Recycle.Bin", s.To, StringComparison.OrdinalIgnoreCase));
        Assert.True(await FileWork.Undo(r.Steps, 0)); Assert.Equal("1", File.ReadAllText(A + "\\one.txt")); Assert.Equal("d", File.ReadAllText(A + "\\sub\\deep.txt")); Assert.All(r.Steps, s => Assert.False(File.Exists(s.To)));
    }
    [Fact] public async Task RestoreNeverReplacesANewerFile()
    {
        var r = await FileWork.Delete([A + "\\one.txt"], 0); File.WriteAllText(A + "\\one.txt", "newer");
        Assert.False(await FileWork.Undo(r.Steps, 0)); Assert.Equal("newer", File.ReadAllText(A + "\\one.txt"));
        File.Delete(A + "\\one.txt"); Assert.True(await FileWork.Undo(r.Steps, 0)); Assert.Equal("1", File.ReadAllText(A + "\\one.txt"));
    }
    [Fact] public async Task NewFolderFindsAFreeName() { var r = await FileWork.NewFolder(A, "sub", 0); Assert.Equal(2, Directory.GetDirectories(A).Length); Assert.True(Directory.Exists(r.Made.Single())); }
    [Fact] public void FolderIntoItself() { Assert.True(FileWork.IntoItself([@"C:\x"], @"C:\x\y")); Assert.True(FileWork.IntoItself([@"C:\x\"], @"c:\X")); Assert.False(FileWork.IntoItself([@"C:\x"], @"C:\xy")); }
}

public class ListingTests
{
    static Entry E(string n, bool f = false, long s = 0) => new(n, n, f, s, DateTime.MinValue, false);
    [Fact] public void NumbersInNamesCount() => Assert.Equal(["dir", "a2", "a10"], Listing.Sort([E("a10"), E("a2"), E("dir", true)], SortBy.Name, false, e => e.Size).Select(e => e.Name));
    [Fact] public void BiggestFirst() => Assert.Equal(["big", "dir", "small"], Listing.Sort([E("small", false, 1), E("dir", true, 50), E("big", false, 99)], SortBy.Size, true, e => e.Size).Select(e => e.Name));
    [Theory] [InlineData("ok.txt", true)] [InlineData("", false)] [InlineData("a:b", false)] [InlineData("con.txt", false)] [InlineData("com1", false)] [InlineData("end.", false)] [InlineData("comic", true)] [InlineData("..", false)]
    public void Names(string n, bool ok) => Assert.Equal(ok, Listing.BadName(n) is null);
}

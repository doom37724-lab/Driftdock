using System.IO;
using Driftdock.Sys;

/// <summary>Only runs when DRIFTDOCK_LIVE=1, after a release: an older Driftdock must find it on the real GitHub and download it whole.</summary>
public class LiveUpdateTest
{
    [Fact]
    public async Task AnOlderDriftdockFindsAndDownloadsTheNewestRelease()
    {
        if (Environment.GetEnvironmentVariable("DRIFTDOCK_LIVE") != "1") return;
        var d = Directory.CreateTempSubdirectory("dd-live").FullName;
        try
        {
            var u = new Updates(); var (a, r) = await u.Ask(new(0, 0, 9)); Assert.Equal(UpdateAnswer.Newer, a); Assert.Equal(Updates.Mine, r!.Version);
            Assert.Equal(UpdateAnswer.Newest, (await u.Ask(Updates.Mine)).Item1);
            var f = await u.Download(r, d); Assert.NotNull(f); Assert.Equal(r.Size, new FileInfo(f).Length);
        }
        finally { Directory.Delete(d, true); }
    }
}

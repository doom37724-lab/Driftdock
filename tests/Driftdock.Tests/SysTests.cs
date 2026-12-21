using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using Driftdock.Sys;

public class ReminderTests
{
    static readonly DateTime Now = new(2026, 12, 19, 15, 0, 0);   // a Saturday afternoon
    [Theory]
    [InlineData("pizza in 12 min", "Pizza", "2026-12-19 15:12")]
    [InlineData("in 2 hours check the oven", "Check the oven", "2026-12-19 17:00")]
    [InlineData("stretch in half an hour", "Stretch", "2026-12-19 15:30")]
    [InlineData("stretch in an hour", "Stretch", "2026-12-19 16:00")]
    [InlineData("remind me to call mum at 6pm", "Call mum", "2026-12-19 18:00")]
    [InlineData("call mum at 6", "Call mum", "2026-12-19 18:00")]
    [InlineData("bins tomorrow 8:30", "Bins", "2026-12-20 08:30")]
    [InlineData("bins at 8:30 tomorrow", "Bins", "2026-12-20 08:30")]
    [InlineData("movie tonight at 9", "Movie", "2026-12-19 21:00")]
    [InlineData("movie at 9 tonight", "Movie", "2026-12-19 21:00")]
    [InlineData("wake up at 7am", "Wake up", "2026-12-20 07:00")]
    [InlineData("pay rent tomorrow", "Pay rent", "2026-12-20 09:00")]
    [InlineData("meeting 14:00", "Meeting", "2026-12-20 14:00")]
    [InlineData("in 5 min", "Reminder", "2026-12-19 15:05")]
    [InlineData("snack at 12am", "Snack", "2026-12-20 00:00")]
    public void Reads(string typed, string text, string due) => Assert.Equal((text, DateTime.Parse(due)), ReminderText.Read(typed, Now));
    [Theory]
    [InlineData("buy milk")]
    [InlineData("buy 12 eggs")]
    [InlineData("at 25:00 x")]
    [InlineData("x 13pm")]
    [InlineData("x 10:75")]
    [InlineData("")]
    public void AsksWhenThereIsNoTime(string typed) => Assert.Null(ReminderText.Read(typed, Now));
}

public class PaletteTests
{
    static byte[] Dots(params (int n, byte r, byte g, byte b)[] c) => c.SelectMany(x => Enumerable.Repeat(new byte[] { x.b, x.g, x.r, 255 }, x.n).SelectMany(v => v)).ToArray();
    [Fact] public void RedOnBlackIsRed() { var a = Palette.From(Dots((700, 0, 0, 0), (300, 200, 10, 12))).Accent; Assert.True(a.R > 200 && a.R > a.G + 60 && a.R > a.B + 60); }
    [Fact] public void BlueWins() { var a = Palette.From(Dots((600, 10, 50, 220), (100, 220, 30, 30))).Accent; Assert.True(a.B > a.R + 40); }
    [Fact] public void GreyHasNoColour() => Assert.Equal(Scheme.Neutral, Palette.From(Dots((500, 120, 120, 120), (500, 20, 20, 20))));
    [Fact] public void MoonlightIsCoolAndIconsDoNotCount()
    {
        var s = Palette.From(Dots((700, 10, 12, 12), (200, 60, 72, 72), (90, 200, 240, 232), (3, 250, 30, 30)));
        Assert.NotEqual(Scheme.Neutral, s); Assert.True(s.Accent.G > s.Accent.R + 8 && s.Accent.B > s.Accent.R + 8);
    }
    [Fact] public void NothingIsNeutral() => Assert.Equal(Scheme.Neutral, Palette.From([]));
    [Fact] public void EveryHueReadsOnGlass()
    {
        for (int h = 0; h < 360; h += 5)
        {
            double r = h * Math.PI / 180; byte C(double o) => (byte)Math.Clamp(128 + 127 * Math.Cos(r - o), 0, 255);
            var s = Palette.From(Dots((100, C(0), C(2.094), C(4.189))));
            Assert.True((Palette.Luminance(s.Accent) + .05) / (Palette.Luminance(s.Tint) + .05) > 4.5, $"hue {h}");
        }
    }
    [Fact] public void TwoColouredPictureGivesBoth()
    {
        var s = Palette.From(Dots((500, 220, 20, 20), (300, 20, 40, 220)));
        Assert.True(s.Accent.R > s.Accent.B && s.Accent2.B > s.Accent2.R);
    }
    [Fact] public void BrightPictureGetsMoreCover() => Assert.True(Palette.From(Dots((900, 250, 250, 250), (100, 250, 60, 60))).Cover > Palette.From(Dots((900, 5, 5, 5), (100, 200, 20, 20))).Cover);
    [Fact] public void AnyOwnGradientStaysReadable()
    {
        for (int r = 0; r < 256; r += 51) for (int g = 0; g < 256; g += 51) for (int b = 0; b < 256; b += 51)
        {
            var s = Palette.FromPair(new((byte)r, (byte)g, (byte)b), new((byte)b, (byte)r, (byte)g));
            foreach (var t in new[] { s.Tint, s.Tint2 }) Assert.True(1.05 / (Palette.Luminance(t) + .05) > 7, $"{r} {g} {b}");
            Assert.True((Palette.Luminance(s.Accent) + .05) / (Palette.Luminance(s.Tint) + .05) > 2.5, $"accent {r} {g} {b}");
        }
    }
    [Theory] [InlineData("#F05C62", true)] [InlineData(" f05c62", true)] [InlineData("#F05", false)] [InlineData("red", false)] [InlineData("-12345", false)] [InlineData(null, false)]
    public void ReadsColourCodes(string? t, bool ok) => Assert.Equal(ok, Rgb.Read(t) is not null);
}

public class SearchTests
{
    static Found A(string n) => new(n, "App", n, true);
    [Fact] public void BestFirst() => Assert.Equal(["Spotify", "Open Spot", "Hotspot"], Search.Rank([A("Hotspot"), A("Open Spot"), A("Spotify"), A("Paint")], "spot").Select(a => a.Name));
    [Fact] public void Initials() => Assert.Equal("Visual Studio Code", Search.Rank([A("Visual Studio Code"), A("Notes")], "vsc").Single().Name);
    [Fact] public void EmptyFindsNothing() => Assert.Empty(Search.Rank([A("x")], "  "));
    [Fact] public void TypedMarksCannotChangeTheQuestion()
    {
        var q = Search.Query("a' OR 1=1 -- \"x")!;
        Assert.DoesNotContain("--", q); Assert.Contains("\"a*\"", q); Assert.Contains("\"11*\"", q);
        Assert.Null(Search.Query("'\"*;--"));
    }
}

public class FullScreenTests
{
    static Native.RECT R(int l, int t, int r, int b) => new() { Left = l, Top = t, Right = r, Bottom = b };
    static readonly Native.RECT S = R(0, 0, 2560, 1440), W = R(0, 0, 2560, 1392);
    [Fact] public void Game() => Assert.Equal(Front.FullScreen, FullScreen.Judge(S, S, W, false, false));
    [Fact] public void MaximizedBrowser() => Assert.Equal(Front.Maximized, FullScreen.Judge(R(-8, -8, 2568, 1400), S, W, true, true));
    [Fact] public void MaximizedWithHiddenTaskbar() => Assert.Equal(Front.Maximized, FullScreen.Judge(R(-8, -8, 2568, 1448), S, S, true, true));
    [Fact] public void FullScreenVideo() => Assert.Equal(Front.FullScreen, FullScreen.Judge(S, S, W, true, false));
    [Fact] public void MaximizedOverTheWholeScreen() => Assert.Equal(Front.Maximized, FullScreen.Judge(S, S, S, true, true));
    [Fact] public void Window() => Assert.Equal(Front.Normal, FullScreen.Judge(R(100, 100, 900, 700), S, W, false, true));
}

public class ClipTests
{
    static Clip T(string s) => new(s, null, null, DateTime.Now);
    [Fact] public void SameTextMovesUp() { var c = new Clips(); c.Add(T("a")); c.Add(T("b")); c.Add(T("a")); Assert.Equal(["a", "b"], c.All.Select(x => x.Text)); }
    [Fact] public void KeepsAFew() { var c = new Clips(); for (int i = 0; i < 60; i++) c.Add(T("" + i)); Assert.Equal(Clips.Most, c.All.Count); Assert.Equal("59", c.All[0].Text); }
    [Theory]
    [InlineData("ExcludeClipboardContentFromMonitorProcessing", 1, true)]
    [InlineData("CanIncludeInClipboardHistory", 0, true)]
    [InlineData("CanIncludeInClipboardHistory", 1, false)]
    public void PasswordManagersAreLeftAlone(string mark, int v, bool hidden)
    {
        var d = new DataObject(); d.SetData(DataFormats.UnicodeText, "secret"); d.SetData(mark, new MemoryStream(BitConverter.GetBytes(v)));
        Assert.Equal(hidden, Clips.IsPrivate(d));
    }
}

public class StoreTests : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("dd").FullName;
    public void Dispose() => Directory.Delete(_d, true);
    [Fact] public void Remembers() { new Store(_d).Set(s => s with { VideoMode = true, Reminders = [new(Guid.NewGuid(), "x", DateTime.Now)] }); var b = new Store(_d).Now; Assert.True(b.VideoMode); Assert.Single(b.Reminders); }
    [Fact] public void BrokenFileIsKeptAside() { File.WriteAllText(_d + "/settings.json", "{oops"); Assert.True(new Store(_d).Now.DockOn); Assert.True(File.Exists(_d + "/settings.json.broken")); }
    [Fact] public async Task WaitsWhenSomethingElseReadsTheFile()
    {
        var s = new Store(_d); s.Set(x => x with { VideoMode = true });
        var open = new FileStream(_d + "/settings.json", FileMode.Open, FileAccess.Read, FileShare.Read); var let = Task.Run(async () => { await Task.Delay(50); open.Dispose(); });
        s.Set(x => x with { DockOn = false }); await let; Assert.False(new Store(_d).Now.DockOn);
    }
    [Fact] public void EmptyWordsInTheFile() { File.WriteAllText(_d + "/settings.json", "{\"Reminders\":null}"); Assert.Empty(new Store(_d).Now.Reminders); }
}

public class UpdateTests : IDisposable
{
    readonly string _d = Directory.CreateTempSubdirectory("dd").FullName;
    public void Dispose() => Directory.Delete(_d, true);
    sealed class Fake(Func<HttpRequestMessage, HttpResponseMessage> f) : HttpMessageHandler { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) => Task.FromResult(f(r)); }
    static readonly byte[] File1 = Encoding.ASCII.GetBytes("installer");
    static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
    static string Json(string tag = "v9.1.0", string? url = null, string? hash = null, string draft = "false") =>
        $$"""{"draft":{{draft}},"prerelease":false,"tag_name":"{{tag}}","assets":[{"name":"Driftdock-Setup-{{tag.TrimStart('v')}}.exe","size":9,"digest":"sha256:{{hash ?? Sha(File1)}}","browser_download_url":"{{url ?? $"https://github.com/{Updates.Repo}/releases/download/{tag}/Driftdock-Setup-{tag.TrimStart('v')}.exe"}}"}]}""";
    static Release? R(string j) => Updates.Read(Encoding.UTF8.GetBytes(j));

    [Fact] public void ReadsAGoodRelease() => Assert.Equal(new Version(9, 1, 0), R(Json())!.Version);
    [Fact] public void OtherAddressIsRefused() => Assert.Null(R(Json(url: "https://example.com/Driftdock-Setup-9.1.0.exe")));
    [Fact] public void NoHashIsRefused() => Assert.Null(R(Json(hash: "")));
    [Theory] [InlineData("9.1.0")] [InlineData("v9.1")] [InlineData("v9.1.0-beta")] [InlineData("v../../x")] public void OddTagsAreRefused(string t) => Assert.Null(R(Json(t)));
    [Fact] public void DraftIsRefused() => Assert.Null(R(Json(draft: "true")));
    [Fact] public void NonsenseIsRefused() { Assert.Null(R("[]")); Assert.Null(R("hello")); Assert.Null(R("{}")); }
    [Fact] public async Task OldReleaseIsNotNewer()
    {
        var u = new Updates(() => new Fake(_ => new(HttpStatusCode.OK) { Content = new StringContent(Json("v0.9.0")) }));
        Assert.Equal(UpdateAnswer.Newest, (await u.Ask(new(0, 10, 0))).Item1); Assert.Equal(UpdateAnswer.Newer, (await u.Ask(new(0, 8, 9))).Item1);
    }
    [Fact] public async Task OfflineIsNoAnswer() => Assert.Equal(UpdateAnswer.NoAnswer, (await new Updates(() => new Fake(_ => throw new HttpRequestException())).Ask(new(0, 1, 0))).Item1);
    [Theory] [InlineData("installer", true)] [InlineData("tampered!", false)] [InlineData("far too long", false)] [InlineData("short", false)]
    public async Task OnlyTheRightFileIsKept(string body, bool ok)
    {
        var u = new Updates(() => new Fake(_ => new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes(body)) }));
        var f = await u.Download(R(Json())!, _d);
        Assert.Equal(ok, f is not null); Assert.Equal(ok ? 1 : 0, Directory.GetFiles(_d).Length);
    }
}

public class EndTaskTests
{
    /// <summary>A real program that hangs on purpose (its window is never shown, so it takes nothing from you): it stops answering, and End task still ends it.</summary>
    [Fact] public void EndsAProgramThatHangs()
    {
        var ps = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = 'dd-hang-test'; $null = $f.Handle; Start-Sleep 600\"") { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            nint w = 0; for (int i = 0; i < 300 && w == 0; i++) { Thread.Sleep(50); w = Driftdock.Sys.Native.FindWindowW(null, "dd-hang-test"); }
            Assert.NotEqual(0, w); Assert.Equal(ps.Id, AppWindows.Owner(w));
            Assert.Equal(1, AppWindows.End([w])); Assert.True(ps.WaitForExit(5000));
        }
        finally { if (!ps.HasExited) ps.Kill(); }
    }
    [Theory] [InlineData("explorer")] [InlineData("driftdock")] [InlineData("applicationframehost")] [InlineData("")]
    public void NeverEndsWindowsOwnParts(string name) => Assert.True(AppWindows.Kept(name));
    [Fact] public void LeavesExplorerAlone() { var w = Driftdock.Sys.Native.FindWindowW("Shell_TrayWnd", null); Assert.Equal(0, AppWindows.End([w])); }
}

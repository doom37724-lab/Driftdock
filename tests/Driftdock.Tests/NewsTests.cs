using System.Net;
using System.Net.Http;
using System.Text;
using Driftdock.Sys;

namespace Driftdock.Tests;

public class SiteTests
{
    [Theory]
    [InlineData("twitch.tv", "https://twitch.tv/", "twitch.tv")] [InlineData(" www.YouTube.com ", "https://www.youtube.com/", "youtube.com")] [InlineData("https://github.com/doom37724-lab/Driftdock", "https://github.com/doom37724-lab/Driftdock", "github.com/doom37724-lab/Driftdock")]
    [InlineData("http://localhost:8080", "http://localhost:8080/", "localhost:8080")] [InlineData("http://192.168.1.5:8096/web", "http://192.168.1.5:8096/web", "192.168.1.5:8096/web")] [InlineData("docs.google.com/document?id=1", "https://docs.google.com/document?id=1", "docs.google.com/document")]
    public void IsASite(string typed, string url, string name) { var s = Sites.Read(typed); Assert.Equal(url, s?.Url); Assert.Equal(name, s?.Name); }
    [Theory]
    [InlineData("")] [InlineData("notepad")] [InlineData("readme.txt")] [InlineData("main.py")] [InlineData("setup.exe")] [InlineData("holiday photos.zip")] [InlineData("12.5")] [InlineData("1.2.3.4")] [InlineData("v0.4.1")] [InlineData("e.g.")] [InlineData("a..com")]
    [InlineData("javascript:alert(1)")] [InlineData("file:///C:/Windows")] [InlineData("ms-settings:bluetooth")] [InlineData(@"C:\Windows\notepad.exe")] [InlineData(@"\\server\share.com")] [InlineData("https://bank.com@evil.com")] [InlineData("me@gmail.com")] [InlineData("https://a.com\" --flag")]
    public void IsNotASite(string typed) => Assert.Null(Sites.Read(typed));
    [Fact] public void SettingsOnlyKeepRealSites()
    {
        var l = Sites.Clean([new("Calculator", @"C:\Windows\System32\calc.exe"), null, new("x", null!), new("Twitch", "https://twitch.tv/"), new("Again", "https://TWITCH.tv"), new("Bad", "file:///c:/x")]);
        Assert.Equal("https://twitch.tv/", Assert.Single(l).Url); Assert.Equal(Sites.Most, Sites.Clean(Enumerable.Range(0, 20).Select(i => new Site("a", $"https://a{i}.com"))).Count);
    }
    [Fact] public void ComesFirstInSearch() { var f = Search.Apps("twitch.tv")[0]; Assert.Equal("https://twitch.tv/", f.Site?.Url); Assert.False(f.IsApp); }
}

public class BeatTests
{
    [Fact] public void SilenceIsFlatAndNeedsNoDrawing() { var b = new Beat(); for (int i = 0; i < 40; i++) b.Next(0); Assert.All(b.Now, x => Assert.Equal(0, x)); Assert.False(b.Next(0)); }
    [Fact] public void QuietSongsMoveToo() { var b = new Beat(); float most = 0; for (int i = 0; i < 1500; i++) { b.Next(i % 10 < 3 ? .03f : .005f); if (i > 1000) most = Math.Max(most, b.Now.Max()); } Assert.True(most > .5f, $"{most}"); }
    [Fact] public void NeverLeavesItsBox() { var b = new Beat(); foreach (var f in new[] { float.NaN, float.PositiveInfinity, -3, 7, 1, 0, .5f }) { b.Next(f); Assert.All(b.Now, x => Assert.InRange(x, 0, 1)); } }
}

public class MixerTests
{
    [Fact] public void WindowsSoundsComeLast() => Assert.Equal(["Discord", "Spotify", "Windows sounds"], Mixer.Order([new("", "Windows sounds", 1, false), new("s", "Spotify", 1, false), new("d", "Discord", 1, false)]).Select(a => a.Name));
    [Theory] [InlineData(0, 50, 100, 50)] [InlineData(20, 20, 220, 0)] [InlineData(0, 300, 255, 100)] [InlineData(5, 5, 5, null)] public void ScreensCountInTheirOwnWay(uint min, uint now, uint max, int? percent) => Assert.Equal(percent, Brightness.Percent(min, now, max));
    [Theory] [InlineData(0, 100, 70, 70)] [InlineData(20, 220, 50, 120)] [InlineData(0, 255, 500, 255)] [InlineData(10, 90, -4, 10)] public void AndAreSetInIt(uint min, uint max, int percent, uint raw) => Assert.Equal(raw, Brightness.Raw(min, max, percent));
}

public class WeatherTests
{
    sealed class Net(Func<string, string?> answer, List<string> asked) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken c) { var u = r.RequestUri!.ToString(); lock (asked) asked.Add(u); return answer(u) is { } a ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(a) }) : throw new HttpRequestException("no internet"); }
    }
    const string Place = """{"results":[{"name":"Elsewhere","latitude":1.0,"longitude":2.0,"country":"Spain","postcodes":["10002"]},{"name":"New York","latitude":40.71427,"longitude":-74.00597,"country":"United States","admin1":"New York","postcodes":["10001","10002"]}]}""";
    const string Sky = """{"current":{"temperature_2m":53.5,"apparent_temperature":-0.4,"weather_code":0,"is_day":0},"daily":{"time":["2026-12-23","2026-12-24","2026-12-25"],"weather_code":[51,75,null],"temperature_2m_max":[58.8,31.4,null],"temperature_2m_min":[35.5,20.6,null],"precipitation_probability_max":[13,null,null]}}""";

    [Theory] [InlineData("10001", "10001", true)] [InlineData(" 10001-1234 ", "10001", true)] [InlineData("SW1A 1AA", "SW1A 1AA", true)] [InlineData("Austin,  Texas", "Austin, Texas", false)] public void Reads(string typed, string text, bool code) => Assert.Equal((text, code), Weather.Clean(typed));
    [Theory] [InlineData("")] [InlineData("1")] [InlineData("10001&x=1")] [InlineData("a/b/c")] [InlineData("<script>")] public void NotAPlace(string typed) => Assert.Null(Weather.Clean(typed));
    [Fact] public void OnlyThePlaceWithThatCode()
    {
        var s = Weather.Place(Encoding.UTF8.GetBytes(Place), "10001", true); Assert.Equal(new("10001", "New York, New York", 40.71, -74.01), s);
        Assert.Null(Weather.Place(Encoding.UTF8.GetBytes(Place), "99999", true)); Assert.Null(Weather.Place("{}"u8.ToArray(), "10001", true)); Assert.Null(Weather.Place("<html>"u8.ToArray(), "10001", true));
        Assert.Equal("New York, New York", Weather.Place(Encoding.UTF8.GetBytes(Place), "York, New York", false)?.Name);
    }
    [Fact] public void ReadsTheAnswer()
    {
        var f = Weather.Read(Encoding.UTF8.GetBytes(Sky))!; Assert.Equal((54, 0, Skies.Clear, "Clear", false), (f.Now, f.Feels, f.Sky, f.Words, f.Light));
        Assert.Equal([new(new(2026, 12, 23), Skies.Rain, 59, 36, 13), new(new(2026, 12, 24), Skies.Snow, 31, 21, null)], f.Days);
        foreach (var bad in new[] { "", "{}", "[]", "null", """{"current":{},"daily":{}}""", Sky.Replace("53.5", "\"hot\""), Sky.Replace("[58.8,31.4,null]", "[58.8]") }) Assert.Null(Weather.Read(Encoding.UTF8.GetBytes(bad)));
    }
    [Fact] public void TheQuestionUsesPointsEverywhere()
    {
        var was = System.Globalization.CultureInfo.CurrentCulture; try { System.Globalization.CultureInfo.CurrentCulture = new("de-DE"); Assert.Contains("latitude=40.71&longitude=-74.01&", Weather.Url(new("", "", 40.71, -74.01), false)); } finally { System.Globalization.CultureInfo.CurrentCulture = was; }
    }
    [Fact] public async Task AsksNothingWithoutAPlaceAndOnlyOnceWithOne()
    {
        var asked = new List<string>(); var w = new Weather(() => new Net(_ => Sky, asked)); w.Look(null); await Task.Delay(100); Assert.Empty(asked);
        var s = new Spot("10001", "New York", 40.71, -74.01); for (int i = 0; i < 20; i++) { w.Look(s); await Task.Delay(10); }
        Assert.Single(asked); Assert.DoesNotContain("10001", asked[0]); Assert.Equal(54, w.Now?.Now); w.Look(null); Assert.Null(w.Now);
    }
    [Fact] public async Task NoInternetIsNotTheSameAsNoPlace()
    {
        var asked = new List<string>(); Assert.Equal((null, false), await new Weather(() => new Net(_ => null, asked)).Find("10001")); Assert.Equal((null, true), await new Weather(() => new Net(_ => "{}", asked)).Find("10001"));
        Assert.Equal("New York, New York", (await new Weather(() => new Net(_ => Place, asked)).Find("10001-0001")).spot?.Name);
        var w = new Weather(() => new Net(_ => null, asked)); w.Look(new("1", "x", 1, 1)); await Task.Delay(150); Assert.True(w.Failed); Assert.Null(w.Now);
    }
}

public class DragTests
{
    [Theory] [InlineData(6.5, 0)] [InlineData(106.5, 1)] [InlineData(56.5, .5)] [InlineData(-40, 0)] [InlineData(900, 1)] public void TheDotIsUnderTheMouse(double x, double v) => Assert.Equal(v, Driftdock.Ui.Drag.Value(x, 0, 1, 113, 13), 6);
    [Fact] public void ThereAndBack() { for (double v = 0; v <= 359; v += 7) Assert.Equal(v, Driftdock.Ui.Drag.Value(Driftdock.Ui.Drag.Place(v, 0, 359, 240, 17), 0, 359, 240, 17), 6); Assert.Equal(0, Driftdock.Ui.Drag.Value(5, 0, 1, 3, 13)); }
}

public class WavesTests
{
    [Fact] public void SilenceIsFlatAndNeedsNoDrawing() { var w = new Waves(64); for (int i = 0; i < 200; i++) w.Next(i < 60 ? .5f : 0); Assert.All(w.Now, x => Assert.Equal(0, x)); Assert.False(w.Next(0)); }
    [Fact] public void TheSameOnBothSidesAndInItsBox() { var w = new Waves(64); foreach (var f in Enumerable.Range(0, 300).Select(i => i % 9 == 0 ? float.NaN : i % 7 / 5f)) { w.Next(f); for (int i = 0; i < 64; i++) { Assert.InRange(w.Now[i], 0, 1); Assert.Equal(w.Now[i], w.Now[63 - i], 4); } } }
    [Fact] public void ABeatRunsOutwards() { var w = new Waves(64); for (int i = 0; i < 3; i++) w.Next(1); Assert.True(w.Now[32] > .2f); Assert.True(w.Now[2] < .05f); }
    [Fact] public void RestsWhenItShould()
    {
        var s = new Settings(); Assert.True(Driftdock.Ui.Stage.May(s, true, Front.Normal, false)); Assert.False(Driftdock.Ui.Stage.May(s, false, Front.Normal, false)); Assert.False(Driftdock.Ui.Stage.May(s, true, Front.FullScreen, false)); Assert.False(Driftdock.Ui.Stage.May(s, true, Front.Normal, true));
        Assert.False(Driftdock.Ui.Stage.May(s with { Graphics = false }, true, Front.Normal, false)); Assert.False(Driftdock.Ui.Stage.May(s with { DockWaves = false, Scene = Scene.Off }, true, Front.Normal, false));
    }
}

public class RemoteTests
{
    [Theory] [InlineData("status", Ask.Status)] [InlineData(" graphics ", Ask.Graphics)] [InlineData("start", Ask.Start)] [InlineData("video", Ask.Video)] [InlineData("scene", Ask.Scene)] public void Plain(string line, Ask a) => Assert.Equal(new Order(a), Remote.Read(line));
    [Fact] public void WithMore()
    {
        Assert.Equal(new Order(Ask.Open, 5), Remote.Read("open weather")); Assert.Equal(new Order(Ask.Volume, Step: -5, App: "Voice chat"), Remote.Read("volume -5 Voice chat")); Assert.Equal(new Order(Ask.Mute, App: "Steam Web Helper"), Remote.Read("mute Steam Web Helper")); Assert.Equal(Scene.Ring, Remote.Read("scene ring")?.Scene);
    }
    [Theory] [InlineData("")] [InlineData("open")] [InlineData("open C:\\Windows\\notepad.exe")] [InlineData("open https://evil.com")] [InlineData("run cmd")] [InlineData("scene 77")] [InlineData("scene 2")] [InlineData("volume 5")] [InlineData("volume 900 x")] [InlineData("mute")] [InlineData("graphics off now")] public void NothingElse(string line) => Assert.Null(Remote.Read(line));
    [Fact] public void TooLong() => Assert.Null(Remote.Read("mute " + new string('a', 300)));
    [Fact] public async Task AnswersOneAfterTheOther()
    {
        using var r = new Remote(o => new { ok = true, what = o.What.ToString() }); r.Start();
        foreach (var (line, want) in new[] { ("status\n", "Status"), ("nonsense\n", "unknown"), ("open music\n", "Open") })
        {
            await using var c = new System.IO.Pipes.NamedPipeClientStream(".", Remote.Name, System.IO.Pipes.PipeDirection.InOut); await c.ConnectAsync(5000); await c.WriteAsync(Encoding.UTF8.GetBytes(line));
            using var read = new System.IO.StreamReader(c); Assert.Contains(want, await read.ReadLineAsync());
        }
    }
}

public class WinKeyTests
{
    const uint Win = 0x5B, E = 0x45, A = 0x41; const byte Mask = 0xE8;
    static string Play(bool start, bool folders, params (uint key, bool up)[] keys) { var k = new WinKey.Keys { Start = start, Folders = folders }; uint t = 100; return string.Join(" ", keys.Select(x => { var (h, a, b) = k.Next(x.key, x.up, t += 40, false); return (h ? "held" : "-") + (a != 0 ? $"+{a:X}" : "") + (b != 0 ? $"+{b:X}" : ""); })); }
    [Fact] public void AloneOpensStart() => Assert.Equal("-+E8 -+9F", Play(true, true, (Win, false), (Win, true)));
    [Fact] public void WithAnotherKeyNothingHappens() => Assert.Equal("-+E8 - - -", Play(true, true, (Win, false), (A, false), (A, true), (Win, true)));
    [Fact] public void WithEOpensFiles() => Assert.Equal("-+E8 held+9D held held -", Play(true, true, (Win, false), (E, false), (E, false), (E, true), (Win, true)));
    [Fact] public void WithEWhenWindowsStartIsWanted() => Assert.Equal("- held+E8+9D held -", Play(false, true, (Win, false), (E, false), (E, true), (Win, true)));
    [Fact] public void WindowsStartStaysPossible() => Assert.Equal("- -", Play(false, true, (Win, false), (Win, true)));
    [Fact] public void EIsWindowsOwnWhenFoldersAre() => Assert.Equal("-+E8 - - -", Play(true, false, (Win, false), (E, false), (E, true), (Win, true)));
    [Fact] public void AnOrdinaryEIsNeverTouched() => Assert.Equal("- - -+E8 -+9F - -", Play(true, true, (E, false), (E, true), (Win, false), (Win, true), (E, false), (E, true)));
    [Fact] public void EReleasedLast() => Assert.Equal("-+E8 held+9D - held - -", Play(true, true, (Win, false), (E, false), (Win, true), (E, true), (E, false), (E, true)));
    [Fact] public void WithShiftItIsLeftAlone() { var k = new WinKey.Keys { Start = true, Folders = true }; k.Next(Win, false, 100, false); Assert.Equal((false, (byte)0, (byte)0), k.Next(E, false, 140, true)); }
    [Fact] public void AfterALockedScreenEIsTyped() { var k = new WinKey.Keys { Start = true, Folders = true }; k.Next(Win, false, 100, false); Assert.False(k.Next(E, false, 60_000, false).hold); }
    [Fact] public void AfterAMissedReleaseEIsTyped() { var k = new WinKey.Keys { Start = true, Folders = true }; k.Next(Win, false, 100, false); Assert.Equal((false, (byte)0, (byte)0), k.Next(E, false, 1100, false, false)); Assert.False(k.Next(E, true, 1140, false, false).hold); Assert.False(k.Next(E, false, 1200, false, true).hold); }
    [Fact] public void ChangedHalfwayDoesNotOpenBoth() { var k = new WinKey.Keys { Folders = true }; k.Next(Win, false, 100, false); k.Start = true; Assert.Equal((false, (byte)0, (byte)0), k.Next(Win, true, 140, false)); }
}

public class TheirStartTests
{
    [Theory]
    [InlineData(true, false, true, false, false, "OpenOurs")]   // came up by itself
    [InlineData(true, false, true, false, true, "GoBack")]      // the key was meant to close ours
    [InlineData(true, true, true, false, false, "Nothing")]     // once is enough, never a tug of war
    [InlineData(true, false, false, false, false, "Nothing")]   // the owner chose the one of Windows
    [InlineData(true, false, true, true, false, "Nothing")]     // the real taskbar was asked for
    [InlineData(false, false, true, false, false, "Nothing")]
    public void WhatToDo(bool now, bool before, bool wanted, bool peek, bool justClosed, string what) => Assert.Equal(what, TheirStart.What(now, before, wanted, peek, justClosed).ToString());
    [Theory] [InlineData("StartMenuExperienceHost", false, true)] [InlineData("SearchHost", true, true)] [InlineData("SearchHost", false, false)] [InlineData("ShellExperienceHost", true, false)] [InlineData("", true, false)]
    public void StartHasSearchInFront(string panel, bool startShown, bool want) => Assert.Equal(want, TheirStart.IsStart(panel, startShown));
    [Fact] public void ProgramsOfAnAdministratorAreOutOfReach()
    {
        if (Environment.IsPrivilegedProcess) return; Assert.False(TheirStart.OutOfReach((uint)Environment.ProcessId)); Assert.False(TheirStart.OutOfReach((nint)0));
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("winlogon")) Assert.True(TheirStart.OutOfReach((uint)p.Id));
        if (Native.GetShellWindow() is var h and not 0) Assert.False(TheirStart.OutOfReach(h));
    }
    [Fact] public void OtherWindowsAreNotIt() { Assert.False(TheirStart.Is(0)); Assert.False(TheirStart.KeyIsTheirs(Native.GetShellWindow())); }
}

/// <summary>The menu shows everything, and the owner's browser is found and shown.</summary>
public class MenuTests
{
    static Found App(string name, string id, string? exe = null) => new(name, "App", Search.AppsFolder + id, true) { Exe = exe };

    [Fact] public void TheOwnersBrowserComesFirst()
    {
        List<Found> all = [App("Settings", "S!App"), App("Microsoft Edge", "MSEdge", @"C:\Edge\msedge.exe"), App("Opera Air Browser", "Opera.123", @"C:\Opera Air\opera.exe"), App("Notepad", "N!App"), App("Firefox", "Moz!App")];
        var opera = Search.PickBrowser(all, @"c:\opera air\OPERA.exe", ""); Assert.Equal("Opera Air Browser", opera!.Name);
        Assert.Equal(["Opera Air Browser", "Settings", "Notepad"], Driftdock.Ui.StartWindow.Starters(all, opera).Select(p => p.Name));
        Assert.Equal("Firefox", Search.PickBrowser(all, @"C:\WindowsApps\firefox.exe", "Moz!App")!.Name);   // one from the Store only has an id
        Assert.Equal(["Microsoft Edge", "Settings", "Notepad"], Driftdock.Ui.StartWindow.Starters(all, all[1]).Select(p => p.Name));   // once, not twice
        Assert.Null(Search.PickBrowser(all, @"C:\Gone\x.exe", "")); Assert.Equal(["Settings", "Microsoft Edge", "Notepad"], Driftdock.Ui.StartWindow.Starters(all, null).Select(p => p.Name));
    }

    [Theory] [InlineData(200, 90, false, false)] [InlineData(0, 90, false, true)] [InlineData(0, 0, false, false)] [InlineData(200, 150, true, true)] [InlineData(200, 207, true, true)]
    public void HalfAListNeverReplacesAGoodOne(int had, int got, bool whole, bool take) => Assert.Equal(take, Search.Accept(had, got, whole));

    [Fact] public async Task ThisPcsListIsWholeAndKnowsItsPrograms()
    {
        await Search.LoadApps(0); var first = Search.All.Count; Assert.True(first > 20); await Search.LoadApps(0); Assert.True(Search.Settled);
        var explorer = Search.All.Find(a => a.Target.EndsWith("Microsoft.Windows.Explorer")); if (explorer is not null) Assert.Equal(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), AppWindows.Stable(explorer.Target), true);
        foreach (var g in Search.All.Where(a => a.Exe is not null).GroupBy(a => a.Exe!.ToLowerInvariant())) Assert.Single(g);
        if (Search.Browser is { } b) Assert.Equal(b.Name, Driftdock.Ui.StartWindow.Starters(Search.All, b)[0].Name);
    }

    [Fact] public async Task ThreadsThatEndDontBreakTheList()
    {
        await Search.LoadApps(0); int n = Search.All.Count; void Old() { dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!; string _ = shell.NameSpace("shell:AppsFolder").Title; }
        for (int i = 0; i < 3; i++) { var t = new Thread(Old); t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); GC.Collect(); await Search.LoadApps(0); Assert.Equal(n, Search.All.Count); Assert.True(Search.Settled); }
        dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!; int raw = s.NameSpace("shell:AppsFolder").Items().Count; Assert.InRange(n, raw * .5, raw);   // nothing went missing on the way
        var names = new HashSet<string>(); foreach (dynamic i in s.NameSpace("shell:AppsFolder").Items()) names.Add(Search.AppsFolder + (string)i.Path); Assert.All(Search.All, a => Assert.Contains(a.Target, names));
        // the program behind each one, asked in the other way too: a wrong question to Windows gives no error, only nothing
        int with = 0; foreach (dynamic i in s.NameSpace("shell:AppsFolder").Items()) { string id = i.Path; if (id.Contains('!')) continue; var exe = i.ExtendedProperty("System.Link.TargetParsingPath") as string; if (exe is not null) with++; Assert.Equal(exe, ShellList.At(Search.AppsFolder + id)?.Text(ShellList.Target)); Assert.Equal((i.ExtendedProperty("System.Link.Arguments") as string ?? "").Trim(), (ShellList.At(Search.AppsFolder + id)?.Text(ShellList.Words) ?? "").Trim()); }
        if (with > 5) Assert.True(Search.All.Count(x => x.Exe is not null) > 3);
        var web = Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice", "ProgId", null) as string; if (web?.StartsWith("Opera") == true || web == "ChromeHTML" || web == "MSEdgeHTM") Assert.NotNull(Search.Browser);
    }

    [Fact] public void AShortcutSaysWhatItOpens()
    {
        var d = System.IO.Directory.CreateTempSubdirectory("driftdock-lnk-").FullName; string to = System.IO.Path.Combine(d, "a b.txt"), lnk = System.IO.Path.Combine(d, "x.lnk"); System.IO.File.WriteAllText(to, "x");
        try { dynamic sh = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!; var l = sh.CreateShortcut(lnk); l.TargetPath = to; l.Arguments = "one two"; l.Save(); Assert.Equal(to, ShellList.At(lnk)!.Text(ShellList.Target), true); Assert.Equal("one two", ShellList.At(lnk)!.Text(ShellList.Words)); Assert.Null(ShellList.At(to)!.Text(ShellList.Target)); Assert.Null(ShellList.At(d + @"\gone.lnk")); }
        finally { System.IO.Directory.Delete(d, true); }
    }

    [Fact] public void ToolsWithExtraWordsKeepTheirPlace()
    {
        var cmd = System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"); Assert.Equal(cmd, Search.Behind("x", cmd, "")); Assert.Null(Search.Behind("x", cmd, "/k tools.bat")); Assert.Equal(cmd, Search.Behind("MSEdge", cmd, "--profile"));
        Assert.Null(Search.Behind("x", @"C:\no\such.exe", null)); Assert.Null(Search.Behind("x", "https://a.b", null)); Assert.Null(Search.Behind("x", null, null));
    }

    [Fact] public void APinSurvivesAnUpdate()
    {
        var d = System.IO.Directory.CreateTempSubdirectory("driftdock-pin-").FullName; string At(params string[] p) { var f = System.IO.Path.Combine([d, .. p]); System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(f)!); System.IO.File.WriteAllText(f, ""); return f; }
        try
        {
            string starter = At("Discord", "Discord.exe"), old = System.IO.Path.Combine(d, "Discord", "app-1.0.9", "Discord.exe"); Assert.Equal(starter, AppWindows.Stable(old)); Assert.Equal(starter, AppWindows.Stable(At("Discord", "app-1.0.10", "Discord.exe"))); Assert.Equal(starter, AppWindows.Stable(starter));
            Assert.Equal(starter, AppWindows.Stable(At("Discord", "phoenix-2.0.102170", "Discord.exe")));
            At("Other", "app-1.9.0", "Other.exe"); var newest = At("Other", "app-1.10.0", "Other.exe"); Assert.Equal(newest, AppWindows.Stable(System.IO.Path.Combine(d, "Other", "app-1.2.0", "Other.exe")));   // 10 is more than 9
            var gone = System.IO.Path.Combine(d, "None", "app-1.0", "None.exe"); Assert.Equal(gone, AppWindows.Stable(gone)); var plain = At("app-store", "Shop.exe"); Assert.Equal(plain, AppWindows.Stable(plain));
            var helper = At("Steam", "bin", "cef", "cef.win64", "steamwebhelper.exe"); Assert.Equal(helper, AppWindows.Stable(helper)); var steam = At("Steam", "steam.exe"); Assert.Equal(steam, AppWindows.Stable(helper));
            foreach (var t in new[] { "ms-settings:", @"C:\", "https://twitch.tv", "", Search.AppsFolder + "A_1!App", Search.AppsFolder + "Nobody" }) Assert.Equal(t, AppWindows.Stable(t));
            var pins = Driftdock.App.Straight([new("Files", @"C:\f.exe"), new("Discord", old), new("Discord", starter)]); Assert.Equal([@"C:\f.exe", starter], pins.Select(p => p.Target)); Assert.Equal(pins, Driftdock.App.Straight(pins));
        }
        finally { System.IO.Directory.Delete(d, true); }
    }

    [Fact] public void AFailedIconIsAskedForAgain()
    {
        var f = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "driftdock-icon-" + Guid.NewGuid().ToString("N") + ".txt");
        try { Assert.Null(Icons.Get(f, 32)); System.IO.File.WriteAllText(f, "x"); Assert.NotNull(Icons.Get(f, 32)); } finally { System.IO.File.Delete(f); }
    }
}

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

using Driftdock.Sys;
using Xunit.Abstractions;

/// <summary>Asks this PC's own speakers and screen, only when DRIFTDOCK_LIVE is 1. It puts back exactly the value it found, so nothing changes.</summary>
public class LiveSoundTest(ITestOutputHelper say)
{
    [Fact] public async Task RealSpeakersScreenAndWeather()
    {
        if (Environment.GetEnvironmentVariable("DRIFTDOCK_LIVE") != "1") return;
        var t = System.Diagnostics.Stopwatch.StartNew(); var all = Mixer.Read(); say.WriteLine($"{all.Count} apps in {t.ElapsedMilliseconds} ms, all named: {all.All(a => a.Name.Length > 0)}, playing level {Mixer.Loud():0.000}");
        if (all.Count > 0) { Mixer.Set(all[0].Key, all[0].Level, null); Assert.Equal(all[0].Level, Mixer.Read().First(a => a.Key == all[0].Key).Level, 3); }
        t.Restart(); for (int i = 0; i < 200; i++) Mixer.Loud(); say.WriteLine($"one look at the loudness: {t.Elapsed.TotalMilliseconds / 200:0.000} ms");
        t.Restart(); var b = Brightness.Read(); say.WriteLine($"brightness {(b is null ? "not answered" : b + "%")} in {t.ElapsedMilliseconds} ms"); if (b is { } p) { Brightness.Set(p); await Task.Delay(300); Assert.Equal(p, Brightness.Read()); }
        var w = new Weather(); var (spot, answered) = await w.Find("10001"); Assert.True(answered); Assert.Equal("New York, New York", spot?.Name); w.Look(spot); for (int i = 0; i < 100 && w.Now is null; i++) await Task.Delay(100); Assert.NotNull(w.Now); Assert.Equal(6, w.Now!.Days.Count);
    }
}

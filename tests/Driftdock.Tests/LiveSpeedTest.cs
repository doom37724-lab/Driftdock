using System.Diagnostics;
using Driftdock.Files;

/// <summary>Times the search on a real list: set DRIFTDOCK_LIST to its path. Prints numbers only, never names.</summary>
public class LiveSpeedTest(Xunit.Abstractions.ITestOutputHelper o)
{
    [Fact] public void Speed()
    {
        if (Environment.GetEnvironmentVariable("DRIFTDOCK_LIST") is not { } f) return;
        var t = Stopwatch.StartNew(); using var i = new Driftdock.Files.Index(f); o.WriteLine($"{i.Count:N0} things, opened in {t.ElapsedMilliseconds} ms");
        foreach (var w in new[] { "video", "video", "final round", "e", "in", "setup.exe", "zzqqy" }) { t.Restart(); var q = new PriorityQueue<string, int>(); i.Find([.. w.Split(' ')], q, 120, default); o.WriteLine($"{w}: {q.Count} in {t.ElapsedMilliseconds} ms"); }
        t.Restart(); var m = i.Measure(@"C:\Windows\System32"); o.WriteLine($"folder size: {t.Elapsed.TotalMilliseconds:0.00} ms, {m?.things} things");
        var all = new List<string>(); var q2 = new PriorityQueue<string, int>(); i.Find(["video"], q2, 60, default); while (q2.TryDequeue(out var p, out _)) all.Add(p); t.Restart(); int there = all.Count(p => Lists.Look(p) is not null); o.WriteLine($"checked {all.Count} on disk, {there} there: {t.ElapsedMilliseconds} ms");
    }
}

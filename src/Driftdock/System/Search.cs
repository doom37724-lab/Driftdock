using System.Data.OleDb;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.CSharp.RuntimeBinder;

namespace Driftdock.Sys;

sealed record Found(string Name, string Where, string Target, bool IsApp)
{
    /// <summary>The answer to a typed sum: choosing it copies it.</summary>
    public string? Answer { get; init; }
    /// <summary>A website: it opens in the owner's browser.</summary>
    public Site? Site { get; init; }
}

/// <summary>Finds apps, recent files and files, using the list Windows Search already keeps. Driftdock's own, faster list is in Files/Index.cs.</summary>
static class Search
{
    static volatile List<Found> _apps = []; static DateTime _read;
    static readonly object Gate = new();

    /// <summary>Every app in Windows' list.</summary>
    public static List<Found> All => _apps;
    public static string? NameOf(string target) => _apps.Find(a => AppWindows.Same(a.Target, target))?.Name;

    /// <summary>
    /// Windows' app list wants a thread of its own kind (STA). Each job keeps its thread for good: when such a thread ends, its Windows objects
    /// die with it, and a later job could be handed one of the dead ones.
    /// </summary>
    sealed class Lane
    {
        readonly System.Collections.Concurrent.BlockingCollection<Action> _jobs = [];
        public Lane() { var t = new Thread(() => { foreach (var j in _jobs.GetConsumingEnumerable()) j(); }) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
        public Task<T> Run<T>(Func<T> work)
        {
            var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            _jobs.Add(() => { try { done.SetResult(work()); } catch (Exception ex) { done.SetException(ex); } }); return done.Task;
        }
    }
    static readonly Lane AppLane = new(), FileLane = new(), RecentLane = new();

    public static Task LoadApps() => AppLane.Run(() =>
    {
        lock (Gate)
        {
            if (DateTime.UtcNow - _read < TimeSpan.FromMinutes(10)) return 0;
            var list = new List<Found>();
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
                foreach (dynamic i in shell.NameSpace("shell:AppsFolder").Items())
                {
                    string name = i.Name, path = i.Path;
                    if (path.StartsWith("http", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Uninstall", StringComparison.OrdinalIgnoreCase)) continue;
                    list.Add(new(name, "App", @"shell:AppsFolder\" + path, true));
                }
            }
            catch (Exception ex) when (ex is COMException or RuntimeBinderException) { Log.Write("Could not read the list of apps", ex); }
            _apps = list; _read = DateTime.UtcNow; return 0;
        }
    });

    /// <summary>The best apps for these words. A sum's answer or a typed website comes first, then favourite websites with that name.</summary>
    public static List<Found> Apps(string words) => [.. Sum(words), .. Web(words), .. Rank(_apps, words).Take(5)];
    /// <summary>The owner's favourite websites, kept in step with the settings. Empty in video mode.</summary>
    public static IReadOnlyList<Site> Favourites { get; set; } = [];
    internal static Found Of(Site s) => new(s.Name, "Website", s.Url, false) { Site = s };
    static IEnumerable<Found> Web(string words)
    {
        var typed = Sites.Read(words); if (typed is not null) yield return Of(typed);
        foreach (var f in Rank(Favourites.Select(Of), words).Take(2)) if (typed is null || !Sites.Same(typed, f.Site!)) yield return f;
    }
    static IEnumerable<Found> Sum(string words) { if (Sums.Answer(words) is { } a) yield return new($"= {a}", "Enter copies it", "", false) { Answer = a }; }

    /// <summary>Best first: the name starts with it, then a word starts with it, then its initials, then it's somewhere inside.</summary>
    internal static IEnumerable<Found> Rank(IEnumerable<Found> all, string words)
    {
        words = words.Trim();
        if (words.Length == 0) return [];
        return all.Select(a => (a, s: Score(a.Name, words))).Where(x => x.s > 0).OrderByDescending(x => x.s).ThenBy(x => x.a.Name.Length).ThenBy(x => x.a.Name).Select(x => x.a);
    }
    static int Score(string name, string q)
    {
        const StringComparison I = StringComparison.CurrentCultureIgnoreCase;
        if (name.Equals(q, I)) return 5;
        if (name.StartsWith(q, I)) return 4;
        var parts = name.Split([' ', '-', '_', '.', ':'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p => p.StartsWith(q, I))) return 3;
        if (q.Length > 1 && new string(parts.Select(p => p[0]).ToArray()).StartsWith(q, I)) return 2;
        return q.Length > 2 && name.Contains(q, I) ? 1 : 0;   // two letters are inside almost everything
    }

    /// <summary>The words as Windows Search wants them. Only letters, digits and _ get through, so nothing typed can change the question.</summary>
    internal static string? Query(string words)
    {
        var parts = words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => new string(w.Where(c => char.IsLetterOrDigit(c) || c is '_').ToArray())).Where(w => w.Length > 0).Take(6).ToList();
        if (parts.Count == 0) return null;
        return "SELECT TOP 10 System.ItemNameDisplay, System.ItemPathDisplay FROM SYSTEMINDEX WHERE SCOPE='file:' AND System.ItemType <> '.lnk' AND "
            + string.Join(" AND ", parts.Select(p => $"CONTAINS(System.FileName, '\"{p}*\"')")) + " ORDER BY System.DateModified DESC";
    }

    public static Task<List<Found>> Files(string words) => FileLane.Run(() =>
    {
        var list = new List<Found>();
        if (Query(words) is not { } sql) return list;
        try
        {
            using var c = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows'"); c.Open();
            using var cmd = new OleDbCommand(sql, c) { CommandTimeout = 4 };
            using var r = cmd.ExecuteReader();
            while (r.Read()) if (r[0] is string n && r[1] is string p) list.Add(new(n, Path.GetDirectoryName(p) ?? "", p, false));
        }
        catch (Exception ex) when (ex is OleDbException or InvalidOperationException or COMException) { }   // Windows Search is switched off
        return list;
    });

    /// <summary>The files Windows lists as opened lately, newest first. Files that are gone or on network drives are left out.</summary>
    public static Task<List<Found>> Recent(int most) => RecentLane.Run(() =>
    {
        var list = new List<Found>();
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            foreach (var l in new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent)).EnumerateFiles("*.lnk").OrderByDescending(f => f.LastWriteTimeUtc).Take(60))
            {
                string t = shell.CreateShortcut(l.FullName).TargetPath;
                if (string.IsNullOrEmpty(t) || t.StartsWith(@"\\") || Path.GetPathRoot(t) is { Length: 3 } root && new DriveInfo(root).DriveType == DriveType.Network || !File.Exists(t) || list.Exists(x => AppWindows.Same(x.Target, t))) continue;
                list.Add(new(Path.GetFileName(t), Path.GetDirectoryName(t) ?? "", t, false));
                if (list.Count == most) break;
            }
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or RuntimeBinderException or InvalidComObjectException) { }
        return list;
    });
}

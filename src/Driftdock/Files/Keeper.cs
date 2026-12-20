using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace Driftdock.Files;

/// <summary>
/// Keeps the lists fresh from inside the app. Makes them when needed (never during full screen or on battery), and notes
/// new names in between. One small text file holds those, so the file window sees them too.
/// </summary>
sealed class Keeper : IDisposable
{
    static readonly DateTime Since = DateTime.UtcNow;
    readonly List<FileSystemWatcher> _eyes = []; readonly ConcurrentQueue<string> _fresh = new(); readonly Dictionary<string, DateTime> _tried = new(StringComparer.OrdinalIgnoreCase); readonly ConcurrentDictionary<string, bool> _missed = new(StringComparer.OrdinalIgnoreCase);
    Process? _scan; string _root = "", _file = ""; long _began; DateTime _stop; bool _on;
    /// <summary>True while a list is being made, for the search box to say so.</summary>
    public static bool Working => Directory.Exists(Lists.Folder) && Directory.EnumerateFiles(Lists.Folder, "*.part").Any();

    /// <summary>Called about every second. Cheap when there is nothing to do.</summary>
    /// <param name="quiet">True when nothing may be started now: something is full screen, or the PC runs on battery</param>
    public void Look(bool wanted, bool quiet)
    {
        if (!wanted) { if (_on || Directory.Exists(Lists.Folder)) Forget(); return; }
        if (!_on) { _on = true; Watch(); }
        Write();
        if (_scan is { } p)
        {
            if (quiet) { Kill(); return; }
            if (!p.HasExited) return;
            bool ok = p.ExitCode == 0 && File.Exists(_file); p.Dispose(); _scan = null;
            if (ok) { _missed.TryRemove(_root, out _); Trim(); }
            return;
        }
        if (quiet || DateTime.UtcNow < _stop) return;
        _stop = DateTime.UtcNow.AddSeconds(20);
        if (!App.Test && DateTime.UtcNow - Since < TimeSpan.FromSeconds(60)) return;   // let the PC finish starting
        foreach (var root in Lists.Roots())
        {
            if (_tried.TryGetValue(root, out var t) && DateTime.UtcNow - t < TimeSpan.FromHours(3)) continue;
            var built = Lists.Newest(root)?.built;
            // made before this run: things could have changed while Driftdock was closed
            if (built is { } b && DateTime.UtcNow - b < TimeSpan.FromHours(b > Since ? 24 : 6) && !_missed.ContainsKey(root)) continue;
            Start(root); return;
        }
    }

    void Start(string root)
    {
        _tried[root] = DateTime.UtcNow; _root = root; _began = DateTime.UtcNow.Ticks; _file = Lists.NewFile(root);
        try { Directory.CreateDirectory(Lists.Folder); foreach (var f in Directory.EnumerateFiles(Lists.Folder, "*.part")) File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return; }
        var i = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Driftdock.exe")) { UseShellExecute = false, CreateNoWindow = true }; i.ArgumentList.Add("--scan"); i.ArgumentList.Add(root); i.ArgumentList.Add(_file);
        try { _scan = Process.Start(i); } catch (System.ComponentModel.Win32Exception ex) { Sys.Log.Write("The search list could not be started", ex); }
    }
    void Kill()
    {
        if (_scan is null) return;
        try { _scan.Kill(); _scan.WaitForExit(2000); File.Delete(_file + ".part"); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) { }
        _scan.Dispose(); _scan = null; _tried.Remove(_root);   // try again when the game is over
    }

    void Watch()
    {
        foreach (var root in Lists.Roots())
            try
            {
                var w = new FileSystemWatcher(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName, InternalBufferSize = 65536 };
                w.Created += (_, e) => Note(root, e.FullPath); w.Renamed += (_, e) => Note(root, e.FullPath); w.Error += (_, _) => _missed[root] = true;
                w.EnableRaisingEvents = true; _eyes.Add(w);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { Sys.Log.Write("Changes on a drive can't be followed", ex); }
    }
    void Note(string root, string path)
    {
        if (_fresh.Count > 5000) { _missed[root] = true; return; }
        var rest = path.AsSpan(Math.Min(path.Length, root.Length)).TrimStart('\\'); bool top = true;
        while (rest.IndexOf('\\') is > 0 and var i) { if (Scan.Noise(rest[..i], top)) return; rest = rest[(i + 1)..]; top = false; }
        if (Scan.Noise(rest, top) || rest.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("~")) return;
        _fresh.Enqueue(path);
    }

    static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
    void Write()
    {
        if (_fresh.IsEmpty) return;
        var s = new StringBuilder(); var now = DateTime.UtcNow.Ticks; int n = 0;
        while (n++ < 5000 && _fresh.TryDequeue(out var p))
        {
            s.Append(now).Append('\t').Append(p).Append('\n');
            // a folder that was moved or renamed brings everything in it along
            try { if (Directory.Exists(p)) foreach (var c in Directory.EnumerateFileSystemEntries(p, "*", Deep).Take(5000)) { s.Append(now).Append('\t').Append(c).Append('\n'); n++; } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        try
        {
            Directory.CreateDirectory(Lists.Folder); File.AppendAllText(Lists.Changes, s.ToString());
            if (new FileInfo(Lists.Changes).Length > 8_000_000) { File.Delete(Lists.Changes); foreach (var r in Lists.Roots()) _missed[r] = true; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>After a new list: drops older ones, and the notes that are now part of it.</summary>
    void Trim()
    {
        try
        {
            foreach (var root in Lists.Roots()) if (Lists.Newest(root) is { } keep) foreach (var f in Directory.EnumerateFiles(Lists.Folder, Lists.Key(root) + "-*.list").Where(f => f != keep.file)) try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (!File.Exists(Lists.Changes)) return;
            var left = File.ReadLines(Lists.Changes).Where(l => { int t = l.IndexOf('\t'); return t > 0 && !(l.AsSpan(t + 1).StartsWith(_root, StringComparison.OrdinalIgnoreCase) && long.TryParse(l.AsSpan(0, t), out var at) && at < _began); }).ToList();
            File.WriteAllLines(Lists.Changes + ".part2", left); File.Move(Lists.Changes + ".part2", Lists.Changes, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Switched off: the lists are deleted.</summary>
    void Forget()
    {
        _on = false; Kill(); _eyes.ForEach(e => e.Dispose()); _eyes.Clear(); _fresh.Clear(); _tried.Clear(); Lists.Close();
        try { if (Directory.Exists(Lists.Folder)) Directory.Delete(Lists.Folder, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
    public void Dispose() { Kill(); Write(); _eyes.ForEach(e => e.Dispose()); }
}

/// <summary>Counts a folder's real size now. The remembered size is shown until this is done.</summary>
static class Sizes
{
    static readonly Dictionary<string, (long size, DateTime at)> Seen = new(StringComparer.OrdinalIgnoreCase);
    static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };

    public static long? Known(string folder) { lock (Seen) if (Seen.TryGetValue(folder, out var s) && DateTime.UtcNow - s.at < TimeSpan.FromMinutes(2)) return s.size; return Lists.Measure(folder)?.size; }
    /// <summary>False for folders so big that the remembered size has to do.</summary>
    public static bool Worth(string folder) { lock (Seen) if (Seen.TryGetValue(folder, out var s) && DateTime.UtcNow - s.at < TimeSpan.FromMinutes(2)) return false; return Lists.Measure(folder) is not { things: > 20000 }; }
    public static void Forget(string folder) { lock (Seen) foreach (var k in Seen.Keys.Where(k => folder.StartsWith(k, StringComparison.OrdinalIgnoreCase)).ToList()) Seen.Remove(k); }

    /// <returns>Null when stopped, or when it takes longer than the time given</returns>
    public static long? Count(string folder, TimeSpan most, CancellationToken stop)
    {
        var t = Stopwatch.StartNew(); long sum = 0; int n = 0;
        try
        {
            var all = new System.IO.Enumeration.FileSystemEnumerable<long>(folder, (ref System.IO.Enumeration.FileSystemEntry e) => e.IsDirectory ? 0 : e.Length, Deep) { ShouldRecursePredicate = (ref System.IO.Enumeration.FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) == 0 };
            foreach (var s in all) { sum += s; if ((++n & 511) == 0 && (stop.IsCancellationRequested || t.Elapsed > most)) return null; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        lock (Seen) { if (Seen.Count > 5000) Seen.Clear(); Seen[folder] = (sum, DateTime.UtcNow); }
        return sum;
    }
}

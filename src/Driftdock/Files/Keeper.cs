using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Text;

namespace Driftdock.Files;

/// <summary>
/// Keeps the search lists fresh from inside the app. Makes them when needed (never during full screen or on battery), and
/// notes new names in between. One small text file holds those, so the file window sees them too.
/// </summary>
sealed class Keeper : IDisposable
{
    static readonly DateTime Since = DateTime.UtcNow;
    readonly Dictionary<string, FileSystemWatcher> _eyes = new(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, DateTime> _tried = new(StringComparer.OrdinalIgnoreCase);
    readonly ConcurrentQueue<(string root, string path)> _fresh = new(); readonly ConcurrentDictionary<string, bool> _missed = new(StringComparer.OrdinalIgnoreCase);
    Process? _scan; string _root = "", _file = ""; long _began; DateTime _next; bool _on; readonly object _gate = new();

    /// <summary>Called about every second, from a background thread. Cheap when there is nothing to do.</summary>
    /// <param name="quiet">True when nothing may be started now: something is full screen, or the PC runs on battery</param>
    public void Look(bool wanted, bool quiet)
    {
        if (!Monitor.TryEnter(_gate)) return;   // the last look is still busy
        try
        {
            if (!wanted) { if (_on || Directory.Exists(Lists.Folder)) Forget(); return; }
            _on = true; Write();
            if (_scan is { } p)
            {
                if (quiet) { Kill(); return; }
                if (p.HasExited) Finished(p);
                return;
            }
            if (DateTime.UtcNow < _next) return;
            _next = DateTime.UtcNow.AddSeconds(20); var roots = Lists.Roots(); Watch(roots);
            if (quiet || !App.Test && DateTime.UtcNow - Since < TimeSpan.FromSeconds(60)) return;   // let the PC finish starting
            foreach (var root in roots) if (Due(root)) { Start(root); return; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Sys.Log.Write("The search list could not be looked after", ex); }
        finally { Monitor.Exit(_gate); }
    }

    bool Due(string root)
    {
        if (_tried.TryGetValue(root, out var t) && DateTime.UtcNow - t < TimeSpan.FromHours(3)) return false;
        if (Lists.Newest(root) is not var (_, built) || _missed.ContainsKey(root)) return true;
        // made before this run, or on a drive that isn't followed: things could have changed unseen
        return DateTime.UtcNow - built > TimeSpan.FromHours(built > Since && _eyes.ContainsKey(root) ? 24 : 6);
    }

    void Start(string root)
    {
        _tried[root] = DateTime.UtcNow; _root = root; _began = DateTime.UtcNow.Ticks; _file = Lists.NewFile(root); Directory.CreateDirectory(Lists.Folder);
        foreach (var f in Directory.EnumerateFiles(Lists.Folder, "*.part")) try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        _missed.TryRemove(root, out _);   // what is missed from here on counts for the next time
        // the open input line ends when Driftdock does, however it ends, and the scan ends with it
        var i = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Driftdock.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true }; i.ArgumentList.Add("--scan"); i.ArgumentList.Add(root); i.ArgumentList.Add(_file); i.ArgumentList.Add("--tied");
        try { _scan = Process.Start(i); } catch (System.ComponentModel.Win32Exception ex) { _missed[root] = true; Sys.Log.Write("The search list could not be started", ex); }
    }
    void Finished(Process p)
    {
        bool ok = p.ExitCode == 0 && File.Exists(_file); p.Dispose(); _scan = null; _next = default;
        if (ok) Trim(); else _missed[_root] = true;
    }
    void Kill()
    {
        if (_scan is null) return;
        try { _scan.Kill(); _scan.WaitForExit(2000); File.Delete(_file + ".part"); } catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException or UnauthorizedAccessException) { }
        _scan.Dispose(); _scan = null; _tried.Remove(_root); _missed[_root] = true;   // try again when the game is over
    }

    /// <summary>One watcher per drive. Drives come late, go away, and a watcher can die, so this is checked again and again.</summary>
    void Watch(List<string> roots)
    {
        foreach (var gone in _eyes.Where(e => !roots.Contains(e.Key, StringComparer.OrdinalIgnoreCase) || !e.Value.EnableRaisingEvents).Select(e => e.Key).ToList()) { _eyes[gone].Dispose(); _eyes.Remove(gone); _missed[gone] = true; }
        foreach (var root in roots.Where(r => !_eyes.ContainsKey(r) && Places.CanWatch(r)))
            try
            {
                var w = new FileSystemWatcher(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName, InternalBufferSize = 65536 };
                w.Created += (_, e) => Note(root, e.FullPath); w.Renamed += (_, e) => Note(root, e.FullPath); w.Error += (_, _) => _missed[root] = true;
                w.EnableRaisingEvents = true; _eyes[root] = w;
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { Sys.Log.Write("Changes on a drive can't be followed", ex); }
    }
    void Note(string root, string path)
    {
        if (Boring(root, path)) return;
        if (_fresh.Count > 5000) _missed[root] = true; else _fresh.Enqueue((root, path));
    }
    /// <summary>Places and names nobody searches for: they change all day long.</summary>
    static bool Boring(string root, string path)
    {
        var rest = path.AsSpan(Math.Min(path.Length, root.Length)).TrimStart('\\'); bool top = true;
        while (rest.IndexOf('\\') is > 0 and var i) { if (Scan.Noise(rest[..i], top)) return true; rest = rest[(i + 1)..]; top = false; }
        return Scan.Noise(rest, top) || rest.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("~");
    }

    void Write()
    {
        if (_fresh.IsEmpty) return;
        var s = new StringBuilder(); var now = DateTime.UtcNow.Ticks; var had = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var from = new HashSet<string>(StringComparer.OrdinalIgnoreCase); const int most = 5000;
        while (had.Count < most && _fresh.TryDequeue(out var f))
        {
            from.Add(f.root); if (!Put(f.path) || !Directory.Exists(f.path)) continue;
            // a folder that was moved or renamed brings everything in it along
            int n = 0; try { foreach (var c in Below(f.root, f.path)) { if (++n > most) { _missed[f.root] = true; break; } Put(c); } } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _missed[f.root] = true; }
        }
        Directory.CreateDirectory(Lists.Folder);
        if (new FileInfo(Lists.Changes) is { Exists: true, Length: > 8_000_000 }) { foreach (var r in Lists.Roots()) _missed[r] = true; return; }   // enough: the next list has it all
        try { File.AppendAllText(Lists.Changes, s.ToString()); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { foreach (var r in from) _missed[r] = true; throw; }
        bool Put(string p) { if (!had.Add(p)) return false; s.Append(now).Append('\t').Append(p).Append('\n'); return true; }
    }
    static FileSystemEnumerable<string> Below(string root, string folder) => new(folder, (ref FileSystemEntry e) => e.ToFullPath(), new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 })
    {
        ShouldIncludePredicate = (ref FileSystemEntry e) => !Boring(root, e.ToFullPath()), ShouldRecursePredicate = (ref FileSystemEntry e) => Sizes.Enter(ref e) && !Boring(root, e.ToFullPath()),
    };

    /// <summary>After a new list: drops older ones, and the notes that are now part of it.</summary>
    void Trim()
    {
        foreach (var root in Lists.Roots()) if (Lists.Newest(root) is var (keep, _)) foreach (var f in Directory.EnumerateFiles(Lists.Folder, Lists.Key(root) + "-*.list").Where(f => f != keep)) try { File.Delete(f); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        if (!File.Exists(Lists.Changes)) return;
        var left = File.ReadLines(Lists.Changes).Where(l => { int t = l.IndexOf('\t'); return t > 0 && !(l.AsSpan(t + 1).StartsWith(_root, StringComparison.OrdinalIgnoreCase) && long.TryParse(l.AsSpan(0, t), out var at) && at < _began); }).ToList();
        File.WriteAllLines(Lists.Changes + ".new", left); File.Move(Lists.Changes + ".new", Lists.Changes, true);
    }

    /// <summary>Switched off: the lists are deleted.</summary>
    void Forget()
    {
        _on = false; Kill(); foreach (var e in _eyes.Values) e.Dispose(); _eyes.Clear(); _fresh.Clear(); _tried.Clear(); _missed.Clear(); _next = default; Lists.Close();
        if (Directory.Exists(Lists.Folder)) Directory.Delete(Lists.Folder, true);
    }
    public void Dispose()
    {
        if (!Monitor.TryEnter(_gate, 3000)) return;
        try { Kill(); Write(); foreach (var e in _eyes.Values) e.Dispose(); _eyes.Clear(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } finally { Monitor.Exit(_gate); }
    }
}

/// <summary>Counts a folder's real size now. The remembered size is shown until this is done.</summary>
static class Sizes
{
    static readonly Dictionary<string, (long size, DateTime at)> Seen = new(StringComparer.OrdinalIgnoreCase);
    static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };

    /// <summary>Into cloud folders, but not through links: those would count things twice, or go round in circles.</summary>
    public static bool Enter(ref FileSystemEntry e) => (e.Attributes & FileAttributes.ReparsePoint) == 0 || !Scan.IsLink(e.ToFullPath());
    static bool Counted(string folder, out long size) { lock (Seen) { bool ok = Seen.TryGetValue(folder, out var s) && DateTime.UtcNow - s.at < TimeSpan.FromMinutes(2); size = s.size; return ok; } }

    public static long? Known(string folder) => Counted(folder, out var s) ? s : Lists.Measure(folder)?.size;
    /// <summary>False when it was counted just now, and for folders so big that the remembered size has to do.</summary>
    public static bool Worth(string folder) => !Counted(folder, out _) && Lists.Measure(folder) is not { things: > 20000 };
    /// <summary>Something changed here: the folder, all it is in, and all that is in it are counted again.</summary>
    public static void Forget(string path)
    {
        static bool In(string p, string dir) => p.Equals(dir, StringComparison.OrdinalIgnoreCase) || p.StartsWith(dir.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        lock (Seen) foreach (var k in Seen.Keys.Where(k => In(path, k) || In(k, path)).ToList()) Seen.Remove(k);
    }

    /// <returns>Null when stopped, or when it takes longer than the time given</returns>
    public static long? Count(string folder, TimeSpan most, CancellationToken stop)
    {
        var t = Stopwatch.StartNew(); long sum = 0; int n = 0;
        try
        {
            var all = new FileSystemEnumerable<long>(folder, (ref FileSystemEntry e) => e.IsDirectory ? 0 : e.Length, Deep) { ShouldRecursePredicate = (ref FileSystemEntry e) => Enter(ref e) };
            foreach (var s in all) { sum += s; if ((++n & 511) == 0 && (stop.IsCancellationRequested || t.Elapsed > most)) return null; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        lock (Seen) { if (Seen.Count > 5000) Seen.Clear(); Seen[folder] = (sum, DateTime.UtcNow); }
        return sum;
    }
}

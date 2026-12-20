using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace Driftdock.Files;

/// <summary>One drive's list, read straight from its file. Windows loads only the parts that are used and can drop them again.</summary>
sealed unsafe class Index : IDisposable
{
    public const int Head = 4096;
    readonly MemoryMappedFile _map; readonly MemoryMappedViewAccessor _view; readonly byte* _p; readonly int _n, _m, _chars;
    public string Root { get; } public DateTime Built { get; } public string FileName { get; }
    public int Count => _n - 1;

    public Index(string file)
    {
        FileName = file; long length = new FileInfo(file).Length; if (length < Head) throw new InvalidDataException();
        _map = MemoryMappedFile.CreateFromFile(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete), null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false);
        _view = _map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read); _view.SafeMemoryMappedViewHandle.AcquirePointer(ref _p);
        try
        {
            using var r = new BinaryReader(new UnmanagedMemoryStream(_p, Head));
            if (r.ReadInt32() != Scan.Magic) throw new InvalidDataException();
            _n = r.ReadInt32(); _m = r.ReadInt32(); _chars = r.ReadInt32(); Built = new(r.ReadInt64(), DateTimeKind.Utc); Root = r.ReadString();
            if (_n < 1 || _m < 1 || _chars < 1 || length != Head + _n * 17L + (_n + 1) * 4L + _m * 12L + _chars * 2L) throw new InvalidDataException();
        }
        catch { Dispose(); throw; }
    }

    ReadOnlySpan<long> Size => new(_p + Head, _n);
    ReadOnlySpan<int> Ints(long skip, int n) => new(_p + Head + _n * 8L + skip * 4, n);
    ReadOnlySpan<int> Parent => Ints(0, _n); ReadOnlySpan<int> At => Ints(_n, _n + 1); ReadOnlySpan<int> Folder => Ints(2L * _n + 1, _n);
    ReadOnlySpan<int> First => Ints(3L * _n + 1, _m); ReadOnlySpan<int> Kids => Ints(3L * _n + 1 + _m, _m); ReadOnlySpan<int> Total => Ints(3L * _n + 1 + 2L * _m, _m);
    byte* NamesAt => _p + Head + _n * 8L + (3L * _n + 1 + 3L * _m) * 4;
    ReadOnlySpan<char> Names => new(NamesAt, _chars); ReadOnlySpan<byte> Noise => new(NamesAt + _chars * 2L, _n);
    ReadOnlySpan<char> Name(int i) => Names[At[i]..(At[i + 1] - 1)];

    string PathOf(int i)
    {
        var parts = new List<string>(); for (; i > 0; i = Parent[i] < i ? Parent[i] : 0) parts.Add(Name(i).ToString());
        parts.Reverse(); return Path.Combine([Root, .. parts]);
    }

    /// <summary>The remembered size of a folder and how many things are in it, or null when it isn't in the list.</summary>
    public (long size, int things)? Measure(string path)
    {
        if (!path.TrimEnd('\\').StartsWith(Root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return null;
        int at = 0;
        foreach (var part in path[Math.Min(path.Length, Root.TrimEnd('\\').Length)..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            int f = Folder[at], found = -1; if (f < 0) return null;
            for (int i = First[f], end = i + Kids[f]; i < end; i++) if (Folder[i] >= 0 && Name(i).Equals(part, StringComparison.OrdinalIgnoreCase)) { found = i; break; }
            if (found < 0) return null; at = found;
        }
        return Folder[at] < 0 ? null : (Size[at], Total[Folder[at]]);
    }

    /// <summary>Adds the best matches to <paramref name="best"/>, which never holds more than <paramref name="most"/>.</summary>
    public void Find(string[] words, PriorityQueue<string, int> best, int most, CancellationToken stop)
    {
        var names = Names; var at = At; var noise = Noise; var first = words.MaxBy(w => w.Length)!; int pos = 1, rec = 1, n = 0;
        while (pos < names.Length)
        {
            int i = names[pos..].IndexOf(first, StringComparison.OrdinalIgnoreCase); if (i < 0) return;
            i += pos; while (at[rec + 1] <= i) rec++;
            pos = at[rec + 1]; if ((++n & 1023) == 0 && stop.IsCancellationRequested) return;
            int s = Score(Name(rec), words); if (s <= 0) continue;
            if (noise[rec] != 0) s -= 400; if (Folder[rec] >= 0) s += 12;
            if (best.Count == most && best.TryPeek(out _, out var worst) && s - 2 <= worst) continue;
            int deep = 0; for (int p = rec; p > 0 && deep < 40; p = Parent[p]) deep++;
            s -= deep * 2;
            if (best.Count < most) best.Enqueue(PathOf(rec), s); else if (best.TryPeek(out _, out worst) && s > worst) { best.Dequeue(); best.Enqueue(PathOf(rec), s); }
        }
    }

    /// <summary>0 when a word is missing. Best: the whole name, then a name that starts with it, then a word in it that does.</summary>
    internal static int Score(ReadOnlySpan<char> name, string[] words)
    {
        int s = 1000 - Math.Min(name.Length, 100);
        foreach (var w in words)
        {
            int i = name.IndexOf(w, StringComparison.OrdinalIgnoreCase); if (i < 0) return 0;
            int dot = name.LastIndexOf('.');
            if (i == 0) s += name.Length == w.Length || dot == w.Length ? 300 : 180;
            else if (!char.IsLetterOrDigit(name[i - 1])) s += 110;
            else if (char.IsUpper(name[i]) && char.IsLower(name[i - 1])) s += 90;   // "MyBigFile" has words too
        }
        return s;
    }

    public void Dispose() { if (_p != null) _view?.SafeMemoryMappedViewHandle.ReleasePointer(); _view?.Dispose(); _map?.Dispose(); }
}

/// <summary>All drives' lists together, plus what changed since they were made.</summary>
static class Lists
{
    public static string Folder => Path.Combine(Sys.Store.Folder, "search");
    static readonly object Gate = new(); static List<Index> _open = []; static DateTime _looked; static (long size, List<string> paths) _new;

    /// <summary>The drives inside this PC. Never USB sticks or network places.</summary>
    public static List<string> Roots()
    {
        if (App.Test && Environment.GetEnvironmentVariable("DRIFTDOCK_ROOTS") is { } t) return t.Split('|', StringSplitOptions.RemoveEmptyEntries).ToList();
        return DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Select(d => d.Name).ToList();
    }
    public static string Key(string root) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(MemoryMarshal.AsBytes(root.ToUpperInvariant().AsSpan())))[..10];
    /// <summary>The newest list for a drive. Each has its time in its name, so a new one never has to replace one in use.</summary>
    public static (string file, DateTime built)? Newest(string root)
    {
        if (!Directory.Exists(Folder)) return null;
        return Directory.EnumerateFiles(Folder, Key(root) + "-*.list").Select(f => (f, long.TryParse(Path.GetFileNameWithoutExtension(f).Split('-')[1], out var t) ? new DateTime(t, DateTimeKind.Utc) : default)).OrderByDescending(x => x.Item2).Select(x => ((string, DateTime)?)x).FirstOrDefault();
    }
    public static string NewFile(string root) => Path.Combine(Folder, $"{Key(root)}-{DateTime.UtcNow.Ticks}.list");
    public static string Changes => Path.Combine(Folder, "new.txt");

    static List<Index> Open()
    {
        if (DateTime.UtcNow - _looked < TimeSpan.FromSeconds(5)) return _open;
        var want = Roots().Select(Newest).Where(x => x is not null).Select(x => x!.Value.file).ToList();
        foreach (var o in _open.Where(o => !want.Contains(o.FileName)).ToList()) { o.Dispose(); _open.Remove(o); }
        foreach (var f in want.Where(f => !_open.Exists(o => o.FileName == f)))
            try { _open.Add(new(f)); } catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException) { Sys.Log.Write("A search list can't be read; it will be made again", ex); try { File.Delete(f); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
        _looked = DateTime.UtcNow; return _open;
    }
    public static bool Ready { get { lock (Gate) return Open().Count > 0; } }
    public static void Close() { lock (Gate) { _open.ForEach(o => o.Dispose()); _open = []; _looked = default; _new = default; } }

    public static (long size, int things)? Measure(string folder) 
    {
        lock (Gate)
            foreach (var o in Open().OrderByDescending(o => o.Root.Length).ToList())
                try { if (o.Measure(folder) is { } m) return m; } catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException) { Drop(o, ex); }
        return null;
    }
    /// <summary>A list that turns out to be damaged is thrown away; the app makes a new one.</summary>
    static void Drop(Index i, Exception? ex) { Sys.Log.Write("A search list is damaged; it will be made again", ex); _open.Remove(i); i.Dispose(); try { File.Delete(i.FileName); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    static List<string> Fresh()
    {
        var f = new FileInfo(Changes); if (!f.Exists) return []; if (_new.paths is { } had && f.Length == _new.size) return had;
        try
        {
            using var r = new StreamReader(new FileStream(Changes, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)); var l = new List<string>();
            while (r.ReadLine() is { } line) if (line.IndexOf('\t') is > 0 and var t) l.Add(line[(t + 1)..]);
            _new = (f.Length, l.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        }
        catch (IOException) { }
        return _new.paths ?? [];
    }

    public static string[] Words(string typed) => typed.Split((char[])[' ', '\t', '\\', '/', '*', '"', '\0'], StringSplitOptions.RemoveEmptyEntries).Take(8).ToArray();

    /// <summary>Best matches first. Each is checked on the disk, so nothing that is gone or renamed is shown.</summary>
    public static List<Entry> Find(string typed, int most, CancellationToken stop = default)
    {
        var words = Words(typed); if (words.Length == 0 || words.All(w => w.Length < 2)) return [];
        var best = new PriorityQueue<string, int>();
        lock (Gate)
        {
            foreach (var i in Open().ToList()) try { i.Find(words, best, Math.Max(most * 2, 500), stop); } catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentException) { Drop(i, ex); }
            foreach (var p in Fresh()) if (Index.Score(Path.GetFileName(p), words) is > 0 and var s) best.Enqueue(p, s + 60);   // new things are often what you want
        }
        var sorted = new List<string>(); while (best.TryDequeue(out var p, out _)) sorted.Add(p); sorted.Reverse();
        var list = new List<Entry>();
        foreach (var p in sorted.Distinct(StringComparer.OrdinalIgnoreCase)) { if (stop.IsCancellationRequested || list.Count == most) break; if (Look(p) is { } e) list.Add(e); }
        return list;
    }

    /// <summary>One thing as it is on the disk now, or null when it's gone.</summary>
    public static Entry? Look(string path)
    {
        try
        {
            var d = new DirectoryInfo(path); FileSystemInfo i = d.Exists ? d : new FileInfo(path);
            return i.Exists ? new(i.Name, i.FullName, i is DirectoryInfo, i is FileInfo f ? f.Length : -1, i.LastWriteTime, (i.Attributes & FileAttributes.ReparsePoint) != 0) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }
    }
}

using System.IO;
using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace Driftdock.Files;

/// <summary>
/// Makes the list behind instant search and folder sizes: every name under a drive, its size, and the folder it is in.
/// Runs as a separate, lowest-priority run of Driftdock ("--scan"), so the app never carries the weight.
/// Only names and sizes are read. No file is ever opened.
/// </summary>
static class Scan
{
    public const int Magic = 0x31584444;   // "DDX1"
    [DllImport("kernel32.dll")] static extern nint GetCurrentThread();
    [DllImport("kernel32.dll")] static extern bool SetThreadPriority(nint t, int p);

    /// <summary>Places nobody searches by hand. Still listed, but they come last, and changes in them aren't followed.</summary>
    public static bool Noise(ReadOnlySpan<char> name, bool top) =>
        name.Equals("AppData", StringComparison.OrdinalIgnoreCase) || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase) || name.Equals(".git", StringComparison.OrdinalIgnoreCase) || name.Equals("__pycache__", StringComparison.OrdinalIgnoreCase)
        || top && (name.StartsWith("$") || name.StartsWith("Windows", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Program Files", StringComparison.OrdinalIgnoreCase) || name.Equals("ProgramData", StringComparison.OrdinalIgnoreCase) || name.Equals("System Volume Information", StringComparison.OrdinalIgnoreCase));

    /// <returns>0 when the list was written</returns>
    public static int Run(string root, string file)
    {
        System.Diagnostics.Process.GetCurrentProcess().PriorityClass = System.Diagnostics.ProcessPriorityClass.Idle;
        SetThreadPriority(GetCurrentThread(), 0x10000);   // background: the disk serves everyone else first
        try { Write(root, file); return 0; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OutOfMemoryException) { Sys.Log.Write("Could not make the search list", ex); try { File.Delete(file + ".part"); } catch (IOException) { } return 1; }
    }

    internal static void Write(string root, string file)
    {
        List<long> size = [0]; List<int> parent = [-1], at = [0], folder = [0], first = [0], count = [0]; List<byte> noise = [0];
        var names = new List<char>(1 << 20); names.Add('\0');
        var todo = new Stack<(string path, int rec)>(); todo.Push((root, 0)); long started = DateTime.UtcNow.Ticks;
        var o = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true, ReturnSpecialDirectories = false };
        while (todo.TryPop(out var f))
        {
            int fi = folder[f.rec]; first[fi] = size.Count; bool top = f.rec == 0;
            try
            {
                foreach (var (name, isDir, len, link) in new FileSystemEnumerable<(string, bool, long, bool)>(f.path, (ref FileSystemEntry e) => (e.FileName.ToString(), e.IsDirectory, e.IsDirectory ? 0 : e.Length, (e.Attributes & FileAttributes.ReparsePoint) != 0), o))
                {
                    if (names.Count > int.MaxValue - 2000) throw new OutOfMemoryException();
                    int me = size.Count; size.Add(len); parent.Add(f.rec); at.Add(names.Count); names.AddRange(name.AsSpan()); names.Add('\0');
                    noise.Add((byte)(noise[f.rec] != 0 || isDir && Noise(name, top) ? 1 : 0));
                    if (!isDir) { folder.Add(-1); continue; }
                    folder.Add(first.Count); first.Add(0); count.Add(0);
                    var p = Path.Combine(f.path, name);
                    if (!link || !IsLink(p)) todo.Push((p, me));   // following links would count things twice, or go round in circles
                }
            }
            catch (Exception ex) when (f.rec != 0 && ex is (IOException or UnauthorizedAccessException)) { }   // gone or locked meanwhile
            count[fi] = size.Count - first[fi];
        }
        if (!Directory.Exists(root)) throw new IOException("The drive went away while it was being listed");
        int n = size.Count; var total = new int[first.Count]; at.Add(names.Count);
        for (int i = n - 1; i > 0; i--)   // children always come after their folder
        {
            size[parent[i]] += size[i]; total[folder[parent[i]]] += 1 + (folder[i] >= 0 ? total[folder[i]] : 0);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using (var s = new FileStream(file + ".part", FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
        {
            var head = new byte[Index.Head]; var w = new BinaryWriter(new MemoryStream(head));
            w.Write(Magic); w.Write(n); w.Write(first.Count); w.Write(names.Count); w.Write(started); w.Write(root);
            s.Write(head); Put(size); Put(parent); Put(at); Put(folder); Put(first); Put(count); s.Write(MemoryMarshal.AsBytes<int>(total)); Put(names); Put(noise); s.Flush(true);   // safely on the disk before it gets its real name
            void Put<T>(List<T> l) where T : unmanaged { var all = CollectionsMarshal.AsSpan(l); for (int i = 0; i < all.Length; i += 1 << 20) s.Write(MemoryMarshal.AsBytes(all[i..Math.Min(all.Length, i + (1 << 20))])); }
        }
        File.Move(file + ".part", file, true);
    }

    public static bool IsLink(string folder) { try { return new DirectoryInfo(folder).LinkTarget is not null; } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; } }
}

using System.IO;
using System.IO.Enumeration;

namespace Driftdock.Files;

/// <summary>One file or folder as it is on the disk.</summary>
public sealed record Entry(string Name, string Path, bool IsFolder, long Size, DateTime Changed, bool Link, bool Hidden = false);

public enum SortBy { Name, Changed, Size }

public static class Listing
{
    /// <summary>What is in a folder. Hidden files are left out unless asked for, and those of Windows itself always, as File Explorer does. Throws when the folder can't be read.</summary>
    public static List<Entry> Read(string folder, CancellationToken stop = default, bool hidden = false)
    {
        var o = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false, RecurseSubdirectories = false, ReturnSpecialDirectories = false };
        var all = new FileSystemEnumerable<Entry>(folder, (ref FileSystemEntry e) => new(e.FileName.ToString(), e.ToFullPath(), e.IsDirectory, e.IsDirectory ? -1 : e.Length, e.LastWriteTimeUtc.LocalDateTime, (e.Attributes & FileAttributes.ReparsePoint) != 0, (e.Attributes & FileAttributes.Hidden) != 0), o)
        {
            ShouldIncludePredicate = (ref FileSystemEntry e) => (e.Attributes & (hidden ? FileAttributes.System : FileAttributes.Hidden | FileAttributes.System)) == 0,
        };
        var list = new List<Entry>();
        foreach (var e in all) { if ((list.Count & 255) == 0) stop.ThrowIfCancellationRequested(); list.Add(e); }
        return list;
    }

    /// <summary>Folders before files, except by size, where the biggest of either come first. Numbers in names count as numbers: 2 before 10.</summary>
    public static IEnumerable<Entry> Sort(IEnumerable<Entry> all, SortBy by, bool down, Func<Entry, long> size)
    {
        var names = Comparer<string>.Create(Natural);
        IOrderedEnumerable<Entry> o = by switch
        {
            SortBy.Size => down ? all.OrderByDescending(size) : all.OrderBy(size),
            SortBy.Changed => down ? all.OrderByDescending(e => e.IsFolder).ThenByDescending(e => e.Changed) : all.OrderByDescending(e => e.IsFolder).ThenBy(e => e.Changed),
            _ => down ? all.OrderByDescending(e => e.IsFolder).ThenByDescending(e => e.Name, names) : all.OrderByDescending(e => e.IsFolder).ThenBy(e => e.Name, names),
        };
        return by == SortBy.Name ? o : o.ThenBy(e => e.Name, names);
    }

    [System.Runtime.InteropServices.DllImport("shlwapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
    public static int Natural(string? a, string? b) => StrCmpLogicalW(a ?? "", b ?? "");

    public static string SizeText(long n) => n switch
    {
        < 0 => "",
        < 1024 => $"{n} B",
        < 1024 * 1024 => $"{n / 1024.0:0} KB",
        < 1024L * 1024 * 1024 => $"{n / 1048576.0:0.#} MB",
        < 1024L * 1024 * 1024 * 1024 => $"{n / 1073741824.0:0.#} GB",
        _ => $"{n / 1099511627776.0:0.##} TB",
    };

    /// <summary>Null when the name is fine; otherwise what is wrong with it, in plain words.</summary>
    public static string? BadName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "Type a name first.";
        if (name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0) return "A name can't have any of these: \\ / : * ? \" < > |";
        if (name.EndsWith('.') || name.EndsWith(' ')) return "A name can't end with a dot or a space.";
        var stem = name.Split('.')[0].TrimEnd().ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" || stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsAsciiDigit(stem[3])) return "Windows keeps that name for itself.";
        return null;
    }
}

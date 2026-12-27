using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Driftdock.Files;

/// <summary>Unpacks archives with the program the owner has for it: WinRAR, or else 7-Zip. That program shows the progress, and asks about passwords and files that exist already.</summary>
sealed record Archives(string Name, string Exe, bool Rar)
{
    static readonly HashSet<string> Kinds = new([".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".tbz2", ".xz", ".txz", ".zst", ".cab", ".iso", ".lzh", ".arj", ".z"], StringComparer.OrdinalIgnoreCase);
    public static bool Is(string path) => Kinds.Contains(Path.GetExtension(path));

    /// <returns>Null when neither is installed</returns>
    public static Archives? Find()
    {
        static string? Said(string key, string name) { foreach (var r in new[] { Registry.CurrentUser, Registry.LocalMachine }) try { using var k = r.OpenSubKey(key); if (k?.GetValue(name) is string s && s.Length > 0) return s.Trim('"'); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { } return null; }
        var programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        foreach (var p in new[] { Said(@"Software\Microsoft\Windows\CurrentVersion\App Paths\WinRAR.exe", ""), Path.Combine(programs, @"WinRAR\WinRAR.exe") }) if (File.Exists(p)) return new("WinRAR", p, true);
        foreach (var p in new[] { Said(@"Software\7-Zip", "Path"), Path.Combine(programs, "7-Zip") }) if (p is not null && Path.Combine(p, "7zG.exe") is var g && File.Exists(g)) return new("7-Zip", g, false);
        return null;
    }

    /// <summary>The folder an archive gets of its own: its name without the ending, and without "part 1" or "tar".</summary>
    public static string NameFor(string path)
    {
        var n = Path.GetFileNameWithoutExtension(path); var s = Regex.Replace(n, @"(\.part0*1|\.tar)$", "", RegexOptions.IgnoreCase).TrimEnd(' ', '.'); return s.Length > 0 ? s : "Extracted";
    }
    /// <summary>Without the later parts of a split archive: the program finds those by itself, starting at part 1.</summary>
    public static List<string> Whole(IReadOnlyList<string> archives)
    {
        static Match Part(string p) => Regex.Match(p, @"^(.*)\.part0*(\d+)\.rar$", RegexOptions.IgnoreCase); var first = archives.Select(Part).Where(m => m.Success && m.Groups[2].Value == "1").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return archives.Where(a => Part(a) is var m && (!m.Success || m.Groups[2].Value == "1" || !first.Contains(m.Groups[1].Value))).ToList();
    }
    internal string[] Words(string archive, string to) => Rar ? ["x", "--", archive, to.TrimEnd('\\') + "\\"] : ["x", "-o" + to, "--", archive];

    /// <returns>Whether everything was unpacked; false when it was stopped or something went wrong, which the program has told already</returns>
    public async Task<bool> Extract(string archive, string to)
    {
        var i = new ProcessStartInfo(Exe) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory }; foreach (var w in Words(archive, to)) i.ArgumentList.Add(w);
        try { using var p = Process.Start(i); if (p is null) return false; await p.WaitForExitAsync(); return p.ExitCode == 0; }
        catch (System.ComponentModel.Win32Exception ex) { Sys.Log.Write($"{Name} did not start", ex); return false; }
    }
    /// <returns>Null when it opened; otherwise what to tell the person</returns>
    public string? Open(string archive)
    {
        var i = new ProcessStartInfo(Rar ? Exe : Path.Combine(Path.GetDirectoryName(Exe)!, "7zFM.exe")) { UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory }; i.ArgumentList.Add(archive);
        try { Process.Start(i)?.Dispose(); return null; } catch (System.ComponentModel.Win32Exception) { return $"{Name} did not start."; }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int AssocQueryStringW(uint f, int what, string of, string? verb, StringBuilder? s, ref uint n);
    /// <summary>Windows would open this archive in File Explorer. Not for discs (.iso): opening those puts them in as a drive.</summary>
    public static bool ExplorersOwn(string path) { uint n = 520; var s = new StringBuilder(520); return Is(path) && !path.EndsWith(".iso", StringComparison.OrdinalIgnoreCase) && AssocQueryStringW(0, 2, Path.GetExtension(path), "open", s, ref n) == 0 && Path.GetFileName(s.ToString()).Equals("explorer.exe", StringComparison.OrdinalIgnoreCase); }
}

using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;

namespace Driftdock.Files;

public sealed record Place(string Name, string Glyph, string Path);
public sealed record Drive(string Name, string Path, double Used, string Free);

/// <summary>The folders and drives in the side list.</summary>
static class Places
{
    /// <summary>For pictures and tests: a made-up home, so nobody's real files are shown.</summary>
    static readonly string? Pretend = App.Test ? Environment.GetEnvironmentVariable("DRIFTDOCK_HOME") : null;
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)] static extern string SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint f, nint t);
    static string Special(Environment.SpecialFolder f, string name) => Pretend is { } p ? Path.Combine(p, name) : Environment.GetFolderPath(f);

    public static string Home => Pretend ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static string Downloads { get { if (Pretend is { } p) return Path.Combine(p, "Downloads"); try { return SHGetKnownFolderPath(new("374DE290-123F-4565-9164-39C4925E467B"), 0, 0); } catch (Exception ex) when (ex is COMException or IOException) { return Path.Combine(Home, "Downloads"); } } }
    public static List<Place> All() => new List<Place>
    {
        new("Home", "\uE80F", Home), new("Desktop", "\uE8FC", Special(Environment.SpecialFolder.DesktopDirectory, "Desktop")), new("Downloads", "\uE896", Downloads),
        new("Documents", "\uE8A5", Special(Environment.SpecialFolder.MyDocuments, "Documents")), new("Pictures", "\uE91B", Special(Environment.SpecialFolder.MyPictures, "Pictures")),
        new("Videos", "\uE714", Special(Environment.SpecialFolder.MyVideos, "Videos")), new("Music", "\uE8D6", Special(Environment.SpecialFolder.MyMusic, "Music")),
    }.Where(p => p.Path.Length > 0 && Directory.Exists(p.Path)).ToList();

    public static List<Drive> Drives()
    {
        if (Pretend is { } p) return [new("Drive C", p, .72, "280 GB free"), new("Drive D", p, .41, "1.1 TB free")];
        var l = new List<Drive>();
        foreach (var d in DriveInfo.GetDrives())
            try { if (d.IsReady) l.Add(new((string.IsNullOrWhiteSpace(d.VolumeLabel) ? "Drive" : d.VolumeLabel) + " " + d.Name[..1], d.Name, d.TotalSize > 0 ? 1 - (double)d.TotalFreeSpace / d.TotalSize : 0, Listing.SizeText(d.AvailableFreeSpace) + " free")); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // an empty card reader, a network drive that is away
        return l;
    }

    /// <summary>A path as parts to click on: what to show, and where it leads.</summary>
    public static List<(string name, string path)> Parts(string path)
    {
        var l = new List<(string, string)>(); string? at = path.Length > 3 ? path.TrimEnd('\\') : path;
        while (at is not null)
        {
            if (Pretend is { } p && FileWork.Same(at, p)) { l.Add(("C:", p)); break; }
            var n = Path.GetFileName(at); l.Add((n.Length > 0 ? n : at.TrimEnd('\\'), at)); at = Path.GetDirectoryName(at);
        }
        l.Reverse(); return l;
    }
    public static string Short(string path) => string.Join(" › ", Parts(path).Select(x => x.name));
    public static string NameOf(string path) => Parts(path)[^1].name;
}

/// <summary>Copy and paste of files, the way File Explorer does it, so both understand each other.</summary>
static class FileClip
{
    static (List<string> files, bool move)? _test;   // tests never touch the real clipboard
    public static bool Put(IReadOnlyList<string> files, bool move)
    {
        if (App.Test) { _test = (files.ToList(), move); return true; }
        return Try(() => Clipboard.SetDataObject(Data(files, move), true));
    }
    public static DataObject Data(IReadOnlyList<string> files, bool move)
    {
        var d = new DataObject(); var c = new StringCollection(); c.AddRange(files.ToArray()); d.SetFileDropList(c);
        d.SetData("Preferred DropEffect", new MemoryStream(BitConverter.GetBytes(move ? 2 : 5))); return d;
    }
    public static (List<string> files, bool move)? Get()
    {
        if (App.Test) return _test;
        (List<string>, bool)? r = null;
        Try(() => { if (Clipboard.GetDataObject() is { } d && d.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } f) r = (f.ToList(), d.GetData("Preferred DropEffect") is MemoryStream { Length: >= 4 } m && (m.ToArray()[0] & 2) != 0); });
        return r;
    }
    /// <summary>After a cut was pasted, it can't be pasted again.</summary>
    public static void Done() { if (App.Test) _test = null; else Try(Clipboard.Clear); }
    public static void Text(string t) { if (!App.Test) Try(() => Clipboard.SetText(t)); }
    static bool Try(Action a) { for (int i = 0; i < 8; i++) try { a(); return true; } catch (COMException) { Thread.Sleep(25); } return false; }   // another program is using it
}

/// <summary>What Windows itself does with a file.</summary>
static class Shell
{
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool SHObjectProperties(nint h, uint type, string name, string? page);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHOpenWithDialog(nint h, ref OPENAS i);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct OPENAS { public string File; public string? Class; public int Flags; }

    /// <returns>Null when it opened; otherwise what to tell the person</returns>
    public static string? Open(string path)
    {
        try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) ?? "" })?.Dispose(); return null; }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1155) { return "No app on this PC opens this kind of file. Right-click it and choose Open with."; }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return null; }   // the person said no
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { return "Windows could not open it."; }
    }
    public static void OpenWith(string path, nint h) { var i = new OPENAS { File = path, Flags = 5 }; SHOpenWithDialog(h, ref i); }
    public static void Properties(string path, nint h) => SHObjectProperties(h, 2, path, null);
    public static void InExplorer(string path) { try { Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose(); } catch (System.ComponentModel.Win32Exception) { } }
    /// <summary>Where a shortcut to a folder leads; null for anything else.</summary>
    public static string? FolderBehind(string lnk)
    {
        if (!lnk.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return null;
        try { dynamic s = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!; string t = s.CreateShortcut(lnk).TargetPath; return Directory.Exists(t) ? t : null; }
        catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
    }
}

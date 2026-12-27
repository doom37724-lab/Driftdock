using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Driftdock.Sys;

/// <summary>
/// Makes folders and drives open in Driftdock's file window, for this person only. Windows has no setting for that, so this adds
/// an "open" for real folders and drives, and for Windows key + E. Recycle Bin, Control Panel and phones have no path on the disk
/// and stay with File Explorer. Switching it off takes away exactly what was added; Windows' own entries are never touched.
/// </summary>
static class FolderOpener
{
    const string Classes = @"Software\Classes", WinE = @"CLSID\{52205fd8-5dfb-447d-801a-d0b52f2e83e1}", Before = "DriftdockBefore", Exe = "DriftdockFiles.exe";
    static readonly string[] Kinds = ["Directory", "Drive"];
    [DllImport("shell32.dll")] static extern void SHChangeNotify(int what, uint f, nint a, nint b);

    static bool Ours(RegistryKey c, string key) { using var k = c.OpenSubKey(key + @"\command"); return k?.GetValue("") is string s && s.Contains(Exe, StringComparison.OrdinalIgnoreCase); }
    public static bool On { get { using var c = Registry.CurrentUser.OpenSubKey(Classes); return c is not null && IsOn(c); } }
    internal static bool IsOn(RegistryKey c) => Kinds.All(k => Ours(c, k + @"\shell\open"));

    /// <returns>False when it could not be done; then nothing is left half done</returns>
    public static bool Set(bool on, string exe)
    {
        try
        {
            if (on && !File.Exists(exe)) return false;   // a folder must never open into nothing
            using var c = Registry.CurrentUser.CreateSubKey(Classes); if (on) Add(c, exe); else Remove(c); SHChangeNotify(0x08000000, 0, 0, 0); return IsOn(c) == on;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            Log.Write("Could not change what opens folders", ex); try { using var c = Registry.CurrentUser.CreateSubKey(Classes); if (on) Remove(c); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
            return false;
        }
    }

    internal static void Add(RegistryKey c, string exe)
    {
        foreach (var k in Kinds)
        {
            // another file manager that did the same is left alone, and comes back when this is switched off
            using (var there = c.OpenSubKey(k + @"\shell\open\command")) if (there is not null && !Ours(c, k + @"\shell\open")) throw new IOException("another program already opens folders");
            using var shell = c.CreateSubKey(k + @"\shell"); if (shell.GetValue("") is string was && was != "open") shell.SetValue(Before, was); shell.SetValue("", "open");
            using var open = shell.CreateSubKey("open"); open.SetValue("Icon", $"\"{exe}\""); using var run = open.CreateSubKey("command"); run.SetValue("", $"\"{exe}\" \"%1\""); run.SetValue("DelegateExecute", "");
        }
        using (var there = c.OpenSubKey(WinE + @"\shell\opennewwindow\command")) if (there is not null && !Ours(c, WinE + @"\shell\opennewwindow")) return;
        using var e = c.CreateSubKey(WinE + @"\shell\opennewwindow\command"); e.SetValue("", $"\"{exe}\""); e.SetValue("DelegateExecute", "");   // the empty one hides Windows' own
    }

    internal static void Remove(RegistryKey c)
    {
        foreach (var k in Kinds)
        {
            if (!Ours(c, k + @"\shell\open")) continue; c.DeleteSubKeyTree(k + @"\shell\open", false);
            using (var shell = c.OpenSubKey(k + @"\shell", true))
                if (shell is not null) { if (shell.GetValue(Before) is string was) { shell.SetValue("", was); shell.DeleteValue(Before, false); } else if (shell.GetValue("") is "open") shell.DeleteValue("", false); }
            Tidy(c, k + @"\shell"); Tidy(c, k);
        }
        if (Ours(c, WinE + @"\shell\opennewwindow")) { c.DeleteSubKeyTree(WinE + @"\shell\opennewwindow", false); Tidy(c, WinE + @"\shell"); Tidy(c, WinE); Tidy(c, "CLSID"); }
    }
    static void Tidy(RegistryKey c, string key) { using (var k = c.OpenSubKey(key)) if (k is null || k.SubKeyCount + k.ValueCount > 0) return; c.DeleteSubKey(key, false); }
}

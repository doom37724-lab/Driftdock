using System.IO;
using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>The first time, the dock starts with what is pinned to the Windows taskbar.</summary>
static class FirstPins
{
    public static List<Pin> Read()
    {
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        var list = new List<Pin> { new("File Explorer", explorer) };
        try
        {
            var folder = new DirectoryInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar"));
            if (!folder.Exists) return list;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            foreach (var f in folder.EnumerateFiles("*.lnk").OrderBy(f => f.CreationTimeUtc))
            {
                string t = shell.CreateShortcut(f.FullName).TargetPath;
                if (!string.IsNullOrEmpty(t) && File.Exists(t) && !list.Exists(p => AppWindows.Same(p.Target, t))) list.Add(new(Path.GetFileNameWithoutExtension(f.Name), t));
            }
        }
        catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        return list;
    }
}

using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Driftdock.Ui;

/// <summary>
/// Several file windows can be open, each its own program. Before one moves, renames or deletes something, it asks the others
/// to stop watching their folders for that long: Windows refuses to move a folder while one inside it is watched.
/// </summary>
sealed partial class FilesWindow
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? kind, string title);
    [DllImport("user32.dll")] static extern nint SendMessageTimeoutW(nint h, uint m, nint w, nint l, uint how, uint ms, out nint answer);
    static readonly uint LetGo = RegisterWindowMessageW(FilesApp.Tag + ".LetGo");
    readonly HashSet<Pane> _away = []; readonly DispatcherTimer _awayEnd = new() { Interval = TimeSpan.FromMinutes(1) }; int _asking;   // the minute is for a window that ended before it could say "done"

    /// <summary>Waits for each answer, but not for a window that hangs.</summary>
    void Others(bool go) { nint h = 0; for (int i = 0; i < 40 && (h = FindWindowExW(0, h, null, Title)) != 0; i++) if (h != _h) SendMessageTimeoutW(h, LetGo, go ? 1 : 0, 0, 2, 300, out _); }

    nint Asked(nint h, int m, nint w, nint l, ref bool done)
    {
        if ((uint)m != LetGo) return 0; done = true;
        // a network folder or USB stick is never watched; looking for it afterwards could hang this window while it is away
        if (w == 1) { foreach (var p in Panes) if (Driftdock.Files.Places.CanWatch(p.Folder) && p.LetGo()) _away.Add(p); _awayEnd.Stop(); _awayEnd.Start(); } else Dispatcher.BeginInvoke(Back);
        return 1;
    }
    void Back() { _awayEnd.Stop(); var l = Panes.Where(_away.Contains).ToList(); _away.Clear(); l.ForEach(p => p.Resume()); }
}

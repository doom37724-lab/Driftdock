using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Driftdock.Files;
using Driftdock.Sys;
using Driftdock.Ui;
using Microsoft.Win32;

namespace Driftdock.Tests;

/// <summary>A thread on a desktop of its own that nobody sees: the real mouse, moved by whoever is using this PC, would get in between.</summary>
static class Alone
{
    delegate uint Go(nint p); static readonly List<Go> Kept = [];
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern nint CreateDesktopW(string name, nint a, nint b, int c, uint rights, nint d);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetThreadDesktop(nint d);
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint CreateThread(nint a, nint stack, Go go, nint p, uint how, out uint id);
    [DllImport("ole32.dll")] static extern int OleInitialize(nint none);
    /// <param name="over">Called at the end, with what went wrong or null</param>
    public static void Start(Action a, Action<Exception?> over)
    {
        Go go = _ =>
        {
            // the desktop comes first: a thread that already speaks with Windows' objects can't change it any more. That's why this isn't an ordinary thread.
            Exception? bad = null; try { var d = CreateDesktopW("driftdock-test-" + Guid.NewGuid().ToString("N"), 0, 0, 0, 0x10000000, 0); if (d == 0 || !SetThreadDesktop(d)) throw new System.ComponentModel.Win32Exception(); Marshal.ThrowExceptionForHR(OleInitialize(0)); Thread.CurrentThread.IsBackground = true; a(); }
            catch (Exception ex) { bad = ex; }
            over(bad); return 0;
        };
        lock (Kept) Kept.Add(go); if (CreateThread(0, 0, go, 0, 0, out _) == 0) over(new System.ComponentModel.Win32Exception());
    }
}

/// <summary>WPF allows one Application per process, so all tests with a file window share this one, on a thread of its own.</summary>
static class OneApp
{
    static readonly Lazy<Dispatcher> Its = new(() =>
    {
        var ready = new TaskCompletionSource<Dispatcher>(); Alone.Start(() =>
        {
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown, Resources = new() { Source = new("pack://application:,,,/Driftdock;component/Ui/Styles.xaml") } }; Make.Colours(Scheme.Neutral);
            ready.SetResult(Dispatcher.CurrentDispatcher); Dispatcher.Run();
        }, ex => { if (ex is not null) ready.TrySetException(ex); }); return ready.Task.Result;
    });
    public static void Run(Action a)
    {
        Exception? bad = null; var op = Its.Value.InvokeAsync(() => { try { a(); } catch (Exception ex) { bad = ex; } }); Assert.Equal(DispatcherOperationStatus.Completed, op.Wait(TimeSpan.FromSeconds(60))); if (bad is not null) throw new Xunit.Sdk.XunitException(bad.ToString());
    }
    /// <summary>A file window far off the screen that never takes the focus.</summary>
    public static FilesWindow Window(string folder) { var w = new FilesWindow(folder, null) { ShowActivated = false, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual, WindowState = WindowState.Normal, Left = -9000, Top = -9000, Width = 1700, Height = 720 }; w.Show(); return w; }
}

[Collection("files")]
/// <summary>What the file window does the way File Explorer does it: the box, big icons, Windows' menu, and being the one that opens folders.</summary>
public class ExplorerTests
{
    [Theory]
    [InlineData(0, 0, 10, 10, 5, 1, "0")] [InlineData(0, 45, 10, 40, 5, 1, "1,2")] [InlineData(500, 0, 10, 10, 5, 1, "")] [InlineData(0, 900, 10, 10, 5, 1, "")] [InlineData(0, 100, 50, 900, 5, 1, "2,3,4")]
    [InlineData(150, 10, 100, 60, 7, 3, "1,2,4,5")] [InlineData(210, 90, 50, 20, 7, 3, "")] [InlineData(0, 90, 300, 20, 7, 3, "6")] [InlineData(0, 0, 10, 10, 0, 3, "")]
    public void TheBoxFindsWhatItTouches(double x, double y, double w, double h, int count, int cols, string want) => Assert.Equal(want, string.Join(",", Lasso.Under(new(x, y, w, h), count, cols, new(100, 40))));

    [Theory] [InlineData("C:\"", "C:\\")] [InlineData("\"D:\\Films\"", "D:\\Films")] [InlineData("E:\\", "E:\\")] public void DrivesComeInRight(string said, string want) => Assert.Equal(want, FilesApp.Clean(said));

    [Fact] public void OpeningFoldersIsPutBackExactly()
    {
        var name = @"Software\DriftdockTest-" + Guid.NewGuid().ToString("N"); using var c = Registry.CurrentUser.CreateSubKey(name);
        try
        {
            string All(RegistryKey k) => string.Join("|", k.GetValueNames().OrderBy(n => n).Select(n => n + "=" + k.GetValue(n))) + "{" + string.Join(",", k.GetSubKeyNames().OrderBy(n => n).Select(n => { using var s = k.OpenSubKey(n)!; return n + All(s); })) + "}";
            Assert.False(FolderOpener.IsOn(c)); FolderOpener.Add(c, @"C:\Apps\DriftdockFiles.exe"); Assert.True(FolderOpener.IsOn(c)); FolderOpener.Add(c, @"C:\Apps\DriftdockFiles.exe"); FolderOpener.Remove(c); Assert.Equal("{}", All(c));   // twice on, once off: nothing left
            using (var s = c.CreateSubKey(@"Directory\shell")) s.SetValue("", "find"); using (var s = c.CreateSubKey(@"Directory\shell\Mine\command")) s.SetValue("", "mine.exe"); var was = All(c);
            FolderOpener.Add(c, @"C:\Apps\DriftdockFiles.exe"); FolderOpener.Remove(c); Assert.Equal(was, All(c));
            using (var s = c.CreateSubKey(@"Drive\shell\open\command")) s.SetValue("", "other.exe \"%1\""); Assert.Throws<IOException>(() => FolderOpener.Add(c, @"C:\Apps\DriftdockFiles.exe")); FolderOpener.Remove(c); using (var s = c.OpenSubKey(@"Drive\shell\open\command")) Assert.Equal("other.exe \"%1\"", s!.GetValue(""));
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(name, false); }
    }

    [Fact] public void ColoursChangeOnceAndOnlyForAnotherWallpaper()
    {
        Scheme C(byte r, byte g, byte b, int more = 0) => new(new((byte)(r + more), g, b), new((byte)(r + more), g, b), new(1, 2, 3), new(1, 2, 3), 170);
        Scheme red = C(210, 60, 60), blue = C(60, 80, 220), mix = C(140, 70, 140); var f = new Follower();
        for (int i = 0; i < 20; i++) Assert.False(f.Offer(red, C(210, 60, 60, i % 2 * 20), 2));   // a moving wallpaper wobbles
        Assert.False(f.Offer(red, mix, 2)); Assert.False(f.Offer(red, blue, 2)); Assert.True(f.Offer(red, blue, 2));   // fading over: the halfway colour is skipped
        Assert.False(f.Offer(red, blue, 3)); Assert.False(f.Offer(red, red, 3)); Assert.False(f.Offer(red, blue, 3)); Assert.False(f.Offer(red, blue, 3)); Assert.True(f.Offer(red, blue, 3));   // in between it looked like before: that doesn't count
        Follower.Tell(blue); Assert.Equal(blue, Follower.Told());
        var open = new FileStream(Path.Combine(Log.Folder, "colours.json"), FileMode.Open, FileAccess.Read, FileShare.Read); var let = new Thread(() => { Thread.Sleep(20); open.Dispose(); }); let.Start();   // a thread of its own: the pool can be busy for longer than Tell waits
        Follower.Tell(red); let.Join(); Assert.Equal(red, Follower.Told());   // the file window was just reading it
    }

    [Fact] public async Task ANewTextFileIsEmpty()
    {
        var d = Directory.CreateTempSubdirectory("driftdock-new-").FullName; FileWork.NoWindows = true;
        try { var r = await FileWork.NewFile(d, "Note.txt", 0); Assert.True(r.Finished); Assert.Equal(0, new FileInfo(Path.Combine(d, "Note.txt")).Length); r = await FileWork.NewFile(d, "Note.txt", 0); Assert.Equal(2, Directory.GetFiles(d).Length); }
        finally { FileWork.NoWindows = false; Directory.Delete(d, true); }
    }

    [Fact] public void HiddenFilesOnlyWhenAsked()
    {
        var d = Directory.CreateTempSubdirectory("driftdock-hid-").FullName;
        try { foreach (var (n, a) in new[] { ("a", FileAttributes.Normal), ("b", FileAttributes.Hidden), ("c", FileAttributes.Hidden | FileAttributes.System) }) { File.WriteAllText(Path.Combine(d, n), ""); File.SetAttributes(Path.Combine(d, n), a); } Assert.Equal(["a"], Listing.Read(d).Select(e => e.Name)); Assert.Equal(["a", "b"], Listing.Read(d, default, true).Select(e => e.Name).Order()); }
        finally { File.SetAttributes(Path.Combine(d, "c"), FileAttributes.Normal); File.SetAttributes(Path.Combine(d, "b"), FileAttributes.Normal); Directory.Delete(d, true); }
    }

    static void Screen(Action a)
    {
        Exception? bad = null; using var done = new ManualResetEventSlim(); Alone.Start(() => { SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); try { a(); } finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); } }, ex => { bad = ex; done.Set(); });
        Assert.True(done.Wait(60000)); if (bad is not null) throw new Xunit.Sdk.XunitException(bad.ToString());
    }

    [Fact] public void WindowsMenuWorks() => Screen(() =>
    {
        var d = Directory.CreateTempSubdirectory("driftdock-menu-").FullName; File.WriteAllText(Path.Combine(d, "a.txt"), "x"); File.WriteAllText(Path.Combine(d, "b.txt"), "x");
        try
        {
            using (var m = ShellMenu.For(d, [Path.Combine(d, "a.txt"), Path.Combine(d, "b.txt")], 0)) { var w = m!.All().Select(x => x.word).ToList(); foreach (var x in new[] { "copy", "cut", "delete", "properties" }) Assert.Contains(x, w); }
            using (var m = ShellMenu.For(d, [], 0)) Assert.Contains("properties", m!.All().Select(x => x.word));
            using (var m = ShellMenu.For(d, [Path.Combine(d, "a.txt")], 0)) { Assert.Contains("rename", m!.All().Select(x => x.word)); Assert.True(m.Do(m.All().First(x => x.word == "link").id)); }   // "Create shortcut" really makes one
            for (int i = 0; i < 100 && Directory.GetFiles(d, "*.lnk").Length == 0; i++) Pump(30); Assert.Single(Directory.GetFiles(d, "*.lnk"));
            Assert.Null(ShellMenu.For(d, [Path.Combine(d, "gone.txt")], 0));
        }
        finally { Directory.Delete(d, true); }
    });

    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] k); [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] k);
    static readonly HashSet<int> Down = [];
    static void Key(int vk, bool down) { if (down) Down.Add(vk); else Down.Remove(vk); var k = new byte[256]; GetKeyboardState(k); k[vk] = (byte)(down ? 0x80 : 0); SetKeyboardState(k); }   // only for this thread, never for the PC
    internal static void Pump(int ms = 0) { var until = DateTime.UtcNow.AddMilliseconds(ms); do { Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); if (ms > 0) Thread.Sleep(5); } while (DateTime.UtcNow < until); }
    static void Mouse(Window w, Point at, string what)
    {
        foreach (var k in Down.ToList()) Key(k, true);   // Windows puts the real keys back now and then
        var s = PresentationSource.FromVisual(w)!; var p = s.CompositionTarget.TransformToDevice.Transform(at); var core = typeof(System.Windows.Input.Mouse).Assembly; var kind = core.GetType("System.Windows.Input.RawMouseActions")!; int bits = (int)Enum.Parse(kind, "AbsoluteMove") | (int)Enum.Parse(kind, "Activate") | (what == "" ? 0 : (int)Enum.Parse(kind, what));
        var any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic; if (what != "") Key(1, what == "Button1Press");
        var report = Activator.CreateInstance(core.GetType("System.Windows.Input.RawMouseInputReport")!, any, null, [InputMode.Foreground, Environment.TickCount, s, Enum.ToObject(kind, bits), (int)p.X, (int)p.Y, 0, IntPtr.Zero], null);
        var e = (InputEventArgs)Activator.CreateInstance(core.GetType("System.Windows.Input.InputReportEventArgs")!, any, null, [null, report], null)!; e.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!; InputManager.Current.ProcessInput(e);
    }
    internal static T? Find<T>(DependencyObject o, Func<T, bool>? ok = null) where T : DependencyObject { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { var c = VisualTreeHelper.GetChild(o, i); if (c is T t && (ok is null || ok(t))) return t; if (Find(c, ok) is { } d) return d; } return null; }

    /// <summary>A desktop nobody sees never lets a window keep the mouse, so a move outside the window is handed over here.</summary>
    static void Outside(Pane p)
    {
        var any = BindingFlags.Instance | BindingFlags.NonPublic; var box = (Lasso)typeof(Pane).GetField("_lasso", any)!.GetValue(p)!; Assert.True(box.On);
        ((UIElement)typeof(Lasso).GetField("_on", any)!.GetValue(box)!).RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseMoveEvent }); Pump();
    }

    [Fact] public void ABoxChoosesFiles() => OneApp.Run(() =>
    {
        var d = Directory.CreateTempSubdirectory("driftdock-box-").FullName; for (int i = 1; i <= 60; i++) File.WriteAllText(Path.Combine(d, $"File {i}.txt"), "x");
        var w = OneApp.Window(d);
        try
        {
            var p = w.Active; for (int i = 0; i < 200 && p.Rows.Count < 60; i++) Pump(20); Assert.Equal(60, p.Rows.Count); p.SortOn(SortBy.Name, false); Pump(200); var list = Find<ListBox>(p)!; string Now() => string.Join(",", p.Rows.Where(p.Chosen.Contains).Select(r => r.Name[5..^4]));
            Point On(int line, double x) { var e = (FrameworkElement)list.ItemContainerGenerator.ContainerFromIndex(line); return e.TranslatePoint(new(e.ActualWidth * x, e.ActualHeight / 2), w); }
            void Pull(Point a, Point b) { Mouse(w, a, ""); Mouse(w, a, "Button1Press"); Mouse(w, a + (b - a) / 2, ""); Mouse(w, b, ""); Pump(); }
            void Let(Point b) { Mouse(w, b, "Button1Release"); Pump(); }
            Lasso.Held = _ => Down.Contains(1); Pull(On(1, .6), On(4, .8)); Assert.Equal("2,3,4,5", Now()); Mouse(w, On(2, .8), ""); Pump(); Assert.Equal("2,3", Now()); Let(On(2, .8)); Assert.Equal("2,3", Now());   // growing, shrinking, letting go
            Mouse(w, On(8, .8), ""); Pump(); Assert.Equal("2,3", Now());   // after that the mouse is free again
            Key(0xA2, true); Pull(On(2, .6) with { Y = On(5, 0).Y }, On(6, .8)); Let(On(6, .8)); Key(0xA2, false); Assert.Equal("2,3,6,7", Now());   // Ctrl keeps the others
            Pull(On(9, .6), On(9, .62)); Let(On(9, .62)); Assert.Equal("10", Now());   // a box within one line
            Mouse(w, On(3, .6), ""); Mouse(w, On(3, .6), "Button1Press"); Let(On(3, .6)); Assert.Equal("4", Now());   // a plain click still chooses one
            // below the edge the list scrolls along
            var low = list.TranslatePoint(new(200, list.ActualHeight + 90), w); Pull(On(5, .6), low); Outside(p); for (int i = 0; i < 300 && p.Chosen.Count < 55; i++) Pump(20); Assert.Equal(55, p.Chosen.Count); Mouse(w, On(54, .8), ""); Pump(); Let(On(54, .8)); Assert.Equal("6", Now().Split(',')[0]);

            // the same among big icons
            w.Zoom(1); Pump(300); p.Pick([]); var tiles = Find<Tiles>(list)!; Assert.True(tiles.Cols > 2, "columns: " + tiles.Cols); Assert.InRange(tiles.Children.Count, 1, 59); Find<ScrollViewer>(list)!.ScrollToTop(); Pump(100);
            Point Cell(int x, int y, double px, double py) => tiles.TranslatePoint(new((x + px) * tiles.Cell.Width, (y + py) * tiles.Cell.Height), w);
            Pull(Cell(0, 0, .01, .02), Cell(1, 1, .5, .5)); Let(Cell(1, 1, .5, .5)); Assert.Equal($"1,2,{tiles.Cols + 1},{tiles.Cols + 2}", Now());
            p.Pick([p.Rows[0]]); Assert.True(p.Arrow(System.Windows.Input.Key.Down, false)); Assert.Equal($"{tiles.Cols + 1}", Now()); p.Arrow(System.Windows.Input.Key.Right, true); p.Arrow(System.Windows.Input.Key.Right, true); Assert.Equal(3, p.Chosen.Count); p.Arrow(System.Windows.Input.Key.Left, true); Assert.Equal(2, p.Chosen.Count);
            p.Pick([p.Rows[59]]); list.ScrollIntoView(p.Rows[59]); Pump(100); Assert.NotNull(list.ItemContainerGenerator.ContainerFromIndex(59)); Assert.Null(list.ItemContainerGenerator.ContainerFromIndex(0));
            File.Delete(Path.Combine(d, "File 60.txt")); for (int i = 0; i < 200 && p.Rows.Count > 59; i++) Pump(20); Assert.Equal(59, p.Rows.Count); w.Zoom(-1); Pump(200); Assert.Null(Find<Tiles>(list)); Assert.Empty(p.Chosen);
        }
        finally { Lasso.Held = e => e.LeftButton == MouseButtonState.Pressed; Key(1, false); Key(0xA2, false); w.Close(); Pump(100); Directory.Delete(d, true); }
    });
}

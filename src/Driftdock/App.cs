using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Driftdock.Sys;
using Driftdock.Ui;
using Microsoft.Win32;

namespace Driftdock;

/// <summary>Starts everything and keeps it in step: what is in front, which apps are open, the colours, reminders and the taskbar.</summary>
sealed class App : Application
{
    /// <summary>For tests only: never takes the keyboard, and leaves the taskbar and the shortcut alone.</summary>
    public static readonly bool Quiet = Environment.GetEnvironmentVariable("DRIFTDOCK_QUIET") == "1";
    /// <summary>A copy with its own data folder is a test copy: it never mixes with the real one.</summary>
    public static readonly bool Test = Environment.GetEnvironmentVariable("DRIFTDOCK_DATA") is { Length: > 0 };
    /// <summary>For pictures: a made-up song and made-up clips, and only the pinned apps.</summary>
    static readonly bool Demo = Quiet && Environment.GetEnvironmentVariable("DRIFTDOCK_DEMO") == "1";
    /// <summary>Whether the dock itself is open, asked by the file window.</summary>
    internal static bool Running { get { if (!Mutex.TryOpenExisting(@"Local\" + Tag, out var m)) return false; m.Dispose(); return true; } }
    static string Tag => Test ? "Driftdock.Test" : "Driftdock.SingleInstance";

    public Store Store { get; } = new(); public Clips Clips { get; } = new(); public Media Media { get; } public Updates Updates { get; } = new(); public Links Links { get; } = new(); public Weather Weather { get; } = new(null, Test);
    public PillWindow Pill { get; private set; } = null!; public Release? NewVersion { get; private set; }
    public DockWindow? Dock => _dock; Stage _stage = null!; bool _graphics = true;
    DockWindow? _dock; nint _dockH; SettingsWindow? _settings; readonly Files.Keeper _keeper = new(); Front _front; int _seconds; Process? _guard; DateTime _guardTried; int _guardFails;
    readonly DispatcherTimer _tick = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) }, _soon = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
    Native.WinEventProc? _onEvent; readonly List<nint> _hooks = []; nint _hwnd; uint _taskbarMade; int _minute = -1; DateTime _coloursAt, _peekUntil; bool _peek, _reading; Scheme _scheme = Scheme.Neutral;

    [STAThread]
    static void Main(string[] args)
    {
        if (args is ["--scan", var root, var file, ..])
        {
            // the app holds the other end of the input line: when it closes, this has to end too
            if (args.Contains("--tied")) new Thread(() => { try { while (Console.In.Read() >= 0) { } } catch (IOException) { } Environment.Exit(1); }) { IsBackground = true }.Start();
            Environment.ExitCode = Files.Scan.Run(root, file); return; }
        if (args is ["--open-folders", var how, ..]) { Environment.ExitCode = FolderOpener.Set(how == "on", FilesExe) ? 0 : 1; return; }   // the uninstaller asks for "off"
        using var one = new Mutex(true, @"Local\" + Tag, out bool first);
        using var open = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + Tag + ".Open");
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\" + Tag + ".Quit");
        bool leave = args.Contains("--quit"); if (leave) FilesApp.CloseAll();   // the installer asks this before it replaces the files
        if (first || leave) Comeback.LetGo();   // a guard that waits to see whether a shutdown goes on
        if (!first || leave)
        {
            if (!leave && args.Contains(Comeback.Word)) return;   // someone opened Driftdock before the guard did: nothing to do
            if (!first) { Native.AllowSetForegroundWindow(-1); (leave ? quit : open).Set(); }
            for (int i = 0; leave && i < 60 && FilesApp.Running; i++) Thread.Sleep(200);
            if (leave) FilesApp.Stay();   // a long copy goes on, and the file window can be opened again
            return;
        }   // already running: ask that one to open its pill
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Driftdock can't go on", e.ExceptionObject as Exception);
        _leaving = Comeback.Flag(Environment.ProcessId);   // the guard looks at this flag once Driftdock is gone, so it is never let go of here
        var app = new App { _back = Comeback.Times(args) };
        var wait = ThreadPool.RegisterWaitForSingleObject(open, (_, _) => app.Dispatcher.BeginInvoke(() => { if (Quiet && Environment.GetEnvironmentVariable("DRIFTDOCK_ONLYSTART") == "1") app.ToggleStart(false); else if (Quiet && app._start is { IsOpen: true } s) { s.Close(false); app.OpenSettings(); } else if (Quiet) app.Pill?.NextPicture(); else app.Pill?.Open(); }), null, -1, false);
        var end = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => { _leaving.Set(); app.Dispatcher.BeginInvoke(() => app.Leave("the installer, or Driftdock.exe --quit, asked for it")); }, null, -1, true);   // the flag at once: if Driftdock hangs, ending it now is on purpose too
        app.Run(); wait.Unregister(null); end.Unregister(null);
    }

    App() { Media = new(Dispatcher); ShutdownMode = ShutdownMode.OnExplicitShutdown; DispatcherUnhandledException += (_, e) => { Log.Write("Unexpected problem", e.Exception); e.Handled = true; }; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Resources = new ResourceDictionary { Source = new("pack://application:,,,/Driftdock;component/Ui/Styles.xaml") };
        Clips.On = Store.Now.ClipboardOn && !Quiet; Drag.Everywhere(); _stage = new(this); _graphics = Store.Now.Graphics; GlassWindow.Plain = !_graphics; Media.Changed += () => _stage.Look(_front);
        Pill = new(this); Pill.SourceInitialized += (_, _) => { _hwnd = new WindowInteropHelper(Pill).Handle; HwndSource.FromHwnd(_hwnd).AddHook(Message); Native.AddClipboardFormatListener(_hwnd); };
        Pill.Activated += (_, _) => _own = true; Pill.Show(); _taskbarMade = Native.RegisterWindowMessageW("TaskbarCreated");
        if (!Quiet && !Test) Native.RegisterHotKey(_hwnd, 2, 0x4000, WinKey.Signal);   // this signal also lets the menu take the keyboard
        if (!Quiet && !Test) { Native.RegisterHotKey(_hwnd, 4, 0x4000, WinKey.Files); Native.RegisterHotKey(_hwnd, 5, 0x4008, WinKey.Files); }   // with and without the Windows key still down
        _knocks = !Quiet && !Test && Native.RegisterHotKey(_hwnd, 3, 0x4000, WinKey.Knock); _remote = new(Remote_); _remote.Start();
        if (!Quiet) SetHotkey(Store.Now.HotkeyMods, Store.Now.HotkeyKey);
        if (Demo) { Media.Pretend(); foreach (var t in new[] { "https://github.com/doom37724-lab/Driftdock", "Pick up bread, milk and a birthday card", "#F05C62" }) Clips.Add(new(t, null, null, DateTime.Now)); }
        Links.Changed += () => Dispatcher.BeginInvoke(() => _dock?.Minute());
        Weather.Changed += () => _dock?.Sky(); ForgetNews(); PinFiles(); Apply(); Store.Changed += Apply; Links.Start(); if (!Demo) Media.Start(); Colours();
        Search.Changed += () => Dispatcher.BeginInvoke(NewApps); _ = Search.LoadApps().ContinueWith(_ => Dispatcher.BeginInvoke(Soon));   // gives the dock its app names
        _onEvent = (_, ev, h, obj, child, _, _) =>
        {
            if (obj != 0 || child != 0) return;
            if (ev == 0x8002 && h == Taskbar.Main) Look();   // Windows showed its taskbar again by itself
            else if (ev is 3 or 0x16 or 0x17 || ev == 0x8018 && TheirStart.KeyIsTheirs(h)) { Look(); Soon(); }   // 0x8018: a window came in sight. Windows' Start does so just before or after search gets the keyboard
            else if (Native.GetWindow(h, 4) == 0) Soon();
        };
        foreach (var (a, b) in new (uint, uint)[] { (3, 3), (0x16, 0x17), (0x8001, 0x8003), (0x8017, 0x8018) }) _hooks.Add(Native.SetWinEventHook(a, b, 0, _onEvent, 0, 0, 2));
        _tidy.Tick += (_, _) => { _tidy.Stop(); if (!Pill.IsOpen && _start is not { IsOpen: true }) GC.Collect(2, GCCollectionMode.Aggressive, true, true); };
        _soon.Tick += (_, _) => { _soon.Stop(); ReadApps(); }; _tick.Tick += (_, _) => Second(); _tick.Start();
        SystemEvents.UserPreferenceChanged += Preference; _late.Tick += (_, _) => { _late.Stop(); LookAgain(); };
        if (Test && Environment.GetEnvironmentVariable("DRIFTDOCK_PICTURES") is { Length: > 0 } folder) { _draw.Tick += (_, _) => Draw(folder); _draw.Start(); }
    }

    readonly DispatcherTimer _draw = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(400) };
    /// <summary>Tests only: draws every open window of the test copy into a file, without the glass. That works on a desktop nobody sees, so it never needs the owner's screen.</summary>
    static void Draw(string folder)
    {
        foreach (var w in Current.Windows.OfType<Window>().Where(w => w.IsVisible && w.Content is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 }))
        {
            var all = (FrameworkElement)System.Windows.Media.VisualTreeHelper.GetChild(w, 0); var size = new Rect(0, 0, all.ActualWidth, all.ActualHeight); var v = new System.Windows.Media.DrawingVisual();
            using (var d = v.RenderOpen()) { d.DrawRectangle(new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(24, 30, 42)), null, size); d.DrawRectangle(new System.Windows.Media.VisualBrush(all) { Stretch = System.Windows.Media.Stretch.None, ViewboxUnits = System.Windows.Media.BrushMappingMode.Absolute, Viewbox = size }, null, size); }
            var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(v);
            var e = new System.Windows.Media.Imaging.PngBitmapEncoder(); e.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); var f = Path.Combine(folder, w.Title + ".png");
            try { using (var o = File.Create(f + ".new")) e.Save(o); File.Move(f + ".new", f, true); } catch (IOException) { }
        }
    }

    void Preference(object s, UserPreferenceChangedEventArgs e) { if (e.Category is UserPreferenceCategory.Desktop or UserPreferenceCategory.General or UserPreferenceCategory.Color) Dispatcher.BeginInvoke(() => { if (DateTime.UtcNow - _coloursAt > TimeSpan.FromSeconds(3)) LookAgain(); else if (!_late.IsEnabled) _late.Start(); }); }
    void LookAgain() { if (Store.Now.Colours == Driftdock.Sys.Look.Wallpaper) Follow(true); else Colours(); }
    /// <summary>One more look after a sign that came too soon after the last one, so the last change is never missed.</summary>
    readonly DispatcherTimer _late = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(2) };

    static EventWaitHandle? _leaving; int _back; string _why = "it closed itself"; bool _ending;
    /// <summary>Closes Driftdock on purpose. The guard then leaves it closed.</summary>
    public void Leave(string why) { _why = why; _leaving?.Set(); Shutdown(); }
    protected override void OnSessionEnding(SessionEndingCancelEventArgs e) { _ending = true; _why = "Windows was signing out or shutting down"; base.OnSessionEnding(e); }

    protected override void OnExit(ExitEventArgs e)
    {
        // another program can still stop a shutdown: this number asks the guard to wait and see, and open Driftdock again then
        if (_ending) e.ApplicationExitCode = Comeback.Ending; else _leaving?.Set();
        Log.Closed($"Driftdock closed: {_why}.");
        _tick.Stop(); SystemEvents.UserPreferenceChanged -= Preference;
        foreach (var h in _hooks) Native.UnhookWinEvent(h);
        if (!Quiet) Taskbar.Show();   // and the guard does it again
        WinKey.Watch(false, false); _keeper.Dispose(); _stage.Dispose(); _remote?.Dispose();
        base.OnExit(e);
    }

    StartWindow? _start;
    void MakeStart() { if (_start is not null) return; _start = new(this, _dock?.Lift ?? 0); _start.Activated += (_, _) => { _own = true; Look(); };   // looks at once, so the Windows key is ours again right after the menu of Windows was replaced
         _start.Show(); _start.Colours(_scheme); _start.Shown = false; _start.Warm(); }
    /// <summary>Opens or closes the Start menu: Driftdock's own, or the one of Windows when that is chosen in Settings.</summary>
    public void ToggleStart(bool click)
    {
        if (!Store.Now.OwnStart) { Native.Press(0x5B); return; }
        if (_front == Front.FullScreen && _start is not { IsOpen: true }) return;
        if (!click && _swapping) return;   // the press that brought up the one of Windows, or a second one, which the swap sees by itself
        MakeStart(); _start!.Inset = _dock?.Lift ?? 0; _start.Toggle(click); if (_start.IsOpen) _launch = null;   // whatever is still starting must not push the menu away
    }
    /// <param name="over">Also over a full-screen window: the one of Windows was there a moment ago too</param>
    void EnsureStart(bool over = false) { if (_front == Front.FullScreen && !over) return; MakeStart(); _start!.Inset = _dock?.Lift ?? 0; _start.Ensure(); _launch = null; }
    DateTime _asked; bool _askSeen;
    /// <summary>The Start menu of Windows, because the owner asked for it: then it isn't replaced.</summary>
    public void OpenTheirStart() { _asked = DateTime.UtcNow.AddSeconds(3); _askSeen = false; Native.Press(0x5B); }
    bool Asked(nint front)
    {
        if (_asked == default) return false;
        if (TheirStart.KeyIsTheirs(front)) _askSeen = true; else if (_askSeen || DateTime.UtcNow > _asked) _asked = default;   // typing there moves on to Windows' search, which still counts
        return _asked != default;
    }

    bool _own;
    /// <summary>One of our own windows with buttons and text is in front, or was until this click closed it. The dock doesn't count: it only passes clicks on.</summary>
    public bool OwnInFront => _own && (_settings is not null || Pill.IsOpen || Pill.SinceClosed < 700 || _start is { IsOpen: true } or { SinceClosed: < 700 });
    void NewApps() { FixPins(); Soon(); _start?.NewApps(); }
    /// <summary>Pins from before an app was updated, or from Windows' app list, get the spelling its open windows have.</summary>
    void FixPins()
    {
        if (Store.Now.Pins is not { } old) return; var l = Straight(old); if (!l.SequenceEqual(old)) Store.Set(s => s.Pins is { } p ? s with { Pins = Straight(p) } : s);
    }
    internal static List<Pin> Straight(List<Pin> pins) => pins.Select(p => AppWindows.Stable(p.Target) is var t && t == p.Target ? p : p with { Target = t }).DistinctBy(p => p.Target, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>Puts the settings to work.</summary>
    void Apply()
    {
        var s = Store.Now; Clips.On = s.ClipboardOn && !Quiet; if (!s.ClipboardOn && !Demo && Clips.All.Count > 0) Clips.Clear();
        if (s.DockOn && _dock is null)
        {
            _dock = new(this); _dock.Show(); _dock.Colours(_scheme);
            _dockH = new WindowInteropHelper(_dock).Handle;
            Soon();
        }
        else if (!s.DockOn && _dock is not null) { _dock.Close(); _dock = null; }
        if (_graphics != s.Graphics) { _graphics = s.Graphics; GlassWindow.Plain = !_graphics; Pill.Colours(_scheme); _dock?.Colours(_scheme); _start?.Colours(_scheme); }
        if (!s.DockWaves) _dock?.Wave(null);
        Search.Favourites = s.VideoMode ? [] : s.Sites;
        _dock?.Sky(); Strip(); if (_scheme == default || (s.Colours, s.ColourLeft, s.ColourRight) != _coloursUsed) Colours(); Look();
    }
    (Look, string, string) _coloursUsed;
    bool HideBar => Store.Now is { DockOn: true, HideTaskbar: true } && !Quiet;
    void Strip()
    {
        if (_dock is not null && !Quiet) _dock.Inset = HideBar && _guardFails < 3 ? 0 : AppBar.TaskbarHeight(_dockH);
    }

    nint Message(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x31D) Clips.Copied();
        else if (msg == 0x312 && w == 2) ToggleStart(false);
        else if (msg == 0x312 && w == 3) { var k = _knock; _knock = null; k?.Invoke(); }
        else if (msg == 0x312 && (w is 4 or 5)) { _start?.Close(false); OpenFiles(""); }
        else if (msg == 0x312) Pill.Toggle();
        else if (msg == _taskbarMade) { Look(); Strip(); }   // Explorer restarted
        else if (msg == 0x1A && w == 0x2F) Dispatcher.BeginInvoke(Strip);   // the taskbar became taller, or started to hide itself
        return 0;
    }

    /// <summary>The last window in front that isn't one of ours.</summary>
    public nint LastFront { get; private set; }
    (DateTime until, nint front, HashSet<nint> had, string target)? _launch;
    /// <summary>Opens something and makes sure its window ends up on top, over a full-screen game too, unless you went elsewhere meanwhile.</summary>
    public void Launch(string target)
    {
        _launch = (DateTime.UtcNow.AddSeconds(12), LastFront, AppWindows.Read().SelectMany(a => a.Windows).ToHashSet(), AppWindows.Stable(target));
        AppWindows.Start(target); Soon();
    }
    void FollowThrough(List<OpenApp> open)
    {
        if (_launch is not var (until, front, had, target)) return;
        var now = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(now, out var pid); bool ours = pid == Environment.ProcessId;
        if (DateTime.UtcNow > until || _start is { IsOpen: true } || Pill.IsOpen || !ours && now != front && had.Contains(now)) { _launch = null; return; }   // too late, or the owner went elsewhere
        nint New(IEnumerable<OpenApp> from) => from.SelectMany(a => a.Windows).FirstOrDefault(h => !had.Contains(h));
        var w = New(open.Where(a => AppWindows.Same(a.Target, target))); bool one = target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || target.Contains('!');   // a file or a settings page doesn't say which program shows it
        if (w == 0 && (ours || now == 0 || !one)) w = New(open); if (w == 0) return;   // a launcher can open a program with another name
        _launch = null; if (now == 0 || now == front || ours) AppWindows.Show(w);
    }

    readonly DispatcherTimer _tidy = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(8) };
    /// <summary>A little after the panel closes, gives the memory it used back to Windows.</summary>
    public void TidySoon() { _tidy.Stop(); _tidy.Start(); }

    void Soon() { if (!_soon.IsEnabled) _soon.Start(); }
    async void ReadApps()
    {
        if (_reading || _launch is null && _dock is not { Shown: true }) return;
        _reading = true;
        try { var open = Demo ? Pins.Take(3).Select(p => new OpenApp(p.Target, [1])).ToList() : await Task.Run(AppWindows.Read); FollowThrough(open); _dock?.Refresh(open); }
        catch (Exception ex) when (ex is COMException or InvalidCastException) { Log.Write("Could not read the open apps", ex); }
        finally { _reading = false; }
    }

    bool _folders = FolderOpener.On;   // the switch in Settings; the installer changes it too
    bool _theirs; int _swapSaid; bool _swapping;
    bool OursHasKeyboard { get { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out var pid); return pid == Environment.ProcessId && _start is { IsOpen: true, IsActive: true }; } }
    /// <summary>Closes the Start of Windows and puts Driftdock's in its place.</summary>
    async void Swap(TheirStart.Do act, Front was)
    {
        if (_swapping || !TheirStart.Is(Native.GetForegroundWindow())) return;
        if (act == TheirStart.Do.OpenOurs && TheirStart.OutOfReach(LastFront)) return;   // Task Manager and such: better the menu of Windows than none
        _swapping = true; bool again = false;
        try
        {
            var ours = _start is null ? "not made yet" : $"{(_start.IsOpen ? "open" : "closed")}, last opened {Math.Min(_start.Age, 999999):0} ms ago"; var t = System.Diagnostics.Stopwatch.StartNew();
            // the key was let go before the menu came, so when it is down now it is a second press: the owner wants no menu
            async Task Until(Func<bool> done, int ms) { for (var w = System.Diagnostics.Stopwatch.StartNew(); !done() && w.ElapsedMilliseconds < ms; await Task.Delay(10)) again |= WinKey.Held; }
            static bool Gone() => !TheirStart.KeyIsTheirs(Native.GetForegroundWindow());
            async Task Away() { for (int i = 0; i < 2 && TheirStart.Is(Native.GetForegroundWindow()); i++) { Native.Press(0x1B); await Until(Gone, 400); } }
            // Windows lets nobody step in front of its open Start, whatever is tried. So that one is closed first, the way a person would.
            await Away(); bool done = Gone(); if (again) act = TheirStart.Do.GoBack;
            if (act == TheirStart.Do.OpenOurs && done)
            {
                for (int i = 0; i < 2 && !again && !OursHasKeyboard; i++) { WithKeyboard(() => { if (_swapping) EnsureStart(true); }); await Until(() => OursHasKeyboard || again, 400); }
                done = OursHasKeyboard;
            }
            if (again) { await Until(() => !WinKey.Held, 1000); await Task.Delay(150); act = TheirStart.Do.GoBack; await Away(); done = Gone(); }   // that press may have brought the one of Windows back
            if (act == TheirStart.Do.GoBack) _start?.Close(true);
            else if (!done) { _start?.Close(false); if (Gone()) OpenTheirStart(); }   // never one that can't be typed in, and never no menu at all
            if (_swapSaid++ < 5 || !done) Log.Write($"Windows' own Start came up and was {(!done ? "NOT " : "")}{(act == TheirStart.Do.GoBack ? "closed" : "replaced")} after {t.ElapsedMilliseconds} ms (before that: {was}; ours {ours}{(again ? "; pressed twice" : "")})", null);
        }
        finally { _swapping = false; }
    }
    /// <summary>Looks at what is in front and gets out of its way.</summary>
    public void Look()
    {
        if (Pill is null) return;
        var front = FullScreen.Window(); Native.GetWindowThreadProcessId(front, out var owner); bool theirs = !Quiet && !Test && TheirStart.Is(front); if (front != 0 && owner != Environment.ProcessId) { if (!TheirStart.KeyIsTheirs(front)) LastFront = front; if (!theirs) _own = false; }
        var was = _front; var f = _front = FullScreen.Read(); bool show = f != Front.FullScreen;
        if (!show) { if (Pill.IsOpen) Pill.CloseUp(false); _start?.Close(false); }
        if (!Quiet && !Test) WinKey.Watch(show && !TheirStart.KeyIsTheirs(front) && Store.Now is { OwnStart: true, DockOn: true }, show && _folders);
        var act = TheirStart.What(theirs, _theirs, _knocks && Store.Now is { OwnStart: true, DockOn: true }, _peek || Asked(front), _start is { WantsClosed: true }); _theirs = theirs; if (act != TheirStart.Do.Nothing) Dispatcher.BeginInvoke(() => Swap(act, was));
        bool back = show && !Pill.Shown;
        Pill.Shown = show; Pill.Tuck(f == Front.Maximized && Store.Now.TuckOverMaximized);
        if (_dock is not null) { _dock.Shown = show && !_peek; _dock.Tuck(f == Front.Maximized && Store.Now.DockTuck); }
        _stage.Look(f);
        if (back) Soon();
        bool hide = HideBar; if (hide != _hid) { _hid = hide; _guardFails = 0; Taskbar.Afresh(); Strip(); }
        bool guarded = (hide || WantsGuard) && Guarded();   // with the taskbar in sight too: the guard also opens Driftdock again
        if (_peek || !hide) { if (!Quiet) Taskbar.Show(_peek && hide); }
        else if (guarded) Taskbar.Hide();
        else Taskbar.Show();
    }

    bool _hid;
    /// <summary>A test copy has no guard while the taskbar is in sight, unless the test asks for one.</summary>
    static readonly bool WantsGuard = !Quiet && !Test || Environment.GetEnvironmentVariable("DRIFTDOCK_GUARD") == "1";
    /// <summary>True when the guard is running, so it's safe to hide the taskbar.</summary>
    bool Guarded()
    {
        try { if (_guard is { HasExited: false }) return true; } catch (InvalidOperationException) { }
        if (_guardFails >= 3 || DateTime.UtcNow - _guardTried < TimeSpan.FromSeconds(5)) return false;
        if (_guard is not null)
        {
            // something ends it every time: then the taskbar stays, instead of coming and going all day
            _guardFails = _guard.ExitTime.ToUniversalTime() - _guardTried < TimeSpan.FromSeconds(10) ? _guardFails + 1 : 0;
            if (_guardFails >= 3) { Log.Write("The taskbar guard keeps ending, so the taskbar stays", null); Strip(); return false; }
        }
        _guardTried = DateTime.UtcNow; _guard?.Dispose(); _guard = null;
        try { _guard = Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "DriftdockGuard.exe"), $"{Environment.ProcessId} {Comeback.Word} {_back}") { UseShellExecute = false }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or FileNotFoundException) { Log.Write("The taskbar guard did not start, so the taskbar stays", ex); if (++_guardFails >= 3) Strip(); }
        return _guard is not null;
    }

    public void PeekTaskbar() { _peek = true; _peekUntil = DateTime.UtcNow.AddSeconds(5); Look(); }

    void Second()
    {
        if (_peek && DateTime.UtcNow > _peekUntil)
        {
            Native.GetCursorPos(out var p);   // stay while the mouse is down there or one of its menus is open
            if (p.Y < Native.GetSystemMetrics(1) - 420 || Native.Class(Native.GetForegroundWindow()) is not ("Shell_TrayWnd" or "TopLevelWindowForOverflowXamlIsland" or "XamlExplorerHostIslandWindow") && p.Y < Native.GetSystemMetrics(1) - 60) _peek = false;
        }
        if (Store.Again()) { ForgetNews(); if (!Quiet) SetHotkey(Store.Now.HotkeyMods, Store.Now.HotkeyKey); Soon(); }
        Look(); Pill.Dance(); if (_front != Front.FullScreen) WeatherSoon(); if (++_seconds % 3 == 0) { KeepList(); _folders = FolderOpener.On; } if (_seconds is 20 or 60) _ = Search.LoadApps(0);   // right after signing in, Windows' list can still be short
        if (_seconds is 6 or 20 && Store.Now is { OwnStart: true, DockOn: true }) { MakeStart(); _start!.Warm(); }   // ready before it is first needed
        var n = DateTime.Now;
        if (n.Minute != _minute) { _minute = n.Minute; Pill.Words(); _dock?.Minute(); DailyCheck(); if (_front != Front.FullScreen && Links.Bluetooth.On == true) Links.Read(); }   // nothing tells when a headset connects
        if (Pill.Shown && Store.Now.Colours == Driftdock.Sys.Look.Wallpaper) { var m = Wallpaper.Mark(); if (m != _mark) { bool first = _mark == 0; _mark = m; if (!first) Follow(true); } else if (DateTime.UtcNow - _coloursAt > TimeSpan.FromSeconds(20)) Follow(false); }
        if (Store.Now.Reminders.Count > 0 && Store.Now.Reminders.Where(r => r.Due <= n).MinBy(r => r.Due) is { } due) Pill.Say(due);
    }

    /// <summary>Looks after the list for instant search, off to the side. A test copy only touches the drives it is given.</summary>
    void KeepList()
    {
        bool wanted = Store.Now.FileList && (!Test || Environment.GetEnvironmentVariable("DRIFTDOCK_ROOTS") is { Length: > 0 }), quiet = _front == Front.FullScreen || SystemParameters.PowerLineStatus == PowerLineStatus.Offline;
        _ = Task.Run(() => _keeper.Look(wanted, quiet));
    }

    Remote? _remote; bool _knocks; Action? _knock;
    /// <summary>Does something that needs the keyboard, although another window has it.</summary>
    void WithKeyboard(Action a) { if (!_knocks) { a(); return; } _knock = a; Native.Press(WinKey.Knock); }
    /// <summary>An order from D6Deck. Comes in on a thread of its own; the answer always tells how things are now.</summary>
    object Remote_(Order o)
    {
        List<AppSound> apps = Mixer.Read(); bool ok = true;
        if (o.What is Ask.Volume or Ask.Mute)
        {
            if (Remote.Find(apps, o.App) is not { } a) ok = false;
            else { if (o.What == Ask.Mute) Mixer.Set(a.Key, null, !a.Muted); else Mixer.Set(a.Key, Math.Clamp(a.Level + o.Step / 100f, 0, 1), o.Step > 0 ? false : null); apps = Mixer.Read(); }
        }
        return Dispatcher.Invoke<object>(() =>
        {
            if (o.What is Ask.Open or Ask.Start && _front == Front.FullScreen) ok = false;   // never over a game
            else if (o.What == Ask.Open) WithKeyboard(() => Pill.Flip(o.Page));
            else if (o.What == Ask.Start) WithKeyboard(() => ToggleStart(false));
            else if (o.What == Ask.Graphics) Store.Set(s => s with { Graphics = !s.Graphics });
            else if (o.What == Ask.Video) Store.Set(s => s with { VideoMode = !s.VideoMode });
            else if (o.What == Ask.Scene) Store.Set(s => s with { Scene = o.Scene ?? (Scene)(((int)s.Scene + 1) % 4) });
            var n = Store.Now; var f = n.VideoMode || n.Weather is null ? null : Weather.Now;
            return new { ok, graphics = n.Graphics, scene = n.Scene.ToString().ToLowerInvariant(), video = n.VideoMode, weather = f is null ? null : new { now = f.Now, words = f.Words, sky = f.Sky.ToString().ToLowerInvariant(), light = f.Light }, apps = apps.Select(a => new { name = a.Name, level = (int)Math.Round(a.Level * 100), muted = a.Muted }) };
        }, DispatcherPriority.Normal, default, TimeSpan.FromSeconds(1.5));
    }

    internal static string FilesExe => Path.Combine(AppContext.BaseDirectory, "DriftdockFiles.exe");
    /// <summary>Puts the file window on the dock, next to File Explorer, the first time only.</summary>
    void PinFiles()
    {
        if (Store.Now.FilesPinned || !File.Exists(FilesExe)) return;
        var p = Pins.Where(x => !AppWindows.Same(x.Target, FilesExe)).ToList(); int at = p.FindIndex(x => x.Target.EndsWith("\\explorer.exe", StringComparison.OrdinalIgnoreCase));
        p.Insert(at + 1, new("Driftdock Files", FilesExe)); Store.Set(s => s with { Pins = p, FilesPinned = true });
    }
    /// <summary>Opens the file window, at a folder or with a file chosen.</summary>
    public void OpenFiles(string path)
    {
        Pill.CloseUp(false); _launch = (DateTime.UtcNow.AddSeconds(12), LastFront, AppWindows.Read().SelectMany(a => a.Windows).ToHashSet(), FilesExe);
        var i = new ProcessStartInfo(FilesExe) { UseShellExecute = false }; if (path.Length > 0) i.ArgumentList.Add(path);
        try { if (!Quiet) Native.AllowSetForegroundWindow(-1); Process.Start(i)?.Dispose(); } catch (System.ComponentModel.Win32Exception ex) { Log.Write("The file window did not start", ex); }
        Soon();
    }

    async void Colours()
    {
        _coloursAt = DateTime.UtcNow; var s = Store.Now; var asked = _coloursUsed = (s.Colours, s.ColourLeft, s.ColourRight);
        Scheme got; try { got = await Task.Run(() => Wallpaper.Read(s)); } catch (Exception ex) when (ex is ExternalException) { Log.Write("Could not read the wallpaper colours", ex); return; }
        if (asked != _coloursUsed) return; if (got == _scheme) { Follower.Tell(got); return; }   // changed again meanwhile, or nothing new
        Wear(got);
    }
    void Wear(Scheme got) { _scheme = got; Follower.Tell(got); _stage.Colours(_scheme); Make.Colours(_scheme); Pill.Colours(_scheme); _dock?.Colours(_scheme); _start?.Colours(_scheme); }

    long _mark; int _follow; readonly Follower _follower = new();
    /// <summary>Looks a few times in a row and changes the colours as soon as the looks agree.</summary>
    /// <param name="swapped">There was a sign of a new wallpaper; otherwise this only checks, and stops after one look that shows nothing new</param>
    async void Follow(bool swapped)
    {
        int turn = ++_follow, at = 0; var s = Store.Now;
        foreach (var when in swapped ? Follower.Swap : Follower.Check)
        {
            _coloursAt = DateTime.UtcNow; await Task.Delay(when - at); at = when; if (turn != _follow || Store.Now.Colours != s.Colours || !Pill.Shown) return;
            Scheme? saw; bool black; try { (saw, black) = await Task.Run(() => (Wallpaper.See(s, out var b), b)); } catch (Exception ex) when (ex is ExternalException) { Log.Write("Could not read the wallpaper colours", ex); return; }
            if (turn != _follow || Store.Now.Colours != s.Colours) return; if (saw is not { } got) continue; if (_follower.Offer(_scheme, got, black ? 5 : swapped ? 2 : 3)) Wear(got); if (!swapped && !_follower.Doubts) return;
        }
    }

    public void ToggleMic() { Audio.SetMicMuted(Audio.MicMuted != true); _dock?.Minute(); if (!Pill.IsOpen && !Quiet && LastFront != 0) Native.SetForegroundWindow(LastFront); }
    public void AddReminder(string text, DateTime due, Every every = Every.Once) => Store.Set(s => s with { Reminders = [.. s.Reminders, new(Guid.NewGuid(), text, due, every)] });
    /// <summary>A reminder was answered: one that repeats moves on to its next time, any other is done.</summary>
    public void Answered(Reminder r)
    {
        if (ReminderText.Next(r, DateTime.Now) is { } next) Store.Set(s => s with { Reminders = s.Reminders.Select(x => x.Id == r.Id ? x with { Due = next } : x).ToList() });
        else RemoveReminder(r.Id);
    }
    public const int MostKept = 10, LongestKept = 5000;
    public void Keep(string text, bool on) => Store.Set(s => { var k = s.Kept.Where(x => x != text).ToList(); if (on && k.Count < MostKept && text.Length <= LongestKept) k.Insert(0, text); return s with { Kept = k }; });
    /// <summary>Asks for the weather when it's time to, and only when a place was chosen.</summary>
    public void WeatherSoon() => Weather.Look(Store.Now.Weather);
    /// <summary>Keeps a website as a favourite, or lets it go.</summary>
    public void Favourite(Site w, bool on) => Store.Set(s => { var l = s.Sites.Where(x => !Sites.Same(x, w)).ToList(); if (on && l.Count < Sites.Most) l.Add(w); return s with { Sites = l }; });
    public void RemoveReminder(Guid id) => Store.Set(s => s with { Reminders = s.Reminders.Where(r => r.Id != id).ToList() });

    public List<Pin> Pins { get { if (Store.Now.Pins is null) Store.Set(s => s with { Pins = FirstPins.Read() }); return Store.Now.Pins!; } }
    public bool Docked(string target) { var t = AppWindows.Stable(target); return Pins.Exists(p => AppWindows.Same(AppWindows.Stable(p.Target), t)); }
    public void Pin(string target, bool on) { target = AppWindows.Stable(target); var p = Pins.Where(x => !AppWindows.Same(AppWindows.Stable(x.Target), target)).ToList(); if (on) p.Add(new(AppWindows.Name(target), target)); Store.Set(s => s with { Pins = p }); Soon(); }

    /// <summary>False when another program already uses that shortcut; the old one then stays.</summary>
    public bool SetHotkey(int mods, int key)
    {
        Native.UnregisterHotKey(_hwnd, 1);
        if (Native.RegisterHotKey(_hwnd, 1, (uint)mods | 0x4000, (uint)key)) { if (mods != Store.Now.HotkeyMods || key != Store.Now.HotkeyKey) Store.Set(s => s with { HotkeyMods = mods, HotkeyKey = key }); return true; }
        Native.RegisterHotKey(_hwnd, 1, (uint)Store.Now.HotkeyMods | 0x4000, (uint)Store.Now.HotkeyKey); return false;
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public bool StartsWithWindows
    {
        get { using var r = Registry.CurrentUser.OpenSubKey(RunKey); using var a = Registry.CurrentUser.OpenSubKey(Approved); return r?.GetValue("Driftdock") is string && !(a?.GetValue("Driftdock") is byte[] { Length: > 0 } b && (b[0] & 1) == 1); }
        set
        {
            using var r = Registry.CurrentUser.CreateSubKey(RunKey); using var a = Registry.CurrentUser.OpenSubKey(Approved, true);
            if (value) r.SetValue("Driftdock", $"\"{Environment.ProcessPath}\""); else r.DeleteValue("Driftdock", false);
            a?.DeleteValue("Driftdock", false);   // Task Manager's "disabled" mark would win otherwise
        }
    }

    public void OpenSettings() { if (_settings is null) { _settings = new(this); _settings.Closed += (_, _) => _settings = null; _settings.Activated += (_, _) => _own = true; _settings.ShowActivated = !Quiet; _settings.Show(); } if (!Quiet) _settings.Activate(); }
    public async Task<(UpdateAnswer, Release?)> CheckForUpdate() { var r = await Updates.Ask(Updates.Mine); NewVersion = r.Item2; if (r.Item1 != UpdateAnswer.NoAnswer) Store.Set(s => s with { LastUpdateCheck = DateTime.UtcNow }); return r; }
    long _askAfter;   // right after the PC starts there is often no internet yet: then ask again in half an hour, not tomorrow
    async void DailyCheck()
    {
        if (!Store.Now.DailyUpdateCheck || Quiet || Environment.TickCount64 < _askAfter || Store.Now.LastUpdateCheck is { } l && Math.Abs((DateTime.UtcNow - l).TotalHours) < 24) return;
        _askAfter = Environment.TickCount64 + 30 * 60_000;
        if ((await CheckForUpdate()).Item2 is not { } r || Store.Now.Reminders.Exists(x => Updates.Noted(x.Text) >= r.Version)) return;
        ForgetNews(r.Version); AddReminder(Updates.Note(r.Version), DateTime.Now);
    }
    /// <summary>Takes away reminders about versions that are no news any more.</summary>
    void ForgetNews(Version? upTo = null)
    {
        bool Old(Reminder x) => Updates.Noted(x.Text) is { } v && v <= (upTo ?? Updates.Mine);
        if (Store.Now.Reminders.Exists(Old)) Store.Set(s => s with { Reminders = s.Reminders.Where(x => !Old(x)).ToList() });
    }
}

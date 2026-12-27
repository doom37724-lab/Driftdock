using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>Driftdock's own Start menu, above the dock: search, pinned apps, recent files, all apps and the power button.</summary>
sealed class StartWindow : GlassWindow
{
    const double PanelW = 680, Side = 20; const int Pinned = 24; const double Way = 12;
    /// <summary>Pinned at first, when they are there. Yours take their place as soon as you change anything.</summary>
    static readonly string[] First = ["Settings", "Microsoft Edge", "Microsoft Store", "Xbox", "Calculator", "Notepad", "Paint", "Photos", "Snipping Tool", "Clock", "Camera", "Terminal"];
    readonly App _app; readonly TextBox _box = new() { Tag = "Search apps and files", Padding = new(40, 11, 12, 11), FontSize = 14.5 };
    readonly StackPanel _body = new(), _home = new(), _recent = new(); string _homeIs = "-", _recentIs = "-"; readonly TranslateTransform _rise = new(); readonly ScrollViewer _scroll; readonly Grid _all; readonly TextBlock _who = Make.Text("", 13);
    readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(150) }, _hide = new() { Interval = TimeSpan.FromMilliseconds(130) };
    List<Found> _found = []; List<Found>? _files; List<(Image i, string target)> _icons = []; readonly List<Button> _lines = []; int _at, _turn; bool _apps; nint _before; DateTime _closed, _opened; bool _wasUsed; double _inset;

    public bool IsOpen { get; private set; }
    /// <summary>How far the dock sits above the bottom.</summary>
    public double Inset { set { if (_inset == value) return; _inset = value; Arrange(); Ready(); } }

    public StartWindow(App app, double inset)
    {
        _app = app; _inset = inset; Title = "Driftdock Start"; System.Windows.Automation.AutomationProperties.SetName(_box, "Search in Start");
        var field = new Grid { Margin = new(0, 0, 0, 12) }; field.Children.Add(_box); var glass = Make.Icon("\uE721", 15, "Soft"); glass.HorizontalAlignment = HorizontalAlignment.Left; glass.Margin = new(14, 0, 0, 0); glass.IsHitTestVisible = false; field.Children.Add(glass);
        _scroll = new() { Content = _home, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        var foot = Make.Columns(GridLength.Auto, Make.Star(), GridLength.Auto, GridLength.Auto, GridLength.Auto); foot.Margin = new(0, 10, 0, 0);
        var face = new Border { Width = 32, Height = 32, CornerRadius = new(16), Background = Make.Brush("Hover"), Margin = new(8, 0, 10, 0), Child = Make.Icon("\uE77B", 14) }; foot.Children.Add(face.At(0, 0)); foot.Children.Add(_who.At(0, 1));
        foot.Children.Add(Tool("\uE8B7", "Files", () => { Close(false); _app.OpenFiles(""); }).At(0, 2)); foot.Children.Add(Tool("\uE713", "Windows settings", () => { Close(false); _app.Launch("ms-settings:"); }).At(0, 3));
        Button power = null!; power = Tool("\uE7E8", "Power", () => Power(power)); foot.Children.Add(power.At(0, 4));
        _all = new() { Margin = new(Side + 22, 20, Side + 22, 14 + Way), Opacity = 0, VerticalAlignment = VerticalAlignment.Bottom, RenderTransform = _rise };
        _all.RowDefinitions.Add(new() { Height = GridLength.Auto }); _all.RowDefinitions.Add(new()); _all.RowDefinitions.Add(new() { Height = GridLength.Auto });
        _all.Children.Add(field.At(0)); _all.Children.Add(_scroll.At(1)); _all.Children.Add(foot.At(2)); Content = _all;
        _box.TextChanged += (_, _) => Type(); _wait.Tick += (_, _) => { _wait.Stop(); Files(); }; _hide.Tick += (_, _) => { _hide.Stop(); if (!IsOpen) { Shown = false; _body.Children.Clear(); _lines.Clear(); _scroll.Content = _home; _scroll.ScrollToTop(); } };
        PreviewKeyDown += Keys; Deactivated += (_, _) => Close(false);
        static Button Tool(string glyph, string name, Action click) { var b = Make.Button(Make.Icon(glyph, 16), name, click); b.Width = b.Height = 40; return b; }
    }

    double PanelH => Math.Min(650, SystemParameters.PrimaryScreenHeight - 110 - _inset);
    protected override Rect Place() => new((SystemParameters.PrimaryScreenWidth - PanelW) / 2 - Side, SystemParameters.PrimaryScreenHeight - 70 - _inset - PanelH - 10, PanelW + Side * 2, PanelH + 10 + Way);
    protected override void Ready() { _all.Height = PanelH - 34; Shape(new(Side, 10, PanelW, PanelH), 24, 0); Appear(IsOpen, Way, 0); }

    // ---- open and close
    /// <param name="click">From the dock: that click already closed an open menu, and must not open it again</param>
    bool Long => Age > 2500;   // on a busy PC the one of Windows can come up more than a second after ours
    public double SinceClosed => (DateTime.UtcNow - _closed).TotalMilliseconds;
    /// <summary>The Windows key was pressed to close this menu. One that only just came up was pushed away by the one of Windows, and has to come back.</summary>
    public bool WantsClosed => IsOpen ? Long : _wasUsed && DateTime.UtcNow - _closed < TimeSpan.FromMilliseconds(600);
    public double Age => (DateTime.UtcNow - _opened).TotalMilliseconds;
    /// <summary>Opens it, or gives it the keyboard back when it is open already.</summary>
    public void Ensure() { if (!IsOpen) Open(); else if (!App.Quiet) { Keyboard(true); Activate(); Native.SetForegroundWindow(Handle); _box.Focus(); } }
    public void Toggle(bool click) { if (IsOpen) Close(!click); else if (!click || DateTime.UtcNow - _closed > TimeSpan.FromMilliseconds(350)) Open(); }
    void Open()
    {
        IsOpen = true; _opened = DateTime.UtcNow; _hide.Stop(); _before = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(_before, out var pid); if (pid == Environment.ProcessId || TheirStart.KeyIsTheirs(_before)) _before = _app.LastFront; _apps = false; _who.Text = _app.Store.Now.VideoMode || App.Test ? "You" : Native.Who();
        if (_app.Store.Now.VideoMode) { _recent.Children.Clear(); _recentIs = "-"; }   // not even for a moment
        if (_box.Text.Length > 0) _box.Clear(); Type(); _scroll.ScrollToTop(); Shown = true; OnTop(); _all.UpdateLayout();
        // first everything is in place, then it moves: work during the movement is what makes it stutter
        _all.CacheMode = new BitmapCache(Scale) { SnapsToDevicePixels = true };
        Dispatcher.BeginInvoke(() => { if (!IsOpen) return; Appear(true, Way, 190); Make.Fade(_all, 1, 150); Rise(0, 190); }, DispatcherPriority.Loaded);
        _ = Fresh();
        if (App.Quiet) return; Keyboard(true); Activate(); Native.SetForegroundWindow(Handle); _box.Focus();
    }
    void Rise(double to, int ms)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } }; a.Completed += (_, _) => { if (IsOpen) _all.CacheMode = null; };
        _rise.BeginAnimation(TranslateTransform.YProperty, a);
    }
    /// <summary>Gets the first page ready while nobody is waiting, so the menu only has to appear.</summary>
    public void Warm() { if (!IsOpen) { Home(); _ = Recent(); } }
    /// <summary>After the menu has opened: newer files, and apps that were added since.</summary>
    async Task Fresh() { await Task.Delay(320); if (!IsOpen) return; _ = Search.LoadApps(60); await Recent(); }
    /// <summary>The list of apps changed. An open menu shows it at once, and keeps the chosen line.</summary>
    public void NewApps()
    {
        if (!IsOpen) { Warm(); return; }
        if (_box.Text.Trim().Length == 0) { Type(); return; }
        var at = _at < _found.Count ? _found[_at] : null; Results([.. Search.Apps(_box.Text).Take(_files is null ? 99 : 5), .. _files ?? []], _files is not null);
        if (at is not null && _found.FindIndex(f => f.Target == at.Target && f.Name == at.Name) is var n and >= 0) { _at = n; Mark(); }
    }
    /// <param name="back">Give the keyboard back to the window that had it before</param>
    public void Close(bool back)
    {
        if (!IsOpen) return; _wasUsed = back || Long; IsOpen = false; _closed = DateTime.UtcNow; _turn++; _wait.Stop(); _all.CacheMode = new BitmapCache(Scale); Make.Fade(_all, 0, 90); Rise(Way, 110); Appear(false, Way, 110); _hide.Start(); Keyboard(false);
        if (back && !App.Quiet && _before != 0 && Native.IsWindow(_before)) Native.SetForegroundWindow(_before); _app.TidySoon(); _ = Task.Run(Driftdock.Files.Lists.Close);
    }
    void Go(Found f) { if (!IsOpen) return; if (f.Answer is { } a) { Clips.Copy(a); Close(true); return; } Close(false); if (f.Site is { } w) { AppWindows.Start(w.Url); return; } if (!f.IsApp && System.IO.Directory.Exists(f.Target)) _app.OpenFiles(f.Target); else _app.Launch(f.Target); }

    void Keys(object s, KeyEventArgs e)
    {
        bool words = _box.Text.Trim().Length > 0; e.Handled = true;
        if (e.Key == Key.Escape) { if (words) _box.Clear(); else if (_apps) { _apps = false; Type(); } else Close(true); }
        else if (words && e.Key is Key.Down or Key.Up && _found.Count > 0) { _at = (_at + (e.Key == Key.Down ? 1 : _found.Count - 1)) % _found.Count; Mark(); }
        else if (words && e.Key == Key.Enter && _box.IsKeyboardFocused) { if (_at < _found.Count) Go(_found[_at]); }
        else e.Handled = false;
    }

    // ---- what is shown
    void Type()
    {
        if (!IsOpen) return; _turn++; _wait.Stop(); _at = 0; _files = null;
        if (_box.Text.Trim().Length == 0) { if (_apps) All(); else Home(); return; }
        Results(Search.Apps(_box.Text), false); _wait.Start();
    }
    async void Files()
    {
        int turn = _turn; var words = _box.Text; var f = _app.Store.Now.VideoMode ? [] : await SearchTab.Find(words); if (turn != _turn) return; _files = f;
        Results([.. Search.Apps(words).Take(5), .. f], true);
    }
    void Results(List<Found> items, bool done)
    {
        _scroll.Content = _body; _found = items.Take(11).ToList(); _at = Math.Min(_at, Math.Max(0, _found.Count - 1)); _body.Children.Clear(); _lines.Clear(); Head(_found.Count == 0 && done ? "Nothing found" : "Results", null, null);
        foreach (var f in _found) { var b = SearchTab.Line(f, () => Go(f)); if (f.IsApp) Right(b, f); _lines.Add(b); _body.Children.Add(b); } Mark();
    }
    void Mark() { for (int i = 0; i < _lines.Count; i++) _lines[i].Background = i == _at ? Make.Brush("Hover") : System.Windows.Media.Brushes.Transparent; }

    void Head(string text, string? button, Action? click, Panel? to = null)
    {
        var g = Make.Columns(Make.Star(), GridLength.Auto); g.Margin = new(8, 4, 0, 6); g.MinHeight = 32; g.Children.Add(Make.Text(text, 13.5, bold: true).At(0, 0));
        if (button is not null) { var b = Make.Button(Make.Text(button, 12.5, "Soft"), button, click!, false); b.Padding = new(12, 7, 12, 7); b.Background = Make.Brush("Field"); g.Children.Add(b.At(0, 1)); }
        (to ?? _body).Children.Add(g);
    }

    List<Pin> Pins => _app.Store.Now.StartPins ?? Starters(Search.All, Search.Browser);
    /// <summary>The first ones, with the owner's own browser in front instead of the one of Windows.</summary>
    internal static List<Pin> Starters(List<Found> all, Found? browser) => (browser is null ? [] : new[] { browser }).Concat(First.Where(n => browser is null || n != "Microsoft Edge").Select(n => all.Find(a => a.Name.Equals(n, StringComparison.OrdinalIgnoreCase))).OfType<Found>()).Select(a => new Pin(a.Name, a.Target)).ToList();
    /// <summary>Built once, and again only when the pinned apps changed.</summary>
    void Home()
    {
        _lines.Clear(); if (_scroll.Content != _home) _scroll.Content = _home; var pins = Pins.Take(Pinned).ToList(); var now = string.Join("|", pins.Select(p => p.Name + p.Target)); if (now == _homeIs) { if (_icons.FindAll(x => x.i.Source is null) is { Count: > 0 } empty) Load(empty, -1); return; } _homeIs = now;
        _home.Children.Clear(); Head("Pinned", "All apps", () => { _apps = true; _scroll.ScrollToTop(); Type(); if (!App.Quiet) _box.Focus(); }, _home);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 6 }; _home.Children.Add(grid); var icons = new List<(Image, string)>();
        foreach (var p in pins) grid.Children.Add(Tile(p, icons));
        if (pins.Count == 0) _home.Children.Add(Make.Text("Right-click an app and choose Pin to Start", 12.5, "Faint")); _home.Children.Add(_recent); _icons = icons; Load(icons, -1);
    }
    async Task Recent()
    {
        bool hide = _app.Store.Now.VideoMode || App.Quiet && App.Test; var recent = hide ? [] : await Search.Recent(6);
        if (!hide && _app.Store.Now.VideoMode) return;   // switched on while the disk was busy
        var now = hide + string.Join("|", recent.Select(f => f.Target)); if (now == _recentIs) return; _recentIs = now; _recent.Children.Clear();
        Head(hide ? "Recent files are hidden" : recent.Count == 0 ? "No recent files" : "Recent files", null, null, _recent);
        var two = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 }; foreach (var f in recent) two.Children.Add(SearchTab.Line(f, () => Go(f), 170)); _recent.Children.Add(two);
    }
    Button Tile(Pin p, List<(Image, string)> icons)
    {
        var s = new StackPanel(); var i = Make.Image(null, 32); icons.Add((i, p.Target)); s.Children.Add(i);
        var t = Make.Text(p.Name, 12); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new(0, 9, 0, 0); s.Children.Add(t);
        var b = Make.Button(s, p.Name, () => Go(new(p.Name, "App", p.Target, true))); b.Padding = new(4, 12, 4, 10); Right(b, new(p.Name, "App", p.Target, true)); return b;
    }
    void All()
    {
        _scroll.Content = _body;
        _body.Children.Clear(); _lines.Clear(); Head("All apps", "Back", () => { _apps = false; _scroll.ScrollToTop(); Type(); if (!App.Quiet) _box.Focus(); }); var icons = new List<(Image, string)>();
        foreach (var g in Search.All.GroupBy(a => a.Name.Length > 0 && char.IsLetter(a.Name[0]) ? char.ToUpperInvariant(a.Name[0]).ToString() : "#").OrderBy(g => g.Key, StringComparer.CurrentCulture))
        {
            var h = Make.Text(g.Key, 12.5, "Accent", true); h.Margin = new(10, 8, 0, 4); _body.Children.Add(h); var three = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 }; _body.Children.Add(three);
            foreach (var a in g.OrderBy(a => a.Name, StringComparer.CurrentCulture))
            {
                var r = Make.Columns(new(32), Make.Star()); var i = Make.Image(null, 20); i.HorizontalAlignment = HorizontalAlignment.Left; icons.Add((i, a.Target)); r.Children.Add(i.At(0, 0)); r.Children.Add(Make.Text(a.Name, 13).At(0, 1));
                var b = Make.Button(r, a.Name, () => Go(a), false); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(10, 8, 8, 8); Right(b, a); three.Children.Add(b);
            }
        }
        Load(icons, _turn);
    }
    /// <summary>One after the other, from the top, and no further once something else is shown.</summary>
    async void Load(List<(Image i, string target)> all, int turn) { foreach (var (i, t) in all) { if (turn >= 0 && turn != _turn) return; int size = i.Width > 24 ? 64 : 32; if (await Task.Run(() => Icons.Get(t, size)) is { } s) i.Source = s; else if (turn < 0) Make.Load(i, t, size); } }

    // ---- menus
    void Right(Button b, Found f) => b.MouseRightButtonUp += (_, e) =>
    {
        e.Handled = true; var pins = Pins; bool on = pins.Exists(p => AppWindows.Same(p.Target, f.Target)); var m = new ContextMenu { PlacementTarget = b };
        m.Items.Add(Make.Item("Open", () => Go(f)));
        if (!on && pins.Count >= Pinned) m.Items.Add(new MenuItem { Header = $"Start is full ({Pinned} apps)", IsEnabled = false });
        else m.Items.Add(Make.Item(on ? "Remove from Start" : "Pin to Start", () => Set(l => on ? l.Where(p => !AppWindows.Same(p.Target, f.Target)) : l.Append(new(f.Name, f.Target)))));
        if (on && !AppWindows.Same(pins[0].Target, f.Target)) m.Items.Add(Make.Item("Move to front", () => Set(l => l.Where(p => !AppWindows.Same(p.Target, f.Target)).Prepend(new(f.Name, f.Target)))));
        bool dock = _app.Docked(f.Target); m.Items.Add(Make.Item(dock ? "Remove from dock" : "Keep in dock", () => _app.Pin(f.Target, !dock))); m.IsOpen = true;
    };
    /// <summary>The first change saves the whole list, so it must be complete by then.</summary>
    async void Set(Func<List<Pin>, IEnumerable<Pin>> change)
    {
        if (_app.Store.Now.StartPins is null && !Search.Settled) await Search.LoadApps(0);
        var l = change(Pins).Take(Pinned).ToList(); _app.Store.Set(s => s with { StartPins = l }); Type();
    }

    void Power(Button b)
    {
        var m = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Top };
        Add("Lock", () => Native.LockWorkStation()); Add("Sleep", () => Task.Run(() => Native.SetSuspendState(false, false, false))); Add("Sign out", () => Off("/l")); Add("Restart", () => Off("/r /t 0")); Add("Shut down", () => Off("/s /t 0")); m.IsOpen = true;
        void Add(string name, Action a) => m.Items.Add(Make.Item(name, () => { Close(false); if (!App.Test) a(); }));   // a test copy never does any of these
        // without "force": an app with unsaved work can still stop it and ask
        static void Off(string how) { try { Process.Start(new ProcessStartInfo("shutdown.exe", how) { UseShellExecute = false, CreateNoWindow = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception ex) { Log.Write("Windows didn't start shutting down", ex); } }
    }
}

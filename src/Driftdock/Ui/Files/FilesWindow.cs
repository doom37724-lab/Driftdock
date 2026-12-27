using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Driftdock.Files;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>The file window: tabs on top, places on the left, one or two folders, and a preview on the right.</summary>
sealed partial class FilesWindow : Window
{
    sealed class FileTab { public required Pane Left; public required Pane Right; public bool Two; public Pane Active = null!; public string? Later; }

    readonly List<FileTab> _tabs = []; FileTab _tab = null!; FilesState _state = FilesState.Read(); int _turn; CancellationTokenSource _find = new(); nint _h;
    readonly Border _tint = new(); readonly Grid _root = new(), _panes = new(), _body = new() { Margin = new(12, 0, 12, 0) }, _over = new() { Visibility = Visibility.Collapsed };
    readonly StackPanel _heads = new() { Orientation = Orientation.Horizontal }, _side = new();
    readonly TextBox _search = new() { Tag = "Search all drives while you type", Padding = new(34, 8, 10, 8), FontSize = 13.5 };
    readonly TextBlock _status = Make.Text("", 12, "Soft"), _twoText = Make.Text("", 12.5), _viewIcon = Make.Icon("\uE8FD", 14, "Soft"), _max = Make.Icon("\uE922", 10, "Soft");
    readonly Button _back, _forward, _undoButton; readonly Glance _glance;
    readonly DispatcherTimer _type = new() { Interval = TimeSpan.FromMilliseconds(70) }, _quiet = new() { Interval = TimeSpan.FromSeconds(6) };

    public Pane Active => _tab.Active; public bool Two => _tab.Two;
    public HashSet<string> CutNow { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public FilesWindow(string? folder, string? pick)
    {
        Title = "Driftdock Files"; Background = Brushes.Transparent; MinWidth = 620; MinHeight = 380; UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal); TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 46, GlassFrameThickness = new(-1), ResizeBorderThickness = new(6), UseAeroCaptionButtons = false, CornerRadius = new(0) });
        Place(); Colours(Scheme.Neutral); KeyboardNavigation.SetTabNavigation(_over, KeyboardNavigationMode.Cycle); _glance = new(this);
        foreach (var x in new[] { new GridLength(46), new GridLength(46), Make.Star(), new GridLength(34) }) _root.RowDefinitions.Add(new() { Height = x });

        // tabs and window buttons
        var top = Make.Columns(Make.Star(), GridLength.Auto); var strip = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(10, 6, 0, 0) };
        strip.Children.Add(_heads); strip.Children.Add(Tool("\uE710", "New tab (Ctrl+T)", () => AddTab(Active.Folder), 12, 34)); top.Children.Add(strip.At(0, 0));
        var caption = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 4, 6, 0) };
        var max = Make.Button(_max, "Maximize", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, false); max.Width = 40; max.Height = 34; max.IsTabStop = false; WindowChrome.SetIsHitTestVisibleInChrome(max, true);
        caption.Children.Add(Tool("\uE921", "Minimize", () => WindowState = WindowState.Minimized, 10, 40)); caption.Children.Add(max); caption.Children.Add(Tool("\uE8BB", "Close", Close, 10, 40));
        top.Children.Add(caption.At(0, 1)); _root.Children.Add(top.At(0));

        // back, forward, up, search, one or two folders
        var bar = Make.Columns(GridLength.Auto, Make.Star(), GridLength.Auto); bar.Margin = new(10, 2, 12, 6);
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 0, 8, 0) };
        nav.Children.Add(_back = Tool("\uE72B", "Back (Alt+Left)", () => Active.Back(), 14, 36)); nav.Children.Add(_forward = Tool("\uE72A", "Forward (Alt+Right)", () => Active.Forward(), 14, 36));
        nav.Children.Add(Tool("\uE74A", "Up (Alt+Up)", () => Active.Up(), 14, 36)); bar.Children.Add(nav.At(0, 0));
        var field = new Grid(); field.Children.Add(_search); var glass = Make.Icon("\uE721", 14, "Accent"); glass.HorizontalAlignment = HorizontalAlignment.Left; glass.Margin = new(12, 0, 0, 0); glass.IsHitTestVisible = false;
        field.Children.Add(glass); bar.Children.Add(field.At(0, 1)); System.Windows.Automation.AutomationProperties.SetName(_search, "Search all drives");
        var right = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(8, 0, 0, 0) }; var two = Make.Button(With("\uE89F", _twoText), "One or two folders side by side (F3)", () => SetTwo(!Two)); two.Background = Make.Brush("Field"); two.Padding = new(12, 8, 12, 8);
        right.Children.Add(two); var view = Tool("", "Lines or big icons (Ctrl and the mouse wheel)", () => Zoom(_state.Icons == 2 ? -2 : 1), 14, 36); view.Content = _viewIcon; right.Children.Add(view); right.Children.Add(Tool("\uE8FF", "Preview on or off (Alt+P)", TogglePreview, 14, 36)); bar.Children.Add(right.At(0, 2)); _root.Children.Add(bar.At(1));

        // the middle
        foreach (var x in new[] { new GridLength(166), Make.Star(), GridLength.Auto }) _body.ColumnDefinitions.Add(new() { Width = x });
        _body.Children.Add(new ScrollViewer { Content = _side, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new(0, 0, 10, 0) }.At(0, 0));
        _panes.ColumnDefinitions.Add(new() { Width = Make.Star() }); _panes.ColumnDefinitions.Add(new() { Width = Make.Star() });
        _body.Children.Add(_panes.At(0, 1)); _body.Children.Add(_glance.At(0, 2)); _root.Children.Add(_body.At(2));

        // the bottom line
        var foot = Make.Columns(Make.Star(), GridLength.Auto); foot.Margin = new(20, 0, 12, 0); foot.Children.Add(_status.At(0, 0));
        _undoButton = Make.Button(With("\uE7A7", Make.Text("Undo", 12, "Soft")), "Undo the last move, rename or delete (Ctrl+Z)", Undo); _undoButton.Padding = new(10, 5, 10, 5); _undoButton.IsEnabled = false;
        foot.Children.Add(_undoButton.At(0, 1)); _root.Children.Add(foot.At(3));
        Grid.SetRowSpan(_over, 4); _root.Children.Add(_over); _tint.Child = _root; Content = _tint;

        SourceInitialized += (_, _) =>
        {
            _h = new WindowInteropHelper(this).Handle; HwndSource.FromHwnd(_h).AddHook((nint _, int m, nint wp, nint lp, ref bool done) => _shellMenu?.Message(m, wp, lp, ref done) ?? 0); HwndSource.FromHwnd(_h).AddHook(Asked); _awayEnd.Tick += (_, _) => Back(); HwndSource.FromHwnd(_h).CompositionTarget.BackgroundColor = Colors.Transparent;
            Native.SetWindowLongW(_h, Native.GWL_STYLE, Native.GetWindowLongW(_h, Native.GWL_STYLE) & ~0x80000);   // Windows would draw its own three buttons under ours
            int on = 1; Native.DwmSetWindowAttribute(_h, 20, ref on, 4);
            int none = unchecked((int)0xFFFFFFFE); Native.DwmSetWindowAttribute(_h, 35, ref none, 4);   // "colour on title bars" in Windows would paint a strip behind our top row
            int acrylic = 3; Native.DwmSetWindowAttribute(_h, 38, ref acrylic, 4);   // Windows' own blurred glass, for a normal window
        };
        // a maximized window hangs a little over the edge of the screen
        StateChanged += (_, _) => { bool m = WindowState == WindowState.Maximized; _root.Margin = new(m ? 7 : 0); _max.Text = m ? "\uE923" : "\uE922"; Watching(); };
        SizeChanged += (_, _) => Fit(); PreviewKeyDown += Keys; Closing += (_, e) => { Remember(); if (_jobs > 0) { e.Cancel = _closing = true; Hide(); } }; Activated += (_, _) => LookAround();   // a copy that is still going is finished first, out of sight
        Closed += (_, _) => { _awayEnd.Stop(); _find.Cancel(); foreach (var t in _tabs) { t.Left.Close(); t.Right.Close(); } _viewer?.Dispose(); Lists.Close(); };
        // a drop nobody here took must not count as done: WPF would tell the other program its files were copied and moved
        DragEventHandler no = (_, e) => { e.Effects = DragDropEffects.None; e.Handled = true; }; DragOver += no; Drop += no;
        PreviewMouseDown += (_, e) =>
        {
            if (_closeOver is not null) return;
            if (e.ChangedButton == MouseButton.XButton1) { Active.Back(); e.Handled = true; } else if (e.ChangedButton == MouseButton.XButton2) { Active.Forward(); e.Handled = true; }
        };
        _type.Tick += (_, _) => { _type.Stop(); Find(); }; _quiet.Tick += (_, _) => { _quiet.Stop(); Status(); };
        _search.TextChanged += (_, _) => { _type.Stop(); _enter = false; if (_search.Text.Trim().Length == 0) EndSearch(); else _type.Start(); };
        _search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _search.Text.Trim().Length > 1 && _search.Text != _shown) { e.Handled = _enter = true; _type.Stop(); Find(); return; }   // typed faster than the search: wait for the right results
            if (e.Key is not (Key.Down or Key.Enter) || !Active.Results) return; e.Handled = true;
            if (e.Key == Key.Enter && Active.Selected is [var only]) Open(Active, only); else Active.FocusList();
        };

        static string Safe(string? f, string other) => f is not null && Directory.Exists(f) ? f : other;
        NewTab(folder ?? Safe(_state.Left, Places.Home), Safe(_state.Right, Places.Downloads), _state.Two, pick); if (_state.Icons > 0) _viewIcon.Text = "\uE80A"; Fit(); LookAround();
    }

    static StackPanel With(string glyph, TextBlock text) { var r = new StackPanel { Orientation = Orientation.Horizontal }; var i = Make.Icon(glyph, 13, "Accent"); i.Margin = new(0, 0, 8, 0); r.Children.Add(i); r.Children.Add(text); return r; }
    static Button Tool(string glyph, string name, Action click, double size, double width) { var b = Make.Button(Make.Icon(glyph, size, "Soft"), name, click); b.Width = width; b.Height = 34; b.IsTabStop = false; WindowChrome.SetIsHitTestVisibleInChrome(b, true); return b; }

    void Place()
    {
        Width = Math.Min(Math.Max(620, _state.W), SystemParameters.WorkArea.Width); Height = Math.Min(Math.Max(380, _state.H), SystemParameters.WorkArea.Height);
        var all = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        if (!double.IsNaN(_state.X) && !double.IsNaN(_state.Y) && all.Contains(new Point(_state.X + 80, _state.Y + 20))) { WindowStartupLocation = WindowStartupLocation.Manual; Left = _state.X; Top = _state.Y; }
        else WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // a second window lies a little lower than the first, or it would hide it completely
        if (WindowStartupLocation == WindowStartupLocation.Manual && !_state.Max) { int more = 0; foreach (var p in System.Diagnostics.Process.GetProcessesByName("DriftdockFiles")) { more++; p.Dispose(); } more = Math.Max(0, more - 1) % 6; var room = SystemParameters.WorkArea; if (more > 0) { Left = Math.Max(room.Left, Math.Min(Left + more * 28, room.Right - Width)); Top = Math.Max(room.Top, Math.Min(Top + more * 28, room.Bottom - Height)); } }
        if (_state.Max) WindowState = WindowState.Maximized;
    }
    void Remember()
    {
        var b = RestoreBounds; if (b.IsEmpty) return;
        FilesState.Change(_state, now => _state with { Pins = now.Pins, X = b.X, Y = b.Y, W = b.Width, H = b.Height, Max = WindowState == WindowState.Maximized, Two = Two, Left = _tab.Left.Folder, Right = _tab.Right.Folder.Length > 0 ? _tab.Right.Folder : _tab.Later });
    }

    public void Colours(Scheme s)
    {
        _tint.Background = Wash(s.Cover); _over.Background = Wash(248);
        Brush Wash(byte a) { var g = new LinearGradientBrush(Color.FromArgb(a, s.Tint.R, s.Tint.G, s.Tint.B), Color.FromArgb(a, s.Tint2.R, s.Tint2.G, s.Tint2.B), 0); g.Freeze(); return g; }
    }
    void Fit() => _glance.Visibility = _state.Preview && (ActualWidth > 840 || ActualWidth == 0) ? Visibility.Visible : Visibility.Collapsed;
    void TogglePreview() { _state = _state with { Preview = !_state.Preview }; Fit(); if (_state.Preview) _glance.Show(Active); }

    // ---- tabs
    public void AddTab(string folder) => NewTab(folder, Places.Downloads, false, null);
    void NewTab(string left, string right, bool two, string? pick)
    {
        var t = new FileTab { Left = new(this, _state.Sort, _state.Down), Right = new(this, _state.Sort, _state.Down), Two = two }; t.Left.Icons = t.Right.Icons = _state.Icons; t.Active = t.Left; _tabs.Add(t);
        if (!two) t.Later = right; Use(t); t.Left.Go(left, pick); if (two) t.Right.Go(right);
    }
    void Use(FileTab t)
    {
        if (_tab is not null) EndSearch();
        _tab = t; _panes.Children.Clear(); _panes.Children.Add(t.Left.At(0, 0)); _panes.Children.Add(t.Right.At(0, 1)); Sides(); Heads();
        if (t.Active.Folder.Length > 0) { Moved(t.Active); Picked(t.Active); } t.Active.FocusList();
    }
    void CloseTab(FileTab t)
    {
        if (_tabs.Count == 1) { Close(); return; }
        int i = _tabs.IndexOf(t); if (t == _tab) Use(_tabs[i == 0 ? 1 : i - 1]); _tabs.Remove(t); t.Left.Close(); t.Right.Close(); Heads();
    }
    void Heads()
    {
        _heads.Children.Clear(); bool many = _tabs.Count > 1;
        foreach (var t in _tabs)
        {
            bool on = t == _tab; var name = t.Active.Folder.Length > 0 ? Places.NameOf(t.Active.Folder) : ""; var n = Make.Text(name, 13, on ? "Ink" : "Soft"); n.MaxWidth = 130;
            var b = Make.Button(With("\uE8B7", n), name, () => { if (t != _tab) Use(t); }, false); b.Padding = new(12, 8, many ? 30 : 12, 8); b.IsTabStop = false; if (on) b.Background = Make.Brush("Hover");
            b.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) CloseTab(t); }; WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.DragEnter += (_, _) => { if (t != _tab) Use(t); }; Goal(b, name, () => t.Active.Folder);   // a file dragged over a tab opens that tab, and can be let go right there
            var g = new Grid { Margin = new(0, 0, 4, 0) }; g.Children.Add(b);
            if (many) { var x = Tool("\uE8BB", "Close this tab (Ctrl+W)", () => CloseTab(t), 8, 22); x.Height = 22; x.Padding = new(2); x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new(0, 0, 5, 0); g.Children.Add(x); }
            _heads.Children.Add(g);
        }
    }
    /// <summary>Files can be dropped on this button, and go to that folder.</summary>
    void Goal(Button b, string name, Func<string> to)
    {
        b.AllowDrop = true; b.DragLeave += (_, _) => Say("");
        b.DragOver += (_, e) => { var (files, move) = Pane.Plan(e, to()); e.Handled = true; e.Effects = files is null ? DragDropEffects.None : move ? DragDropEffects.Move : DragDropEffects.Copy; Say(files is null ? "" : $"{(move ? "Move" : "Copy")} to {name}"); };
        b.Drop += (_, e) => { var path = to(); var (files, move) = Pane.Plan(e, path); e.Handled = true; e.Effects = files is null ? DragDropEffects.None : Take(files, path, move); };
    }
    void SetTwo(bool two)
    {
        _tab.Two = two; _state = _state with { Two = two };
        if (two && _tab.Later is { } r) { _tab.Later = null; _tab.Right.Go(Directory.Exists(r) ? r : Places.Home); }
        if (!two) Activate(_tab.Left); Sides();
    }
    void Sides()
    {
        bool two = _tab.Two; _panes.ColumnDefinitions[1].Width = two ? Make.Star() : new(0); _tab.Right.Visibility = two ? Visibility.Visible : Visibility.Collapsed;
        _tab.Left.Margin = new(0, 0, two ? 5 : 0, 0); _tab.Right.Margin = new(5, 0, 0, 0); _twoText.Text = two ? "Two folders" : "One folder";
        _tab.Left.Lit = two && Active == _tab.Left; _tab.Right.Lit = two && Active == _tab.Right; Watching();
    }
    void Watching() { bool up = WindowState != WindowState.Minimized; foreach (var t in _tabs) { t.Left.InView = up && t == _tab; t.Right.InView = up && t == _tab && t.Two; } }
    public void Activate(Pane p)
    {
        if (p == _tab.Active || p != _tab.Left && p != _tab.Right) return;
        EndSearch(); _tab.Active = p; Sides(); Moved(p); Picked(p);
    }

    public bool Hidden => _state.Hidden;
    /// <summary>Lines, big icons, bigger icons.</summary>
    public void Zoom(int by)
    {
        int to = Math.Clamp(_state.Icons + by, 0, 2); if (to == _state.Icons) return; _state = _state with { Icons = to }; _viewIcon.Text = to == 0 ? "\uE8FD" : "\uE80A";
        foreach (var t in _tabs) { t.Left.Icons = to; t.Right.Icons = to; } Say(to switch { 0 => "Lines", 1 => "Big icons", _ => "Bigger icons" });
    }
    void ToggleHidden() { _state = _state with { Hidden = !_state.Hidden }; foreach (var p in Panes.ToList()) p.Refresh(); Say(_state.Hidden ? "Hidden files are shown." : "Hidden files are not shown."); }

    /// <summary>Folders the person put in the list on the left. Kept at once: several file windows can be open.</summary>
    void Pin(string path, bool on)
    {
        var l = FilesState.Change(_state, s => s with { Pins = [.. s.Pins.Where(p => !FileWork.Same(p, path)), .. on ? new[] { path } : []] }).Pins; _state = _state with { Pins = l }; Say(on ? $"{Places.NameOf(path)} is in the list on the left now." : $"{Places.NameOf(path)} is out of the list."); _looked = default; LookAround();
    }

    // ---- what the panes tell
    public void Moved(Pane p) { if (p != _tab.Active) return; _back.IsEnabled = p.CanBack || p.Results; _forward.IsEnabled = p.CanForward && !p.Results; Heads(); Side(); }
    public void Picked(Pane p) { if (p != _tab.Active) return; if (!_quiet.IsEnabled) Status(); if (_state.Preview) _glance.Show(p); }
    public void Sorted(Pane p) => _state = _state with { Sort = p.Sort, Down = p.Down };
    void Status()
    {
        var s = Active.Selected; long size = s.Count == 0 ? 0 : Active.Chosen.Where(r => r.Size > 0).Sum(r => r.Size);
        _status.Text = s.Count > 0 ? $"{s.Count} selected{(size > 0 ? ", " + Listing.SizeText(size) : "")}" : Active.Results ? $"{Active.Things} found" : Active.Things == 1 ? "1 thing in here" : $"{Active.Things} things in here";
    }
    /// <summary>A short message at the bottom; empty goes back to the normal line.</summary>
    public void Say(string t) { _quiet.Stop(); if (t.Length == 0) { Status(); return; } _status.Text = t; _quiet.Start(); }

    List<Place> _places = []; List<string> _pins = []; List<Drive> _drives = []; bool _looking; DateTime _looked;
    /// <summary>Asks for the folders and drives off to the side: a network drive that is away can take long to say so.</summary>
    async void LookAround()
    {
        if (_looking || DateTime.UtcNow - _looked < TimeSpan.FromSeconds(3)) return; _looking = true;
        try { (_places, _pins, _drives) = await Task.Run(() => (Places.All(), (FilesState.TryRead() ?? _state).Pins.Where(Directory.Exists).ToList(), Places.Drives())); Side(); } finally { _looking = false; _looked = DateTime.UtcNow; }
    }
    void Side()
    {
        if (_tab is null) return; _side.Children.Clear();
        foreach (var p in _places.Concat(_pins.Select(x => new Place(Places.NameOf(x), "\uE840", x))))
        {
            bool here = !Active.Results && FileWork.Same(Active.Folder, p.Path); var r = new StackPanel { Orientation = Orientation.Horizontal };
            var i = Make.Icon(p.Glyph, 14, here ? "Accent" : "Soft"); i.Width = 18; i.Margin = new(0, 0, 8, 0); r.Children.Add(i); var n = Make.Text(p.Name, 13, here ? "Ink" : "Soft"); n.MaxWidth = 108; r.Children.Add(n); Put(r, p.Name, p.Path, _pins.Contains(p.Path));
        }
        _side.Children.Add(new Border { Height = 1, Background = Make.Brush("Hover"), Margin = new(10, 8, 10, 8) });
        foreach (var d in _drives)
        {
            var s = new StackPanel(); var r = new StackPanel { Orientation = Orientation.Horizontal }; var i = Make.Icon("\uEDA2", 14, "Accent"); i.Width = 18; i.Margin = new(0, 0, 8, 0); r.Children.Add(i); var n = Make.Text(d.Name, 13); n.MaxWidth = 108; r.Children.Add(n); s.Children.Add(r);
            var track = new Grid { Height = 4, Margin = new(0, 6, 0, 4) }; track.Children.Add(new Border { CornerRadius = new(2), Background = Make.Brush("Hover") });
            var fill = new Border { CornerRadius = new(2), HorizontalAlignment = HorizontalAlignment.Left, Width = 136 * Math.Clamp(d.Used, 0, 1) }; fill.SetResourceReference(Border.BackgroundProperty, "Fade"); track.Children.Add(fill);
            s.Children.Add(track); s.Children.Add(Make.Text(d.Free, 11.5, "Faint")); Put(s, d.Name, d.Path);
        }
        void Put(UIElement c, string name, string path, bool pinned = false)
        {
            var b = Make.Button(c, name, () => { EndSearch(); Active.Go(path); Active.FocusList(); }, false); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(10, 7, 10, 7); b.IsTabStop = false; Goal(b, name, () => path);
            b.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) AddTab(path); };
            b.MouseRightButtonUp += (_, e) => { e.Handled = true; var m = new ContextMenu(); m.Items.Add(Make.Item("Open in a new tab", () => AddTab(path))); if (pinned) m.Items.Add(Make.Item("Take out of this list", () => Pin(path, false))); m.Items.Add(Make.Item("Properties", () => Shell.Properties(path, _h))); m.IsOpen = true; };
            _side.Children.Add(b);
        }
    }

    // ---- search
    string _shown = ""; bool _enter;
    /// <param name="again">True after a file job: what was chosen stays chosen, and nothing else gets chosen</param>
    async void Find(bool again = false)
    {
        int turn = ++_turn; _find.Cancel(); var stop = (_find = new()).Token; var words = _search.Text; var pane = Active;
        bool ready = await Task.Run(() => Lists.Ready); List<Entry> found;
        if (ready) found = await Task.Run(() => Lists.Find(words, 100, stop));
        else { var w = await Search.Files(words); found = await Task.Run(() => w.Select(x => Lists.Look(x.Target)).OfType<Entry>().ToList()); }
        if (turn != _turn || stop.IsCancellationRequested || pane != Active) return;
        pane.ShowResults(found, words.Trim().Length < 2 ? "Type one more letter" : "Nothing found", again); _shown = words; Moved(pane);
        if (_enter) { _enter = false; if (pane.Selected is [var one]) Open(pane, one); }
        if (!ready) Say("The list for instant search isn't ready yet, so only Windows' own list was searched.");
    }
    public void EndSearch()
    {
        _turn++; _type.Stop(); _find.Cancel(); _enter = false; _shown = ""; if (_search.Text.Length > 0) { _search.Clear(); return; }   // clearing the box comes back here
        if (Active.Results) { Active.EndResults(); Moved(Active); }
    }
}

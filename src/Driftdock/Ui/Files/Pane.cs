using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Driftdock.Files;

namespace Driftdock.Ui;

/// <summary>A list that can choose many lines in one go; one by one takes minutes with thousands of files.</summary>
sealed class FileList : ListBox { public void Choose(IEnumerable<Row> rows) => SetSelectedItems(rows); }

/// <summary>One folder: the path on top, the list below, and everything the mouse can do with it.</summary>
sealed class Pane : Border
{
    readonly FilesWindow _w; readonly StackPanel _crumbs = new() { Orientation = Orientation.Horizontal }; readonly TextBox _path = new() { Padding = new(8, 5, 8, 5), Visibility = Visibility.Collapsed, FontSize = 13 };
    readonly FileList _list = new(); readonly TextBlock _empty = Make.Text("", 13, "Soft"); readonly List<(SortBy by, Button b, TextBlock t, string name)> _heads = [];
    readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(250) };
    readonly List<string> _before = [], _after = []; List<Row> _rows = []; CancellationTokenSource _stop = new(); FileSystemWatcher? _eye; Point? _down; Row? _downOn, _dropOn; bool _keepOthers, _toggle;
    bool _loading, _dirty, _counting, _countAgain; string? _want; CancellationTokenSource _count = new();

    public string Folder { get; private set; } = ""; public bool Results { get; private set; }
    public SortBy Sort { get; private set; } public bool Down { get; private set; }
    public List<Row> Chosen => _list.SelectedItems.Cast<Row>().ToList();
    public List<Entry> Selected => Chosen.ConvertAll(r => r.E);
    public List<Row> Rows => _rows; public int Things => _rows.Count;
    public bool CanBack => _before.Count > 0; public bool CanForward => _after.Count > 0;

    public Pane(FilesWindow w, SortBy sort, bool down)
    {
        _w = w; Sort = sort; Down = down; CornerRadius = new(12); Padding = new(8); Background = Make.Brush("Field"); BorderThickness = new(1); BorderBrush = Brushes.Transparent; AllowDrop = true;
        var top = new Grid { Height = 30, Background = Brushes.Transparent, ClipToBounds = true }; top.Children.Add(_crumbs); top.Children.Add(_path);
        top.MouseLeftButtonUp += (_, e) => { if (e.Source == top) EditPath(); }; top.ToolTip = null;
        System.Windows.Automation.AutomationProperties.SetName(_path, "Folder path");
        _path.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Typed(); } else if (e.Key == Key.Escape) { e.Handled = true; ShowPath(false); FocusList(); } }; _path.LostKeyboardFocus += (_, _) => ShowPath(false);
        var head = new Grid { Margin = new(34, 2, 12, 2) }; foreach (var x in new[] { Make.Star(), GridLength.Auto, new GridLength(84) }) head.ColumnDefinitions.Add(new() { Width = x });
        Head(SortBy.Name, "Name", 0, HorizontalAlignment.Left); Head(SortBy.Changed, "Changed", 1, HorizontalAlignment.Left); Head(SortBy.Size, "Size", 2, HorizontalAlignment.Right);
        void Head(SortBy by, string name, int col, HorizontalAlignment side)
        {
            var t = Make.Text(name, 12, "Faint"); var b = Make.Button(t, "Sort by " + name.ToLowerInvariant(), () => SortOn(by, by == Sort ? !Down : by != SortBy.Name), false); b.Padding = new(6, 3, 6, 3); b.HorizontalAlignment = side; b.IsTabStop = false; head.Children.Add(b.At(0, col)); _heads.Add((by, b, t, name));
        }
        _list.SetResourceReference(StyleProperty, "FileList"); _list.Resources["DateWidth"] = new GridLength(0); System.Windows.Automation.AutomationProperties.SetName(_list, "Files");
        SizeChanged += (_, _) => { bool wide = ActualWidth > 430; _list.Resources["DateWidth"] = new GridLength(wide ? 92 : 0); head.ColumnDefinitions[1].Width = new(wide ? 92 : 0); ShowPath(false, true); };
        _empty.HorizontalAlignment = HorizontalAlignment.Center; _empty.TextWrapping = TextWrapping.Wrap; _empty.TextAlignment = TextAlignment.Center; _empty.Margin = new(20); _empty.IsHitTestVisible = false;
        var body = new Grid(); body.Children.Add(_list); body.Children.Add(_empty);
        var all = new DockPanel(); DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(head, Dock.Top); all.Children.Add(top); all.Children.Add(head); all.Children.Add(body); Child = all;

        _list.SelectionChanged += (_, _) => _w.Picked(this); GotKeyboardFocus += (_, _) => _w.Activate(this); PreviewMouseDown += (_, _) => _w.Activate(this);
        _list.PreviewMouseLeftButtonDown += Press; _list.PreviewMouseMove += Drag; _list.PreviewMouseLeftButtonUp += Release;
        _list.PreviewMouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle && Under(e.OriginalSource) is { IsFolder: true } r) { _w.AddTab(r.E.Path); e.Handled = true; } };
        _list.PreviewMouseRightButtonDown += (_, e) => { var r = Under(e.OriginalSource); if (r is null) _list.UnselectAll(); else if (!_list.SelectedItems.Contains(r)) Pick([r]); _list.Focus(); e.Handled = true; };
        _list.MouseRightButtonUp += (_, e) => { e.Handled = true; _w.Menu(this); };
        DragOver += Over; DragLeave += (_, _) => Mark(null, false); Drop += Dropped;
        _soon.Tick += (_, _) => { _soon.Stop(); if (Results) return; if (_loading) _dirty = true; else Load(true); };   // a busy folder must not keep interrupting its own list
    }

    // ---- going places
    public void Go(string folder, string? pick = null)
    {
        if (!Results && FileWork.Same(folder, Folder)) { Load(true, pick); return; }
        if (Folder.Length > 0) { _before.Add(Folder); if (_before.Count > 200) _before.RemoveAt(0); } _after.Clear(); Set(folder, pick);
    }
    public void Back() { if (Results) { _w.EndSearch(); return; } Step(_before, _after); }
    public void Forward() => Step(_after, _before);
    void Step(List<string> from, List<string> to) { if (from.Count == 0) return; var was = Folder; var f = from[^1]; from.RemoveAt(from.Count - 1); to.Add(was); Set(f, was); }
    public void Up() { if (Results) { _w.EndSearch(); return; } var p = Places.Parts(Folder); if (p.Count > 1) Go(p[^2].path, Folder); }
    void Set(string folder, string? pick) { Folder = folder; Results = false; _want = null; _dirty = false; StopCounting(); _rows = []; _list.ItemsSource = null; ShowPath(false, true); Watch(); Load(false, pick); _w.Moved(this); }
    public void Refresh(string? pick = null) { if (!Results) Load(true, pick); }
    void StopCounting() { _count.Cancel(); _count = new(); _counting = _countAgain = false; }
    public void Close() { _stop.Cancel(); _count.Cancel(); _soon.Stop(); _eye?.Dispose(); _eye = null; }

    /// <summary>Lets go of the folder while one it is in gets moved, renamed or deleted: Windows refuses that while it is being watched.</summary>
    public bool Hold(IEnumerable<string> paths)
    {
        if (Folder.Length == 0 || !paths.Any(p => FileWork.Same(p, Folder) || Folder.StartsWith(p.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase))) return false;
        _eye?.Dispose(); _eye = null; _soon.Stop(); return true;
    }
    public void Resume()
    {
        if (Directory.Exists(Folder)) { Watch(); Refresh(); return; }
        var up = Folder; while (!Directory.Exists(up) && Path.GetDirectoryName(up) is { } p) up = p;
        if (!Results) Set(Directory.Exists(up) ? up : Places.Home, null); else { Folder = up; Watch(); }
    }

    void Watch()
    {
        _eye?.Dispose(); _eye = null; if (!Places.CanWatch(Folder)) return;
        try
        {
            _eye = new(Folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.Size | NotifyFilters.LastWrite };
            void Ring() => Dispatcher.BeginInvoke(() => { if (!_soon.IsEnabled) _soon.Start(); });
            _eye.Created += (_, _) => Ring(); _eye.Deleted += (_, _) => Ring(); _eye.Renamed += (_, _) => Ring(); _eye.Changed += (_, _) => Ring(); _eye.Error += (_, _) => Ring(); _eye.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException) { _eye?.Dispose(); _eye = null; }
    }

    async void Load(bool again, string? pick = null)
    {
        if (pick is not null) _want = pick; _stop.Cancel(); var stop = (_stop = new()).Token; var folder = Folder; if (!again) _empty.Text = "";
        List<Row> rows; string? wrong = null; var (by, down) = (Sort, Down); _loading = true;
        try
        {
            rows = await Task.Run(() =>
            {
                var all = Listing.Read(folder, stop); var size = all.Where(e => e.IsFolder && !e.Link).ToDictionary(e => e.Path, e => Sizes.Known(e.Path) ?? -1);
                return Listing.Sort(all, by, down, e => e.IsFolder ? size.GetValueOrDefault(e.Path, -1) : e.Size).Select(e => new Row(e) { Size = e.IsFolder ? size.GetValueOrDefault(e.Path, -1) : e.Size }).ToList();
            }, stop);
        }
        catch (OperationCanceledException) { return; }
        catch (UnauthorizedAccessException) { rows = []; wrong = "Windows doesn't let you look in this folder."; }
        catch (DirectoryNotFoundException) { rows = []; wrong = "This folder isn't here any more."; }
        catch (IOException) { rows = []; wrong = "This place can't be read right now."; }
        if (stop.IsCancellationRequested) return;   // a newer look is on its way
        _loading = false; pick = _want; _want = null; if ((by, down) != (Sort, Down)) rows = Order(rows);
        Show(rows, wrong ?? "Nothing in here", again, pick); if (wrong is null) Recount();
        if (_dirty) { _dirty = false; _soon.Start(); }
    }

    void Show(List<Row> rows, string empty, bool again, string? pick)
    {
        // looking again keeps what was chosen, and where the list was scrolled to
        var chosen = pick is not null ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { pick } : again ? _list.SelectedItems.Cast<Row>().Select(r => r.E.Path).ToHashSet(StringComparer.OrdinalIgnoreCase) : new HashSet<string>();
        double at = again ? Scroller?.VerticalOffset ?? 0 : 0; bool focus = _list.IsKeyboardFocusWithin;
        _rows = rows; Bars(); _list.ItemsSource = rows; _empty.Text = rows.Count == 0 ? empty : "";
        var found = rows.Where(r => chosen.Contains(r.E.Path)).ToList(); if (found.Count > 0) { Pick(found); if (pick is not null) _list.ScrollIntoView(found[0]); }
        if (again && pick is null) Scroller?.ScrollToVerticalOffset(at);
        if (focus || pick is not null && _w.Active == this && Keyboard.FocusedElement is not TextBox { IsReadOnly: false }) FocusList();
        Light(); Heads(); _w.Picked(this);
    }
    ScrollViewer? Scroller => VisualTreeHelper.GetChildrenCount(_list) > 0 ? (_list.Template.FindName("scroll", _list) as ScrollViewer) : null;
    void Bars() { long most = _rows.Count > 0 ? _rows.Max(r => r.Size) : 0; foreach (var r in _rows) r.Part = most > 0 && r.Size > 0 ? Math.Round((double)r.Size / most, 3) : 0; }

    /// <summary>The list shows remembered sizes at once; this counts the folders again, one by one, and gives up on huge ones.</summary>
    async void Recount()
    {
        if (_counting) { _countAgain = true; return; }
        _counting = true; var stop = _count.Token; var until = DateTime.UtcNow.AddSeconds(15); bool changed = false;
        do
        {
            _countAgain = false;
            foreach (var path in _rows.Where(r => r.IsFolder && !r.E.Link).Select(r => r.E.Path).ToList())
            {
                if (DateTime.UtcNow > until) break;
                var n = await Task.Run(() => Sizes.Worth(path) ? Sizes.Count(path, TimeSpan.FromSeconds(4), stop) : null); if (stop.IsCancellationRequested) return;
                if (n is { } s && _rows.Find(r => r.E.Path == path) is { } row && row.Size != s) { row.Size = s; changed = true; }   // the list may have been read again meanwhile
            }
        } while (_countAgain && DateTime.UtcNow < until);
        _counting = false; if (!changed) return; Bars();
        if (Sort == SortBy.Size && Order(_rows) is var sorted && !sorted.SequenceEqual(_rows)) Show(sorted, "", true, null); else _w.Picked(this);
    }
    List<Row> Order(List<Row> rows) { var by = rows.ToDictionary(r => r.E.Path); return Listing.Sort(rows.Select(r => r.E), Sort, Down, e => by[e.Path].Size).Select(e => by[e.Path]).ToList(); }
    public void SortOn(SortBy by, bool down) { Sort = by; Down = down; if (!Results) Show(Order(_rows), _empty.Text, true, null); Heads(); _w.Sorted(this); }
    void Heads() { foreach (var (by, b, t, name) in _heads) { bool on = by == Sort && !Results; t.Text = on ? name + (Down ? " ↓" : " ↑") : name; t.SetResourceReference(TextBlock.ForegroundProperty, on ? "Ink" : "Faint"); b.IsEnabled = !Results; } }

    /// <summary>Search results take the place of the folder until the search is cleared.</summary>
    public void ShowResults(List<Entry> found, string empty, bool again)
    {
        _stop.Cancel(); _loading = false; StopCounting(); _soon.Stop(); bool first = !Results; Results = true; if (first) ShowPath(false, true);
        Show(found.Select(e => new Row(e) { Size = e.IsFolder && !e.Link ? Sizes.Known(e.Path) ?? -1 : e.Size, Where = Places.Short(Path.GetDirectoryName(e.Path) ?? "") }).ToList(), empty, again, null);
        if (!again && _rows.Count > 0) Pick([_rows[0]]);   // after a file job nothing new gets chosen: the next key press could hit the wrong file
    }
    public void EndResults() { if (!Results) return; Results = false; _rows = []; _list.ItemsSource = null; ShowPath(false, true); Load(false); }

    // ---- the path line
    void ShowPath(bool edit, bool rebuild = false)
    {
        _path.Visibility = edit ? Visibility.Visible : Visibility.Collapsed; _crumbs.Visibility = edit ? Visibility.Collapsed : Visibility.Visible; if (!rebuild) return;
        _crumbs.Children.Clear(); if (Results) { var t = Make.Text("Found on all drives", 13, "Soft"); t.Margin = new(8, 0, 0, 0); _crumbs.Children.Add(t); return; }
        if (Folder.Length == 0) return;
        var parts = Places.Parts(Folder); double room = Math.Max(120, ActualWidth - 30); int from = parts.Count;   // as many of the last folders as fit
        foreach (var (name, _) in Enumerable.Reverse(parts)) { var m = Make.Text(name, 13); m.Measure(new(double.PositiveInfinity, 30)); room -= Math.Min(m.DesiredSize.Width, 220) + 30; if (room < 0 && from < parts.Count) break; from--; }
        if (from > 0) { Add("…", parts[from - 1].path, false); }
        for (int i = from; i < parts.Count; i++) Add(parts[i].name, parts[i].path, i == parts.Count - 1);
        void Add(string name, string path, bool last)
        {
            if (_crumbs.Children.Count > 0) { var a = Make.Text("›", 13, "Faint"); a.IsHitTestVisible = false; _crumbs.Children.Add(a); }
            var t = Make.Text(name, 13, last ? "Ink" : "Soft", last); t.MaxWidth = 220; var b = Make.Button(t, "Go to " + name, () => { if (last) EditPath(); else Go(path, parts[Math.Min(parts.Count - 1, parts.FindIndex(p => p.path == path) + 1)].path); }, false); b.Padding = new(7, 4, 7, 4); b.IsTabStop = false; _crumbs.Children.Add(b);
        }
    }
    public void EditPath() { if (Results) return; ShowPath(true); _path.Text = Folder; _path.Focus(); _path.SelectAll(); }
    void Typed()
    {
        var t = Environment.ExpandEnvironmentVariables(_path.Text.Trim().Trim('"')); ShowPath(false);
        if (t.Length == 2 && t[1] == ':') t += "\\";
        if (Path.IsPathFullyQualified(t) && Directory.Exists(t)) Go(Path.GetFullPath(t)); else if (Path.IsPathFullyQualified(t) && File.Exists(t)) Go(Path.GetDirectoryName(t)!, t); else _w.Say("There is no folder with that path.");
        FocusList();
    }

    // ---- choosing and dragging
    /// <summary>Moving the keyboard to a line can make Windows choose only that line; what was chosen is put back.</summary>
    public void FocusList() { if (App.Quiet) return; if (_list.SelectedItem is { } s) { _list.UpdateLayout(); if (_list.ItemContainerGenerator.ContainerFromItem(s) is ListBoxItem i) { var had = Chosen; i.Focus(); if (_list.SelectedItems.Count != had.Count) Pick(had); return; } } _list.Focus(); }
    public void Pick(IEnumerable<Row> rows) => _list.Choose(rows);
    public void PickAll() => _list.SelectAll();
    public void Light() { var cut = _w.CutNow; foreach (var r in _rows) r.Seen = cut.Contains(r.E.Path) ? .45 : 1; }
    public bool Lit { set { if (value) SetResourceReference(BorderBrushProperty, "Hover"); else BorderBrush = Brushes.Transparent; } }
    static Row? Under(object? source) { var d = source as DependencyObject; while (d is not null and not ListBoxItem) d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); return (d as ListBoxItem)?.DataContext as Row; }
    static bool OnBar(object? source) { var d = source as DependencyObject; while (d is not null) { if (d is System.Windows.Controls.Primitives.ScrollBar) return true; d = d is Visual ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d); } return false; }

    /// <summary>The pressed line as it is now: the list may have been read again since.</summary>
    Row? Pressed => _downOn is { } d ? _rows.Find(x => x.E.Path == d.E.Path) : null;
    void Press(object s, MouseButtonEventArgs e)
    {
        _down = null; _keepOthers = false; if (OnBar(e.OriginalSource)) return;
        var r = _downOn = Under(e.OriginalSource); if (r is null) { _list.UnselectAll(); _list.Focus(); return; }
        if (e.ClickCount == 2) { e.Handled = true; _w.Open(this, r.E); return; }
        _down = e.GetPosition(this);
        // pressing on one of several chosen files must not drop the others: it may be the start of a drag
        _toggle = Keyboard.Modifiers == ModifierKeys.Control; if ((Keyboard.Modifiers == ModifierKeys.None && _list.SelectedItems.Count > 1 || _toggle) && _list.SelectedItems.Contains(r)) { _keepOthers = true; e.Handled = true; _list.Focus(); }
    }
    void Release(object s, MouseButtonEventArgs e) { if (_keepOthers && Pressed is { } r) { if (_toggle) _list.SelectedItems.Remove(r); else Pick([r]); } _down = null; _keepOthers = false; }
    void Drag(object s, MouseEventArgs e)
    {
        if (_down is not { } p || e.LeftButton != MouseButtonState.Pressed || _downOn is null) return;
        var d = e.GetPosition(this) - p; if (Math.Abs(d.X) < 6 && Math.Abs(d.Y) < 6) return;
        _down = null; _keepOthers = false; if (Pressed is not { } r) return; if (!_list.SelectedItems.Contains(r)) Pick([r]);
        // what the other side says it did is not acted on: Driftdock never deletes because of a drag
        Own = true; try { DragDrop.DoDragDrop(_list, FileClip.Data(Selected.Select(x => x.Path).ToList(), false), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); } catch (System.Runtime.InteropServices.COMException) { } finally { Own = false; }
        _w.Say("");
    }

    /// <summary>True while files are being dragged out of this window.</summary>
    public static bool Own { get; private set; }

    /// <summary>What a drop here would do, as Windows does it: the same drive moves, another drive copies; Ctrl copies, Shift moves.</summary>
    /// <returns>No files when nothing can be dropped here</returns>
    public static (string[]? files, bool move) Plan(DragEventArgs e, string? to)
    {
        if (string.IsNullOrEmpty(to) || !e.Data.GetDataPresent(DataFormats.FileDrop) || e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files || FileWork.IntoItself(files, to)) return (null, false);
        bool can = (e.AllowedEffects & DragDropEffects.Move) != 0, ctrl = (e.KeyStates & DragDropKeyStates.ControlKey) != 0, shift = (e.KeyStates & DragDropKeyStates.ShiftKey) != 0;
        bool move = can && !ctrl && (shift || files.All(f => string.Equals(Path.GetPathRoot(f), Path.GetPathRoot(to), StringComparison.OrdinalIgnoreCase)));
        return move && files.All(f => FileWork.Same(Path.GetDirectoryName(f), to)) ? (null, false) : (files, move);
    }
    (string[]? files, bool move, string? to, Row? row) Aim(DragEventArgs e)
    {
        if (Under(e.OriginalSource) is { IsFolder: true } row) { var (f, m) = Plan(e, row.E.Path); return (f, m, row.E.Path, f is null ? null : row); }   // never quietly somewhere else than where the mouse is
        var to = Results ? null : Folder; var (files, move) = Plan(e, to); return (files, move, to, null);
    }
    void Over(object s, DragEventArgs e)
    {
        var (files, move, to, row) = Aim(e); e.Handled = true; e.Effects = files is null ? DragDropEffects.None : move ? DragDropEffects.Move : DragDropEffects.Copy; Mark(row, files is not null);
        _w.Say(files is null ? "" : $"{(move ? "Move" : "Copy")} {(files.Length == 1 ? Path.GetFileName(files[0]) : files.Length + " things")} to {Places.NameOf(to!)}   {(move ? "(Ctrl: copy)" : "(Shift: move)")}");
    }
    void Mark(Row? row, bool on) { if (_dropOn != row) { if (_dropOn is not null) _dropOn.Drop = false; if (row is not null) row.Drop = true; _dropOn = row; } if (on && row is null) SetResourceReference(BorderBrushProperty, "Accent"); else Lit = _w.Active == this && _w.Two; }
    void Dropped(object s, DragEventArgs e)
    {
        var (files, move, to, _) = Aim(e); e.Handled = true; Mark(null, false); _w.Say("");
        e.Effects = files is null ? DragDropEffects.None : _w.Take(files, to!, move);
    }
}

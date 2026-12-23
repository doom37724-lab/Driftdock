using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>One page of the open pill.</summary>
abstract class Tab(App app)
{
    protected App App { get; } = app;
    public abstract string Glyph { get; }
    public abstract string Name { get; }
    public abstract double Height { get; }
    public FrameworkElement View => _view ??= Build();
    FrameworkElement? _view;
    protected abstract FrameworkElement Build();
    public virtual void Shown() { }
    public virtual void Hidden() { }
    /// <summary>Typing on any page goes to search; a page that has its own box returns it here.</summary>
    public virtual TextBox? Box => null;
}

sealed class MusicTab(App app) : Tab(app)
{
    public override string Glyph => "\uE8D6"; public override string Name => "Music"; public override double Height => 188 + (_rows.Count == 0 ? 0 : 34 + 38 * Math.Min(5, _rows.Count));
    readonly Border _cover = Make.Picture(88, 14, null);
    readonly TextBlock _note = Make.Icon("\uE8D6", 30, "Faint"), _title = Make.Text("", 16, bold: true), _artist = Make.Text("", 13, "Accent"), _at = Make.Text("", 11.5, "Soft"), _left = Make.Text("", 11.5, "Soft"), _play = Make.Icon("\uE768", 24), _speaker = Make.Icon("\uE767", 14, "Soft");
    readonly Wave _wave = new(); readonly Slider _volume = new() { Maximum = 1, LargeChange = .05, SmallChange = .02, Width = 118 };
    readonly DispatcherTimer _beat = new(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(40) }, _slow = new() { Interval = TimeSpan.FromMilliseconds(700) };
    StackPanel _buttons = null!; bool _reading;
    readonly StackPanel _mix = new(), _apps = new(); readonly List<(string key, Slider bar, TextBlock level, TextBlock mute, Button b, Latest<float> set)> _rows = []; bool _asking, _on;

    /// <summary>One line per app that can make sound: its picture, name, volume and mute.</summary>
    void Row(AppSound a)
    {
        var g = Make.Columns(new(30), new(150), Make.Star(), new(44), GridLength.Auto); g.Height = 34; g.Margin = new(4, 2, 4, 2);
        if (a.Key.Length > 0) { var pic = Make.Image(null, 20); pic.HorizontalAlignment = HorizontalAlignment.Left; Load(pic, a.Key); g.Children.Add(pic.At(0, 0)); } else { var i = Make.Icon("\uE7F5", 16, "Soft"); i.HorizontalAlignment = HorizontalAlignment.Left; g.Children.Add(i.At(0, 0)); }
        var name = Make.Text(a.Name, 13); name.Margin = new(0, 0, 10, 0); g.Children.Add(name.At(0, 1));
        var bar = new Slider { Maximum = 1, LargeChange = .05, SmallChange = .02, VerticalAlignment = VerticalAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(bar, $"Volume of {a.Name}"); g.Children.Add(bar.At(0, 2));
        var level = Make.Text("", 12, "Soft"); level.HorizontalAlignment = HorizontalAlignment.Right; g.Children.Add(level.At(0, 3)); var icon = Make.Icon("\uE767", 14); var set = new Latest<float>(f => Mixer.Set(a.Key, f, f > 0 ? false : null));
        var b = Make.Button(icon, $"Mute or unmute {a.Name}", () => { bool m = icon.Text != "\uE74F"; Mark(icon, m); Task.Run(() => Mixer.Set(a.Key, null, m)); }, false); b.Padding = new(8, 5, 8, 5); b.Margin = new(6, 0, 0, 0); g.Children.Add(b.At(0, 4));
        bar.ValueChanged += (_, _) => { level.Text = $"{bar.Value * 100:0}%"; if (_reading) return; if (bar.Value > 0) Mark(icon, false); set.Do((float)bar.Value); };
        _rows.Add((a.Key, bar, level, icon, b, set)); _apps.Children.Add(g);
    }
    static void Mark(TextBlock icon, bool muted) { icon.Text = muted ? "\uE74F" : "\uE767"; icon.SetResourceReference(TextBlock.ForegroundProperty, muted ? "Faint" : "Ink"); }
    static async void Load(Image i, string target) => i.Source = await Task.Run(() => Icons.Get(target, 32));
    async void Mix()
    {
        if (_asking) return; _asking = true;
        try
        {
            var all = await Task.Run(Mixer.Read); if (!_on || _rows.Exists(r => r.bar.IsMouseCaptureWithin || r.set.Busy)) return;
            if (!all.Select(a => a.Key).SequenceEqual(_rows.Select(r => r.key), StringComparer.OrdinalIgnoreCase)) { _rows.Clear(); _apps.Children.Clear(); foreach (var a in all) Row(a); _mix.Visibility = all.Count > 0 ? Visibility.Visible : Visibility.Collapsed; App.Pill.Fit(); }
            _reading = true; for (int i = 0; i < all.Count; i++) { _rows[i].bar.Value = all[i].Level; _rows[i].level.Text = $"{all[i].Level * 100:0}%"; Mark(_rows[i].mute, all[i].Muted); } _reading = false;
        }
        finally { _asking = false; }
    }

    protected override FrameworkElement Build()
    {
        _cover.Child = _note;
        _buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        _buttons.Children.Add(Make.Button(Make.Icon("\uE892", 18), "Previous song", App.Media.Previous, false));
        _buttons.Children.Add(Make.Button(_play, "Play or pause", App.Media.Toggle, false));
        _buttons.Children.Add(Make.Button(Make.Icon("\uE893", 18), "Next song", App.Media.Next, false));
        var sound = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 6, 4, 0) };
        _speaker.Margin = new(0, 0, 8, 0); sound.Children.Add(_speaker); sound.Children.Add(_volume);
        System.Windows.Automation.AutomationProperties.SetName(_volume, "Volume");
        _volume.ValueChanged += (_, _) => { if (!_reading) Audio.SetLevel((float)_volume.Value); };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(16, 0, 14, 0) }; _artist.Margin = new(0, 3, 0, 0);
        words.Children.Add(_title); words.Children.Add(_artist);
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; right.Children.Add(_buttons); right.Children.Add(sound);
        var top = Make.Columns(GridLength.Auto, Make.Star(), GridLength.Auto);
        top.Children.Add(_cover.At(0, 0)); top.Children.Add(words.At(0, 1)); top.Children.Add(right.At(0, 2));
        var line = Make.Columns(new(42), Make.Star(), new(46)); line.Margin = new(0, 12, 0, 0);
        _left.HorizontalAlignment = HorizontalAlignment.Right;
        line.Children.Add(_at.At(0, 0)); line.Children.Add(_wave.At(0, 1)); line.Children.Add(_left.At(0, 2));
        var all = new StackPanel(); all.Children.Add(top); all.Children.Add(line);
        var head = Make.Text("Volume of each app", 12, "Faint"); head.Margin = new(6, 10, 0, 6); _mix.Children.Add(head); _mix.Children.Add(new ScrollViewer { Content = _apps, MaxHeight = 190, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); _mix.Visibility = Visibility.Collapsed; all.Children.Add(_mix);
        _wave.Moved += p => { if (App.Media.Now is { CanSeek: true } s) App.Media.Seek(s.Length * p); }; _wave.Dragged += Place;
        _beat.Tick += (_, _) => { _wave.Phase += .16; Place(); _wave.InvalidateVisual(); };
        _slow.Tick += (_, _) => { Volume(); Mix(); };
        return all;
    }
    public override void Shown() { App.Media.Changed += Refresh; Refresh(); Volume(); _on = true; Mix(); _slow.Start(); }
    public override void Hidden() { App.Media.Changed -= Refresh; _beat.Stop(); _slow.Stop(); _on = false; }

    void Volume()
    {
        if (_volume.IsMouseCaptureWithin) return;
        var l = Audio.Level; _reading = true; _volume.Value = l ?? 0; _reading = false; _volume.IsEnabled = l is not null;
        _speaker.Text = Audio.Muted == true || l is null or 0 ? "\uE74F" : "\uE767";
    }
    void Refresh()
    {
        var s = App.Media.Now; bool any = s is not null && s.Title.Length > 0;
        _title.Text = any ? s!.Title : "Nothing playing"; _artist.Text = any ? s!.Artist : "Start a song in Spotify or any other player";
        Make.Fill(_cover, App.Media.Cover); _note.Visibility = App.Media.Cover is null ? Visibility.Visible : Visibility.Collapsed;
        _play.Text = s?.Playing == true ? "\uE769" : "\uE768"; _buttons.IsEnabled = any;
        _wave.Height01 = s?.Playing == true ? 1 : .0; _beat.IsEnabled = s?.Playing == true;
        _wave.Free = s?.CanSeek == true; _wave.Cursor = s?.CanSeek == true ? Cursors.Hand : Cursors.Arrow;
        Place(); _wave.InvalidateVisual();
    }
    string _a = "", _b = "";
    void Place()
    {
        var s = App.Media.Now; var at = s?.Position(DateTimeOffset.Now) ?? default; bool known = s is not null && s.Length > TimeSpan.Zero;
        if (known && _wave.Held is { } h) at = s!.Length * h;   // while dragging, the times show where it would go
        _wave.Part = known ? at / s!.Length : 0;
        string a = known ? T(at) : "", b = known ? "-" + T(s!.Length - at) : "";
        if (a != _a) _at.Text = _a = a;   // only touch the text when it really changed
        if (b != _b) _left.Text = _b = b;
        static string T(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t:mm\\:ss}" : $"{(int)t.TotalMinutes}:{t:ss}";
    }
}

sealed class SearchTab(App app) : Tab(app)
{
    public override string Glyph => "\uE721"; public override string Name => "Search"; public override double Height => 344;
    readonly TextBox _box = new() { Tag = "Search apps and files", Padding = new(38, 10, 12, 10), FontSize = 14.5 };
    readonly StackPanel _list = new(); readonly TextBlock _head = Make.Text("Recent", 12, "Faint");
    readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromMilliseconds(170) };
    List<Found> _now = []; int _at, _turn;
    readonly System.Windows.Controls.Primitives.UniformGrid _sites = new() { Columns = 4, Margin = new(-3, 8, -3, 0) }; readonly TextBlock _tip = Make.Text("Type a website, like twitch.tv, and press its star to keep it here.", 12, "Faint");
    /// <summary>The favourite websites, above the recent files while nothing is typed.</summary>
    void Kept()
    {
        _sites.Children.Clear(); bool show = _box.Text.Trim().Length == 0 && !App.Store.Now.VideoMode; var all = App.Store.Now.Sites;
        _sites.Visibility = show && all.Count > 0 ? Visibility.Visible : Visibility.Collapsed; _tip.Visibility = show && all.Count == 0 ? Visibility.Visible : Visibility.Collapsed; if (!show) return;
        foreach (var w in all)
        {
            var row = Make.Columns(GridLength.Auto, Make.Star()); row.Children.Add(Make.Icon("\uE774", 14, "Accent").At(0, 0)); var t = Make.Text(w.Name, 12.5); t.Margin = new(8, 0, 0, 0); row.Children.Add(t.At(0, 1));
            var b = Make.Button(row, w.Name, () => Open(Search.Of(w))); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Background = Make.Brush("Field"); b.Padding = new(10, 7, 26, 7);
            var x = Make.Button(Make.Icon("\uE711", 8, "Soft"), $"Remove {w.Name} from favourites", () => { App.Favourite(w, false); Type(); }); x.Padding = new(6); x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new(0, 0, 3, 0);
            var g = new Grid { Margin = new(3, 0, 3, 6), Height = 32 }; g.Children.Add(b); g.Children.Add(x); _sites.Children.Add(g);
        }
    }
    /// <summary>How many files fit under the favourites.</summary>
    int Room => 7 - (App.Store.Now.VideoMode ? 0 : App.Store.Now.Sites.Count switch { 0 => 1, <= 4 => 1, _ => 3 });
    public override TextBox Box => _box;

    protected override FrameworkElement Build()
    {
        System.Windows.Automation.AutomationProperties.SetName(_box, "What to search for");
        var field = new Grid(); field.Children.Add(_box);
        var i = Make.Icon("\uE721", 15, "Soft"); i.HorizontalAlignment = HorizontalAlignment.Left; i.Margin = new(13, 0, 0, 0); i.IsHitTestVisible = false; field.Children.Add(i);
        _head.Margin = new(6, 10, 0, 4);
        var all = new StackPanel(); all.Children.Add(field); _tip.Margin = new(6, 10, 0, 0); all.Children.Add(_tip); all.Children.Add(_sites); all.Children.Add(_head); all.Children.Add(_list);
        _box.TextChanged += (_, _) => Type();
        _wait.Tick += (_, _) => { _wait.Stop(); Files(); };
        _box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is Key.Down or Key.Up && _now.Count > 0) { _at = (_at + (e.Key == Key.Down ? 1 : _now.Count - 1)) % _now.Count; Mark(); e.Handled = true; }
            else if (e.Key == Key.Enter && _at < _now.Count) { Open(_now[_at]); e.Handled = true; }
        };
        return all;
    }
    public override async void Shown()
    {
        _box.Clear(); Type();
        await Search.LoadApps();
        if (_box.Text.Length > 0) Type();
    }
    public override void Hidden() { _wait.Stop(); _turn++; Fill([]); _ = Task.Run(Driftdock.Files.Lists.Close); }

    async void Type()
    {
        int turn = ++_turn; _wait.Stop(); _at = 0; Kept();
        if (_box.Text.Trim().Length == 0)
        {
            _head.Text = App.Store.Now.VideoMode ? "Recent files are hidden in video mode" : "Recent files";
            var r = App.Store.Now.VideoMode ? [] : await Search.Recent(Room);
            if (turn == _turn) Fill(r);
            return;
        }
        _head.Text = "Results"; Fill(Search.Apps(_box.Text)); _wait.Start();
    }
    async void Files()
    {
        int turn = _turn; var words = _box.Text;
        var f = App.Store.Now.VideoMode ? [] : await Find(words);   // file names can be private
        if (turn != _turn) return;
        Fill([.. Search.Apps(words).Take(f.Count > 0 ? 4 : 7), .. f], keep: true);
        if (_now.Count == 0) _head.Text = "Nothing found";
    }
    /// <summary>Driftdock's own list when there is one, else the one Windows keeps.</summary>
    internal static async Task<List<Found>> Find(string words) =>
        await Task.Run(() => Driftdock.Files.Lists.Ready ? Driftdock.Files.Lists.Find(words, 7).ConvertAll(e => new Found(e.Name, System.IO.Path.GetDirectoryName(e.Path) ?? "", e.Path, false)) : null) ?? await Search.Files(words);
    void Fill(List<Found> items, bool keep = false)
    {
        _now = items.Take(7).ToList(); if (!keep || _at >= _now.Count) _at = 0;
        _list.Children.Clear();
        foreach (var f in _now)
        {
            var b = Line(f, () => Open(f)); b.Padding = new(9, 5, 9, 5); b.IsTabStop = false; _list.Children.Add(b);
            if (f.Site is not { } w) continue;
            bool kept = App.Store.Now.Sites.Exists(s => Sites.Same(s, w)), full = !kept && App.Store.Now.Sites.Count >= Sites.Most;
            var star = Make.Button(Make.Icon(kept ? "\uE735" : "\uE734", 14, kept ? "Accent" : "Soft"), kept ? "Remove from favourites" : full ? $"You have {Sites.Most} favourites already. Remove one first." : "Keep as a favourite", () => { App.Favourite(w, !kept); Fill(_now, true); }); star.IsEnabled = !full; star.Padding = new(7, 5, 7, 5); star.IsTabStop = false;
            var line = (Grid)b.Content; line.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); line.Children.Add(star.At(0, 3));
        }
        Mark();
    }
    /// <summary>One app or file: its icon, its name and where it is.</summary>
    internal static Button Line(Found f, Action click, double most = 330)
    {
        var row = Make.Columns(new(30), GridLength.Auto, Make.Star());
        var pic = Make.Image(null, 20); pic.HorizontalAlignment = HorizontalAlignment.Left; row.Children.Add(pic.At(0, 0)); if (f.Site is not null) row.Children.Add(Make.Icon("\uE774", 17, "Accent").At(0, 0)); else if (f.Answer is null) Load(pic, f.Target); else row.Children.Add(Make.Icon("\uE8EF", 17, "Accent").At(0, 0));
        var n = Make.Text(f.Name, 13.5); n.MaxWidth = most; row.Children.Add(n.At(0, 1));
        var w = Make.Text(f.Where, 11.5, "Faint"); w.Margin = new(12, 1, 0, 0); row.Children.Add(w.At(0, 2));
        var b = Make.Button(row, f.Name, click, false); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(10, 8, 10, 8); return b;
    }
    static async void Load(Image i, string target) => i.Source = await Task.Run(() => Icons.Get(target, 32));
    void Mark() { for (int i = 0; i < _list.Children.Count; i++) ((Button)_list.Children[i]).Background = i == _at && _box.Text.Length > 0 ? Make.Brush("Hover") : Brushes.Transparent; }
    void Open(Found f) { if (f.Answer is { } a) { Driftdock.Sys.Clips.Copy(a); App.Pill.CloseUp(true); return; } App.Pill.CloseUp(false); if (f.Site is { } w) { AppWindows.Start(w.Url); return; } if (!f.IsApp && System.IO.Directory.Exists(f.Target)) App.OpenFiles(f.Target); else App.Launch(f.Target); }
}

sealed class NotesTab(App app) : Tab(app)
{
    public override string Glyph => "\uE77F"; public override string Name => "Clipboard and reminders"; public override double Height => 344;
    readonly StackPanel _clips = new(), _reminders = new(); readonly WrapPanel _ask = new() { Margin = new(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    readonly TextBlock _empty = Make.Text("", 12.5, "Faint"), _none = Make.Text("", 12.5, "Faint");
    readonly TextBox _box = new() { Tag = "Pizza in 12 min", Padding = new(12, 9, 12, 9) };
    Button _clear = null!; string _text = "";
    public override TextBox? Box => _box.IsKeyboardFocusWithin ? _box : null;

    protected override FrameworkElement Build()
    {
        System.Windows.Automation.AutomationProperties.SetName(_box, "New reminder");
        _clear = Make.Button(Make.Text("Clear", 12, "Soft"), "Clear the clipboard list", App.Clips.Clear, false); _clear.Padding = new(8, 3, 8, 3); _clear.HorizontalAlignment = HorizontalAlignment.Right;
        var g = Make.Columns(Make.Star(1.15), new(18), Make.Star());
        foreach (var t in new[] { _empty, _none }) { t.TextWrapping = TextWrapping.Wrap; t.Margin = new(4, 8, 4, 0); }
        g.Children.Add(Side("Copied", _clear, _empty, _clips).At(0, 0));
        var right = Side("Reminders", null, _none, _reminders);
        _box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Add(); e.Handled = true; } };
        var top = new StackPanel { Margin = new(0, 0, 0, 2) }; top.Children.Add(_box); top.Children.Add(_ask); DockPanel.SetDock(top, Dock.Top); right.Children.Insert(1, top);
        g.Children.Add(right.At(0, 2)); g.Height = Height - 62;
        void When(string t, Func<DateTime, DateTime> f) { var b = Make.Button(Make.Text(t, 12), t, () => { Save(_text, f(DateTime.Now)); }, false); b.Background = Make.Brush("Field"); b.Padding = new(10, 5, 10, 5); b.Margin = new(0, 0, 6, 6); _ask.Children.Add(b); }
        When("10 min", n => n.AddMinutes(10)); When("30 min", n => n.AddMinutes(30)); When("1 hour", n => n.AddHours(1)); When("Tomorrow 9:00", n => n.Date.AddDays(1).AddHours(9));
        return g;
    }
    static DockPanel Side(string head, Button? extra, TextBlock empty, StackPanel list)
    {
        var d = new DockPanel(); var h = new Grid { Height = 28 }; var t = Make.Text(head, 12, "Faint"); t.Margin = new(4, 0, 0, 0); h.Children.Add(t); if (extra is not null) h.Children.Add(extra);
        DockPanel.SetDock(h, Dock.Top); d.Children.Add(h); DockPanel.SetDock(empty, Dock.Top); d.Children.Add(empty);
        d.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); return d;
    }
    public override void Shown() { App.Clips.Changed += Clips; App.Store.Changed += Clips; App.Store.Changed += Reminders; _box.Clear(); _ask.Visibility = Visibility.Collapsed; Clips(); Reminders(); }
    public override void Hidden() { App.Clips.Changed -= Clips; App.Store.Changed -= Clips; App.Store.Changed -= Reminders; _clips.Children.Clear(); _reminders.Children.Clear(); }

    void Clips()
    {
        _clips.Children.Clear(); var s = App.Store.Now; bool hide = s.VideoMode || !s.ClipboardOn; _clear.Visibility = !hide && App.Clips.All.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!s.VideoMode) foreach (var k in s.Kept) _clips.Children.Add(Row(Words(k), "Copy kept text", () => { Driftdock.Sys.Clips.Copy(k); App.Pill.CloseUp(true); }, () => App.Keep(k, false), "Stop keeping", kept: true));
        _empty.Text = s.VideoMode ? "Hidden in video mode" : !s.ClipboardOn ? "Clipboard list is off. You can switch it on in Settings." : App.Clips.All.Count == 0 ? "Copy something and it shows up here. Click it later to copy it again, or pin it to keep it." : "";
        _empty.Visibility = _empty.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        if (hide) return;
        foreach (var c in App.Clips.All.Where(c => c.Text is null || !s.Kept.Contains(c.Text)))
        {
            FrameworkElement what;
            if (c.Text is { } t) what = Words(t);
            else { var p = new Border { Height = 46, Width = Math.Min(160, 46.0 * c.Small!.PixelWidth / c.Small.PixelHeight), CornerRadius = new(6), HorizontalAlignment = HorizontalAlignment.Left }; Make.Fill(p, c.Small); what = p; }
            _clips.Children.Add(Row(what, "Copy again", () => { App.Clips.CopyBack(c); App.Pill.CloseUp(true); }, () => App.Clips.Remove(c),
                keep: c.Text is { Length: <= Driftdock.App.LongestKept } && s.Kept.Count < Driftdock.App.MostKept ? () => App.Keep(c.Text, true) : null));
        }
    }
    static TextBlock Words(string t) { var x = Make.Text(string.Join(" ", t[..Math.Min(t.Length, 300)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), 13); x.TextWrapping = TextWrapping.Wrap; x.MaxHeight = 36; return x; }
    static Grid Row(FrameworkElement what, string name, Action? click, Action remove, string removeName = "Remove", bool kept = false, Action? keep = null)
    {
        var g = new Grid { Margin = new(0, 0, 4, 3) };
        var b = Make.Button(what, name, click ?? (() => { }), click is not null); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(10, 7, keep is null ? 30 : 54, 7); b.Background = Make.Brush("Field"); b.IsHitTestVisible = click is not null; b.Focusable = click is not null;
        var x = Make.Button(Make.Icon(kept ? "\uE841" : "\uE711", kept ? 12 : 10, kept ? "Accent" : "Soft"), removeName, remove, kept); x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new(0, 0, 3, 0);
        g.Children.Add(b); g.Children.Add(x);
        if (keep is not null) { var k = Make.Button(Make.Icon("\uE718", 12, "Soft"), "Keep", keep); k.HorizontalAlignment = HorizontalAlignment.Right; k.VerticalAlignment = VerticalAlignment.Center; k.Margin = new(0, 0, 27, 0); g.Children.Add(k); }
        return g;
    }
    void Reminders()
    {
        _reminders.Children.Clear(); bool hide = App.Store.Now.VideoMode; var all = App.Store.Now.Reminders.OrderBy(r => r.Due).ToList();
        _none.Text = hide ? "Hidden in video mode" : all.Count == 0 ? "Type what and when: \u201Ccall mum at 6pm\u201D, \u201Cbins tomorrow 8:30\u201D, \u201Cvitamins every day at 9\u201D." : ""; _none.Visibility = _none.Text == "" ? Visibility.Collapsed : Visibility.Visible;
        if (hide) return;
        foreach (var r in all)
        {
            var t = new StackPanel(); t.Children.Add(Make.Text(r.Text, 13)); t.Children.Add(Make.Text(ReminderText.When(r.Due, DateTime.Now) + ReminderText.Often(r), 11.5, "Accent"));
            _reminders.Children.Add(Row(t, r.Text, null, () => App.RemoveReminder(r.Id)));
        }
    }
    void Add()
    {
        if (string.IsNullOrWhiteSpace(_box.Text)) return;
        if (ReminderText.ReadAll(_box.Text, DateTime.Now) is var (text, due, every)) Save(text, due, every);
        else { _text = _box.Text.Trim(); _ask.Visibility = Visibility.Visible; }   // no time in it: ask with one click
    }
    void Save(string text, DateTime due, Every every = Every.Once) { App.AddReminder(text, due, every); _box.Clear(); _ask.Visibility = Visibility.Collapsed; }
}

sealed class ControlsTab(App app) : Tab(app)
{
    public override string Glyph => "\uE9E9"; public override string Name => "Quick controls";
    /// <summary>As tall as the speakers need: one row or two.</summary>
    public override double Height { get { View.Measure(new(560, 400)); return 50 + View.DesiredSize.Height + 20; } }
    readonly Slider _volume = new() { Maximum = 1, LargeChange = .05, SmallChange = .02 }; readonly TextBlock _level = Make.Text("", 12.5, "Soft"), _speaker = Make.Icon("\uE767", 17), _mic = Make.Icon("\uE720", 17), _micText = Make.Text("", 13);
    readonly WrapPanel _speakers = new() { Margin = new(0, 10, 0, 8) }; Button _video = null!, _sleep = null!; TextBlock _sleepText = null!;
    readonly DispatcherTimer _slow = new() { Interval = TimeSpan.FromMilliseconds(600) }, _sure = new() { Interval = TimeSpan.FromSeconds(3) }; bool _reading; string _seen = "";
    LinkTile _blue = null!, _wifi = null!;
    readonly Slider _light = new() { Maximum = 100, LargeChange = 10, SmallChange = 5 }; readonly TextBlock _lightText = Make.Text("", 12.5, "Soft"); Grid _lightRow = null!; readonly Latest<int> _shine = new(Brightness.Set); bool _on;
    /// <summary>Asks the screen how bright it is. Screens that don't answer get no slider.</summary>
    async void Light()
    {
        int? v = null; try { v = await Task.Run(Brightness.Read); } catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
        if (!_on || _light.IsMouseCaptureWithin || _shine.Busy) return;
        _lightRow.Visibility = v is null ? Visibility.Collapsed : Visibility.Visible; if (v is { } p) { _reading = true; _light.Value = p; _lightText.Text = $"{p}%"; _reading = false; } App.Pill.Fit();
    }

    /// <summary>A switch with a small arrow beside it that opens Windows' own page for it.</summary>
    sealed class LinkTile : Grid
    {
        readonly TextBlock _text = Make.Text("", 11.5, "Soft"), _icon; readonly Button _b; readonly string _name; readonly DispatcherTimer _wait = new() { Interval = TimeSpan.FromSeconds(3) }; string _now = "";
        public LinkTile(string glyph, string name, string page, Action<LinkTile> click, Action<string> open)
        {
            _name = name; _icon = Make.Icon(glyph, 18); Margin = new(3, 0, 3, 0); ColumnDefinitions.Add(new()); ColumnDefinitions.Add(new() { Width = new(34) });
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 0, 0) }; words.Children.Add(Make.Text(name, 13)); words.Children.Add(_text);
            var row = Make.Columns(GridLength.Auto, Make.Star()); row.Children.Add(_icon.At(0, 0)); row.Children.Add(words.At(0, 1));
            _b = Make.Button(row, name, () => click(this), false); _b.HorizontalContentAlignment = HorizontalAlignment.Stretch; _b.Padding = new(14, 9, 34, 9); Grid.SetColumnSpan(_b, 2); Children.Add(_b);
            var more = Make.Button(Make.Icon("\uE76C", 10, "Soft"), name + " settings", () => open(page)); more.Padding = new(4); Children.Add(more.At(0, 1));
            _wait.Tick += (_, _) => { _wait.Stop(); _text.Text = _now; };
        }
        public void Show(LinkState s)
        {
            Visibility = s.Has ? Visibility.Visible : Visibility.Collapsed; _now = s.On is null ? "Switched off by Windows" : s.Text; if (!_wait.IsEnabled) _text.Text = _now;
            _b.Background = s.On == true ? new SolidColorBrush(((SolidColorBrush)Make.Brush("Accent")).Color) { Opacity = .38 } : Make.Brush("Field");
            System.Windows.Automation.AutomationProperties.SetName(_b, _name); System.Windows.Automation.AutomationProperties.SetHelpText(_b, _now);
        }
        /// <summary>A short message in place of the state. False when it was there already: the second press counts.</summary>
        public bool Say(string t) { if (_wait.IsEnabled && _text.Text == t) { Quiet(); return false; } _text.Text = t; _wait.Stop(); _wait.Start(); return true; }
        public void Quiet() { _wait.Stop(); _text.Text = _now; }
    }

    async void Blue(LinkTile t)
    {
        var l = App.Links; bool on = l.Bluetooth.On != true;
        // a Bluetooth mouse or keyboard would be gone at once, so turning it off while something is connected takes two presses
        if (!on && l.InUse > 0 && t.Say("Press again to turn off")) return;
        if (!await l.SetBluetooth(on)) t.Say("Windows didn't allow it");
    }
    async void Wifi(LinkTile t) { if (!await App.Links.SetWifi(App.Links.Wifi.On != true)) t.Say("Windows didn't allow it"); }
    void Page(string page) { App.Pill.CloseUp(false); App.Launch(page); }
    void Link() { _blue.Show(App.Links.Bluetooth); _wifi.Show(App.Links.Wifi); }
    void LinkSoon() => App.Dispatcher.BeginInvoke(Link);

    protected override FrameworkElement Build()
    {
        System.Windows.Automation.AutomationProperties.SetName(_volume, "Volume");
        var mute = Make.Button(_speaker, "Mute or unmute sound", () => { Audio.SetMuted(Audio.Muted != true); Read(); });
        var mic = new StackPanel { Orientation = Orientation.Horizontal }; _micText.Margin = new(9, 0, 4, 0); mic.Children.Add(_mic); mic.Children.Add(_micText);
        var micB = Make.Button(mic, "Microphone on or off", () => { App.ToggleMic(); Read(); }); micB.Background = Make.Brush("Field"); micB.Padding = new(12, 8, 12, 8); micB.Margin = new(16, 0, 0, 0);
        var row = Make.Columns(GridLength.Auto, Make.Star(), new(46), GridLength.Auto); _volume.Margin = new(8, 0, 8, 0); _volume.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(mute.At(0, 0)); row.Children.Add(_volume.At(0, 1)); row.Children.Add(_level.At(0, 2)); row.Children.Add(micB.At(0, 3));
        _volume.ValueChanged += (_, _) => { if (_reading) return; Audio.SetLevel((float)_volume.Value); Read(); };
        System.Windows.Automation.AutomationProperties.SetName(_light, "Brightness of the screen"); _light.Margin = new(8, 0, 8, 0); _light.VerticalAlignment = VerticalAlignment.Center;
        _lightRow = Make.Columns(new(33), Make.Star(), new(46)); _lightRow.Margin = new(0, 10, 0, 0); _lightRow.Visibility = Visibility.Collapsed; _lightRow.Children.Add(Make.Icon("\uE706", 17).At(0, 0)); _lightRow.Children.Add(_light.At(0, 1)); _lightRow.Children.Add(_lightText.At(0, 2));
        _light.ValueChanged += (_, _) => { if (_reading) return; _lightText.Text = $"{_light.Value:0}%"; _shine.Do((int)Math.Round(_light.Value)); };

        var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 5, Height = 74 };
        (Button, TextBlock) Tile(string glyph, string name, Action click)
        {
            var s = new StackPanel(); var i = Make.Icon(glyph, 19); var t = Make.Text(name, 11.5, "Soft"); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new(0, 7, 0, 0); s.Children.Add(i); s.Children.Add(t);
            var b = Make.Button(s, name, click, false); b.Background = Make.Brush("Field"); b.Margin = new(3, 0, 3, 0); tiles.Children.Add(b); return (b, t);
        }
        Tile("\uE7C5", "Screenshot", () => { App.Pill.CloseUp(false); AppWindows.Start("ms-screenclip:"); });
        (_video, _) = Tile("\uE714", "Video mode", () => { App.Store.Set(s => s with { VideoMode = !s.VideoMode }); Mark(); }); _video.ToolTip = "Hides your clipboard, files, reminders and window names while you record";
        Tile("\uE7C4", "App icons", () => { App.Pill.CloseUp(true); App.PeekTaskbar(); });
        Tile("\uE72E", "Lock", () => { App.Pill.CloseUp(false); Native.LockWorkStation(); });
        (_sleep, _sleepText) = Tile("\uE708", "Sleep", () =>   // two presses: sleeping by accident would stop whatever is running
        {
            if (!_sure.IsEnabled) { _sleepText.Text = "Press again"; _sure.Start(); return; }
            _sure.Stop(); _sleepText.Text = "Sleep"; App.Pill.CloseUp(false); Task.Run(() => Native.SetSuspendState(false, false, false));
        });
        _sure.Tick += (_, _) => { _sure.Stop(); _sleepText.Text = "Sleep"; };
        var links = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new(0, 0, 0, 8) }; _blue = new("\uE702", "Bluetooth", "ms-settings:bluetooth", Blue, Page); _wifi = new("\uE701", "Wi-Fi", "ms-settings:network-wifi", Wifi, Page); links.Children.Add(_blue); links.Children.Add(_wifi);
        var panel = Make.Button(Make.Text("Windows panel", 12.5), "Windows' own quick settings (Windows key + A)", () => { App.Pill.CloseUp(false); Native.Press(0x5B, 0x41); }); panel.Background = Make.Brush("Field"); panel.Margin = new(3, 0, 3, 0); links.Children.Add(panel);
        var all = new StackPanel(); all.Children.Add(row); all.Children.Add(_lightRow); all.Children.Add(new ScrollViewer { Content = _speakers, MaxHeight = 92, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }); all.Children.Add(links); all.Children.Add(tiles);
        _slow.Tick += (_, _) => Read();
        return all;
    }
    public override void Shown() { _seen = ""; _on = true; Read(); Mark(); Link(); Light(); App.Links.Changed += LinkSoon; App.Links.Read(); _slow.Start(); }
    public override void Hidden() { _on = false; App.Links.Changed -= LinkSoon; _blue.Quiet(); _wifi.Quiet(); _slow.Stop(); _sure.Stop(); if (_sleepText is not null) _sleepText.Text = "Sleep"; }
    void Mark() => _video.Background = App.Store.Now.VideoMode ? new SolidColorBrush(((SolidColorBrush)Make.Brush("Accent")).Color) { Opacity = .38 } : Make.Brush("Field");
    void Read()
    {
        var l = Audio.Level; bool off = Audio.Muted == true;
        if (!_volume.IsMouseCaptureWithin) { _reading = true; _volume.Value = l ?? 0; _reading = false; }
        _volume.IsEnabled = l is not null; _level.Text = l is null ? "" : off ? "Muted" : $"{l * 100:0}%"; _speaker.Text = off || l is null ? "\uE74F" : "\uE767";
        var m = Audio.MicMuted; _mic.Text = m == false ? "\uE720" : "\uF781"; _micText.Text = m is null ? "No microphone" : m.Value ? "Mic off" : "Mic on";
        var all = Audio.Speakers(); var key = string.Join("|", all.Select(s => s.Id + s.Current)); if (key == _seen) return; _seen = key;
        _speakers.Children.Clear();
        foreach (var s in all)
        {
            var t = Make.Text(s.Name, 12.5, s.Current ? "Ink" : "Soft"); t.MaxWidth = 240;
            var b = Make.Button(t, $"Play sound on {s.Name}", () => { Audio.Use(s.Id); Read(); }, false); b.Padding = new(12, 7, 12, 7); b.Margin = new(0, 0, 6, 6);
            b.Background = s.Current ? new SolidColorBrush(((SolidColorBrush)Make.Brush("Accent")).Color) { Opacity = .38 } : Make.Brush("Field"); _speakers.Children.Add(b);
        }
    }
}

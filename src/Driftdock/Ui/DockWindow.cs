using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>The bar at the bottom: Start, search, your apps, and the time.</summary>
sealed class DockWindow : GlassWindow
{
    const double BarH = 52, Gap = 6, WinH = 76;
    readonly App _app; readonly StackPanel _bar = new() { Orientation = Orientation.Horizontal, Height = BarH, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, Gap) }, _apps = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock _time = Make.Text("", 12.5), _date = Make.Text("", 11, "Soft"), _mic = Make.Icon("\uE720", 15, "Soft"), _battery = Make.Text("", 12, "Soft"), _net = Make.Icon("\uE839", 15, "Soft"), _blue = Make.Icon("\uE702", 14, "Soft");
    readonly Dictionary<string, Item> _items = new(StringComparer.OrdinalIgnoreCase); bool _first = true; nint _front;

    sealed class Item { public required string Target; public required Button Button; public required Border Dot; public List<nint> Windows = []; public bool Pinned; public ContextMenu? Menu; }

    public DockWindow(App app)
    {
        _app = app; Title = "Driftdock dock";
        var s = Make.Button(StartTiles(out var bounce), "Start", () => { bounce(); app.ToggleStart(true); }); s.Width = 42; s.Height = 42;
        s.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true; var m = new ContextMenu { PlacementTarget = s, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = -8 };
            m.Items.Add(Make.Item("Windows' own Start menu", () => Native.Press(0x5B))); m.Items.Add(Make.Item("Power user menu (Windows key + X)", () => Native.Press(0x5B, 0x58))); m.Items.Add(Make.Item(app.Store.Now.Graphics ? "Turn graphics off" : "Turn graphics on", () => app.Store.Set(x => x with { Graphics = !x.Graphics }))); m.Items.Add(Make.Item("Driftdock settings", app.OpenSettings));
            Native.SetForegroundWindow(Handle); m.IsOpen = true;
        };
        _bar.Children.Add(s);
        _bar.Children.Add(Tool("\uE721", "Search", () => app.Pill.Open(1), 17)); _bar.Children.Add(_apps); _bar.Children.Add(Line());
        _bar.Children.Add(Tool("\uE70E", "Small app icons (shows the Windows taskbar for a moment)", app.PeekTaskbar, 11, 28));
        var links = new StackPanel { Orientation = Orientation.Horizontal }; _blue.Margin = new(0, 0, 8, 0); links.Children.Add(_blue); links.Children.Add(_net);
        var link = Make.Button(links, "Bluetooth, Wi-Fi and sound", () => app.Pill.Open(PillWindow.QuickTab)); link.Height = 40; link.Padding = new(9, 8, 9, 8); _bar.Children.Add(link);
        var mic = Make.Button(_mic, "Microphone on or off", app.ToggleMic); mic.Width = 34; mic.Height = 40; _bar.Children.Add(mic);
        var sky = new StackPanel { Orientation = Orientation.Horizontal }; _degrees.Margin = new(6, 0, 0, 0); sky.Children.Add(_sky); sky.Children.Add(_degrees);
        _skyB = Make.Button(sky, "Weather", () => app.Pill.Open(PillWindow.WeatherTab)); _skyB.Height = 40; _skyB.Padding = new(8, 6, 8, 6); _skyB.Visibility = Visibility.Collapsed; _bar.Children.Add(_skyB);
        _battery.Margin = new(4, 0, 8, 0); _bar.Children.Add(_battery);
        var clock = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; _time.HorizontalAlignment = _date.HorizontalAlignment = HorizontalAlignment.Right; clock.Children.Add(_time); clock.Children.Add(_date);
        var c = Make.Button(clock, "Calendar and notifications", () => Native.Press(0x5B, 0x4E), false); c.Padding = new(9, 4, 9, 4); c.Margin = new(0, 0, 6, 0); _bar.Children.Add(c);
        ((FrameworkElement)_bar.Children[0]).Margin = new(6, 0, 0, 0);
        Content = _bar; _bar.SizeChanged += (_, _) => Fit(_first ? 0 : 240);
        SourceInitialized += (_, _) => { Minute(); Sky(); };
        MouseEnter += (_, _) => { _leave.Stop(); if (_over) return; _over = true; if (_tuck) Fit(220); }; MouseLeave += (_, _) => _leave.Start();
        _leave.Tick += (_, _) => { _leave.Stop(); _over = IsMouseOver; if (_tuck) Fit(260); };
    }

    readonly SkyPicture _sky = new(21); readonly TextBlock _degrees = Make.Text("", 12.5); readonly Button _skyB;
    /// <summary>The weather next to the clock. Gone when there is none, and in video mode.</summary>
    public void Sky()
    {
        var f = _app.Store.Now is { VideoMode: false, Weather: not null } ? _app.Weather.Now : null; _skyB.Visibility = f is null ? Visibility.Collapsed : Visibility.Visible; if (f is null) return;
        var words = $"{f.Words}, {f.Now}\u00B0"; _sky.Show(f.Sky, f.Light); _degrees.Text = $"{f.Now}\u00B0"; _skyB.ToolTip = words; System.Windows.Automation.AutomationProperties.SetHelpText(_skyB, words);
    }
    Button Tool(string glyph, string name, Action click, double size, double width = 42) { var b = Make.Button(Make.Icon(glyph, size), name, click); b.Width = width; b.Height = 42; return b; }
    /// <summary>Four tiles in the gradient. On a click they draw together and spring back out, one after the other.</summary>
    static UIElement StartTiles(out Action bounce)
    {
        var g = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Width = 21, Height = 21 }; var all = new List<(TranslateTransform go, ScaleTransform size, int i)>();
        for (int i = 0; i < 4; i++)
        {
            var go = new TranslateTransform(); var size = new ScaleTransform(); var both = new TransformGroup(); both.Children.Add(size); both.Children.Add(go);
            var t = new Border { CornerRadius = new(2.6), Margin = new(1.2), RenderTransformOrigin = new(.5, .5), RenderTransform = both }; t.SetResourceReference(Border.BackgroundProperty, "Tile" + i); g.Children.Add(t); all.Add((go, size, i));
        }
        bounce = () =>
        {
            foreach (var (go, size, i) in all)
            {
                var wait = TimeSpan.FromMilliseconds(new[] { 0, 28, 84, 56 }[i]);   // clockwise
                go.BeginAnimation(TranslateTransform.XProperty, Spring(0, i % 2 == 0 ? 2.6 : -2.6, 0, wait)); go.BeginAnimation(TranslateTransform.YProperty, Spring(0, i < 2 ? 2.6 : -2.6, 0, wait));
                size.BeginAnimation(ScaleTransform.ScaleXProperty, Spring(1, .74, 1, wait)); size.BeginAnimation(ScaleTransform.ScaleYProperty, Spring(1, .74, 1, wait));
            }
        };
        return g;
        static DoubleAnimationUsingKeyFrames Spring(double from, double mid, double to, TimeSpan wait)
        {
            var a = new DoubleAnimationUsingKeyFrames { BeginTime = wait };
            a.KeyFrames.Add(new EasingDoubleKeyFrame(from, TimeSpan.Zero)); a.KeyFrames.Add(new EasingDoubleKeyFrame(mid, TimeSpan.FromMilliseconds(110), new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            a.KeyFrames.Add(new EasingDoubleKeyFrame(to, TimeSpan.FromMilliseconds(420), new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .9 })); return a;
        }
    }
    static Border Line() => new() { Width = 1, Height = 22, Background = Make.Brush("Hover"), Margin = new(7, 0, 5, 0) };
    bool _tuck, _over, _away; readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(600) };
    /// <summary>Leaves only a thin line at the bottom edge until the mouse gets there.</summary>
    public void Tuck(bool on) { if (_tuck == on) return; _tuck = on; Fit(260); }

    int _inset;
    /// <summary>Real pixels to stay above the bottom: the taskbar's height when it is kept.</summary>
    public int Inset { set { if (_inset == value) return; _inset = value; Arrange(); } }
    /// <summary>The same, in the units windows use.</summary>
    public double Lift => _inset / Scale;
    protected override bool ActiveOnClick => true;
    protected override Rect Place() => new(0, SystemParameters.PrimaryScreenHeight - WinH - _inset / Scale, SystemParameters.PrimaryScreenWidth, WinH);
    protected override void Ready() { UpdateLayout(); Fit(0); _first = false; }
    void Fit(int ms)
    {
        bool away = _tuck && !_over; if (away != _away) { _away = away; _bar.IsHitTestVisible = !away; Make.Fade(_bar, away ? 0 : 1, 140); }
        if (away) { Shape(new((SystemParameters.PrimaryScreenWidth - 120) / 2, WinH - 6, 120, 6), 3, ms); return; }
        if (_bar.ActualWidth > 0) Shape(new((SystemParameters.PrimaryScreenWidth - _bar.ActualWidth) / 2, WinH - Gap - BarH, _bar.ActualWidth, BarH), 17, ms);
    }

    /// <summary>The waves behind the icons, while a song plays.</summary>
    public void Wave(IReadOnlyList<float>? v) { if (Shown && !_away || v is null) Waves(v); }

    public void Minute()
    {
        var n = DateTime.Now; _time.Text = n.ToShortTimeString(); _date.Text = n.ToShortDateString();
        var m = Audio.MicMuted; _mic.Text = m == false ? "\uE720" : "\uF781"; ((Button)_mic.Parent).Visibility = m is null ? Visibility.Collapsed : Visibility.Visible;
        var l = _app.Links; _net.Text = l.Glyph; _blue.Visibility = l.Bluetooth.On == true ? Visibility.Visible : Visibility.Collapsed; _blue.SetResourceReference(TextBlock.ForegroundProperty, l.InUse > 0 ? "Accent" : "Soft");
        bool has = Native.GetSystemPowerStatus(out var p) && (p.Battery & 128) == 0 && p.Percent <= 100;
        _battery.Visibility = has ? Visibility.Visible : Visibility.Collapsed; if (has) _battery.Text = $"{p.Percent}%";
    }

    /// <summary>Pinned apps first, in their own order, then the other open apps in the order they were opened.</summary>
    public void Refresh(List<OpenApp> open)
    {
        var pins = _app.Pins; _front = _app.LastFront;
        var want = pins.Select(p => p.Target).ToList();
        want.AddRange(_items.Keys.Where(k => !want.Contains(k, StringComparer.OrdinalIgnoreCase) && open.Exists(o => AppWindows.Same(o.Target, k))));
        want.AddRange(open.Select(o => o.Target).Where(t => !want.Contains(t, StringComparer.OrdinalIgnoreCase)));
        foreach (var gone in _items.Keys.Where(k => !want.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList()) { _apps.Children.Remove(_items[gone].Button); _items.Remove(gone); }
        for (int i = 0; i < want.Count; i++)
        {
            if (!_items.TryGetValue(want[i], out var it)) { it = New(want[i]); _items[want[i]] = it; _apps.Children.Insert(Math.Min(i, _apps.Children.Count), it.Button); }
            else if (_apps.Children.IndexOf(it.Button) != i) { _apps.Children.Remove(it.Button); _apps.Children.Insert(Math.Min(i, _apps.Children.Count), it.Button); }
            it.Windows = open.Find(o => AppWindows.Same(o.Target, want[i]))?.Windows ?? []; it.Pinned = i < pins.Count;
            bool here = it.Windows.Contains(_front); it.Dot.Opacity = it.Windows.Count == 0 ? 0 : 1;
            double w = here ? 16 : it.Windows.Count > 1 ? 9 : 5; if (it.Dot.Width != w) it.Dot.BeginAnimation(WidthProperty, new DoubleAnimation(w, TimeSpan.FromMilliseconds(160)));
            it.Dot.SetResourceReference(Border.BackgroundProperty, here ? "Accent" : "Soft");
        }
    }

    Item New(string target)
    {
        var pic = Make.Image(null, 28); pic.RenderTransformOrigin = new(.5, 1); var size = new ScaleTransform(); pic.RenderTransform = size;
        var dot = new Border { Width = 5, Height = 3, CornerRadius = new(1.5), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 1) };
        var g = new Grid { Width = 44, Height = 46 }; g.Children.Add(pic); g.Children.Add(dot); pic.Margin = new(0, 0, 0, 3);
        Item? it = null; var name = AppWindows.Name(target); var b = Make.Button(g, name, () => Click(it!)); b.Padding = new(0); b.Margin = new(1, 0, 1, 0); b.Height = 48;
        it = new Item { Target = target, Button = b, Dot = dot };
        void Grow(double to) { var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(130)) { EasingFunction = new QuadraticEase() }; size.BeginAnimation(ScaleTransform.ScaleXProperty, a); size.BeginAnimation(ScaleTransform.ScaleYProperty, a); }
        b.MouseEnter += (_, _) => Grow(1.14); b.MouseLeave += (_, _) => Grow(1);
        b.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) _app.Launch(it.Target); };
        b.MouseRightButtonUp += (_, e) => { e.Handled = true; Menu(it, false); };
        Load(pic, target); return it;
    }
    static async void Load(Image i, string target) { i.Source = await Task.Run(() => Icons.Get(target, 64)); }

    void Click(Item it)
    {
        var front = _app.LastFront;   // the window that was in front before this click
        if (it.Windows.Count == 0) _app.Launch(it.Target);
        else if (it.Windows.Count > 1) Menu(it, true);
        else if (it.Windows[0] == front && !Native.IsIconic(front)) AppWindows.Minimize(front);
        else AppWindows.Show(it.Windows[0]);
    }
    void Menu(Item it, bool onlyWindows)
    {
        var m = new ContextMenu { PlacementTarget = it.Button, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = -8 };
        int n = 1; foreach (var h in it.Windows.Take(12)) { var t = Native.Title(h); t = _app.Store.Now.VideoMode ? $"Window {n++}" : t.Length > 60 ? t[..57] + "..." : t; m.Items.Add(Make.Item(t.Replace("_", "__"), () => AppWindows.Show(h))); }
        if (!onlyWindows)
        {
            if (it.Windows.Count > 0) m.Items.Add(new Separator { Height = 1, Margin = new(8, 4, 8, 4), Background = Make.Brush("Hover") });
            m.Items.Add(Make.Item(it.Windows.Count > 0 ? "Open another" : "Open", () => _app.Launch(it.Target)));
            m.Items.Add(Make.Item(it.Pinned ? "Remove from dock" : "Keep in dock", () => _app.Pin(it.Target, !it.Pinned)));
            if (it.Windows.Count > 0) m.Items.Add(Make.Item(it.Windows.Count > 1 ? "Close all windows" : "Close", () => it.Windows.ForEach(AppWindows.Close)));
            // for a program that hangs or won't close: the same as "End task" in Windows
            if (it.Windows.Count > 0 && !AppWindows.Kept(AppWindows.NameOf(it.Windows[0]))) m.Items.Add(Make.Item("End task", () => AppWindows.End(it.Windows.ToList())));
        }
        // a menu only closes on a click elsewhere when its window has the keyboard
        Native.SetForegroundWindow(Handle); it.Menu = m; m.IsOpen = true;
    }
}

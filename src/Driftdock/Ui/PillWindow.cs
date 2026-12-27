using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>The pill at the top: a thin handle over maximized windows, a small pill, a reminder, or the open panel.</summary>
sealed class PillWindow : GlassWindow
{
    enum Look { Tucked, Small, Note, Open }
    /// <summary>Where the pages are, for buttons elsewhere that open one.</summary>
    public const int QuickTab = 4, WeatherTab = 5;
    const double W = 660, H = 460, PanelW = 600, Gap = 8;
    readonly App _app; readonly Tab[] _tabs; int _tab; Look _look = Look.Small; bool _tuck, _over; nint _before;
    readonly Grid _small = new() { Height = 34, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, Gap, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.Hand, Background = Brushes.Transparent };
    readonly Grid _open = new() { Width = PanelW, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, Gap, 0, 0), Opacity = 0, Visibility = Visibility.Collapsed };
    readonly Grid _note = new() { Width = 400, Height = 62, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, Gap, 0, 0), Opacity = 0, Visibility = Visibility.Collapsed };
    readonly Border _cover = Make.Picture(22, 6, null); readonly TextBlock _title = Make.Text("", 13, bold: true), _noteText = Make.Text("", 14, bold: true);
    readonly System.Windows.Shapes.Ellipse _video = new() { Width = 7, Height = 7, Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly ContentControl _page = new() { Focusable = false, Margin = new(20, 50, 20, 12) }; readonly List<(Button b, TextBlock i)> _heads = []; readonly Border _dot = new() { Width = 5, Height = 5, CornerRadius = new(2.5), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 42, 0, 0), RenderTransform = new TranslateTransform() };
    readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(700) };
    Reminder? _reminder;
    readonly BeatBars _bars = new() { Margin = new(10, 0, 0, 0), Visibility = Visibility.Collapsed }; readonly DispatcherTimer _dance = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };

    public bool IsOpen => _look == Look.Open;

    public PillWindow(App app)
    {
        _app = app; Title = "Driftdock"; _tabs = [new MusicTab(app), new SearchTab(app), new FilesTab(app), new NotesTab(app), new ControlsTab(app), new WeatherTab(app)];
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(6, 0, 14, 0) };
        _video.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent"); _cover.Margin = new(0, 0, 9, 0); _title.MaxWidth = 250;
        row.Children.Add(_cover); row.Children.Add(_video); row.Children.Add(_title); row.Children.Add(_bars); _small.Children.Add(row); row.SizeChanged += (_, _) => { if (_look == Look.Small) Show(Look.Small, 220); };   // always as wide as its words
        _small.MouseLeftButtonUp += (_, _) => Open();
        System.Windows.Automation.AutomationProperties.SetName(_small, "Open Driftdock");

        var heads = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 7, 0, 0) };
        for (int n = 0; n < _tabs.Length; n++) { int me = n; var i = Make.Icon(_tabs[n].Glyph, 16, "Soft"); var b = Make.Button(i, _tabs[n].Name, () => Go(me)); b.Width = 46; b.Height = 33; b.Margin = new(2, 0, 2, 0); heads.Children.Add(b); _heads.Add((b, i)); }
        var gear = Make.Button(Make.Icon("\uE713", 15, "Soft"), "Settings", () => { CloseUp(false); _app.OpenSettings(); }); gear.HorizontalAlignment = HorizontalAlignment.Right; gear.VerticalAlignment = VerticalAlignment.Top; gear.Margin = new(0, 7, 12, 0); gear.Width = 36; gear.Height = 33;
        _dot.SetResourceReference(Border.BackgroundProperty, "Accent");
        _open.Children.Add(heads); _open.Children.Add(gear); _open.Children.Add(_dot); _open.Children.Add(_page);

        var say = Make.Columns(new(48), Make.Star(), GridLength.Auto, GridLength.Auto); var bell = Make.Icon("\uEA8F", 19, "Accent"); say.Children.Add(bell.At(0, 0)); say.Children.Add(_noteText.At(0, 1));
        var later = Make.Button(Make.Text("+10 min", 12.5, "Soft"), "Remind me again in 10 minutes", () => Answer(true), false); var done = Make.Button(Make.Text("Done", 12.5), "Done", () => Answer(false), false); done.Background = Make.Brush("Field");
        later.Padding = done.Padding = new(12, 8, 12, 8); done.Margin = new(4, 0, 12, 0); say.Children.Add(later.At(0, 2)); say.Children.Add(done.At(0, 3)); _note.Children.Add(say);

        var all = new Grid(); all.Children.Add(_small); all.Children.Add(_note); all.Children.Add(_open); Content = all;
        MouseEnter += (_, _) => { _over = true; _leave.Stop(); if (_look is Look.Tucked or Look.Small) Show(Look.Small, 220); };
        MouseLeave += (_, _) => { _over = false; _leave.Start(); };
        MouseLeftButtonUp += (_, _) => { if (_look == Look.Tucked) Open(); };
        _leave.Tick += (_, _) => { _leave.Stop(); if (_look == Look.Small) Show(Rest, 260); };
        Deactivated += (_, _) => CloseUp(false);
        PreviewKeyDown += Keys;
        PreviewTextInput += (_, e) => { if (IsOpen && System.Windows.Input.Keyboard.FocusedElement is not TextBox && !string.IsNullOrWhiteSpace(e.Text) && !char.IsControl(e.Text[0])) { Go(1); var b = _tabs[1].Box!; b.Text = e.Text; b.CaretIndex = b.Text.Length; b.Focus(); e.Handled = true; } };
        _dance.Tick += (_, _) => { if (Dancing) _bars.Step(); else _dance.Stop(); };
        app.Media.Changed += Words; app.Store.Changed += Words;
    }

    Look Rest => _reminder is not null ? Look.Note : _tuck && !_over ? Look.Tucked : Look.Small;
    protected override Rect Place() => new(Math.Round((SystemParameters.PrimaryScreenWidth - W) / 2), 0, W, H);
    protected override void Ready() { Words(); Show(_look == Look.Open ? Look.Open : Rest, 0); }

    /// <summary>A maximized window is in front: get small, so its tabs and title stay free.</summary>
    public void Tuck(bool on) { if (_tuck == on) return; _tuck = on; if (_look is Look.Tucked or Look.Small) Show(Rest, 260); }

    bool Song => _app.Media.Now is { Playing: true } s && s.Title.Length > 0;
    bool Dancing => Song && _app.Store.Now is { MusicBars: true, Graphics: true } && _look == Look.Small && Shown;
    /// <summary>Starts the little bars when a song plays and they can be seen. They stop by themselves.</summary>
    public void Dance() { if (Dancing != _dance.IsEnabled) _dance.IsEnabled = Dancing; }
    /// <summary>The open page became taller or shorter.</summary>
    public void Fit() { if (IsOpen && _tabs[_tab].Height is var h && Math.Abs(h - VisibleShape.Height) > .5) Show(Look.Open, 220); }

    string _said = "";
    /// <summary>The song, or the time when nothing plays.</summary>
    public void Words()
    {
        var s = _app.Media.Now; bool song = Song;
        _title.Text = song ? s!.Title : DateTime.Now.ToShortTimeString();
        _cover.Visibility = song ? Visibility.Visible : Visibility.Collapsed; if (song) Make.Fill(_cover, _app.Media.Cover);
        _bars.Visibility = song && _app.Store.Now is { MusicBars: true, Graphics: true } ? Visibility.Visible : Visibility.Collapsed; Dance();
        _video.Visibility = _app.Store.Now.VideoMode ? Visibility.Visible : Visibility.Collapsed;
        ((StackPanel)_small.Children[0]).Margin = new(song ? 6 : 18, 0, song ? 14 : 18, 0);
        var now = _title.Text + song + _app.Store.Now.VideoMode; if (now == _said) return; _said = now;
        if (_look == Look.Small) Show(Look.Small, 260);
    }

    void Show(Look l, int ms)
    {
        bool from = _look != l; _look = l; double r, w, h, y = Gap;
        if (l == Look.Open) { w = PanelW; h = _tabs[_tab].Height; r = 26; }
        else if (l == Look.Note) { w = 400; h = 62; r = 24; }
        else if (l == Look.Tucked) { w = 120; h = 6; r = 3; y = 0; }
        else { _small.Visibility = Visibility.Visible; _small.Measure(new(W, 100)); w = Math.Max(76, _small.DesiredSize.Width) + (_over ? 10 : 0); h = 34 + (_over ? 2 : 0); r = 18; }
        Shape(new((W - w) / 2, y, w, h), r, ms);
        if (!from && ms > 0) return;
        Part(_small, l == Look.Small); Part(_note, l == Look.Note); Part(_open, l == Look.Open);
        void Part(UIElement e, bool on)
        {
            e.IsHitTestVisible = on;
            if (on) { e.Visibility = Visibility.Visible; Make.Fade(e, 1, ms == 0 ? 0 : 170, ms == 0 ? 0 : 70); }
            else if (e.Visibility == Visibility.Visible) { Make.Fade(e, 0, ms == 0 ? 0 : 90); var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(130) }; t.Tick += (_, _) => { t.Stop(); if (!e.IsHitTestVisible) e.Visibility = Visibility.Collapsed; }; t.Start(); }
        }
    }

    /// <summary>For the picture script: goes to the next page each time, without ever touching the keyboard.</summary>
    public void NextPicture() { if (!IsOpen) Open(0); else if (_tab < _tabs.Length - 1) Go(_tab + 1); else { CloseUp(false); _app.ToggleStart(false); } }

    public void Toggle() { if (IsOpen) CloseUp(true); else Open(); }
    public void Open(int tab = -1)
    {
        if (tab >= 0 && IsOpen) { Go(tab); return; }
        if (IsOpen || !Shown) return;
        _before = Native.GetForegroundWindow(); Native.GetWindowThreadProcessId(_before, out var pid); if (pid == Environment.ProcessId) _before = _app.LastFront; _leave.Stop();   // from the dock: back to the app, not to the dock
        if (tab >= 0) _tab = tab;
        Page(); Show(Look.Open, 380);
        if (App.Quiet) return;
        Keyboard(true); Activate(); Native.SetForegroundWindow(Handle); FocusPage();
    }
    (DateTime at, int tab) _closed; public double SinceClosed => (DateTime.UtcNow - _closed.at).TotalMilliseconds;
    /// <summary>For the buttons on the dock: the press already closed an open page, and must not open it again.</summary>
    public void FromDock(int tab) { if (_closed.tab != tab || DateTime.UtcNow - _closed.at > TimeSpan.FromMilliseconds(350)) Open(tab); }
    /// <summary>For a key on another device: opens a page, and closes it when it is open already.</summary>
    public void Flip(int tab) { if (IsOpen && _tab == tab) CloseUp(true); else Open(tab); }
    /// <param name="back">Give the keyboard back to the window that had it before</param>
    public void CloseUp(bool back)
    {
        if (!IsOpen) return;
        _closed = (DateTime.UtcNow, _tab); _tabs[_tab].Hidden(); _over = IsMouseOver; Show(Rest, 300); Keyboard(false);
        if (back && !App.Quiet && _before != 0 && Native.IsWindow(_before)) Native.SetForegroundWindow(_before);
        _app.Look(); _app.TidySoon();
    }
    void Go(int n) { if (n == _tab && _page.Content is not null && IsOpen) return; if (_page.Content is not null) _tabs[_tab].Hidden(); _tab = n; Page(); Show(Look.Open, 260); FocusPage(); }
    void Page()
    {
        var t = _tabs[_tab]; _page.Content = t.View; t.Shown();
        t.View.Opacity = 0; Make.Fade(t.View, 1, 160);
        for (int i = 0; i < _heads.Count; i++) _heads[i].i.SetResourceReference(TextBlock.ForegroundProperty, i == _tab ? "Ink" : "Soft");
        double x = PanelW / 2 - _tabs.Length * 25 + _tab * 50 + 25 - 2.5;
        ((TranslateTransform)_dot.RenderTransform).BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(x, TimeSpan.FromMilliseconds(200)) { EasingFunction = new System.Windows.Media.Animation.CubicEase() });
    }
    void FocusPage() { if (App.Quiet) return; if (_tab == 1) Dispatcher.BeginInvoke(() => _tabs[1].Box!.Focus(), DispatcherPriority.Input); else _heads[_tab].b.Focus(); }
    void Keys(object s, KeyEventArgs e)
    {
        if (!IsOpen) return;
        bool ctrl = (System.Windows.Input.Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (System.Windows.Input.Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        if (e.Key == Key.Escape) { CloseUp(true); e.Handled = true; }
        else if (ctrl && e.Key == Key.Tab) { Go((_tab + (shift ? _tabs.Length - 1 : 1)) % _tabs.Length); e.Handled = true; }
        else if (ctrl && e.Key is >= Key.D1 and <= Key.D6) { Go(e.Key - Key.D1); e.Handled = true; }
    }

    /// <summary>A reminder is due. It shows itself without taking the keyboard, and stays until it's answered.</summary>
    public bool Say(Reminder r)
    {
        if (_reminder is not null || IsOpen || !Shown) return false;
        _reminder = r; _noteText.Text = _app.Store.Now.VideoMode ? "Reminder" : r.Text; Show(Look.Note, 340); System.Media.SystemSounds.Asterisk.Play(); return true;
    }
    void Answer(bool later)
    {
        if (_reminder is not { } r) return; _reminder = null;
        _app.Answered(r); if (later) _app.AddReminder(r.Text, DateTime.Now.AddMinutes(10));
        Show(Rest, 280);
    }
}

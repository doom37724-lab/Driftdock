using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>A small drawn picture of the sky.</summary>
sealed class SkyPicture : FrameworkElement
{
    static readonly Brush Sun = Ink(255, 201, 74), Moon = Ink(214, 222, 245), Cloud = Ink(226, 232, 242), Dark = Ink(170, 182, 203); static readonly Pen Ray = Line(Sun, 1.7), Raindrop = Line(Ink(98, 180, 255), 1.8), Mist = Line(Ink(190, 200, 216), 1.8);
    static readonly Geometry Puff = Shape("M7,17 A4.5,4.5 0 0 1 7.3,8 A6,6 0 0 1 18.6,9.2 A4,4 0 0 1 18.5,17 Z"), Crescent = Shape("M15.5,3.5 A8.5,8.5 0 1 0 20.5,15.5 A7,7 0 0 1 15.5,3.5 Z"), Bolt = Shape("M12.8,13.5 L9.4,18.6 L11.8,18.6 L10.8,22.6 L15,17 L12.5,17 L14,13.5 Z");
    static Brush Ink(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }
    static Pen Line(Brush b, double w) { var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; p.Freeze(); return p; }
    static Geometry Shape(string s) { var g = Geometry.Parse(s); g.Freeze(); return g; }
    Skies _sky; bool _light = true;
    public SkyPicture(double size) { Width = Height = size; VerticalAlignment = VerticalAlignment.Center; HorizontalAlignment = HorizontalAlignment.Center; }
    public SkyPicture Show(Skies sky, bool light = true) { _sky = sky; _light = light; InvalidateVisual(); return this; }

    protected override void OnRender(DrawingContext d)
    {
        d.PushTransform(new ScaleTransform(ActualWidth / 24, ActualHeight / 24));
        if (_sky == Skies.Clear) Light(d, 12, 12, 1);
        else
        {
            if (_sky == Skies.Partly) Light(d, 16.5, 7.5, .68);
            bool wet = _sky is Skies.Rain or Skies.Snow or Skies.Storm or Skies.Fog;
            d.PushTransform(new TranslateTransform(-.3, wet ? -2.5 : 2)); d.DrawGeometry(_sky is Skies.Storm or Skies.Rain ? Dark : Cloud, null, Puff); d.Pop();
            if (_sky == Skies.Rain) foreach (var x in new[] { 8.0, 12.5, 17 }) d.DrawLine(Raindrop, new(x, 17.5), new(x - 1.6, 21.5));
            if (_sky == Skies.Snow) foreach (var (x, y) in new[] { (7.5, 18.0), (12.5, 18.0), (17.5, 18.0), (10, 21.5), (15, 21.5) }) d.DrawEllipse(Brushes.White, null, new(x, y), 1.15, 1.15);
            if (_sky == Skies.Storm) d.DrawGeometry(Sun, null, Bolt);
            if (_sky == Skies.Fog) { d.DrawLine(Mist, new(5, 18), new(19, 18)); d.DrawLine(Mist, new(7.5, 21.5), new(16.5, 21.5)); }
        }
        d.Pop();
    }
    void Light(DrawingContext d, double x, double y, double size)
    {
        d.PushTransform(new MatrixTransform(size, 0, 0, size, x - 12 * size, y - 12 * size));
        if (!_light) d.DrawGeometry(Moon, null, Crescent);
        else { d.DrawEllipse(Sun, null, new(12, 12), 5, 5); for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4, c = Math.Cos(a), s = Math.Sin(a); d.DrawLine(Ray, new(12 + c * 7.6, 12 + s * 7.6), new(12 + c * 10.2, 12 + s * 10.2)); } }
        d.Pop();
    }
}

/// <summary>The weather for the owner's ZIP code. Until one is typed, only the box to type it in.</summary>
sealed class WeatherTab(App app) : Tab(app)
{
    public override string Glyph => "\uE753"; public override string Name => "Weather"; public override double Height => _asking ? 196 : 262;
    readonly TextBox _box = new() { Tag = "ZIP code", Padding = new(12, 10, 12, 10), FontSize = 14.5, MaxLength = 60 };
    readonly TextBlock _about = Make.Text("", 12.5, "Soft"), _temp = Make.Text("", 42), _words = Make.Text("", 15, bold: true), _more = Make.Text("", 12.5, "Soft"), _place = Make.Text("", 12.5, "Accent");
    readonly SkyPicture _sky = new(64); readonly System.Windows.Controls.Primitives.UniformGrid _days = new() { Rows = 1, Height = 98, Margin = new(0, 10, 0, 0) };
    readonly StackPanel _ask = new(), _show = new(); Button _go = null!, _back = null!; bool _asking = true, _busy;
    public override TextBox? Box => _box.IsKeyboardFocusWithin ? _box : null;
    const string Hint = "Type your ZIP code, or a town, to see the weather here and on the dock. Only that place is sent, to the free weather service Open-Meteo, and it is saved on this PC.";

    protected override FrameworkElement Build()
    {
        System.Windows.Automation.AutomationProperties.SetName(_box, "ZIP code"); _about.TextWrapping = TextWrapping.Wrap; _about.Margin = new(4, 0, 4, 12);
        _box.PreviewKeyDown += (_, e) => { if (e.Key == Key.Enter) { Look(); e.Handled = true; } };
        _go = Make.Button(Make.Text("Show weather", 13), "Show weather", Look, false); _back = Make.Button(Make.Text("Cancel", 13, "Soft"), "Keep the old place", () => { _asking = false; Fill(); }, false);
        foreach (var b in new[] { _go, _back }) { b.Background = Make.Brush("Field"); b.Padding = new(16, 9, 16, 9); b.Margin = new(8, 0, 0, 0); }
        var row = Make.Columns(Make.Star(), GridLength.Auto, GridLength.Auto); row.Children.Add(_box.At(0, 0)); row.Children.Add(_go.At(0, 1)); row.Children.Add(_back.At(0, 2)); _ask.Children.Add(_about); _ask.Children.Add(row);

        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(18, 0, 0, 0) }; foreach (var t in new[] { _place, _words, _more }) { t.Margin = new(0, 1, 0, 1); words.Children.Add(t); }
        var change = Make.Button(Make.Text("Change", 12, "Soft"), "Change the ZIP code", () => { _asking = true; _about.Text = Hint; _box.Text = App.Store.Now.Weather?.Typed ?? ""; Fill(); _box.Focus(); _box.SelectAll(); }, false);
        var off = Make.Button(Make.Text("Turn off", 12, "Soft"), "Turn the weather off", () => { App.Store.Set(s => s with { Weather = null }); _box.Clear(); App.WeatherSoon(); Shown(); }, false);
        var side = new StackPanel { VerticalAlignment = VerticalAlignment.Top }; side.Children.Add(change); side.Children.Add(off); foreach (var b in new[] { change, off }) { b.Padding = new(9, 4, 9, 4); b.HorizontalAlignment = HorizontalAlignment.Right; }
        var top = Make.Columns(GridLength.Auto, GridLength.Auto, Make.Star(), GridLength.Auto); _temp.Margin = new(14, 0, 0, 0); top.Children.Add(_sky.At(0, 0)); top.Children.Add(_temp.At(0, 1)); top.Children.Add(words.At(0, 2)); top.Children.Add(side.At(0, 3));
        var thanks = Make.Button(Make.Text("Weather data by Open-Meteo.com", 10.5, "Faint"), "Weather data by Open-Meteo.com", () => { App.Pill.CloseUp(false); AppWindows.Start(Weather.Page); }, false); thanks.Padding = new(8, 2, 8, 2); thanks.Margin = new(0, 6, 0, 0); thanks.HorizontalAlignment = HorizontalAlignment.Center;
        _show.Children.Add(top); _show.Children.Add(_days); _show.Children.Add(thanks);
        var all = new Grid(); all.Children.Add(_ask); all.Children.Add(_show); return all;
    }
    public override void Shown() { App.Weather.Changed -= Fill; App.Store.Changed -= Fill; App.Weather.Changed += Fill; App.Store.Changed += Fill; _asking = App.Store.Now.Weather is null; _about.Text = Hint; Fill(); }
    public override void Hidden() { App.Weather.Changed -= Fill; App.Store.Changed -= Fill; }

    async void Look()
    {
        if (_busy || _box.Text.Trim().Length == 0) return; _busy = true; _go.IsEnabled = false; _about.Text = "Looking...";
        try
        {
            var (spot, answered) = await App.Weather.Find(_box.Text);
            if (spot is null) { _about.Text = answered ? "No place found for that. Check the ZIP code, or type the town, like Austin, Texas." : "The weather service didn't answer. Check your internet and try again."; return; }
            _asking = false; App.Store.Set(s => s with { Weather = spot }); App.WeatherSoon(); Fill();
        }
        finally { _busy = false; _go.IsEnabled = true; }
    }
    void Fill()
    {
        bool hide = App.Store.Now.VideoMode;   // where the owner lives must not end up in a video
        _ask.Visibility = _asking && !hide ? Visibility.Visible : Visibility.Collapsed; _show.Visibility = _asking && !hide ? Visibility.Collapsed : Visibility.Visible; _back.Visibility = App.Store.Now.Weather is null ? Visibility.Collapsed : Visibility.Visible;
        var f = hide ? null : App.Weather.Now; _days.Children.Clear(); _sky.Visibility = _temp.Visibility = f is null ? Visibility.Collapsed : Visibility.Visible;
        _place.Text = hide ? "" : App.Store.Now.Weather?.Name ?? "";
        if (f is null) { _words.Text = hide ? "Weather is hidden in video mode" : App.Weather.Failed ? "No answer from the weather service" : "Getting the weather..."; _more.Text = !hide && App.Weather.Failed ? "Driftdock tries again in a few minutes." : ""; }
        else
        {
            _sky.Show(f.Sky, f.Light); _temp.Text = $"{f.Now}\u00B0"; _words.Text = f.Words; _more.Text = f.Days.Count > 0 ? $"Feels like {f.Feels}\u00B0. High {f.Days[0].High}\u00B0, low {f.Days[0].Low}\u00B0" : $"Feels like {f.Feels}\u00B0";
            foreach (var d in f.Days.Skip(1).Take(5))
            {
                var s = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; void Add(FrameworkElement e, double gap) { e.HorizontalAlignment = HorizontalAlignment.Center; e.Margin = new(0, gap, 0, 0); s.Children.Add(e); }
                Add(Make.Text(d.Date.ToString("ddd", CultureInfo.CurrentCulture), 12, "Soft"), 0); Add(new SkyPicture(26).Show(d.Sky), 3); Add(Make.Text($"{d.High}\u00B0  {d.Low}\u00B0", 12.5), 3); Add(Make.Text(d.Rain is >= 10 ? $"{d.Rain}% rain" : " ", 10.5, "Accent"), 1);
                if (d.Sky == Skies.Snow && d.Rain is >= 10) ((TextBlock)s.Children[3]).Text = $"{d.Rain}% snow";
                _days.Children.Add(new Border { Child = s, CornerRadius = new(12), Margin = new(3, 0, 3, 0), Background = Make.Brush("Field") });
            }
        }
        App.Pill.Fit();
    }
}

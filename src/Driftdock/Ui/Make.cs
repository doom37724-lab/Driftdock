using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>Short ways to make the small pieces every screen uses.</summary>
static class Make
{
    static ResourceDictionary R => Application.Current.Resources;
    public static Brush Brush(string name) => (Brush)R[name];
    static FontFamily Font(string name) => (FontFamily)R[name];

    public static void Colours(Scheme s)
    {
        var b = new SolidColorBrush(Color.FromRgb(s.Accent.R, s.Accent.G, s.Accent.B)); b.Freeze();
        R["Accent"] = b;
        Color C(Rgb c) => Color.FromRgb(c.R, c.G, c.B);
        var g = new LinearGradientBrush(C(s.Accent), C(s.Accent2), 0); g.Freeze(); R["Fade"] = g;
        for (int i = 0; i < 4; i++) { var t = new SolidColorBrush(C(Palette.Mix(s.Accent, s.Accent2, (i % 2 + i / 2) / 2.0))); t.Freeze(); R["Tile" + i] = t; }   // the Start button: corner to corner
    }

    public static TextBlock Text(string t, double size = 13, string ink = "Ink", bool bold = false)
    {
        var x = new TextBlock { Text = t, FontSize = size, FontFamily = Font("Text"), FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        x.SetResourceReference(TextBlock.ForegroundProperty, ink); return x;
    }
    public static TextBlock Icon(string glyph, double size = 16, string ink = "Ink")
    {
        var x = new TextBlock { Text = glyph, FontSize = size, FontFamily = Font("Icons"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        x.SetResourceReference(TextBlock.ForegroundProperty, ink); return x;
    }
    /// <param name="name">Said by screen readers and shown as a tip</param>
    public static Button Button(object content, string name, Action click, bool tip = true)
    {
        var b = new Button { Content = content, Focusable = true };
        AutomationProperties.SetName(b, name); if (tip) { b.ToolTip = name; ToolTipService.SetShowsToolTipOnKeyboardFocus(b, false); }
        b.Click += (_, e) => { e.Handled = true; click(); }; return b;
    }
    public static Border Picture(double size, double corner, ImageSource? img)
    {
        var b = new Border { Width = size, Height = size, CornerRadius = new(corner), SnapsToDevicePixels = true };
        Fill(b, img); return b;
    }
    public static void Fill(Border b, ImageSource? img)
    {
        if (img is null) { b.Background = Brush("Field"); return; }
        var i = new ImageBrush(img) { Stretch = Stretch.UniformToFill }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); b.Background = i;
    }
    public static Image Image(BitmapSource? s, double size) { var i = new Image { Source = s, Width = size, Height = size, Stretch = Stretch.Uniform }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); return i; }

    /// <summary>Puts an app's icon in its place. When Windows has none yet, it is asked again a few times.</summary>
    public static async void Load(Image i, string target, int size)
    {
        foreach (var wait in new[] { 0, 2, 10, 30 }) { if (wait > 0) await System.Threading.Tasks.Task.Delay(wait * 1000); if (await System.Threading.Tasks.Task.Run(() => Icons.Get(target, size)) is { } s) { i.Source = s; return; } }
    }

    public static void Fade(UIElement e, double to, int ms, int wait = 0) =>
        e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { BeginTime = TimeSpan.FromMilliseconds(wait) });

    public static MenuItem Item(string text, Action click) { var i = new MenuItem { Header = text }; i.Click += (_, _) => click(); return i; }
    public static T At<T>(this T e, int row = 0, int col = 0) where T : UIElement { Grid.SetRow(e, row); Grid.SetColumn(e, col); return e; }
    public static Grid Columns(params GridLength[] w) { var g = new Grid(); foreach (var x in w) g.ColumnDefinitions.Add(new() { Width = x }); return g; }
    public static GridLength Star(double n = 1) => new(n, GridUnitType.Star);
}

/// <summary>Four small bars that move with how loud the PC is.</summary>
sealed class BeatBars : FrameworkElement
{
    static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(BeatBars), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    readonly Beat _beat = new();
    public BeatBars() { Width = 18; Height = 16; VerticalAlignment = VerticalAlignment.Center; SetResourceReference(InkProperty, "Fade"); }
    public void Step() { if (_beat.Next(Mixer.Loud())) InvalidateVisual(); }
    protected override void OnRender(DrawingContext d)
    {
        var ink = (Brush)GetValue(InkProperty);
        for (int i = 0; i < Beat.Bars; i++) { double h = 3 + (ActualHeight - 3) * _beat.Now[i]; d.DrawRoundedRectangle(ink, null, new(i * 5, (ActualHeight - h) / 2, 3, h), 1.5, 1.5); }
    }
}

/// <summary>Does slow work for a slider away from the screen's thread. While one job runs, only the newest value waits.</summary>
sealed class Latest<T>(Action<T> work)
{
    readonly object _gate = new(); T _next = default!; bool _has, _runs;
    public bool Busy { get { lock (_gate) return _runs; } }
    public void Do(T v)
    {
        lock (_gate) { _next = v; _has = true; if (_runs) return; _runs = true; }
        Task.Run(() => { while (true) { T now; lock (_gate) { if (!_has) { _runs = false; return; } now = _next; _has = false; } try { work(now); } catch (Exception ex) { Log.Write("Could not set something from a slider", ex); } } });
    }
}

/// <summary>The wavy line that shows how far the song is. It waves only while a song plays and the tab is open.</summary>
sealed class Wave : FrameworkElement
{
    public static readonly DependencyProperty InkProperty = DependencyProperty.Register("Ink", typeof(Brush), typeof(Wave), new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Pen Rest = Frozen(new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 3));
    static Pen Frozen(Pen p) { p.StartLineCap = p.EndLineCap = PenLineCap.Round; p.Freeze(); return p; }
    public double Part, Phase, Height01 = 1;
    /// <summary>Where the line is being dragged to. The song only jumps there when the mouse button is let go.</summary>
    public double? Held { get; private set; }
    /// <summary>False for a player that can't jump to another place in the song.</summary>
    public bool Free;
    public event Action<double>? Moved; public event Action? Dragged;
    public Wave() { Height = 24; SetResourceReference(InkProperty, "Fade"); Cursor = Cursors.Hand; }

    protected override void OnRender(DrawingContext d)
    {
        double w = ActualWidth, y = ActualHeight / 2, x = Math.Clamp(Held ?? Part, 0, 1) * w;
        d.DrawRectangle(Brushes.Transparent, null, new(0, 0, w, ActualHeight));
        if (x + 8 < w) d.DrawLine(Rest, new(x + 8, y), new(w, y));
        if (x > 3)
        {
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new(0, Y(0)), false, false);
                for (double i = 3; i < x - 4; i += 3) c.LineTo(new(i, Y(i)), true, true);
            }
            g.Freeze();
            var p = new Pen((Brush)GetValue(InkProperty), 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze();
            d.DrawGeometry(null, p, g);
        }
        d.DrawRoundedRectangle(Brushes.White, null, new(x - 2, y - 8, 4, 16), 2, 2);
        double Y(double i) => y + Math.Sin(i / 5.2 - Phase) * 3.2 * Height01;
    }
    void Hold(MouseEventArgs e) { Held = Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1); InvalidateVisual(); Dragged?.Invoke(); }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (Free && ActualWidth > 0 && CaptureMouse()) Hold(e); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { if (Held is not null && IsMouseCaptured) Hold(e); base.OnMouseMove(e); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (Held is { } to) { Moved?.Invoke(to); Held = null; } ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnLostMouseCapture(MouseEventArgs e) { Held = null; InvalidateVisual(); base.OnLostMouseCapture(e); }
}

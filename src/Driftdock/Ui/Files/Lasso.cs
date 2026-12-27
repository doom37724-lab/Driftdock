using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Driftdock.Ui;

/// <summary>
/// Hold the mouse button on an empty spot and pull a box over files to choose them all, as in File Explorer. Works on places
/// instead of lines on the screen, because lines that are scrolled away don't exist.
/// </summary>
sealed class Lasso
{
    readonly FrameworkElement _on; readonly Func<ScrollViewer?> _scroll; readonly Func<(int count, int cols, Size cell)> _shape; readonly Action<List<int>> _hit;
    readonly Border _box = new() { CornerRadius = new(4), BorderThickness = new(1), Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false };
    readonly DispatcherTimer _roll = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(25) };
    Point _from, _at; List<int>? _last;
    public bool On { get; private set; }
    /// <summary>Whether the button is still down. Only a test answers this itself, because its button isn't a real one.</summary>
    internal static Func<MouseEventArgs, bool> Held = e => e.LeftButton == MouseButtonState.Pressed;
    public UIElement Box => _box;

    /// <param name="on">What the box is drawn over; it lies exactly over the list</param>
    /// <param name="shape">How many things, how many next to each other, and how big each is</param>
    public Lasso(FrameworkElement on, Func<ScrollViewer?> scroll, Func<(int count, int cols, Size cell)> shape, Action<List<int>> hit)
    {
        (_on, _scroll, _shape, _hit) = (on, scroll, shape, hit); _box.SetResourceReference(Border.BorderBrushProperty, "Accent"); _box.Background = new SolidColorBrush(Color.FromArgb(38, 255, 255, 255));
        on.PreviewMouseMove += (_, e) => { if (!On) return; e.Handled = true; if (!Held(e)) { End(); return; } _at = e.GetPosition(_on); Draw(); };
        on.PreviewMouseLeftButtonUp += (_, e) => { if (On) { e.Handled = true; End(); } }; on.LostMouseCapture += (_, _) => { if (On && !_on.IsMouseCaptured) End(); };
        _roll.Tick += (_, _) =>
        {
            if (_scroll() is not { } s) return; double over = _at.Y < 0 ? _at.Y : _at.Y > _on.ActualHeight ? _at.Y - _on.ActualHeight : 0;
            if (over != 0) { s.ScrollToVerticalOffset(s.VerticalOffset + Math.Clamp(over * .5, -60, 60)); s.UpdateLayout(); Draw(); }   // the further outside, the faster
        };
    }

    double Offset => _scroll()?.VerticalOffset ?? 0;
    public void Begin(Point from, Point at) { On = true; _last = null; _from = new(from.X, from.Y + Offset); _at = at; _on.CaptureMouse(); _roll.Start(); Draw(); }
    public void End() { if (!On) return; On = false; _roll.Stop(); _box.Visibility = Visibility.Collapsed; _on.ReleaseMouseCapture(); }
    void Draw()
    {
        double off = Offset; var r = new Rect(_from, new Point(_at.X, _at.Y + off)); var seen = Rect.Intersect(new(r.X, r.Y - off, r.Width, r.Height), new(0, 0, _on.ActualWidth, _on.ActualHeight));
        if (seen.IsEmpty) _box.Visibility = Visibility.Collapsed; else { _box.Visibility = Visibility.Visible; _box.Margin = new(seen.X, seen.Y, 0, 0); _box.Width = seen.Width; _box.Height = seen.Height; }
        var (count, cols, cell) = _shape(); var hit = Under(r, count, cols, cell); if (_last is not null && hit.SequenceEqual(_last)) return; _last = hit; _hit(hit);
    }

    /// <summary>Which things a box touches, when they lie in rows of "cols" from the top left on.</summary>
    internal static List<int> Under(Rect box, int count, int cols, Size cell)
    {
        var l = new List<int>(); if (count <= 0 || cols <= 0 || cell.Width <= 0 || cell.Height <= 0 || box.IsEmpty || box.Bottom < 0 || box.Right < 0) return l;
        int top = Math.Max(0, (int)(box.Top / cell.Height)), end = Math.Min((count - 1) / cols, (int)(box.Bottom / cell.Height)), left = Math.Max(0, (int)(box.Left / cell.Width)), right = Math.Min(cols - 1, (int)(box.Right / cell.Width));
        for (int y = top; y <= end; y++) for (int x = left; x <= right; x++) if (y * cols + x is var i && i < count) l.Add(i);
        return l;
    }
}

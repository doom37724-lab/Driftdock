using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Driftdock.Ui;

/// <summary>
/// Every slider can be grabbed anywhere on its line and follows the mouse until the button is let go. WPF's own way moves
/// it to the click once and then lets go, so only the small dot itself could be dragged.
/// </summary>
static class Drag
{
    static double _grip; static bool _on;
    public static void Everywhere()
    {
        if (_on) return; _on = true;
        EventManager.RegisterClassHandler(typeof(Slider), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(Down));
        EventManager.RegisterClassHandler(typeof(Slider), UIElement.PreviewMouseMoveEvent, new MouseEventHandler((o, e) => { if (o is Slider { IsMouseCaptured: true } s) { Follow(s, e); e.Handled = true; } }));
        EventManager.RegisterClassHandler(typeof(Slider), UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler((o, e) => { if (o is Slider { IsMouseCaptured: true } s) { s.ReleaseMouseCapture(); e.Handled = true; } }));
    }
    static void Down(object o, MouseButtonEventArgs e)
    {
        var s = (Slider)o; if (!s.IsEnabled || s.Orientation != Orientation.Horizontal) return;
        double dot = Dot(s), x = e.GetPosition(s).X, at = Place(s.Value, s.Minimum, s.Maximum, s.ActualWidth, dot);
        _grip = Math.Abs(x - at) <= dot / 2 + 2 ? x - at : 0;   // taken by the dot itself: it doesn't jump
        if (s.Focusable) s.Focus(); s.CaptureMouse(); Follow(s, e); e.Handled = true;
    }
    static void Follow(Slider s, MouseEventArgs e) => s.Value = Value(e.GetPosition(s).X - _grip, s.Minimum, s.Maximum, s.ActualWidth, Dot(s));
    static double Dot(Slider s) => (s.Template?.FindName("PART_Track", s) as Track)?.Thumb?.ActualWidth ?? 13;

    /// <summary>The value under a point, and the other way round. The dot's middle can't go further than half a dot from the ends.</summary>
    internal static double Value(double x, double min, double max, double width, double dot) => width <= dot ? min : min + Math.Clamp((x - dot / 2) / (width - dot), 0, 1) * (max - min);
    internal static double Place(double v, double min, double max, double width, double dot) => dot / 2 + (max <= min ? 0 : (v - min) / (max - min)) * Math.Max(0, width - dot);
}

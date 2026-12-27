using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>The little label next to the mouse that says what is being dragged.</summary>
sealed class DragTag : IDisposable
{
    readonly Popup _p; readonly UIElement _on; readonly double _scale;
    public DragTag(UIElement on, ImageSource? icon, string text)
    {
        _on = on; _scale = VisualTreeHelper.GetDpi(on is Visual v ? v : throw new ArgumentException("not visible")).DpiScaleX; var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (icon is not null) { var i = new Image { Source = icon, Width = 18, Height = 18, Margin = new(0, 0, 8, 0) }; RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality); row.Children.Add(i); } else { var g = Make.Icon("\uE8B7", 16, "Accent"); g.Margin = new(0, 0, 8, 0); row.Children.Add(g); }
        var t = Make.Text(text, 13); t.MaxWidth = 260; row.Children.Add(t);
        _p = new() { AllowsTransparency = true, IsHitTestVisible = false, Placement = PlacementMode.AbsolutePoint, Child = new Border { Background = Make.Brush("Menu"), CornerRadius = new(9), Padding = new(10, 7, 12, 7), BorderBrush = Make.Brush("Hover"), BorderThickness = new(1), Opacity = .92, Child = row } };
        Follow(); _p.IsOpen = true; on.GiveFeedback += Move;
    }
    void Move(object o, GiveFeedbackEventArgs e) => Follow();
    void Follow() { if (Native.GetCursorPos(out var c)) { _p.HorizontalOffset = c.X / _scale + 18; _p.VerticalOffset = c.Y / _scale + 20; } }   // beside the mouse, never under it: a drop goes to what is under it
    public void Dispose() { _on.GiveFeedback -= Move; _p.IsOpen = false; }
}

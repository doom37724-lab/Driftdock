using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Driftdock.Ui;

/// <summary>Lays big icons out in rows, and only makes the ones that can be seen: a folder with ten thousand photos opens as quickly as a small one.</summary>
sealed class Tiles : VirtualizingPanel, IScrollInfo
{
    /// <summary>How big one icon with its name wants to be.</summary>
    public static Size Wish = new(116, 126);
    Size _extent, _view; double _y; int _cols = 1; readonly HashSet<Row> _lit = [];
    public int Cols => _cols; public Size Cell => new(_view.Width / _cols, Wish.Height);

    protected override Size MeasureOverride(Size room)
    {
        var kids = InternalChildren; var gen = ItemContainerGenerator; int count = ItemsControl.GetItemsOwner(this)?.Items.Count ?? 0;   // asking for the children first wakes the generator up
        double w = double.IsInfinity(room.Width) ? 600 : room.Width, h = double.IsInfinity(room.Height) ? 600 : room.Height; _cols = Math.Max(1, (int)(w / Wish.Width));
        int rows = (count + _cols - 1) / _cols; var extent = new Size(w, rows * Wish.Height); var view = new Size(w, h); double y = Math.Clamp(_y, 0, Math.Max(0, extent.Height - h));
        if (extent != _extent || view != _view || y != _y) { (_extent, _view, _y) = (extent, view, y); ScrollOwner?.InvalidateScrollInfo(); }
        int first = Math.Min(count, (int)(_y / Wish.Height) * _cols), last = Math.Min(count, ((int)((_y + h) / Wish.Height) + 1) * _cols) - 1;
        for (int i = kids.Count - 1; i >= 0; i--)
        {
            var at = new GeneratorPosition(i, 0); int n = gen.IndexFromGeneratorPosition(at); if (n >= first && n <= last) continue;
            if (((FrameworkElement)kids[i]).DataContext is Row gone) { gone.OnScreen = false; _lit.Remove(gone); } gen.Remove(at, 1); RemoveInternalChildRange(i, 1);
        }
        if (last >= first)
        {
            var from = gen.GeneratorPositionFromIndex(first); int k = from.Offset == 0 ? from.Index : from.Index + 1; var cell = Cell;
            using (gen.StartAt(from, GeneratorDirection.Forward, true))
                for (int i = first; i <= last; i++, k++)
                {
                    if (ItemsControl.GetItemsOwner(this)!.Items[i] is Row r) { r.OnScreen = true; _lit.Add(r); }
                    var e = (UIElement)gen.GenerateNext(out bool made); if (made) { if (k >= kids.Count) AddInternalChild(e); else InsertInternalChild(k, e); gen.PrepareItemContainer(e); }
                    e.Measure(cell);
                }
        }
        return new(w, double.IsInfinity(room.Height) ? Math.Min(extent.Height, h) : h);
    }
    protected override Size ArrangeOverride(Size room)
    {
        var cell = Cell; for (int i = 0; i < InternalChildren.Count; i++) { int n = ItemContainerGenerator.IndexFromGeneratorPosition(new(i, 0)); InternalChildren[i].Arrange(new(n % _cols * cell.Width, n / _cols * cell.Height - _y, cell.Width, cell.Height)); }
        return room;
    }
    protected override void OnItemsChanged(object s, ItemsChangedEventArgs e)
    {
        if (e.Action is NotifyCollectionChangedAction.Remove or NotifyCollectionChangedAction.Replace or NotifyCollectionChangedAction.Move) RemoveInternalChildRange(e.Position.Index, e.ItemUICount);
        else if (e.Action == NotifyCollectionChangedAction.Reset) Forget();
        base.OnItemsChanged(s, e); InvalidateMeasure();
    }
    /// <summary>None of these can be seen any more. After another list came in, the icons that knew their lines are already gone, so the lines are remembered here.</summary>
    public void Forget() { foreach (var r in _lit) r.OnScreen = false; _lit.Clear(); }
    protected override void BringIndexIntoView(int i) { double top = i / _cols * Wish.Height; if (top < _y) SetVerticalOffset(top); else if (top + Wish.Height > _y + _view.Height) SetVerticalOffset(top + Wish.Height - _view.Height); UpdateLayout(); }
    protected override bool ShouldItemsChangeAffectLayoutCore(bool local, ItemsChangedEventArgs e) => true;

    // ---- scrolling
    public ScrollViewer? ScrollOwner { get; set; } public bool CanHorizontallyScroll { get; set; } public bool CanVerticallyScroll { get; set; }
    public double ExtentWidth => _extent.Width; public double ExtentHeight => _extent.Height; public double ViewportWidth => _view.Width; public double ViewportHeight => _view.Height; public double HorizontalOffset => 0; public double VerticalOffset => _y;
    public void SetVerticalOffset(double y) { y = Math.Clamp(double.IsNaN(y) ? 0 : y, 0, Math.Max(0, _extent.Height - _view.Height)); if (y == _y) return; _y = y; ScrollOwner?.InvalidateScrollInfo(); InvalidateMeasure(); }
    public void SetHorizontalOffset(double x) { }
    public void LineUp() => SetVerticalOffset(_y - 40); public void LineDown() => SetVerticalOffset(_y + 40); public void PageUp() => SetVerticalOffset(_y - _view.Height); public void PageDown() => SetVerticalOffset(_y + _view.Height);
    public void MouseWheelUp() => SetVerticalOffset(_y - Wish.Height * .8); public void MouseWheelDown() => SetVerticalOffset(_y + Wish.Height * .8);
    public void LineLeft() { } public void LineRight() { } public void PageLeft() { } public void PageRight() { } public void MouseWheelLeft() { } public void MouseWheelRight() { }
    public Rect MakeVisible(Visual v, Rect r)
    {
        var e = v as DependencyObject; while (e is not null && VisualTreeHelper.GetParent(e) != this) e = VisualTreeHelper.GetParent(e);
        if (e is UIElement c && InternalChildren.IndexOf(c) is >= 0 and var i) BringIndexIntoView(ItemContainerGenerator.IndexFromGeneratorPosition(new(i, 0))); return r;
    }
}

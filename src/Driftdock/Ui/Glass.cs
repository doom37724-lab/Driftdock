using System.Numerics;
using System.Runtime.InteropServices;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;

namespace Driftdock.Ui;

/// <summary>
/// The blurred glass behind a window's content. Windows' own compositor draws and animates it, so a moving
/// pill costs the app nothing: we say where it should end up, and Windows does every frame in between.
/// </summary>
sealed class Glass : IDisposable
{
    [ComImport, Guid("29E691FA-4567-4DCA-B319-D0F207EB6807"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICompositorDesktopInterop { void CreateDesktopWindowTarget(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool topmost, out nint target); }
    [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int Size, ThreadType, Apartment; }
    [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions o, out nint controller);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(nint h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(nint h, ref MARGINS m);
    [StructLayout(LayoutKind.Sequential)] struct MARGINS { public int L, R, T, B; }

    static Compositor? _compositor;
    static nint _queue;
    /// <summary>One compositor for the whole app; it needs a Windows dispatcher queue on this thread first.</summary>
    internal static Compositor Shared()
    {
        if (_compositor is not null) return _compositor;
        if (_queue == 0) Marshal.ThrowExceptionForHR(CreateDispatcherQueueController(new() { Size = 12, ThreadType = 2, Apartment = 0 }, out _queue));
        return _compositor = new Compositor();
    }

    internal static DesktopWindowTarget Target(Compositor c, nint hwnd)
    {
        var interop = (ICompositorDesktopInterop)Marshal.GetObjectForIUnknown(((WinRT.IWinRTObject)c).NativeObject.ThisPtr);
        interop.CreateDesktopWindowTarget(hwnd, false, out var raw); var t = DesktopWindowTarget.FromAbi(raw); Marshal.Release(raw); return t;
    }

    readonly Compositor _c = Shared(); readonly SpriteVisual _blur; Bars? _bars; (Sys.Rgb a, Sys.Rgb b) _ink; Vector4 _box;
    readonly DesktopWindowTarget _target;
    readonly CompositionRoundedRectangleGeometry _clip, _edgeShape;
    readonly CompositionColorGradientStop _left, _right;
    readonly ContainerVisual _body, _root;
    readonly CompositionColorGradientStop _edgeTop, _edgeBottom;

    public Glass(nint hwnd)
    {
        int on = 1;
        DwmSetWindowAttribute(hwnd, 17, ref on, 4);            // let this window use what's behind it
        int none = 1; DwmSetWindowAttribute(hwnd, 33, ref none, 4);   // no Windows corner rounding: we do our own
        int noBorder = unchecked((int)0xFFFFFFFE); DwmSetWindowAttribute(hwnd, 34, ref noBorder, 4);
        var m = new MARGINS { L = -1, R = -1, T = -1, B = -1 }; DwmExtendFrameIntoClientArea(hwnd, ref m);

        _target = Target(_c, hwnd);

        var root = _c.CreateContainerVisual(); root.RelativeSizeAdjustment = Vector2.One;
        _body = _c.CreateContainerVisual(); _body.RelativeSizeAdjustment = Vector2.One;
        _clip = _c.CreateRoundedRectangleGeometry();
        _body.Clip = _c.CreateGeometricClip(_clip);

        var blur = _blur = _c.CreateSpriteVisual(); blur.RelativeSizeAdjustment = Vector2.One; blur.Brush = _c.CreateHostBackdropBrush();
        var tint = _c.CreateSpriteVisual(); tint.RelativeSizeAdjustment = Vector2.One; var wash = _c.CreateLinearGradientBrush(); wash.StartPoint = new(0, 0); wash.EndPoint = new(1, 0); tint.Brush = wash;
        wash.ColorStops.Add(_left = _c.CreateColorGradientStop(0, Color.FromArgb(170, 15, 17, 22))); wash.ColorStops.Add(_right = _c.CreateColorGradientStop(1, Color.FromArgb(170, 15, 17, 22)));
        _body.Children.InsertAtTop(blur); _body.Children.InsertAtTop(tint);

        // a thin bright edge, stronger at the top, like light on glass
        var edge = _c.CreateShapeVisual(); edge.RelativeSizeAdjustment = Vector2.One;
        _edgeShape = _c.CreateRoundedRectangleGeometry();
        var stroke = _c.CreateSpriteShape(_edgeShape); stroke.StrokeThickness = 1.2f;
        var g = _c.CreateLinearGradientBrush(); g.StartPoint = new(0, 0); g.EndPoint = new(0, 1);
        g.ColorStops.Add(_edgeTop = _c.CreateColorGradientStop(0, Color.FromArgb(95, 255, 255, 255)));
        g.ColorStops.Add(_edgeBottom = _c.CreateColorGradientStop(1, Color.FromArgb(28, 255, 255, 255)));
        stroke.StrokeBrush = g; edge.Shapes.Add(stroke);

        root.Children.InsertAtTop(_body); root.Children.InsertAtTop(edge);
        _target.Root = _root = root;
    }

    /// <summary>The colour wash over the blur, from the left edge of what you see to the right edge. Changes fade in.</summary>
    public void Tint(Color left, Color right) { Fade(_left, left); Fade(_right, right); }
    void Fade(CompositionColorGradientStop s, Color to) { var a = _c.CreateColorKeyFrameAnimation(); a.Duration = TimeSpan.FromMilliseconds(450); a.InsertKeyFrame(1, to); s.StartAnimation("Color", a); }
    /// <summary>Keeps the whole gradient inside the visible part; the glass window itself is much wider.</summary>
    void Spread(float x, float w, float all, TimeSpan time)
    {
        if (all <= 0) return;
        Move(_left, x / all); Move(_right, (x + w) / all);
        void Move(CompositionColorGradientStop s, float to)
        {
            if (time <= TimeSpan.Zero) { s.StopAnimation("Offset"); s.Offset = to; return; }
            var a = _c.CreateScalarKeyFrameAnimation(); a.Duration = time; a.InsertKeyFrame(1, to, _c.CreateCubicBezierEasingFunction(new(.2f, .9f), new(.25f, 1f))); s.StartAnimation("Offset", a);
        }
    }
    /// <summary>Without the blur Windows has almost nothing to draw here.</summary>
    public void Blur(bool on) => _blur.IsVisible = on;
    public void Ink(Sys.Rgb a, Sys.Rgb b) { _ink = (a, b); _bars?.Colours(a, b); }
    /// <summary>Waves standing on the bottom of the glass, behind the icons. Null takes them away.</summary>
    public void Wave(IReadOnlyList<float>? v)
    {
        if (v is null) { if (_bars is not null) _bars.Root.IsVisible = false; return; }
        if (_bars is null) { _bars = new(_c, Stage.Bars, 125); _bars.Colours(_ink.a, _ink.b); _body.Children.InsertAtTop(_bars.Root); Stand(); }
        _bars.Root.IsVisible = true; _bars.Set(v);
    }
    void Stand() => _bars?.Place(_box.X, _box.Y + _box.W * .12f, _box.Z, _box.W * .88f);
    public void Edge(Color top, Color bottom) { _edgeTop.Color = top; _edgeBottom.Color = bottom; }

    /// <summary>Moves the glass to a new place and size (in real pixels). Zero time means at once.</summary>
    public void Shape(float x, float y, float w, float h, float radius, float all, TimeSpan time)
    {
        Spread(x, w, all, time); _box = new(x, y, w, h); Stand();
        var r = new Vector2(Math.Min(radius, Math.Min(w, h) / 2));
        Go(_clip, new(x, y), new(w, h), r, time);
        Go(_edgeShape, new(x + .6f, y + .6f), new(w - 1.2f, h - 1.2f), r - new Vector2(.6f), time);
    }

    void Go(CompositionRoundedRectangleGeometry g, Vector2 at, Vector2 size, Vector2 r, TimeSpan time)
    {
        if (time <= TimeSpan.Zero)
        {
            g.StopAnimation("Offset"); g.StopAnimation("Size"); g.StopAnimation("CornerRadius");
            g.Offset = at; g.Size = size; g.CornerRadius = r; return;
        }
        var ease = _c.CreateCubicBezierEasingFunction(new(.2f, .9f), new(.25f, 1f));
        void A(string p, Vector2 to) { var a = _c.CreateVector2KeyFrameAnimation(); a.Duration = time; a.InsertKeyFrame(1, to, ease); g.StartAnimation(p, a); }
        A("Offset", at); A("Size", size); A("CornerRadius", r);
    }

    /// <summary>The whole glass fades in or out while it glides a little way up or down. Windows draws every step itself.</summary>
    public void Appear(bool on, float way, int ms)
    {
        if (ms <= 0) { _root.StopAnimation("Opacity"); _root.StopAnimation("Offset"); _root.Opacity = on ? 1 : 0; _root.Offset = new(0, on ? 0 : way, 0); return; }
        var ease = _c.CreateCubicBezierEasingFunction(new(.2f, .8f), new(.3f, 1f)); var time = TimeSpan.FromMilliseconds(ms);
        var o = _c.CreateScalarKeyFrameAnimation(); o.Duration = time; o.InsertKeyFrame(1, on ? 1 : 0, ease); _root.StartAnimation("Opacity", o);
        var m = _c.CreateVector3KeyFrameAnimation(); m.Duration = time; m.InsertKeyFrame(1, new(0, on ? 0 : way, 0), ease); _root.StartAnimation("Offset", m);
    }

    public void Dispose() => _target.Dispose();
}

using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>
/// A bar made of two windows on top of each other: the glass, and the text and buttons. Both are bigger than what you
/// see and never change size; only the visible shape moves. Clicks outside that shape go to whatever is behind.
/// </summary>
abstract class GlassWindow : Window
{
    Glass? _glass; HwndSource? _back; nint _me;
    readonly DispatcherTimer _settle = new(DispatcherPriority.Send);
    Rect _shape; bool _shown = true;
    protected double Scale { get; private set; } = 1;
    protected nint Handle => _me;
    public Rect VisibleShape => _shape;

    protected GlassWindow()
    {
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; Background = Brushes.Transparent;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal); TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        _settle.Tick += (_, _) => { _settle.Stop(); Region(_shape); };
    }

    /// <summary>Where the two windows sit, in the units WPF uses. Asked again when the screen changes.</summary>
    protected abstract Rect Place();
    protected abstract void Ready();
    /// <summary>True for a bar that becomes the active window when clicked, like the real taskbar. Only then may it put other apps in front.</summary>
    protected virtual bool ActiveOnClick => false;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var s = (HwndSource)PresentationSource.FromVisual(this); _me = s.Handle;
        s.CompositionTarget.BackgroundColor = Colors.Transparent;
        Prepare(_me); if (ActiveOnClick) Keyboard(true);
        // 0x200000: the glass window has no picture of its own, only what Windows' compositor draws
        _back = new(new HwndSourceParameters("Driftdock glass") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x200000 | 8 | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE });
        _glass = new(_back.Handle);
        new WindowInteropHelper(this).Owner = _back.Handle;   // the content always stays right above its glass
        s.AddHook(Message);
        Arrange(); Ready();
        Native.ShowWindow(_back.Handle, 8);
    }

    static void Prepare(nint h)
    {
        Native.SetWindowLongW(h, Native.GWL_EXSTYLE, Native.GetWindowLongW(h, Native.GWL_EXSTYLE) | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE);
        var m = new Native.MARGINS { L = -1, R = -1, T = -1, B = -1 }; Native.DwmExtendFrameIntoClientArea(h, ref m);
        int v = 1; Native.DwmSetWindowAttribute(h, 33, ref v, 4); v = unchecked((int)0xFFFFFFFE); Native.DwmSetWindowAttribute(h, 34, ref v, 4);
        v = 1; Native.DwmSetWindowAttribute(h, 3, ref v, 4);   // no Windows show/hide animation: ours is enough
    }

    protected void Arrange()
    {
        if (_back is null) return;
        Scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        var p = Place(); Left = p.X; Top = p.Y; Width = p.Width; Height = p.Height;
        Native.SetWindowPos(_back.Handle, 0, (int)Math.Round(p.X * Scale), (int)Math.Round(p.Y * Scale), (int)Math.Round(p.Width * Scale), (int)Math.Round(p.Height * Scale), Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    /// <summary>Fades and glides the glass as one piece. The content does the same by itself.</summary>
    protected void Appear(bool on, double way, int ms) => _glass?.Appear(on, (float)(way * Scale), ms);

    /// <summary>Moves the visible shape. Windows animates it; we only say where it ends.</summary>
    protected void Shape(Rect r, double radius, int ms)
    {
        var union = ms > 0 && _shape.Width > 0 ? Rect.Union(_shape, r) : r; _shape = r;
        _glass?.Shape((float)(r.X * Scale), (float)(r.Y * Scale), (float)(r.Width * Scale), (float)(r.Height * Scale), (float)(radius * Scale), (float)(Width * Scale), TimeSpan.FromMilliseconds(ms));
        Region(union); _settle.Stop();
        if (ms > 0) { _settle.Interval = TimeSpan.FromMilliseconds(ms + 40); _settle.Start(); }
    }
    void Region(Rect r)
    {
        if (_back is null) return;
        foreach (var h in (ReadOnlySpan<nint>)[_back.Handle, _me])   // Windows owns the region after this, so each window gets its own
            Native.SetWindowRgn(h, Native.CreateRectRgn((int)(r.X * Scale) - 1, (int)(r.Y * Scale) - 1, (int)Math.Ceiling(r.Right * Scale) + 1, (int)Math.Ceiling(r.Bottom * Scale) + 1), true);
    }

    /// <summary>Graphics are off: plain dark bars instead of glass.</summary>
    public static bool Plain;
    protected void Waves(IReadOnlyList<float>? v) => _glass?.Wave(v);
    public void Colours(Scheme s)
    {
        if (Plain) s = s with { Cover = 246 }; _glass?.Blur(!Plain); _glass?.Ink(s.Accent, s.Accent2);
        _glass?.Tint(global::Windows.UI.Color.FromArgb(s.Cover, s.Tint.R, s.Tint.G, s.Tint.B), global::Windows.UI.Color.FromArgb(s.Cover, s.Tint2.R, s.Tint2.G, s.Tint2.B));
        byte M(byte c) => (byte)(255 - (255 - c) * .35);   // the light edge picks up a little of the colour
        _glass?.Edge(global::Windows.UI.Color.FromArgb(105, M(s.Accent.R), M(s.Accent.G), M(s.Accent.B)), global::Windows.UI.Color.FromArgb(34, M(s.Accent.R), M(s.Accent.G), M(s.Accent.B)));
    }

    public bool Shown
    {
        get => _shown;
        set
        {
            if (_shown == value || _back is null) return;
            _shown = value;
            foreach (var h in (ReadOnlySpan<nint>)[_back.Handle, _me]) Native.ShowWindow(h, value ? 8 : 0);
            if (value) OnTop();
        }
    }
    public void OnTop() { if (_back is not null) foreach (var h in (ReadOnlySpan<nint>)[_back.Handle, _me]) Native.SetWindowPos(h, -1, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE); }

    /// <summary>Lets the window take the keyboard, or makes it ignore it again.</summary>
    protected void Keyboard(bool on)
    {
        int s = Native.GetWindowLongW(_me, Native.GWL_EXSTYLE);
        Native.SetWindowLongW(_me, Native.GWL_EXSTYLE, on ? s & ~Native.WS_EX_NOACTIVATE : s | Native.WS_EX_NOACTIVATE);
    }

    protected virtual nint Message(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x112 && (w & 0xFFF0) == 0xF060) { handled = true; return 0; }   // Alt+F4 must not take a bar away
        if (msg is 0x7E or 0x2E0) Dispatcher.BeginInvoke(Moved, DispatcherPriority.Background);   // the screen changed size or scale
        return 0;
    }
    void Moved() { Arrange(); Ready(); }
    protected override void OnClosed(EventArgs e) { _glass?.Dispose(); _back?.Dispose(); base.OnClosed(e); }
}

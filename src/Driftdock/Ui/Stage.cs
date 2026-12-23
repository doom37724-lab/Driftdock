using System.Numerics;
using System.Windows.Interop;
using System.Windows.Threading;
using Driftdock.Sys;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using Color = Windows.UI.Color;

namespace Driftdock.Ui;

/// <summary>A row of bars drawn by Windows' own compositor. We only say how tall each one is.</summary>
sealed class Bars
{
    readonly SpriteVisual[] _all; readonly CompositionColorGradientStop[] _top, _low; readonly byte _strong;
    public ContainerVisual Root { get; }
    public Bars(Compositor c, int n, byte strong)
    {
        Root = c.CreateContainerVisual(); Root.RelativeSizeAdjustment = Vector2.One; _all = new SpriteVisual[n]; _top = new CompositionColorGradientStop[n]; _low = new CompositionColorGradientStop[n]; _strong = strong;
        for (int i = 0; i < n; i++)
        {
            var g = c.CreateLinearGradientBrush(); g.StartPoint = new(0, 0); g.EndPoint = new(0, 1); g.ColorStops.Add(_top[i] = c.CreateColorGradientStop(0, default)); g.ColorStops.Add(_low[i] = c.CreateColorGradientStop(1, default));
            var v = _all[i] = c.CreateSpriteVisual(); v.Brush = g; v.Scale = new(1, 0, 1); Root.Children.InsertAtTop(v);
        }
    }
    public void Colours(Rgb a, Rgb b) { for (int i = 0; i < _all.Length; i++) { var x = Stage.Between(a, b, i / (float)(_all.Length - 1)); _top[i].Color = Color.FromArgb(_strong, x.R, x.G, x.B); _low[i].Color = Color.FromArgb((byte)(_strong / 4), x.R, x.G, x.B); } }
    /// <summary>In real pixels: the bars stand on the bottom of this box.</summary>
    public void Place(float x, float y, float w, float h) { float step = w / _all.Length; for (int i = 0; i < _all.Length; i++) { _all[i].Size = new(step * .62f, h); _all[i].CenterPoint = new(0, h, 0); _all[i].Offset = new(x + step * (i + .19f), y, 0); } }
    /// <summary>The same bars around a circle, pointing outwards.</summary>
    public void Circle(Compositor c, Vector2 middle, float r, float h)
    {
        Root.Children.RemoveAll(); float wide = MathF.Tau * r / _all.Length * .55f;
        for (int i = 0; i < _all.Length; i++)
        {
            // each bar in a holder that is turned once; after that only the bar's length changes
            var arm = c.CreateContainerVisual(); arm.Offset = new(middle, 0); arm.RotationAngle = MathF.Tau * i / _all.Length + MathF.PI;
            _all[i].Size = new(wide, h); _all[i].CenterPoint = new(0, h, 0); _all[i].Offset = new(-wide / 2, -r - h, 0); arm.Children.InsertAtTop(_all[i]); Root.Children.InsertAtTop(arm);
        }
    }
    public void Set(IReadOnlyList<float> v) { for (int i = 0; i < _all.Length; i++) _all[i].Scale = new(1, v[i * v.Count / _all.Length], 1); }
}

/// <summary>
/// Everything big that moves with the music: the waves in the dock and the picture on the desktop. It rests completely when
/// nothing plays, in full-screen games, on battery, and when graphics are switched off.
/// </summary>
sealed class Stage : IDisposable
{
    public const int Bars = 64;
    readonly App _app; readonly Waves _waves = new(Bars); readonly DispatcherTimer _beat = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(33) };
    Picture? _picture; Scheme _scheme = Scheme.Neutral; Front _front; float _time;
    public Stage(App app) { _app = app; _beat.Tick += (_, _) => Step(); }

    internal static Rgb Between(Rgb a, Rgb b, float t) => new((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
    /// <summary>Whether anything may move now.</summary>
    internal static bool May(Settings s, bool playing, Front front, bool battery) => s.Graphics && playing && front != Front.FullScreen && !battery && (s.DockWaves && s.DockOn || s.Scene != Scene.Off);

    bool Playing => _app.Media.Now is { Playing: true };
    static bool Battery => System.Windows.SystemParameters.PowerLineStatus == System.Windows.PowerLineStatus.Offline;
    public void Colours(Scheme s) { _scheme = s; _picture?.Colours(s); }

    /// <summary>Called when the window in front, the song or a setting changes, and once a second.</summary>
    public void Look(Front front)
    {
        _front = front; var s = _app.Store.Now; bool on = May(s, Playing, front, Battery);
        var scene = on && front == Front.Normal ? s.Scene : Scene.Off;   // behind a maximized window nobody sees it
        if (_picture is not null && (!s.Graphics || front == Front.FullScreen || s.Scene != _picture.Scene || _picture.Moved)) { _picture.Dispose(); _picture = null; }
        if (scene != Scene.Off && _picture is null) { try { _picture = new(scene); _picture.Colours(_scheme); } catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or System.ComponentModel.Win32Exception) { Log.Write("The music picture could not be made", ex); } }
        _picture?.Show(scene != Scene.Off); _picture?.Low();
        if (on) { if (!_beat.IsEnabled) _beat.Start(); }
        else if (!s.Graphics || front == Front.FullScreen) Rest();
    }
    void Rest() { _beat.Stop(); _waves.Clear(); _app.Dock?.Wave(_waves.Now); }
    void Step()
    {
        var s = _app.Store.Now; bool on = May(s, Playing, _front, Battery);
        bool moved = _waves.Next(on ? Mixer.Loud() : 0);
        if (!moved && !on) { Rest(); return; }   // the song stopped, and the waves have sunk
        if (!moved) return;
        _time += .033f; if (s.DockWaves) _app.Dock?.Wave(_waves.Now); else _app.Dock?.Wave(null); if (_picture is { On: true }) _picture.Set(_waves, _time);
    }
    public void Dispose() { _beat.Stop(); _picture?.Dispose(); _picture = null; }

    /// <summary>
    /// The big picture: a window of its own, right above the desktop and below every other window. Clicks go through it to
    /// the desktop icons.
    /// </summary>
    sealed class Picture : IDisposable
    {
        const int Blobs = 5;
        readonly HwndSource _w; readonly DesktopWindowTarget _target; readonly ContainerVisual _root; readonly Bars? _bars; readonly SpriteVisual[] _blobs; readonly CompositionColorGradientStop[] _ink; readonly Compositor _c = Glass.Shared();
        readonly int _sw = Native.GetSystemMetrics(0), _sh = Native.GetSystemMetrics(1); readonly Vector2 _size; readonly float _blob; readonly DispatcherTimer _hide = new() { Interval = TimeSpan.FromMilliseconds(900) };
        public Scene Scene { get; } public bool On { get; private set; }
        /// <summary>The screen has another size now.</summary>
        public bool Moved => Native.GetSystemMetrics(0) != _sw || Native.GetSystemMetrics(1) != _sh;

        public Picture(Scene scene)
        {
            Scene = scene; int side = _sw / 24, tall = scene == Scene.Bars ? _sh * 34 / 100 : _sh - 2 * side, top = scene == Scene.Bars ? _sh - tall : side;   // never the whole screen: a window that is counts as a game for other programs
            _size = new(_sw - 2 * side, tall);
            _w = new(new HwndSourceParameters("Driftdock music") { WindowStyle = unchecked((int)0x80000000), ExtendedWindowStyle = 0x200000 | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE, PositionX = side, PositionY = top, Width = (int)_size.X, Height = tall });
            Native.SetWindowLongW(_w.Handle, Native.GWL_EXSTYLE, Native.GetWindowLongW(_w.Handle, Native.GWL_EXSTYLE) | 0x80000 | 0x20); Native.SetLayeredWindowAttributes(_w.Handle, 0, 255, 2);   // clicks fall through
            Native.SetWindowPos(_w.Handle, 1, side, top, (int)_size.X, tall, Native.SWP_NOACTIVATE);
            _target = Glass.Target(_c, _w.Handle); _root = _c.CreateContainerVisual(); _root.RelativeSizeAdjustment = Vector2.One; _root.Opacity = 0; _target.Root = _root;
            int blobs = scene switch { Scene.Glow => Blobs, Scene.Ring => 1, _ => 0 }; _blobs = new SpriteVisual[blobs]; _ink = new CompositionColorGradientStop[blobs * 2]; _blob = _size.Y * (scene == Scene.Ring ? .62f : .72f);
            for (int i = 0; i < blobs; i++)
            {
                var g = _c.CreateRadialGradientBrush(); g.ColorStops.Add(_ink[i * 2] = _c.CreateColorGradientStop(0, default)); g.ColorStops.Add(_ink[i * 2 + 1] = _c.CreateColorGradientStop(1, default));
                var v = _blobs[i] = _c.CreateSpriteVisual(); v.Brush = g; v.Size = new(_blob); v.CenterPoint = new(_blob / 2, _blob / 2, 0); v.Opacity = 0; _root.Children.InsertAtTop(v);
            }
            if (scene == Scene.Bars) { _bars = new(_c, Stage.Bars, 150); _bars.Place(0, 0, _size.X, _size.Y); }
            if (scene == Scene.Ring) { _bars = new(_c, Stage.Bars * 2, 210); _bars.Circle(_c, _size / 2, _size.Y * .2f, _size.Y * .2f); }
            if (_bars is not null) _root.Children.InsertAtTop(_bars.Root);
            _hide.Tick += (_, _) => { _hide.Stop(); if (!On) Native.ShowWindow(_w.Handle, 0); };
        }
        public void Colours(Scheme s)
        {
            _bars?.Colours(s.Accent, s.Accent2);
            for (int i = 0; i < _blobs.Length; i++) { var x = Between(s.Accent, s.Accent2, _blobs.Length == 1 ? .5f : i / (float)(_blobs.Length - 1)); _ink[i * 2].Color = Color.FromArgb(120, x.R, x.G, x.B); _ink[i * 2 + 1].Color = Color.FromArgb(0, x.R, x.G, x.B); }
        }
        public void Show(bool on)
        {
            if (On == on) return; On = on; if (on) { _hide.Stop(); Native.ShowWindow(_w.Handle, 8); } else _hide.Start();
            var a = _c.CreateScalarKeyFrameAnimation(); a.Duration = TimeSpan.FromMilliseconds(800); a.InsertKeyFrame(1, on ? 1 : 0); _root.StartAnimation("Opacity", a);
        }
        /// <summary>Keeps it below every window. When the desktop itself is in front (Windows key + D), right above that.</summary>
        public void Low()
        {
            if (!On) return; var f = Native.GetForegroundWindow(); nint after = 1;
            if (f != 0 && Native.Class(f) is "WorkerW" or "Progman") { after = Native.GetWindow(f, 3); if (after == _w.Handle) return; }
            Native.SetWindowPos(_w.Handle, after, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
        public void Set(Waves w, float t)
        {
            _bars?.Set(w.Now);
            for (int i = 0; i < _blobs.Length; i++)
            {
                float v = i == 0 ? w.Pulse : w.Now[Stage.Bars / 2 + i * 6]; var at = _blobs.Length == 1 ? _size / 2 : new Vector2(_size.X * (.14f + .18f * i + .06f * MathF.Sin(t * .23f + i * 2.1f)), _size.Y * (.5f + .24f * MathF.Sin(t * .31f + i * 1.7f)));
                _blobs[i].Offset = new(at - new Vector2(_blob / 2), 0); _blobs[i].Scale = new(new Vector2(.8f + .5f * v), 1); _blobs[i].Opacity = Math.Min(1, .25f + .8f * v);
            }
        }
        public void Dispose() { _hide.Stop(); _target.Dispose(); _w.Dispose(); }
    }
}

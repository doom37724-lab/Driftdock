using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Driftdock.Ui;

/// <summary>Real sliders in a window far off the screen, with mouse input put in where Windows' own arrives. The owner's mouse is not touched.</summary>
public class MouseTests
{
    static void OnScreenThread(Action a)
    {
        Exception? bad = null; var t = new Thread(() => { try { a(); } catch (Exception ex) { bad = ex; } finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); } }); t.SetApartmentState(ApartmentState.STA); t.Start(); Assert.True(t.Join(30000)); if (bad is not null) throw new Xunit.Sdk.XunitException(bad.ToString());
    }
    static void Pump() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
    static void Mouse(Window w, FrameworkElement on, double part, string what)
    {
        var s = PresentationSource.FromVisual(w)!; var p = s.CompositionTarget.TransformToDevice.Transform(on.TranslatePoint(new(on.ActualWidth * part, on.ActualHeight / 2), (UIElement)s.RootVisual));
        var core = typeof(System.Windows.Input.Mouse).Assembly; var kind = core.GetType("System.Windows.Input.RawMouseActions")!; int bits = (int)Enum.Parse(kind, "AbsoluteMove") | (int)Enum.Parse(kind, "Activate") | (what == "" ? 0 : (int)Enum.Parse(kind, what));
        var any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var report = Activator.CreateInstance(core.GetType("System.Windows.Input.RawMouseInputReport")!, any, null, [InputMode.Foreground, Environment.TickCount, s, Enum.ToObject(kind, bits), (int)p.X, (int)p.Y, 0, IntPtr.Zero], null);
        var e = (InputEventArgs)Activator.CreateInstance(core.GetType("System.Windows.Input.InputReportEventArgs")!, any, null, [null, report], null)!; e.RoutedEvent = (RoutedEvent)typeof(InputManager).GetField("PreviewInputReportEvent", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!; InputManager.Current.ProcessInput(e);
    }
    static Window Off(FrameworkElement e) { var w = new Window { Left = -9000, Top = -9000, Width = 400, Height = 90, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, Content = e }; w.Resources.MergedDictionaries.Add(new() { Source = new("/Driftdock;component/Ui/Styles.xaml", UriKind.Relative) }); w.Show(); Pump(); return w; }

    [Fact] public void SlidersFollowTheMouse() => OnScreenThread(() =>
    {
        Drag.Everywhere(); var s = new Slider { Maximum = 1, Value = .25 }; var w = Off(s);
        Mouse(w, s, .6, ""); Mouse(w, s, .6, "Button1Press"); Assert.True(s.IsMouseCaptureWithin);   // WPF now looks where the real mouse is, so only the moves after this say something
        foreach (var at in new[] { .6, .65, .8, .1, .9 }) { Mouse(w, s, at, ""); Assert.InRange(s.Value, at - .03, at + .03); }
        Mouse(w, s, .9, "Button1Release"); Assert.False(s.IsMouseCaptureWithin); Mouse(w, s, .3, ""); Assert.InRange(s.Value, .87, .93);   // let go: it stays
        Mouse(w, s, .91, "Button1Press"); Mouse(w, s, .2, ""); Assert.InRange(s.Value, .15, .24); Mouse(w, s, .2, "Button1Release"); w.Close();
    });
    [Fact] public void TheSongLineJumpsWhenLetGo() => OnScreenThread(() =>
    {
        var l = new Wave { Free = true }; var w = Off(l); var to = new List<double>(); l.Moved += to.Add;
        Mouse(w, l, .2, ""); Mouse(w, l, .2, "Button1Press"); Mouse(w, l, .7, ""); Assert.Empty(to); Assert.InRange(l.Held ?? -1, .68, .72); Mouse(w, l, .7, "Button1Release"); Assert.InRange(Assert.Single(to), .68, .72); Assert.Null(l.Held);
        l.Free = false; Mouse(w, l, .4, "Button1Press"); Mouse(w, l, .4, "Button1Release"); Assert.Single(to); w.Close();
    });
}

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Driftdock.Sys;

namespace Driftdock.Ui;

sealed class SettingsWindow : Window
{
    readonly App _app; readonly TextBlock _news = Make.Text("", 12.5, "Soft"); readonly StackPanel _rows = new() { Margin = new(26, 8, 26, 26) }; readonly Button _check; Release? _new;

    public SettingsWindow(App app)
    {
        _app = app; Title = "Driftdock settings"; Width = 600; Height = Math.Min(900, SystemParameters.WorkArea.Height - 40); MinWidth = 460; MinHeight = 400; WindowStartupLocation = WindowStartupLocation.CenterScreen; Background = new SolidColorBrush(Color.FromRgb(22, 24, 29));
        SourceInitialized += (_, _) => { int on = 1; Native.DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, 4); };
        var top = Make.Text("Settings", 24, bold: true); top.Margin = new(0, 12, 0, 6); _rows.Children.Add(top); var s = app.Store.Now;

        Head("Dock and taskbar");
        Switch("Show the dock", "The bar at the bottom with your apps.", s.DockOn, v => app.Store.Set(x => x with { DockOn = v }));
        Switch("Hide the Windows taskbar", "The dock takes its place. It comes back by itself when Driftdock closes.", s.HideTaskbar, v => app.Store.Set(x => x with { HideTaskbar = v }));
        Switch("Slide the dock away over maximized windows", "Nothing is covered then. Move the mouse to the bottom of the screen to get it back.", s.DockTuck, v => app.Store.Set(x => x with { DockTuck = v }));
        Switch("Driftdock's own Start menu", "Opens from the dock and with the Windows key. To notice that key, Driftdock checks whether a pressed key is the Windows key; nothing you type is kept. In full-screen games it isn't checked: there Windows' own menu can flash up before this one takes its place.", s.OwnStart, v => app.Store.Set(x => x with { OwnStart = v }));
        Head("Pill");
        Switch("Shrink over maximized windows", "Leaves room for browser tabs. Move the mouse to the top to get the pill back.", s.TuckOverMaximized, v => app.Store.Set(x => x with { TuckOverMaximized = v }));
        Row("Shortcut", "Click the box and press the keys you want. Needs Ctrl or Alt.", Hotkey());
        Head("Look");
        Colours();
        Head("Graphics");
        Switch("Graphics", "The glass, and everything that moves with the music. Off makes plain dark bars that ask next to nothing of your graphics card. Also in the right-click menu of Start on the dock.", s.Graphics, v => app.Store.Set(x => x with { Graphics = v }));
        Switch("Waves in the dock", "Behind your app icons while something plays.", s.DockWaves, v => app.Store.Set(x => x with { DockWaves = v }));
        Switch("Bars in the pill", "Small bars next to the song title.", s.MusicBars, v => app.Store.Set(x => x with { MusicBars = v }));
        Scenes();
        Head("Privacy");
        Switch("Remember what I copy", "Kept in memory only, and forgotten when Driftdock closes. Passwords that a password manager marks as private are never kept.", s.ClipboardOn, v => app.Store.Set(x => x with { ClipboardOn = v }));
        Switch("Video mode", "Hides your clipboard, files, reminders and window names while you record.", s.VideoMode, v => app.Store.Set(x => x with { VideoMode = v }));
        Head("Files");
        CheckBox? folders = null; folders = Switch("Open folders in Driftdock", "Folders, drives and Windows key + E open Driftdock's file window instead of File Explorer. Windows key + E works while Driftdock is running, outside full-screen games. Apps that say \"Show in folder\" and things like the Recycle Bin still use File Explorer. Only for you on this PC, and switching it off puts everything back.", FolderOpener.On, v => { if (!FolderOpener.Set(v, App.FilesExe)) folders!.IsChecked = FolderOpener.On; });
        Switch("Instant file search", "Keeps a list of the names and sizes of your files, on this PC only. It is made again about once a day, never during a game or on battery. Switching this off deletes the list.", s.FileList, v => app.Store.Set(x => x with { FileList = v }));
        Head("Start and updates");
        Switch("Start with Windows", "", app.StartsWithWindows, v => app.StartsWithWindows = v);
        Switch("Look for updates once a day", "Asks GitHub for the newest version number. Nothing about you or your PC is sent.", s.DailyUpdateCheck, v => app.Store.Set(x => x with { DailyUpdateCheck = v }));
        _check = Make.Button(Make.Text("Check now", 13), "Check for updates now", Check, false); _check.Background = Make.Brush("Hover"); _check.Padding = new(14, 8, 14, 8);
        Row($"Driftdock {Updates.Mine}", null, _check, _news); _news.TextWrapping = TextWrapping.Wrap; _news.Text = "Press Check now to see if there is a newer one.";
        var quit = Make.Button(Make.Text("Quit Driftdock", 13), "Quit Driftdock", () => app.Leave("Quit Driftdock in Settings"), false); quit.Background = Make.Brush("Hover"); quit.Padding = new(14, 8, 14, 8); quit.HorizontalAlignment = HorizontalAlignment.Left; quit.Margin = new(0, 22, 0, 0); _rows.Children.Add(quit);
        Content = new ScrollViewer { Content = _rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        if (app.NewVersion is { } r) Newer(r);
    }

    void Head(string t) { var x = Make.Text(t, 12.5, "Accent", true); x.Margin = new(0, 20, 0, 2); _rows.Children.Add(x); }
    void Row(string title, string? about, FrameworkElement control, TextBlock? live = null)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 20, 0) }; words.Children.Add(Make.Text(title, 14));
        var a = live ?? (string.IsNullOrEmpty(about) ? null : Make.Text(about, 12.5, "Soft")); if (a is not null) { a.TextWrapping = TextWrapping.Wrap; a.Margin = new(0, 2, 0, 0); words.Children.Add(a); }
        var g = Make.Columns(Make.Star(), GridLength.Auto); g.Margin = new(0, 8, 0, 6); control.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(words.At(0, 0)); g.Children.Add(control.At(0, 1)); _rows.Children.Add(g);
    }
    CheckBox Switch(string title, string about, bool on, Action<bool> set)
    {
        var c = new CheckBox { IsChecked = on, Cursor = Cursors.Hand }; System.Windows.Automation.AutomationProperties.SetName(c, title);
        c.Click += (_, _) => set(c.IsChecked == true); Row(title, about, c); return c;
    }

    /// <summary>Which big picture shows on the desktop while something plays.</summary>
    void Scenes()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 2, 0, 0) }; var all = new List<(Scene scene, Button b)>();
        foreach (var (scene, name) in new[] { (Scene.Off, "Off"), (Scene.Bars, "Bars"), (Scene.Glow, "Glow"), (Scene.Ring, "Ring") })
        {
            var b = Make.Button(Make.Text(name, 13), "Desktop music: " + name, () => { _app.Store.Set(x => x with { Scene = scene }); Mark(); }, false); b.Padding = new(14, 8, 14, 8); b.Margin = new(6, 0, 0, 0); row.Children.Add(b); all.Add((scene, b));
        }
        Mark(); Row("On the desktop", "A big picture behind your windows that moves with the music. It rests in full-screen games, behind maximized windows and on battery. It only follows how loud your PC is; the sound itself is never listened to or kept.", row);
        void Mark() { foreach (var (scene, b) in all) b.Background = scene == _app.Store.Now.Scene ? new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)) : Make.Brush("Field"); }
    }

    static readonly (string name, string left, string right)[] Ready =
        [("Lagoon", "#1C96AC", "#5B3FA8"), ("Dusk", "#F0743E", "#8E2C8C"), ("Ember", "#E0252E", "#F08A24"), ("Aurora", "#14B87A", "#2C6BE0"), ("Grape", "#7A35E8", "#D83A9C"), ("Gold", "#E0A21E", "#A8482A"), ("Rose", "#F0608C", "#F0A070"), ("Graphite", "#6A7080", "#2A2E38")];

    /// <summary>Where the colours come from, ready-made gradients, and two colours of your own. Every change shows at once.</summary>
    void Colours()
    {
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 8, 0, 10) }; var own = new StackPanel(); var marks = new List<(Look look, Button b)>(); var ready = new WrapPanel { Margin = new(0, 0, 0, 8) };
        foreach (var (look, name) in new[] { (Look.Wallpaper, "My wallpaper"), (Look.Windows, "Windows accent"), (Look.Own, "My own") })
        {
            var b = Make.Button(Make.Text(name, 13), name, () => { _app.Store.Set(x => x with { Colours = look }); Mark(); }, false); b.Padding = new(14, 8, 14, 8); b.Margin = new(0, 0, 8, 0); modes.Children.Add(b); marks.Add((look, b));
        }
        var left = new Picker("Left", _app.Store.Now.ColourLeft); var right = new Picker("Right", _app.Store.Now.ColourRight);
        left.Picked += c => Set(c, right.Colour); right.Picked += c => Set(left.Colour, c);
        foreach (var (name, l, r) in Ready)
        {
            var chip = new Border { Width = 54, Height = 30, CornerRadius = new(9), Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(l), (Color)ColorConverter.ConvertFromString(r), 0) };
            var b = Make.Button(chip, name, () => { left.Show(l); right.Show(r); Set(l, r); }); b.Padding = new(3); ready.Children.Add(b);
        }
        own.Children.Add(ready); own.Children.Add(left); own.Children.Add(right); _rows.Children.Add(modes); _rows.Children.Add(own); Mark();
        void Set(string l, string r) => _app.Store.Set(x => x with { Colours = Look.Own, ColourLeft = l, ColourRight = r });
        void Mark() { var now = _app.Store.Now.Colours; foreach (var (look, b) in marks) b.Background = look == now ? new SolidColorBrush(Color.FromArgb(72, 255, 255, 255)) : Make.Brush("Field"); own.Visibility = now == Look.Own ? Visibility.Visible : Visibility.Collapsed; }
    }

    TextBox Hotkey()
    {
        var b = new TextBox { IsReadOnly = true, Width = 150, Padding = new(12, 8, 12, 8), Text = Keys(_app.Store.Now.HotkeyMods, _app.Store.Now.HotkeyKey), TextAlignment = TextAlignment.Center }; System.Windows.Automation.AutomationProperties.SetName(b, "Shortcut that opens the pill");
        b.PreviewKeyDown += (_, e) =>
        {
            var k = e.Key == Key.System ? e.SystemKey : e.Key; if (k == Key.Tab) return; e.Handled = true;
            if (k is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
            int mods = (int)System.Windows.Input.Keyboard.Modifiers & 7, key = KeyInterop.VirtualKeyFromKey(k);
            if ((mods & 3) == 0) { b.Text = "Add Ctrl or Alt"; return; }
            b.Text = _app.SetHotkey(mods, key) ? Keys(mods, key) : "Already taken";
        };
        b.LostFocus += (_, _) => b.Text = Keys(_app.Store.Now.HotkeyMods, _app.Store.Now.HotkeyKey); return b;
    }
    static string Keys(int mods, int key) => $"{((mods & 2) != 0 ? "Ctrl + " : "")}{((mods & 1) != 0 ? "Alt + " : "")}{((mods & 4) != 0 ? "Shift + " : "")}{KeyInterop.KeyFromVirtualKey(key)}";

    async void Check()
    {
        if (_new is { } r) { _check.IsEnabled = false; try { await Install(r); } finally { _check.IsEnabled = true; } return; }
        _check.IsEnabled = false; _news.Text = "Asking GitHub...";
        var (answer, rel) = await _app.CheckForUpdate(); _check.IsEnabled = true;
        if (answer == UpdateAnswer.Newer) Newer(rel!); else _news.Text = answer == UpdateAnswer.Newest ? "You have the newest version." : "Could not reach GitHub. Try again later.";
    }
    void Newer(Release r) { _new = r; _news.Text = $"Driftdock {r.Version} is out."; ((TextBlock)_check.Content).Text = "Download and install"; }
    async Task Install(Release r)
    {
        // closing this window means "not now": the download stops, and nothing is installed behind the owner's back
        using var stop = new CancellationTokenSource(); void Shut(object? s, EventArgs e) => stop.Cancel(); Closed += Shut;
        try { await Install(r, stop.Token); } finally { Closed -= Shut; }
    }
    async Task Install(Release r, CancellationToken stop)
    {
        var f = await _app.Updates.Download(r, System.IO.Path.Combine(Store.Folder, "update"), new Progress<double>(p => _news.Text = $"Downloading {p * 100:0}%"), stop);
        if (stop.IsCancellationRequested) return;
        if (f is null) { _news.Text = "The download failed or was damaged, so it was thrown away. Nothing changed."; return; }
        FilesApp.CloseAll(); for (int i = 0; i < 100 && FilesApp.Running && !stop.IsCancellationRequested; i++) { _news.Text = "Waiting for the file window to close..."; await Task.Delay(200); }
        if (FilesApp.Running || stop.IsCancellationRequested) { FilesApp.Stay(); _news.Text = "The file window is still busy. Try again when it's done."; return; }
        _news.Text = "Installing. Driftdock closes for a moment and opens again.";
        try { Process.Start(new ProcessStartInfo(f, "/SILENT /SUPPRESSMSGBOXES /NORESTART /UPDATE") { UseShellExecute = true })?.Dispose(); _app.Leave("to install an update"); }
        catch (System.ComponentModel.Win32Exception ex) { Log.Write("The installer did not start", ex); _news.Text = "Windows would not start the installer. Nothing changed."; }
    }
}

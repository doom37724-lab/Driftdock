using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Driftdock.Files;
using Driftdock.Sys;

namespace Driftdock.Ui;

/// <summary>How the file window was left, for next time. Its own small file, so it never gets in the way of the settings.</summary>
sealed record FilesState
{
    public double X { get; init; } = double.NaN; public double Y { get; init; } = double.NaN; public double W { get; init; } = 1180; public double H { get; init; } = 720; public bool Max { get; init; }
    public SortBy Sort { get; init; } = SortBy.Size; public bool Down { get; init; } = true; public bool Two { get; init; } = true; public bool Preview { get; init; } = true;
    /// <summary>0: lines, 1: big icons, 2: bigger icons</summary>
    public int Icons { get; init; } public bool Hidden { get; init; } public List<string> Pins { get; init; } = [];
    public string? Left { get; init; } public string? Right { get; init; }
    static string FileName => Path.Combine(Store.Folder, "files.json");
    static readonly JsonSerializerOptions Json = new() { NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals };
    public static FilesState Read()
    {
        try { return File.Exists(FileName) ? JsonSerializer.Deserialize<FilesState>(File.ReadAllText(FileName), Json) is { } s ? s with { Pins = s.Pins ?? [], Icons = Math.Clamp(s.Icons, 0, 2) } : new() : new(); }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }
    public void Save()
    {
        try { Directory.CreateDirectory(Store.Folder); File.WriteAllText(FileName + ".new", JsonSerializer.Serialize(this, Json)); File.Move(FileName + ".new", FileName, true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>The file window's own program (DriftdockFiles.exe). Uses the same settings and colours as the dock, but only reads them.</summary>
public sealed class FilesApp : Application
{
    static string Tag => @"Local\Driftdock.Files" + (App.Test ? ".Test" : "");
    Scheme _scheme = Scheme.Neutral; DateTime _at; FileSystemWatcher? _eye; bool _busy, _again; FilesWindow? _win; readonly string? _start;

    FilesApp(string? start)
    {
        _start = start; Drag.Everywhere();
        DispatcherUnhandledException += (_, e) => { Log.Write("Unexpected problem in the file window", e.Exception); e.Handled = true; if (_win is null) Shutdown(); else _win.Say("Something went wrong there."); };
    }

    public static void Start(string[] args)
    {
        using var here = new Mutex(false, Tag);   // the installer waits until no file window is left
        using var quit = new EventWaitHandle(false, EventResetMode.ManualReset, Tag + ".Quit"); if (quit.WaitOne(0)) return;
        var what = args.FirstOrDefault(a => !a.StartsWith("--")) is { } a ? Clean(a) : null;
        // something Windows can open but that is no folder on a disk: File Explorer knows what to do with it
        if (what is { Length: > 0 } && !Directory.Exists(what) && !File.Exists(what)) { try { System.Diagnostics.Process.Start("explorer.exe", $"\"{what}\"")?.Dispose(); } catch (System.ComponentModel.Win32Exception) { } return; }
        var app = new FilesApp(what);
        var end = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => app.Dispatcher.BeginInvoke(() => app._win?.Close()), null, -1, true);
        app.Run(); end.Unregister(null);
    }
    /// <summary>Windows hands over a drive as "C:\", and the last \" of that arrives as a quote mark.</summary>
    internal static string Clean(string a) { a = a.Trim().Trim('"'); return a.Length == 2 && a[1] == ':' ? a + "\\" : a; }
    /// <summary>Asks every open file window to close, for an update. A copy that is still going is finished first.</summary>
    public static bool CloseAll() { if (!EventWaitHandle.TryOpenExisting(Tag + ".Quit", out var q)) return false; q.Set(); q.Dispose(); return true; }

    /// <summary>Takes that back, when a copy takes too long to wait for.</summary>
    public static void Stay() { if (EventWaitHandle.TryOpenExisting(Tag + ".Quit", out var q)) { q.Reset(); q.Dispose(); } }
    public static bool Running { get { if (!Mutex.TryOpenExisting(Tag, out var m)) return false; m.Dispose(); return true; } }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e); Resources = new ResourceDictionary { Source = new("pack://application:,,,/Driftdock;component/Ui/Styles.xaml") };
        string? folder = null, pick = null;
        if (_start is { } s) { if (Directory.Exists(s)) folder = Path.GetFullPath(s); else if (File.Exists(s)) { pick = Path.GetFullPath(s); folder = Path.GetDirectoryName(pick); } }
        _win = new(folder, pick) { ShowActivated = !App.Quiet }; MainWindow = _win; _win.Show(); Colours();
        _win.Activated += (_, _) => { if (DateTime.UtcNow - _at > TimeSpan.FromSeconds(50)) Colours(); };
        try
        {
            Directory.CreateDirectory(Store.Folder); _eye = new(Store.Folder, "*.json");
            void Ring(string? n) { if (n is "settings.json" or "colours.json") Dispatcher.BeginInvoke(Colours); } _eye.Renamed += (_, e) => Ring(e.Name); _eye.Changed += (_, e) => Ring(e.Name); _eye.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var tick = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMinutes(1) }; tick.Tick += (_, _) => { if (_win.IsActive) Colours(); }; tick.Start();
    }

    async void Colours()
    {
        if (_busy) { _again = true; return; } _busy = true; _at = DateTime.UtcNow;   // the dock wrote new colours during the last look
        try { do { _again = false; var got = await Task.Run(() => App.Running && Follower.Told() is { } dock ? dock : Wallpaper.Read(new Store().Now)); if (got != _scheme) { _scheme = got; Make.Colours(got); _win!.Colours(got); } } while (_again); }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException) { Log.Write("Could not read the wallpaper colours", ex); }
        finally { _busy = false; }
    }
}

using System.IO;
using System.Text.Json;

namespace Driftdock.Sys;

public sealed record Pin(string Name, string Target);
/// <summary>How often a reminder comes back.</summary>
public enum Every { Once, Day, Weekday, Week }
public sealed record Reminder(Guid Id, string Text, DateTime Due, Every Every = Every.Once);

/// <summary>Where the colours come from.</summary>
public enum Look { Wallpaper, Windows, Own }

public sealed record Settings
{
    public bool DockOn { get; init; } = true;
    public bool HideTaskbar { get; init; } = true;
    /// <summary>The dock slides away over a maximized window, and comes back at the bottom edge.</summary>
    public bool DockTuck { get; init; }
    public bool TuckOverMaximized { get; init; } = true;
    public Look Colours { get; init; }
    /// <summary>The owner's own gradient, like "#F05C62".</summary>
    public string ColourLeft { get; init; } = "#1C96AC";
    public string ColourRight { get; init; } = "#5B3FA8";
    public bool ClipboardOn { get; init; } = true;
    /// <summary>Copied texts the owner chose to keep. Only these are saved; the rest of the clipboard list never is.</summary>
    public List<string> Kept { get; init; } = [];
    public bool VideoMode { get; init; }
    /// <summary>Favourite websites, shown in search.</summary>
    public List<Site> Sites { get; init; } = [];
    /// <summary>The place the weather is shown for. Null: no weather, and nothing is asked online.</summary>
    public Spot? Weather { get; init; }
    /// <summary>Small bars in the closed pill that move with the sound.</summary>
    public bool MusicBars { get; init; } = true;
    /// <summary>Glass and everything that moves with the music. Off: plain bars that ask next to nothing of the graphics card.</summary>
    public bool Graphics { get; init; } = true;
    /// <summary>Waves inside the dock while a song plays.</summary>
    public bool DockWaves { get; init; } = true;
    /// <summary>The big picture on the desktop while a song plays.</summary>
    public Scene Scene { get; init; } = Scene.Bars;
    /// <summary>Keep a list of file names and sizes, for instant search. Off deletes it.</summary>
    public bool FileList { get; init; } = true;
    /// <summary>The file window was put on the dock once. Taken off by its owner, it stays off.</summary>
    public bool FilesPinned { get; init; }
    public bool DailyUpdateCheck { get; init; }
    public DateTime? LastUpdateCheck { get; init; }
    /// <summary>The shortcut that opens the pill: Windows' modifier bits (1 Alt, 2 Ctrl, 4 Shift) and a key code.</summary>
    public int HotkeyMods { get; init; } = 3;
    public int HotkeyKey { get; init; } = 0x20;
    public List<Pin>? Pins { get; init; }
    /// <summary>Driftdock's own Start menu, on the dock and on the Windows key.</summary>
    public bool OwnStart { get; init; } = true;
    /// <summary>Null until something is pinned or removed: then a few common apps are shown.</summary>
    public List<Pin>? StartPins { get; init; }
    public List<Reminder> Reminders { get; init; } = [];
}

public enum Scene { Off, Bars, Glow, Ring }

/// <summary>Settings and reminders in one small file. Written to a side file first, so a crash can't leave half a file.</summary>
public sealed class Store
{
    public static string Folder => Log.Folder;
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };

    readonly string _file;
    public Settings Now { get; private set; }
    public event Action? Changed;

    public Store(string? folder = null) { _file = Path.Combine(folder ?? Folder, "settings.json"); Now = Read(); }

    Settings Read()
    {
        try
        {
            if (!File.Exists(_file)) return new();
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(_file), Json) ?? new();
            return s with { Reminders = s.Reminders ?? [], Kept = s.Kept ?? [], Sites = Sys.Sites.Clean(s.Sites) };
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            try { File.Copy(_file, _file + ".broken", true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return new();
        }
    }

    public void Set(Func<Settings, Settings> change)
    {
        Now = change(Now); Save(); Changed?.Invoke();
    }

    void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            File.WriteAllText(_file + ".new", JsonSerializer.Serialize(Now, Json));
            for (int i = 0; ; i++)
                try { File.Move(_file + ".new", _file, true); break; }
                catch (Exception ex) when (i < 10 && (ex is IOException || ex is UnauthorizedAccessException)) { Thread.Sleep(15); }   // a backup or virus scanner has it open for a moment
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log.Write("Could not save settings", ex); }
    }
}

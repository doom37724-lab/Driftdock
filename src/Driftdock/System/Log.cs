using System.IO;

namespace Driftdock.Sys;

/// <summary>Small text files next to the settings. They stay on this PC. The app and its guard both write here.</summary>
public static class Log
{
    /// <summary>Where settings, reminders and these files are.</summary>
    public static string Folder { get; } = Environment.GetEnvironmentVariable("DRIFTDOCK_DATA") is { Length: > 0 } test ? test
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Driftdock");
    static readonly object Gate = new();

    public static void Write(string what, Exception? ex = null) => Add("errors.log", $"{what}{(ex is null ? "" : $": {ex.GetType().Name} 0x{ex.HResult:X8}\n{ex.StackTrace}")}");
    /// <summary>Every time Driftdock closes, and why.</summary>
    public static void Closed(string why) => Add("closed.log", why);

    static void Add(string name, string line)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Folder);
                var f = Path.Combine(Folder, name);
                if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Move(f, f + ".old", true);
                File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}\n");
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

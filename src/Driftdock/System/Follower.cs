using System.IO;
using System.Text.Json;

namespace Driftdock.Sys;

/// <summary>
/// Decides when the colours really change. A moving wallpaper looks a little different every time, and a new one fades in over the
/// old one, so other colours only count once several looks in a row agree on them.
/// </summary>
sealed class Follower
{
    /// <summary>After a new wallpaper: when to look, in milliseconds. It can take some seconds to load.</summary>
    public static readonly int[] Swap = [250, 650, 1050, 1500, 2100, 2800, 3700, 5000, 7000];
    /// <summary>Just checking: wallpaper programs that give no sign at all are noticed this way.</summary>
    public static readonly int[] Check = [0, 1500, 3500];
    Scheme _last; int _same;

    /// <param name="need">How many looks in a row have to agree</param>
    /// <returns>True when these are the new colours</returns>
    public bool Offer(Scheme now, Scheme got, int need)
    {
        if (Near(now, got)) { _same = 0; return false; }
        _same = _same > 0 && Near(_last, got) ? _same + 1 : 1; _last = got; if (_same < need) return false; _same = 0; return true;
    }
    public bool Doubts => _same > 0;

    /// <summary>So alike that a change would only look restless.</summary>
    internal static bool Near(Scheme a, Scheme b)
    {
        return Far(a.Accent, b.Accent) <= 34 && Far(a.Accent2, b.Accent2) <= 60 && Math.Abs(a.Cover - b.Cover) <= 14;
        static int Far(Rgb x, Rgb y) => Math.Max(Math.Abs(x.R - y.R), Math.Max(Math.Abs(x.G - y.G), Math.Abs(x.B - y.B)));
    }

    // the file window is a program of its own; it takes the dock's colours instead of looking for itself, so both always match
    static string FileName => Path.Combine(Log.Folder, "colours.json");
    public static void Tell(Scheme s) { try { Directory.CreateDirectory(Log.Folder); File.WriteAllText(FileName + ".new", JsonSerializer.Serialize(s)); File.Move(FileName + ".new", FileName, true); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } }
    public static Scheme? Told() { try { return File.Exists(FileName) && JsonSerializer.Deserialize<Scheme>(File.ReadAllText(FileName)) is { Cover: > 0 } s ? s : null; } catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; } }
}

namespace Driftdock.Sys;

/// <summary>
/// What the guard does once Driftdock is gone. Driftdock raises a flag before it closes on purpose. No flag means that
/// something else ended it: the guard then writes down what it knows and opens Driftdock again.
/// </summary>
static class Comeback
{
    /// <summary>Tells a new Driftdock that the guard opened it, and how many times in a row that makes.</summary>
    public const string Word = "--back";
    /// <summary>After this many times in a row it stays closed, so a fault can't open and close it all day.</summary>
    public const int Most = 3;
    public static readonly TimeSpan Settled = TimeSpan.FromMinutes(10);

    /// <summary>Driftdock keeps this flag for as long as it runs, so the guard can't miss it.</summary>
    public static EventWaitHandle Flag(int id) => new(false, EventResetMode.ManualReset, $@"Local\Driftdock.Leaving.{id}");

    /// <summary>Raised by a guard once it watches that Driftdock. The guard that opened it can then go.</summary>
    public static EventWaitHandle Watched(int id) => new(false, EventResetMode.ManualReset, $@"Local\Driftdock.Watched.{id}");

    /// <summary>The number Driftdock leaves behind when Windows signs out or shuts down. The flag stays down then: another program can still stop that.</summary>
    public const int Ending = 0x5E0FF;

    /// <summary>There only while a guard waits to see whether the shutdown goes on. Raised by --quit and by a Driftdock somebody opened: both mean that guard has nothing left to do.</summary>
    static string Waits => @"Local\Driftdock.Waits" + (Environment.GetEnvironmentVariable("DRIFTDOCK_DATA") is { Length: > 0 } ? ".Test" : "");
    public static EventWaitHandle Waiting() => new(false, EventResetMode.ManualReset, Waits);
    public static void LetGo() { if (EventWaitHandle.TryOpenExisting(Waits, out var w)) { w.Set(); w.Dispose(); } }

    /// <summary>True once Windows hasn't been signing out for a while without a break, so somebody stopped it. In a real one Windows ends the guard while it waits here.</summary>
    public static bool CalledOff(Func<bool> signingOut, WaitHandle letGo, TimeSpan calm)
    {
        var t = System.Diagnostics.Stopwatch.StartNew();
        while (t.Elapsed < calm) { if (letGo.WaitOne(100)) return false; if (signingOut()) t.Restart(); }
        return !letGo.WaitOne(0);
    }

    /// <summary>The number to give the next one, or null when Driftdock should stay closed.</summary>
    public static int? Next(bool onPurpose, bool signingOut, TimeSpan ran, int times)
    {
        if (onPurpose || signingOut) return null;
        if (ran >= Settled) times = 0;
        return times < Most ? times + 1 : null;
    }

    /// <summary>The number behind <see cref="Word"/>, 0 for a normal start.</summary>
    public static int Times(string[] args) => Array.IndexOf(args, Word) is var i && i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var n) ? Math.Clamp(n, 0, Most) : 0;

    /// <summary>What the number a program leaves behind says about how it ended.</summary>
    public static string Meaning(int? code) => code is not { } c ? "Windows didn't say how" : unchecked((uint)c) switch
    {
        0 => "it ended without an error, but nobody asked Driftdock to quit",
        1 or 0xFFFFFFFF => "another program ended it, or End task in Task Manager",
        0xC0000005 => "a memory error",
        0xC0000374 => "damaged memory",
        0xC0000409 or 0x80131623 or 0x80131506 => "a serious error that Windows or .NET stopped",
        0xC00000FD => "it ran out of stack",
        0xC0000017 or 0xC000012D or 0x8007000E => "the PC had no memory left",
        0xE0434352 => "an error in Driftdock itself, see errors.log",
        0x40010004 or 0xC000013A => "Windows ended it",
        _ => "an unknown reason"
    };

    public static string Words(TimeSpan t) => t.TotalMinutes < 1 ? $"{Math.Max(0, (int)t.TotalSeconds)} s" : t.TotalHours < 1 ? $"{(int)t.TotalMinutes} min" : $"{(int)t.TotalHours} h {t.Minutes} min";
}

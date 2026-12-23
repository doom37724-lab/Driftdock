using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>One program that can make sound right now.</summary>
/// <param name="Key">Its program file, or "" for Windows' own sounds. Several sounds of one program count as one.</param>
sealed record AppSound(string Key, string Name, float Level, bool Muted);

/// <summary>The volume of each app (what Windows calls its volume mixer), and how loud the PC is this moment.</summary>
static class Mixer
{
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager { [PreserveSig] int a(); [PreserveSig] int b(); [PreserveSig] int GetSessionEnumerator(out ISessions s); }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions { [PreserveSig] int GetCount(out int n); [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession
    {
        [PreserveSig] int GetState(out int state); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i();
        void j(); void k(); [PreserveSig] int GetProcessId(out uint pid); [PreserveSig] int IsSystemSoundsSession();
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimple { [PreserveSig] int SetMasterVolume(float f, nint c); [PreserveSig] int GetMasterVolume(out float f); [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, nint c); [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeter { [PreserveSig] int GetPeakValue(out float f); }

    /// <summary>A test copy only pretends, so a test can never change how loud the owner's programs are.</summary>
    static readonly List<AppSound>? Fake = App.Test ? [new(@"C:\Windows\System32\charmap.exe", "Music player", .8f, false), new(@"C:\Windows\explorer.exe", "Voice chat", .55f, false), new("", "Windows sounds", .3f, false)] : null;

    static void Each(Action<string, bool, ISimple> see)
    {
        if (Audio.Part<IManager>() is not { } m || m.GetSessionEnumerator(out var all) != 0 || all.GetCount(out int n) != 0) return;
        for (int i = 0; i < n; i++)
        {
            if (all.GetSession(i, out var o) != 0 || o is not ISession s || o is not ISimple v || s.GetState(out int state) != 0 || state == 2) continue;   // 2: that program is gone
            string? key = s.IsSystemSoundsSession() == 0 ? "" : s.GetProcessId(out var pid) >= 0 && pid != 0 && pid != Environment.ProcessId ? File(pid) : null;
            if (key is not null) see(key, state == 1, v);
        }
    }
    static string? File(uint pid)
    {
        var p = Native.OpenProcess(0x1000, false, pid); if (p == 0) return null;
        try { var s = new System.Text.StringBuilder(1024); int n = 1024; return Native.QueryFullProcessImageNameW(p, 0, s, ref n) ? s.ToString() : null; }
        finally { Native.CloseHandle(p); }
    }

    /// <summary>Programs by name, Windows' own sounds last. Not for the screen's thread: it can take a moment.</summary>
    public static List<AppSound> Read()
    {
        if (Fake is not null) lock (Fake) return [.. Fake];
        return Audio.Ask(() =>
        {
            var got = new Dictionary<string, AppSound>(StringComparer.OrdinalIgnoreCase);
            Each((key, playing, v) =>
            {
                if (v.GetMasterVolume(out var f) != 0 || v.GetMute(out var mute) != 0 || got.ContainsKey(key) && !playing) return;   // the one that plays counts
                got[key] = new(key, key.Length == 0 ? "Windows sounds" : AppWindows.Name(key), f, mute);
            });
            return Order(got.Values);
        }, []);
    }
    internal static List<AppSound> Order(IEnumerable<AppSound> all) => [.. all.OrderBy(a => a.Key.Length == 0).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>Sets one app's volume (0 to 1) or silences it. Windows remembers it for that app.</summary>
    public static void Set(string key, float? level, bool? mute)
    {
        if (Fake is not null) { lock (Fake) { int i = Fake.FindIndex(a => a.Key == key); if (i >= 0) Fake[i] = Fake[i] with { Level = level ?? Fake[i].Level, Muted = mute ?? Fake[i].Muted }; } return; }
        Audio.Ask(() =>
        {
            Each((k, _, v) => { if (!AppWindows.Same(k, key)) return; if (level is { } f) v.SetMasterVolume(Math.Clamp(f, 0, 1), 0); if (mute is { } m) v.SetMute(m, 0); });
            return 0;
        }, 0);
    }

    static IMeter? _meter; static long _asked;
    /// <summary>How loud the speakers are this moment, 0 to 1. Only a number from Windows: the sound itself is never listened to.</summary>
    public static float Loud()
    {
        if (App.Test) return (float)(.55 + .4 * Math.Sin(Environment.TickCount64 / 170.0));
        long now = Environment.TickCount64;
        if (_meter is null ? now - _asked > 1000 : now - _asked > 5000) { _asked = now; _meter = Audio.Ask(Audio.Part<IMeter>, null); }   // other speakers may have been chosen
        if (_meter is not { } m) return 0;
        if (Audio.Ask(() => m.GetPeakValue(out var f) == 0 ? f : -1, -1) is var v && v >= 0) return v;
        _meter = null; return 0;
    }
}

/// <summary>
/// Turns the loudness into a row of waves: every beat starts in the middle and runs out to both sides. Made from how loud
/// the PC is and nothing else, so no sound has to be recorded for it.
/// </summary>
sealed class Waves(int count)
{
    const int Memory = 64;
    float _top = .1f, _last; int _step; readonly float[] _past = new float[Memory], _now = new float[count];
    public IReadOnlyList<float> Now => _now;
    /// <summary>The beat of this moment, 0 to 1.</summary>
    public float Pulse { get; private set; }
    public void Clear() { Array.Clear(_past); Array.Clear(_now); Pulse = _last = 0; }

    /// <returns>True when something moved enough to draw it again</returns>
    public bool Next(float loud)
    {
        loud = float.IsFinite(loud) ? Math.Clamp(loud, 0, 1) : 0; _step++; _top = Math.Max(Math.Max(loud, .02f), _top * .997f);
        float part = loud < .002f ? 0 : loud / _top, hit = Math.Clamp(part * part * .75f + Math.Max(0, part - _last) * .8f, 0, 1); _last = part;
        Pulse = hit > Pulse ? Pulse + (hit - Pulse) * .6f : Math.Max(hit, Pulse - .045f); if (Pulse < .005f) Pulse = 0;
        _past[_step % Memory] = Pulse; bool moved = false;
        for (int i = 0; i < count; i++)
        {
            float far = Math.Abs(i - (count - 1) / 2f) / (count / 2f), k = far * 32;
            float v = _past[(_step - (int)(far * 16) + Memory) % Memory] * (1 - .5f * far) * (.62f + .38f * MathF.Sin(k * 1.35f + _step * .11f) * MathF.Cos(k * .53f - _step * .07f));
            float b = _now[i] + (v - _now[i]) * (v > _now[i] ? .6f : .28f); if (b < .004f) b = 0; if (Math.Abs(b - _now[i]) > .001f) moved = true; _now[i] = b;
        }
        return moved;
    }
}

/// <summary>Turns the loudness into four small bars that jump up fast and sink slowly. Quiet songs move as much as loud ones.</summary>
sealed class Beat
{
    public const int Bars = 4;
    float _top = .1f, _last; readonly float[] _bars = new float[Bars]; int _step;
    public IReadOnlyList<float> Now => _bars;

    /// <returns>True when something moved enough to draw it again</returns>
    public bool Next(float loud)
    {
        loud = float.IsFinite(loud) ? Math.Clamp(loud, 0, 1) : 0; _step++;
        _top = Math.Max(Math.Max(loud, .02f), _top * .995f);
        float part = loud < .002f ? 0 : loud / _top, jump = Math.Max(0, part - _last); _last = part; bool moved = false;
        for (int i = 0; i < Bars; i++)
        {
            float sway = .72f + .28f * MathF.Sin(_step * (.31f + .17f * i) + i * 1.9f), to = Math.Clamp(part * part * sway + jump * .5f, 0, 1);
            float b = to > _bars[i] ? _bars[i] + (to - _bars[i]) * .65f : Math.Max(to, _bars[i] - .09f);
            if (b < .01f) b = 0; if (Math.Abs(b - _bars[i]) > .004f) moved = true; _bars[i] = b;
        }
        return moved;
    }
}

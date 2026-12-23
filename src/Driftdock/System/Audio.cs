using System.Runtime.InteropServices;

namespace Driftdock.Sys;

sealed record Speaker(string Id, string Name, bool Current);

/// <summary>Windows' own volume, microphone mute and the choice of speakers.</summary>
static class Audio
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfig { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out ICollection c); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICollection { void GetCount(out int n); void Item(int i, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int ctx, nint p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
        [PreserveSig] int OpenPropertyStore(int mode, out IProps p);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IProps { void GetCount(out int n); void GetAt(int i, out PropKey k); [PreserveSig] int GetValue(ref PropKey k, out PropVariant v); }
    [StructLayout(LayoutKind.Sequential)] struct PropKey { public Guid F; public int P; }
    [StructLayout(LayoutKind.Sequential)] struct PropVariant { public short Vt; short a, b, c; public nint P; nint q; }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        void RegisterControlChangeNotify(nint n); void UnregisterControlChangeNotify(nint n); void GetChannelCount(out int n);
        void SetMasterVolumeLevel(float f, nint c); void SetMasterVolumeLevelScalar(float f, nint c);
        void GetMasterVolumeLevel(out float f); void GetMasterVolumeLevelScalar(out float f);
        void SetChannelVolumeLevel(int n, float f, nint c); void SetChannelVolumeLevelScalar(int n, float f, nint c);
        void GetChannelVolumeLevel(int n, out float f); void GetChannelVolumeLevelScalar(int n, out float f);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool m, nint c); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
    }
    // Windows has no public way to change the default speakers; this is the one most audio tools use
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPolicyConfig
    {
        void a(); void b(); void c(); void d(); void e(); void f(); void g(); void h(); void i(); void j();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    const int Out = 0, In = 1;

    static IVolume? Volume(int flow) => Part<IVolume>(flow);
    /// <summary>One of the things Windows' speakers (or microphone) can do, or null when there are none.</summary>
    internal static T? Part<T>(int flow) where T : class
    {
        var all = (IEnumerator)new Enumerator();
        if (all.GetDefaultAudioEndpoint(flow, 1, out var d) != 0) return null;
        var iid = typeof(T).GUID;
        return d.Activate(ref iid, 23, 0, out var o) == 0 ? (T)o : null;
    }
    internal static T? Part<T>() where T : class => Part<T>(Out);
    internal static T Ask<T>(Func<T> ask, T otherwise) { try { return ask(); } catch (Exception ex) when (ex is COMException or InvalidCastException) { return otherwise; } }

    /// <summary>0 to 1, or null when there are no speakers.</summary>
    public static float? Level => Ask<float?>(() => { if (Volume(Out) is not { } v) return null; v.GetMasterVolumeLevelScalar(out var f); return f; }, null);
    public static void SetLevel(float f) => Ask(() => { if (Volume(Out) is { } v) { v.SetMasterVolumeLevelScalar(Math.Clamp(f, 0, 1), 0); if (f > 0) v.SetMute(false, 0); } return 0; }, 0);
    public static bool? Muted => Mute(Out);
    public static bool? MicMuted => Mute(In);
    static bool? Mute(int flow) => Ask<bool?>(() => { if (Volume(flow) is not { } v) return null; v.GetMute(out var m); return m; }, null);
    public static void SetMuted(bool m) => SetMute(Out, m);
    public static void SetMicMuted(bool m) => SetMute(In, m);
    static void SetMute(int flow, bool m) => Ask(() => Volume(flow)?.SetMute(m, 0) ?? 0, 0);

    public static List<Speaker> Speakers() => Ask(() =>
    {
        var list = new List<Speaker>();
        var all = (IEnumerator)new Enumerator();
        string now = ""; if (all.GetDefaultAudioEndpoint(Out, 1, out var def) == 0) def.GetId(out now);
        if (all.EnumAudioEndpoints(Out, 1, out var c) != 0) return list;
        c.GetCount(out int n);
        for (int i = 0; i < n; i++)
        {
            c.Item(i, out var d); d.GetId(out var id);
            var key = new PropKey { F = new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), P = 14 };
            if (d.OpenPropertyStore(0, out var p) != 0 || p.GetValue(ref key, out var v) != 0) continue;
            var name = v.Vt == 31 ? Marshal.PtrToStringUni(v.P) : null; PropVariantClear(ref v);
            if (name is not null) list.Add(new(id, name, id == now));
        }
        return list;
    }, []);

    public static void Use(string id) => Ask(() => { var p = (IPolicyConfig)new PolicyConfig(); for (int role = 0; role < 3; role++) p.SetDefaultEndpoint(id, role); return 0; }, 0);
}

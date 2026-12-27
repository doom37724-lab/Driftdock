using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>
/// Lets a press of the Windows key alone open Driftdock's Start menu. It only tells the Windows key from other keys; which other key
/// it was is never looked at, kept or sent. The one exception: when folders open in Driftdock, Windows key + E is looked for too, and that E
/// is the only key ever held back, because today's Windows opens File Explorer with it whatever is set. Windows key + anything else works as always.
/// Switched off while something is full screen, so games never meet it.
/// </summary>
static class WinKey
{
    delegate nint Hook(int code, nint msg, ref KEY k);
    [StructLayout(LayoutKind.Sequential)] struct KEY { public uint Code, Scan, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] struct MSG { public nint H; public uint M; public nint W, L; public uint T; public int X, Y; }
    [DllImport("user32.dll", SetLastError = true)] static extern nint SetWindowsHookExW(int kind, Hook h, nint module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint h, int code, nint msg, ref KEY k);
    [DllImport("user32.dll")] static extern int GetMessageW(out MSG m, nint h, uint a, uint b);
    [DllImport("user32.dll")] static extern bool PeekMessageW(out MSG m, nint h, uint a, uint b, uint how);
    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint msg, nint w, nint l);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] static extern nint GetModuleHandleW(nint none);

    /// <summary>Two key codes no keyboard has. The first, pressed during the Windows key, keeps Windows' own Start closed; the second tells the app to open its own.</summary>
    const byte Mask = 0xE8; public const byte Signal = 0x9F;
    /// <summary>A third one, pressed by Driftdock itself: Windows only lets a program take the keyboard right after a key was meant for it.</summary>
    public const byte Knock = 0x9E, Files = 0x9D;   // the last one: Windows key + E was pressed
    static Thread? _thread; static uint _id; static Hook? _hook; static readonly Keys Now = new();
    /// <summary>Marks a key sent by Driftdock's own check on the real screen, so that it counts like one from the keyboard.</summary>
    internal const nint Practice = 0x44524654;

    /// <param name="start">The key alone opens Driftdock's Start</param>
    /// <param name="folders">Windows key + E opens Driftdock's file window</param>
    public static void Watch(bool start, bool folders)
    {
        Now.Start = start; Now.Folders = folders; bool value = start || folders; if (value == _thread is not null) return;
        if (!value) { PostThreadMessageW(_id, 0x12, 0, 0); _thread!.Join(1000); _thread = null; return; }
        using var ready = new ManualResetEventSlim();
        // its own thread, so a busy moment in the app can never slow down typing
        _thread = new(() =>
            {
                _id = GetCurrentThreadId(); Now.Clear(); _hook = Seen; var h = SetWindowsHookExW(13, _hook, GetModuleHandleW(0), 0);
                PeekMessageW(out _, 0, 0, 0, 0);   // from here on, this thread can be told to stop
                ready.Set(); if (h == 0) Log.Write("The Windows key can't be followed", new System.ComponentModel.Win32Exception());
                while (GetMessageW(out var m, 0, 0, 0) > 0) if (m.M == 0x8001) Native.Press((byte)m.W);
                if (h != 0) UnhookWindowsHookEx(h);
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
        _thread.Start(); ready.Wait(1000);
    }

    /// <summary>Not from inside the hook: there it would arrive before the key that is being looked at.</summary>
    static void Send(byte key) => PostThreadMessageW(_id, 0x8001, key, 0);

    static nint Seen(int code, nint msg, ref KEY k)
    {
        if (code == 0 && ((k.Flags & 0x10) == 0 || k.Extra == Practice))   // keys sent by programs don't count
        {
            var (hold, a, b) = Now.Next(k.Code, msg is 0x101 or 0x105, k.Time, k.Code == Keys.E && Others(), k.Code != Keys.E || Held); if (a != 0) Send(a); if (b != 0) Send(b);
            if (hold) return 1;
        }
        return CallNextHookEx(0, code, msg, ref k);
    }
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
    /// <summary>A Windows key is down right now, asked from Windows itself.</summary>
    public static bool Held => GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0;
    static bool Others() => GetAsyncKeyState(0x10) < 0 || GetAsyncKeyState(0x11) < 0 || GetAsyncKeyState(0x12) < 0;

    /// <summary>What to do with each key, apart from Windows so it can be tested.</summary>
    internal sealed class Keys
    {
        public const uint E = 0x45; public volatile bool Start, Folders; bool _down, _alone, _masked, _held; uint _last;
        public void Clear() => _down = _alone = _masked = _held = false;
        /// <param name="others">Ctrl, Shift or Alt is down too</param>
        /// <param name="really">Windows says too that the Windows key is down. Its release is missed when it happens above an administrator's window or on the lock screen, and then a typed E must stay an E</param>
        /// <returns>Whether Windows must not get this key, and the signals to send</returns>
        public (bool hold, byte a, byte b) Next(uint key, bool up, uint time, bool others, bool really = true)
        {
            if (key is 0x5B or 0x5C)
            {
                if (up) { bool open = _alone && _masked && Start; _down = _alone = _masked = false; return (false, open ? Signal : (byte)0, 0); }
                // locking the PC hides the release from us: after a while without repeats it is a new press
                bool fresh = !_down || time - _last > 1500; _last = time; if (!fresh) return default;
                _down = _alone = true; _masked = Start; return (false, Start ? Mask : (byte)0, 0);
            }
            if (key == E && _held) { if (up) _held = false; return (true, 0, 0); }   // Windows never saw it go down, so it doesn't see the rest either
            if (up) return default;
            if (!really) _down = _alone = _masked = false;
            bool mine = key == E && _down && Folders && !others && time - _last < 5000; _alone = false; if (!mine) return default;
            _held = true; return (true, _masked ? (byte)0 : Mask, Files);   // without the mask, Windows would take the Windows key for pressed alone
        }
    }
}

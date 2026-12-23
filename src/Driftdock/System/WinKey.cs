using System.Runtime.InteropServices;

namespace Driftdock.Sys;

/// <summary>
/// Lets a press of the Windows key alone open Driftdock's Start menu. It only tells the Windows key from other keys; which other key
/// it was is never looked at, kept or sent. No key is ever held back, so Windows key + anything works as always.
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
    public const byte Knock = 0x9E;
    static Thread? _thread; static uint _id; static Hook? _hook; static bool _down, _alone; static uint _last;

    public static bool On
    {
        set
        {
            if (value == _thread is not null) return;
            if (!value) { PostThreadMessageW(_id, 0x12, 0, 0); _thread!.Join(1000); _thread = null; return; }
            using var ready = new ManualResetEventSlim();
            // its own thread, so a busy moment in the app can never slow down typing
            _thread = new(() =>
            {
                _id = GetCurrentThreadId(); _down = _alone = false; _hook = Seen; var h = SetWindowsHookExW(13, _hook, GetModuleHandleW(0), 0);
                PeekMessageW(out _, 0, 0, 0, 0);   // from here on, this thread can be told to stop
                ready.Set(); if (h == 0) Log.Write("The Windows key can't be followed", new System.ComponentModel.Win32Exception());
                while (GetMessageW(out var m, 0, 0, 0) > 0) if (m.M == 0x8001) Native.Press((byte)m.W);
                if (h != 0) UnhookWindowsHookEx(h);
            }) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _thread.Start(); ready.Wait(1000);
        }
    }

    /// <summary>Not from inside the hook: there it would arrive before the key that is being looked at.</summary>
    static void Send(byte key) => PostThreadMessageW(_id, 0x8001, key, 0);

    static nint Seen(int code, nint msg, ref KEY k)
    {
        if (code == 0 && (k.Flags & 0x10) == 0)   // keys sent by programs don't count
        {
            bool up = msg is 0x101 or 0x105;
            if (k.Code is not (0x5B or 0x5C)) { if (!up) _alone = false; }
            else if (!up)
            {
                // locking the PC hides the release from us: after a while without repeats it is a new press
                if (!_down || k.Time - _last > 1500) { _down = _alone = true; Send(Mask); }
                _last = k.Time;
            }
            else { _down = false; if (_alone) Send(Signal); _alone = false; }
        }
        return CallNextHookEx(0, code, msg, ref k);
    }
}

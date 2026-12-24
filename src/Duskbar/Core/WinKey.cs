// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;

namespace Duskbar.Notch;

internal enum KeyAct { Pass, Eat, Start, Settings, Search }

/// <summary>Decides what a key press means. It remembers only whether the Windows key was pressed alone, never what was typed.</summary>
internal sealed class WinKeyRules
{
    private bool _down, _alone;
    private int _eaten;
    public volatile bool Start, Settings, Quiet;

    /// <param name="winHeld">The Windows key was already down before this event.</param>
    /// <param name="others">Ctrl, Shift or Alt is down.</param>
    public KeyAct See(int key, bool down, bool winHeld, bool others)
    {
        if (key is 0x5B or 0x5C)
        {
            if (down) { if (!_down || !winHeld) _alone = !others; _down = true; return KeyAct.Pass; }
            var open = _alone && Start && !Quiet;
            _down = _alone = false;
            return open ? KeyAct.Start : KeyAct.Pass;
        }
        if (!down) { if (key != _eaten) return KeyAct.Pass; _eaten = 0; return KeyAct.Eat; }
        _alone = false;
        if (key == _eaten) return KeyAct.Eat; // held down
        if (!winHeld || others || Quiet) return KeyAct.Pass;
        var act = key == 0x49 && Settings ? KeyAct.Settings : key is 0x53 or 0x51 && Start ? KeyAct.Search : KeyAct.Pass; // I, S, Q
        if (act != KeyAct.Pass) _eaten = key;
        return act;
    }
}

/// <summary>Sends the Windows key and Win+I to the notch's own Start and Settings. Windows gets both back the moment the notch closes.</summary>
internal sealed class WinKey : IDisposable
{
    private static readonly IntPtr Mine = (IntPtr)0x0DEF06;
    private const ushort Nothing = 0xE8; // a key code no program uses; it keeps Windows from opening its own Start
    private readonly Action<KeyAct> _act;
    private readonly Hook _hook; // held here so it is never collected while Windows calls it
    private readonly Thread _thread;
    private uint _id;
    public WinKeyRules Rules { get; } = new();

    public WinKey(Action<KeyAct> act)
    {
        _act = act; _hook = OnKey;
        using var ready = new ManualResetEventSlim();
        // A thread of its own, so typing never waits for the notch to draw.
        _thread = new(() =>
        {
            _id = GetCurrentThreadId();
            var h = SetWindowsHookEx(13, _hook, GetModuleHandle(null), 0);
            PeekMessage(out _, IntPtr.Zero, 0, 0, 0);
            ready.Set();
            while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
            if (h != IntPtr.Zero) UnhookWindowsHookEx(h);
        }) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Windows key" };
        _thread.Start();
        ready.Wait(2000);
    }

    public void Dispose() => PostThreadMessage(_id, 0x12, IntPtr.Zero, IntPtr.Zero);

    private IntPtr OnKey(int code, IntPtr message, ref Data key)
    {
        if (code != 0 || key.Extra == Mine) return CallNextHookEx(IntPtr.Zero, code, message, ref key);
        var act = Rules.See(key.Code, (key.Flags & 0x80) == 0, Held(0x5B) || Held(0x5C), Held(0x10) || Held(0x11) || Held(0x12));
        if (act == KeyAct.Pass) return CallNextHookEx(IntPtr.Zero, code, message, ref key);
        if (act == KeyAct.Eat) return (IntPtr)1;
        // Windows only opens Start when nothing else was pressed in between. The key's release is passed on, so it never sticks.
        var sent = act == KeyAct.Start ? Send((Nothing, 0), (Nothing, 2), ((ushort)key.Code, 3)) : Send((Nothing, 0), (Nothing, 2));
        if (!sent && act == KeyAct.Start) return CallNextHookEx(IntPtr.Zero, code, message, ref key);
        _act(act);
        return (IntPtr)1;
    }

    private static bool Held(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;

    private static bool Send(params (ushort Code, uint Flags)[] keys)
    {
        var list = keys.Select(k => new Native.Key { Type = 1, Code = k.Code, Flags = k.Flags, Extra = Mine }).ToArray();
        return Native.SendInput((uint)list.Length, list, Marshal.SizeOf(typeof(Native.Key))) == list.Length;
    }

    /// <summary>Windows lets only the program that had the last input come to the front. An unused key makes that this one.</summary>
    public static void Front(IntPtr window) { Send((Nothing, 0), (Nothing, 2)); Native.SetForegroundWindow(window); }

    private delegate IntPtr Hook(int code, IntPtr message, ref Data key);
    [StructLayout(LayoutKind.Sequential)] private struct Data { public int Code, Scan, Flags, Time; public IntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Message { public IntPtr Window; public uint Id; public IntPtr W, L; public uint Time; public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr SetWindowsHookEx(int kind, Hook hook, IntPtr module, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, ref Data key);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern int GetMessage(out Message m, IntPtr h, uint from, uint to);
    [DllImport("user32.dll")] private static extern bool PeekMessage(out Message m, IntPtr h, uint from, uint to, uint remove);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, uint message, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
}

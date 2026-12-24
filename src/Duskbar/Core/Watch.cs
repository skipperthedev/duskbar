// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Duskbar.Notch;

public enum Front { Desktop, Window, Maximized, Fullscreen }

/// <summary>Looks twice a second at which window is in front, so the notch and dock can step aside.</summary>
public sealed class Watch
{
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };
    public Front Front { get; private set; } = Front.Desktop;
    internal Native.Box Area { get; private set; }
    public event Action? FrontChanged;
    public event Action? Tick;

    public Watch() => _timer.Tick += (_, _) => Look();
    public void Start() { Look(); _timer.Start(); }

    /// <summary>Only for pictures of the design.</summary>
    internal Front? Pretend { get; set; }

    private void Look()
    {
        var (front, area) = Pretend is { } p ? (p, default) : Read();
        Area = area;
        if (front != Front) { Front = front; FrontChanged?.Invoke(); }
        Tick?.Invoke();
    }

    private static (Front, Native.Box) Read()
    {
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero || !Native.IsWindowVisible(h) || Native.IsIconic(h)) return (Front.Desktop, default);
        var name = Native.ClassOf(h);
        if (name is "Progman" or "WorkerW" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "Windows.UI.Core.CoreWindow" or "TopLevelWindowForOverflowXamlIsland") return (Front.Desktop, default);
        Native.GetWindowRect(h, out var box);
        var main = Native.MonitorFromWindow(IntPtr.Zero, 1);
        if (Native.MonitorFromWindow(h, 2) != main) return (Front.Window, box); // on another screen: nothing to make room for
        var info = new Native.Monitor { Size = Marshal.SizeOf(typeof(Native.Monitor)) };
        Native.GetMonitorInfo(main, ref info);
        return (Judge(box, info.All, Native.IsZoomed(h), (Native.GetLong(h, Native.Style).ToInt64() & (Native.Caption | Native.ThickFrame)) != 0), box);
    }

    /// <summary>With the taskbar away a maximized window covers the whole screen too. Its frame tells it from a game.</summary>
    internal static Front Judge(Native.Box window, Native.Box screen, bool zoomed, bool framed)
    {
        var covers = window.Left <= screen.Left && window.Top <= screen.Top && window.Right >= screen.Right && window.Bottom >= screen.Bottom;
        if (covers && !(zoomed && framed)) return Front.Fullscreen;
        return zoomed ? Front.Maximized : Front.Window;
    }
}

public static class Load
{
    private static long _idle, _all;

    /// <summary>Processor use since the last call, from 0 to 1.</summary>
    public static double Cpu()
    {
        Native.GetSystemTimes(out var idle, out var kernel, out var user);
        long all = kernel + user, spanIdle = idle - _idle, span = all - _all;
        (_idle, _all) = (idle, all);
        return span <= 0 ? 0 : Polyfill.Clamp(1 - (double)spanIdle / span, 0, 1);
    }
}

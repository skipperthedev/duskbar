// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;

namespace Duskbar.Notch;

/// <summary>Hides Windows' own taskbar while the dock stands in for it, and always gives it back.</summary>
internal static class Taskbar
{
    private static int? _before;
    private static DateTime _showUntil;
    public static bool IsAway { get; private set; }

    private static IEnumerable<IntPtr> Bars()
    {
        var main = Native.FindWindow("Shell_TrayWnd", null);
        if (main != IntPtr.Zero) yield return main;
        for (var h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;) yield return h;
    }

    private static int State(int? set = null)
    {
        var data = new Native.AppBar { Size = Marshal.SizeOf(typeof(Native.AppBar)), Window = Native.FindWindow("Shell_TrayWnd", null) };
        if (set is null) return (int)Native.SHAppBarMessage(4, ref data);
        data.Param = (IntPtr)set.Value;
        return (int)Native.SHAppBarMessage(10, ref data);
    }

    public static int Before => _before ??= State();

    public static void Hide()
    {
        _ = Before;
        IsAway = true;
        if ((State() & 1) == 0) State(1); // auto-hide frees the strip of screen the taskbar kept for itself
        foreach (var h in Bars()) Native.ShowWindow(h, 0);
    }

    /// <summary>Windows brings the taskbar back by itself after Explorer restarts or Start opens.</summary>
    public static void Keep()
    {
        if (!IsAway || DateTime.UtcNow < _showUntil) return;
        if (Bars().Any(Native.IsWindowVisible)) Hide();
    }

    public static void Restore(int? before = null)
    {
        IsAway = false;
        foreach (var h in Bars()) Native.ShowWindow(h, 8);
        if ((before ?? _before) is { } b) State(b);
    }

    /// <summary>Lends the real taskbar for a moment and opens its hidden icons, which only it can show.</summary>
    public static async void ShowHiddenIcons()
    {
        _showUntil = DateTime.UtcNow.AddSeconds(30);
        foreach (var h in Bars()) Native.ShowWindow(h, 8);
        await Task.Delay(120);
        Native.Press(Native.Win, 0x42); // Win+B puts the focus on the arrow
        for (var i = 0; i < 15 && Native.ClassOf(Native.GetForegroundWindow()) != "Shell_TrayWnd"; i++) await Task.Delay(60);
        // Enter opens the arrow. It is only pressed once the taskbar really has the keyboard, never into someone's document.
        if (Native.ClassOf(Native.GetForegroundWindow()) == "Shell_TrayWnd") Native.Press(0x0D);
        await Task.Delay(900);
        // Icons, their menus and the arrow's panel may all still be in use; once none is, the taskbar goes away again.
        while (DateTime.UtcNow < _showUntil && (Native.IsWindowVisible(Native.FindWindow("TopLevelWindowForOverflowXamlIsland", null)) || Native.IsWindowVisible(Native.FindWindow("#32768", null)))) await Task.Delay(300);
        await Task.Delay(400);
        _showUntil = default;
        Keep();
    }
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Windows.Media;
using Duskbar.Core;
using Microsoft.Win32;

namespace Duskbar.Notch;

/// <summary>Gives every program's title bar and border the theme's colours, and Windows its accent, through the settings Windows itself offers. No system file is touched.</summary>
internal sealed class Paint : IDisposable
{
    private const string Dwm = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", Accents = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", Personal = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private static readonly (string Key, string Name)[] Touched = [(Dwm, "AccentColor"), (Dwm, "AccentColorInactive"), (Dwm, "ColorPrevalence"), (Dwm, "ColorizationColor"), (Dwm, "ColorizationAfterglow"), (Accents, "AccentPalette"), (Accents, "AccentColorMenu"), (Accents, "StartColorMenu"), (Personal, "AppsUseLightTheme"), (Personal, "SystemUsesLightTheme")];
    private readonly Seen _seen; // held here so it is never collected while Windows calls it
    private readonly IntPtr _hook;
    private int _bar, _line, _text;

    public Paint()
    {
        _seen = (_, _, h, thing, _, _, _) => { if (thing == 0) One(h); };
        _hook = SetWinEventHook(3, 3, IntPtr.Zero, _seen, 0, 0, 2); // another program's window came to the front; far rarer than "a window was shown"
    }

    public void Use(Prefs prefs)
    {
        (_bar, _line, _text) = (Bgr(Look.Now.Window), Bgr(Look.Now.Line), Bgr("#F2F1EE"));
        if (prefs.WindowsBefore.Count == 0) prefs.WindowsBefore = [.. Touched.Select(t => Keep(t.Key, t.Name))];
        All(One);
        string bar = Look.Now.Window, side = Look.Now.Group; var accent = ((SolidColorBrush)Look.Accent).Color;
        Task.Run(() =>
        {
            var palette = PaletteOf(accent);
            var now = Registry.GetValue(Accents, "AccentPalette", null) as byte[];
            var changed = now is null || !now.SequenceEqual(palette);
            void Put(string key, string name, int value) { if (Registry.GetValue(key, name, null) is int i && i == value) return; Registry.SetValue(key, name, value, RegistryValueKind.DWord); changed = true; }
            if (changed) Registry.SetValue(Accents, "AccentPalette", palette, RegistryValueKind.Binary);
            int A(int at) => unchecked((int)0xFF000000) | palette[at + 2] << 16 | palette[at + 1] << 8 | palette[at];
            Put(Accents, "AccentColorMenu", A(12)); Put(Accents, "StartColorMenu", A(16));
            void Bars() { Put(Dwm, "AccentColor", unchecked((int)0xFF000000) | Bgr(bar)); Put(Dwm, "AccentColorInactive", unchecked((int)0xFF000000) | Bgr(side)); Put(Dwm, "ColorPrevalence", 1); }
            Bars();
            var glass = unchecked((int)0xC4000000) | accent.R << 16 | accent.G << 8 | accent.B;
            Put(Dwm, "ColorizationColor", glass); Put(Dwm, "ColorizationAfterglow", glass);
            Put(Personal, "AppsUseLightTheme", 0); Put(Personal, "SystemUsesLightTheme", 0);
            if (!changed) return;
            Pc.Announce("ImmersiveColorSet");
            // Windows answers by painting title bars in the accent. Ours go back once it is done.
            for (var i = 0; i < 4; i++) { Thread.Sleep(700); changed = false; Bars(); if (changed) SendNotifyMessage((IntPtr)0xffff, 0x320, (IntPtr)Bgr(bar), IntPtr.Zero); }
        });
    }

    private readonly HashSet<IntPtr> _done = [];
    /// <summary>Catches windows that opened without coming to the front.</summary>
    public void Sweep()
    {
        var now = new HashSet<IntPtr>();
        All(h => { now.Add(h); if (!_done.Contains(h)) One(h); });
        _done.Clear(); _done.UnionWith(now);
    }

    /// <summary>Windows' eight shades of one colour, from light to dark. The last one is fixed.</summary>
    internal static byte[] PaletteOf(Color c)
    {
        byte[] Mix(double to, double part) => [(byte)(c.R + (to - c.R) * part), (byte)(c.G + (to - c.G) * part), (byte)(c.B + (to - c.B) * part), 0];
        return [.. Mix(255, .6), .. Mix(255, .4), .. Mix(255, .2), .. Mix(0, 0), .. Mix(0, .2), .. Mix(0, .4), .. Mix(0, .6), 0x88, 0x17, 0x98, 0];
    }

    // ---- Putting it back

    private static string Keep(string key, string name) => Registry.GetValue(key, name, null) switch { int i => "i" + i, byte[] b => "b" + Convert.ToBase64String(b), _ => "" };

    /// <summary>Windows' own colours again, exactly as they were.</summary>
    public static void Undo(Prefs prefs)
    {
        for (var i = 0; i < Touched.Length && i < prefs.WindowsBefore.Count; i++)
        {
            var (key, name) = Touched[i]; var was = prefs.WindowsBefore[i];
            if (was.Length == 0) { using var k = Registry.CurrentUser.OpenSubKey(key.Substring(18), true); k?.DeleteValue(name, false); }
            else if (was[0] == 'i' && int.TryParse(was.Substring(1), out var n)) Registry.SetValue(key, name, n, RegistryValueKind.DWord);
            else if (was[0] == 'b') try { Registry.SetValue(key, name, Convert.FromBase64String(was.Substring(1)), RegistryValueKind.Binary); } catch (FormatException) { }
        }
        prefs.WindowsBefore = [];
        Task.Run(() => Pc.Announce("ImmersiveColorSet"));
    }

    public void Dispose()
    {
        UnhookWinEvent(_hook);
        (_bar, _line, _text) = (-1, -1, -1); // Windows' own colours
        All(One);
    }

    private static void All(Action<IntPtr> each) => Native.EnumWindows((h, _) => { if (Native.IsWindowVisible(h)) each(h); return true; }, IntPtr.Zero);

    private void One(IntPtr h)
    {
        if ((Native.GetLong(h, Native.Style).ToInt64() & 0x40000000 | Native.GetLong(h, Native.Style).ToInt64() & Native.Caption) != Native.Caption) return; // only real windows with a title bar
        var dark = 1;
        DwmSetWindowAttribute(h, 20, ref dark, 4); DwmSetWindowAttribute(h, 35, ref _bar, 4); DwmSetWindowAttribute(h, 36, ref _text, 4); DwmSetWindowAttribute(h, 34, ref _line, 4);
    }

    internal static int Bgr(string hex) { var c = (Color)ColorConverter.ConvertFromString(hex); return c.B << 16 | c.G << 8 | c.R; }

    private delegate void Seen(IntPtr hook, uint what, IntPtr h, int thing, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, Seen seen, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern bool SendNotifyMessage(IntPtr h, uint message, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int what, ref int value, int size);
}

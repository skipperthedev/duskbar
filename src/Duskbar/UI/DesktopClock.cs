// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Duskbar.Notch;

/// <summary>The day, date and time written on the desktop, behind every window. Clicks go through it.</summary>
internal sealed class DesktopClock : Window
{
    private readonly StackPanel _day = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _date, _time;
    private readonly FontFamily _font;
    private readonly Brush _color;
    private string _shown = "";

    private TextBlock Line() => new() { FontSize = 22, FontFamily = _font, Foreground = _color, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 22, 0, 0) };

    public DesktopClock()
    {
        var p = Host.Now.Prefs;
        _font = new(p.ClockFont + ", Segoe UI"); _color = p.ClockWhite ? Look.Text : Look.Accent; _date = Line(); _time = Line();
        Title = "Duskbar clock"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; Focusable = false;
        double high = SystemParameters.PrimaryScreenHeight, tall = 320 * p.ClockSize;
        Width = SystemParameters.PrimaryScreenWidth; Height = tall; Left = 0; Top = p.ClockPlace switch { "Top" => high * .08, "Bottom" => high * .88 - tall, _ => (high - tall) / 2 };
        var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Opacity = p.ClockOpacity, LayoutTransform = new ScaleTransform(p.ClockSize, p.ClockSize) };
        if (p.ClockDay) all.Children.Add(_day);
        if (p.ClockDate) all.Children.Add(_date);
        if (p.ClockTime) all.Children.Add(_time);
        Content = all;
        Host.Now.Watch.Tick += Show_;
        Closed += (_, _) => Host.Now.Watch.Tick -= Show_;
        Show_();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        Native.Mark(this, Native.ToolWindow | Native.NoActivate | Native.ClickThrough);
        var h = new WindowInteropHelper(this).Handle;
        // Owned by the desktop, so "Show desktop" doesn't take it away with the other windows.
        if (Native.FindWindow("Progman", null) is var desktop && desktop != IntPtr.Zero) Native.SetLong(h, Native.Owner, desktop);
        HwndSource.FromHwnd(h).AddHook(Sink);
        Native.SetWindowPos(h, (IntPtr)1, 0, 0, 0, 0, 0x13);
    }

    /// <summary>Whatever moves or shows this window, it goes to the very back. It can never cover another window.</summary>
    private static IntPtr Sink(IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message == 0x46) // about to change place
        {
            Marshal.WriteIntPtr(l, IntPtr.Size, (IntPtr)1);
            var flags = IntPtr.Size * 2 + 16;
            Marshal.WriteInt32(l, flags, Marshal.ReadInt32(l, flags) & ~0x4);
        }
        return IntPtr.Zero;
    }

    private void Show_()
    {
        var now = DateTime.Now;
        var text = Look.Time(now) + now.DayOfYear;
        if (text == _shown) return;
        _shown = text;
        _day.Children.Clear();
        foreach (var c in now.ToString("dddd", CultureInfo.CurrentCulture).ToUpper(CultureInfo.CurrentCulture))
            _day.Children.Add(new TextBlock { Text = c.ToString(), FontSize = 92, FontFamily = _font, Foreground = _color, Margin = new(17, 0, 17, 0) });
        _date.Text = Spaced(now.ToString("dd MMMM, yyyy", CultureInfo.CurrentCulture).ToUpper(CultureInfo.CurrentCulture));
        _time.Text = "-  " + Spaced(Look.Time(now)) + "  -";
    }

    private static string Spaced(string text) => string.Join("\u200A\u200A", text.ToCharArray());
}

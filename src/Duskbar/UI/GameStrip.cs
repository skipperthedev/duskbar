// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Duskbar.Core;

namespace Duskbar.Notch;

/// <summary>A slim line over borderless games: processor, graphics card and memory. Clicks go through it, and it only exists while a game does.</summary>
internal sealed class GameStrip : Window
{
    private readonly TextBlock _text = Look.Say("", 12.5, null, true);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly Border _pill;

    public GameStrip(string place)
    {
        Title = "Duskbar game strip"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize; Topmost = true;
        ShowInTaskbar = false; ShowActivated = false; IsHitTestVisible = false; Focusable = false; SizeToContent = SizeToContent.WidthAndHeight; Top = 0; Left = 0;
        Content = _pill = new Border { Background = Look.Back, Opacity = .88, CornerRadius = new(0, 0, 11, 11), Padding = new(14, 4, 14, 5), Child = _text };
        SizeChanged += (_, _) => { var room = SystemParameters.PrimaryScreenWidth - ActualWidth; Left = place == "Left" ? 24 : place == "Right" ? room - 24 : room / 2; };
        _timer.Tick += (_, _) => Fill();
        Closed += (_, _) => { _timer.Stop(); Gpu.Close(); };
        Load.Cpu(); Fill(); _timer.Start();
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Native.Mark(this, Native.ToolWindow | Native.NoActivate | Native.ClickThrough); }

    private void Fill()
    {
        var s = Stats.Now();
        var gpu = Gpu.Read() is var (part, heat) ? $"GPU {part}%  {heat}°C     " : "";
        _text.Text = $"CPU {Load.Cpu() * 100:0}%     {gpu}Memory {s.MemoryUsedGB / s.MemoryTotalGB * 100:0}%";
    }
}

/// <summary>NVIDIA's own reading of the card. On other cards it simply stays out of the strip.</summary>
internal static class Gpu
{
    private static IntPtr _card;
    private static bool _on, _none;

    public static (uint Part, uint Heat)? Read()
    {
        if (_none) return null;
        try
        {
            if (!_on) { if (nvmlInit_v2() != 0 || nvmlDeviceGetHandleByIndex_v2(0, out _card) != 0) { _none = true; return null; } _on = true; }
            return nvmlDeviceGetUtilizationRates(_card, out var use) == 0 && nvmlDeviceGetTemperature(_card, 0, out var heat) == 0 ? (use.Gpu, heat) : null;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { _none = true; return null; }
    }

    public static void Close() { if (_on) { _on = false; nvmlShutdown(); } }

    private struct Use { public uint Gpu, Memory; }
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlInit_v2();
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlShutdown();
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr card);
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetUtilizationRates(IntPtr card, out Use use);
    [DllImport("nvml.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] private static extern int nvmlDeviceGetTemperature(IntPtr card, int sensor, out uint degrees);
}

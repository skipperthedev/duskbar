// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;
using Microsoft.Win32;
using Windows.Devices.Radios;

namespace Duskbar.Notch;

/// <summary>Windows' own settings, on our pages. Whatever has no page here opens in Windows.</summary>
internal sealed partial class SettingsWindow
{
    private Button Go_(string text, string address) => Button_(text, () => OpenApps.Launch("ms-settings:" + address));

    private UIElement System_()
    {
        const string cpu = @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0";
        var sound = Group();
        void Sounds()
        {
            var level = new Level { Width = 200, Height = 28, Thick = 6, Wheel = false, Value = Sound.Level, Moved = v => Sound.Level = v };
            Fill(sound, [Line("Volume", null, level), Line("Mute", null, Switch(Sound.IsMuted, v => Sound.IsMuted = v)),
                .. Sound.HasMic ? new UIElement[] { Line("Microphone", null, Switch(!Sound.IsMicMuted, v => Sound.IsMicMuted = !v)) } : [],
                .. (Shots.On ? Shots.Speakers.Select((n, i) => new SoundDevice(n, n, i == 0)) : Sound.Devices()).OrderByDescending(d => d.IsCurrent).Select(d => Line(d.Name, d.IsCurrent ? "Playing here" : null, d.IsCurrent ? null : Button_("Use", () => { Sound.Use(d); Sounds(); })))]);
        }
        Sounds();
        Native.PowerGetEffectiveOverlayScheme(out var power);
        var best = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
        var s = Stats.Now();
        return Column(
            Head("This PC"),
            Group(
                Line(Shots.On ? "My PC" : Environment.MachineName, Pc.Name, Go_("Rename", "about")),
                Line((Registry.GetValue(cpu, "ProcessorNameString", "Processor") as string ?? "Processor").Trim(), $"{Environment.ProcessorCount} threads"),
                Line("Memory", $"{s.MemoryUsedGB:0.0} of {s.MemoryTotalGB:0} GB in use"),
                Line("Drive C", $"{s.FreeDiskGB:0} GB free", Go_("Storage", "storagesense")),
                Line("Windows Update", null, Go_("Check", "windowsupdate-action"))),
            Head("Screen"),
            Group(
                Line("Display", Screen_(), Go_("Change", "display")),
                Line("Night light", "Warmer colours in the evening.", Go_("Change", "nightlight"))),
            Head("Sound"), sound,
            Head("Power"),
            Group(
                Line("Full power", "The processor holds its highest speed. Uses more electricity.", Switch(power == best, v => Native.PowerSetActiveOverlayScheme(v ? best : Guid.Empty))),
                Line("Turn the screen off after", null, Wait("7516b95f-f776-4464-8c53-06167f40cc99", "3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e", "monitor-timeout-ac")),
                Line("Sleep after", null, Wait("238c9fa8-0aad-41ed-83f4-97be242c8f20", "29f6c1db-86da-48c5-9fdb-f2b67b1f44da", "standby-timeout-ac"))));
    }

    /// <summary>Minutes until something turns off while plugged in. An unusual time stays as it is until another is chosen.</summary>
    private UIElement Wait(string group, string setting, string name)
    {
        Guid g = new(group), i = new(setting);
        uint seconds = 0;
        if (Native.PowerGetActiveScheme(IntPtr.Zero, out var scheme) == 0) { Native.PowerReadACValueIndex(IntPtr.Zero, scheme, ref g, ref i, out seconds); Native.LocalFree(scheme); }
        return Choice(["10 min", "30 min", "1 hour", "Never"], seconds switch { 600 => "10 min", 1800 => "30 min", 3600 => "1 hour", 0 => "Never", _ => "" }, v =>
        {
            var minutes = v switch { "10 min" => 10, "30 min" => 30, "1 hour" => 60, _ => 0 };
            try { Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "powercfg.exe"), $"/change {name} {minutes}") { UseShellExecute = false, CreateNoWindow = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { }
        });
    }

    private static string Screen_()
    {
        var m = new Mode { Size = (short)Marshal.SizeOf(typeof(Mode)) };
        return EnumDisplaySettings(null, -1, ref m) ? $"{m.Width} × {m.Height}, {m.Hertz} Hz" : "";
    }

    private UIElement Devices()
    {
        var blue = Group(Line("Bluetooth", "Looking…"));
        _ = Bluetooth(blue);
        Native.GetSystem(0x70, 0, out var speed, 0); Native.GetSystem(0x68, 0, out var lines, 0);
        var curve = new int[3]; Native.MouseCurve(3, 0, curve, 0);
        return Column(
            Head("Bluetooth"), blue,
            Head("Mouse"),
            Group(
                Line("Pointer speed", null, new Level { Width = 200, Height = 28, Thick = 6, Wheel = false, Value = (speed - 1) / 19.0, Moved = v => Native.SetSystem(0x71, 0, (IntPtr)(1 + (int)Math.Round(v * 19)), 3) }),
                Line("Pointer acceleration", "Off moves the pointer the same distance every time, which most games prefer.", Switch(curve[2] != 0, v => Native.MouseCurve(4, 0, v ? [6, 10, 1] : [0, 0, 0], 3))),
                Line("Lines per scroll step", null, Choice(["3", "5", "10"], lines.ToString(), v => Native.SetSystem(0x69, uint.Parse(v), IntPtr.Zero, 3)))),
            Head("More"),
            Group(Line("Printers and scanners", null, Go_("Open", "printers")), Line("Keyboard and typing", null, Go_("Open", "typing")), Line("USB and AutoPlay", null, Go_("Open", "autoplay"))));
    }

    private static async Task<Radio?> RadioOf(RadioKind kind)
    {
        try { return (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == kind); }
        catch (Exception e) when (e.IsWindows()) { return null; }
    }

    private static async void Turn(Radio radio, bool on)
    {
        try { await Radio.RequestAccessAsync(); await radio.SetStateAsync(on ? RadioState.On : RadioState.Off); } catch (Exception e) when (e.IsWindows()) { }
    }

    private async Task Bluetooth(Border group)
    {
        if (await RadioOf(RadioKind.Bluetooth) is not { } radio) { Fill(group, [Line("Bluetooth", "This PC has none, or it is turned off in the BIOS.")]); return; }
        var rows = new List<UIElement> { Line("Bluetooth", null, Switch(radio.State == RadioState.On, v => Turn(radio, v))) };
        try
        {
            var seen = new HashSet<string>();
            foreach (var (ask, le) in new[] { (Windows.Devices.Bluetooth.BluetoothDevice.GetDeviceSelectorFromPairingState(true), false), (Windows.Devices.Bluetooth.BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), true) })
                foreach (var d in await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(ask, ["System.Devices.Aep.IsConnected"]))
                    if (d.Name.Length > 0 && seen.Add(d.Name)) rows.Add(Line(d.Name, d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out var on) && on is true ? "Connected" : "Paired"));
        }
        catch (Exception e) when (e.IsWindows()) { }
        rows.Add(Line("Add a device", "Headphones, controllers, keyboards and phones.", Go_("Add", "bluetooth")));
        Fill(group, rows);
    }

    private UIElement Network()
    {
        var links = new List<UIElement>();
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0))
                links.Add(Line(n.Name, $"Connected, {(n.Speed >= 1_000_000_000 ? $"{n.Speed / 1e9:0.#} Gbps" : $"{n.Speed / 1e6:0} Mbps")}, {n.Description}"));
        }
        catch (NetworkInformationException) { }
        if (links.Count == 0) links.Add(Line("Not connected", "Plug in a cable or choose a Wi-Fi network."));
        var wifi = Group(Line("Wi-Fi", "Looking…"));
        _ = Fill_();
        return Column(
            Head("Connection"), Group([.. links]),
            Head("Wi-Fi"), wifi,
            Head("More"),
            Group(Line("Mobile hotspot", "Share this PC's internet.", Go_("Open", "network-mobilehotspot")), Line("Data usage", null, Go_("Open", "datausage"))));

        async Task Fill_()
        {
            if (await RadioOf(RadioKind.WiFi) is not { } radio) { Fill(wifi, [Line("Wi-Fi", "This PC has none, or it is turned off.")]); return; }
            Fill(wifi, [Line("Wi-Fi", null, Switch(radio.State == RadioState.On, v => Turn(radio, v))), Line("Choose a network", null, Button_("Show", () => OpenApps.Launch("ms-availablenetworks:")))]);
        }
    }

    private UIElement Apps()
    {
        var cleaner = Path.Combine(Path.GetDirectoryName(Program.ExePath), "DuskbarCleaner.exe");
        var startup = StartupApps.Find(_registry);
        return Column(
            Head("Apps"),
            Group([
                .. File.Exists(cleaner) ? new UIElement[] { Line("Uninstall a program", "Duskbar also removes what the program leaves behind.", Button_("Open Duskbar Cleaner", () => OpenApps.Launch(cleaner), true)) } : [],
                Line("Installed apps", null, Go_("Open", "appsfeatures")),
                Line("Default apps", "Which app opens links, pictures and videos.", Go_("Choose", "defaultapps")),
                Line("Windows features", null, Go_("Open", "optionalfeatures"))]),
            Head("Starts with Windows"),
            Group([.. startup.Select(a =>
            {
                var mine = a.Path.StartsWith("HKCU:", StringComparison.Ordinal);
                var t = Switch(StartupApps.IsOn(_registry, a), v => StartupApps.Set(_registry, a, v)); t.IsEnabled = mine;
                return Line(a.Name, mine ? a.Publisher : "Shared by everyone on this PC. Change it in Duskbar.", t);
            })]));
    }

    private UIElement Everything()
    {
        var list = new StackPanel();
        var box = new TextBox { Style = (Style)Resources["Field"], Tag = "Find a setting", Margin = new(0, 8, 0, 4) };
        System.Windows.Automation.AutomationProperties.SetName(box, "Find a setting");
        void Show_()
        {
            list.Children.Clear();
            foreach (var g in WinPages.Find(box.Text.Trim()).GroupBy(p => p.Group))
            {
                list.Children.Add(Head(g.Key));
                list.Children.Add(Group([.. g.Select(p => Line(p.Name, null, Button_("Open", () => WinPages.Open(p))))]));
            }
            if (list.Children.Count == 0) list.Children.Add(Note("Nothing found. Try another word."));
        }
        box.TextChanged += (_, _) => Show_();
        Show_();
        return Column(box, Note("Pages that aren't built into this window open in Windows' own Settings."), list);
    }

    private const string Personal_ = Personal;

    private Border Windows_() => Group(
        Line("Dark mode", null, Switch(Registry.GetValue(Personal_, "AppsUseLightTheme", 1) is 0, v => { foreach (var n in new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }) Registry.SetValue(Personal_, n, v ? 0 : 1, RegistryValueKind.DWord); Pc.Announce("ImmersiveColorSet"); })),
        Line("Wallpaper", null, Button_("Choose", () =>
        {
            var d = new OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
            if (d.ShowDialog(this) == true) Native.SetWallpaper(20, 0, d.FileName, 3);
        })),
        Line("Lock screen", null, Go_("Change", "lockscreen")));

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Mode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public short Spec, Driver, Size, Extra; public int Fields, X, Y, Turn, Fixed; public short Color, Duplex, YRes, TT, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public short LogPixels; public int Bits, Width, Height, Flags, Hertz, A, B, C, D, E, F, G, H;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string? device, int mode, ref Mode data);
}

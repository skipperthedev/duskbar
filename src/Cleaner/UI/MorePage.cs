// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Management;
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;
using Microsoft.Win32;

namespace Duskbar.UI;

public sealed class MorePage : ColumnPage
{
    private static readonly (string Name, string Note, string[] Ids)[] Features =
    [
        (".NET Framework 3.5", "Older programs and games need it.", ["NetFx3"]),
        ("Windows Sandbox", "A throwaway Windows for trying out files.", ["Containers-DisposableClientVM"]),
        ("Hyper-V", "Virtual machines.", ["Microsoft-Hyper-V-All"]),
        ("Linux (WSL)", "Runs Linux inside Windows.", ["VirtualMachinePlatform", "Microsoft-Windows-Subsystem-Linux"]),
        ("Old media features", "DirectPlay and Windows Media Player Legacy, for older games.", ["WindowsMediaPlayer", "LegacyComponents", "DirectPlay"]),
        ("NFS", "Connects to NFS network folders.", ["ServicesForNFS-ClientOnly", "ClientForNFS-Infrastructure"]),
    ];

    private readonly Segmented _updates = new() { Width = 330 };
    private readonly Border _features = Group(Line("Checking", null));
    private readonly IsoPanel _iso = new();
    private bool _showing;

    public MorePage()
    {
        foreach (var name in new[] { "Windows default", "Security first", "Off" }) _updates.Items.Add(new ListBoxItem { Content = name });
        _updates.Background = (System.Windows.Media.Brush)Application.Current.FindResource("Window");
        _updates.SelectionChanged += (_, _) => { if (!_showing) SetUpdates(_updates.SelectedIndex); };

        var notch = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Notch.exe");
        if (File.Exists(notch))
        {
            Body.Children.Add(Heading("Notch and dock"));
            // Through Explorer, so the notch runs as you and not as administrator.
            Body.Children.Add(Group(Line("A notch at the top, a dock at the bottom", "Music, files, clipboard and quick settings in place of the taskbar.", Push("Open", () => System.Diagnostics.Process.Start("explorer.exe", "\"" + notch + "\"")?.Dispose()))));
        }
        Body.Children.Add(Heading("Windows Update"));
        Body.Children.Add(Group(Line("Updates", "Security first waits 4 days for security updates and a year for big ones, and skips drivers.", _updates)));
        Body.Children.Add(Heading("Windows features"));
        Body.Children.Add(_features);
        Body.Children.Add(Heading("Your own Windows 11 installer"));
        Body.Children.Add(Muted("Makes a USB drive or ISO that installs Windows 11 without the junk apps. Windows Update keeps working."));
        Body.Children.Add(_iso);
        Body.Children.Add(Heading("Your choices"));
        Body.Children.Add(Group(
            Line("Save to a file", "To set up another PC the same way.", Push("Save", Save)),
            Line("Load from a file", "Also reads files exported from WinUtil.", Push("Load", Load))));
        Body.Children.Add(Heading("For experts"));
        Body.Children.Add(Group(
            Line("SSH server", "Lets you sign in to this PC from another one on your network.", Push("Turn on", Ssh)),
            Line("Sign in automatically", "Opens the page of Microsoft's Autologon. Anyone who starts this PC gets in.", Push("Open page", async () => await Host.RunScript("Opening the page", "autologon")))));
        Body.Children.Add(Heading("About"));
        Body.Children.Add(Group(
            Line("Duskbar " + typeof(MorePage).Assembly.GetName().Version.ToString(3), Pc.Name),
            Line("Based on WinUtil by Chris Titus Tech", "The app list and many tweaks come from it, under the MIT license.", Push("License", async () => await Host.Window.Ask("WinUtil license", Catalog.Text("winutil-license.txt"), "OK", no: "Close")))));
        CheckFeatures();
    }

    public override void Refresh()
    {
        const string wu = @"HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate";
        _showing = true;
        _updates.SelectedIndex = Host.Registry.Get(wu + @"\AU", "NoAutoUpdate")?.Data == "1" ? 2 : Host.Registry.Get(wu, "DeferFeatureUpdates")?.Data == "1" ? 1 : 0;
        _showing = false;
        _iso.Refresh();
    }

    private async void SetUpdates(int mode)
    {
        if (mode == 2 && !await Host.Window.Ask("Turn off Windows Update?", "Windows stops getting security fixes, and new attacks will work on this PC. Security first is the safer way to have fewer updates.", "Turn off", danger: true)) { Refresh(); return; }
        if (await Host.RunScript("Changing Windows Update", "updates", ("APP_LIST", mode switch { 0 => "default", 1 => "security", _ => "off" }))) Host.Window.Toast("Windows Update is changed");
    }

    private async void CheckFeatures()
    {
        var on = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        try
        {
            await Task.Run(() =>
            {
                using var search = new ManagementObjectSearcher("SELECT Name, InstallState FROM Win32_OptionalFeature");
                foreach (var f in search.Get()) on[(string)f["Name"]] = Convert.ToInt32(f["InstallState"]) == 1;
            });
        }
        catch (ManagementException e) { Fill(_features, [Line("Windows couldn't list its features", e.Message)]); return; }
        Fill(_features, Features.Where(f => f.Ids.Any(on.ContainsKey)).Select(f => (UIElement)Line(f.Name, f.Note, Switch(f.Ids.Where(on.ContainsKey).All(i => on[i]), async want =>
        {
            var ids = f.Ids.Where(on.ContainsKey);
            if (await Host.RunScript((want ? "Adding " : "Removing ") + f.Name, "feature", ("APP_LIST", (want ? "on" : "off") + "\n" + string.Join("\n", ids)))) Host.Window.Toast("Restart Windows to finish");
            else CheckFeatures();
        }))));
    }

    private static async void Ssh()
    {
        if (!await Host.Window.Ask("Turn on the SSH server?", "People on your private network can then try to sign in with a Windows account name and password. Use a strong password.", "Turn on")) return;
        if (await Host.RunScript("Turning on the SSH server", "ssh-server")) Host.Window.Toast("The SSH server is running on port 22");
    }

    // ---- Saving and loading

    private static void Save()
    {
        var dialog = new SaveFileDialog { FileName = "My Duskbar choices.json", Filter = "Duskbar choices (*.json)|*.json" };
        if (dialog.ShowDialog(Host.Window) != true) return;
        File.WriteAllText(dialog.FileName, Json.Write(new Dictionary<string, object?>
        {
            ["duskbar"] = 1,
            ["tweaks"] = Catalog.Tweaks.Where(t => !t.IsPreference && Host.Engine.IsOn(t)).Select(t => t.Id).ToList(),
            ["on"] = Catalog.Tweaks.Where(t => t.IsPreference && Host.Engine.IsOn(t)).Select(t => t.Id).ToList(),
            ["off"] = Catalog.Tweaks.Where(t => t.IsPreference && !Host.Engine.IsOn(t)).Select(t => t.Id).ToList(),
            ["apps"] = Host.Window.PickedApps.ToList(),
        }));
        Host.Window.Toast("Saved");
    }

    private static async void Load()
    {
        var dialog = new OpenFileDialog { Filter = "Choices (*.json)|*.json" };
        if (dialog.ShowDialog(Host.Window) != true) return;
        Choices choices;
        try { choices = Choices.Read(File.ReadAllText(dialog.FileName)); }
        catch (Exception e) when (e is FormatException or IOException) { Host.Window.Toast("That file can't be read: " + e.Message, true); return; }
        List<Tweak> on = [.. choices.On.Where(t => !Host.Engine.IsOn(t))], off = [.. choices.Off.Where(Host.Engine.IsOn)];
        if (choices.Apps.Count > 0) Host.Window.PickApps(choices.Apps);
        if (on.Count + off.Count == 0) { Host.Window.Toast(choices.Apps.Count > 0 ? $"{choices.Apps.Count} apps are ticked under Apps" : "Nothing to change"); return; }
        var list = string.Join("\n", on.Select(t => "On: " + t.Name).Concat(off.Select(t => "Off: " + t.Name)));
        if (!await Host.Window.Ask($"Change {on.Count + off.Count} settings?", list + (choices.Apps.Count > 0 ? $"\n\n{choices.Apps.Count} apps are ticked under Apps, ready to install." : ""), "Change")) return;
        if (await Host.Jobs.Run("Loading your choices", async job =>
        {
            foreach (var t in on.Concat(off)) { job.Cancel.ThrowIfCancellationRequested(); job.Say(t.Name); await Host.Engine.Set(t, on.Contains(t), job.Cancel); }
        })) Host.Window.Toast("Your choices are set");
    }
}

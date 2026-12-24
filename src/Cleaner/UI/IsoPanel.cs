// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;
using Microsoft.Win32;

namespace Duskbar.UI;

/// <summary>Pick an ISO, an edition and where it goes, then one button does the rest.</summary>
public sealed class IsoPanel : ContentControl
{
    private readonly ComboBox _edition = new() { Width = 260 }, _target = new() { Width = 260 };
    private readonly Toggle _drivers = new();
    private readonly Row _file, _editionRow, _targetRow;
    private readonly Button _make;
    private readonly List<Row> _later;
    private string? _iso;
    private List<Dictionary<string, object?>> _disks = [];

    public IsoPanel()
    {
        Focusable = false;
        var res = Application.Current;
        var browse = new Button { Content = "Choose ISO", Background = (System.Windows.Media.Brush)res.FindResource("Thumb") };
        browse.Click += (_, _) => Browse();
        var download = new Button { Content = "Download", Margin = new(0, 0, 8, 0), Background = (System.Windows.Media.Brush)res.FindResource("Thumb") };
        download.Click += (_, _) => Host.Open("https://www.microsoft.com/software-download/windows11");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Children = { download, browse } };
        _file = new Row { First = true, Title = "Windows 11 ISO", Note = "Download one from Microsoft, or choose one you have.", Content = buttons };
        _editionRow = new Row { Title = "Edition", Note = "Pick the one your PC is licensed for.", Content = _edition };
        _targetRow = new Row { Title = "Make", Note = "A USB drive of 8 GB or more, or an ISO file.", Content = _target };
        _make = new Button { Content = "Make installer", Style = (Style)res.FindResource("Primary") };
        _make.Click += (_, _) => Make();
        _target.DropDownOpened += (_, _) => _ = Disks();
        _later =
        [
            _editionRow, _targetRow,
            new() { Title = "Add this PC's drivers", Note = "For reinstalling on this PC. Takes 10 minutes longer.", Content = _drivers },
            new() { Title = "Ready", Note = "Needs about 16 GB free on the Windows drive while it works.", Content = _make },
        ];
        var stack = new StackPanel { Children = { _file } };
        foreach (var r in _later) { System.Windows.Automation.AutomationProperties.SetName((DependencyObject)r.Content, r.Title); r.Visibility = Visibility.Collapsed; stack.Children.Add(r); }
        Content = new Border { Style = (Style)res.FindResource("Panel"), Child = stack };
    }

    public void Refresh() { if (_iso is not null) _ = Disks(); }

    private async void Browse()
    {
        var dialog = new OpenFileDialog { Filter = "ISO files (*.iso)|*.iso" };
        if (dialog.ShowDialog(Host.Window) != true) return;
        var lines = new List<string>();
        // Mounting an ISO changes nothing on the PC, but it needs administrator rights to read the editions.
        var ok = await Host.Jobs.Run("Reading the ISO", job => { job.Say("Looking for Windows 11"); return Shell.PowerShell(Catalog.Text("iso-inspect.ps1"), lines.Add, job.Cancel, ("DUSKBAR_ISO", dialog.FileName)); });
        if (!ok) return;
        _edition.Items.Clear();
        foreach (var l in lines.Where(l => l.StartsWith("edition|", StringComparison.Ordinal)).Select(l => l.Split('|'))) _edition.Items.Add(new ComboBoxItem { Content = l[2], Tag = l[1] });
        if (_edition.Items.Count == 0 && !Host.Practice) { Host.Window.Toast("No Windows 11 found in that ISO", true); return; }
        _edition.SelectedIndex = Math.Max(0, _edition.Items.Cast<ComboBoxItem>().ToList().FindIndex(i => (string)i.Content == "Windows 11 Home"));
        _iso = dialog.FileName;
        _file.Note = Path.GetFileName(_iso);
        foreach (var r in _later) r.Visibility = Visibility.Visible;
        await Disks();
    }

    private async Task Disks()
    {
        var text = "";
        try { await Shell.ReadPowerShell(Catalog.Text("usb-list.ps1"), l => text += l); } catch (ScriptException e) { Host.Window.Toast(e.Message, true); }
        var disks = text.Length > 0 && Json.Parse(text) is List<object?> l ? l.OfType<Dictionary<string, object?>>().ToList() : [];
        if (_target.Items.Count > 0 && Json.Write(disks) == Json.Write(_disks)) return;
        _disks = disks;
        _target.Items.Clear();
        _target.Items.Add(new ComboBoxItem { Content = "ISO file" });
        foreach (var d in _disks) _target.Items.Add(new ComboBoxItem { Content = $"{d.Str("name")} ({d.Str("gb")} GB)", Tag = d });
        _target.SelectedIndex = 0;
    }

    private async void Make()
    {
        if (_iso is null || _edition.SelectedItem is not ComboBoxItem edition) return;
        var disk = (_target.SelectedItem as ComboBoxItem)?.Tag as Dictionary<string, object?>;
        string save = "";
        if (disk is null)
        {
            var dialog = new SaveFileDialog { FileName = "Windows 11 by Duskbar.iso", Filter = "ISO files (*.iso)|*.iso" };
            if (dialog.ShowDialog(Host.Window) != true) return;
            save = dialog.FileName;
            if (string.Equals(save, _iso, StringComparison.OrdinalIgnoreCase)) { Host.Window.Toast("Choose another name than the original ISO", true); return; }
        }
        else if (!await Host.Window.Ask($"Erase {disk.Str("name")}?", $"Everything on this {disk.Str("gb")} GB drive{(disk.Str("letters") is { Length: > 0 } at ? $" ({at})" : "")} is deleted for good.", "Erase and make", danger: true)) return;

        string Flag(Toggle t) => t.IsChecked == true ? "1" : "0";
        var drivers = Flag(_drivers);
        string script = Catalog.Text("iso-make.ps1"), setup = Setup(Catalog.Text("iso-setup.ps1"));
        var ok = await Host.Jobs.Run("Making your installer", async job =>
        {
            try
            {
                if (disk is null && !FindOscdimg())
                {
                    job.Say("Getting Microsoft's ISO tool", .01);
                    var (result, problem) = await Winget.Do("install", "Microsoft.OSCDIMG", job.Line, CancellationToken.None);
                    if (result == Outcome.Failed) throw new ScriptException("Microsoft's ISO tool didn't install: " + problem);
                }
                await Shell.PowerShell(script, job.Line, job.Cancel, ("DUSKBAR_ISO", _iso), ("DUSKBAR_INDEX", (string)edition.Tag), ("DUSKBAR_SAVE", save), ("DUSKBAR_DISK", disk?.Str("number") ?? ""), ("DUSKBAR_DISK_ID", disk?.Str("id") ?? ""),
                    ("DUSKBAR_DRIVERS", drivers), ("DUSKBAR_SETUP", setup));
            }
            catch { await Shell.PowerShell(Catalog.Text("iso-clean.ps1"), job.Line, CancellationToken.None, ("DUSKBAR_ISO", _iso)); throw; }
        });
        if (ok) Host.Window.Toast(disk is null ? "Your ISO is ready" : "Your USB drive is ready. Start a PC from it to install Windows.");

    }

    /// <summary>The first-start script gets the same junk list the rest of Duskbar uses.</summary>
    internal static string Setup(string script) => script.Replace("#JUNK#", string.Join(", ", Catalog.StoreApps.Where(a => a.Junk).Select(a => $"'{a.Id}'")));

    private static bool FindOscdimg() => new[]
    {
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WinGet\Packages"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"WinGet\Packages"),
    }.Any(d => { try { return Directory.Exists(d) && Directory.EnumerateFiles(d, "oscdimg.exe", SearchOption.AllDirectories).Any(); } catch (UnauthorizedAccessException) { return false; } });
}

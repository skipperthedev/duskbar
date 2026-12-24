// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;

namespace Duskbar.UI;

public sealed class RepairPage : ColumnPage
{
    public RepairPage()
    {
        Body.Children.Add(Heading("Fix a problem"));
        Body.Children.Add(Group(
            Fix("Windows files", "For crashes, errors and broken features. Checks the drive, then repairs Windows. Up to 30 minutes.", "Repair", "repair-files", "Repairing Windows files", "Windows files are in order", null),
            Fix("Windows Update", "For updates that get stuck or fail. Your other settings stay as they are.", "Reset", "repair-update", "Resetting Windows Update", "Windows Update is reset", null),
            Fix("Internet connection", "Resets Windows' network parts. Your DNS servers stay the same.", "Reset", "repair-network", "Resetting the network", "Restart Windows to finish", "You'll be offline for a moment."),
            Fix("WinGet", "Duskbar installs apps with it.", "Reinstall", "repair-winget", "Reinstalling WinGet", "WinGet is reinstalled", null),
            Fix("Wrong clock", "Sets the time from pool.ntp.org instead of Microsoft's server.", "Fix", "repair-time", "Setting the clock", "The clock is set", null)));

        Body.Children.Add(Heading("Extra safety"));
        Body.Children.Add(Group(
            Fix("Restore point", "Saves Windows' settings as they are now.", "Make one", "restore-point", "Making a restore point", "Restore point made", null),
            Fix("Daily registry backup", "Windows keeps two copies, made at 00:30.", "Turn on", "registry-backup", "Turning on registry backups", "Registry backups are on", null),
            Line("System Restore", "Go back to an earlier restore point.", Push("Open", () => Host.Open("rstrui.exe")))));

        Body.Children.Add(Heading("Windows tools"));
        var tools = new WrapPanel { Margin = new(10, 10, 2, 2) };
        foreach (var (name, target, arguments) in new[]
        {
            ("Control Panel", "control.exe", ""), ("Programs", "appwiz.cpl", ""), ("Computer Management", "compmgmt.msc", ""), ("Network", "ncpa.cpl", ""), ("Power", "powercfg.cpl", ""),
            ("Printers", "explorer.exe", "shell:::{A8A91A66-3A7D-4424-8D24-04E180695C7A}"), ("Sound", "mmsys.cpl", ""), ("Mouse", "main.cpl", ""), ("Region", "intl.cpl", ""),
            ("Date and time", "timedate.cpl", ""), ("System", "sysdm.cpl", ""), ("Security", "wscui.cpl", ""), ("Firewall", "firewall.cpl", ""),
        })
        {
            var b = Push(name, () => Host.Open(target, arguments));
            b.Margin = new(0, 0, 8, 8);
            tools.Children.Add(b);
        }
        Body.Children.Add(Group(tools));
    }

    private static Row Fix(string title, string note, string button, string script, string doing, string done, string? warn) => Line(title, note, Push(button, async () =>
    {
        if (warn is not null && !await Host.Window.Ask(title, warn, button)) return;
        if (await Host.RunScript(doing, script)) Host.Window.Toast(done);
    }));
}

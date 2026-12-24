using System.Diagnostics;
using System.Text;

namespace Duskbar.Tests;

/// <summary>What Duskbar must never do, checked against everything that ships inside it.</summary>
public class SafetyTests
{
    private static IEnumerable<string> Scripts => typeof(Catalog).Assembly.GetManifestResourceNames().Where(n => n.EndsWith(".ps1"));

    [Fact]
    public void Nothing_touches_DNS_filters_or_browser_DNS_policies()
    {
        string[] never = ["DnsOverHttps", "DNSOverHTTPS", "DnsClientServerAddress", "NameServer", "TorDisabled", "DNS Guard", "int ip reset", "cleanbrowsing", "nextdns", "opendns", "drivers\\etc\\hosts", "secedit", "Dnscache", "EnableAutoDoh"];
        foreach (var name in Scripts.Concat(["tweaks.json"]))
        {
            // Comments may explain what's left out.
            var text = string.Join("\n", Catalog.Text(name).Split('\n').Where(l => !l.TrimStart().StartsWith("#")));
            foreach (var word in never) Assert.False(text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0, $"{name} contains {word}");
        }
    }

    [Fact]
    public void No_script_deletes_a_whole_policy_key()
    {
        foreach (var name in Scripts)
            foreach (var line in Catalog.Text(name).Split('\n').Where(l => !l.TrimStart().StartsWith("#")))
                Assert.False(line.Contains("Remove-Item ") && line.Contains("Policies"), name + ": " + line);
    }

    [Fact]
    public void Filter_bypassing_apps_are_not_offered()
    {
        string[] never = ["Tor Browser", "Mullvad", "Tailscale", "NetBird", "OpenVPN", "Proton VPN", "WireGuard", "WARP"];
        foreach (var a in Catalog.Apps) foreach (var n in never) Assert.False(a.Name.IndexOf(n, StringComparison.OrdinalIgnoreCase) >= 0, a.Name);
    }

    [Fact]
    public void Optimize_never_weakens_security()
    {
        var text = string.Join("\n", Catalog.Tweaks.Where(t => t.Group == "recommended").SelectMany(t => t.Registry.Select(r => r.Path + "|" + r.Name).Concat(t.Services.Select(s => s.Name))));
        foreach (var word in new[] { "Defender", "SmartScreen", "WindowsUpdate", "wuauserv", "BitLocker", "EnableLUA", "Firewall", "mpssvc", "WinDefend", "SharedAccess", "DeviceGuard" })
            Assert.False(text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0, word);
    }

    [Fact]
    public void Junk_never_includes_things_Windows_or_people_need()
    {
        string[] keep = ["Calculator", "Photos", "Paint", "Notepad", "Store", "Camera", "Terminal", "ScreenSketch", "XboxIdentity", "SecHealth", "Alarms"];
        foreach (var a in Catalog.StoreApps.Where(a => a.Junk)) foreach (var k in keep) Assert.DoesNotContain(k, a.Id);
        Assert.InRange(Catalog.StoreApps.Count(a => a.Junk), 8, 16);
    }

    [Fact]
    public void Every_script_a_tweak_names_exists()
    {
        foreach (var s in Catalog.Tweaks.SelectMany(t => new[] { t.Apply, t.UndoScript }).Where(s => s?.StartsWith("#") == true)) Assert.NotEmpty(Catalog.Text(s!.Substring(1) + ".ps1"));
        Assert.Equal(Catalog.Tweaks.Count, Catalog.Tweaks.Select(t => t.Id).Distinct().Count());
    }

    [Fact]
    public async Task Windows_PowerShell_understands_every_script()
    {
        // The parser only reads them. Nothing runs.
        var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "duskbar-tests-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            foreach (var n in Scripts) File.WriteAllText(Path.Combine(folder, n), n == "iso-setup.ps1" ? Duskbar.UI.IsoPanel.Setup(Catalog.Text(n)) : Catalog.Text(n), new UTF8Encoding(true));
            var lines = new List<string>();
            await Shell.ReadPowerShell("Get-ChildItem $env:DUSKBAR_FOLDER | ForEach-Object { $e = $null; [void][Management.Automation.Language.Parser]::ParseFile($_.FullName, [ref]$null, [ref]$e); \"$($_.Name) $($e.Count) $e\" }", lines.Add, default, ("DUSKBAR_FOLDER", folder));
            Assert.Equal(Scripts.Count(), lines.Count);
            Assert.All(lines, l => Assert.EndsWith(".ps1 0", l));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Fact]
    public void Scripts_fit_in_an_environment_variable() => Assert.All(Scripts, n => Assert.InRange(Catalog.Text(n).Length, 10, 30000));

    [Fact]
    public async Task Practice_mode_starts_nothing()
    {
        var file = Path.Combine(Path.GetTempPath(), "duskbar-" + Guid.NewGuid().ToString("N"));
        Shell.Practice = true;
        try { await Shell.PowerShell("Set-Content -LiteralPath $env:F x", null, default, ("F", file)); } finally { Shell.Practice = false; }
        Assert.False(File.Exists(file));
    }
}

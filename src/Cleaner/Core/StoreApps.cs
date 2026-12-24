// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace Duskbar.Core;

public static class StoreApps
{
    private const string Packages = @"HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
    private const string AllUsers = @"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Appx\AppxAllUserStore\Applications";

    /// <summary>Reads the package list straight from the registry, which takes milliseconds instead of PowerShell's seconds.</summary>
    public static HashSet<string> Installed(IRegistry registry)
    {
        var mine = registry.Keys(Packages);
        return new((mine.Count > 0 ? mine : registry.Keys(AllUsers)).Select(k => k.Split('_')[0]), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>One PowerShell run for the whole list. Starting it for every app is what makes this slow elsewhere.</summary>
    public static Task Remove(IEnumerable<StoreApp> apps, Action<string>? line, CancellationToken cancel) =>
        Shell.PowerShell(Catalog.Text("remove-appx.ps1"), line, cancel, ("APP_LIST", string.Join("\n", apps.Select(a => a.Id + "|" + a.Name))));

    public static Task Restore(StoreApp app, Action<string>? line, CancellationToken cancel) =>
        Shell.PowerShell(Catalog.Text("restore-appx.ps1"), line, cancel, ("APP_LIST", app.Id));
}

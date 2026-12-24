// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using Microsoft.Win32;

namespace Duskbar.Core;

/// <param name="Path">Where its on/off mark is kept: the same place Task Manager uses, so both always agree.</param>
public sealed record StartupApp(string Name, string? Publisher, string? File, string Path, string Value, bool IsStore);

public static class StartupApps
{
    private const string Approved = @"\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
    private const string StoreTasks = @"HKCU:\Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

    public static IReadOnlyList<StartupApp> Find(IRegistry registry)
    {
        var found = new List<StartupApp>();
        foreach (var (run, mark) in new[]
        {
            (@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "HKCU:" + Approved + "Run"),
            (@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKLM:" + Approved + "Run"),
            (@"HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "HKLM:" + Approved + "Run32"),
        })
            foreach (var name in registry.Names(run))
                if (name.Length > 0 && registry.Get(run, name) is { } command) Add(name, FileOf(command.Data), mark, name);

        foreach (var (folder, mark) in new[] { (Environment.SpecialFolder.Startup, "HKCU:"), (Environment.SpecialFolder.CommonStartup, "HKLM:") })
        {
            var path = Environment.GetFolderPath(folder);
            if (!Directory.Exists(path)) continue;
            foreach (var file in Directory.GetFiles(path))
                if (!file.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase)) Add(Path.GetFileNameWithoutExtension(file), file, mark + Approved + "StartupFolder", Path.GetFileName(file));
        }

        foreach (var package in registry.Keys(StoreTasks))
            foreach (var task in registry.Keys(StoreTasks + "\\" + package))
                if (registry.Get($@"{StoreTasks}\{package}\{task}", "State") is { Kind: RegistryValueKind.DWord })
                    found.Add(new(Words(package.Split('_')[0].Split('.').Last()), "From the Microsoft Store", null, $@"{StoreTasks}\{package}\{task}", "State", true));

        return [.. found.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

        void Add(string name, string? file, string mark, string value)
        {
            // Windows Security's own tray icon stays.
            if (value.Equals("SecurityHealth", StringComparison.OrdinalIgnoreCase)) return;
            string? title = null, company = null;
            if (file is not null && File.Exists(file) && file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var info = FileVersionInfo.GetVersionInfo(file);
                (title, company) = (info.FileDescription?.Trim(), info.CompanyName?.Trim());
            }
            found.Add(new(string.IsNullOrEmpty(title) || title!.Length > 48 ? name : title, string.IsNullOrEmpty(company) ? null : company, file, mark, value, false));
        }
    }

    public static bool IsOn(IRegistry registry, StartupApp app)
    {
        var mark = registry.Get(app.Path, app.Value);
        if (app.IsStore) return mark?.Data is "2" or "4";
        return mark is null || mark.Data.Length < 2 || (Convert.ToByte(mark.Data.Substring(0, 2), 16) & 1) == 0;
    }

    public static void Set(IRegistry registry, StartupApp app, bool on)
    {
        if (app.IsStore) { registry.Set(app.Path, app.Value, new(RegistryValueKind.DWord, on ? "2" : "1")); return; }
        var time = on ? new byte[8] : BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc());
        registry.Set(app.Path, app.Value, RegValue.From(new byte[] { (byte)(on ? 2 : 3), 0, 0, 0 }.Concat(time).ToArray(), RegistryValueKind.Binary));
    }

    /// <summary>The program inside a command line, which may or may not be quoted.</summary>
    public static string? FileOf(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command).Trim();
        if (command.StartsWith("\"", StringComparison.Ordinal)) { var end = command.IndexOf('"', 1); return end > 1 ? command.Substring(1, end - 1) : null; }
        var exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? command.Substring(0, exe + 4) : null;
    }

    private static string Words(string name) => System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ");
}

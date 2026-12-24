// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Duskbar.Core;

/// <param name="Key">Its entry in Windows' list of installed programs.</param>
public sealed record InstalledProgram(string Name, string? Publisher, string? Version, string? Folder, string Uninstall, string? Quiet, string Key, long Bytes);

public enum LeftoverKind { Folder, File, Key, Value, Service, Task }

/// <param name="Place">A path, a registry path, or the name of a service or task.</param>
/// <param name="Value">For a registry value: its name.</param>
/// <param name="Sure">False when it could hold something worth keeping. Those start unticked.</param>
public sealed record Leftover(LeftoverKind Kind, string Place, string? Value, string Note, long Bytes, bool Sure);

/// <summary>The folders a search may look in. Tests hand in their own.</summary>
public sealed record Places(IReadOnlyList<string> Programs, IReadOnlyList<string> Data, IReadOnlyList<string> Shortcuts)
{
    public static Places Of(IRegistry registry)
    {
        // Read from the signed-in person's registry: with another administrator's password, the environment is the administrator's.
        string User(string name, Environment.SpecialFolder other) =>
            registry.Get(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Shell Folders", name)?.Data is { Length: > 3 } p ? p : Environment.GetFolderPath(other);
        string local = User("Local AppData", Environment.SpecialFolder.LocalApplicationData), roaming = User("AppData", Environment.SpecialFolder.ApplicationData);
        return new(
            [Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), Path.Combine(local, "Programs")],
            [Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), local, roaming, Path.Combine(Path.GetDirectoryName(local)!, "LocalLow")],
            [User("Start Menu", Environment.SpecialFolder.StartMenu), Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
             User("Desktop", Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)]);
    }
}

/// <summary>
/// Removes a program with its own uninstaller, then finds what that left behind. A folder or key counts only when its
/// whole name is the program's, or when it lies inside the program's own folder. Part of a name is never enough.
/// </summary>
public sealed class Uninstaller(IRegistry registry, Places places)
{
    private const string Run = @"\Microsoft\Windows\CurrentVersion\Run", Services = @"HKLM:\SYSTEM\CurrentControlSet\Services";
    private static readonly string[] Lists =
    [
        @"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
        @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall",
    ];
    private static readonly string[] Software = [@"HKCU:\Software", @"HKLM:\SOFTWARE", @"HKLM:\SOFTWARE\WOW6432Node"];

    /// <summary>Names shared by many programs, or by Windows itself. Never enough to call something a leftover.</summary>
    private static readonly HashSet<string> Shared = new(new[]
    {
        "microsoft", "windows", "windowsapps", "commonfiles", "common", "packages", "programs", "temp", "google", "mozilla", "adobe", "apple", "nvidia", "nvidiacorporation",
        "amd", "intel", "realtek", "java", "python", "node", "nodejs", "dotnet", "git", "update", "updater", "launcher", "installer", "setup", "uninstall", "client", "app", "apps", "game",
        "games", "data", "cache", "config", "logs", "tools", "system", "system32", "user", "users", "public", "default", "desktop", "documents", "classes", "policies", "software", "clients",
        "wow6432node", "microsoftwindows", "internetexplorer", "windowsdefender", "modifiablewindowsapps", "packagecache", "startmenu", "templates", "ssh", "defog", "duskbar", "driver",
        "drivers", "runtime", "sdk", "studio", "player", "editor", "browser", "media", "security", "crashdumps", "virtualstore", "publishers", "comms", "fonts", "programfiles",
    });

    /// <summary>Anything about DNS counts too, so a DNS filter is never cleaned away as a leftover.</summary>
    private static bool IsShared(string name) => Shared.Contains(name) || name.IndexOf("dns", StringComparison.OrdinalIgnoreCase) >= 0;

    // ---- Installed programs

    public IReadOnlyList<InstalledProgram> Find()
    {
        var found = new List<InstalledProgram>();
        foreach (var list in Lists)
            foreach (var id in registry.Keys(list))
            {
                var key = list + "\\" + id;
                string? Read(string name) => registry.Get(key, name)?.Data.Trim() is { Length: > 0 } v ? v : null;
                if (Read("DisplayName") is not { } name || Read("UninstallString") is not { } command) continue;
                if (Read("SystemComponent") == "1" || Read("ParentKeyName") is not null || Read("NoRemove") == "1") continue;
                if (Regex.IsMatch(command, @"msiexec", RegexOptions.IgnoreCase) && Regex.Match(command, @"\{[0-9A-F-]{36}\}", RegexOptions.IgnoreCase) is { Success: true } code) command = "msiexec.exe /x" + code.Value + " /qb /norestart";
                var kb = long.TryParse(Read("EstimatedSize"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var k) ? k : 0;
                found.Add(new(name, Read("Publisher"), Read("DisplayVersion"), Folder(Read("InstallLocation")) ?? FolderOf(StartupApps.FileOf(Read("DisplayIcon") ?? "")), command, Read("QuietUninstallString"), key, kb * 1024));
            }
        return [.. found.GroupBy(p => (p.Name, p.Version, p.Uninstall)).Select(g => g.First()).OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public bool IsInstalled(InstalledProgram p) => registry.Get(p.Key, "UninstallString") is not null;

    /// <summary>Many uninstallers hand over to a copy of themselves and exit at once, so this waits for the entry to go.</summary>
    /// <returns>False when the program is still there: cancelled, or still busy in its own window.</returns>
    public async Task<bool> Remove(InstalledProgram p, Action<string> line, CancellationToken cancel, int waitSeconds = 60)
    {
        var (exe, arguments) = Split(p.Quiet ?? p.Uninstall);
        if (!Path.IsPathRooted(exe)) exe = Path.Combine(Shell.System32, exe);
        if (!File.Exists(exe)) throw new ScriptException("Its uninstaller is missing. Remove the leftovers instead.");
        var code = await Shell.Run(exe, arguments, line, cancel);
        line($"The uninstaller ended with code {code}");
        for (var i = 0; i < waitSeconds * 2 && !Shell.Practice && IsInstalled(p) && File.Exists(exe); i++) await Task.Delay(500, cancel);
        return Shell.Practice || !IsInstalled(p) || !File.Exists(exe);
    }

    internal static (string Exe, string Arguments) Split(string command)
    {
        command = Environment.ExpandEnvironmentVariables(command).Trim();
        if (StartupApps.FileOf(command) is not { } exe) return (command, "");
        var rest = command.Substring(command.StartsWith("\"", StringComparison.Ordinal) ? exe.Length + 2 : exe.Length);
        return (exe, rest.Trim());
    }

    // ---- What it left

    public IReadOnlyList<Leftover> Leftovers(InstalledProgram p, IReadOnlyList<InstalledProgram> others, CancellationToken cancel = default)
    {
        others = [.. others.Where(o => o.Key != p.Key)];
        var found = new List<Leftover>();
        var names = NamesOf(p);
        // Another program with the same name, such as a second version, still needs what's shared.
        names.RemoveWhere(n => others.Any(o => NamesOf(o).Contains(n)));
        var home = p.Folder is not null && Allowed(p.Folder) && !others.Any(o => Overlap(o.Folder, p.Folder)) ? p.Folder : null;
        var maker = Plain(p.Publisher ?? "");

        void AddFolder(string path)
        {
            if (found.Any(f => f.Kind == LeftoverKind.Folder && (Same(f.Place, path) || Inside(path, f.Place))) || !Allowed(path) || others.Any(o => Overlap(o.Folder, path))) return;
            var (bytes, saves) = Measure(path, cancel);
            found.Add(new(LeftoverKind.Folder, path, null, saves ? "May hold saved games or projects" : places.Data.Any(d => Inside(path, d)) ? "Settings and data" : "Program files", bytes, !saves));
        }

        if (home is not null && Directory.Exists(home)) AddFolder(home);
        foreach (var root in places.Programs.Concat(places.Data))
            foreach (var folder in Folders(root))
            {
                cancel.ThrowIfCancellationRequested();
                var name = Plain(folder.Name);
                if (names.Contains(name)) AddFolder(folder.FullName);
                else if (maker.Length > 2 && (name == maker || maker.StartsWith(name, StringComparison.Ordinal) && name.Length > 3))
                    foreach (var inner in Folders(folder.FullName)) if (names.Contains(Plain(inner.Name))) AddFolder(inner.FullName);
            }

        foreach (var root in Software)
            foreach (var key in registry.Keys(root))
            {
                var name = Plain(key);
                if (names.Contains(name)) found.Add(new(LeftoverKind.Key, root + "\\" + key, null, "Settings in the registry", 0, true));
                else if (maker.Length > 2 && name == maker)
                    foreach (var inner in registry.Keys(root + "\\" + key)) if (names.Contains(Plain(inner))) found.Add(new(LeftoverKind.Key, $@"{root}\{key}\{inner}", null, "Settings in the registry", 0, true));
            }
        if (registry.KeyExists(p.Key)) found.Add(new(LeftoverKind.Key, p.Key, null, "Entry in the list of installed programs", 0, true));

        if (home is not null)
        {
            foreach (var root in Software)
                foreach (var name in registry.Names(root + Run))
                    if (registry.Get(root + Run, name) is { } v && StartupApps.FileOf(v.Data) is { } file && Inside(file, home)) found.Add(new(LeftoverKind.Value, root + Run, name, "Opens with Windows", 0, true));
            foreach (var service in registry.Keys(Services))
                if (registry.Get(Services + "\\" + service, "ImagePath")?.Data is { } image && Inside(image.TrimStart('"').Replace(@"\??\", ""), home)) found.Add(new(LeftoverKind.Service, service, null, "Background service", 0, true));
            foreach (var (file, target) in Shortcuts()) if (Inside(target, home)) found.Add(new(LeftoverKind.File, file, null, "Shortcut", 0, true));
        }
        return found;
    }

    /// <summary>Entries of programs that are already gone. Only facts: the file they point at doesn't exist.</summary>
    public IReadOnlyList<Leftover> Dead()
    {
        var found = new List<Leftover>();
        foreach (var list in Lists)
            foreach (var id in registry.Keys(list))
            {
                var key = list + "\\" + id;
                if (registry.Get(key, "DisplayName")?.Data is not { Length: > 0 } name || registry.Get(key, "UninstallString")?.Data is not { } command || registry.Get(key, "SystemComponent")?.Data == "1") continue;
                if (StartupApps.FileOf(command) is { } exe && Missing(exe) && !(Folder(registry.Get(key, "InstallLocation")?.Data) is { } home && Directory.Exists(home)))
                    found.Add(new(LeftoverKind.Key, key, null, name + ", still listed as installed", 0, true));
            }
        foreach (var root in Software)
            foreach (var name in registry.Names(root + Run))
                if (registry.Get(root + Run, name) is { } v && StartupApps.FileOf(v.Data) is { } file && Missing(file)) found.Add(new(LeftoverKind.Value, root + Run, name, name + ", opens with Windows", 0, true));
        foreach (var (file, target) in Shortcuts()) if (Missing(target)) found.Add(new(LeftoverKind.File, file, null, Path.GetFileNameWithoutExtension(file) + ", broken shortcut", 0, true));
        return found;
    }

    /// <summary>A file on a drive that isn't plugged in isn't missing.</summary>
    private static bool Missing(string file) => file.Length > 3 && file[1] == ':' && Directory.Exists(file.Substring(0, 3)) && !File.Exists(file) && !Directory.Exists(file);

    // ---- Removing

    /// <summary>Files go to the Recycle Bin. Registry keys are first saved as .reg files, so everything can come back.</summary>
    /// <returns>What couldn't be removed.</returns>
    public async Task<IReadOnlyList<Leftover>> Delete(IReadOnlyList<Leftover> items, Action<string> line, CancellationToken cancel)
    {
        var stuck = new List<Leftover>();
        var backup = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Duskbar", "Removed " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture));
        var saved = 0;
        // Services first, so their files aren't in use.
        foreach (var x in items.OrderByDescending(i => i.Kind == LeftoverKind.Service))
        {
            cancel.ThrowIfCancellationRequested();
            line("Removing " + x.Place + (x.Value is null ? "" : " > " + x.Value));
            if (Shell.Practice) continue;
            try
            {
                var ok = true;
                switch (x.Kind)
                {
                    case LeftoverKind.Service:
                        ok = await Save(Services + "\\" + x.Place);
                        if (!ok) break;
                        await Shell.Run(Path.Combine(Shell.System32, "sc.exe"), $"stop \"{x.Place}\"", line, cancel);
                        ok = await Shell.Run(Path.Combine(Shell.System32, "sc.exe"), $"delete \"{x.Place}\"", line, cancel) == 0;
                        break;
                    case LeftoverKind.Folder or LeftoverKind.File:
                        ok = (x.Kind == LeftoverKind.File || Allowed(x.Place)) && Recycle(x.Place);
                        break;
                    case LeftoverKind.Value:
                        if (ok = await Save(x.Place)) registry.Delete(x.Place, x.Value!);
                        break;
                    case LeftoverKind.Key:
                        ok = await Save(x.Place) && await Shell.Run(Path.Combine(Shell.System32, "reg.exe"), $"delete \"{RegExe(x.Place)}\" /f /reg:64", line, cancel) == 0;
                        break;
                }
                if (!ok) stuck.Add(x);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ScriptException) { line(e.Message); stuck.Add(x); }
        }
        if (saved > 0) line("Registry backup: " + backup);
        return stuck;

        async Task<bool> Save(string key)
        {
            Directory.CreateDirectory(backup);
            return await Shell.Run(Path.Combine(Shell.System32, "reg.exe"), $"export \"{RegExe(key)}\" \"{Path.Combine(backup, ++saved + ".reg")}\" /y /reg:64", line, cancel) == 0;
        }
    }

    private string RegExe(string path) => path.StartsWith("HKCU:", StringComparison.Ordinal) && registry is WindowsRegistry { UserSid: { } sid } ? @"HKU\" + sid + path.Substring(5) : path.Replace(":\\", "\\");

    // ---- Rules

    /// <summary>"Krita (x64) 5.3.4 (git c5b23e3)" is known as "krita".</summary>
    internal static HashSet<string> NamesOf(InstalledProgram p)
    {
        var name = Regex.Replace(p.Name, @"\([^)]*\)|\[[^\]]*\]", " ");
        name = Regex.Replace(name, @"(?i)\s+(version|v)?\.?\s*\d+(\.\d+)*[a-z]?\b.*$", " ");
        name = Regex.Replace(name, @"(?i)\b(x64|x86|64-bit|32-bit|version)\b|[™®©]", " ");
        var all = new HashSet<string> { Plain(name) };
        if (p.Folder is not null) all.Add(Plain(Path.GetFileName(p.Folder)));
        if (p.Publisher is { } maker && Plain(name).StartsWith(Plain(maker), StringComparison.Ordinal)) all.Add(Plain(name).Substring(Plain(maker).Length));
        all.RemoveWhere(n => n.Length < 4 || IsShared(n) || n.All(char.IsDigit));
        return all;
    }

    internal static string Plain(string text) => Regex.Replace(text.ToLowerInvariant(), @"[^\p{L}\p{Nd}]", "");

    /// <summary>Only folders below the known roots, or an install folder of its own elsewhere. Never a root, Windows, a link or a person's files.</summary>
    internal bool Allowed(string path)
    {
        path = path.TrimEnd('\\');
        if (path.Length < 4 || !Path.IsPathRooted(path) || path.IndexOf("..", StringComparison.Ordinal) >= 0 || IsShared(Plain(Path.GetFileName(path)))) return false;
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var roots = places.Programs.Concat(places.Data).Concat(places.Shortcuts).ToList();
        if (Same(path, windows) || Inside(path, windows) || roots.Any(r => Same(r, path) || Inside(r, path))) return false;
        if (!roots.Any(r => Inside(path, r)))
        {
            // Elsewhere: not a drive's top level folder with several things in it, and nothing inside someone's user folder.
            var users = Path.GetDirectoryName(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) ?? @"C:\Users";
            if (Same(path, users) || Inside(path, users)) return false;
        }
        try { return !Directory.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static string? Folder(string? path) => path?.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\') is { Length: > 3 } p && p[1] == ':' ? p : null;
    private static string? FolderOf(string? file) => file is not null && Path.IsPathRooted(file) ? Folder(Path.GetDirectoryName(file)) : null;
    private static bool Same(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
    internal static bool Inside(string path, string folder) => path.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
    private static bool Overlap(string? a, string b) => a is not null && (Same(a, b) || Inside(a, b) || Inside(b, a));

    private static IEnumerable<DirectoryInfo> Folders(string root)
    {
        try { return Directory.Exists(root) ? new DirectoryInfo(root).GetDirectories().Where(d => (d.Attributes & FileAttributes.ReparsePoint) == 0) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private static (long Bytes, bool Saves) Measure(string folder, CancellationToken cancel)
    {
        long bytes = 0;
        var saves = false;
        var todo = new Stack<DirectoryInfo>([new DirectoryInfo(folder)]);
        while (todo.Count > 0)
        {
            cancel.ThrowIfCancellationRequested();
            var d = todo.Pop();
            try
            {
                foreach (var item in d.EnumerateFileSystemInfos())
                    if (item is FileInfo f) bytes += f.Length;
                    else if ((item.Attributes & FileAttributes.ReparsePoint) == 0)
                    {
                        todo.Push((DirectoryInfo)item);
                        saves |= Regex.IsMatch(item.Name, "(?i)^(save|saves|savegames?|saved games|savedata|worlds|projects|profiles)$");
                    }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return (bytes, saves);
    }

    private IReadOnlyList<(string File, string Target)>? _shortcuts;
    private IReadOnlyList<(string File, string Target)> Shortcuts()
    {
        if (_shortcuts is not null) return _shortcuts;
        var all = new List<(string, string)>();
        dynamic? shell = Type.GetTypeFromProgID("WScript.Shell") is { } t ? Activator.CreateInstance(t) : null;
        if (shell is null) return all;
        foreach (var root in places.Shortcuts.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string[] files;
            try { files = Directory.Exists(root) ? Directory.GetFiles(root, "*.lnk", SearchOption.AllDirectories) : []; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { continue; }
            foreach (var file in files)
                try { if ((string)shell.CreateShortcut(file).TargetPath is { Length: > 3 } target) all.Add((file, target)); } catch (COMException) { }
        }
        return _shortcuts = all;
    }

    /// <summary>Call after something was removed.</summary>
    public void Forget() => _shortcuts = null;

    // ---- Recycle Bin

    private static bool Recycle(string path)
    {
        var op = new FileOp { What = 3, From = path + "\0\0", Flags = 0x40 | 0x10 | 0x400 | 0x4 | 0x4000 }; // undoable, no questions, no windows, but warn rather than destroy what doesn't fit
        return SHFileOperation(ref op) == 0 && !op.Aborted && !File.Exists(path) && !Directory.Exists(path);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FileOp { public IntPtr Window; public uint What; public string From; public string? To; public ushort Flags; [MarshalAs(UnmanagedType.Bool)] public bool Aborted; public IntPtr Names; public string? Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHFileOperation(ref FileOp op);
}

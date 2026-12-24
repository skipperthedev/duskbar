// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace Duskbar.Core;

public enum Outcome { Done, Restart, AlreadyFine, Failed }

public static class Winget
{
    /// <summary>Null when this PC has no working WinGet.</summary>
    public static string? Find()
    {
        var alias = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\winget.exe");
        if (File.Exists(alias)) return alias;
        // An administrator account that isn't the signed-in one may not have the alias.
        try
        {
            return Directory.GetDirectories(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps"), "Microsoft.DesktopAppInstaller_*_8wekyb3d8bbwe")
                .OrderByDescending(d => Version.TryParse(Path.GetFileName(d).Split('_')[1], out var v) ? v : new Version(0, 0))
                .Select(d => Path.Combine(d, "winget.exe")).FirstOrDefault(File.Exists);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    public static async Task<(Outcome Result, string? Problem)> Do(string verb, string id, Action<string>? line, CancellationToken cancel)
    {
        var exe = Find() ?? throw new ScriptException("WinGet is missing. Open Repair and choose Reinstall next to WinGet.");
        var code = await Shell.Run(exe, Arguments(verb, id), line, cancel).ConfigureAwait(false);
        return Read(code, verb);
    }

    public static string Arguments(string verb, string id)
    {
        const string quiet = " --accept-source-agreements --disable-interactivity --silent";
        if (verb == "upgrade" && id == "all") return "upgrade --all --include-unknown --accept-package-agreements" + quiet;
        var source = "winget";
        if (id.StartsWith("msstore:", StringComparison.Ordinal)) { source = "msstore"; id = id.Substring(8); }
        if (id.Any(c => !(char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or '+'))) throw new ArgumentException("Not a package name: " + id);
        return $"{verb} --id {id} --exact --source {source}" + (verb == "uninstall" ? "" : " --accept-package-agreements") + quiet;
    }

    public static (Outcome, string?) Read(int code, string verb) => code switch
    {
        0 => (Outcome.Done, null),
        3010 or 1641 or -1978334967 or -1978334965 => (Outcome.Restart, null),
        -1978335135 or -1978335189 => (Outcome.AlreadyFine, null),
        -1978335212 => verb == "uninstall" ? (Outcome.AlreadyFine, null) : (Outcome.Failed, "WinGet no longer offers it"),
        -1978335107 or -1978335146 => (Outcome.Failed, "its installer refuses to run as administrator"),
        -1978335224 => (Outcome.Failed, "the download failed"),
        -1978335215 => (Outcome.Failed, "the download didn't match its checksum, so it was not installed"),
        -1978334974 or -1978334975 => (Outcome.Failed, "it is open. Close it and try again"),
        -1978334971 => (Outcome.Failed, "the drive is full"),
        -1978334973 => (Outcome.Failed, "another installer is running"),
        _ => (Outcome.Failed, $"WinGet error 0x{code:X8}"),
    };

    /// <summary>The package names of everything WinGet recognizes on this PC.</summary>
    public static async Task<HashSet<string>> Installed(CancellationToken cancel = default)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Find() is not { } exe) return found;
        var file = Path.Combine(Path.GetTempPath(), "duskbar-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            await Shell.Read(exe, $"export -o \"{file}\" --accept-source-agreements --disable-interactivity", null, cancel).ConfigureAwait(false);
            if (File.Exists(file) && Json.Parse(File.ReadAllText(file)) is Dictionary<string, object?> all)
                foreach (var package in all.Maps("Sources").SelectMany(s => s.Maps("Packages"))) if (package.Str("PackageIdentifier") is { } id) found.Add(id);
        }
        catch (FormatException) { }
        finally { try { File.Delete(file); } catch (IOException) { } }
        return found;
    }
}

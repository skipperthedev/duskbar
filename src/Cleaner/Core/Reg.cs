// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace Duskbar.Core;

/// <summary>A registry value as text: numbers in decimal, binary in hex.</summary>
public sealed record RegValue(RegistryValueKind Kind, string Data)
{
    public static RegValue Of(string type, string data) => new((RegistryValueKind)Enum.Parse(typeof(RegistryValueKind), type), data);

    public static RegValue From(object value, RegistryValueKind kind) => new(kind, value switch
    {
        int n => unchecked((uint)n).ToString(CultureInfo.InvariantCulture),
        long n => unchecked((ulong)n).ToString(CultureInfo.InvariantCulture),
        byte[] b => string.Concat(b.Select(x => x.ToString("X2"))),
        string[] lines => string.Join("\n", lines),
        _ => value.ToString() ?? "",
    });

    public object ToObject() => Kind switch
    {
        RegistryValueKind.DWord => unchecked((int)uint.Parse(Data, CultureInfo.InvariantCulture)),
        RegistryValueKind.QWord => unchecked((long)ulong.Parse(Data, CultureInfo.InvariantCulture)),
        RegistryValueKind.MultiString => Data.Length == 0 ? new string[0] : Data.Split('\n'),
        RegistryValueKind.String or RegistryValueKind.ExpandString => Data,
        _ => Enumerable.Range(0, Data.Length / 2).Select(i => Convert.ToByte(Data.Substring(i * 2, 2), 16)).ToArray(),
    };
}

/// <summary>Paths look like "HKLM:\SOFTWARE\..." or "HKCU:\...". An empty name is a key's default value.</summary>
public interface IRegistry
{
    RegValue? Get(string path, string name);
    void Set(string path, string name, RegValue value);
    void Delete(string path, string name);
    bool KeyExists(string path);
    void DeleteEmptyKey(string path);
    IReadOnlyList<string> Names(string path);
    IReadOnlyList<string> Keys(string path);
}

public sealed class WindowsRegistry : IRegistry
{
    /// <summary>
    /// The signed-in person's own part of the registry. When a standard user types an administrator's password, the
    /// app runs as that administrator, and HKCU would be the wrong person's settings.
    /// </summary>
    private readonly string? _userSid = OtherUserSid();
    internal string? UserSid => _userSid;

    private RegistryKey? Open(string path, bool write, bool create = false)
    {
        var cut = path.IndexOf(":\\", StringComparison.Ordinal);
        if (cut < 0) throw new ArgumentException("Not a registry path: " + path);
        var rest = path.Substring(cut + 2);
        var hive = path.Substring(0, cut) switch
        {
            "HKLM" => RegistryHive.LocalMachine, "HKU" => RegistryHive.Users,
            "HKCU" => _userSid is null ? RegistryHive.CurrentUser : RegistryHive.Users,
            var other => throw new ArgumentException("Unknown hive: " + other),
        };
        if (path.StartsWith("HKCU:", StringComparison.Ordinal) && _userSid is not null) rest = _userSid + "\\" + rest;
        using var root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        return create ? root.CreateSubKey(rest, true) : root.OpenSubKey(rest, write);
    }

    public RegValue? Get(string path, string name)
    {
        try
        {
            using var key = Open(path, false);
            return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is { } v ? RegValue.From(v, key.GetValueKind(name)) : null;
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException) { return null; }
    }

    public void Set(string path, string name, RegValue value)
    {
        using var key = Open(path, true, true) ?? throw new IOException("Couldn't open " + path);
        key.SetValue(name, value.ToObject(), value.Kind);
    }

    public void Delete(string path, string name) { using var key = Open(path, true); key?.DeleteValue(name, false); }
    public bool KeyExists(string path) { using var key = Open(path, false); return key is not null; }

    public void DeleteEmptyKey(string path)
    {
        using (var key = Open(path, false)) if (key is null || key.ValueCount > 0 || key.SubKeyCount > 0) return;
        var cut = path.LastIndexOf('\\');
        using var parent = Open(path.Substring(0, cut), true);
        parent?.DeleteSubKey(path.Substring(cut + 1), false);
    }

    public IReadOnlyList<string> Names(string path) { using var key = Open(path, false); return key?.GetValueNames() ?? []; }
    public IReadOnlyList<string> Keys(string path) { using var key = Open(path, false); return key?.GetSubKeyNames() ?? []; }

    private static string? OtherUserSid()
    {
        try
        {
            var session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
            string user = Ask(session, 5), domain = Ask(session, 7);
            using var me = WindowsIdentity.GetCurrent();
            if (user.Length == 0 || string.Equals(me.Name, domain + "\\" + user, StringComparison.OrdinalIgnoreCase)) return null;
            var sid = ((SecurityIdentifier)new NTAccount(domain, user).Translate(typeof(SecurityIdentifier))).Value;
            if (sid == me.User?.Value) return null;
            using var hive = Registry.Users.OpenSubKey(sid);
            return hive is null ? null : sid;
        }
        catch { return null; }
    }

    private static string Ask(int session, int what)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, session, what, out var text, out _)) return "";
        try { return Marshal.PtrToStringUni(text) ?? ""; } finally { WTSFreeMemory(text); }
    }

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int what, out IntPtr text, out int size);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr memory);
}

/// <summary>Reads through to another registry but keeps every change in memory. Used by practice mode and the tests.</summary>
public sealed class PracticeRegistry(IRegistry? below = null) : IRegistry
{
    private readonly Dictionary<string, Dictionary<string, RegValue?>> _changes = new(StringComparer.OrdinalIgnoreCase);

    public RegValue? Get(string path, string name) => _changes.TryGetValue(path, out var k) && k.TryGetValue(name, out var v) ? v : below?.Get(path, name);
    public void Set(string path, string name, RegValue value) => Change(path)[name] = value;
    public void Delete(string path, string name) { if (KeyExists(path)) Change(path)[name] = null; }
    public bool KeyExists(string path) => _changes.ContainsKey(path) || _changes.Keys.Any(k => k.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)) || below?.KeyExists(path) == true;
    public void DeleteEmptyKey(string path) { if (below?.KeyExists(path) != true && Names(path).Count == 0 && Keys(path).Count == 0) _changes.Remove(path); }

    public IReadOnlyList<string> Names(string path)
    {
        var names = new HashSet<string>(below?.Names(path) ?? [], StringComparer.OrdinalIgnoreCase);
        if (_changes.TryGetValue(path, out var k)) foreach (var pair in k) if (pair.Value is null) names.Remove(pair.Key); else names.Add(pair.Key);
        return [.. names];
    }

    public IReadOnlyList<string> Keys(string path) => [.. (below?.Keys(path) ?? []).Concat(_changes.Keys
        .Where(k => k.StartsWith(path + "\\", StringComparison.OrdinalIgnoreCase)).Select(k => k.Substring(path.Length + 1).Split('\\')[0])).Distinct(StringComparer.OrdinalIgnoreCase)];

    private Dictionary<string, RegValue?> Change(string path) =>
        _changes.TryGetValue(path, out var k) ? k : _changes[path] = new(StringComparer.OrdinalIgnoreCase);
}

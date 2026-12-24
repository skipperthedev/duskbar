// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Duskbar.Core;

namespace Duskbar.Notch;

/// <summary>One published version: its number and the fingerprint of each file.</summary>
internal sealed record Release(Version Version, IReadOnlyList<(string Name, string Hash, long Size)> Files);

/// <summary>
/// New versions come from the project's GitHub releases and from nowhere else. Nothing about the user or the PC is sent.
/// A version only counts when the list of its files carries the owner's signature, so neither a changed download nor a stolen GitHub account is enough to get in.
/// </summary>
internal static class Update
{
    public const string Page = "https://github.com/acemakesgames/duskbar";
    /// <summary>The public half of the signing key. The private half never leaves the owner's PC.</summary>
    internal const string Signer = "<RSAKeyValue><Modulus>wCm8XlbbjSa4aksGO4U5YSYxZUnmrWdqvBjRmLaryvJQYhqsUr9H/hBsH8qmReUVE6/bdxhuGrQM4NbHrxjbi+dXUMI/NG0ooz5oIWzy7UJ+8Dnl5b3f5hFlIgj9TufceuSOALjjZmhFVkbcdMsHK4GHNDXgX4Oky6Q7PVHKiQgTd/2Hppc4GpXtzV3TmHX+hdAYqarbHZqkKdEH9HY+CqSO9i925YRJU2ezzp2xgZTlTCz+Npf8miOpSiZ9N0Ri7QpKO/+xFsgRpSNPeAJyZQoKgw+DKiwiq311Gpz6896QyttJ07XoAFzQ5XEgNaZGmD7k0H8ChYoE3uA8xvmsg+aq8/Y148DAzoKfVaWoUzZ8rGHNN68Hcy6YLJNM3zhCA2LmPrtABV7kzcQD1egyu5IJ72AY9wKNvGfqumY76XoPhd7YseZRhjaZ+J4ts/uHiCTM3+R4pUV24FA+woR0WJpqXET8uxkp4lRihc75cToRN79hNHEr24eB9Iour4td</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";

    public static readonly string[] Programs = ["Duskbar.exe", "DuskbarCleaner.exe"];
    public static Version Now { get; } = Three(typeof(Update).Assembly.GetName().Version);
    private static string Folder => Path.GetDirectoryName(Program.ExePath);
    private static Version Three(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    // ---- What may be trusted

    /// <summary>Null unless the signature fits, the list is complete and the version is newer.</summary>
    internal static Release? Check(byte[] list, string signature, Version now, string signer = Signer)
    {
        try
        {
            using var rsa = new RSACng(); rsa.FromXmlString(signer);
            if (rsa.KeySize < 3072 || !rsa.VerifyData(list, Convert.FromBase64String(signature.Trim()), HashAlgorithmName.SHA256, RSASignaturePadding.Pss)) return null;
            if (Json.Parse(Encoding.UTF8.GetString(list)) is not Dictionary<string, object?> m || m.Str("app") != "Duskbar" || !Version.TryParse(m.Str("version") ?? "", out var v) || v.Build < 0 || v <= now) return null;
            var files = m.Maps("files").Select(f => (Name: f.Str("name") ?? "", Hash: f.Str("sha256") ?? "", Size: (long)f.At<double>("size"))).ToList();
            // Only our two programs, by their exact names, so a list can never write anywhere else.
            return files.Count == Programs.Length && Programs.All(p => files.Any(f => f.Name == p && f.Hash.Length == 64 && f.Size is > 0 and < 60_000_000)) ? new(v, files) : null;
        }
        catch (Exception e) when (e is CryptographicException or FormatException or ArgumentException or System.Security.XmlSyntaxException) { return null; }
    }

    internal static string Hash(byte[] all) { using var sha = SHA256.Create(); return string.Concat(sha.ComputeHash(all).Select(b => b.ToString("x2"))); }
    internal static bool Fits(byte[] all, (string Name, string Hash, long Size) f) => all.Length == f.Size && Hash(all).Equals(f.Hash, StringComparison.OrdinalIgnoreCase);

    /// <summary>GitHub passes downloads on to its own file servers. Any other address ends it.</summary>
    internal static bool IsGitHub(Uri u) => u.Scheme == "https" && u.IsDefaultPort && (u.Host == "github.com" || u.Host.EndsWith(".githubusercontent.com", StringComparison.Ordinal));

    // ---- Getting it

    private static async Task<byte[]?> Get(string address, int most)
    {
        var at = new Uri(address);
        for (var hop = 0; hop < 5; hop++)
        {
            if (!IsGitHub(at)) return null;
            var ask = (HttpWebRequest)WebRequest.Create(at);
            ask.UserAgent = "Duskbar"; ask.AllowAutoRedirect = false; ask.Timeout = 20000;
            using var late = new Timer(_ => ask.Abort(), null, 120_000, -1);
            using var got = (HttpWebResponse)await ask.GetResponseAsync();
            if ((int)got.StatusCode is >= 300 and < 400) { if (got.Headers["Location"] is not { } next) return null; at = new Uri(at, next); continue; }
            using var s = got.GetResponseStream(); var all = new MemoryStream(); var part = new byte[65536];
            for (int n; (n = await s.ReadAsync(part, 0, part.Length)) > 0;) { all.Write(part, 0, n); if (all.Length > most) return null; }
            return all.ToArray();
        }
        return null;
    }

    /// <summary>The newer version, or null. <paramref name="reached"/> tells whether GitHub answered.</summary>
    public static async Task<(Release? New, bool Reached)> Look()
    {
        try
        {
            var list = await Get(Page + "/releases/latest/download/update.json", 20_000); var sign = await Get(Page + "/releases/latest/download/update.sig", 4_000);
            return list is null || sign is null ? (null, false) : (Check(list, Encoding.ASCII.GetString(sign), Now), true);
        }
        catch (Exception e) when (e is WebException or IOException or ObjectDisposedException or UriFormatException or InvalidOperationException) { return (null, false); }
    }

    /// <summary>Downloads into memory, compares every fingerprint, and only then writes the files beside the running ones.</summary>
    public static async Task<bool> Fetch(Release r)
    {
        try
        {
            foreach (var f in r.Files)
            {
                var all = await Get($"{Page}/releases/download/v{r.Version}/{f.Name}", (int)f.Size + 1);
                if (all is null || !Fits(all, f)) { Tidy(); return false; }
                File.WriteAllBytes(Path.Combine(Folder, f.Name + ".new"), all);
            }
            _ready = r;
            return true;
        }
        catch (Exception e) when (e is WebException or IOException or UnauthorizedAccessException or ObjectDisposedException or UriFormatException or InvalidOperationException) { Tidy(); return false; }
    }

    private static Release? _ready;
    public static Version? Ready => _ready?.Version;

    // ---- Putting it in place

    /// <summary>A running program can be renamed but not overwritten. Every file is checked once more at the last moment, and any failure puts the old ones back.</summary>
    internal static bool Swap(string folder, Release r)
    {
        var moved = new List<string>();
        try
        {
            foreach (var f in r.Files) if (!Fits(File.ReadAllBytes(Path.Combine(folder, f.Name + ".new")), f)) return false;
            foreach (var f in r.Files)
            {
                var at = Path.Combine(folder, f.Name); var had = File.Exists(at);
                if (had) { File.Delete(at + ".old"); File.Move(at, at + ".old"); }
                moved.Add(at);
                File.Move(at + ".new", at);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Back(moved); return false; }
    }

    internal static void Back(IEnumerable<string> files)
    {
        foreach (var at in files)
            try { if (!File.Exists(at + ".old")) continue; if (File.Exists(at)) { File.Delete(at + ".bad"); File.Move(at, at + ".bad"); } File.Move(at + ".old", at); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Set when the program closes only to come back as the new version.</summary>
    public static bool Restarting { get; private set; }
    public static bool Apply() { if (_ready is null || !Swap(Folder, _ready)) return false; return Restarting = true; }

    /// <summary>Starts the new version once the old one has let go of everything. If it closes at once, the old one comes back.</summary>
    public static void Handover()
    {
        try
        {
            using var fresh = Process.Start(new ProcessStartInfo(Path.Combine(Folder, Programs[0]), "--updated") { UseShellExecute = false });
            if (fresh is null || !fresh.WaitForExit(9000)) return;
        }
        catch (System.ComponentModel.Win32Exception) { }
        Back(Programs.Select(p => Path.Combine(Folder, p)));
        try { Process.Start(new ProcessStartInfo(Path.Combine(Folder, Programs[0])) { UseShellExecute = false })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>What an update leaves behind.</summary>
    public static void Tidy() { foreach (var p in Programs) foreach (var end in new[] { ".new", ".old", ".bad" }) try { File.Delete(Path.Combine(Folder, p + end)); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    [StructLayout(LayoutKind.Sequential)] private struct Last { public int Size; public uint Tick; }
    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref Last last);
    /// <summary>Since the mouse or the keyboard was last used.</summary>
    public static TimeSpan Idle { get { var l = new Last { Size = 8 }; return GetLastInputInfo(ref l) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - l.Tick)) : TimeSpan.Zero; } }
}

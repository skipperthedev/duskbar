// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Duskbar.Notch;

/// <summary>Lends chosen files to a phone on the same Wi-Fi. Only someone with the code's secret address can fetch them, and only until it stops.</summary>
internal sealed class Phone : IDisposable
{
    private readonly TcpListener _door;
    private readonly List<string> _files;
    private readonly string _key;
    private readonly SemaphoreSlim _room = new(6);
    private readonly Timer _end;
    private volatile bool _over;
    public string Address { get; }
    public event Action? Ended;

    public Phone(IEnumerable<string> files, IPAddress here, TimeSpan life)
    {
        _files = [.. files.Where(File.Exists)];
        var secret = new byte[12]; using (var random = RandomNumberGenerator.Create()) random.GetBytes(secret);
        _key = string.Concat(secret.Select(b => b.ToString("x2")));
        _door = new(here, 0); _door.Start(8);
        Address = $"http://{here}:{((IPEndPoint)_door.LocalEndpoint).Port}/{_key}/";
        _end = new(_ => Dispose(), null, life, Timeout.InfiniteTimeSpan);
        _ = Listen();
    }

    /// <summary>This PC's address on the home network.</summary>
    public static IPAddress? Here() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp))
        .Select(n => n.GetIPProperties()).Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p => p.UnicastAddresses).Select(a => a.Address).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);

    public void Dispose()
    {
        if (_over) return;
        _over = true; _end.Dispose(); _door.Stop(); Ended?.Invoke();
    }

    private async Task Listen()
    {
        while (!_over)
        {
            TcpClient caller;
            try { caller = await _door.AcceptTcpClientAsync().ConfigureAwait(false); } catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { return; }
            if (!_room.Wait(0)) { caller.Close(); continue; }
            _ = Task.Run(async () => { try { using (caller) await Answer(caller).ConfigureAwait(false); } catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or UnauthorizedAccessException) { } finally { _room.Release(); } });
        }
    }

    private async Task Answer(TcpClient caller)
    {
        var wire = caller.GetStream();
        var head = new byte[4096]; var n = 0;
        using (new Timer(_ => { if (n < head.Length && !Whole()) caller.Close(); }, null, 8000, Timeout.Infinite))
            while (n < head.Length && !Whole()) { var got = await wire.ReadAsync(head, n, head.Length - n).ConfigureAwait(false); if (got == 0) return; n += got; }
        bool Whole() => n > 3 && Encoding.ASCII.GetString(head, 0, n).Contains("\r\n\r\n");
        var ask = Encoding.ASCII.GetString(head, 0, n).Split('\r')[0].Split(' ');
        if (ask.Length < 3 || ask[0] is not ("GET" or "HEAD") || _over || !Same(ask[1], out var rest)) { await Send(wire, "404 Not Found", "text/plain", Encoding.UTF8.GetBytes("Nothing here.")).ConfigureAwait(false); return; }
        if (rest.Length == 0) { await Send(wire, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(Page())).ConfigureAwait(false); return; }
        if (!int.TryParse(rest, out var i) || i < 0 || i >= _files.Count) { await Send(wire, "404 Not Found", "text/plain", Encoding.UTF8.GetBytes("Nothing here.")).ConfigureAwait(false); return; }
        using var file = new FileStream(_files[i], FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 81920, true);
        var top = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {file.Length}\r\nContent-Disposition: attachment; filename*=UTF-8''{Uri.EscapeDataString(Path.GetFileName(_files[i]))}\r\n{Safe}");
        await wire.WriteAsync(top, 0, top.Length).ConfigureAwait(false);
        if (ask[0] == "GET") await file.CopyToAsync(wire).ConfigureAwait(false);
    }

    /// <summary>Compares every character, so the time taken gives nothing away.</summary>
    private bool Same(string path, out string rest)
    {
        rest = "";
        var need = "/" + _key + "/";
        if (path.Length < need.Length) return false;
        var off = 0; for (var i = 0; i < need.Length; i++) off |= path[i] ^ need[i];
        rest = path.Substring(need.Length); return off == 0;
    }

    private const string Safe = "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\nConnection: close\r\n\r\n";
    private static async Task Send(Stream wire, string state, string kind, byte[] body)
    {
        var top = Encoding.ASCII.GetBytes($"HTTP/1.1 {state}\r\nContent-Type: {kind}\r\nContent-Length: {body.Length}\r\n{Safe}");
        await wire.WriteAsync(top, 0, top.Length).ConfigureAwait(false); await wire.WriteAsync(body, 0, body.Length).ConfigureAwait(false);
    }

    private string Page() => "<!doctype html><meta name=viewport content='width=device-width'><title>Files from your PC</title><style>body{background:#0b0b0b;color:#f2f1ee;font:17px system-ui;margin:24px}a{display:block;background:#1d1d1d;color:inherit;text-decoration:none;padding:18px;border-radius:16px;margin:10px 0;overflow-wrap:anywhere}small{color:#b4b3b0}</style><h2>Files from your PC</h2>"
        + string.Concat(_files.Select((f, i) => $"<a href='{i}'>{WebUtility.HtmlEncode(Path.GetFileName(f))}<br><small>{Size(new FileInfo(f).Length)}</small></a>"));
    private static string Size(long b) => b >= 1 << 30 ? $"{b / 1073741824.0:0.0} GB" : b >= 1 << 20 ? $"{b / 1048576.0:0.0} MB" : $"{Math.Max(1, b / 1024)} KB";
}

/// <summary>Draws a QR code (version 4, up to 78 characters): enough for one address.</summary>
internal static class Qr
{
    public const int Size = 33;
    private const int Data = 80, Check = 20;

    public static bool[,] Make(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        if (bytes.Length > 78) throw new ArgumentException("Too long for this code.", nameof(text));
        var bits = new List<bool>();
        void Put(int v, int n) { for (var i = n - 1; i >= 0; i--) bits.Add((v >> i & 1) != 0); }
        Put(4, 4); Put(bytes.Length, 8); foreach (var b in bytes) Put(b, 8);
        Put(0, Math.Min(4, Data * 8 - bits.Count)); while (bits.Count % 8 != 0) bits.Add(false);
        for (var pad = 0xEC; bits.Count < Data * 8; pad ^= 0xEC ^ 0x11) Put(pad, 8);
        var words = new byte[Data + Check];
        for (var i = 0; i < Data * 8; i++) if (bits[i]) words[i / 8] |= (byte)(0x80 >> i % 8);
        Remainder(words);

        var on = new bool[Size, Size]; var fixed_ = new bool[Size, Size]; // [x, y]
        void Set(int x, int y, bool v) { on[x, y] = v; fixed_[x, y] = true; }
        for (var i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (var (cx, cy) in new[] { (3, 3), (Size - 4, 3), (3, Size - 4) })
            for (var dy = -4; dy <= 4; dy++) for (var dx = -4; dx <= 4; dx++)
                { int x = cx + dx, y = cy + dy, far = Math.Max(Math.Abs(dx), Math.Abs(dy)); if (x >= 0 && y >= 0 && x < Size && y < Size) Set(x, y, far != 2 && far != 4); }
        for (var dy = -2; dy <= 2; dy++) for (var dx = -2; dx <= 2; dx++) Set(26 + dx, 26 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        const int form = 0b111011111000100; // low correction, first mask
        bool F(int i) => (form >> i & 1) != 0;
        for (var i = 0; i <= 5; i++) Set(8, i, F(i));
        Set(8, 7, F(6)); Set(8, 8, F(7)); Set(7, 8, F(8));
        for (var i = 9; i < 15; i++) Set(14 - i, 8, F(i));
        for (var i = 0; i < 8; i++) Set(Size - 1 - i, 8, F(i));
        for (var i = 8; i < 15; i++) Set(8, Size - 15 + i, F(i));
        Set(8, Size - 8, true);

        var at = 0;
        foreach (var (x, y) in Path(fixed_)) { var v = at < words.Length * 8 && (words[at / 8] >> 7 - at % 8 & 1) != 0; at++; on[x, y] = v ^ (x + y) % 2 == 0; }
        return on;
    }

    /// <summary>The zigzag order the bits are read in.</summary>
    internal static IEnumerable<(int X, int Y)> Path(bool[,] taken)
    {
        for (var right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (var v = 0; v < Size; v++) for (var j = 0; j < 2; j++) { int x = right - j, y = (right + 1 & 2) == 0 ? Size - 1 - v : v; if (!taken[x, y]) yield return (x, y); }
        }
    }

    internal static int Times(int a, int b) { var r = 0; for (; b != 0; b >>= 1) { if ((b & 1) != 0) r ^= a; a <<= 1; if (a > 255) a ^= 0x11D; } return r; }

    private static void Remainder(byte[] words)
    {
        var g = new int[Check]; g[Check - 1] = 1; var root = 1;
        for (var i = 0; i < Check; i++) { for (var j = 0; j < Check; j++) { g[j] = Times(g[j], root); if (j + 1 < Check) g[j] ^= g[j + 1]; } root = Times(root, 2); }
        var r = new int[Check];
        for (var i = 0; i < Data; i++) { var f = words[i] ^ r[0]; Array.Copy(r, 1, r, 0, Check - 1); r[Check - 1] = 0; for (var j = 0; j < Check; j++) r[j] ^= Times(g[j], f); }
        for (var i = 0; i < Check; i++) words[Data + i] = (byte)r[i];
    }
}

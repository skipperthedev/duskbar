// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Duskbar.Core;

namespace Duskbar.Notch;

/// <summary>Reads small answers from the two web services a user can turn on. Nothing here runs until they do.</summary>
internal static class Web
{
    public static async Task<object?> Get(string address)
    {
        try
        {
            var ask = (HttpWebRequest)WebRequest.Create(address);
            ask.UserAgent = "Mozilla/5.0 (desktop widget)"; ask.AutomaticDecompression = DecompressionMethods.GZip; ask.AllowAutoRedirect = false;
            var got = ask.GetResponseAsync();
            if (await Task.WhenAny(got, Task.Delay(9000)) != got) { ask.Abort(); _ = got.ContinueWith(t => t.Exception, TaskScheduler.Default); return null; }
            using var answer = await got;
            using var s = answer.GetResponseStream();
            var all = new MemoryStream(); var part = new byte[16384];
            for (int n; (n = await s.ReadAsync(part, 0, part.Length)) > 0;) { all.Write(part, 0, n); if (all.Length > 3_000_000) return null; }
            return Json.Parse(Encoding.UTF8.GetString(all.ToArray()));
        }
        catch (Exception e) when (e is WebException or IOException or InvalidDataException or FormatException or ObjectDisposedException) { return null; }
    }

    public static Dictionary<string, object?>? In(this object? o, string name) => (o as Dictionary<string, object?>)?.TryGetValue(name, out var v) == true ? v as Dictionary<string, object?> : null;
    public static T? At<T>(this object? o, string name) => (o as Dictionary<string, object?>)?.TryGetValue(name, out var v) == true && v is T t ? t : default;
}

/// <summary>The weather for a town the user typed, from open-meteo.com. No account and no location from Windows.</summary>
internal static class Weather
{
    public sealed record Now(string Place, double Degrees, double High, double Low, string Glyph, string Words);
    private static DateTime _read;
    private static string _for = "";
    public static Now? Last { get; private set; }

    public static async Task<Now?> Read(string town, bool fahrenheit)
    {
        var key = town + fahrenheit;
        if (key == _for && Last is not null && (DateTime.UtcNow - _read).TotalMinutes < 30) return Last;
        if (key != _for) Last = null;
        var found = (await Web.Get("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(town))).At<List<object?>>("results")?.FirstOrDefault();
        if (found is null) return Last;
        string N(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);
        var w = await Web.Get($"https://api.open-meteo.com/v1/forecast?latitude={N(found.At<double>("latitude"))}&longitude={N(found.At<double>("longitude"))}&current=temperature_2m,weather_code,is_day&daily=temperature_2m_max,temperature_2m_min&forecast_days=1&timezone=auto" + (fahrenheit ? "&temperature_unit=fahrenheit" : ""));
        if (w.In("current") is not { } now) return Last;
        double Day(string n) => w.In("daily").At<List<object?>>(n)?.FirstOrDefault() is double d ? d : 0;
        var (glyph, words) = Say((int)now.At<double>("weather_code"), now.At<double>("is_day") > 0);
        (_for, _read) = (key, DateTime.UtcNow);
        return Last = new(found.At<string>("name") ?? town, now.At<double>("temperature_2m"), Day("temperature_2m_max"), Day("temperature_2m_min"), glyph, words);
    }

    /// <summary>The World Meteorological Organization's codes in plain words.</summary>
    internal static (string Glyph, string Words) Say(int code, bool day) => code switch
    {
        0 => day ? ("\uE706", "Clear") : ("\uE708", "Clear night"), 1 or 2 => day ? ("\uE706", "Some clouds") : ("\uE708", "Some clouds"), 3 => ("\uE753", "Cloudy"), 45 or 48 => ("\uE753", "Fog"),
        >= 51 and <= 57 => ("\uEB42", "Drizzle"), >= 61 and <= 67 or >= 80 and <= 82 => ("\uEB42", "Rain"), >= 71 and <= 77 or 85 or 86 => ("\uE9C8", "Snow"), >= 95 => ("\uE945", "Thunder"), _ => ("\uE753", "Cloudy"),
    };
}

/// <summary>Song words that follow the music, from lrclib.net. Only the song's name and artist are sent.</summary>
internal static class Lyrics
{
    private static string _for = "";
    public static List<(double At, string Words)> Lines { get; private set; } = [];

    public static async void Load(string title, string artist, double seconds)
    {
        var key = title + "|" + artist;
        if (key == _for || title.Length == 0) return;
        _for = key; Lines = [];
        var all = await Web.Get($"https://lrclib.net/api/search?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}") as List<object?>;
        if (_for != key) return; // another song started meanwhile
        if (all is null) { _for = ""; return; }
        var best = all.Where(s => s.At<string>("syncedLyrics") is { Length: > 0 }).OrderBy(s => seconds > 0 ? Math.Abs(s.At<double>("duration") - seconds) : 0).FirstOrDefault();
        if (best is not null && (seconds <= 0 || Math.Abs(best.At<double>("duration") - seconds) < 12)) Lines = Parse(best.At<string>("syncedLyrics")!);
    }

    internal static List<(double At, string Words)> Parse(string lrc)
    {
        var list = new List<(double, string)>();
        foreach (var line in lrc.Split('\n'))
        {
            var times = Regex.Matches(line, @"\[(\d{1,3}):(\d{1,2}(?:\.\d{1,3})?)\]");
            if (times.Count == 0) continue;
            var words = line.Substring(line.LastIndexOf(']') + 1).Trim();
            foreach (Match t in times) list.Add((int.Parse(t.Groups[1].Value) * 60 + double.Parse(t.Groups[2].Value, CultureInfo.InvariantCulture), words));
        }
        return [.. list.OrderBy(l => l.Item1)];
    }

    /// <summary>The line being sung, and the one after it.</summary>
    public static (string Now, string Next) At(double seconds)
    {
        var i = Lines.FindLastIndex(l => l.At <= seconds + .15);
        return (i < 0 ? "" : Lines[i].Words, i + 1 < Lines.Count ? Lines[i + 1].Words : "");
    }
}

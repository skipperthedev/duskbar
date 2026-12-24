// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;

namespace Duskbar.Notch;

/// <summary>What is playing, from any app that reports it to Windows.</summary>
public sealed class Media
{
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private TimeSpan _position;
    private DateTimeOffset _at;
    private double _rate = 1;

    public string Title { get; internal set; } = "";
    public string Artist { get; internal set; } = "";
    public string App { get; private set; } = "";
    public bool IsPlaying { get; internal set; }
    public TimeSpan Length { get; internal set; }
    public BitmapSource? Art { get; internal set; }
    public Color[] Palette { get; private set; } = [];
    public Color Tint { get; internal set; } = Color.FromRgb(0xF2, 0xF1, 0xEE);
    public bool HasSong => Title.Length > 0;

    public event Action? Changed;
    public event Action? SongChanged;

    public TimeSpan Position
    {
        get
        {
            var now = IsPlaying ? _position + TimeSpan.FromTicks((long)((DateTimeOffset.Now - _at).Ticks * _rate)) : _position;
            return now < TimeSpan.Zero ? TimeSpan.Zero : Length > TimeSpan.Zero && now > Length ? Length : now;
        }
        internal set { _position = value; _at = DateTimeOffset.Now; }
    }

    public async void Start()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => _ui.BeginInvoke(new Action(Follow));
            Follow();
        }
        catch (Exception e) when (e.IsWindows()) { } // no media service on this Windows
    }

    private void Follow()
    {
        var next = _manager?.GetCurrentSession();
        if (_session is not null) { _session.MediaPropertiesChanged -= OnSong; _session.PlaybackInfoChanged -= OnState; _session.TimelinePropertiesChanged -= OnTime; }
        _session = next;
        if (next is null) { Title = Artist = App = ""; Art = null; Palette = []; IsPlaying = false; Length = default; Changed?.Invoke(); return; }
        next.MediaPropertiesChanged += OnSong; next.PlaybackInfoChanged += OnState; next.TimelinePropertiesChanged += OnTime;
        App = next.SourceAppUserModelId ?? "";
        ReadState(); ReadTime(); ReadSong();
    }

    private void OnSong(object s, object e) => _ui.BeginInvoke(new Action(ReadSong));
    private void OnState(object s, object e) => _ui.BeginInvoke(new Action(() => { ReadState(); ReadTime(); Changed?.Invoke(); }));
    private void OnTime(object s, object e) => _ui.BeginInvoke(new Action(() => { ReadTime(); Changed?.Invoke(); }));

    private void ReadState() => Try(s => { var i = s.GetPlaybackInfo(); IsPlaying = i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; _rate = i.PlaybackRate ?? 1; });
    private void ReadTime() => Try(s => { var t = s.GetTimelineProperties(); (_position, _at, Length) = (t.Position, t.LastUpdatedTime, t.EndTime - t.StartTime); });

    private void Try(Action<GlobalSystemMediaTransportControlsSession> read)
    {
        try { if (_session is { } s) read(s); } catch (Exception e) when (e.IsWindows()) { } // the player closed in between
    }

    private async void ReadSong()
    {
        var session = _session;
        if (session is null) return;
        try
        {
            var p = await session.TryGetMediaPropertiesAsync();
            if (p is null || session != _session) return;
            var isNew = p.Title != Title;
            (Title, Artist) = (p.Title ?? "", p.Artist ?? "");
            BitmapSource? art = null;
            if (p.Thumbnail is { } picture)
            {
                using var source = await picture.OpenReadAsync();
                var bytes = new MemoryStream();
                await source.AsStreamForRead().CopyToAsync(bytes);
                art = await Task.Run(() => Decode(bytes, 240));
            }
            if (session != _session) return;
            SetArt(art);
            Changed?.Invoke();
            if (isNew && HasSong) SongChanged?.Invoke();
        }
        catch (Exception e) when (e.IsWindows() || e is IOException or NotSupportedException or FileFormatException or OverflowException) { Changed?.Invoke(); }
    }

    internal void SetArt(BitmapSource? art)
    {
        Art = art;
        (Palette, Tint) = art is null ? ([], Color.FromRgb(0xF2, 0xF1, 0xEE)) : (PaletteOf(art), TintOf(art));
    }

    internal static BitmapSource? Decode(Stream bytes, int width)
    {
        if (bytes.Length == 0) return null;
        bytes.Position = 0;
        var image = new BitmapImage();
        image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.DecodePixelWidth = width; image.StreamSource = bytes; image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>The cover's three main colours, different from each other and dark enough for white text.</summary>
    internal static Color[] PaletteOf(BitmapSource art)
    {
        var (pixels, _) = Pixels(art);
        var bins = new Dictionary<int, (double N, double R, double G, double B)>();
        for (var i = 0; i < pixels.Length; i += 4 * 7)
        {
            double b = pixels[i], g = pixels[i + 1], r = pixels[i + 2], max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            if (max < 28) continue; // black says nothing about the cover
            var weight = .25 + (max - min) / max; // colour counts for more than grey
            var key = ((int)r >> 5) << 6 | ((int)g >> 5) << 3 | (int)b >> 5;
            bins.TryGetValue(key, out var x);
            bins[key] = (x.N + weight, x.R + r * weight, x.G + g * weight, x.B + b * weight);
        }
        var picked = new List<(double R, double G, double B)>();
        foreach (var x in bins.Values.OrderByDescending(x => x.N))
        {
            (double R, double G, double B) c = Level(x.R / x.N, x.G / x.N, x.B / x.N);
            if (picked.All(q => Math.Abs(q.R - c.R) + Math.Abs(q.G - c.G) + Math.Abs(q.B - c.B) > 70)) picked.Add(c);
            if (picked.Count == 3) break;
        }
        if (picked.Count == 0) picked.Add((90, 90, 90));
        while (picked.Count < 3) { var c = picked[0]; var k = picked.Count == 1 ? .55 : .78; picked.Add((c.R * k, c.G * k, c.B * k)); }
        return [.. picked.Select(c => Color.FromRgb((byte)c.R, (byte)c.G, (byte)c.B))];

        static (double, double, double) Level(double r, double g, double b)
        {
            var k = Math.Min(165 / Math.Max(1, Math.Max(r, Math.Max(g, b))), 95 / Math.Max(1, .3 * r + .59 * g + .11 * b));
            return (r * k, g * k, b * k);
        }
    }

    private static (byte[] Pixels, int Stride) Pixels(BitmapSource art)
    {
        var plain = new FormatConvertedBitmap(art, PixelFormats.Bgr32, null, 0);
        var stride = plain.PixelWidth * 4;
        var pixels = new byte[stride * plain.PixelHeight];
        plain.CopyPixels(pixels, stride, 0);
        return (pixels, stride);
    }

    /// <summary>The cover's strongest colour, light enough to read on black.</summary>
    internal static Color TintOf(BitmapSource art)
    {
        var (pixels, _) = Pixels(art);
        double r = 0, g = 0, b = 0, total = 0;
        for (var i = 0; i < pixels.Length; i += 4 * 37)
        {
            double pb = pixels[i], pg = pixels[i + 1], pr = pixels[i + 2], max = Math.Max(pr, Math.Max(pg, pb)), min = Math.Min(pr, Math.Min(pg, pb));
            var weight = max < 40 ? 0 : (max - min) / max * max + 1;
            r += pr * weight; g += pg * weight; b += pb * weight; total += weight;
        }
        if (total < 1) return Color.FromRgb(0xF2, 0xF1, 0xEE);
        (r, g, b) = (r / total, g / total, b / total);
        var top = Math.Max(1, Math.Max(r, Math.Max(g, b)));
        (r, g, b) = (r * 225 / top, g * 225 / top, b * 225 / top);
        var light = (.3 * r + .59 * g + .11 * b) / 255;
        var mix = light < .62 ? (.62 - light) / (1 - light) : 0;
        byte Up(double v) => (byte)Polyfill.Clamp(v + (255 - v) * mix, 0, 255);
        return Color.FromRgb(Up(r), Up(g), Up(b));
    }

    public async void PlayPause() { try { if (_session is { } s) await s.TryTogglePlayPauseAsync(); } catch (Exception e) when (e.IsWindows()) { } }
    public async void Next() { try { if (_session is { } s) await s.TrySkipNextAsync(); } catch (Exception e) when (e.IsWindows()) { } }
    public async void Previous() { try { if (_session is { } s) await s.TrySkipPreviousAsync(); } catch (Exception e) when (e.IsWindows()) { } }
    public async void Seek(double part)
    {
        if (_session is not { } s || Length <= TimeSpan.Zero) return;
        var to = TimeSpan.FromTicks((long)(Length.Ticks * part));
        Position = to; Changed?.Invoke();
        try { await s.TryChangePlaybackPositionAsync(to.Ticks); } catch (Exception e) when (e.IsWindows()) { }
    }
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duskbar.Notch;

public enum ClipKind { Text, Link, Image, Files }

public sealed class Clip(ClipKind kind, string text)
{
    public ClipKind Kind { get; } = kind;
    public string Text { get; } = text;
    public string[] Files { get; set; } = [];
    public BitmapSource? Preview { get; set; }
    public byte[]? Picture { get; set; }
    public string Size { get; set; } = "";
    public DateTime Time { get; } = DateTime.Now;
    public bool Same(Clip other) => Kind == other.Kind && Text == other.Text && Files.SequenceEqual(other.Files) && Size == other.Size && (Picture?.Length ?? 0) == (other.Picture?.Length ?? 0);
}

/// <summary>What was copied since the notch started. It stays in memory and is never written to disk.</summary>
public sealed class Clips
{
    public const int Most = 40, MostPictures = 8;
    public List<Clip> Items { get; } = [];
    public event Action? Changed;
    public int Version { get; private set; }
    private void Tell() { Version++; Changed?.Invoke(); }
    private bool _mine;

    public async void Read()
    {
        if (_mine) { _mine = false; return; }
        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(60 + i * 120); // the copying app may still hold the clipboard
            try { if (Take(Clipboard.GetDataObject()) is { } clip) Add(clip); return; }
            catch (COMException) { }
            catch (Exception e) when (e is OutOfMemoryException or NotSupportedException or ArgumentException or FileFormatException) { return; }
        }
    }

    internal static Clip? Take(IDataObject? data)
    {
        // Password managers mark what they copy with these, so it stays out.
        if (data is null || data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing") || data.GetDataPresent("Clipboard Viewer Ignore")) return null;
        if (data.GetDataPresent("CanIncludeInClipboardHistory") && data.GetData("CanIncludeInClipboardHistory") is MemoryStream { Length: >= 4 } flag && flag.ReadByte() == 0) return null;
        if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files) return new(ClipKind.Files, Path.GetFileName(files[0])) { Files = files };
        if (data.GetDataPresent(DataFormats.UnicodeText) && data.GetData(DataFormats.UnicodeText) is string { Length: > 0 } text)
        {
            if (string.IsNullOrWhiteSpace(text) || Setup.KeyFor(text) is not null) return null; // AI keys are secrets too
            if (text.Length > 200_000) text = text.Substring(0, 200_000);
            return new(IsLink(text) ? ClipKind.Link : ClipKind.Text, text);
        }
        if (data.GetDataPresent(DataFormats.Bitmap) && Clipboard.GetImage() is { } image)
        {
            var solid = new FormatConvertedBitmap(image, PixelFormats.Bgr32, null, 0); // screenshots often claim to be fully transparent
            var bytes = new MemoryStream();
            var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(solid)); png.Save(bytes);
            return new(ClipKind.Image, "") { Picture = bytes.ToArray(), Preview = Media.Decode(bytes, 340), Size = $"{image.PixelWidth} × {image.PixelHeight}" };
        }
        return null;
    }

    public static bool IsLink(string text) => text.Length < 2000 && text.Trim().IndexOfAny([' ', '\n']) < 0 && Uri.TryCreate(text.Trim(), UriKind.Absolute, out var u) && u.Scheme is "http" or "https";

    public void Add(Clip clip)
    {
        Items.RemoveAll(clip.Same);
        Items.Insert(0, clip);
        if (Items.Count > Most) Items.RemoveRange(Most, Items.Count - Most);
        foreach (var old in Items.Where(c => c.Picture is not null).Skip(MostPictures).ToList()) Items.Remove(old);
        Tell();
    }

    public void Copy(Clip clip)
    {
        try
        {
            _mine = true;
            if (clip.Files.Length > 0) { var list = new System.Collections.Specialized.StringCollection(); list.AddRange(clip.Files); Clipboard.SetFileDropList(list); }
            else if (clip.Picture is { } p) { var i = new BitmapImage(); i.BeginInit(); i.CacheOption = BitmapCacheOption.OnLoad; i.StreamSource = new MemoryStream(p); i.EndInit(); Clipboard.SetImage(i); }
            else Clipboard.SetDataObject(clip.Text, true);
            Items.Remove(clip); Items.Insert(0, clip); Tell();
        }
        catch (COMException) { _mine = false; }
    }

    public void Clear() { Items.Clear(); Tell(); }
}

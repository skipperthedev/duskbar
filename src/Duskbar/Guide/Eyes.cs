// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duskbar.Notch;

/// <summary>One picture of the screen. It lives in memory only and is never written to disk.</summary>
internal sealed record Frame(byte[] Jpeg, int W, int H, byte[] Mini)
{
    public const int Across = 96, Down = 54;
    /// <summary>Whether anything worth sending differs. A blinking text cursor isn't.</summary>
    /// <param name="only">The part of the screen that counts, in screen pixels. A video beside it doesn't.</param>
    public static bool Differs(byte[]? a, byte[] b, Rect? only = null)
    {
        if (a is null || a.Length != b.Length) return true;
        int n = 0, left = 0, top = 0, right = Across, bottom = b.Length / Across;
        if (only is { IsEmpty: false } r && b.Length == Across * Down)
        {
            var (w, h) = Eyes.Screen;
            (left, top) = (Math.Max(0, (int)(r.X * Across / w)), Math.Max(0, (int)(r.Y * Down / h)));
            (right, bottom) = (Math.Min(Across, (int)Math.Ceiling(r.Right * Across / w)), Math.Min(Down, (int)Math.Ceiling(r.Bottom * Down / h)));
        }
        for (var y = top; y < bottom; y++) for (var x = left; x < right; x++) if (Math.Abs(a[y * Across + x] - b[y * Across + x]) > 7 && ++n >= 3) return true;
        return false;
    }
}

internal static class Eyes
{
    public static (int W, int H) Screen => (GetSystemMetrics(0), GetSystemMetrics(1));

    // The same memory is used for every picture of one size, and given back when the help ends.
    private static readonly Dictionary<int, byte[]> Room = [];
    public static void Forget() { lock (Room) Room.Clear(); }

    /// <summary>The main screen at most this wide. Null while Windows shows its own secure screen.</summary>
    public static Frame? Take(int wide, bool jpeg = true) { lock (Room) return Look(wide, jpeg); }

    private static Frame? Look(int wide, bool jpeg)
    {
        var (sw, sh) = Screen;
        if (sw <= 0 || sh <= 0) return null;
        int w = Math.Min(wide, sw), h = (int)Math.Round((double)sh * w / sw);
        IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen), map = CreateCompatibleBitmap(screen, w, h), old = SelectObject(dc, map);
        try
        {
            SetStretchBltMode(dc, w == sw ? 3 : 4); SetBrushOrgEx(dc, 0, 0, IntPtr.Zero);
            if (!StretchBlt(dc, 0, 0, w, h, screen, 0, 0, sw, sh, 0x00CC0020)) return null;
            SelectObject(dc, old);
            if (!Room.TryGetValue(w * h * 4, out var pixels)) Room[w * h * 4] = pixels = new byte[w * h * 4];
            var header = new Header { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
            if (GetDIBits(screen, map, 0, (uint)h, pixels, ref header, 0) == 0) return null;
            var mini = Shrink(pixels, w, h);
            if (!jpeg) return new([], w, h, mini);
            var image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, w * 4); image.Freeze();
            var e = new JpegBitmapEncoder { QualityLevel = 68 }; e.Frames.Add(BitmapFrame.Create(image));
            using var s = new MemoryStream(); e.Save(s);
            return new(s.ToArray(), w, h, mini);
        }
        finally { SelectObject(dc, old); DeleteObject(map); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); }
    }

    /// <summary>96 by 54 grey dots, enough to tell whether something changed.</summary>
    internal static byte[] Shrink(byte[] p, int w, int h)
    {
        const int W = Frame.Across, H = Frame.Down; var mini = new byte[W * H];
        for (var y = 0; y < H; y++) for (var x = 0; x < W; x++)
        {
            int x0 = x * w / W, x1 = Math.Max(x0 + 1, (x + 1) * w / W), y0 = y * h / H, y1 = Math.Max(y0 + 1, (y + 1) * h / H), sum = 0, n = 0;
            for (var j = y0; j < y1; j += 3) for (var i = x0; i < x1; i += 3) { var k = (j * w + i) * 4; sum += p[k] + 2 * p[k + 1] + p[k + 2]; n += 4; }
            mini[y * W + x] = (byte)(sum / n);
        }
        return mini;
    }

    /// <summary>Waits until a page or a menu has finished appearing.</summary>
    public static async Task Settle(CancellationToken stop, int most = 3000, Func<Rect?>? where = null)
    {
        await Task.Delay(280, stop);
        byte[]? last = null; var still = 0;
        for (var t = 0; t < most && still < 2; t += 220)
        {
            var now = await Task.Run(() => Take(480, false)?.Mini);
            if (now is null) return;
            still = Frame.Differs(last, now, where?.Invoke()) ? 0 : still + 1; last = now;
            await Task.Delay(220, stop);
        }
    }

    [StructLayout(LayoutKind.Sequential)] private struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; }
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int what);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int w, int h);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr what);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr h);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(IntPtr dc, int x, int y, IntPtr old);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr to, int x, int y, int w, int h, IntPtr from, int fx, int fy, int fw, int fh, uint how);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] pixels, ref Header header, uint usage);
}

/// <summary>A real button, link or field on the screen, in screen pixels.</summary>
internal sealed record Thing(string Name, Rect Box, AutomationElement? Element);

/// <summary>Asks Windows what is really there, so the cursor lands on the button itself and not a little beside it.</summary>
internal static class Finder
{
    private static readonly ControlType[] Clickable = [ControlType.Button, ControlType.Hyperlink, ControlType.MenuItem, ControlType.ListItem, ControlType.TabItem, ControlType.CheckBox, ControlType.RadioButton, ControlType.ComboBox, ControlType.Edit, ControlType.TreeItem, ControlType.SplitButton, ControlType.Image, ControlType.DataItem];

    private static async Task<T?> Within<T>(int ms, Func<T?> find) where T : class
    {
        var work = Task.Run(() => { try { return find(); } catch (Exception e) when (e is ElementNotAvailableException or System.ComponentModel.Win32Exception or TimeoutException || e.IsWindows()) { return null; } });
        return await Task.WhenAny(work, Task.Delay(ms)) == work ? await work : null;
    }

    public static Task<Thing?> At(double x, double y, int ms = 900) => Within(ms, () => Climb(x, y));

    /// <summary>The thing the AI means: the one under its point when the words match, else the nearest one with those words.</summary>
    public static Task<Thing?> Match(double x, double y, string label, IntPtr window, int ms = 1600) => Within(ms, () =>
    {
        var here = Climb(x, y);
        if (label.Length == 0 || here is not null && Likeness(here.Name, label) > 0) return here;
        return window == IntPtr.Zero ? here : Search(x, y, label, window) ?? here;
    });

    private static Thing? Climb(double x, double y)
    {
        var (sw, sh) = Eyes.Screen;
        var e = AutomationElement.FromPoint(new(x, y));
        for (var i = 0; i < 6 && e is not null; i++, e = TreeWalker.ControlViewWalker.GetParent(e))
        {
            var box = e.Current.BoundingRectangle;
            if (box.IsEmpty || box.Width * box.Height > sw * sh * .12) return null;
            if (Clickable.Contains(e.Current.ControlType)) return new(e.Current.Name ?? "", box, e);
        }
        return null;
    }

    private static Thing? Search(double x, double y, string label, IntPtr window)
    {
        var want = new CacheRequest { AutomationElementMode = AutomationElementMode.Full };
        want.Add(AutomationElement.NameProperty); want.Add(AutomationElement.BoundingRectangleProperty);
        using (want.Activate())
        {
            var all = AutomationElement.FromHandle(window).FindAll(TreeScope.Descendants, new AndCondition(new PropertyCondition(AutomationElement.IsOffscreenProperty, false), new OrCondition([.. Clickable.Select(c => new PropertyCondition(AutomationElement.ControlTypeProperty, c))])));
            return Best(all.Cast<AutomationElement>().Select(e => new Thing(e.Cached.Name ?? "", e.Cached.BoundingRectangle, e)), x, y, label);
        }
    }

    internal static Thing? Best(IEnumerable<Thing> all, double x, double y, string label)
    {
        var (sw, sh) = Eyes.Screen; double far = Math.Sqrt((double)sw * sw + (double)sh * sh);
        return all.Where(t => !t.Box.IsEmpty && t.Box.Width > 3 && t.Box.Height > 3)
            .Select(t => (Thing: t, Like: Likeness(t.Name, label), Away: Math.Sqrt(Math.Pow(t.Box.X + t.Box.Width / 2 - x, 2) + Math.Pow(t.Box.Y + t.Box.Height / 2 - y, 2)) / far))
            .Where(t => t.Like == 2 && t.Away < .5 || t.Like == 1 && t.Away < .12)
            .OrderBy(t => t.Away - t.Like * .1).Select(t => t.Thing).FirstOrDefault();
    }

    /// <summary>2 for the same words, 1 when one holds the other, 0 otherwise.</summary>
    internal static int Likeness(string a, string b)
    {
        a = Bare(a); b = Bare(b);
        if (a.Length == 0 || b.Length == 0) return 0;
        return a == b ? 2 : Math.Min(a.Length, b.Length) >= 3 && (a.Contains(b) || b.Contains(a)) ? 1 : 0;
    }

    private static string Bare(string s) => new([.. s.ToLowerInvariant().Where(char.IsLetterOrDigit)]);
}

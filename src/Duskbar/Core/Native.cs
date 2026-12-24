// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duskbar.Notch;

/// <summary>The parts of Windows that .NET has no door to.</summary>
internal static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Spot { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Monitor { public int Size; public Box All, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] public struct AppBar { public int Size; public IntPtr Window; public uint Message, Edge; public Box Area; public IntPtr Param; }
    /// <summary>Windows' INPUT for a key on 64-bit: the union starts at byte 8 and the whole is 40 bytes.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct Key
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public ushort Code;
        [FieldOffset(12)] public uint Flags;
        [FieldOffset(24)] public IntPtr Extra;
    }

    public delegate bool EachWindow(IntPtr window, IntPtr data);

    [DllImport("user32.dll")] public static extern bool EnumWindows(EachWindow each, IntPtr data);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(IntPtr h, int how);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, uint what);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Box box);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Spot spot);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string? name, string? title);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? name, string? title);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int process);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] public static extern IntPtr GetLong(IntPtr h, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetLong(IntPtr h, int index, IntPtr value);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint how);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr monitor, ref Monitor info);
    [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll")] public static extern bool RemoveClipboardFormatListener(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint count, Key[] keys, int size);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint message, IntPtr w, IntPtr l);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);
    [DllImport("shell32.dll")] public static extern IntPtr SHAppBarMessage(uint message, ref AppBar data);
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool GetSystem(uint action, uint size, out int value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool SetSystem(uint action, uint size, IntPtr value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] public static extern bool MouseCurve(uint action, uint size, int[] value, uint flags);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW", CharSet = CharSet.Unicode)] public static extern bool SetWallpaper(uint action, uint size, string path, uint flags);
    [DllImport("powrprof.dll")] public static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);
    [DllImport("powrprof.dll")] public static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] public static extern uint PowerReadACValueIndex(IntPtr root, IntPtr scheme, ref Guid group, ref Guid setting, out uint value);
    [DllImport("kernel32.dll")] public static extern IntPtr LocalFree(IntPtr h);
    [DllImport("powrprof.dll")] public static extern uint PowerSetActiveOverlayScheme(Guid scheme);
    [DllImport("powrprof.dll")] public static extern uint PowerGetEffectiveOverlayScheme(out Guid scheme);

    public const int ExStyle = -20, Style = -16, Owner = -8;
    public const long ToolWindow = 0x80, NoActivate = 0x08000000, AppWindow = 0x40000, ClickThrough = 0x20, Caption = 0xC00000, ThickFrame = 0x40000;

    public static void Mark(Window window, long add, long remove = 0)
    {
        var h = new WindowInteropHelper(window).Handle;
        if (h != IntPtr.Zero) SetLong(h, ExStyle, (IntPtr)((GetLong(h, ExStyle).ToInt64() | add) & ~remove));
    }

    public static string TitleOf(IntPtr h) { var b = new StringBuilder(260); GetWindowText(h, b, b.Capacity); return b.ToString(); }
    public static string ClassOf(IntPtr h) { var b = new StringBuilder(120); GetClassName(h, b, b.Capacity); return b.ToString(); }

    public static string? PathOf(int process)
    {
        var h = OpenProcess(0x1000, false, process);
        if (h == IntPtr.Zero) return null;
        try { var b = new StringBuilder(1024); var n = b.Capacity; return QueryFullProcessImageName(h, 0, b, ref n) ? b.ToString() : null; }
        finally { CloseHandle(h); }
    }

    /// <summary>Presses keys together, then lets go in the opposite order.</summary>
    public static void Press(params ushort[] codes)
    {
        var keys = codes.Select(c => new Key { Type = 1, Code = c }).Concat(codes.Reverse().Select(c => new Key { Type = 1, Code = c, Flags = 2 })).ToArray();
        SendInput((uint)keys.Length, keys, Marshal.SizeOf(typeof(Key)));
    }

    public const ushort Win = 0x5B;
}

/// <summary>.NET turns some of Windows' error codes into a bare Exception, so catching COMException alone misses them.</summary>
internal static class Fault
{
    public static bool IsWindows(this Exception e) => e.GetType() == typeof(Exception) || e is COMException or UnauthorizedAccessException or TypeLoadException or InvalidOperationException or ArgumentException or NotImplementedException or FileNotFoundException;
}

/// <summary>Icons and previews, the same ones File Explorer shows.</summary>
internal static class ShellImage
{
    private static readonly Dictionary<string, BitmapSource> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static BitmapSource? Get(string path, int size, bool iconOnly = true)
    {
        var key = $"{size}|{iconOnly}|{path}";
        lock (Cache) if (Cache.TryGetValue(key, out var known)) return known;
        BitmapSource? image = null;
        try { image = Load(path, size, iconOnly); } catch (Exception e) when (e is COMException or IOException or ArgumentException or UnauthorizedAccessException or InvalidCastException) { }
        // Windows may not have a preview ready yet. Then the plain icon does for now, and the next look asks again.
        if (image is null) return iconOnly ? null : Get(path, size);
        lock (Cache) { if (Cache.Count > 400) Cache.Clear(); Cache[key] = image; }
        return image;
    }

    private static BitmapSource? Load(string path, int size, bool iconOnly)
    {
        var id = typeof(IImageFactory).GUID;
        if (SHCreateItemFromParsingName(path, IntPtr.Zero, ref id, out var item) != 0) return null;
        try
        {
            if (((IImageFactory)item).GetImage(new() { W = size, H = size }, iconOnly ? 4 : 0, out var bitmap) != 0) return null;
            try { return Copy(bitmap); } finally { Native.DeleteObject(bitmap); }
        }
        finally { Marshal.ReleaseComObject(item); }
    }

    /// <summary>WPF's own conversion drops transparency, so the pixels are copied by hand.</summary>
    private static BitmapSource? Copy(IntPtr bitmap)
    {
        GetObject(bitmap, Marshal.SizeOf(typeof(BitmapInfo)), out var info);
        if (info.Width <= 0 || info.Height <= 0) return null;
        var header = new Header { Size = 40, Width = info.Width, Height = -info.Height, Planes = 1, Bits = 32 };
        var pixels = new byte[info.Width * info.Height * 4];
        var dc = GetDC(IntPtr.Zero);
        try { if (GetDIBits(dc, bitmap, 0, (uint)info.Height, pixels, ref header, 0) == 0) return null; }
        finally { ReleaseDC(IntPtr.Zero, dc); }
        var clear = true;
        for (var i = 3; i < pixels.Length && clear; i += 4) clear = pixels[i] == 0;
        if (clear && Array.TrueForAll(pixels, p => p == 0)) return null; // nothing drawn yet
        var image = BitmapSource.Create(info.Width, info.Height, 96, 96, clear ? PixelFormats.Bgr32 : PixelFormats.Pbgra32, null, pixels, info.Width * 4);
        image.Freeze();
        return image;
    }

    [StructLayout(LayoutKind.Sequential)] public struct Pair { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo { public int Type, Width, Height, Stride; public short Planes, Bits; public IntPtr Data; }
    [StructLayout(LayoutKind.Sequential)] private struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IImageFactory { [PreserveSig] int GetImage(Pair size, int flags, out IntPtr bitmap); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    [DllImport("gdi32.dll")] private static extern int GetObject(IntPtr h, int size, out BitmapInfo info);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] pixels, ref Header header, uint usage);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr h, IntPtr dc);
}

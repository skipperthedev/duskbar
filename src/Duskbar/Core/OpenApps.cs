// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Duskbar.Notch;

internal sealed record OpenWindow(IntPtr Handle, string Title, string? Exe, string? AppId)
{
    public string Key => AppId ?? Exe ?? Title;
}

/// <summary>A program kept on the dock: a shortcut or an exe.</summary>
internal sealed record Pin(string Path, string Name, string? Target, string? AppId)
{
    public bool Matches(OpenWindow w) =>
        (AppId is not null && AppId.Equals(w.AppId, StringComparison.OrdinalIgnoreCase)) ||
        (Target is not null && w.Exe is not null && Same(Target, w.Exe) && (w.AppId is null || AppId is null || !w.AppId.Has("._crx_")));

    /// <summary>Apps such as Discord are pinned by a starter, and run from a folder beside it that is named after the version.</summary>
    internal static bool Same(string pinned, string running)
    {
        if (pinned.Equals(running, StringComparison.OrdinalIgnoreCase)) return true;
        string name = System.IO.Path.GetFileName(pinned), home = System.IO.Path.GetDirectoryName(pinned) ?? "";
        return running.StartsWith(home + "\\app-", StringComparison.OrdinalIgnoreCase) && (name.Equals("Update.exe", StringComparison.OrdinalIgnoreCase) || name.Equals(System.IO.Path.GetFileName(running), StringComparison.OrdinalIgnoreCase));
    }
}

internal static class OpenApps
{
    private static readonly Dictionary<IntPtr, (string? Exe, string? Id)> Known = [];

    private static readonly int Me = MyId();
    private static int MyId() { using var me = Process.GetCurrentProcess(); return me.Id; }

    /// <summary>The windows Windows' taskbar would show.</summary>
    public static List<OpenWindow> Find()
    {
        var found = new List<OpenWindow>(); if (Shots.On) return found;
        var seen = new HashSet<IntPtr>();
        Native.EnumWindows((h, _) =>
        {
            if (!Native.IsWindowVisible(h)) return true;
            var ex = Native.GetLong(h, Native.ExStyle).ToInt64();
            if ((ex & Native.AppWindow) == 0 && ((ex & Native.ToolWindow) != 0 || (ex & Native.NoActivate) != 0 || Native.GetWindow(h, 4) != IntPtr.Zero)) return true;
            if (Native.DwmGetWindowAttribute(h, 14, out var cloaked, 4) == 0 && cloaked != 0) return true;
            var title = Native.TitleOf(h);
            if (title.Length == 0 || Native.ClassOf(h) is "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow") return true;
            seen.Add(h);
            if (!Known.TryGetValue(h, out var app))
            {
                Native.GetWindowThreadProcessId(h, out var id);
                app = Known[h] = (Native.PathOf(id), ShellLink.AppIdOf(h));
                if (id == Me && app.Id is null) app = Known[h] = (app.Exe, "Duskbar.Notch");
            }
            found.Add(new(h, title, app.Exe, app.Id));
            return true;
        }, IntPtr.Zero);
        foreach (var gone in Known.Keys.Where(k => !seen.Contains(k)).ToList()) Known.Remove(gone);
        return found;
    }

    public static void Show(OpenWindow w)
    {
        if (Native.IsIconic(w.Handle)) Native.ShowWindowAsync(w.Handle, 9);
        Native.SetForegroundWindow(w.Handle);
    }

    public static void Close(OpenWindow w) => Native.PostMessage(w.Handle, 0x10, IntPtr.Zero, IntPtr.Zero);

    public static Pin? ReadPin(string path)
    {
        if (!File.Exists(path)) return null;
        var name = Path.GetFileNameWithoutExtension(path);
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return new(path, name, path, null);
        var (target, id) = ShellLink.Read(path);
        if (string.IsNullOrEmpty(target)) target = id == "Microsoft.Windows.Explorer" ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe") : null;
        return new(path, name, target, id);
    }

    public static string PinFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

    /// <summary>Passes on what was pinned or unpinned in Windows since last time. A pin taken off the dock stays off.</summary>
    internal static bool Sync(List<string> dock, List<string> seen, List<string> windows)
    {
        bool Has(List<string> l, string p) => l.Contains(p, StringComparer.OrdinalIgnoreCase);
        var fresh = windows.Where(w => !Has(seen, w)).ToList(); var gone = seen.Where(s => !Has(windows, s)).ToList();
        if (fresh.Count + gone.Count == 0) return false;
        dock.RemoveAll(p => Has(gone, p)); seen.RemoveAll(p => Has(gone, p));
        dock.AddRange(fresh.Where(f => !Has(dock, f))); seen.AddRange(fresh);
        return true;
    }

    /// <summary>What is pinned to Windows' taskbar today, as a starting point.</summary>
    public static List<string> WindowsPins()
    {
        var folder = PinFolder;
        return Directory.Exists(folder) ? [.. Directory.GetFiles(folder, "*.lnk").Where(f => ReadPin(f) is { Target: { } t } && File.Exists(t)).OrderBy(f => Path.GetFileName(f) == "File Explorer.lnk" ? 0 : 1)] : [];
    }

    public static void Launch(string path, string? arguments = null, string verb = "")
    {
        try { Process.Start(new ProcessStartInfo(path, arguments ?? "") { UseShellExecute = true, Verb = verb })?.Dispose(); }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException) { }
    }

    /// <summary>Looks at the taskbar, the dock, open windows, the Start menu and Glide's usual folders. The file itself must say it is Glide.</summary>
    public static string? FindGlide(Prefs prefs)
    {
        string In(Environment.SpecialFolder f, string rest) => Path.Combine(Environment.GetFolderPath(f), rest);
        IEnumerable<string?> Places()
        {
            yield return prefs.GlidePath;
            foreach (var p in WindowsPins().Concat(prefs.Pins).Where(p => Path.GetFileName(p).Has("glide"))) yield return ReadPin(p)?.Target;
            foreach (var w in Find()) yield return w.Exe;
            foreach (var f in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.DesktopDirectory })
                if (Directory.Exists(In(f, ""))) foreach (var s in Directory.GetFiles(In(f, ""), "Glide*.lnk")) yield return ReadPin(s)?.Target;
            yield return In(Environment.SpecialFolder.LocalApplicationData, @"Programs\Glide\Glide.exe"); yield return In(Environment.SpecialFolder.ProgramFiles, @"Glide\Glide.exe");
            yield return In(Environment.SpecialFolder.MyDocuments, @"Glide\app\Standalone\Glide.exe"); yield return In(Environment.SpecialFolder.MyDocuments, @"Glide\app\Glide.exe");
        }
        foreach (var p in Places())
            if (!string.IsNullOrEmpty(p) && "Glide.exe".Equals(Path.GetFileName(p), StringComparison.OrdinalIgnoreCase) && File.Exists(p) && FileVersionInfo.GetVersionInfo(p).ProductName == "Glide") return p;
        return null;
    }

    public static void Reveal(string file) => Launch(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"/select,\"{file}\"");

    /// <summary>The program behind a Start menu entry, when its name holds a path. Store apps have none.</summary>
    public static string? FileOf(string id)
    {
        if (id.Length > 39 && id[0] == '{' && id[37] == '}' && Guid.TryParse(id.Substring(0, 38), out var folder) && SHGetKnownFolderPath(ref folder, 0, IntPtr.Zero, out var p) == 0)
            try { id = Marshal.PtrToStringUni(p) + id.Substring(38); } finally { Marshal.FreeCoTaskMem(p); }
        return id.Length > 3 && id[1] == ':' && File.Exists(id) ? id : null;
    }
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    /// <summary>Every app in the Start menu, Store ones included.</summary>
    public static List<(string Name, string Id)> All()
    {
        var list = new List<(string, string)>();
        var item = typeof(ShellLink.IShellItem).GUID;
        if (ShellLink.SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref item, out var folder) != 0) return list;
        Guid items = new("94f60519-2850-4924-aa5a-d15e84868039"), each = typeof(ShellLink.IEnumShellItems).GUID;
        ((ShellLink.IShellItem)folder).BindToHandler(IntPtr.Zero, ref items, ref each, out var o);
        var all = (ShellLink.IEnumShellItems)o;
        while (all.Next(1, out var one, out var got) == 0 && got == 1)
        {
            one.GetDisplayName(0, out var name);
            one.GetDisplayName(0x80018001, out var id);
            if (Shots.On && !Shots.Apps.Contains(name)) continue;
            if (name is not null && id is not null && !id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) list.Add((name, id));
            Marshal.ReleaseComObject(one);
        }
        return [.. list.OrderBy(a => a.Item1, StringComparer.CurrentCultureIgnoreCase)];
    }
}

/// <summary>Shortcuts, app ids and the Start menu's own list, through the shell's COM interfaces.</summary>
internal static class ShellLink
{
    private static PropKey _id = new() { Set = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), Id = 5 };

    public static string? AppIdOf(IntPtr window)
    {
        var id = typeof(IPropertyStore).GUID;
        return SHGetPropertyStoreForWindow(window, ref id, out var store) == 0 ? TextOf(store) : null;
    }

    public static (string? Target, string? AppId) Read(string file)
    {
        var link = (IShellLink)new LinkObject();
        try
        {
            ((IPersistFile)link).Load(file, 0);
            var path = new StringBuilder(1024);
            link.GetPath(path, path.Capacity, IntPtr.Zero, 0);
            return (Environment.ExpandEnvironmentVariables(path.ToString()), TextOf((IPropertyStore)link, release: false));
        }
        catch (Exception e) when (e is COMException or IOException) { return (null, null); }
        finally { Marshal.ReleaseComObject(link); }
    }

    private static string? TextOf(IPropertyStore store, bool release = true)
    {
        try
        {
            if (store.GetValue(ref _id, out var value) != 0) return null;
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Data) : null; } finally { PropVariantClear(ref value); }
        }
        finally { if (release) Marshal.ReleaseComObject(store); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)] public struct PropKey { public Guid Set; public int Id; }
    [StructLayout(LayoutKind.Sequential)] public struct PropValue { public ushort Type, A, B, C; public IntPtr Data, More; }

    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] private class LinkObject;

    [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLink { void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int size, IntPtr data, uint flags); }

    [ComImport, Guid("0000010b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile { void GetClassID(out Guid id); [PreserveSig] int IsDirty(); void Load([MarshalAs(UnmanagedType.LPWStr)] string file, uint mode); }

    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IPropertyStore { void GetCount(out uint count); void GetAt(uint index, out PropKey key); [PreserveSig] int GetValue(ref PropKey key, out PropValue value); }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        void BindToHandler(IntPtr bind, ref Guid handler, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        void GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string? name);
    }

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumShellItems { [PreserveSig] int Next(uint count, out IShellItem item, out uint got); }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHCreateItemFromParsingName(string path, IntPtr bind, ref Guid id, [MarshalAs(UnmanagedType.IUnknown)] out object item);
    [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid id, out IPropertyStore store);
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropValue value);
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32;

namespace Duskbar.Core;

public sealed record Stats(double MemoryUsedGB, double MemoryTotalGB, int Processes, double FreeDiskGB)
{
    public static Stats Now()
    {
        var m = new Pc.MemoryStatus { Length = 64 };
        Pc.GlobalMemoryStatusEx(ref m);
        const double gb = 1024 * 1024 * 1024;
        var ids = new int[8192];
        Pc.EnumProcesses(ids, ids.Length * 4, out var bytes);
        return new((m.Total - m.Available) / gb, m.Total / gb, bytes / 4, new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)).AvailableFreeSpace / gb);
    }
}

/// <summary>Small questions and nudges for Windows itself.</summary>
public static class Pc
{
    public static bool IsAdministrator { get { using var me = WindowsIdentity.GetCurrent(); return new WindowsPrincipal(me).IsInRole(WindowsBuiltInRole.Administrator); } }

    public static ulong InstalledMemoryKB => GetPhysicallyInstalledSystemMemory(out var kb) ? kb : 4UL * 1024 * 1024;

    public static string Name
    {
        get
        {
            const string key = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion";
            var name = Registry.GetValue(key, "ProductName", "Windows") as string ?? "Windows";
            var build = int.TryParse(Registry.GetValue(key, "CurrentBuild", "0") as string, out var b) ? b : 0;
            if (build >= 22000) name = name.Replace("Windows 10", "Windows 11"); // Windows 11 still calls itself 10 here
            return Registry.GetValue(key, "DisplayVersion", null) is string v ? name + " " + v : name;
        }
    }

    public static bool HasBattery => GetSystemPowerStatus(out var p) && (p.BatteryFlag & 128) == 0 && p.BatteryFlag != 255;

    /// <summary>Tells running programs that a setting changed.</summary>
    public static void Announce(string what) => SendMessageTimeout((IntPtr)0xffff, 0x1A, IntPtr.Zero, what, 2, 200, out _);

    public static void SetMouseAcceleration(bool on) { var v = on ? new[] { 6, 10, 1 } : new[] { 0, 0, 0 }; SystemParametersInfo(4, 0, v, 0); }

    /// <summary>Windows starts the taskbar again by itself, with the right permissions. Starting it from here would run it as administrator.</summary>
    public static async Task RestartExplorer()
    {
        var session = Process.GetCurrentProcess().SessionId;
        List<Process> Shells() => [.. Process.GetProcessesByName("explorer").Where(p => p.SessionId == session)];
        foreach (var p in Shells()) try { p.Kill(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        for (var i = 0; i < 25; i++) { await Task.Delay(200); if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero) return; }
        if (Shells().Count == 0) Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryStatus { public uint Length, Load; public ulong Total, Available, PageTotal, PageAvailable, VirtualTotal, VirtualAvailable, Extended; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus { public byte Line, BatteryFlag, Percent, Reserved; public int Life, FullLife; }

    [DllImport("kernel32.dll")] internal static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("psapi.dll")] internal static extern bool EnumProcesses(int[] ids, int size, out int used);
    [DllImport("kernel32.dll")] private static extern bool GetPhysicallyInstalledSystemMemory(out ulong kilobytes);
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out PowerStatus status);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr h, uint message, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint size, int[] value, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string name, string? title);
}

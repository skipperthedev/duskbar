// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace Duskbar.Core;

public interface IServices
{
    /// <summary>2 automatic, 3 manual, 4 disabled. Null when this PC doesn't have the service.</summary>
    int? Start(string name);
    void SetStart(string name, int start);
    bool IsRunning(string name);
    void Run(string name, bool run);
}

public sealed class WindowsServices(IRegistry registry) : IServices
{
    public int? Start(string name) => registry.Get(@"HKLM:\SYSTEM\CurrentControlSet\Services\" + name, "Start") is { } v ? int.Parse(v.Data) : null;

    public void SetStart(string name, int start)
    {
        var manager = OpenSCManager(null, null, 1);
        if (manager == IntPtr.Zero) throw new Win32Exception();
        try
        {
            var service = OpenService(manager, name, 2);
            if (service == IntPtr.Zero) throw new Win32Exception();
            try
            {
                if (!ChangeServiceConfig(service, uint.MaxValue, (uint)start, uint.MaxValue, null, null, IntPtr.Zero, null, null, null, null)) throw new Win32Exception();
            }
            finally { CloseServiceHandle(service); }
        }
        finally { CloseServiceHandle(manager); }
    }

    public bool IsRunning(string name)
    {
        try { using var s = new ServiceController(name); return s.Status == ServiceControllerStatus.Running; }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception) { return false; }
    }

    /// <summary>Best effort: a service that won't stop now simply won't start next time.</summary>
    public void Run(string name, bool run)
    {
        try
        {
            using var s = new ServiceController(name);
            if (run && s.Status == ServiceControllerStatus.Stopped) s.Start();
            else if (!run && s.CanStop) { s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(8)); }
        }
        catch (Exception e) when (e is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException) { }
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern IntPtr OpenSCManager(string? machine, string? database, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern IntPtr OpenService(IntPtr manager, string name, uint access);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ChangeServiceConfig(IntPtr service, uint type, uint start, uint error, string? path, string? group, IntPtr tag, string? dependencies, string? account, string? password, string? display);
    [DllImport("advapi32.dll")] private static extern bool CloseServiceHandle(IntPtr handle);
}

public sealed class PracticeServices(IServices? below = null) : IServices
{
    private readonly Dictionary<string, int> _start = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, bool> _running = new(StringComparer.OrdinalIgnoreCase);
    public int? Start(string name) => _start.TryGetValue(name, out var s) ? s : below?.Start(name);
    public void SetStart(string name, int start) => _start[name] = start;
    public bool IsRunning(string name) => _running.TryGetValue(name, out var r) ? r : below?.IsRunning(name) == true;
    public void Run(string name, bool run) => _running[name] = run;
}

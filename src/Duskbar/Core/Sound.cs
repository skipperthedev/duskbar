// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;

namespace Duskbar.Notch;

public sealed record SoundDevice(string Id, string Name, bool IsCurrent);

/// <summary>Volume, the microphone's mute, and which speakers or headphones are in use.</summary>
public static class Sound
{
    private static IVolume? Volume(int flow)
    {
        try
        {
            if (New().GetDefaultAudioEndpoint(flow, 1, out var device) != 0) return null;
            var id = typeof(IVolume).GUID;
            return device.Activate(ref id, 23, IntPtr.Zero, out var o) == 0 ? (IVolume)o : null;
        }
        catch (COMException) { return null; }
    }

    private static IEnumerator New() => (IEnumerator)new Enumerator();

    public static double Level
    {
        get { if (Volume(0) is not { } v) return 0; v.GetMasterVolumeLevelScalar(out var level); return level; }
        set { if (Volume(0) is not { } v) return; var none = Guid.Empty; v.SetMasterVolumeLevelScalar((float)Polyfill.Clamp(value, 0, 1), ref none); if (value > 0) v.SetMute(false, ref none); }
    }

    public static bool IsMuted { get => Muted(0); set => Mute(0, value); }
    public static bool IsMicMuted { get => Muted(1); set => Mute(1, value); }
    public static bool HasMic => Volume(1) is not null;

    private static bool Muted(int flow) { if (Volume(flow) is not { } v) return false; v.GetMute(out var m); return m; }
    private static void Mute(int flow, bool on) { var none = Guid.Empty; Volume(flow)?.SetMute(on, ref none); }

    public static List<SoundDevice> Devices()
    {
        var list = new List<SoundDevice>();
        try
        {
            var all = New();
            string? current = null;
            if (all.GetDefaultAudioEndpoint(0, 1, out var now) == 0) now.GetId(out current);
            if (all.EnumAudioEndpoints(0, 1, out var devices) != 0) return list;
            devices.GetCount(out var n);
            for (var i = 0; i < n; i++)
            {
                devices.Item(i, out var d);
                d.GetId(out var id);
                var name = "Speakers";
                if (d.OpenPropertyStore(0, out var store) == 0)
                {
                    var key = new ShellLink.PropKey { Set = new("a45c254e-df1c-4efd-8020-67d146a850e0"), Id = 14 };
                    if (store.GetValue(ref key, out var value) == 0 && value.Type == 31) name = Marshal.PtrToStringUni(value.Data) ?? name;
                }
                list.Add(new(id, name, id == current));
            }
        }
        catch (COMException) { }
        return list;
    }

    public static void Use(SoundDevice device)
    {
        try { var policy = (IPolicy)new Policy(); for (var role = 0; role < 3; role++) policy.SetDefaultEndpoint(device.Id, role); }
        catch (Exception e) when (e is COMException or InvalidCastException) { }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class Enumerator;
    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] private class Policy;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int states, out IDevices devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevices { void GetCount(out int count); void Item(int index, out IDevice device); }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDevice
    {
        [PreserveSig] int Activate(ref Guid id, int context, IntPtr settings, [MarshalAs(UnmanagedType.IUnknown)] out object result);
        [PreserveSig] int OpenPropertyStore(int access, out ShellLink.IPropertyStore store);
        void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IVolume
    {
        void A(); void B(); void C(); void D();
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        void E();
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        void F(); void G(); void H(); void I();
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicy
    {
        void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}

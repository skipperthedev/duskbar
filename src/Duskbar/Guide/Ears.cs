// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace Duskbar.Notch;

/// <summary>Windows' oldest sound door. It fits any rate and needs nothing installed.</summary>
internal static class WinMm
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)] public struct Format { public short Tag, Channels; public int Rate, PerSecond; public short Block, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] public struct Head { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
    public static readonly int HeadSize = Marshal.SizeOf(typeof(Head));
    public static readonly int FlagsAt = (int)Marshal.OffsetOf(typeof(Head), nameof(Head.Flags)), RecordedAt = (int)Marshal.OffsetOf(typeof(Head), nameof(Head.Recorded));
    public static Format Pcm(int rate) => new() { Tag = 1, Channels = 1, Rate = rate, PerSecond = rate * 2, Block = 2, Bits = 16 };

    public static IntPtr Make(int size)
    {
        var h = Marshal.AllocHGlobal(HeadSize);
        Marshal.StructureToPtr(new Head { Data = Marshal.AllocHGlobal(size), Length = size }, h, false);
        return h;
    }
    public static IntPtr DataOf(IntPtr head) => Marshal.ReadIntPtr(head);
    public static bool IsDone(IntPtr head) => (Marshal.ReadInt32(head, FlagsAt) & 1) != 0;
    public static void Free(IntPtr head) { Marshal.FreeHGlobal(DataOf(head)); Marshal.FreeHGlobal(head); }

    [DllImport("winmm.dll")] public static extern int waveInOpen(out IntPtr h, int device, ref Format f, IntPtr signal, IntPtr data, int how);
    [DllImport("winmm.dll")] public static extern int waveInPrepareHeader(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] public static extern int waveInUnprepareHeader(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] public static extern int waveInAddBuffer(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] public static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] public static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] public static extern int waveInClose(IntPtr h);
    [DllImport("winmm.dll")] public static extern int waveOutOpen(out IntPtr h, int device, ref Format f, IntPtr signal, IntPtr data, int how);
    [DllImport("winmm.dll")] public static extern int waveOutPrepareHeader(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] public static extern int waveOutUnprepareHeader(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] public static extern int waveOutWrite(IntPtr h, IntPtr head, int size);
    [DllImport("winmm.dll")] public static extern int waveOutReset(IntPtr h);
    [DllImport("winmm.dll")] public static extern int waveOutClose(IntPtr h);
}

/// <summary>The microphone in tenths of a second. Open only while the button is lit.</summary>
internal sealed class Mic : IDisposable
{
    private readonly Thread _thread;
    private volatile bool _over;

    private Mic(IntPtr h, AutoResetEvent signal, int rate, Action<byte[]> heard)
    {
        var size = rate / 10 * 2;
        _thread = new(() =>
        {
            var heads = Enumerable.Range(0, 5).Select(_ => WinMm.Make(size)).ToArray();
            foreach (var b in heads) { WinMm.waveInPrepareHeader(h, b, WinMm.HeadSize); WinMm.waveInAddBuffer(h, b, WinMm.HeadSize); }
            WinMm.waveInStart(h);
            for (var next = 0; !_over;)
            {
                signal.WaitOne(400);
                for (; !_over && WinMm.IsDone(heads[next]); next = (next + 1) % heads.Length)
                {
                    var sound = new byte[Marshal.ReadInt32(heads[next], WinMm.RecordedAt)];
                    Marshal.Copy(WinMm.DataOf(heads[next]), sound, 0, sound.Length);
                    WinMm.waveInAddBuffer(h, heads[next], WinMm.HeadSize);
                    if (sound.Length > 0) heard(sound);
                }
            }
            WinMm.waveInReset(h);
            foreach (var b in heads) { WinMm.waveInUnprepareHeader(h, b, WinMm.HeadSize); WinMm.Free(b); }
            WinMm.waveInClose(h); signal.Dispose();
        }) { IsBackground = true, Name = "Microphone" };
        _thread.Start();
    }

    /// <summary>Null when there is no microphone or Windows keeps programs from using it.</summary>
    public static Mic? Open(int rate, Action<byte[]> heard)
    {
        var f = WinMm.Pcm(rate);
        var signal = new AutoResetEvent(false);
        if (WinMm.waveInOpen(out var h, -1, ref f, signal.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000) != 0) { signal.Dispose(); return null; }
        return new(h, signal, rate, heard);
    }

    public void Dispose() => _over = true;
}

/// <summary>Lets only speech through, with a little before and enough silence after it. Services charge for silence as well.</summary>
internal sealed class Gate
{
    private readonly Queue<byte[]> _before = new();
    private int _open, _loud;
    private double _floor = 250;
    public bool IsOpen => _open > 0;

    public IEnumerable<byte[]> Pass(byte[] sound)
    {
        double sum = 0; var n = sound.Length / 2;
        for (var i = 0; i < n; i++) { double v = (short)(sound[i * 2] | sound[i * 2 + 1] << 8); sum += v * v; }
        var loud = Math.Sqrt(sum / Math.Max(1, n));
        var speech = loud > Math.Max(260, _floor * 2.6);
        if (!speech) _floor = Polyfill.Clamp(_floor * .95 + loud * .05, 20, 1500); // learns how loud the room is
        _loud = speech ? _loud + 1 : 0;
        // A mouse click or a key is over within a tenth of a second. Speech isn't, so it takes two in a row to open.
        if (_open == 0 && _loud < 2) { _before.Enqueue(sound); if (_before.Count > 2) _before.Dequeue(); return []; }
        if (speech) _open = 13; else _open--; // tenths of a second
        if (_open == 0) { _before.Enqueue(sound); return []; }
        var all = _before.Append(sound).ToList(); _before.Clear();
        return all;
    }
}

/// <summary>Plays the AI's voice as it arrives, and falls silent at once when told to.</summary>
internal sealed class Speaker : IDisposable
{
    private IntPtr _h;
    private readonly List<IntPtr> _heads = [];
    private DateTime _until;

    /// <summary>Also true for a moment after the last word, while the room still echoes.</summary>
    public bool IsPlaying { get { lock (_heads) { Tidy(); if (_heads.Count > 0) _until = DateTime.UtcNow.AddMilliseconds(350); return DateTime.UtcNow < _until; } } }

    public void Play(byte[] sound)
    {
        if (sound.Length == 0) return;
        lock (_heads)
        {
            var f = WinMm.Pcm(24000);
            if (_h == IntPtr.Zero && WinMm.waveOutOpen(out _h, -1, ref f, IntPtr.Zero, IntPtr.Zero, 0) != 0) { _h = IntPtr.Zero; return; }
            Tidy();
            var b = WinMm.Make(sound.Length); Marshal.Copy(sound, 0, WinMm.DataOf(b), sound.Length);
            WinMm.waveOutPrepareHeader(_h, b, WinMm.HeadSize);
            if (WinMm.waveOutWrite(_h, b, WinMm.HeadSize) == 0) _heads.Add(b); else { WinMm.waveOutUnprepareHeader(_h, b, WinMm.HeadSize); WinMm.Free(b); }
        }
    }

    private void Tidy() { foreach (var b in _heads.Where(WinMm.IsDone).ToList()) { WinMm.waveOutUnprepareHeader(_h, b, WinMm.HeadSize); WinMm.Free(b); _heads.Remove(b); } }
    public void Clear() { lock (_heads) { if (_h != IntPtr.Zero) WinMm.waveOutReset(_h); Tidy(); _until = default; } }
    public void Dispose() { lock (_heads) { Clear(); if (_h != IntPtr.Zero) WinMm.waveOutClose(_h); _h = IntPtr.Zero; } }
}

/// <summary>Windows' own voice and ears, for an AI that has none. Both work without the internet.</summary>
internal sealed class LocalVoice(Action<string> heard) : IDisposable
{
    private SpeechSynthesizer? _voice;
    private SpeechRecognitionEngine? _ears;

    public void Say(string text)
    {
        try { _voice ??= new(); _voice.SpeakAsyncCancelAll(); _voice.SpeakAsync(text); }
        catch (Exception e) when (e.IsWindows() || e is PlatformNotSupportedException) { }
    }

    public void Hush() { try { _voice?.SpeakAsyncCancelAll(); } catch (Exception e) when (e.IsWindows()) { } }
    public bool IsSpeaking => _voice?.State == SynthesizerState.Speaking;

    public bool Listen(bool on)
    {
        if (!on) { _ears?.Dispose(); _ears = null; return true; }
        try
        {
            var e = new SpeechRecognitionEngine(); e.LoadGrammar(new DictationGrammar()); e.SetInputToDefaultAudioDevice();
            e.SpeechRecognized += (_, r) => { if (!IsSpeaking && r.Result.Confidence > .4 && r.Result.Text.Trim().Length > 2) heard(r.Result.Text.Trim()); };
            e.RecognizeAsync(RecognizeMode.Multiple); _ears = e;
            return true;
        }
        catch (Exception x) when (x.IsWindows() || x is PlatformNotSupportedException) { return false; }
    }

    public void Dispose() { Hush(); _voice?.Dispose(); _voice = null; _ears?.Dispose(); _ears = null; }
}

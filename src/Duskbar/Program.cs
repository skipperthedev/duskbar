// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Threading;
using Duskbar.UI;

namespace Duskbar.Notch;

public static class Program
{
    private const string Name = "DuskbarNotch";
    public static string ExePath => Process.GetCurrentProcess().MainModule.FileName;

    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length == 3 && args[0] == "--guard" && int.TryParse(args[1], out var id) && int.TryParse(args[2], out var before)) { Guard(id, before); return; }
        var shots = args.Length == 2 && args[0] is "--shots" or "--bench" ? args[1] : null;
        using var ask = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Settings");
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, Name + ".Quit");
        // After an update the old version may still be letting go.
        var updated = args.Contains("--updated");
        var one = new Mutex(true, Name, out var first);
        for (var i = 0; updated && !first && i < 60; i++) { one.Dispose(); Thread.Sleep(150); one = new Mutex(true, Name, out first); }
        if (args.Contains("--quit")) { quit.Set(); return; }
        if (!first && shots is null) { ask.Set(); return; } // already running: its settings open instead
        Run(ask, quit, args, shots);
        one.Dispose();
        if (Update.Restarting) Update.Handover();
    }

    /// <summary>A second, tiny process. If the notch is ever killed, this gives Windows' taskbar back.</summary>
    private static void Guard(int id, int before)
    {
        try { using var p = Process.GetProcessById(id); Host.Slim(); p.WaitForExit(); } catch (ArgumentException) { }
        using var one = new Mutex(false, Name, out var alone);
        if (alone) Taskbar.Restore(before);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(EventWaitHandle ask, EventWaitHandle quit, string[] args, string? shots)
    {
        // Measured with --bench: for windows this small the graphics card costs more than it saves, and games get it to themselves.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.DispatcherUnhandledException += (_, e) => { Log(e.Exception); e.Handled = true; };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { Log(e.ExceptionObject as Exception); if (Taskbar.IsAway) Taskbar.Restore(); };
        var host = new Host(shots is null);
        if (shots is not null) { app.Startup += async (_, _) => { try { if (args[0] == "--bench") await Shots.Bench(host, shots); else await Shots.Take(host, shots); } catch (Exception e) { File.WriteAllText(Path.Combine(shots, "error.txt"), e.ToString()); } app.Shutdown(); }; app.Run(); return; }
        app.Startup += (_, _) => { if (!host.Agree()) { app.Shutdown(); return; } host.Start(); if (args.Contains("--settings")) host.OpenSettings(); };
        var a = ThreadPool.RegisterWaitForSingleObject(ask, (_, _) => app.Dispatcher.BeginInvoke(new Action(host.OpenSettings)), null, -1, false);
        var b = ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => app.Dispatcher.BeginInvoke(new Action(app.Shutdown)), null, -1, true);
        app.SessionEnding += (_, _) => host.Stop();
        try { app.Run(); } finally { a.Unregister(null); b.Unregister(null); host.Stop(); }
    }

    internal static void Log(Exception? e)
    {
        try { Directory.CreateDirectory(Prefs.Folder); File.WriteAllText(Path.Combine(Prefs.Folder, "last error.txt"), DateTime.Now + "\r\n" + e); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>What a setting changes, so only that is drawn again.</summary>
[Flags] public enum Part { Notch = 1, Dock = 2, Clock = 4, Start = 8, All = 15 }

/// <summary>Owns the windows and everything they share.</summary>
public sealed class Host
{
    public static Host Now { get; private set; } = null!;
    public Prefs Prefs { get; }
    public Media Media { get; } = new();
    public Clips Clips { get; } = new();
    public Watch Watch { get; } = new();
    public bool IsLive { get; }
    internal NotchWindow? Notch { get; private set; }
    internal DockWindow? Dock { get; private set; }
    private DesktopClock? _clock;
    private SettingsWindow? _settings;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private bool _guarded;
    private StartWindow? _start;
    private WinKey? _keys;
    public bool IsStartOpen => _start?.IsOpen == true;

    public Host(bool live)
    {
        Now = this;
        IsLive = live;
        Prefs = live ? Prefs.Load() : new();
        _soon.Tick += (_, _) => { _soon.Stop(); var p = _later; _later = 0; Apply(p); };
        _save.Tick += (_, _) => { _save.Stop(); Prefs.Save(); };
        if (!Prefs.PinsRead) { Prefs.Pins = OpenApps.WindowsPins(); Prefs.PinsRead = true; }
        Look.Use(Prefs);
    }

    /// <summary>Nothing on the PC changes before the terms were accepted.</summary>
    public bool Agree()
    {
        if (Prefs.Agreed) return true;
        Prefs.Updates = "Automatic"; // what the box shows ticked
        var w = new Welcome(Prefs); w.ShowDialog();
        if (!w.Agreed) return false;
        Prefs.Agreed = true; Prefs.Save(); return true;
    }

    // ---- New versions

    public Version? Newer { get; private set; }
    private readonly DispatcherTimer _news = new() { Interval = TimeSpan.FromMinutes(2) };
    private DateTime _asked;
    private bool _asking;

    private async void Renew()
    {
        if (Prefs.Updates == "Off") return;
        // The change of version takes a second. It waits until nobody is at the PC, and never happens over a game or while helping.
        if (Prefs.Updates == "Automatic" && Update.Ready is not null && Update.Idle.TotalMinutes >= 5 && Watch.Front != Front.Fullscreen && _guide?.State is null or GuideState.Off && _settings is null) { TakeUpdate(); return; }
        if ((DateTime.UtcNow - _asked).TotalHours >= 24 && Update.Ready is null) await LookForUpdate();
    }

    /// <summary>What to tell the person who asked.</summary>
    internal async Task<string> LookForUpdate()
    {
        if (_asking) return "Already looking.";
        _asking = true; _asked = DateTime.UtcNow;
        try
        {
            var (found, reached) = await Update.Look();
            if (found is null) return reached ? $"Version {Update.Now} is the newest." : "GitHub couldn't be reached. Try again later.";
            if (!await Update.Fetch(found)) return "The download didn't work or didn't match its signature, so nothing was changed.";
            Newer = found.Version;
            if (Prefs.Updates == "Ask") Notch?.Hint("Update ready");
            return $"Version {found.Version} is ready.";
        }
        finally { _asking = false; }
    }

    internal bool TakeUpdate() { if (!Update.Apply()) return false; Application.Current.Shutdown(); return true; }

    public void Start()
    {
        Task.Delay(30_000).ContinueWith(_ => { if (Update.Ready is null) Update.Tidy(); }); // it runs, so the version before isn't needed any more
        _news.Tick += (_, _) => Renew(); _news.Start();
        SettingsWindow.Rename(); FindGlide();
        Media.Start(); Apply(); Watch.Start(); Watch.FrontChanged += Quiet; Watch.FrontChanged += Strip; Watch.Tick += Remember; Watch.Tick += () => { if (++_ticks % 10 == 0) _paint?.Sweep(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnScreen;
        TrimSoon(12);
        // "Pin to taskbar" in File Explorer or Start puts a shortcut in this folder.
        if (Directory.Exists(OpenApps.PinFolder))
        {
            _pinned = new(OpenApps.PinFolder, "*.lnk") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            FileSystemEventHandler changed = (_, _) => Application.Current?.Dispatcher.BeginInvoke(new Action(() => { _pins.Stop(); _pins.Start(); }));
            _pinned.Created += changed; _pinned.Deleted += changed; _pinned.Changed += changed; _pinned.Renamed += (s, e) => changed(s, e);
            _pinned.EnableRaisingEvents = true;
        }
        _pins.Tick += (_, _) => { _pins.Stop(); if (OpenApps.Sync(Prefs.Pins, Prefs.PinsSeen, OpenApps.WindowsPins())) { var had = Glide; FindGlide(); Apply(had == Glide ? Part.Dock : Part.Dock | Part.Notch | Part.Start); } };
        _pins.Start();
    }

    /// <summary>Where Glide is on this PC, or null.</summary>
    public string? Glide { get; private set; }
    internal bool ShowsGlide => Glide is not null && Prefs.Glide;

    private void FindGlide()
    {
        if (Glide is not null && File.Exists(Glide)) return;
        Glide = OpenApps.FindGlide(Prefs); Prefs.GlidePath = Glide ?? "";
    }

    /// <summary>Brings Glide to the front, or starts it.</summary>
    internal void OpenGlide()
    {
        if (Glide is null) return;
        var open = OpenApps.Find().FirstOrDefault(w => Glide.Equals(w.Exe, StringComparison.OrdinalIgnoreCase));
        if (open is not null) OpenApps.Show(open); else OpenApps.Launch(Glide);
    }

    private FileSystemWatcher? _pinned;
    private readonly DispatcherTimer _pins = new() { Interval = TimeSpan.FromMilliseconds(700) }; // Windows writes the shortcut in steps
    private Paint? _paint;
    private int _ticks;

    /// <summary>Title bars, borders and Windows' accent follow the theme.</summary>
    public void Recolour()
    {
        if (!IsLive) return;
        if (Prefs.PaintWindows) (_paint ??= new()).Use(Prefs);
        else { _paint?.Dispose(); _paint = null; if (Prefs.WindowsBefore.Count > 0) Paint.Undo(Prefs); }
    }

    /// <summary>A game or a plugged-in screen changed the size, so everything takes its new place.</summary>
    private void OnScreen(object s, EventArgs e) => Application.Current?.Dispatcher.BeginInvoke(new Action(() => ApplySoon(Part.All)));

    private GameStrip? _strip;
    internal void Strip()
    {
        var want = Prefs.GameStrip && Watch.Front == Front.Fullscreen;
        if (want == _strip is not null) return;
        if (want) (_strip = new(Prefs.GamePlace)).Show(); else { _strip!.Close(); _strip = null; }
    }

    // ---- Reminders

    private readonly HashSet<string> _told = [];
    public void Remind(Reminder r) { Prefs.Reminders.Add(r.Write()); Save(); }
    public void Done(string line) { Swap(line, Reminder.Read(line)?.Next(DateTime.Now)); }
    public void Snooze(string line, int minutes) { if (Reminder.Read(line) is { } r) Swap(line, r with { When = DateTime.Now.AddMinutes(minutes) }); }
    private void Swap(string line, Reminder? next) { var i = Prefs.Reminders.IndexOf(line); if (i < 0) return; if (next is null) Prefs.Reminders.RemoveAt(i); else Prefs.Reminders[i] = next.Write(); _told.Remove(line); Save(); }

    /// <summary>Opens the notch when something is due. Over a game it waits until the game is left.</summary>
    private void Remember()
    {
        if (Prefs.Reminders.Count == 0 || Watch.Front == Front.Fullscreen || Notch is null) return;
        var now = DateTime.Now; var ring = false;
        foreach (var line in Prefs.Reminders) if (Reminder.Read(line) is { When: { } t } && t <= now && _told.Add(line)) ring = true;
        if (!ring) return;
        System.Media.SystemSounds.Exclamation.Play();
        if (!Prefs.HiddenTabs.Contains("reminders")) { Notch.Shut(); Notch.Open("reminders"); }
    }

    // ---- One key for the microphone

    private System.Windows.Interop.HwndSource? _ear;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint with, uint key);
    public bool MicKeyTaken { get; private set; }
    public bool GuideKeyTaken { get; private set; }

    /// <summary>The keys that work everywhere, each only while it is turned on.</summary>
    public void HearKeys()
    {
        _ear?.Dispose(); _ear = null; MicKeyTaken = GuideKeyTaken = false;
        if (!Prefs.MicKey && !Prefs.GuideShortcut || !IsLive) return;
        _ear = new(new System.Windows.Interop.HwndSourceParameters("Duskbar keys") { ParentWindow = (IntPtr)(-3), WindowStyle = 0 });
        _ear.AddHook((IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled) =>
        {
            if (message != 0x312) return IntPtr.Zero;
            handled = true;
            if ((int)w == 2) { ToggleGuide(); return IntPtr.Zero; }
            Sound.IsMicMuted = !Sound.IsMicMuted; if (Watch.Front == Front.Fullscreen) System.Media.SystemSounds.Asterisk.Play(); else Notch?.Hint(Sound.IsMicMuted ? "Microphone muted" : "Microphone on");
            return IntPtr.Zero;
        });
        // Ctrl+Alt with M or H, not repeated while held.
        if (Prefs.MicKey) MicKeyTaken = !RegisterHotKey(_ear.Handle, 1, 0x4003, 0x4D);
        if (Prefs.GuideShortcut) GuideKeyTaken = !RegisterHotKey(_ear.Handle, 2, 0x4003, 0x48);
    }

    // ---- Staying awake

    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern uint SetThreadExecutionState(uint what);
    private bool _awake;
    /// <summary>Keeps the PC and its screen on until it is turned off again or Duskbar closes.</summary>
    public bool IsAwake { get => _awake; set { _awake = value; SetThreadExecutionState(value ? 0x80000003 : 0x80000000); } }

    /// <summary>Games keep the keyboard to themselves.</summary>
    private void Quiet() { if (_keys is not null) _keys.Rules.Quiet = Watch.Front == Front.Fullscreen; }

    private void OnKeys(KeyAct act) => Application.Current?.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => { if (act == KeyAct.Settings) OpenSettings("System"); else ToggleStart(); }));

    public void ToggleStart()
    {
        if (!Prefs.Start) { Native.Press(Native.Win); return; }
        Notch?.Shut();
        (_start ??= new(this)).Toggle();
    }

    // ---- The guide

    private Guide? _guide;
    private GuideBox? _box;
    internal Guide Guide => _guide ??= new(this);
    public void ToggleGuide() { if (_box is null) OpenGuide(); else CloseGuide(); }
    public void CloseGuide() => _box?.Close();
    public void OpenGuide()
    {
        if (_box is null) { _box = new(this, Guide); _box.Closed += (_, _) => { _box = null; Trim(); }; }
        _box.Open();
    }

    internal void DockDecide() => Dock?.Decide();

    /// <summary>Brings the screen in line with the settings. Safe to call after any change.</summary>
    public void Apply(Part part = Part.All)
    {
        Look.Use(Prefs);
        // The new one is on screen before the old one goes, so nothing blinks.
        if (part.HasFlag(Part.Clock)) { var old = _clock; _clock = null; if (Prefs.DesktopClock) (_clock = new()).Show(); old?.Close(); }
        if (part.HasFlag(Part.Notch)) { var old = Notch; Notch = null; if (Prefs.Notch) { (Notch = new(this)).Show(); Notch.OnFront(); } old?.Close(); }
        if (part.HasFlag(Part.Dock))
        {
            var old = Dock; Dock = null;
            if (Prefs.Dock) { Protect(); Taskbar.Hide(); (Dock = new(this)).Show(); Dock.Decide(); }
            else if (Taskbar.IsAway) Taskbar.Restore();
            old?.Close();
        }
        if (!IsLive) return;
        if (part == Part.All) Recolour();
        if (part.HasFlag(Part.Start)) { Keys(); HearKeys(); }
        Save();
    }

    private Part _later;
    private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(90) };

    /// <summary>For sliders: waits until the hand slows down.</summary>
    public void ApplySoon(Part part) { _later |= part; _soon.Stop(); _soon.Start(); }

    private void Keys()
    {
        if (Prefs.Start || Prefs.WinSettings) { _keys ??= new(OnKeys); _keys.Rules.Start = Prefs.Start; _keys.Rules.Settings = Prefs.WinSettings; Quiet(); }
        else { _keys?.Dispose(); _keys = null; }
        _start?.Close(); _start = null;
        if (Prefs.Start) Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => (_start ??= new(this)).Warm()));
    }

    internal static void Slim() { using var me = Process.GetCurrentProcess(); SetProcessWorkingSetSize(me.Handle, (IntPtr)(-1), (IntPtr)(-1)); }

    public void Save() { if (!IsLive) return; _save.Stop(); _save.Start(); }

    private void Protect()
    {
        if (_guarded) return;
        _guarded = true;
        try { Process.Start(new ProcessStartInfo(Program.ExePath, $"--guard {Process.GetCurrentProcess().Id} {Taskbar.Before}") { UseShellExecute = false })?.Dispose(); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    public void OpenSettings() => OpenSettings(null);

    public void OpenSettings(string? page)
    {
        if (_settings is null) { _settings = new(this); _settings.Closed += (_, _) => { _settings = null; Trim(); }; _settings.Show(); }
        if (page is not null) _settings.Go(page);
        if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
        _settings.Activate();
        WinKey.Front(new System.Windows.Interop.WindowInteropHelper(_settings).Handle);
    }

    /// <summary>Hands memory back after something big closes.</summary>
    internal static void Trim() => Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => { GC.Collect(2, GCCollectionMode.Optimized); TrimSoon(4); }));

    private static DispatcherTimer? _trim;
    [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr low, IntPtr high);

    /// <summary>Pages only needed for starting up go back to Windows, once things are quiet. Any still in use come straight back.</summary>
    private static void TrimSoon(int seconds)
    {
        _trim?.Stop(); _trim = new(DispatcherPriority.ApplicationIdle) { Interval = TimeSpan.FromSeconds(seconds) };
        _trim.Tick += (_, _) => { _trim.Stop(); using var me = Process.GetCurrentProcess(); SetProcessWorkingSetSize(me.Handle, (IntPtr)(-1), (IntPtr)(-1)); };
        _trim.Start();
    }

    public void Stop()
    {
        if (_save.IsEnabled) { _save.Stop(); Prefs.Save(); }
        _pinned?.Dispose(); _paint?.Dispose(); _paint = null;
        _guide?.Dispose(); _keys?.Dispose(); _keys = null; _ear?.Dispose(); _ear = null; ShelfTab.StopPhone(); _strip?.Close(); _strip = null;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnScreen;
        if (Taskbar.IsAway) Taskbar.Restore();
    }
}

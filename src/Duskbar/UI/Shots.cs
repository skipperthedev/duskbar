// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duskbar.Notch;

/// <summary>Draws every page to a picture without touching the taskbar or your settings. Only for checking the design.</summary>
internal static class Shots
{
    /// <summary>While pictures are drawn, everything that would show this PC or its owner is made up.</summary>
    public static bool On { get; private set; }
    public static readonly string[] Apps = ["Settings", "File Explorer", "Calculator", "Camera", "Character Map", "Clock", "Command Prompt", "Control Panel", "Notepad", "Paint", "Photos", "Snipping Tool", "Sound Recorder", "Task Manager", "Terminal", "Calendar", "Disk Cleanup", "Magnifier", "Registry Editor", "Resource Monitor", "System Information", "Windows Security", "Microsoft Store", "Media Player"];
    public static readonly string[] Speakers = ["Speakers", "Headphones", "Living room TV"];

    public static async Task Take(Host host, string folder)
    {
        Directory.CreateDirectory(folder); On = true;
        (host.Prefs.Pins, host.Prefs.GlidePath) = ([@"C:\Windows\explorer.exe", @"C:\Windows\System32\notepad.exe", @"C:\Windows\System32\charmap.exe", @"C:\Windows\regedit.exe", @"C:\Windows\System32\cleanmgr.exe"], "");
        host.Media.SetArt(Cover());
        (host.Media.Title, host.Media.Artist, host.Media.Length, host.Media.Position, host.Media.IsPlaying) = ("Static Bloom", "Juno Vale", TimeSpan.FromSeconds(186), TimeSpan.FromSeconds(68), true);
        host.Clips.Add(new(ClipKind.Text, "The notch opens when you rest the pointer on it, and shuts when you leave."));
        host.Clips.Add(new(ClipKind.Link, "https://example.com/trip/packing-list"));
        host.Clips.Add(new(ClipKind.Image, "") { Preview = Cover(), Size = "240 × 240", Picture = [1] });
        host.Clips.Add(new(ClipKind.Files, "notepad.exe") { Files = [@"C:\Windows\notepad.exe", @"C:\Windows\explorer.exe", @"C:\Windows\win.ini"] });
        host.Prefs.Shelf = [@"C:\Windows\notepad.exe", @"C:\Windows\win.ini", @"C:\Windows\Web\Wallpaper\Windows\img0.jpg", @"C:\Windows\System32\license.rtf", @"C:\Windows\explorer.exe", @"C:\Windows\regedit.exe"];
        host.Prefs.Reminders = [Reminder.Understand("Call Sam 17:30", DateTime.Now).Write(), new Reminder(DateTime.Now.AddMinutes(-1), true, "Stretch").Write(), "||Buy milk"];
        (host.Prefs.WorldName, host.Prefs.WorldClock, host.Prefs.WeatherPlace) = ("Tokyo", "Tokyo Standard Time", "London");
        host.Watch.Pretend = Front.Desktop; host.Watch.Start();
        var notch = new NotchWindow(host) { Left = -4000 }; notch.Show();
        await Task.Delay(700); Save(notch.Picture, folder, "0 resting");
        foreach (var tab in Tab.All()) { notch.Open(tab.Id); await Task.Delay(tab.Id == "widgets" ? 12000 : 1100); Save(notch.Picture, folder, "tab " + tab.Id); }
        notch.Close();
        host.Prefs.Accent = "#E5314B"; Look.Use(host.Prefs);
        var dock = new DockWindow(host) { Top = -4000 }; dock.Show();
        await Task.Delay(1200); Save(dock.Picture, folder, "dock"); dock.Close();
        var clock = new DesktopClock { Top = -4000 }; clock.Show(); await Task.Delay(300); Save((UIElement)clock.Content, folder, "clock"); clock.Close();
        host.Prefs.Accent = "#F2F1EE"; Look.Use(host.Prefs);
        var set = new SettingsWindow(host) { Left = -4000, WindowStartupLocation = WindowStartupLocation.Manual }; set.Show();
        foreach (var page in new[] { "System", "Devices", "Network", "Apps", "Everything else", "Notch", "Tabs", "Dock", "Start", "Clock", "Live help", "Extras", "Look", "Optimize", "General" }) { set.Go(page); await Task.Delay(1300); Save((UIElement)set.Content, folder, "settings " + page.ToLowerInvariant(), Look.Back); }
        set.Close();
        var start = new StartWindow(host); start.Warm(); start.Left = -4000; start.Show(); start.Left = -4000;
        await Task.Delay(6000); Save(start.Picture_, folder, "start"); start.Type("disp"); await Task.Delay(500); Save(start.Picture_, folder, "start search"); start.Close();
        var pointer = new GuidePointer(); pointer.Go(new(-3000, 300, 120, 40), "Click Display to open it"); await Task.Delay(900); Save(pointer.Picture, folder, "pointer"); pointer.Close();
    }

    /// <summary>Processor and memory while the notch rests, plays, and shows the moving colours. Works on made-up music and touches no settings.</summary>
    public static async Task Bench(Host host, string file)
    {
        var lines = new List<string>(); using var me = System.Diagnostics.Process.GetCurrentProcess();
        async Task Time(string what) { await Task.Delay(1500); me.Refresh(); var from = me.TotalProcessorTime; await Task.Delay(8000); me.Refresh(); lines.Add($"{what}: {(me.TotalProcessorTime - from).TotalMilliseconds / 80:0.0}% of one core, {me.PrivateMemorySize64 >> 20} MB private"); }
        host.Watch.Pretend = Front.Desktop; host.Watch.Start();
        var notch = new NotchWindow(host); notch.Show(); await Time("Resting");
        host.Media.SetArt(Cover()); (host.Media.Title, host.Media.Artist, host.Media.Length, host.Media.IsPlaying) = ("Static Bloom", "Juno Vale", TimeSpan.FromSeconds(186), true); host.Media.Position = TimeSpan.Zero;
        notch.Open("news"); notch.Shut(); await Time("Playing, closed");
        notch.Open("music"); await Time("Playing, open");
        notch.Close(); File.WriteAllLines(file, lines);
    }

    private static void Save(UIElement what, string folder, string name, Brush? back = null)
    {
        var size = what.RenderSize;
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            if (back is not null) dc.DrawRectangle(back, null, new(size));
            dc.DrawRectangle(new VisualBrush(what) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(size) }, null, new(size));
        }
        var b = new RenderTargetBitmap((int)Math.Ceiling(size.Width * 2), (int)Math.Ceiling(size.Height * 2), 192, 192, PixelFormats.Pbgra32);
        b.Render(v);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b));
        using var f = File.Create(Path.Combine(folder, name + ".png")); png.Save(f);
    }

    /// <summary>A made-up album cover: flowers on dark green.</summary>
    private static BitmapSource Cover()
    {
        var v = new DrawingVisual();
        using (var dc = v.RenderOpen())
        {
            dc.DrawRectangle(Look.Of("#123024"), null, new(0, 0, 240, 240));
            foreach (var (x, y, c) in new[] { (70, 78, "#B7E07A"), (160, 66, "#FFD95A"), (120, 158, "#4DB48E"), (50, 184, "#6FD08F"), (190, 178, "#D9EE8A") })
                for (var i = 0; i < 6; i++) { dc.PushTransform(new RotateTransform(i * 60 + 12, x, y)); dc.DrawEllipse(Look.Of(c), null, new(x, y - 22), 11, 19); dc.Pop(); if (i == 5) dc.DrawEllipse(Look.Of("#123024"), null, new(x, y), 8, 8); }
        }
        var b = new RenderTargetBitmap(240, 240, 96, 96, PixelFormats.Pbgra32); b.Render(v); b.Freeze(); return b;
    }
}

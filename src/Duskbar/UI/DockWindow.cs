// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Duskbar.UI;

namespace Duskbar.Notch;

/// <summary>The taskbar's stand-in: a notch along the bottom with Start, your apps, the song, and the clock.</summary>
internal sealed class DockWindow : Window
{
    private const double High = 60, Room = 74;
    private readonly Host _host;
    private readonly NotchShape _shape = new() { Upside = true, High = High, Round = 16, Wide = 300 };
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal }, _apps = new() { Orientation = Orientation.Horizontal }, _song = new() { Orientation = Orientation.Horizontal };
    private readonly Grid _all = new();
    private readonly TranslateTransform _slide = new();
    private readonly Border _edge = new() { Background = Look.Of("#01000000"), Height = 3, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Image _cover = new() { Width = 34, Height = 34, Stretch = Stretch.UniformToFill };
    private readonly TextBlock _play = Look.Icon("\uF8AE", 15), _volume = Look.Icon("\uE767", 17), _net = Look.Icon("\uE839", 17), _time = Look.Say("", 13, null, true), _date = Look.Say("", 12, Look.Of("#C9C8C5"));
    private readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private List<Pin> _pins = [];
    private string _shown = "";
    private bool _away;
    private int _beat;

    public DockWindow(Host host)
    {
        _host = host;
        Title = "Duskbar Dock"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; FontFamily = Look.Font;
        var p = host.Prefs; var size = p.DockSize;
        _shape.Floats = p.DockFloat; _shape.Lined = p.Outline; _shape.Opacity = p.Opacity; _shape.Round = 16 * p.Corners; _leave.Interval = TimeSpan.FromMilliseconds(p.DockDelay);
        Width = SystemParameters.PrimaryScreenWidth; Height = Room * size; Left = 0; Top = SystemParameters.PrimaryScreenHeight - Height;
        _pins = [.. host.Prefs.Pins.Select(OpenApps.ReadPin).OfType<Pin>()];
        Build();
        var moving = new Grid { RenderTransform = _slide, Children = { _shape, new Border { Child = _row, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Height = High, Margin = new(0, 0, 0, p.DockFloat ? 8 : 0) } } };
        _all.Children.Add(moving); _all.Children.Add(_edge);
        _all.LayoutTransform = new ScaleTransform(size, size);
        Content = _all;
        _row.SizeChanged += (_, e) => { _edge.Width = e.NewSize.Width + 20; Motion.Animate(_shape, NotchShape.WideProperty, e.NewSize.Width + 20, IsLoaded ? 260 : 0); };

        _all.MouseEnter += (_, _) => { _leave.Stop(); if (_away) Slide(false); };
        _all.MouseLeave += (_, _) => _leave.Start();
        _leave.Tick += (_, _) => { _leave.Stop(); Decide(); };
        host.Watch.Tick += OnTick; host.Watch.FrontChanged += Decide; host.Media.Changed += OnMedia;
        Closed += (_, _) => { host.Watch.Tick -= OnTick; host.Watch.FrontChanged -= Decide; host.Media.Changed -= OnMedia; _leave.Stop(); };
        OnMedia(); OnTick(); Decide();
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Native.Mark(this, Native.ToolWindow | Native.NoActivate); }

    private static Button Cell(object content, string name, Action click, double width = 44)
    {
        var b = Look.Sized(Look.Press(content, name, click, Look.Clear, Look.Card, 11, name), width, 46);
        var gap = Host.Now.Prefs.DockGap; b.Margin = new(gap, 0, gap, 0);
        return b;
    }

    private static Border Split() => new() { Width = 1, Height = 22, Background = Look.Of("#30FFFFFF"), Margin = new(8, 0, 8, 0) };

    private void Build()
    {
        var logo = new Grid { Width = 21, Height = 21 };
        for (var i = 0; i < 4; i++) logo.Children.Add(new Border { Width = 9.6, Height = 9.6, CornerRadius = new(1.6), Background = Look.Text, HorizontalAlignment = i % 2 == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = i < 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom });
        var start = Cell(logo, "Start", _host.ToggleStart);
        var tools = new ContextMenu(); Style_(tools);
        Item(tools, "Settings", () => _host.OpenSettings("System"));
        Item(tools, "Task Manager", () => OpenApps.Launch("taskmgr.exe"));
        Item(tools, "Terminal", () => OpenApps.Launch("wt.exe"));
        Item(tools, "File Explorer", () => OpenApps.Launch("explorer.exe"));
        Item(tools, "Device Manager", () => OpenApps.Launch("devmgmt.msc"));
        Item(tools, "Disk Management", () => OpenApps.Launch("diskmgmt.msc"));
        start.ContextMenu = tools;
        _row.Children.Add(start);
        if (_host.Prefs.Guide) _row.Children.Add(Cell(Look.Icon("\uE7C9", 19), "Live help", _host.ToggleGuide));
        _row.Children.Add(_apps); _row.Children.Add(Split());

        _cover.Clip = new RectangleGeometry(new(0, 0, 34, 34), 9, 9);
        RenderOptions.SetBitmapScalingMode(_cover, BitmapScalingMode.HighQuality);
        _song.Children.Add(Cell(_cover, "Now playing", () => _host.Notch?.Toggle("music")));
        _song.Children.Add(Cell(_play, "Play or pause", () => _host.Media.PlayPause(), 28));
        _row.Children.Add(_song);

        var p = _host.Prefs;
        if (p.DockHidden) _row.Children.Add(Cell(Look.Icon("\uE76B", 12), "Hidden icons", Taskbar.ShowHiddenIcons, 32));
        if (p.DockNet) _row.Children.Add(Cell(_net, "Network", () => _host.OpenSettings("Network"), 36));
        var volume = Cell(_volume, "Volume", () => { if (_host.Notch is { } n) n.Toggle("controls"); else Native.Press(Native.Win, 0x41); }, 36);
        volume.MouseWheel += (_, e) => { Sound.Level += e.Delta > 0 ? .04 : -.04; Levels(); };
        volume.MouseRightButtonUp += (_, e) => { e.Handled = true; Sound.IsMuted = !Sound.IsMuted; Levels(); };
        if (p.DockVolume) _row.Children.Add(volume);
        _date.Visibility = p.DockDate ? Visibility.Visible : Visibility.Collapsed;
        _time.HorizontalAlignment = _date.HorizontalAlignment = HorizontalAlignment.Center;
        var clock = Cell(new StackPanel { Children = { _time, _date } }, "Clock and widgets", () => { if (_host.Notch is { } n) n.Toggle("widgets"); else Native.Press(Native.Win, 0x4E); }, _host.Prefs.DockSeconds ? 98 : 86);
        if (p.DockClock) _row.Children.Add(clock);
        if (p.DockBell) _row.Children.Add(Cell(Look.Icon("\uEA8F", 17), "Notifications", () => { if (_host.Notch is { } n) n.Toggle("news"); else Native.Press(Native.Win, 0x4E); }, 38));
        var menu = new ContextMenu(); Style_(menu);
        Item(menu, "Dock settings", () => _host.OpenSettings("Dock"));
        Item(menu, "Task Manager", () => OpenApps.Launch("taskmgr.exe"));
        Item(menu, "Use Windows' taskbar", () => { _host.Prefs.Dock = false; _host.Apply(Part.Dock); });
        _row.Background = Look.Clear; _row.ContextMenu = menu;
    }

    // ---- Apps

    private void Fill()
    {
        var open = OpenApps.Find();
        var front = Native.GetForegroundWindow();
        var groups = new List<(Pin? Pin, List<OpenWindow> Windows)>();
        foreach (var pin in _pins) { var mine = open.Where(pin.Matches).ToList(); foreach (var w in mine) open.Remove(w); groups.Add((pin, mine)); }
        foreach (var g in open.GroupBy(w => w.Key, StringComparer.OrdinalIgnoreCase)) groups.Add((null, [.. g]));

        var key = string.Join("|", groups.Select(g => $"{g.Pin?.Path}{g.Windows.FirstOrDefault()?.Key}:{string.Join(",", g.Windows.Select(w => w.Handle).OrderBy(h => (long)h))}:{g.Windows.Any(w => w.Handle == front)}"));
        if (key == _shown) return;
        _shown = key;
        _apps.Children.Clear();
        foreach (var (pin, windows) in groups) _apps.Children.Add(AppButton(pin, windows, windows.Any(w => w.Handle == front)));
    }

    private Button AppButton(Pin? pin, List<OpenWindow> windows, bool active)
    {
        var first = windows.FirstOrDefault();
        var name = pin?.Name ?? NameOf(first!);
        var cell = new Grid { Width = 44, Height = 46, Background = Look.Clear };
        var image = new Image { Source = IconOf(pin, first), Width = _host.Prefs.DockIcon, Height = _host.Prefs.DockIcon };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        cell.Children.Add(image);
        if (windows.Count > 0 && _host.Prefs.DockDots) cell.Children.Add(new Border { Width = active ? 14 : 5, Height = 3, CornerRadius = new(1.5), Background = active ? Look.Accent : Look.Faint, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 1) });
        var button = Cell(cell, name, () => Click(pin));
        if (active) button.Background = Look.Card;
        button.PreviewMouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; Launch(pin, first); } };

        var menu = new ContextMenu(); Style_(menu);
        // Filled when it opens, so titles are never old and a closed window is never offered.
        button.ContextMenuOpening += (_, _) => { windows = [.. OpenApps.Find().Where(w => windows.Any(x => x.Handle == w.Handle))]; first = windows.FirstOrDefault() ?? first; menu.Items.Clear(); Options(); };
        Options();
        button.ContextMenu = menu;
        return button;

        void Options()
        {
        foreach (var w in windows.Take(12)) Item(menu, w.Title.Length > 46 ? w.Title.Substring(0, 45) + "…" : w.Title, () => OpenApps.Show(w));
        if (windows.Count > 0) menu.Items.Add(new Separator { Background = Look.CardHover, Margin = new(8, 4, 8, 4) });
        Item(menu, windows.Count > 0 ? "New window" : "Open", () => Launch(pin, first));
        var path = pin?.Path ?? first?.Exe;
        if (path is not null && File.Exists(path)) { Item(menu, "Run as administrator", () => OpenApps.Launch(path, null, "runas")); Item(menu, "Open file location", () => OpenApps.Reveal(first?.Exe ?? path)); }
        if (pin is not null) Item(menu, "Take off the dock", () => { _host.Prefs.Pins.RemoveAll(p => p == pin.Path); Repin(); });
        else if (path is not null && File.Exists(path) && !path.EndsWith("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase)) Item(menu, "Keep on the dock", () => { _host.Prefs.Pins.Add(path); Repin(); });
        if (windows.Count > 0) Item(menu, windows.Count == 1 ? "Close" : "Close all windows", () => windows.ForEach(OpenApps.Close));
        }
    }

    private void Repin() { _pins = [.. _host.Prefs.Pins.Select(OpenApps.ReadPin).OfType<Pin>()]; _shown = ""; _host.Save(); Fill(); }

    private void Click(Pin? pin)
    {
        var index = _apps.Children.OfType<Button>().ToList().FindIndex(b => b.IsMouseOver);
        var open = OpenApps.Find();
        List<OpenWindow> windows;
        if (pin is not null) windows = [.. open.Where(pin.Matches)];
        else
        {
            foreach (var p in _pins) open.RemoveAll(p.Matches);
            windows = open.GroupBy(w => w.Key, StringComparer.OrdinalIgnoreCase).Skip(index - _pins.Count).FirstOrDefault()?.ToList() ?? [];
        }
        if (windows.Count == 0) { Launch(pin, null); return; }
        var front = windows.FindIndex(w => w.Handle == Native.GetForegroundWindow());
        if (front >= 0 && windows.Count == 1) Native.ShowWindowAsync(windows[0].Handle, 6);
        else OpenApps.Show(front >= 0 ? windows[windows.Count - 1] : windows[0]); // EnumWindows lists the front one first, so the last is the one unseen longest
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Fill));
    }

    private static void Launch(Pin? pin, OpenWindow? window)
    {
        if (pin is not null) OpenApps.Launch(pin.Path);
        else if (window?.AppId is { } id && id.IndexOf('!') > 0) OpenApps.Launch("shell:AppsFolder\\" + id);
        else if (window?.Exe is { } exe) OpenApps.Launch(exe);
    }

    private static string NameOf(OpenWindow w)
    {
        if (w.AppId?.IndexOf('!') > 0 || w.Exe is null) return w.Title;
        try { var d = System.Diagnostics.FileVersionInfo.GetVersionInfo(w.Exe).FileDescription?.Trim(); return string.IsNullOrEmpty(d) ? Path.GetFileNameWithoutExtension(w.Exe) : d!; } catch (IOException) { return w.Title; }
    }

    private static BitmapSource? IconOf(Pin? pin, OpenWindow? w)
    {
        if (pin?.AppId == "Microsoft.Windows.Explorer") return ShellImage.Get("shell:AppsFolder\\Microsoft.Windows.Explorer", 60) ?? ShellImage.Get(pin.Path, 60);
        if (pin is not null) return (pin.Target is { } t && !t.EndsWith("Update.exe", StringComparison.OrdinalIgnoreCase) ? ShellImage.Get(t, 60) : null) ?? ShellImage.Get(pin.Path, 60);
        return (w?.AppId is { } id ? ShellImage.Get("shell:AppsFolder\\" + id, 60) : null) ?? (w?.Exe is { } exe ? ShellImage.Get(exe, 60) : null);
    }

    // ---- Menus

    private static readonly ControlTemplate MenuFace = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate TargetType="ContextMenu" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="14" Padding="5"><StackPanel IsItemsHost="True"/></Border>
        </ControlTemplate>
        """), ItemFace = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("""
        <ControlTemplate TargetType="MenuItem" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Border x:Name="B" Background="Transparent" CornerRadius="10" Padding="12,7,16,8"><ContentPresenter ContentSource="Header"/></Border>
          <ControlTemplate.Triggers><Trigger Property="IsHighlighted" Value="True"><Setter TargetName="B" Property="Background" Value="#1CFFFFFF"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    internal static void Style_(ContextMenu menu) { menu.Template = MenuFace; menu.Background = Look.Card; menu.BorderBrush = Look.CardHover; menu.HasDropShadow = false; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Top; menu.VerticalOffset = -6; }

    internal static void Item(ContextMenu menu, string text, Action click)
    {
        var i = new MenuItem { Header = Look.Say(text), Template = ItemFace };
        System.Windows.Automation.AutomationProperties.SetName(i, text);
        i.Click += (_, _) => click();
        menu.Items.Add(i);
    }

    // ---- Stepping aside

    internal void Decide()
    {
        if (_host.IsStartOpen) { Visibility = Visibility.Visible; Slide(false); return; }
        var front = _host.Watch.Front;
        if (front == Front.Fullscreen) { Visibility = Visibility.Hidden; return; }
        Visibility = Visibility.Visible;
        if (_all.IsMouseOver || _apps.Children.OfType<Button>().Any(b => b.ContextMenu?.IsOpen == true) || _row.Children.OfType<Button>().Any(b => b.ContextMenu?.IsOpen == true) || _row.ContextMenu.IsOpen) return;
        Slide(_host.Prefs.DockHide switch { "Never" => false, "Always" => true, _ => front == Front.Maximized || front == Front.Window && Covered() });
    }

    private bool Covered()
    {
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX * _host.Prefs.DockSize;
        double half = (_shape.Wide / 2 + 14) * scale, middle = SystemParameters.PrimaryScreenWidth * VisualTreeHelper.GetDpi(this).DpiScaleX / 2, top = SystemParameters.PrimaryScreenHeight * VisualTreeHelper.GetDpi(this).DpiScaleY - High * scale;
        var w = _host.Watch.Area;
        return w.Bottom > top + 2 && w.Right > middle - half && w.Left < middle + half;
    }

    private void Slide(bool away)
    {
        if (away == _away) return;
        _away = away;
        Motion.Animate(_slide, TranslateTransform.YProperty, away ? High + 14 : 0, away ? 220 : 320, away ? Motion.Out : Motion.Spring);
        if (!away) { Native.SetWindowPos(new System.Windows.Interop.WindowInteropHelper(this).Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13); _shown = ""; Fill(); }
    }

    // ---- News from outside

    private IntPtr _front;
    private void OnTick()
    {
        Taskbar.Keep();
        if (Visibility != Visibility.Visible) return;
        Decide();
        if (_away) return;
        // Every second, and at once when another window comes to the front.
        var front = Native.GetForegroundWindow();
        if (front != _front || _beat % 2 == 0) { _front = front; Fill(); }
        var now = DateTime.Now;
        var time = Look.Time(now, _host.Prefs.DockSeconds);
        if (_time.Text != time) { _time.Text = time; _date.Text = now.ToString("d"); }
        if (_beat++ % 4 == 0) Levels();
        if (_beat % 20 == 1) Net();
    }

    private void Levels() => _volume.Text = Sound.IsMuted ? "\uE74F" : Sound.Level switch { 0 => "\uE992", < .34 => "\uE993", < .67 => "\uE994", _ => "\uE995" };

    private async void Net() => _net.Text = await Task.Run(() =>
    {
        try
        {
            var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.GetIPProperties().GatewayAddresses.Count > 0).ToList();
            return up.Count == 0 ? "\uF384" : up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) && up.All(n => n.NetworkInterfaceType != NetworkInterfaceType.Ethernet) ? "\uE701" : "\uE839";
        }
        catch (NetworkInformationException) { return "\uE839"; }
    });

    private void OnMedia()
    {
        var m = _host.Media;
        _song.Visibility = m.HasSong && _host.Prefs.DockMedia ? Visibility.Visible : Visibility.Collapsed;
        _cover.Source = m.Art; _play.Text = m.IsPlaying ? "\uF8AE" : "\uF5B0";
        Look.Tip((FrameworkElement)_cover.Parent, m.Artist.Length > 0 ? $"{m.Title}, {m.Artist}" : m.Title);
    }

    internal UIElement Picture => _all;
}

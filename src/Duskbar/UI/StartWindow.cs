// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Duskbar.UI;
using Microsoft.Win32;

namespace Duskbar.Notch;

/// <summary>Start in the notch's own look: search, pinned apps, every app, settings and power. Kept ready, so it opens at once.</summary>
internal sealed class StartWindow : Window
{
    private const double Wide = 660, High = 640;
    private readonly Host _host;
    private readonly TextBox _box;
    private readonly StackPanel _list = new() { Margin = new(0, 0, 0, 12) };
    private readonly ScrollViewer _scroll;
    private readonly StackPanel _power = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly Border _card;
    private readonly TranslateTransform _slide = new();
    private readonly List<(Button Row, Action Act)> _found = [];
    private static List<(string Name, string Id)> _apps = [];
    private static DateTime _read;
    private int _picked;
    private DateTime _shut;

    public bool IsOpen { get; private set; }

    public StartWindow(Host host)
    {
        _host = host;
        Title = "Duskbar Start"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; FontFamily = Look.Font;
        var size = host.Prefs.StartSize;
        Width = Wide * size; Height = Math.Min(High * size, SystemParameters.PrimaryScreenHeight - 110);
        _box = Look.Field("Search apps, settings and files", _ => Go(), _ => Fill()); _box.Height = 42; _box.FontSize = 14; _box.Margin = new(0, 0, 0, 14);
        _scroll = new() { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, PanningMode = PanningMode.VerticalOnly };
        var foot = new DockPanel { Margin = new(0, 12, 0, 0), LastChildFill = false, Height = 38 };
        var me = Me(); DockPanel.SetDock(me, Dock.Left); DockPanel.SetDock(_power, Dock.Right);
        foot.Children.Add(me); foot.Children.Add(_power);
        var all = new DockPanel();
        DockPanel.SetDock(_box, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom);
        all.Children.Add(_box); all.Children.Add(foot); all.Children.Add(_scroll);
        _card = new() { Background = Look.Back, BorderBrush = Look.Edge, BorderThickness = new(1), CornerRadius = new(22), Padding = new(22, 20, 22, 14), Child = all, RenderTransform = _slide, LayoutTransform = new ScaleTransform(size, size) };
        Content = _card;
        Deactivated += (_, _) => Shut();
        PreviewKeyDown += OnKey;
        Power(false);
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Native.Mark(this, Native.ToolWindow); }

    /// <summary>Reads the apps and their icons before they are needed.</summary>
    public async void Warm()
    {
        new WindowInteropHelper(this).EnsureHandle();
        if ((DateTime.UtcNow - _read).TotalSeconds < 60) return;
        _read = DateTime.UtcNow;
        var fresh = await Sta(() =>
        {
            var apps = OpenApps.All().Where(a => !a.Name.Has("uninstall")).ToList();
            foreach (var a in apps) ShellImage.Get(Place(a.Id), 64);
            return apps;
        });
        if (_apps.Count == fresh.Count && _apps.SequenceEqual(fresh)) return;
        _apps = fresh;
        if (!_host.Prefs.StartPinsRead && fresh.Count > 0) { _host.Prefs.StartPins = FirstPins(fresh); _host.Prefs.StartPinsRead = true; _host.Save(); }
        Fill();
    }

    /// <summary>Everyday apps this PC really has, as a starting point.</summary>
    internal static List<string> FirstPins(IEnumerable<(string Name, string Id)> apps)
    {
        string[] usual = ["Settings", "File Explorer", "Brave", "Google Chrome", "Firefox", "Discord", "Steam", "Epic Games Launcher", "Spotify", "Apple Music", "JetBrains Rider", "Visual Studio 20", "Claude", "Blender", "Terminal", "Snipping Tool", "Calculator", "Notepad"];
        return [.. usual.Select(u => apps.FirstOrDefault(a => a.Name.StartsWith(u, StringComparison.OrdinalIgnoreCase)).Id).Where(id => id is not null).Distinct().Take(14)];
    }

    private static Task<T> Sta<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>();
        var t = new Thread(() => { try { done.SetResult(work()); } catch (Exception e) { done.SetException(e); } }) { IsBackground = true, Priority = ThreadPriority.BelowNormal };
        t.SetApartmentState(ApartmentState.STA); t.Start();
        return done.Task;
    }

    public void Toggle()
    {
        // A click on the dock first takes the focus away, which already closed it.
        if (IsOpen) { Shut(); return; }
        if ((DateTime.UtcNow - _shut).TotalMilliseconds < 200) return;
        IsOpen = true;
        _box.Text = ""; Power(false); Fill(); _scroll.ScrollToTop();
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = SystemParameters.PrimaryScreenHeight - Height - (_host.Prefs.Dock ? 74 * _host.Prefs.DockSize : SystemParameters.PrimaryScreenHeight - SystemParameters.WorkArea.Bottom + 12);
        _slide.BeginAnimation(TranslateTransform.YProperty, null); _slide.Y = 14;
        Show();
        Motion.Animate(_slide, TranslateTransform.YProperty, 0, 200, Motion.Out);
        Activate(); WinKey.Front(new WindowInteropHelper(this).Handle);
        _box.Focus(); Keyboard.Focus(_box);
        _host.DockDecide();
        Warm();
    }

    public void Shut()
    {
        if (!IsOpen) return;
        IsOpen = false; _shut = DateTime.UtcNow;
        Hide(); _host.DockDecide();
    }

    // ---- What it shows

    private static string Place(string id) => "shell:AppsFolder\\" + id;

    private void Open(string id)
    {
        Shut();
        if (id.Has("immersivecontrolpanel") && _host.Prefs.WinSettings) _host.OpenSettings("System"); else OpenApps.Launch(Place(id));
    }

    private void Fill()
    {
        _list.Children.Clear(); _found.Clear(); _picked = 0;
        var text = _box.Text.Trim();
        if (text.Length > 0) { Results(text); return; }
        var pins = _host.Prefs.StartPins.Select(id => _apps.FirstOrDefault(a => a.Id == id)).Where(a => a.Id is not null).ToList();
        if (pins.Count > 0)
        {
            Head("Pinned");
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Margin = new(0, 0, 0, 10) };
            foreach (var a in pins)
            {
                var label = Look.Say(a.Name, 12); label.HorizontalAlignment = HorizontalAlignment.Center; label.MaxWidth = 78; label.Margin = new(0, 7, 0, 0);
                var b = Look.Press(new StackPanel { Children = { Picture(a.Id, 38), label } }, a.Name, () => Open(a.Id), null, Look.Card, 14, a.Name); b.Height = 88; b.ContextMenu = Menu(a);
                grid.Children.Add(b);
            }
            _list.Children.Add(grid);
        }
        if (!_host.Prefs.StartAll) return;
        Head("All apps");
        var all = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var a in _apps)
        {
            var b = Line(Picture(a.Id, 24), a.Name, null, () => Open(a.Id)); b.ContextMenu = Menu(a);
            all.Children.Add(b);
        }
        _list.Children.Add(all);
    }

    private void Results(string text)
    {
        var apps = _apps.Where(a => a.Name.Has(text)).OrderBy(a => a.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : a.Name.Has(" " + text) ? 1 : 2).ThenBy(a => a.Name.Length).Take(7).ToList();
        var pages = WinPages.Find(text).Take(apps.Count > 4 ? 3 : 5).ToList();
        if (Sum.Of(text) is { } sum)
        {
            var answer = Math.Round(sum, 10).ToString("#,0.##########"); void Act() { _host.Clips.Copy(new(ClipKind.Text, answer)); Shut(); }
            Head("Sum"); Found(Line(Look.Icon("\uE8EF", 17), answer, "Enter copies it", Act, 46), Act);
        }
        if (apps.Count > 0) { Head("Apps"); foreach (var a in apps) Found(Line(Picture(a.Id, 28), a.Name, null, () => Open(a.Id), 46), () => Open(a.Id), Menu(a)); }
        if (pages.Count > 0) { Head("Settings"); foreach (var p in pages) { void Act() { Shut(); WinPages.Open(p); } Found(Line(Look.Icon("\uE713", 17), p.Name, p.Group, Act, 46), Act); } }
        Head("Files");
        var path = Environment.ExpandEnvironmentVariables(text.Trim('"'));
        if (path.Length > 2 && Path.IsPathRooted(path) && path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && (Directory.Exists(path) || File.Exists(path))) { void Act() { Shut(); OpenApps.Launch(path); } Found(Line(Look.Icon("\uE8B7", 17), "Open " + path, null, Act, 46), Act); }
        void Files() { Shut(); OpenApps.Launch("search-ms:query=" + Uri.EscapeDataString(text) + "&"); }
        Found(Line(Look.Icon("\uE721", 16), $"Search files for “{text}”", null, Files, 46), Files);
        void Web() { Shut(); OpenApps.Launch("https://www.google.com/search?q=" + Uri.EscapeDataString(text)); }
        Found(Line(Look.Icon("\uE774", 16), $"Search the web for “{text}”", "Opens Google in your browser", Web, 46), Web);
        Pick(0);
    }

    private void Found(Button row, Action act, ContextMenu? menu = null) { row.ContextMenu = menu; _found.Add((row, act)); _list.Children.Add(row); }

    private void Pick(int index)
    {
        if (_found.Count == 0) return;
        if (_picked < _found.Count) _found[_picked].Row.Background = Look.Clear;
        _picked = (index + _found.Count) % _found.Count;
        _found[_picked].Row.Background = Look.Card; _found[_picked].Row.BringIntoView();
    }

    private void Go() { if (_picked < _found.Count) _found[_picked].Act(); }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; if (_box.Text.Length > 0) _box.Text = ""; else Shut(); }
        else if (e.Key == Key.Down && _found.Count > 0) { e.Handled = true; Pick(_picked + 1); }
        else if (e.Key == Key.Up && _found.Count > 0) { e.Handled = true; Pick(_picked - 1); }
    }

    private ContextMenu Menu((string Name, string Id) app)
    {
        var menu = new ContextMenu(); DockWindow.Style_(menu);
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint; menu.VerticalOffset = 0;
        var pins = _host.Prefs.StartPins;
        DockWindow.Item(menu, "Open", () => Open(app.Id));
        if (OpenApps.FileOf(app.Id) is { } file)
        {
            DockWindow.Item(menu, "Run as administrator", () => { Shut(); OpenApps.Launch(file, null, "runas"); });
            DockWindow.Item(menu, "Open file location", () => { Shut(); OpenApps.Reveal(file); });
        }
        DockWindow.Item(menu, "Uninstall", () => { Shut(); OpenApps.Launch("ms-settings:appsfeatures"); });
        if (pins.Contains(app.Id)) DockWindow.Item(menu, "Unpin", () => { pins.Remove(app.Id); _host.Save(); Fill(); });
        else DockWindow.Item(menu, "Pin", () => { pins.Add(app.Id); _host.Save(); Fill(); });
        return menu;
    }

    // ---- Parts

    private void Head(string text) { var t = Look.Say(text, 13, Look.Dim, true); t.Margin = new(8, 8, 0, 8); _list.Children.Add(t); }

    private static Image Picture(string id, double size)
    {
        var i = new Image { Source = ShellImage.Get(Place(id), 64), Width = size, Height = size };
        RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
        return i;
    }

    private static Button Line(FrameworkElement icon, string name, string? note, Action click, double height = 42)
    {
        var row = new DockPanel { Children = { new Border { Width = 34, Margin = new(0, 0, 8, 0), Child = icon } } };
        if (note is not null) { var n = Look.Say(note, 12.5, Look.Dim); n.Margin = new(12, 0, 0, 0); DockPanel.SetDock(n, Dock.Right); row.Children.Add(n); }
        row.Children.Add(Look.Say(name, 13.5));
        var b = Look.Press(row, name, click, null, Look.Card, 12);
        b.Height = height; b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new(8, 0, 12, 0);
        return b;
    }

    private Button Me()
    {
        var name = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI", "LastLoggedOnDisplayName", null) as string;
        if (Shots.On) name = "Your name";
        if (string.IsNullOrWhiteSpace(name)) name = Environment.UserName;
        var face = new Border { Width = 30, Height = 30, CornerRadius = new(15), Background = Look.Card, Margin = new(0, 0, 11, 0), Child = Look.Icon("\uE77B", 14) };
        try
        {
            using var id = System.Security.Principal.WindowsIdentity.GetCurrent();
            if (!Shots.On && Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + id.User, "Image96", null) is string file && File.Exists(file))
            {
                var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.UriSource = new(file); image.EndInit(); image.Freeze();
                face.Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill }; face.Child = null;
            }
        }
        catch (Exception e) when (e is IOException or NotSupportedException or UnauthorizedAccessException or System.Security.SecurityException) { }
        var b = Look.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { face, Look.Say(name!, 13.5) } }, name!, () => { Shut(); OpenApps.Launch("ms-settings:yourinfo"); }, null, Look.Card, 19, "Your account");
        b.Height = 38; b.Padding = new(4, 0, 14, 0);
        return b;
    }

    private void Power(bool open)
    {
        _power.Children.Clear();
        if (!open)
        {
            if (_host.ShowsGlide) _power.Children.Add(Look.Sized(Look.Press(new Image { Source = ShellImage.Get(_host.Glide!, 48), Width = 22, Height = 22 }, "Open Glide", () => { Shut(); _host.OpenGlide(); }, Look.Clear, Look.CardHover, 14, "Open Glide"), 38, 38));
            _power.Children.Add(Look.IconButton("\uE713", "Settings", () => { Shut(); _host.OpenSettings("System"); }, 16, 38));
            _power.Children.Add(Look.IconButton("\uE7E8", "Power", () => Power(true), 16, 38));
            return;
        }
        foreach (var (name, act) in new (string, Action)[]
        {
            ("Lock", () => Native.LockWorkStation()), ("Sleep", () => Native.SetSuspendState(false, false, false)), ("Sign out", () => Shutdown("/l")), ("Restart", () => Shutdown("/r /t 0")), ("Shut down", () => Shutdown("/s /t 0")),
        }) { var b = Look.Pill(name, () => { Shut(); act(); }); b.Margin = new(6, 0, 0, 0); _power.Children.Add(b); }
        _power.Children.Add(Look.IconButton("\uE711", "Back", () => Power(false), 12, 32));
    }

    private static void Shutdown(string how) => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "shutdown.exe"), how) { UseShellExecute = false, CreateNoWindow = true })?.Dispose();

    internal UIElement Picture_ => _card;
    internal void Type(string text) { _box.Text = text; }
}

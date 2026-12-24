// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Duskbar.Core;
using Duskbar.UI;
using Microsoft.Win32;

namespace Duskbar.Notch;

/// <summary>Everything that can be changed. Each change shows at once on the real notch and dock.</summary>
internal sealed partial class SettingsWindow : Window
{
    private readonly Host _host;
    private readonly ContentControl _page = new() { Focusable = false };
    private readonly StackPanel _nav = new() { Margin = new(10, 0, 10, 10) };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly Dictionary<string, (string Glyph, Func<UIElement> Build)> _pages;
    private readonly WindowsRegistry _registry = new();
    private string _now = "";
    private Action? _refresh;

    private Prefs P => _host.Prefs;

    public SettingsWindow(Host host)
    {
        _host = host;
        Resources = Style_();
        Title = "Duskbar Settings"; Width = 820; Height = 620; MinWidth = 700; MinHeight = 480; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = (Brush)Resources["Window"]; Foreground = (Brush)Resources["Text"]; FontFamily = Look.Font; FontSize = 13.5; UseLayoutRounding = true;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/duskbar.ico"));
        WindowChrome.SetWindowChrome(this, new() { CaptionHeight = 44, ResizeBorderThickness = new(6), GlassFrameThickness = new(0, 0, 0, 1), CornerRadius = new(0), UseAeroCaptionButtons = false });
        _pages = new()
        {
            ["System"] = ("\uE7F4", System_), ["Devices"] = ("\uE772", Devices), ["Network"] = ("\uE839", Network), ["Look"] = ("\uE790", Looks), ["Apps"] = ("\uECAA", Apps), ["Optimize"] = ("\uE945", Optimize), ["Everything else"] = ("\uE712", Everything),
            ["Notch"] = ("\uE7F8", Notch), ["Tabs"] = ("\uF0E2", Tabs), ["Dock"] = ("\uE90E", Dock_), ["Start"] = ("\uE71D", Start_), ["Clock"] = ("\uE823", Clock_), ["Live help"] = ("\uE7C9", Guide_), ["Extras"] = ("\uE734", Extras), ["General"] = ("\uE713", General),
        };
        _timer.Tick += (_, _) => _refresh?.Invoke();
        Closed += (_, _) => _timer.Stop();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var root = new Grid();
        root.ColumnDefinitions.Add(new() { Width = new(182) }); root.ColumnDefinitions.Add(new());
        var side = new Border { Background = Look.Of(Look.Now.Side), Child = new DockPanel { Children = { Top_(Title_("Settings")), new ScrollViewer { Content = _nav, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false } } } };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 6, 8, 0) };
        foreach (var (glyph, name, act) in new (string, string, Action)[] { ("\uE921", "Minimize", () => WindowState = WindowState.Minimized), ("\uE8BB", "Close", Close) })
        {
            var b = new Button { Content = glyph, Style = (Style)Resources["TitleButton"] }; AutomationProperties.SetName(b, name); b.Click += (_, _) => act(); buttons.Children.Add(b);
        }
        Grid.SetColumn(_page, 1); Grid.SetColumn(buttons, 1);
        root.Children.Add(side); root.Children.Add(_page); root.Children.Add(buttons);
        Content = root;
        Go("System");
    }

    private static T Top_<T>(T e) where T : UIElement { DockPanel.SetDock(e, Dock.Top); return e; }
    private static TextBlock Title_(string text) => new() { Text = text, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new(24, 13, 0, 14), Foreground = Look.Text };

    /// <summary>Duskbar's own styles with the notch's colours, so both programs feel like one.</summary>
    private static ResourceDictionary Style_()
    {
        using var file = new StreamReader(typeof(SettingsWindow).Assembly.GetManifestResourceStream("Styles.xaml"));
        var text = file.ReadToEnd().Replace("clr-namespace:Duskbar.UI", "clr-namespace:Duskbar.UI;assembly=" + typeof(SettingsWindow).Assembly.GetName().Name);
        string accent = ((SolidColorBrush)Look.Accent).Color.ToString(), on = ((SolidColorBrush)Look.OnAccent).Color.ToString();
        text = text.Replace("#F2F1EE", accent).Replace("#101010", on);
        // The styles are written in Black's colours. A placeholder keeps one swap from catching another's result.
        string[] Shades(Look.Theme t) => [t.Window, t.Group, t.Hover, t.Line, t.Thumb, t.Track, t.Sheet];
        string[] from = Shades(Look.Themes[0]), to = Shades(Look.Now);
        for (var i = 0; i < from.Length; i++) text = text.Replace(from[i], "{~" + i + "}");
        for (var i = 0; i < from.Length; i++) text = text.Replace("{~" + i + "}", to[i]);
        return (ResourceDictionary)XamlReader.Parse(text);
    }

    public void Go(string page)
    {
        if (!_pages.ContainsKey(page)) return;
        _now = page; _refresh = null; _timer.Stop();
        _nav.Children.Clear();
        foreach (var pair in _pages)
        {
            var on = pair.Key == page;
            if (pair.Key is "System" or "Notch") _nav.Children.Add(new TextBlock { Text = pair.Key == "Notch" ? "Notch and dock" : "Windows", FontSize = 12.5, Foreground = Look.Dim, Margin = new(13, pair.Key == "Notch" ? 12 : 0, 0, 7) });
            var icon = Look.Icon(pair.Value.Glyph, 14, on ? Look.OnAccent : Look.Dim); icon.Margin = new(0, 1, 12, 0);
            var b = Look.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, Look.Say(pair.Key, 13, on ? Look.OnAccent : Look.Text) } }, pair.Key, () => Go(pair.Key), on ? Look.Accent : Look.Clear, on ? null : (Brush)Resources["Group"], 11);
            b.Height = 32; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new(13, 0, 0, 0); b.Margin = new(0, 0, 0, 2); b.Focusable = true;
            _nav.Children.Add(b);
        }
        _page.Content = new ScrollViewer { Style = (Style)Resources["Page"], Content = _pages[page].Build(), Margin = new(0, 44, 0, 0) };
        if (_refresh is not null) { _refresh(); _timer.Start(); }
    }

    /// <summary>The colours changed, so this window is made again too.</summary>
    private void Reopen() { _host.Apply(); var page = _now; double l = Left, t = Top; Close(); _host.OpenSettings(page); if (Application.Current.Windows.OfType<SettingsWindow>().FirstOrDefault(w => w != this) is { } w) (w.Left, w.Top) = (l, t); }

    // ---- Pages

    private UIElement Notch() => Column(
        Head("Shape and size"),
        Group(
            On("Show the notch", null, nameof(Prefs.Notch), Part.Notch),
            Line("Shape", "A notch hangs from the edge. An island floats under it.", Pick(["Notch", "Island"], nameof(Prefs.Shape), Part.Notch)),
            Line("Place", null, Pick(["Left", "Centre", "Right"], nameof(Prefs.Place), Part.Notch)),
            Slide("Size when open", nameof(Prefs.OpenSize), Percent, Part.Notch),
            Slide("Size at rest", nameof(Prefs.RestSize), Percent, Part.Notch),
            Slide("Width at rest", nameof(Prefs.RestWidth), Percent, Part.Notch),
            Slide("Round corners", nameof(Prefs.Corners), Percent, Part.Notch | Part.Dock),
            Slide("Solidness", nameof(Prefs.Opacity), Percent, Part.Notch | Part.Dock),
            On("Thin outline", "Around the notch and the dock.", nameof(Prefs.Outline), Part.Notch | Part.Dock)),
        Head("While it rests"),
        Group(
            Line("In the middle", null, Pick(["Clock", "Song", "Nothing"], nameof(Prefs.Middle), Part.Notch)),
            On("Album cover", null, nameof(Prefs.RestCover), Part.Notch),
            On("Music bars", null, nameof(Prefs.RestBars), Part.Notch),
            On("Bars move with the music", "Off saves a little processor time.", nameof(Prefs.Bars), Part.Notch),
            On("Only show it while music plays", null, nameof(Prefs.OnlyMusic), Part.Notch),
            Line("When a window is maximized", "Line keeps a thin strip you can still open.", Pick(["Line", "Stay", "Hide"], nameof(Prefs.Maximized), Part.Notch)),
            On("Show the song when it changes", null, nameof(Prefs.Announce), Part.Notch),
            Slide("Show it for", nameof(Prefs.PeekSeconds), v => $"{v:0.#} s", Part.Notch)),
        Head("Opening"),
        Group(
            Line("Open it by", null, Pick(["Hover", "Click"], nameof(Prefs.OpenOn), Part.Notch)),
            Slide("Wait before opening", nameof(Prefs.OpenDelay), Ms, Part.Notch),
            Slide("Wait before closing", nameof(Prefs.CloseDelay), Ms, Part.Notch),
            Line("Animation", null, Pick(["Calm", "Normal", "Quick"], nameof(Prefs.Speed), Part.Notch)),
            On("Always open on music", "Off opens the tab you used last.", nameof(Prefs.StartOnMusic), Part.Notch)),
        Head("Mouse"),
        Group(
            On("Scroll on the notch for volume", null, nameof(Prefs.WheelVolume), Part.Notch),
            On("Middle-click to play or pause", null, nameof(Prefs.MiddlePlay), Part.Notch)),
        Head("Music tab"),
        Group(
            On("Background in the cover's colours", null, nameof(Prefs.ArtColors), Part.Notch),
            On("The colours drift while music plays", null, nameof(Prefs.ArtMoves), Part.Notch),
            Slide("Colour strength", nameof(Prefs.ArtStrength), Percent, Part.Notch),
            On("Wavy progress line", null, nameof(Prefs.MusicWave), Part.Notch),
            On("Volume slider", null, nameof(Prefs.MusicVolume), Part.Notch),
            On("Lyrics", "Sends the song's name and artist to lrclib.net.", nameof(Prefs.Lyrics), Part.Notch),
            On("Badge on the cover", null, nameof(Prefs.MusicBadge), Part.Notch)),
        Note("In fullscreen games and videos the notch and the dock hide completely."));

    private UIElement Tabs()
    {
        var tabs = Tab.Sorted(P.TabOrder);
        void Swap(int from, int to) { var ids = tabs.Select(t => t.Id).ToList(); (ids[from], ids[to]) = (ids[to], ids[from]); P.TabOrder = ids; _host.Apply(Part.Notch); Go("Tabs"); }
        return Column(
            Head("Tabs in the notch"),
            Group([.. tabs.Select((t, i) =>
            {
                var show = Switch(!P.HiddenTabs.Contains(t.Id), v => { P.HiddenTabs.Remove(t.Id); if (!v) P.HiddenTabs.Add(t.Id); _host.Apply(Part.Notch); });
                AutomationProperties.SetName(show, t.Name);
                var up = Look.IconButton("\uE70E", $"Move {t.Name} earlier", () => Swap(i, i - 1), 11, 30); up.Visibility = i > 0 ? Visibility.Visible : Visibility.Hidden;
                var down = Look.IconButton("\uE70D", $"Move {t.Name} later", () => Swap(i, i + 1), 11, 30); down.Visibility = i < tabs.Count - 1 ? Visibility.Visible : Visibility.Hidden; down.Margin = new(0, 0, 12, 0);
                return Line(t.Name, null, new StackPanel { Orientation = Orientation.Horizontal, Children = { up, down, show } });
            })]),
            Head("Clipboard"),
            Group(
                Line("Remember what I copy", $"The last {Clips.Most} things, in memory only. They are gone when the PC restarts.", Switch(P.Clipboard, v => { P.Clipboard = v; if (!v) _host.Clips.Clear(); _host.Apply(Part.Notch); })),
                Line("Forget everything copied", null, Button_("Clear", () => _host.Clips.Clear()))));
    }

    private UIElement Dock_() => Column(
        Head("Dock"),
        Group(
            On("Use the dock instead of Windows' taskbar", "Turn it off and the normal taskbar comes back.", nameof(Prefs.Dock), Part.Dock),
            On("Float above the edge", null, nameof(Prefs.DockFloat), Part.Dock),
            Slide("Size", nameof(Prefs.DockSize), Percent, Part.Dock),
            Slide("Icon size", nameof(Prefs.DockIcon), v => $"{v:0}", Part.Dock),
            Slide("Space between icons", nameof(Prefs.DockGap), v => $"{v:0}", Part.Dock),
            Line("Hide it", "Smart hides it only while a window needs the space.", Pick(["Smart", "Always", "Never"], nameof(Prefs.DockHide), Part.Dock)),
            Slide("Wait before hiding", nameof(Prefs.DockDelay), Ms, Part.Dock)),
        Head("What it shows"),
        Group(
            On("Dots under open apps", null, nameof(Prefs.DockDots), Part.Dock),
            On("Song", null, nameof(Prefs.DockMedia), Part.Dock),
            On("Hidden icons", null, nameof(Prefs.DockHidden), Part.Dock),
            On("Network", null, nameof(Prefs.DockNet), Part.Dock),
            On("Volume", null, nameof(Prefs.DockVolume), Part.Dock),
            On("Time", null, nameof(Prefs.DockClock), Part.Dock),
            On("Seconds", null, nameof(Prefs.DockSeconds), Part.Dock),
            On("Date", null, nameof(Prefs.DockDate), Part.Dock),
            On("Notifications", null, nameof(Prefs.DockBell), Part.Dock)),
        Head("Apps on the dock"),
        Group([.. P.Pins.Select(OpenApps.ReadPin).OfType<Pin>().Select(p => Line(p.Name, null, Button_("Take off", () => { P.Pins.Remove(p.Path); _host.Apply(Part.Dock); Go("Dock"); }))),
            Line("Add an app", "Or right-click an open app on the dock.", Button_("Choose", () =>
            {
                var d = new OpenFileDialog { Filter = "Apps|*.exe;*.lnk", DereferenceLinks = false, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms) };
                if (d.ShowDialog(this) == true && !P.Pins.Contains(d.FileName)) { P.Pins.Add(d.FileName); _host.Apply(Part.Dock); Go("Dock"); }
            }))]));

    private UIElement Start_() => Column(
        Head("Start menu"),
        Group(
            On("Black Start menu", "Opens with the Windows key, Win+S and the Start button.", nameof(Prefs.Start), Part.Start),
            Slide("Size", nameof(Prefs.StartSize), Percent, Part.Start),
            On("List every app", "Off shows only pinned apps until you search.", nameof(Prefs.StartAll), Part.Start)),
        Head("Settings"),
        Group(On("Win+I opens these settings", "Off opens Windows' own Settings.", nameof(Prefs.WinSettings), Part.Start)),
        Note("Right-click an app in Start to pin or unpin it. In fullscreen games the Windows key works as usual."));

    private UIElement Clock_() => Column(
        Head("Clock on the desktop"),
        Group(
            On("Show it", "Always behind your windows.", nameof(Prefs.DesktopClock), Part.Clock),
            On("Day", null, nameof(Prefs.ClockDay), Part.Clock),
            On("Date", null, nameof(Prefs.ClockDate), Part.Clock),
            On("Time", null, nameof(Prefs.ClockTime), Part.Clock),
            Slide("Size", nameof(Prefs.ClockSize), Percent, Part.Clock),
            Slide("Solidness", nameof(Prefs.ClockOpacity), Percent, Part.Clock),
            Line("Place", null, Pick(["Top", "Middle", "Bottom"], nameof(Prefs.ClockPlace), Part.Clock)),
            Line("Font", null, Pick(["Bahnschrift", "Segoe UI", "Georgia", "Consolas"], nameof(Prefs.ClockFont), Part.Clock, 92)),
            On("Always white", "Off uses the accent colour.", nameof(Prefs.ClockWhite), Part.Clock)),
        Head("Every clock"),
        Group(Line("Hours", null, Pick(["Windows", "12", "24"], nameof(Prefs.Hours), Part.Notch | Part.Dock | Part.Clock))));

    private static readonly (string City, string Zone)[] Cities =
        [("London", "GMT Standard Time"), ("Paris", "Romance Standard Time"), ("Johannesburg", "South Africa Standard Time"), ("Dubai", "Arabian Standard Time"), ("Mumbai", "India Standard Time"), ("Singapore", "Singapore Standard Time"), ("Tokyo", "Tokyo Standard Time"), ("Sydney", "AUS Eastern Standard Time"), ("New York", "Eastern Standard Time"), ("Chicago", "Central Standard Time"), ("Los Angeles", "Pacific Standard Time"), ("São Paulo", "E. South America Standard Time")];

    private UIElement Extras()
    {
        var town = new TextBox { Style = (Style)Resources["Field"], Width = 170, Text = P.WeatherPlace, MaxLength = 60 };
        town.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; P.WeatherPlace = town.Text.Trim(); _host.Apply(Part.Notch); } };
        town.LostKeyboardFocus += (_, _) => { if (P.WeatherPlace == town.Text.Trim()) return; P.WeatherPlace = town.Text.Trim(); _host.Apply(Part.Notch); };
        Button city = null!;
        city = Button_(P.WorldName.Length > 0 ? P.WorldName : "Off", () =>
        {
            var menu = new ContextMenu { PlacementTarget = city }; DockWindow.Style_(menu); menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.VerticalOffset = 4;
            void Pick(string name, string zone) { (P.WorldName, P.WorldClock) = (name, zone); _host.Apply(Part.Notch); Go("Extras"); }
            DockWindow.Item(menu, "Off", () => Pick("", ""));
            foreach (var (name, zone) in Cities) DockWindow.Item(menu, name, () => Pick(name, zone));
            menu.IsOpen = true;
        });
        UIElement glide = _host.Glide is null ? new Border() : new StackPanel { Children = { Head("Glide"), Group(Line("A button for Glide", "In the notch and in Start.", Switch(P.Glide, v => { P.Glide = v; _host.Apply(Part.Notch | Part.Start); }))) } };
        return Column(
            Head("Widgets tab"),
            Group(
                Line("Weather for", "Type a town and press Enter. Empty is off. Sends the town to open-meteo.com.", town),
                Line("Degrees", null, Pick(["Celsius", "Fahrenheit"], nameof(Prefs.Degrees), Part.Notch, 92)),
                Line("Second clock", null, city)),
            Head("Games"),
            Group(
                Line("Slim strip over fullscreen games", "Processor, NVIDIA card and memory. For borderless games.", Switch(P.GameStrip, v => { P.GameStrip = v; _host.Save(); _host.Strip(); })),
                Line("Place", null, Pick(["Left", "Centre", "Right"], nameof(Prefs.GamePlace), 0))),
            glide,
            Head("Microphone"),
            Group(Line("Ctrl+Alt+M mutes the microphone everywhere", "Off by default: some code editors use the same keys.", Switch(P.MicKey, v => { P.MicKey = v; _host.Save(); _host.HearKeys(); if (_host.MicKeyTaken) Go("Extras"); }))),
            Note(_host.MicKeyTaken ? "Another program already uses Ctrl+Alt+M, so it can't be used here." : ""));
    }

    /// <summary>Every setting in one file, for another PC or for later.</summary>
    private void Export()
    {
        var d = new SaveFileDialog { Filter = "Settings|*.json", FileName = "Duskbar settings.json" };
        if (d.ShowDialog(this) != true) return;
        try { File.WriteAllText(d.FileName, P.Write()); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MessageBox.Show(this, "The file couldn't be saved there. Try another folder.", Title); }
    }

    private void Import()
    {
        var d = new OpenFileDialog { Filter = "Settings|*.json" };
        if (d.ShowDialog(this) != true) return;
        try
        {
            var text = File.ReadAllText(d.FileName);
            if (Duskbar.Core.Json.Parse(text) is not Dictionary<string, object?> map || !map.ContainsKey(nameof(Prefs.OpenSize))) throw new FormatException();
            var from = Prefs.Read(text); (from.WindowsBefore, from.PinsSeen) = (P.WindowsBefore, P.PinsSeen); // these belong to this PC
            foreach (var p in typeof(Prefs).GetProperties().Where(p => p.CanWrite && !p.GetGetMethod().IsStatic)) p.SetValue(P, p.GetValue(from));
            Reopen();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { MessageBox.Show(this, "That file doesn't hold these settings.", Title); }
    }

    private static string Percent(double v) => $"{v * 100:0}%";
    private static string Ms(double v) => $"{v / 1000:0.0#} s";

    // Rows tied straight to a setting by its name.
    private T Get<T>(string name) => (T)typeof(Prefs).GetProperty(name).GetValue(P);
    private void Set(string name, object value) => typeof(Prefs).GetProperty(name).SetValue(P, value);
    private Row On(string title, string? note, string name, Part part) => Line(title, note, Switch(Get<bool>(name), v => { Set(name, v); _host.Apply(part); }));
    private Segmented Pick(string[] names, string name, Part part, double each = 76) => Choice(names, Get<string>(name), v => { Set(name, v); _host.Apply(part); }, each);

    private Row Slide(string title, string name, Func<double, string> say, Part part)
    {
        var (_, low, high) = Prefs.Ranges.First(r => r.Name == name);
        var now = Look.Say(say(Get<double>(name)), 12.5, Look.Dim); now.Width = 52; now.TextAlignment = TextAlignment.Right;
        var level = new Level { Width = 170, Height = 28, Thick = 6, Wheel = false, Value = (Get<double>(name) - low) / (high - low) };
        level.Moved = v => { var value = Math.Round(low + v * (high - low), 2); Set(name, value); now.Text = say(value); _host.ApplySoon(part); };
        AutomationProperties.SetName(level, title);
        return Line(title, null, new StackPanel { Orientation = Orientation.Horizontal, Children = { level, now } });
    }

    private static readonly (string Name, string Color)[] Accents = [("White", "#F2F1EE"), ("Amber", "#FFC83D"), ("Rose", "#E5314B"), ("Green", "#5FD38D"), ("Blue", "#5AB0FF"), ("Violet", "#B69CFF")];

    private UIElement Looks()
    {
        var dots = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (name, color) in Accents)
        {
            var on = P.Accent.Equals(color, StringComparison.OrdinalIgnoreCase);
            var dot = new Border { Width = 26, Height = 26, CornerRadius = new(13), Background = Look.Of(color), BorderThickness = new(3), BorderBrush = (Brush)Resources["Group"] };
            var ring = new Border { Width = 32, Height = 32, CornerRadius = new(16), BorderThickness = new(2), BorderBrush = on ? Look.Of(color) : Look.Clear, Child = dot };
            var b = Look.Press(ring, name + (on ? ", chosen" : ""), () => { P.Accent = color; Reopen(); }, radius: 16, tip: name); b.Margin = new(3, 0, 0, 0); b.Focusable = true;
            dots.Children.Add(b);
        }
        var hex = new TextBox { Style = (Style)Resources["Field"], Width = 110, Text = P.Accent, MaxLength = 7 };
        hex.KeyDown += (_, e) => { if (e.Key == Key.Enter && System.Text.RegularExpressions.Regex.IsMatch(hex.Text.Trim(), "^#?[0-9A-Fa-f]{6}$")) { e.Handled = true; P.Accent = "#" + hex.Text.Trim().TrimStart('#').ToUpperInvariant(); Reopen(); } };
        var themes = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new(-4, 0, -4, 0) };
        foreach (var t in Look.Themes)
        {
            var on = t == Look.Now;
            var bar = new Border { Height = 8, Width = 46, CornerRadius = new(4), Background = Look.Of(t.Accent), HorizontalAlignment = HorizontalAlignment.Left };
            var card = new Border { Height = 30, CornerRadius = new(8), Background = Look.Of(t.Thumb), Margin = new(0, 8, 0, 0) };
            var face = new Border { Background = Look.Of(t.Window), CornerRadius = new(12), Padding = new(12), BorderThickness = new(2), BorderBrush = on ? Look.Accent : Look.Of(t.Line), Child = new StackPanel { Children = { bar, card } } };
            var name = Look.Say(t.Name, 12.5, on ? Look.Text : Look.Dim); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new(0, 6, 0, 4);
            var b = Look.Press(new StackPanel { Children = { face, name } }, t.Name + (on ? ", chosen" : ""), () => { P.Theme = t.Name; P.Accent = t.Accent; Reopen(); }, radius: 12); b.Height = double.NaN;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Margin = new(4, 0, 4, 4); b.Focusable = true; themes.Children.Add(b);
        }
        return Column(
            Head("Theme"), themes,
            Head("Colours"),
            Group(
                Line("Accent", null, dots),
                Line("Your own accent", "Six digits, such as #7FB4FF.", hex)),
            Head("Windows"),
            Group(
                Line("Colour every window to match", "Title bars, borders and Windows' accent. Off puts your old colours back.", Switch(P.PaintWindows, v => { P.PaintWindows = v; _host.Recolour(); _host.Save(); })),
                Line("See-through effects in Windows", "Off is a little faster.", Switch(Registry.GetValue(Personal, "EnableTransparency", 1) is not 0, v => { Registry.SetValue(Personal, "EnableTransparency", v ? 1 : 0, RegistryValueKind.DWord); Pc.Announce("ImmersiveColorSet"); }))),
            Gap(Windows_()));
    }

    private const string Personal = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private UIElement Optimize()
    {
        TextBlock memory = Big(), processor = Big(), programs = Big(), disk = Big();
        var gauges = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Margin = new(-4, 0, -4, 0) };
        foreach (var (name, value) in new[] { ("Memory in use", memory), ("Processor", processor), ("Programs running", programs), ("Free on drive C", disk) })
            gauges.Children.Add(new Border { Style = (Style)Resources["Panel"], Margin = new(4, 0, 4, 0), Padding = new(16, 13, 8, 14), Child = new StackPanel { Children = { value, Look.Say(name, 12.5, Look.Dim) } } });
        var heavy = Group();
        Load.Cpu();
        _refresh = () =>
        {
            var s = Stats.Now();
            memory.Text = $"{s.MemoryUsedGB:0.0} GB"; processor.Text = $"{Load.Cpu() * 100:0}%"; programs.Text = s.Processes.ToString(); disk.Text = $"{s.FreeDiskGB:0} GB";
        };
        Heavy(heavy);
        Native.PowerGetEffectiveOverlayScheme(out var power);
        var best = new Guid("ded574b5-45a0-4f42-8737-46345c09c238");
        var cleaner = Path.Combine(Path.GetDirectoryName(Program.ExePath), "DuskbarCleaner.exe");
        return Column(
            Head("Right now"), gauges,
            Head("Speed"),
            Group([
                Line("Full power", "The processor holds its highest speed. Uses more electricity.", Switch(power == best, v => Native.PowerSetActiveOverlayScheme(v ? best : Guid.Empty))),
                .. File.Exists(cleaner) ? new UIElement[] { Line("Clean and speed up Windows", "Duskbar removes junk apps, tracking and old files, and can undo its settings.", Button_("Open Duskbar Cleaner", () => OpenApps.Launch(cleaner), true)) } : []]),
            Head("Using the most memory"), heavy);
    }

    private void Heavy(Border group)
    {
        var me = Process.GetCurrentProcess();
        Task.Run(() => Process.GetProcesses().Where(p => p.SessionId == me.SessionId && p.Id != me.Id).GroupBy(p => p.ProcessName).Select(g =>
        {
            long bytes = 0; string? path = null; var window = false;
            foreach (var p in g) { try { bytes += p.PrivateMemorySize64; path ??= Native.PathOf(p.Id); window |= p.MainWindowHandle != IntPtr.Zero; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } p.Dispose(); }
            string? name = null;
            try { name = path is null ? null : FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim(); } catch (IOException) { }
            return (Id: g.Key, Name: string.IsNullOrEmpty(name) ? g.Key : name!, Bytes: bytes, Window: window);
        }).OrderByDescending(p => p.Bytes).Take(6).ToList()).ContinueWith(t =>
        {
            Fill(group, t.Result.Select(p => (UIElement)Line(p.Name, p.Bytes > 1e9 ? $"{p.Bytes / 1073741824.0:0.0} GB" : $"{p.Bytes / 1048576} MB", p.Window ? Button_("Close", () =>
            {
                foreach (var q in Process.GetProcessesByName(p.Id)) using (q) q.CloseMainWindow(); // asks, so unsaved work can still be saved
                Task.Delay(1500).ContinueWith(_ => Heavy(group), TaskScheduler.FromCurrentSynchronizationContext());
            }) : null)));
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private const string Run = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run", RunName = "Duskbar";

    private UIElement General()
    {
        var state = Note(_host.Newer is { } v ? $"Version {v} is ready." : $"This is version {Update.Now}."); Button look = null!;
        look = Button_(_host.Newer is null ? "Look now" : "Restart and update", async () =>
        {
            if (_host.Newer is not null) { if (!_host.TakeUpdate()) state.Text = "The files couldn't be replaced. Move Duskbar to a folder of your own, such as Documents."; return; }
            look.IsEnabled = false; state.Text = "Asking GitHub…"; state.Text = await _host.LookForUpdate(); look.IsEnabled = true;
            if (_host.Newer is not null) look.Content = "Restart and update";
        });
        void Web(string file) => Process.Start(new ProcessStartInfo(Update.Page + file) { UseShellExecute = true })?.Dispose();
        return Column(
        Head("Updates"),
        Group(
            Line("Get new versions", "Asks GitHub once a day. Nothing about you or this PC is sent.", Choice(["Automatic", "Ask", "Off"], P.Updates, v => { P.Updates = v; _host.Save(); }, 86)),
            Line("Look for one", null, look)),
        state,
        Head("General"),
        Group(
            Line("Start with Windows", null, Switch(Registry.GetValue(Run, RunName, null) is not null, StartWithWindows)),
            Line("Save all settings to a file", null, Button_("Save", Export)),
            Line("Load settings from a file", null, Button_("Load", Import)),
            Line("Normal settings again", "Your sites, shelf, reminders and dock apps stay.", Button_("Reset", () =>
            {
                var fresh = new Prefs { Pins = P.Pins, PinsRead = true, StartPins = P.StartPins, StartPinsRead = P.StartPinsRead, Sites = P.Sites, Shelf = P.Shelf, Channel = P.Channel, Reminders = P.Reminders, PinsSeen = P.PinsSeen, WindowsBefore = P.WindowsBefore };
                foreach (var p in typeof(Prefs).GetProperties().Where(p => p.CanWrite && !p.GetGetMethod().IsStatic)) p.SetValue(P, p.GetValue(fresh));
                Reopen();
            })),
            Line("Stop the notch and the dock", "Windows' taskbar comes back. Start Duskbar again to return.", Button_("Quit", () => { _host.Stop(); Application.Current.Shutdown(); }))),
        Note("What you copy, your files and your notifications stay on this PC. Duskbar goes online only for sites and chats you open, for the weather and lyrics if you turn them on, for updates unless they are off, and for Live help while it helps you."),
        Head("About"),
        Group(
            Line("Duskbar " + Update.Now, "Free, made by Tristan Liebenberg. Its source is open for anyone to check.", Button_("GitHub", () => Web(""))),
            Line("Terms, license and privacy", "It comes without any warranty.", Button_("Read", () => Web("/blob/main/TERMS.md"))),
            Line("Weather and lyrics", "Weather data by Open-Meteo.com (CC BY 4.0). Lyrics from LRCLIB.", Button_("Credits", () => Web("/blob/main/THIRD-PARTY-NOTICES.md")))));
    }

    /// <summary>Moves the start-up entry of the earlier names over to this one.</summary>
    internal static void Rename()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        foreach (var old in new[] { "WinDock", "Defog Notch" }) if (key?.GetValue(old) is not null) { StartWithWindows(true); key.DeleteValue(old, false); }
    }

    internal static void StartWithWindows(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (on) key.SetValue(RunName, $"\"{Program.ExePath}\""); else key.DeleteValue(RunName, false);
    }

    // ---- Parts

    private TextBlock Big() => new() { FontSize = 23, FontFamily = (FontFamily)Resources["NumberFont"], Foreground = Look.Text, Margin = new(0, 0, 0, 3), Text = " " };
    private static StackPanel Column(params UIElement[] parts) { var s = new StackPanel { MaxWidth = 640, Margin = new(28, 0, 28, 28) }; foreach (var p in parts) s.Children.Add(p); return s; }
    private static Border Gap(Border b) { b.Margin = new(0, 10, 0, 0); return b; }
    private TextBlock Head(string text) => new() { Text = text, Style = (Style)Resources["Heading"] };
    private TextBlock Note(string text) => new() { Text = text, Style = (Style)Resources["MutedText"], TextWrapping = TextWrapping.Wrap, Margin = new(4, 12, 4, 0) };
    private Border Group(params UIElement[] rows) { var g = new Border { Style = (Style)Resources["Panel"], Child = new StackPanel() }; Fill(g, rows); return g; }
    private static void Fill(Border group, IEnumerable<UIElement> rows) { var s = (StackPanel)group.Child; s.Children.Clear(); foreach (var r in rows) { if (r is Row row) row.First = s.Children.Count == 0; s.Children.Add(r); } }

    private static Row Line(string title, string? note, object? content = null)
    {
        if (content is DependencyObject d && AutomationProperties.GetName(d).Length == 0) AutomationProperties.SetName(d, content is Button b ? b.Content + ": " + title : title);
        return new() { Title = title, Note = note, Content = content };
    }

    private Button Button_(string text, Action click, bool primary = false)
    {
        var b = new Button { Content = text };
        if (primary) b.Style = (Style)Resources["Primary"]; else b.Background = (Brush)Resources["Thumb"];
        b.Click += (_, _) => click();
        return b;
    }

    private static Toggle Switch(bool on, Action<bool> click) { var t = new Toggle { IsChecked = on }; t.Click += (_, _) => click(t.IsChecked == true); return t; }

    private Segmented Choice(string[] names, string now, Action<string> pick, double each = 76)
    {
        var s = new Segmented { Width = names.Length * each, Background = (Brush)Resources["Window"] };
        foreach (var n in names) s.Items.Add(new ListBoxItem { Content = n });
        s.SelectedIndex = Array.IndexOf(names, now);
        s.SelectionChanged += (_, _) => { if (s.SelectedIndex >= 0) pick(names[s.SelectedIndex]); };
        return s;
    }
}

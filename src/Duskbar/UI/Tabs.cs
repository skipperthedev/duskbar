// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Duskbar.Core;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace Duskbar.Notch;

/// <summary>One page of the notch. Its view is only built when it is first opened.</summary>
internal abstract class Tab
{
    private FrameworkElement? _view;
    public abstract string Id { get; }
    public abstract string Name { get; }
    public abstract string Glyph { get; }
    public virtual double Height => 300;
    public FrameworkElement View => _view ??= Build();
    protected abstract FrameworkElement Build();
    public virtual void Shown() { }
    public virtual void Hidden() { }
    protected static Host Host => Host.Now;

    public static List<Tab> All() => [new MusicTab(), new SitesTab(), new NewsTab(), new ChatTab(), new ShelfTab(), new ClipsTab(), new WidgetsTab(), new RemindersTab(), new ControlsTab(), new AppsTab(), new SoundTab()];

    /// <summary>The user's own order first; tabs added later go to the end.</summary>
    public static List<Tab> Sorted(List<string> order) => [.. All().OrderBy(t => order.IndexOf(t.Id) is var i && i < 0 ? 99 : i)];

    protected static Border Card(UIElement child, Thickness? pad = null, double radius = 18) => new() { Background = Look.Card, CornerRadius = new(radius), Padding = pad ?? new(14), Child = child };

    /// <summary>A row that scrolls sideways with the wheel, with an arrow while there is more.</summary>
    protected static Grid Strip(Panel items)
    {
        var scroll = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = items, Focusable = false };
        var more = Look.Press(new Border { Width = 36, Height = 36, CornerRadius = new(18), Background = Look.Of("#F0303030"), BorderBrush = Look.Of("#4A4A4A"), BorderThickness = new(1), Child = Look.Icon("\uE76C", 12) }, "More", () => scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset + 360));
        more.HorizontalAlignment = HorizontalAlignment.Right; more.VerticalAlignment = VerticalAlignment.Center; more.Margin = new(0, 0, -10, 0);
        scroll.PreviewMouseWheel += (_, e) => { e.Handled = true; scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta); };
        scroll.ScrollChanged += (_, _) => more.Visibility = scroll.HorizontalOffset + 4 < scroll.ScrollableWidth ? Visibility.Visible : Visibility.Collapsed;
        return new Grid { Children = { scroll, more } };
    }

    protected static StackPanel Empty(string glyph, string title, string note)
    {
        var icon = Look.Icon(glyph, 28, Look.Faint); icon.Margin = new(0, 0, 0, 10);
        var t = Look.Say(title, 15); t.HorizontalAlignment = HorizontalAlignment.Center;
        var n = Look.Say(note, 12.5, Look.Dim); n.HorizontalAlignment = HorizontalAlignment.Center; n.Margin = new(0, 3, 0, 0); n.TextWrapping = TextWrapping.Wrap; n.TextAlignment = TextAlignment.Center;
        return new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 22), Children = { icon, t, n } };
    }

    /// <summary>Opens a page in the default browser, as its own small window where the browser can.</summary>
    protected static void Browse(string url)
    {
        var id = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice", "ProgId", null) as string;
        var exe = id is null ? null : StartupApps.FileOf(Registry.GetValue($@"HKEY_CLASSES_ROOT\{id}\shell\open\command", "", null) as string ?? "");
        if (exe is not null && File.Exists(exe) && Path.GetFileNameWithoutExtension(exe).ToLowerInvariant() is "brave" or "chrome" or "msedge" or "vivaldi") OpenApps.Launch(exe!, $"\"--app={url}\"");
        else OpenApps.Launch(url);
    }
}

internal sealed class MusicTab : Tab
{
    public override string Id => "music"; public override string Name => "Music"; public override string Glyph => "\uE8D6"; public override double Height => Host.Prefs.Lyrics ? 276 : 225;
    private readonly TextBlock _sung = Look.Say("", 15, null, true), _soon = Look.Say("", 13, Look.Of("#A9A8A5"));
    private readonly Image _art = new() { Width = 110, Height = 110, Stretch = Stretch.UniformToFill };
    private readonly TextBlock _title = Look.Say("", 20, null, true), _artist = Look.Say("", 17, Look.Of("#C9C8C5")), _gone = Look.Say("", 13, Look.Of("#C9C8C5"), true), _left = Look.Say("", 13, Look.Of("#C9C8C5"), true), _note = Look.Icon("\uE8D6", 30, Look.Faint), _play = Look.Icon("\uF8AE", 30), _speaker = Look.Icon("\uE767", 16, Look.Dim);
    private readonly Border _badge = new() { Width = 40, Height = 40, CornerRadius = new(13), BorderThickness = new(3.5), Child = Look.Icon("\uE8D6", 17, Look.Of("#101010")) };
    private readonly Wave _wave = new();
    private readonly Level _level = new() { Width = 126 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    protected override FrameworkElement Build()
    {
        var c = new Canvas { Width = 552, Height = 183 };
        var box = new Border { Width = 110, Height = 110, CornerRadius = new(20), Background = Look.Card };
        _art.Clip = new RectangleGeometry(new(0, 0, 110, 110), 20, 20);
        _badge.BorderBrush = Look.Back;
        _title.Width = _artist.Width = 200;
        c.Children.Add(Look.At(box, 8, 6)); c.Children.Add(Look.At(Look.Sized(new Grid { Children = { _note } }, 110, 110), 8, 6)); c.Children.Add(Look.At(_art, 8, 6)); c.Children.Add(Look.At(_badge, 92, 88));
        c.Children.Add(Look.At(_title, 144, 26)); c.Children.Add(Look.At(_artist, 144, 58));
        c.Children.Add(Look.At(Skip("Previous song", -1, () => Host.Media.Previous()), 360, 41));
        c.Children.Add(Look.At(Look.Sized(Look.Press(_play, "Play or pause", () => Host.Media.PlayPause(), null, Look.Of("#22FFFFFF"), 20), 56, 56), 425, 36));
        c.Children.Add(Look.At(Skip("Next song", 1, () => Host.Media.Next()), 500, 41));
        var palette = Look.Sized(Look.Press(Look.Icon("\uE790", 17), "Colours from the cover", () => { Host.Prefs.ArtColors = !Host.Prefs.ArtColors; Host.Save(); Host.Notch?.Resettle(); }, Look.Of("#1FFFFFFF"), Look.Of("#33FFFFFF"), 12, "Colours from the cover"), 36, 36);
        c.Children.Add(Look.At(palette, 519, -32));
        _wave.Width = 536; _wave.Part = () => Host.Media.Length > TimeSpan.Zero ? Host.Media.Position.TotalSeconds / Host.Media.Length.TotalSeconds : 0;
        _wave.IsMoving = () => Host.Media.IsPlaying; _wave.Pick = Host.Media.Seek;
        c.Children.Add(Look.At(_wave, 8, 128)); c.Children.Add(Look.At(_gone, 8, 153));
        _left.Width = 60; _left.TextAlignment = TextAlignment.Right; c.Children.Add(Look.At(_left, 484, 153));
        if (Host.Prefs.MusicVolume) c.Children.Add(Look.At(Look.Sized(Look.Press(_speaker, "Mute", () => { Sound.IsMuted = !Sound.IsMuted; Levels(); }), 26, 24), 194, 150));
        if (Host.Prefs.MusicVolume) c.Children.Add(Look.At(_level, 228, 153));
        _level.Moved = v => { Sound.Level = v; Levels(); };
        _timer.Tick += (_, _) => { Times(); Levels(); };
        if (Host.Prefs.Lyrics)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(250);
            foreach (var (line, top) in new[] { (_sung, 178.0), (_soon, 201.0) }) { line.Width = 536; line.TextAlignment = TextAlignment.Center; c.Children.Add(Look.At(line, 8, top)); }
        }
        return c;
    }

    public override void Shown() { Host.Media.Changed -= Fill; Host.Media.Changed += Fill; _timer.Start(); Fill(); Levels(); }
    public override void Hidden() { Host.Media.Changed -= Fill; _timer.Stop(); }

    /// <summary>Two rounded triangles, as on every player.</summary>
    private static Button Skip(string name, int way, Action click)
    {
        var path = new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,2 L11,9 L1,16 Z M13,2 L23,9 L13,16 Z"), Fill = Look.Text, Stroke = Look.Text, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round, Width = 25, Height = 18, RenderTransformOrigin = new(.5, .5), RenderTransform = new ScaleTransform(way, 1) };
        return Look.Sized(Look.Press(path, name, click, null, Look.Of("#22FFFFFF"), 17), 46, 46);
    }

    private void Levels() { var mute = Sound.IsMuted; if (!_level.IsMouseCaptured) _level.Value = mute ? 0 : Sound.Level; _speaker.Text = mute ? "\uE74F" : "\uE767"; }

    private void Fill()
    {
        var m = Host.Media;
        _title.Text = m.HasSong ? m.Title : "Nothing is playing"; _artist.Text = m.HasSong ? m.Artist : "Start a song in any app";
        _art.Source = m.Art; _note.Visibility = m.Art is null ? Visibility.Visible : Visibility.Hidden;
        _badge.Visibility = m.HasSong && Host.Prefs.MusicBadge ? Visibility.Visible : Visibility.Hidden; _badge.Background = Look.Of(m.Tint); _wave.Color = Look.Of(m.Tint);
        _play.Text = m.IsPlaying ? "\uF8AE" : "\uF5B0";
        if (Host.Prefs.Lyrics && m.HasSong) Lyrics.Load(m.Title, m.Artist, m.Length.TotalSeconds);
        Times();
    }

    private void Times()
    {
        var m = Host.Media;
        if (Host.Prefs.Lyrics) (_sung.Text, _soon.Text) = !m.HasSong ? ("", "") : Lyrics.Lines.Count == 0 ? ("", "No lyrics for this song yet") : Lyrics.At(m.Position.TotalSeconds);
        _gone.Text = m.HasSong ? Clock(m.Position) : ""; _left.Text = m.Length > TimeSpan.Zero ? "-" + Clock(m.Length - m.Position) : "";
    }

    private static string Clock(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");
}

internal sealed class SitesTab : Tab
{
    public override string Id => "sites"; public override string Name => "Sites"; public override string Glyph => "\uE774"; public override double Height => 324;
    private readonly WrapPanel _cards = new();
    private bool _adding;

    protected override FrameworkElement Build()
    {
        Fill();
        var hint = Look.Say("Click a site to open it. Right-click to remove it.", 12.5, Look.Dim); hint.VerticalAlignment = VerticalAlignment.Bottom; hint.Margin = new(4, 0, 0, 20);
        return new Grid { Children = { new ScrollViewer { Content = _cards, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new(0, 0, -9, 48), Focusable = false }, hint } };
    }

    private void Fill()
    {
        _cards.Children.Clear();
        foreach (var site in Host.Prefs.Sites.ToList())
        {
            var (name, host, color) = Describe(site);
            var tile = new Border { Width = 44, Height = 44, CornerRadius = new(14), Background = Look.Of("#66000000"), Child = Look.Say(name.Substring(0, 1).ToUpperInvariant(), 19, Look.Of(color), true) };
            ((TextBlock)tile.Child).HorizontalAlignment = HorizontalAlignment.Center;
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 0, 0, 0), Width = 100, Children = { Look.Say(name, 14.5, null, true), Look.Say(host, 13, Look.Of("#A8FFFFFF")) } };
            var fade = new LinearGradientBrush(Color.FromArgb(110, color.R, color.G, color.B), Color.FromArgb(28, color.R, color.G, color.B), 0);
            var button = Look.Sized(Look.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { tile, text } }, name, () => { Host.Notch?.Shut(); Browse(site); }, fade, null, 18), 178, 68);
            button.Margin = new(0, 0, 9, 9); button.HorizontalContentAlignment = HorizontalAlignment.Left; button.Padding = new(12, 0, 0, 0);
            button.MouseRightButtonUp += (_, e) => { e.Handled = true; Host.Prefs.Sites.Remove(site); Host.Save(); Fill(); };
            _cards.Children.Add(button);
        }
        if (_adding)
        {
            var box = Look.Field("Address, then Enter", text => { if (Clean(text) is { } url) { if (!Host.Prefs.Sites.Contains(url)) Host.Prefs.Sites.Add(url); Host.Save(); _adding = false; Fill(); } });
            Look.Sized(box, 178, 68); box.Margin = new(0, 0, 9, 9);
            _cards.Children.Add(box);
            return;
        }
        var add = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var plus = Look.Icon("\uE710", 14, Look.Dim); plus.Margin = new(0, 0, 12, 0); add.Children.Add(plus); add.Children.Add(Look.Say("Add a site", 14, Look.Dim));
        var dashed = new Grid { Width = 178, Height = 68, Background = Look.Clear, Children = { new Rectangle { Stroke = Look.Faint, StrokeThickness = 1.3, StrokeDashArray = [4, 3], RadiusX = 18, RadiusY = 18 }, add } };
        _cards.Children.Add(Look.Press(dashed, "Add a site", () => { _adding = true; Fill(); }));
    }

    public override void Hidden() { if (_adding) { _adding = false; Fill(); } }

    public static string? Clean(string text)
    {
        if (text.Length == 0) return null;
        if (!text.Has("://")) text = "https://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var u) && u.Scheme is "https" or "http" && u!.Host.IndexOf('.') > 0 ? u.AbsoluteUri.TrimEnd('/') : null;
    }

    private static (string, string, Color) Describe(string url)
    {
        var host = new Uri(url).Host; if (host.StartsWith("www.", StringComparison.Ordinal)) host = host.Substring(4);
        var color = host switch { "youtube.com" or "music.youtube.com" => "#FF3B4E", "open.spotify.com" => "#35D26B", "twitch.tv" => "#A777FF", "github.com" => "#C9D1D9", "reddit.com" => "#FF7A45", "discord.com" => "#7C89FF", "netflix.com" => "#FF4545", _ => null };
        if (color is null) { var hue = Math.Abs(host.Aggregate(7, (a, c) => unchecked(a * 31 + c))) % 6; color = new[] { "#5AB0FF", "#FFC83D", "#FF8FB1", "#6FE0C0", "#C6A4FF", "#FF9C66" }[hue]; }
        var name = host switch { "music.youtube.com" => "YT Music", "youtube.com" => "YouTube", "open.spotify.com" => "Spotify", "github.com" => "GitHub", _ => null };
        if (name is null) { var parts = host.Split('.'); name = parts[Math.Max(0, parts.Length - 2)]; name = char.ToUpperInvariant(name[0]) + name.Substring(1); }
        return (name, host, (Color)ColorConverter.ConvertFromString(color));
    }
}

internal sealed class NewsTab : Tab
{
    public override string Id => "news"; public override string Name => "Notifications"; public override string Glyph => "\uEA8F"; public override double Height => 345;
    private readonly StackPanel _list = new();
    private readonly TextBlock _count = Look.Say("", 13, Look.Dim);
    private readonly Grid _all = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };
    private string _shown = "?";

    protected override FrameworkElement Build() { _timer.Tick += (_, _) => Read(); return _all; }
    public override void Shown() { _timer.Start(); Read(); }
    public override void Hidden() => _timer.Stop();

    private async void Read()
    {
        if (Shots.On) { Show([new(1, "Backup finished", "Your photos are safe on the second drive.", "", DateTime.Now.AddMinutes(-4)), new(2, "Sam", "See you at half past five!", "", DateTime.Now.AddMinutes(-21)), new(3, "Screenshot copied", "Paste it anywhere.", "", DateTime.Now.AddHours(-2))]); return; }
        try
        {
            var listener = Windows.UI.Notifications.Management.UserNotificationListener.Current;
            var allowed = await listener.RequestAccessAsync();
            if (allowed != Windows.UI.Notifications.Management.UserNotificationListenerAccessStatus.Allowed) { Say("Windows isn't sharing notifications", "Turn on notification access for desktop apps in Windows settings.", "Open settings", "ms-settings:privacy-notifications"); return; }
            var news = await listener.GetNotificationsAsync(Windows.UI.Notifications.NotificationKinds.Toast);
            Show([.. news.OrderByDescending(n => n.CreationTime).Select(n =>
            {
                var lines = n.Notification.Visual.GetBinding(Windows.UI.Notifications.KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToList() ?? [];
                string app = "", id = "";
                try { app = n.AppInfo.DisplayInfo.DisplayName; id = n.AppInfo.AppUserModelId; } catch (Exception e) when (e.IsWindows()) { }
                return new News(n.Id, lines.FirstOrDefault() ?? app, lines.Count > 1 ? string.Join(" ", lines.Skip(1)) : app, id, n.CreationTime.LocalDateTime);
            })]);
        }
        catch (Exception e) when (e.IsWindows()) { Say("Notifications can't be read here", "Windows keeps them in its own panel.", "Open the panel", null); }
    }

    internal sealed record News(uint Id, string Title, string Text, string App, DateTime Time);

    private void Say(string title, string note, string action, string? link)
    {
        if (_shown == title) return;
        _shown = title;
        var e = Empty("\uEA8F", title, note);
        var b = Look.Pill(action, () => { Host.Notch?.Shut(); if (link is null) Native.Press(Native.Win, 0x4E); else OpenApps.Launch(link); }, true); b.Margin = new(0, 14, 0, 0); b.HorizontalAlignment = HorizontalAlignment.Center;
        e.Children.Add(b);
        _all.Children.Clear(); _all.Children.Add(e);
    }

    internal void Show(List<News> news)
    {
        var key = string.Join(",", news.Select(n => n.Id)) + "|" + DateTime.Now.Minute;
        if (key == _shown) return;
        _shown = key;
        _all.Children.Clear();
        if (news.Count == 0) { _all.Children.Add(Empty("\uEA8F", "No notifications", "New ones are listed here.")); return; }
        _list.Children.Clear();
        foreach (var n in news.Take(30))
        {
            var icon = n.App.Length > 0 ? ShellImage.Get("shell:AppsFolder\\" + n.App, 48) : null;
            var tile = new Border { Width = 42, Height = 42, CornerRadius = new(12), Background = Look.Of("#33FFFFFF"), Child = icon is null ? Look.Icon("\uEA8F", 17) : new Image { Source = icon, Width = 28, Height = 28 } };
            var time = Look.Say(Look.Ago(n.Time), 13, Look.Dim); time.VerticalAlignment = VerticalAlignment.Top; time.Margin = new(10, 1, 4, 0);
            var row = new DockPanel(); DockPanel.SetDock(tile, Dock.Left); DockPanel.SetDock(time, Dock.Right);
            row.Children.Add(tile); row.Children.Add(time);
            row.Children.Add(new StackPanel { Margin = new(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Children = { Look.Say(n.Title, 15), Look.Say(n.Text.Replace('\n', ' '), 13, Look.Of("#C9C8C5")) } });
            var card = Card(row, new(12), 20); card.Margin = new(0, 0, 0, 10);
            _list.Children.Add(card);
        }
        _count.Text = news.Count == 1 ? "1 notification" : $"{news.Count} notifications" + (news.Count > 3 ? ", scroll for more" : "");
        var clear = Look.Press(Look.Say("Clear all", 13), "Clear all", () => { try { Windows.UI.Notifications.Management.UserNotificationListener.Current.ClearNotifications(); } catch (Exception e) when (e.IsWindows()) { } Show([]); });
        clear.Margin = new(18, 0, 0, 0);
        (_list.Parent as ScrollViewer)?.ClearValue(ContentControl.ContentProperty); (_count.Parent as Panel)?.Children.Clear();
        _all.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new(0, 0, 0, 40), Focusable = false });
        _all.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(0, 0, 0, 11), Children = { _count, clear } });
    }
}

internal sealed class ChatTab : Tab
{
    public override string Id => "chat"; public override string Name => "Stream chat"; public override string Glyph => "\uE8BD"; public override double Height => 225;
    private readonly TextBlock _state = Look.Say("", 15);
    private readonly Ellipse _dot = new() { Width = 22, Height = 22, StrokeThickness = 2.5, Margin = new(16, 0, 18, 0) };
    private IntPtr _window;

    protected override FrameworkElement Build()
    {
        var card = Card(new StackPanel { Orientation = Orientation.Horizontal, Children = { _dot, _state } }, new(10), 26); card.Height = 92; card.VerticalAlignment = VerticalAlignment.Top;
        var box = Look.Field("Twitch channel name", Start); box.Text = Host.Prefs.Channel; box.Width = 220; box.Margin = new(0, 0, 10, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new(0, 106, 0, 0), Children = { box, Look.Pill("Start", () => Start(box.Text.Trim()), true, "\uE768"), new Border { Width = 8 }, Look.Pill("Stop", () => { if (Running) Native.PostMessage(_window, 0x10, IntPtr.Zero, IntPtr.Zero); _window = IntPtr.Zero; Say(); }) } };
        Say();
        return new Grid { Children = { card, row } };
    }

    private bool Running => _window != IntPtr.Zero && Native.IsWindow(_window);
    public override void Shown() => Say();
    private void Say(string? text = null) { _state.Text = text ?? (Running ? $"Chat for {Host.Prefs.Channel} is open, on top of other windows." : "Chat overlay is stopped."); _dot.Stroke = Running ? Look.Of("#35D26B") : Look.Faint; }

    private async void Start(string channel)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(channel, "^[A-Za-z0-9_]{2,30}$")) { Say("Type the channel's name first."); return; }
        Host.Prefs.Channel = channel; Host.Save();
        var before = new HashSet<IntPtr>(OpenApps.Find().Select(w => w.Handle));
        Say("Opening chat...");
        Browse($"https://www.twitch.tv/popout/{channel.ToLowerInvariant()}/chat");
        for (var i = 0; i < 30; i++)
        {
            await Task.Delay(300);
            if (OpenApps.Find().FirstOrDefault(w => !before.Contains(w.Handle) && (w.Title.Has("twitch") || w.Title.Has(channel))) is not { } chat) continue;
            _window = chat.Handle;
            Native.SetWindowPos(_window, (IntPtr)(-1), (int)SystemParameters.PrimaryScreenWidth - 380, 90, 360, 640, 0x10);
            break;
        }
        Say();
    }
}

internal sealed class ShelfTab : Tab
{
    public override string Id => "shelf"; public override string Name => "File shelf"; public override string Glyph => "\uE8B7"; public override double Height => _phone is null ? 246 : 275;
    private static ShelfTab? _me;
    private readonly StackPanel _files = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _title = Look.Say("", 16);
    private readonly Grid _all = new();
    private Point _from;
    private int _turn;

    private static Phone? _phone;
    public static void StopPhone() => _phone?.Dispose();

    /// <summary>Starts lending the shelf's files and shows the code to scan.</summary>
    private void Send(List<string> files)
    {
        StopPhone();
        if (Phone.Here() is not { } here) return;
        try { _phone = new(files, here, TimeSpan.FromMinutes(10)); } catch (System.Net.Sockets.SocketException) { return; }
        Host.Notch?.Resettle();
        var me = _phone; me.Ended += () => Application.Current?.Dispatcher.BeginInvoke(new Action(() => { if (_phone == me) _phone = null; _me?.Fill(); Host.Notch?.Resettle(); }));
        Fill();
    }

    private static UIElement Code(Phone phone)
    {
        var dots = Qr.Make(phone.Address); const double each = 5;
        var shape = new GeometryGroup();
        for (var y = 0; y < Qr.Size; y++) for (var x = 0; x < Qr.Size; x++) if (dots[x, y]) shape.Children.Add(new RectangleGeometry(new(x * each, y * each, each, each)));
        shape.Freeze();
        var code = new Border { Background = Brushes.White, CornerRadius = new(14), Padding = new(20), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Child = new System.Windows.Shapes.Path { Data = shape, Fill = Brushes.Black, Width = Qr.Size * each, Height = Qr.Size * each, SnapsToDevicePixels = true } };
        var note = Look.Say("Point your phone's camera at the code. Phone and PC need the same Wi-Fi. It stops after 10 minutes. If Windows asks about network access, allow private networks.", 13, Look.Dim); note.TextWrapping = TextWrapping.Wrap; note.Margin = new(0, 8, 0, 16);
        var stop = Look.Pill("Stop", StopPhone, true); stop.HorizontalAlignment = HorizontalAlignment.Left;
        return new Grid { Children = { code, new StackPanel { Margin = new(230, 24, 0, 0), Children = { Look.Say("Files to your phone", 17, null, true), note, stop } } } };
    }

    public ShelfTab() => _me = this;

    public static void Add(IEnumerable<string> files)
    {
        foreach (var f in files) { Host.Prefs.Shelf.RemoveAll(x => x.Equals(f, StringComparison.OrdinalIgnoreCase)); Host.Prefs.Shelf.Insert(0, f); }
        if (Host.Prefs.Shelf.Count > 60) Host.Prefs.Shelf.RemoveRange(60, Host.Prefs.Shelf.Count - 60);
        Host.Save(); _me?.Fill();
    }

    protected override FrameworkElement Build() => _all;
    public override void Shown() => Fill();

    private async void Fill()
    {
        var turn = ++_turn; // previews load one by one; a newer list stops an older one
        _all.Children.Clear();
        if (_phone is { } phone) { _all.Children.Add(Code(phone)); return; }
        var files = Host.Prefs.Shelf = [.. Host.Prefs.Shelf.Where(f => File.Exists(f) || Directory.Exists(f))];
        if (files.Count == 0) { _all.Children.Add(Empty("\uE8B7", "Drop files here", "They stay where they are. Drag them out again into any app.")); return; }
        _title.Text = files.Count == 1 ? "Shelf, 1 file" : $"Shelf, {files.Count} files"; _title.HorizontalAlignment = HorizontalAlignment.Left; _title.Margin = new(4, 0, 0, 0);
        var copy = Look.Pill("Copy all", () => Host.Clips.Copy(new(ClipKind.Files, Path.GetFileName(files[0])) { Files = [.. files] }), true, "\uE8C8");
        var send = Look.Pill("To phone", () => Send(files), false, "\uE8EA"); send.Margin = new(0, 0, 8, 0); send.Visibility = files.Any(File.Exists) ? Visibility.Visible : Visibility.Collapsed;
        var bin = Look.IconButton("\uE74D", "Clear the shelf (files stay)", () => { Host.Prefs.Shelf.Clear(); Host.Save(); Fill(); }, 16, 34); bin.Margin = new(8, 0, 0, 0);
        (_title.Parent as Panel)?.Children.Clear();
        var head = new Grid { Height = 38, VerticalAlignment = VerticalAlignment.Top, Children = { _title, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { send, copy, bin } } } };
        _files.Children.Clear(); (_files.Parent as ScrollViewer)?.ClearValue(ContentControl.ContentProperty);
        var strip = Strip(_files); strip.Margin = new(0, 48, 0, 16);
        _all.Children.Add(head); _all.Children.Add(strip);
        foreach (var file in files)
        {
            var image = new Image { Width = 88, Height = 88, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            var name = Look.Say(Short(Path.GetFileName(file)), 13.5); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new(0, 10, 0, 0);
            var item = new StackPanel { Width = 116, Background = Look.Clear, Children = { image, name }, Cursor = System.Windows.Input.Cursors.Hand };
            Look.Tip(item, file);
            item.MouseLeftButtonDown += (_, e) => { _from = e.GetPosition(null); if (e.ClickCount == 2) OpenApps.Launch(file); };
            item.MouseMove += (_, e) =>
            {
                if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed || (e.GetPosition(null) - _from).Length < 6) return;
                DragDrop.DoDragDrop(item, new DataObject(DataFormats.FileDrop, new[] { file }), DragDropEffects.Copy | DragDropEffects.Link);
            };
            item.MouseRightButtonUp += (_, e) => { e.Handled = true; Host.Prefs.Shelf.Remove(file); Host.Save(); Fill(); };
            _files.Children.Add(item);
            for (var i = 0; i < 3 && image.Source is null; i++)
            {
                if (i > 0) await Task.Delay(250);
                image.Source = await Task.Run(() => ShellImage.Get(file, 176, false));
                if (turn != _turn) return;
            }
        }
    }

    public static string Short(string name)
    {
        var end = Path.GetExtension(name);
        return name.Length <= 15 || end.Length > 6 ? name : name.Substring(0, 6) + "...." + end.TrimStart('.');
    }
}

internal sealed class ClipsTab : Tab
{
    public override string Id => "clips"; public override string Name => "Clipboard"; public override string Glyph => "\uE77F"; public override double Height => 294;
    private readonly StackPanel _filters = new() { Orientation = Orientation.Horizontal }, _cards = new() { Orientation = Orientation.Horizontal };
    private readonly Grid _all = new();
    private ClipKind? _kind;
    private int _seen = -1;

    protected override FrameworkElement Build()
    {
        var clear = Look.Press(Look.Say("Clear", 14, Look.Dim), "Clear", () => Host.Clips.Clear()); clear.HorizontalAlignment = HorizontalAlignment.Right; clear.Margin = new(0, 0, 10, 0);
        _all.RowDefinitions.Add(new() { Height = new(34) }); _all.RowDefinitions.Add(new());
        _all.Children.Add(new Grid { Children = { _filters, clear } });
        return _all;
    }

    // Linked only while open: a link that stays would keep every notch from before a settings change in memory.
    public override void Shown() { Host.Clips.Changed -= Fill; Host.Clips.Changed += Fill; if (_seen != Host.Clips.Version) Fill(); }
    public override void Hidden() => Host.Clips.Changed -= Fill;

    private void Fill()
    {
        _seen = Host.Clips.Version;
        _filters.Children.Clear();
        foreach (var (name, kind) in new (string, ClipKind?)[] { ("All", null), ("Text", ClipKind.Text), ("Links", ClipKind.Link), ("Images", ClipKind.Image), ("Files", ClipKind.Files) })
        {
            var on = kind == _kind;
            var b = Look.Press(Look.Say(name, 13.5, on ? Look.OnAccent : Look.Text), name, () => { _kind = kind; Fill(); }, on ? Look.Accent : Look.Card, on ? null : Look.CardHover, 17);
            b.Height = 34; b.Padding = new(15, 0, 15, 1); b.Margin = new(0, 0, 7, 0);
            _filters.Children.Add(b);
        }
        if (_all.Children.Count > 1) _all.Children.RemoveAt(1);
        var items = Host.Clips.Items.Where(c => _kind is null || c.Kind == _kind).ToList();
        UIElement body;
        if (items.Count == 0) body = Empty("\uE77F", Host.Prefs.Clipboard ? "Nothing copied yet" : "Clipboard history is off", Host.Prefs.Clipboard ? "What you copy from now on shows up here. Passwords from password managers don't." : "Turn it on in settings, under Tabs.");
        else
        {
            _cards.Children.Clear(); (_cards.Parent as ScrollViewer)?.ClearValue(ContentControl.ContentProperty);
            foreach (var c in items) _cards.Children.Add(CardOf(c));
            var strip = Strip(_cards); strip.Margin = new(0, 12, 0, 18); body = strip;
        }
        Grid.SetRow(body, 1); _all.Children.Add(body);
    }

    private static Button CardOf(Clip c)
    {
        var (glyph, name, color) = c.Kind switch { ClipKind.Text => ("\uE8E9", "Text", "#7DB8FF"), ClipKind.Link => ("\uE71B", "Link", "#C6A4FF"), ClipKind.Image => ("\uE91B", "Image", "#4FD67F"), _ => ("\uE8A5", c.Files.Length == 1 ? "File" : "Files", "#FFAF38") };
        var tint = (Color)ColorConverter.ConvertFromString(color);
        var icon = Look.Icon(glyph, 14, Look.Of(tint)); icon.Margin = new(0, 1, 8, 0);
        var ago = Look.Say(Look.Ago(c.Time), 13); ago.HorizontalAlignment = HorizontalAlignment.Right;
        var head = new Border { Height = 32, CornerRadius = new(18, 18, 0, 0), Background = Look.Of(Color.FromArgb(62, tint.R, tint.G, tint.B)), Padding = new(12, 0, 12, 1), VerticalAlignment = VerticalAlignment.Top,
            Child = new Grid { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, Look.Say(name, 14, Look.Of(tint)) } }, ago } } };
        var body = new Grid { Margin = new(0, 32, 0, 0) };
        if (c.Preview is not null)
        {
            var picture = new Border { CornerRadius = new(0, 0, 18, 18), Background = new ImageBrush(c.Preview) { Stretch = Stretch.UniformToFill } };
            var size = new Border { Background = Look.Of("#99000000"), CornerRadius = new(8), Padding = new(8, 2, 8, 3), Margin = new(10), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom, Child = Look.Say(c.Size, 12.5) };
            body.Children.Add(picture); body.Children.Add(size);
        }
        else if (c.Files.Length > 0)
        {
            var pics = new StackPanel { Orientation = Orientation.Horizontal, Height = 46, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (var f in c.Files.Take(3)) pics.Children.Add(new Image { Source = ShellImage.Get(f, 96, false), Width = 44, Height = 44, Margin = new(0, 0, pics.Children.Count < 2 && c.Files.Length > 1 ? -12 : 0, 0) });
            var t = Look.Say(c.Files.Length == 1 ? Path.GetFileName(c.Files[0]) : c.Files.Length + " files", 14.5); t.Margin = new(0, 6, 0, 0); t.TextWrapping = TextWrapping.Wrap; t.MaxHeight = 40;
            body.Children.Add(new StackPanel { Margin = new(13, 10, 13, 0), Children = { pics, t } });
            var where = Look.Say(Path.GetFileName(Path.GetDirectoryName(c.Files[0]) ?? ""), 13, Look.Dim); where.VerticalAlignment = VerticalAlignment.Bottom; where.Margin = new(13, 0, 13, 9);
            body.Children.Add(where);
        }
        else body.Children.Add(new TextBlock { Text = c.Text.Length > 400 ? c.Text.Substring(0, 400) : c.Text.Trim(), TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13, LineHeight = 18, Foreground = Look.Text, FontFamily = Look.Font, Margin = new(13, 10, 13, 12) });
        var all = new Grid { Width = 168, Height = 188, Children = { head, body } };
        var button = Look.Press(all, "Copy again: " + name, () => { Host.Clips.Copy(c); Host.Notch?.Shut(); }, Look.Card, Look.CardHover, 18, "Copy again");
        button.Margin = new(0, 0, 14, 0); button.VerticalAlignment = VerticalAlignment.Top;
        button.MouseRightButtonUp += (_, e) => { e.Handled = true; Host.Clips.Items.Remove(c); button.Visibility = Visibility.Collapsed; };
        return button;
    }
}

internal sealed class WidgetsTab : Tab
{
    public override string Id => "widgets"; public override string Name => "Widgets"; public override string Glyph => "\uF0E2"; public override double Height => HasWeather || HasWorld ? 340 : 250;
    private static bool HasWeather => Host.Prefs.WeatherPlace.Length > 0;
    private static bool HasWorld => Host.Prefs.WorldClock.Length > 0;
    private readonly TextBlock _sky = Look.Icon("\uE753", 26), _warm = Look.Say("", 20, null, true), _where = Look.Say("Loading the weather", 12.5, Look.Dim), _there = Look.Say("", 20, null, true), _city = Look.Say("", 12.5, Look.Dim);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock _time = Look.Say("", 40, null, true), _day = Look.Say("", 15), _date = Look.Say("", 13, Look.Dim), _focus = Look.Say("25:00", 34, null, true);
    private readonly Ring _cpu = new("CPU"), _ram = new("Memory"), _disk = new("Drive C");
    private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
    private static DateTime? _ends;
    /// <summary>What is left of the focus timer, for the resting notch.</summary>
    public static string? Left => _ends is { } e && e > DateTime.Now ? $"{(int)(e - DateTime.Now).TotalMinutes}:{(e - DateTime.Now).Seconds:00}" : null;
    private static DispatcherTimer? _alarm;

    protected override FrameworkElement Build()
    {
        _timer.Tick += (_, _) => Fill();
        _time.FontFamily = _focus.FontFamily = new("Bahnschrift, Segoe UI"); _time.FontWeight = _focus.FontWeight = FontWeights.Normal;
        foreach (var t in new[] { _time, _day, _date, _focus }) t.HorizontalAlignment = HorizontalAlignment.Center;
        var clock = Card(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _time, _day, _date } }, radius: 24);
        var rings = Card(new UniformGrid_ { Children = { _cpu, _ram, _disk } }, new(8), 24);
        var name = Look.Say("Focus timer", 13, Look.Dim); name.HorizontalAlignment = HorizontalAlignment.Center;
        var focus = Card(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, _focus, _buttons } }, new(8), 24);
        var grid = new Grid { Margin = new(0, 4, 0, 24) };
        foreach (var w in new[] { 150.0, 10, 232, 10, 150 }) grid.ColumnDefinitions.Add(new() { Width = new(w) });
        Grid.SetColumn(rings, 2); Grid.SetColumn(focus, 4);
        grid.Children.Add(clock); grid.Children.Add(rings); grid.Children.Add(focus);
        Buttons();
        if (!HasWeather && !HasWorld) return grid;
        grid.Margin = new(0, 4, 0, 0); grid.Height = 183; grid.VerticalAlignment = VerticalAlignment.Top;
        var low = new System.Windows.Controls.Primitives.UniformGrid { Rows = 1, Height = 72, Margin = new(-5, 196, -5, 0), VerticalAlignment = VerticalAlignment.Top };
        void Add(TextBlock icon, TextBlock big, TextBlock small)
        {
            icon.Margin = new(6, 0, 16, 0); icon.VerticalAlignment = VerticalAlignment.Center;
            var card = Card(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { icon, new StackPanel { Children = { big, small } } } }, radius: 22); card.Margin = new(5, 0, 5, 0); low.Children.Add(card);
        }
        if (HasWeather) Add(_sky, _warm, _where);
        if (HasWorld) Add(Look.Icon("\uE774", 24), _there, _city);
        return new Grid { Children = { grid, low } };
    }

    private async void Sky()
    {
        var hot = Host.Prefs.Degrees == "Fahrenheit";
        var w = await Weather.Read(Host.Prefs.WeatherPlace, hot);
        if (w is null) { _where.Text = "No weather for " + Host.Prefs.WeatherPlace; return; }
        _sky.Text = w.Glyph; _warm.Text = $"{w.Degrees:0}°  {w.Words}"; _where.Text = $"{w.Place}, {w.Low:0}° to {w.High:0}°";
    }

    private sealed class UniformGrid_ : System.Windows.Controls.Primitives.UniformGrid { public UniformGrid_() => Rows = 1; }

    public override void Shown() { Load.Cpu(); _timer.Start(); Buttons(); Fill(); if (HasWeather) Sky(); }
    public override void Hidden() => _timer.Stop();

    /// <summary>The time without AM or PM, which doesn't fit at this size.</summary>
    private static string Short(DateTime t) => t.ToString(System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Replace("tt", "").Trim());

    private void Buttons()
    {
        _buttons.Children.Clear(); _buttons.Margin = new(0, 6, 0, 0);
        if (_ends is not null) { _buttons.Children.Add(Look.Pill("Stop", () => { _alarm?.Stop(); _ends = null; Buttons(); Fill(); })); return; }
        foreach (var minutes in new[] { 5, 25, 50 })
        {
            var b = Look.Press(Look.Say(minutes.ToString(), 13), minutes + " minutes", () => Start(minutes), Look.CardHover, null, 14); Look.Sized(b, 38, 28); b.Margin = new(2, 0, 2, 0); _buttons.Children.Add(b);
        }
    }

    private void Start(int minutes)
    {
        _ends = DateTime.Now.AddMinutes(minutes);
        _alarm?.Stop(); _alarm = new() { Interval = TimeSpan.FromMinutes(minutes) };
        _alarm.Tick += (_, _) => { _alarm!.Stop(); _ends = null; System.Media.SystemSounds.Exclamation.Play(); Buttons(); Fill(); if (Host.Watch.Front != Front.Fullscreen) Host.Notch?.Toggle("widgets"); };
        _alarm.Start(); Buttons(); Fill();
    }

    private void Fill()
    {
        var now = DateTime.Now;
        _time.Text = Short(now); _day.Text = now.ToString("dddd"); _date.Text = now.ToString("d MMMM");
        if (HasWorld)
            try { var there = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById(Host.Prefs.WorldClock)); _there.Text = Look.Time(there); _city.Text = Host.Prefs.WorldName + (there.Date > now.Date ? ", tomorrow" : there.Date < now.Date ? ", yesterday" : ""); }
            catch (Exception x) when (x is TimeZoneNotFoundException or InvalidTimeZoneException) { _city.Text = "Unknown place"; }
        var left = _ends is { } e ? e - now : TimeSpan.Zero;
        _focus.Text = _ends is null ? "0:00" : $"{(int)left.TotalMinutes}:{left.Seconds:00}"; _focus.Foreground = _ends is null ? Look.Faint : Look.Text;
        var s = Stats.Now();
        _cpu.Set(Load.Cpu()); _ram.Set(s.MemoryUsedGB / s.MemoryTotalGB);
        var c = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)); _disk.Set(1 - (double)c.AvailableFreeSpace / c.TotalSize);
    }

    private sealed class Ring : FrameworkElement
    {
        private readonly string _name; private double _part;
        public Ring(string name) => _name = name;
        public void Set(double part) { _part = part; InvalidateVisual(); }
        protected override void OnRender(DrawingContext dc)
        {
            double x = ActualWidth / 2, y = ActualHeight / 2 - 12, r = 27;
            dc.DrawEllipse(null, new Pen(Look.Of("#26FFFFFF"), 5), new(x, y), r, r);
            var a = Math.PI * 2 * Polyfill.Clamp(_part, .001, .999);
            var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(new(x, y - r), false, false); c.ArcTo(new(x + r * Math.Sin(a), y - r * Math.Cos(a)), new(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true, false); }
            dc.DrawGeometry(null, new Pen(_part > .9 ? Look.Red : Look.Accent, 5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
            Text($"{_part * 100:0}%", 14, Look.Text, y - 10); Text(_name, 12.5, Look.Dim, y + r + 12);
            void Text(string t, double size, Brush b, double top) { var f = new FormattedText(t, System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new(Look.Font, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip); dc.DrawText(f, new(x - f.Width / 2, top)); }
        }
    }
}

internal sealed class ControlsTab : Tab
{
    public override string Id => "controls"; public override string Name => "Quick controls"; public override string Glyph => "\uE9E9"; public override double Height => 332;
    private readonly Level _level = new() { Thick = 8, Height = 28 };
    private readonly WrapPanel _tiles = new() { Margin = new(0, 0, -10, 0) };
    private readonly TextBlock _amount = Look.Say("", 14, null, true);
    private static readonly Guid Best = new("ded574b5-45a0-4f42-8737-46345c09c238");
    private List<Windows.Devices.Radios.Radio> _radios = [];

    protected override FrameworkElement Build()
    {
        _level.Moved = v => { Sound.Level = v; Fill(); };
        _amount.Width = 44; _amount.TextAlignment = TextAlignment.Right;
        var mute = Look.IconButton("\uE767", "Mute", () => { Sound.IsMuted = !Sound.IsMuted; Fill(); }, 18, 34);
        var row = new DockPanel(); DockPanel.SetDock(mute, Dock.Left); DockPanel.SetDock(_amount, Dock.Right); _level.Margin = new(10, 0, 6, 0);
        row.Children.Add(mute); row.Children.Add(_amount); row.Children.Add(_level);
        var card = Card(row, new(10, 8, 16, 8), 24); card.VerticalAlignment = VerticalAlignment.Top;
        _tiles.VerticalAlignment = VerticalAlignment.Top;
        return new Grid { Children = { card, new Border { Margin = new(0, 62, 0, 0), Child = _tiles } } };
    }

    public override async void Shown()
    {
        Fill();
        try { _radios = [.. (await Windows.Devices.Radios.Radio.GetRadiosAsync()).Where(r => r.Kind is Windows.Devices.Radios.RadioKind.WiFi or Windows.Devices.Radios.RadioKind.Bluetooth)]; Fill(); }
        catch (Exception e) when (e.IsWindows()) { }
    }

    private void Fill()
    {
        var level = Sound.IsMuted ? 0 : Sound.Level;
        if (!_level.IsMouseCaptured) _level.Value = level;
        _amount.Text = $"{level * 100:0}%";
        _tiles.Children.Clear();
        if (Sound.HasMic) Tile("\uE720", "Microphone", Sound.IsMicMuted ? "Muted" : "On", !Sound.IsMicMuted, () => Sound.IsMicMuted = !Sound.IsMicMuted);
        foreach (var r in _radios)
        {
            var on = r.State == Windows.Devices.Radios.RadioState.On;
            Tile(r.Kind == Windows.Devices.Radios.RadioKind.WiFi ? "\uE701" : "\uE702", r.Kind == Windows.Devices.Radios.RadioKind.WiFi ? "Wi-Fi" : "Bluetooth", on ? "On" : "Off", on, async () =>
            {
                try { await Windows.Devices.Radios.Radio.RequestAccessAsync(); await r.SetStateAsync(on ? Windows.Devices.Radios.RadioState.Off : Windows.Devices.Radios.RadioState.On); } catch (Exception e) when (e.IsWindows()) { }
                Fill();
            });
        }
        const string look = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        var dark = Registry.GetValue(look, "AppsUseLightTheme", 1) is 0;
        Tile("\uE708", "Dark mode", dark ? "On" : "Off", dark, () => { foreach (var n in new[] { "AppsUseLightTheme", "SystemUsesLightTheme" }) Registry.SetValue(look, n, dark ? 1 : 0, RegistryValueKind.DWord); Pc.Announce("ImmersiveColorSet"); });
        Native.PowerGetEffectiveOverlayScheme(out var power);
        Tile("\uE945", "Full power", power == Best ? "On" : "Off", power == Best, () => Native.PowerSetActiveOverlayScheme(power == Best ? Guid.Empty : Best));
        Tile("\uEC32", "Keep awake", Host.IsAwake ? "On" : "Off", Host.IsAwake, () => Host.IsAwake = !Host.IsAwake);
        Tile("\uE706", "Night light", "Settings", false, () => { Host.Notch?.Shut(); OpenApps.Launch("ms-settings:nightlight"); });
        Tile("\uE713", "All settings", "Windows", false, () => { Host.Notch?.Shut(); Host.OpenSettings("System"); });
    }

    private void Tile(string glyph, string name, string state, bool on, Action click)
    {
        var icon = Look.Icon(glyph, 18, on ? Look.OnAccent : Look.Text); icon.Margin = new(0, 0, 11, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, new StackPanel { Children = { Look.Say(name, 13.5, on ? Look.OnAccent : Look.Text, true), Look.Say(state, 12, on ? Look.OnAccent : Look.Dim) } } } };
        var b = Look.Sized(Look.Press(row, $"{name}: {state}", () => { click(); Fill(); }, on ? Look.Accent : Look.Card, on ? null : Look.CardHover, 18), 177, 58);
        b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new(15, 0, 6, 0); b.Margin = new(0, 0, 10, 10);
        _tiles.Children.Add(b);
    }
}

internal sealed class AppsTab : Tab
{
    public override string Id => "apps"; public override string Name => "Apps"; public override string Glyph => "\uE75F"; public override double Height => 318;
    private readonly WrapPanel _grid = new();
    private static List<(string Name, string Id)> _all = [];
    private TextBox _box = null!;

    protected override FrameworkElement Build()
    {
        _box = Look.Field("Search your apps", _ => { if (Matches().FirstOrDefault() is { Id: { } id }) Open(id); }, _ => Fill()); _box.VerticalAlignment = VerticalAlignment.Top;
        return new Grid { Children = { _box, new Border { Margin = new(0, 46, 0, 0), Child = _grid } } };
    }

    public override async void Shown() { if (_all.Count == 0) _all = await Sta(OpenApps.All); Fill(); }
    public override void Hidden() => _box.Text = "";

    private static Task<T> Sta<T>(Func<T> work)
    {
        var done = new TaskCompletionSource<T>();
        var t = new Thread(() => { try { done.SetResult(work()); } catch (Exception e) { done.SetException(e); } }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start();
        return done.Task;
    }

    private IEnumerable<(string Name, string Id)> Matches() => _all.Where(a => a.Name.Has(_box.Text.Trim())).OrderBy(a => a.Name.StartsWith(_box.Text.Trim(), StringComparison.OrdinalIgnoreCase) ? 0 : 1).Take(12);
    private static void Open(string id) { Host.Notch?.Shut(); OpenApps.Launch("shell:AppsFolder\\" + id); }

    private void Fill()
    {
        _grid.Children.Clear();
        foreach (var (name, id) in Matches())
        {
            var label = Look.Say(name, 12); label.HorizontalAlignment = HorizontalAlignment.Center; label.MaxWidth = 82; label.Margin = new(0, 7, 0, 0);
            var b = Look.Sized(Look.Press(new StackPanel { Children = { new Image { Source = ShellImage.Get("shell:AppsFolder\\" + id, 80), Width = 40, Height = 40 }, label } }, name, () => Open(id), null, Look.Card, 16, name), 92, 98);
            _grid.Children.Add(b);
        }
    }
}

internal sealed class SoundTab : Tab
{
    public override string Id => "sound"; public override string Name => "Sound output"; public override string Glyph => "\uE7F6"; public override double Height => 268;
    private readonly StackPanel _list = new();
    protected override FrameworkElement Build() => new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Margin = new(0, 0, 0, 14), Focusable = false };
    public override void Shown()
    {
        _list.Children.Clear();
        foreach (var d in (Shots.On ? Shots.Speakers.Select((n, i) => new SoundDevice(n, n, i == 0)) : Sound.Devices()).OrderByDescending(d => d.IsCurrent))
        {
            var icon = Look.Icon(d.Name.Has("head") ? "\uE7F6" : "\uE7F5", 18, d.IsCurrent ? Look.OnAccent : Look.Text); icon.Margin = new(0, 0, 14, 0);
            var b = Look.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, Look.Say(d.Name, 14, d.IsCurrent ? Look.OnAccent : Look.Text) } }, d.Name, () => { Sound.Use(d); Shown(); }, d.IsCurrent ? Look.Accent : Look.Card, d.IsCurrent ? null : Look.CardHover, 18);
            b.Height = 52; b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new(18, 0, 12, 0); b.Margin = new(0, 0, 0, 8);
            _list.Children.Add(b);
        }
        if (_list.Children.Count == 0) _list.Children.Add(Empty("\uE7F6", "No speakers found", "Plug some in and open this tab again."));
    }
}

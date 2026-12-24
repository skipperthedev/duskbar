// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Duskbar.UI;

namespace Duskbar.Notch;

/// <summary>The island at the top of the screen: small while it rests, a card with tabs when opened.</summary>
internal sealed class NotchWindow : Window
{
    private const double Room = 720, Tall = 420, OpenWidth = 600;
    private readonly Host _host;
    private readonly Grid _root = new() { Width = Room, Height = Tall }, _body = new() { Background = Look.Clear };
    private readonly NotchShape _shape = new();
    private readonly Grid _small = new(), _open = new() { Width = OpenWidth, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Opacity = 0, Visibility = Visibility.Collapsed };
    private readonly Flow _flow = new() { Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Width = OpenWidth };
    private readonly Border _shade = new() { Opacity = 0, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Width = OpenWidth };
    private readonly Image _cover = new() { Width = 26, Height = 26 };
    private readonly TextBlock _title = Look.Say("", 12.5), _clock = Look.Say("", 13, null, true);
    private readonly Bars _bars = new();
    private readonly StackPanel _row = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 40 };
    private readonly ContentControl _page = new() { Focusable = false, Margin = new(24, 42, 24, 0), HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch };
    private readonly List<(Tab Tab, Button Button, TextBlock Icon, Border Dot)> _tabs = [];
    private readonly DispatcherTimer _enter = new(), _leave = new() { Interval = TimeSpan.FromMilliseconds(320) }, _peek = new() { Interval = TimeSpan.FromSeconds(3.2) };
    private Tab? _tab;
    private readonly double _rest;
    private IntPtr _handle;

    public bool IsOpen { get; private set; }

    public NotchWindow(Host host)
    {
        _host = host;
        Title = "Duskbar"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize;
        Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false; FontFamily = Look.Font;
        var p = host.Prefs; var size = p.OpenSize;
        Width = Room * size; Height = Tall * size; Top = 0;
        var middle = SystemParameters.PrimaryScreenWidth / 2; var side = OpenWidth * size / 2 + 40;
        Left = (p.Place == "Left" ? side : p.Place == "Right" ? middle * 2 - side : middle) - Width / 2;
        _rest = p.RestSize / size; _small.LayoutTransform = new ScaleTransform(_rest, _rest);
        _shape.Opacity = p.Opacity; _shape.Lined = p.Outline;
        _leave.Interval = TimeSpan.FromMilliseconds(p.CloseDelay); _peek.Interval = TimeSpan.FromSeconds(p.PeekSeconds);
        _root.LayoutTransform = new ScaleTransform(size, size);
        _shape.Floats = host.Prefs.Shape == "Island";
        RenderOptions.SetBitmapScalingMode(_cover, BitmapScalingMode.HighQuality);
        _shade.Background = new LinearGradientBrush([new(Color.FromArgb(120, 0, 0, 0), 0), new(Color.FromArgb(20, 0, 0, 0), .5), new(Color.FromArgb(95, 0, 0, 0), 1)], 90);

        BuildSmall();
        BuildOpen();
        _body.Children.Add(_flow); _body.Children.Add(_shade); _body.Children.Add(_small); _body.Children.Add(_open);
        if (_shape.Floats) foreach (var e in new FrameworkElement[] { _flow, _shade, _small, _open }) e.Margin = new(0, 8, 0, 0);
        _root.Children.Add(_shape); _root.Children.Add(_body);
        Content = _root;
        _shape.Changed += Crop;

        _body.MouseEnter += (_, _) => { _leave.Stop(); if (!IsOpen && host.Prefs.OpenOn == "Hover") { _enter.Interval = TimeSpan.FromMilliseconds(host.Prefs.OpenDelay + (host.Watch.Front == Front.Maximized ? 150 : 0)); _enter.Start(); } };
        _body.MouseLeave += (_, _) => { _enter.Stop(); if (IsOpen) _leave.Start(); };
        _body.MouseLeftButtonUp += (_, _) => { if (!IsOpen) Open(); };
        _body.MouseRightButtonUp += (_, e) => { e.Handled = true; Shut(); host.OpenSettings("Notch"); };
        _body.MouseWheel += (_, e) => { if (!IsOpen && host.Prefs.WheelVolume) { e.Handled = true; Sound.Level += e.Delta > 0 ? .02 : -.02; Hint($"Volume {Sound.Level * 100:0}%"); } };
        _body.MouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle && !IsOpen && host.Prefs.MiddlePlay) { e.Handled = true; _enter.Stop(); host.Media.PlayPause(); } };
        _enter.Tick += (_, _) => { _enter.Stop(); Open(); };
        _leave.Tick += (_, _) => { if (_body.IsMouseOver || IsKeyboardFocusWithin && IsActive || Mouse.LeftButton == MouseButtonState.Pressed) return; _leave.Stop(); Shut(); };
        _peek.Tick += (_, _) => { _peek.Stop(); _hint = null; Settle(); };
        Deactivated += (_, _) => { if (IsOpen && !_body.IsMouseOver) Shut(); };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Shut(); };

        _body.AllowDrop = true;
        _body.DragEnter += (_, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) { _leave.Stop(); Open("shelf"); } };
        _body.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy | DragDropEffects.Link : DragDropEffects.None; e.Handled = true; };
        _body.DragLeave += (_, _) => _leave.Start();
        _body.Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) ShelfTab.Add(files); _leave.Start(); };

        host.Media.Changed += OnMedia; host.Media.SongChanged += OnSong; host.Watch.FrontChanged += OnFront; host.Watch.Tick += OnTick;
        Closed += (_, _) =>
        {
            host.Media.Changed -= OnMedia; host.Media.SongChanged -= OnSong; host.Watch.FrontChanged -= OnFront; host.Watch.Tick -= OnTick;
            if (_handle != IntPtr.Zero) Native.RemoveClipboardFormatListener(_handle);
            _enter.Stop(); _leave.Stop(); _peek.Stop(); _tab?.Hidden();
        };
        OnMedia(); OnTick();
        var (w, h, r) = Target();
        (_shape.Wide, _shape.High, _shape.Round) = (w, h, r);
        Crop();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        Native.Mark(this, Native.ToolWindow | Native.NoActivate);
        HwndSource.FromHwnd(_handle).AddHook((IntPtr h, int message, IntPtr w, IntPtr l, ref bool handled) => { if (message == 0x31D) _host.Clips.Read(); return IntPtr.Zero; });
        if (_host.IsLive && _host.Prefs.Clipboard) Native.AddClipboardFormatListener(_handle);
    }

    // ---- Resting

    private void BuildSmall()
    {
        _clock.HorizontalAlignment = HorizontalAlignment.Center;
        _title.HorizontalAlignment = HorizontalAlignment.Center; _title.MaxWidth = 230;
        _cover.HorizontalAlignment = HorizontalAlignment.Left; _cover.Margin = new(9, 0, 0, 0);
        _cover.Clip = new RectangleGeometry(new(0, 0, 26, 26), 7, 7);
        _bars.HorizontalAlignment = HorizontalAlignment.Right; _bars.VerticalAlignment = VerticalAlignment.Center; _bars.Margin = new(0, 0, 13, 0);
        _small.HorizontalAlignment = HorizontalAlignment.Center; _small.VerticalAlignment = VerticalAlignment.Top;
        foreach (var e in new UIElement[] { _clock, _title, _cover, _bars }) _small.Children.Add(e);
    }

    private bool HasSong => _host.Media.HasSong && (_host.Media.IsPlaying || _peek.IsEnabled);
    private bool IsSlim => _host.Watch.Front == Front.Maximized && _host.Prefs.Maximized != "Stay" && !_peek.IsEnabled;
    private string? _hint;

    /// <summary>A few words in the resting notch, such as the new volume.</summary>
    internal void Hint(string text) { if (IsOpen) return; _enter.Stop(); _hint = text; _peek.Interval = TimeSpan.FromSeconds(1.2); _peek.Stop(); _peek.Start(); Settle(); }

    private (double W, double H, double R) Target() =>
        IsOpen ? (OpenWidth, _tab?.Height ?? 225, 38 * Curve) : Hides ? (0, 0, 0) : IsSlim ? (150 * _rest, 4, 4) : Rest() is var (w, h, r) ? (w * _rest * (_peek.IsEnabled ? 1 : _host.Prefs.RestWidth), h * _rest, r * _rest * Curve) : default;

    private double Curve => _host.Prefs.Corners;
    private bool Hides => !_peek.IsEnabled && (_host.Prefs.Maximized == "Hide" && _host.Watch.Front == Front.Maximized || _host.Prefs.OnlyMusic && !HasSong);
    private (double W, double H, double R) Rest()
    {
        var p = _host.Prefs;
        if (_hint is not null) return (170, 30, 13);
        if (_peek.IsEnabled || HasSong && p.Middle == "Song") return (330, 34, 15);
        if (HasSong && (p.RestCover || p.RestBars)) return (p.Middle == "Nothing" ? 130 : 224, 34, 15);
        return p.Middle == "Nothing" ? (110, 22, 11) : (130, 28, 13);
    }

    private void Settle()
    {
        var (w, h, r) = Target();
        var pace = _host.Prefs.Speed switch { "Calm" => 1.5, "Quick" => .55, _ => 1 };
        var ms = (int)((IsOpen ? 430 : 330) * pace);
        IEasingFunction ease = IsOpen ? Motion.Spring : Motion.Out;
        Motion.Animate(_shape, NotchShape.WideProperty, w, ms, ease);
        Motion.Animate(_shape, NotchShape.HighProperty, h, ms, ease);
        Motion.Animate(_shape, NotchShape.RoundProperty, r, ms);
        bool hint = _hint is not null, song = HasSong && !hint, peek = _peek.IsEnabled || song && _host.Prefs.Middle == "Song";
        _title.Text = _hint ?? SongText;
        _cover.Visibility = song && _host.Prefs.RestCover && _host.Media.Art is not null ? Visibility.Visible : Visibility.Collapsed;
        _bars.Visibility = song && _host.Prefs.RestBars ? Visibility.Visible : Visibility.Collapsed;
        _title.Visibility = peek ? Visibility.Visible : Visibility.Collapsed;
        _clock.Visibility = !peek && _host.Prefs.Middle != "Nothing" ? Visibility.Visible : Visibility.Collapsed;
        (_small.Width, _small.Height) = IsOpen ? (_small.Width, _small.Height) : (w / _rest, Math.Max(h / _rest, 22));
        _small.IsHitTestVisible = !IsOpen;
        Motion.Animate(_small, OpacityProperty, IsOpen || IsSlim || Hides ? 0 : 1, IsOpen ? 90 : 220);
        _bars.Move(song && _host.Media.IsPlaying && !IsOpen && !IsSlim && !Hides);
        Paint();
    }

    private void Crop() => _body.Clip = _shape.Outline(Room, Tall);

    // ---- Open

    private void BuildOpen()
    {
        foreach (var tab in Tab.Sorted(_host.Prefs.TabOrder).Where(t => !_host.Prefs.HiddenTabs.Contains(t.Id)))
        {
            var icon = Look.Icon(tab.Glyph, 17, Look.Faint);
            var dot = new Border { Width = 4, Height = 4, CornerRadius = new(1), Background = Look.Text, VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 1), Visibility = Visibility.Hidden };
            var cell = new Grid { Width = 33, Height = 34, Background = Look.Clear }; cell.Children.Add(icon); cell.Children.Add(dot);
            var button = Look.Press(cell, tab.Name, () => Pick(tab));
            button.MouseEnter += (_, _) => { if (_tab != tab) icon.Foreground = Look.Dim; };
            button.MouseLeave += (_, _) => { if (_tab != tab) icon.Foreground = Look.Faint; };
            _tabs.Add((tab, button, icon, dot));
            _row.Children.Add(button);
        }
        _row.Children.Add(new Border { Width = 1, Height = 14, Background = Look.Of("#33FFFFFF"), Margin = new(8, 0, 8, 0) });
        if (_host.ShowsGlide)
        {
            var glide = new Image { Source = ShellImage.Get(_host.Glide!, 48), Width = 19, Height = 19, Opacity = .75 }; RenderOptions.SetBitmapScalingMode(glide, BitmapScalingMode.HighQuality);
            var open = Look.Press(new Grid { Width = 33, Height = 34, Background = Look.Clear, Children = { glide } }, "Open Glide", () => { Shut(); _host.OpenGlide(); });
            open.MouseEnter += (_, _) => glide.Opacity = 1; open.MouseLeave += (_, _) => glide.Opacity = .75; _row.Children.Add(open);
        }
        var gear = Look.Icon("\uE713", 17, Look.Faint);
        var set = Look.Press(new Grid { Width = 33, Height = 34, Background = Look.Clear, Children = { gear } }, "Settings", () => { Shut(); _host.OpenSettings("Notch"); });
        set.MouseEnter += (_, _) => gear.Foreground = Look.Text; set.MouseLeave += (_, _) => gear.Foreground = Look.Faint;
        _row.Children.Add(set);
        _row.VerticalAlignment = VerticalAlignment.Top; _row.Margin = new(0, 3, 0, 0);
        _open.Children.Add(_page); _open.Children.Add(_row);
    }

    public void Open(string? id = null)
    {
        if (id is not null || _tab is null || !IsOpen && _host.Prefs.StartOnMusic) Pick(_tabs.FirstOrDefault(t => t.Tab.Id == (id ?? (_host.Prefs.StartOnMusic ? "music" : _host.Prefs.Tab))).Tab ?? _tabs.FirstOrDefault().Tab);
        if (IsOpen) return;
        IsOpen = true;
        _enter.Stop(); _peek.Stop(); _hint = null;
        _open.Visibility = Visibility.Visible;
        Motion.Animate(_open, OpacityProperty, 1, 240);
        _tab?.Shown();
        Settle();
    }

    /// <summary>Opens on a tab from somewhere else, such as the dock, and stays until the pointer has been and gone.</summary>
    public void Toggle(string id)
    {
        if (IsOpen && _tab?.Id == id) { Shut(); return; }
        Open(id);
        _leave.Stop();
    }

    public void Shut()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _leave.Stop();
        Native.Mark(this, Native.NoActivate);
        _tab?.Hidden();
        Motion.Animate(_open, OpacityProperty, 0, 110, done: () => { if (!IsOpen) _open.Visibility = Visibility.Collapsed; });
        Settle();
    }

    private void Pick(Tab? tab)
    {
        if (tab is null || tab == _tab) return;
        _tab?.Hidden();
        _tab = tab;
        foreach (var t in _tabs) { t.Icon.Foreground = t.Tab == tab ? Look.Text : Look.Faint; t.Dot.Visibility = t.Tab == tab ? Visibility.Visible : Visibility.Hidden; }
        _page.Content = tab.View;
        _page.Height = tab.Height - 42;
        Motion.Animate(_page, OpacityProperty, 1, 260, from: 0);
        _host.Prefs.Tab = tab.Id; _host.Save();
        if (IsOpen) { tab.Shown(); Settle(); }
    }

    public void Resettle() { if (IsOpen) { _page.Height = _tab!.Height - 42; Settle(); } }

    public void TakeKeyboard() { Native.Mark(this, 0, Native.NoActivate); Activate(); }

    // ---- News from outside

    private void Paint()
    {
        var on = IsOpen && _tab?.Id == "music" && _host.Prefs.ArtColors && _host.Media.Palette.Length > 0;
        if (on) { _flow.Use(_host.Media.Palette); _flow.Height = _shade.Height = _tab!.Height + 2; }
        Motion.Animate(_flow, OpacityProperty, on ? _host.Prefs.ArtStrength : 0, on ? 420 : 160);
        _flow.Move(on && _host.Media.IsPlaying);
        Motion.Animate(_shade, OpacityProperty, on ? 1 : 0, on ? 420 : 160);
    }

    private string SongText => _host.Media.Artist.Length > 0 ? $"{_host.Media.Title}  {_host.Media.Artist}" : _host.Media.Title;

    private void OnMedia()
    {
        var m = _host.Media;
        _cover.Source = m.Art; _bars.Color = Look.Of(m.Tint);
        Settle();
    }

    private void OnSong()
    {
        if (IsOpen || !_host.Prefs.Announce || !_host.Media.IsPlaying || _host.Watch.Front == Front.Fullscreen) return;
        _hint = null; _peek.Interval = TimeSpan.FromSeconds(_host.Prefs.PeekSeconds); _peek.Stop(); _peek.Start(); Settle();
    }

    internal void OnFront()
    {
        if (_host.Watch.Front == Front.Fullscreen) { if (IsOpen) Shut(); Visibility = Visibility.Hidden; return; }
        Visibility = Visibility.Visible;
        Settle();
    }

    private void OnTick()
    {
        var now = WidgetsTab.Left ?? Look.Time(DateTime.Now); // a running focus timer takes the clock's place
        if (_clock.Text != now) _clock.Text = now;
    }

    internal UIElement Picture => _root;
}

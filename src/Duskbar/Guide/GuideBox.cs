// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Duskbar.UI;

namespace Duskbar.Notch;

/// <summary>The small box above the dock: ask by typing or talking, and read what the AI says.</summary>
internal sealed class GuideBox : Window
{
    private const double Wide = 460;
    private readonly Host _host;
    private readonly Guide _guide;
    private readonly TextBox _ask;
    private readonly TextBlock _status = Look.Say("", 12.5, Look.Dim), _line = Look.Say("", 14.5);
    private readonly Border _dot = new() { Width = 8, Height = 8, CornerRadius = new(4), Margin = new(2, 1, 9, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _mic, _sound, _next, _key;
    private readonly Border _card;
    private IntPtr _before;
    private bool _aside;

    public GuideBox(Host host, Guide guide)
    {
        _host = host; _guide = guide;
        Title = "Duskbar Guide"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Topmost = true; FontFamily = Look.Font;
        Width = Wide; SizeToContent = SizeToContent.Height;
        _ask = Look.Field("What do you want to do?", t => { if (t.Length == 0) return; _ask!.Clear(); _guide.Ask(t); GiveBack(); }); _ask.Height = 40; _ask.MaxLength = 1000;
        AutomationProperties.SetName(_ask, "What do you want to do?");
        _mic = Look.IconButton("\uE720", "Talk", () => { _guide.Listen(!_guide.IsListening); if (_guide.IsListening) GiveBack(); }, 16, 40);
        var send = Look.IconButton("\uE724", "Ask", () => { var t = _ask.Text.Trim(); if (t.Length == 0) return; _ask.Clear(); _guide.Ask(t); GiveBack(); }, 15, 40);
        _sound = Look.IconButton("\uE767", "Voice", () => { host.Prefs.GuideSpeaks = !host.Prefs.GuideSpeaks; if (!host.Prefs.GuideSpeaks) guide.Hush(); host.Save(); Draw(); }, 14, 30, Look.Dim);
        var more = Look.IconButton("\uE713", "Guide settings", () => host.OpenSettings("Live help"), 14, 30, Look.Dim);
        var close = Look.IconButton("\uE8BB", "Stop and close", Close, 11, 30, Look.Dim);
        _next = Look.Pill("Done, what's next?", () => { _guide.Next(); GiveBack(); }); _next.HorizontalAlignment = HorizontalAlignment.Left; _next.Margin = new(0, 0, 0, 12);
        _key = Look.Pill("Set up an AI", () => host.OpenSettings("Live help"), true); _key.HorizontalAlignment = HorizontalAlignment.Left; _key.Margin = new(0, 0, 0, 12);
        _line.TextWrapping = TextWrapping.Wrap; _line.TextTrimming = TextTrimming.None; _line.Margin = new(2, 6, 2, 14); _line.LineHeight = 20;
        AutomationProperties.SetLiveSetting(_line, AutomationLiveSetting.Polite);

        var top = new DockPanel { Margin = new(0, 0, -6, 4) };
        foreach (var b in new[] { close, more, _sound }) { DockPanel.SetDock(b, Dock.Right); top.Children.Add(b); }
        DockPanel.SetDock(_dot, Dock.Left); top.Children.Add(_dot); top.Children.Add(_status);
        var foot = new DockPanel(); DockPanel.SetDock(send, Dock.Right); DockPanel.SetDock(_mic, Dock.Right); send.Margin = new(4, 0, 0, 0); _mic.Margin = new(6, 0, 0, 0);
        foot.Children.Add(send); foot.Children.Add(_mic); foot.Children.Add(_ask);
        _card = new() { Background = Look.Back, BorderBrush = Look.Edge, BorderThickness = new(1), CornerRadius = new(20), Padding = new(16, 10, 14, 14), Child = new StackPanel { Children = { top, new ScrollViewer { Content = _line, MaxHeight = 170, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, _next, _key, foot } } };
        Content = _card;
        top.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) { _aside = true; DragMove(); } };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
        SizeChanged += (_, _) => Place();
        guide.Changed += Draw;
        Closed += (_, _) => { guide.Changed -= Draw; guide.Stop(); };
        Draw();
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Native.Mark(this, Native.ToolWindow); Guide.Unseen(this); }

    public void Open()
    {
        if (_guide.State == GuideState.Off && Ai.Chosen(_host.Prefs).Missing() is not null) _guide.Welcome();
        _before = Native.GetForegroundWindow();
        Show(); Place(); WinKey.Front(new WindowInteropHelper(this).Handle); Activate(); _ask.Focus();
    }

    /// <summary>The page the question is about comes to the front again.</summary>
    private void GiveBack() { if (_before != IntPtr.Zero && Native.IsWindow(_before) && !Native.IsIconic(_before)) Native.SetForegroundWindow(_before); }

    /// <summary>Above the dock, unless the thing to click is under it.</summary>
    private void Place()
    {
        if (_aside && _guide.Target.IsEmpty || !IsLoaded) return;
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; double w = SystemParameters.PrimaryScreenWidth, h = SystemParameters.PrimaryScreenHeight;
        var bottom = h - (_host.Prefs.Dock ? 74 * _host.Prefs.DockSize : 48) - 8;
        Rect At(double x, double y) => new(x, y, Wide, ActualHeight);
        var t = _guide.Target; if (!t.IsEmpty) { t = new(t.X / dpi, t.Y / dpi, t.Width / dpi, t.Height / dpi); t.Inflate(30, 60); }
        var now = new Rect(Left, Top + (Top + ActualHeight > bottom ? bottom - Top - ActualHeight : 0), Wide, ActualHeight);
        if (_aside && !now.IntersectsWith(t)) return;
        var spot = new[] { At((w - Wide) / 2, bottom - ActualHeight), At(w - Wide - 24, bottom - ActualHeight), At(24, bottom - ActualHeight), At(w - Wide - 24, 70) }.FirstOrDefault(r => t.IsEmpty || !r.IntersectsWith(t));
        if (spot.Width > 0) (Left, Top, _aside) = (spot.X, spot.Y, false);
    }

    private void Draw()
    {
        var g = _guide; var ai = g.Ai;
        var on = g.State != GuideState.Off;
        _status.Text = g.State switch
        {
            GuideState.Joining => $"Connecting to {ai.Name}…",
            GuideState.On when g.IsPaused => "Paused while your passwords are open",
            GuideState.On when g.IsThinking => "Looking…",
            GuideState.On => ai.IsLive ? $"{ai.Name} is watching your screen live" : $"{ai.Name} looks after each click",
            _ => ai.IsHere ? "Live help. Your screen stays on this PC" : $"Live help. Shows your screen to {ai.Maker} while it helps",
        };
        _dot.Background = !on ? Look.Faint : g.IsPaused || g.State == GuideState.Joining ? Look.Of("#FFC83D") : Look.Red;
        var text = g.Trouble ?? (g.Line.Trim().Length > 0 ? g.Line.Trim() : g.Heard.Trim().Length > 0 ? $"“{g.Heard.Trim()}”" : g.IsListening ? "I'm listening. Say what you want to do." : "");
        _line.Text = text; _line.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _line.Foreground = g.Trouble is null || !on && ai.Missing() is not null ? Look.Text : Look.Of("#FFB4A8");
        _next.Visibility = g.State == GuideState.On && g.Line.Length > 0 && g.Trouble is null ? Visibility.Visible : Visibility.Collapsed;
        _key.Visibility = !on && g.Trouble is not null && ai.Missing() is not null ? Visibility.Visible : Visibility.Collapsed;
        _mic.Background = g.IsListening ? Look.Accent : Look.Clear; ((TextBlock)_mic.Content).Foreground = g.IsListening ? Look.OnAccent : Look.Text; AutomationProperties.SetName(_mic, g.IsListening ? "Stop listening" : "Talk");
        ((TextBlock)_sound.Content).Text = _host.Prefs.GuideSpeaks ? "\uE767" : "\uE74F"; AutomationProperties.SetName(_sound, _host.Prefs.GuideSpeaks ? "Turn the voice off" : "Turn the voice on");
        Place();
    }

    internal UIElement Picture => _card;
}

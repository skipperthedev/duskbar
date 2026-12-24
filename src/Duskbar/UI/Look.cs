// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;

namespace Duskbar.Notch;

/// <summary>The colours and small parts both the notch and the dock are made of.</summary>
internal static class Look
{
    public static readonly FontFamily Font = new("Segoe UI Variable Display, Segoe UI"), Icons = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static Brush Back = null!, Card = null!, CardHover = null!, Edge = null!, Accent = null!, OnAccent = null!;
    public static readonly Brush Text = Of("#F2F1EE"), Dim = Of("#A3A29F"), Faint = Of("#6E6D6B"), Red = Of("#FF6B6B"), Clear = Brushes.Transparent;
    /// <summary>One theme: the darkest shade first, then each layer above it.</summary>
    public sealed record Theme(string Name, string Side, string Window, string Group, string Hover, string Line, string Thumb, string Track, string Sheet, string Accent);
    public static readonly Theme[] Themes =
    [
        new("Black", "#070707", "#0B0B0B", "#181818", "#232323", "#262626", "#2E2E2E", "#3A3A3A", "#1C1C1C", "#F2F1EE"),
        new("Graphite", "#222327", "#26272B", "#313238", "#3B3C43", "#3F4048", "#565762", "#4B4C55", "#34353B", "#FFC83D"),
        new("Midnight", "#080B14", "#0C101C", "#161C2D", "#20283D", "#232B40", "#2C3650", "#38435F", "#1A2134", "#8AB4FF"),
        new("Forest", "#070D0A", "#0B130F", "#14211A", "#1D2E25", "#203128", "#294035", "#355043", "#182820", "#7FD6A0"),
        new("Wine", "#0F0709", "#160B0E", "#251418", "#341D23", "#362026", "#472A32", "#583640", "#2B181D", "#FF8FA3"),
        new("Mocha", "#0F0B08", "#16110D", "#241C16", "#322821", "#342A22", "#44372D", "#544539", "#2A211A", "#E6B98A"),
        new("Violet", "#0B0811", "#110D1A", "#1E182C", "#2A223D", "#2D2541", "#3A3054", "#483D66", "#231C33", "#B69CFF"),
        new("Slate", "#0D1113", "#13181B", "#1F272B", "#2A3439", "#2C373C", "#38464C", "#46565D", "#242D32", "#8FD3E0"),
    ];
    public static Theme Now = Themes[0];

    public static Brush Of(string color) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); b.Freeze(); return b; }
    public static Brush Of(Color color) { var b = new SolidColorBrush(color); b.Freeze(); return b; }

    public static void Use(Prefs prefs)
    {
        Now = Themes.FirstOrDefault(t => t.Name == prefs.Theme) ?? Themes[0];
        (Back, Card, CardHover, Edge) = (Of(Now.Window), Of(Now.Sheet), Of(Now.Thumb), Of(Now.Line));
        try { Accent = Of(prefs.Accent); } catch (FormatException) { Accent = Text; }
        var c = ((SolidColorBrush)Accent).Color;
        OnAccent = Of(.3 * c.R + .59 * c.G + .11 * c.B > 128 ? "#101010" : "#FFFFFF");
    }

    public static TextBlock Say(string text, double size = 13, Brush? color = null, bool bold = false) =>
        new() { Text = text, FontSize = size, Foreground = color ?? Text, FontFamily = Font, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Medium, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };

    public static TextBlock Icon(string glyph, double size = 16, Brush? color = null) =>
        new() { Text = glyph, FontSize = size, Foreground = color ?? Text, FontFamily = Icons, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };

    private static readonly ControlTemplate Face = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="Button" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Border x:Name="B" Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="{Binding Tag, RelativeSource={RelativeSource TemplatedParent}}" Padding="{TemplateBinding Padding}">
            <ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="{TemplateBinding VerticalContentAlignment}"/>
          </Border>
          <ControlTemplate.Triggers><Trigger Property="IsPressed" Value="True"><Setter TargetName="B" Property="Opacity" Value=".7"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    /// <summary>Anything that can be pressed. The name is what screen readers say.</summary>
    public static Button Press(object content, string name, Action click, Brush? back = null, Brush? hover = null, double radius = 8, string? tip = null)
    {
        var b = new Button { Content = content, Template = Face, Tag = new CornerRadius(radius), Background = back ?? Clear, BorderThickness = new(0), Padding = new(0), Focusable = false, FocusVisualStyle = null, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(b, name);
        b.Click += (_, e) => { e.Handled = true; click(); };
        var rest = b.Background;
        if (hover is not null) { b.MouseEnter += (_, _) => { rest = b.Background; b.Background = hover; }; b.MouseLeave += (_, _) => { if (b.Background == hover) b.Background = rest; }; }
        if (tip is not null) Tip(b, tip);
        return b;
    }

    public static Button IconButton(string glyph, string name, Action click, double size = 16, double box = 32, Brush? color = null) =>
        Sized(Press(Icon(glyph, size, color), name, click, Clear, CardHover, box / 2.6, name), box, box);

    public static Button Pill(string text, Action click, bool strong = false, string? glyph = null)
    {
        object content = Say(text, 13, strong ? OnAccent : Text);
        if (glyph is not null) { var row = new StackPanel { Orientation = Orientation.Horizontal }; var i = Icon(glyph, 13, strong ? OnAccent : Text); i.Margin = new(0, 1, 8, 0); row.Children.Add(i); row.Children.Add((UIElement)content); content = row; }
        var b = Press(content, text, click, strong ? Accent : Card, strong ? null : CardHover, 16);
        b.Height = 32; b.Padding = new(14, 0, 14, 1);
        return b;
    }

    public static T Sized<T>(T e, double w, double h) where T : FrameworkElement { e.Width = w; e.Height = h; return e; }
    public static T At<T>(T e, double x, double y) where T : UIElement { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }

    public static void Tip(FrameworkElement on, string text)
    {
        on.ToolTip = new ToolTip
        {
            Placement = System.Windows.Controls.Primitives.PlacementMode.Top, VerticalOffset = -6, HasDropShadow = false, Template = TipFace, Content = text, Background = Card, BorderBrush = CardHover,
        };
        ToolTipService.SetInitialShowDelay(on, 350);
    }

    private static readonly ControlTemplate TipFace = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="ToolTip" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
          <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="10" Padding="12,6,12,7">
            <TextBlock Text="{TemplateBinding Content}" Foreground="#F2F1EE" FontFamily="Segoe UI Variable Display, Segoe UI" FontWeight="SemiBold" FontSize="12.5" MaxWidth="320" TextTrimming="CharacterEllipsis"/>
          </Border>
        </ControlTemplate>
        """);

    /// <summary>Text typed into the notch: the window has to take the keyboard first, which it otherwise never does.</summary>
    public static TextBox Field(string hint, Action<string> done, Action<string>? typing = null)
    {
        var box = new TextBox { Background = Card, Foreground = Text, CaretBrush = Text, BorderThickness = new(0), FontFamily = Font, FontSize = 13, Padding = new(12, 0, 12, 0), Height = 34, VerticalContentAlignment = VerticalAlignment.Center, Tag = hint, Template = FieldFace };
        AutomationProperties.SetName(box, hint);
        box.PreviewMouseDown += (_, _) => { if (Window.GetWindow(box) is NotchWindow w) w.TakeKeyboard(); box.Focus(); };
        box.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; done(box.Text.Trim()); } };
        if (typing is not null) box.TextChanged += (_, _) => typing(box.Text.Trim());
        return box;
    }

    private static readonly ControlTemplate FieldFace = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate TargetType="TextBox" xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Border Background="{TemplateBinding Background}" CornerRadius="12">
            <Grid>
              <TextBlock x:Name="Hint" Text="{TemplateBinding Tag}" Foreground="#8A8987" Margin="14,0" VerticalAlignment="Center" Visibility="Collapsed" IsHitTestVisible="False"/>
              <ScrollViewer x:Name="PART_ContentHost" VerticalAlignment="Center"/>
            </Grid>
          </Border>
          <ControlTemplate.Triggers><Trigger Property="Text" Value=""><Setter TargetName="Hint" Property="Visibility" Value="Visible"/></Trigger></ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    /// <summary>The time the way the user reads it.</summary>
    public static string Time(DateTime t, bool seconds = false) => Host.Now.Prefs.Hours switch { "12" => t.ToString(seconds ? "h:mm:ss tt" : "h:mm tt"), "24" => t.ToString(seconds ? "HH:mm:ss" : "HH:mm"), _ => t.ToString(seconds ? "T" : "t") };

    public static string Ago(DateTime time)
    {
        var gone = DateTime.Now - time;
        return gone.TotalMinutes < 1 ? "now" : gone.TotalHours < 1 ? $"{(int)gone.TotalMinutes} min" : gone.TotalDays < 1 ? $"{(int)gone.TotalHours} h" : $"{(int)gone.TotalDays} d";
    }
}

/// <summary>The black shape itself. Its top corners curve outward into the screen's edge, like a notch.</summary>
internal sealed class NotchShape : FrameworkElement
{
    private static DependencyProperty Make(string name, double start) => DependencyProperty.Register(name, typeof(double), typeof(NotchShape),
        new FrameworkPropertyMetadata(start, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((NotchShape)d).Changed?.Invoke()));
    public static readonly DependencyProperty WideProperty = Make(nameof(Wide), 100), HighProperty = Make(nameof(High), 30), RoundProperty = Make(nameof(Round), 12);
    public double Wide { get => (double)GetValue(WideProperty); set => SetValue(WideProperty, value); }
    public double High { get => (double)GetValue(HighProperty); set => SetValue(HighProperty, value); }
    public double Round { get => (double)GetValue(RoundProperty); set => SetValue(RoundProperty, value); }
    public bool Floats { get; set; }
    public bool Lined { get; set; }
    private static readonly Pen Line = Frozen();
    private static Pen Frozen() { var p = new Pen(Look.Of("#3D3D3D"), 1.2); p.Freeze(); return p; }
    /// <summary>Grows from the bottom edge instead, for the dock.</summary>
    public bool Upside { get; set; }
    public event Action? Changed;

    public Geometry Outline(double width, double height, bool flares = true)
    {
        double w = Math.Max(0, Wide), h = Math.Max(0, High), left = (width - w) / 2, right = left + w, r = Math.Min(Round, Math.Min(h / 2, w / 2));
        if (Floats) { var top = Upside ? height - h - 8 : 8; var box = new RectangleGeometry(new(left, top, w, h), r, r); box.Freeze(); return box; }
        double f = flares ? Math.Min(14, h - r) : 0, edge = Upside ? height : 0, d = Upside ? -1 : 1;
        SweepDirection turn = Upside ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, back = Upside ? SweepDirection.Clockwise : SweepDirection.Counterclockwise;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            c.BeginFigure(new(left - f, edge), true, true);
            c.ArcTo(new(left, edge + d * f), new(f, f), 0, false, turn, true, true);
            c.LineTo(new(left, edge + d * (h - r)), true, true);
            c.ArcTo(new(left + r, edge + d * h), new(r, r), 0, false, back, true, true);
            c.LineTo(new(right - r, edge + d * h), true, true);
            c.ArcTo(new(right, edge + d * (h - r)), new(r, r), 0, false, back, true, true);
            c.LineTo(new(right, edge + d * f), true, true);
            c.ArcTo(new(right + f, edge), new(f, f), 0, false, turn, true, true);
        }
        g.Freeze();
        return g;
    }

    protected override void OnRender(DrawingContext dc) => dc.DrawGeometry(Look.Back, Lined ? Line : null, Outline(ActualWidth, ActualHeight));
}

/// <summary>Four little bars that move while music plays.</summary>
internal sealed class Bars : FrameworkElement
{
    private readonly System.Windows.Threading.DispatcherTimer _timer = new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(110) };
    private double _t;
    public Brush Color = Look.Text;
    public Bars() { Width = 22; Height = 16; _timer.Tick += (_, _) => { _t += .55; InvalidateVisual(); }; IsVisibleChanged += (_, _) => Move(_on); }
    private bool _on;
    public void Move(bool on) { _on = on; if (on && IsVisible && Duskbar.UI.Motion.Enabled && Host.Now.Prefs.Bars) _timer.Start(); else { _timer.Stop(); InvalidateVisual(); } }

    protected override void OnRender(DrawingContext dc)
    {
        for (var i = 0; i < 4; i++)
        {
            var h = _timer.IsEnabled ? 4 + 6 * (1 + Math.Sin(_t * (1 + i * .37) + i * 1.9)) : 4;
            dc.DrawRoundedRectangle(Color, null, new(i * 6, (16 - h) / 2, 3.5, h), 1.75, 1.75);
        }
    }
}

/// <summary>The song's progress: a wave up to now, a plain line after it.</summary>
internal sealed class Wave : FrameworkElement
{
    private readonly System.Windows.Threading.DispatcherTimer _timer = new(System.Windows.Threading.DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(50) };
    private double _phase, _swell;
    public Func<double> Part = () => 0;
    public Func<bool> IsMoving = () => false;
    public Action<double>? Pick;
    public Brush Color = Look.Text;
    private static readonly Brush Rest = Look.Of("#4DFFFFFF");

    public Wave()
    {
        Height = 22; Cursor = System.Windows.Input.Cursors.Hand;
        _timer.Tick += (_, _) => { var moving = IsMoving(); _phase += moving ? .16 : 0; _swell += ((moving ? 1 : 0) - _swell) * .2; InvalidateVisual(); };
        IsVisibleChanged += (_, _) => { if (IsVisible) { _swell = IsMoving() ? 1 : 0; _timer.Start(); } else _timer.Stop(); };
        MouseLeftButtonUp += (_, e) => Pick?.Invoke(Polyfill.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1));
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (!Host.Now.Prefs.MusicWave) _swell = 0;
        double w = ActualWidth, y = Height / 2, now = Polyfill.Clamp(Part(), 0, 1) * w;
        dc.DrawRectangle(Brushes.Transparent, null, new(0, 0, w, Height));
        if (now + 8 < w) dc.DrawRoundedRectangle(Rest, null, new(now + 8, y - 1.5, w - now - 8, 3), 1.5, 1.5);
        if (now > 6)
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(new(0, y + Height_(0)), false, false); for (double x = 3; x < now - 5; x += 3) c.LineTo(new(x, y + Height_(x)), true, true); }
            g.Freeze();
            dc.DrawGeometry(null, new Pen(Color, 3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, g);
        }
        dc.DrawRoundedRectangle(Look.Text, null, new(now - 2, y - 8, 4, 16), 2, 2);
        double Height_(double x) => Math.Sin(x / 5.6 - _phase * 2) * 3.4 * _swell * Math.Min(1, x / 12);
    }
}

/// <summary>A thin slider for volume.</summary>
internal sealed class Level : FrameworkElement
{
    private double _value;
    public double Value { get => _value; set { _value = Polyfill.Clamp(value, 0, 1); InvalidateVisual(); } }
    public Action<double>? Moved;
    public double Thick = 4;
    private static readonly Brush Rest = Look.Of("#33FFFFFF");

    public Level()
    {
        Height = 18; Cursor = System.Windows.Input.Cursors.Hand; Focusable = true;
        KeyDown += (_, e) => { var way = e.Key is System.Windows.Input.Key.Right ? 1 : e.Key is System.Windows.Input.Key.Left ? -1 : 0; if (way != 0) { e.Handled = true; Value += way * .04; Moved?.Invoke(Value); } };
        MouseLeftButtonDown += (_, e) => { CaptureMouse(); To(e.GetPosition(this).X); };
        MouseMove += (_, e) => { if (IsMouseCaptured) To(e.GetPosition(this).X); };
        MouseLeftButtonUp += (_, _) => ReleaseMouseCapture();
        MouseWheel += (_, e) => { if (!Wheel) return; e.Handled = true; Value += e.Delta > 0 ? .04 : -.04; Moved?.Invoke(Value); };
    }

    /// <summary>Off on pages that scroll, so scrolling past never changes a setting.</summary>
    public bool Wheel = true;

    private void To(double x) { Value = x / ActualWidth; Moved?.Invoke(Value); }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
        double y = (Height - Thick) / 2, r = Thick / 2;
        dc.DrawRoundedRectangle(Rest, null, new(0, y, ActualWidth, Thick), r, r);
        if (Value > 0) dc.DrawRoundedRectangle(Look.Text, null, new(0, y, Math.Max(Thick, ActualWidth * Value), Thick), r, r);
    }
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Duskbar.UI;

/// <summary>A line in a settings group: title, optional note, and a control on the right.</summary>
public class Row : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(Row));
    public static readonly DependencyProperty NoteProperty = DependencyProperty.Register(nameof(Note), typeof(string), typeof(Row));
    public static readonly DependencyProperty FirstProperty = DependencyProperty.Register(nameof(First), typeof(bool), typeof(Row));
    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Note { get => (string?)GetValue(NoteProperty); set => SetValue(NoteProperty, value); }
    /// <summary>The first row of a group has no divider above it.</summary>
    public bool First { get => (bool)GetValue(FirstProperty); set => SetValue(FirstProperty, value); }
}

/// <summary>An on/off switch whose knob springs across.</summary>
public sealed class Toggle : ToggleButton
{
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Pressed(this, OnClick);

    private readonly TranslateTransform _move = new();
    private FrameworkElement? _on;

    public override void OnApplyTemplate()
    {
        if (GetTemplateChild("Knob") is FrameworkElement knob) knob.RenderTransform = _move;
        _on = GetTemplateChild("On") as FrameworkElement;
        Show(0);
    }

    protected override void OnChecked(RoutedEventArgs e) { base.OnChecked(e); Show(IsVisible ? 460 : 0); }
    protected override void OnUnchecked(RoutedEventArgs e) { base.OnUnchecked(e); Show(IsVisible ? 460 : 0); }

    private void Show(int ms)
    {
        var on = IsChecked == true;
        Motion.Animate(_move, TranslateTransform.XProperty, on ? 16 : 0, ms, Motion.Spring);
        if (_on is not null) Motion.Animate(_on, OpacityProperty, on ? 1 : 0, ms / 3);
    }
}

/// <summary>Side-by-side choices with a thumb that slides to the chosen one.</summary>
public sealed class Segmented : ListBox
{
    private readonly TranslateTransform _move = new();
    private FrameworkElement? _thumb;

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _thumb = GetTemplateChild("SelectionThumb") as FrameworkElement;
        if (_thumb is not null) _thumb.RenderTransform = _move;
    }

    protected override Size ArrangeOverride(Size size) { var s = base.ArrangeOverride(size); Place(s.Width, 0); return s; }
    protected override void OnSelectionChanged(SelectionChangedEventArgs e) { base.OnSelectionChanged(e); Place(ActualWidth, IsVisible ? 480 : 0); }

    private void Place(double width, int ms)
    {
        if (_thumb is null || Items.Count == 0 || width <= 4) return;
        var each = (width - 4) / Items.Count;
        _thumb.Width = each;
        _thumb.Visibility = SelectedIndex < 0 ? Visibility.Hidden : Visibility.Visible;
        if (ms == 0 && _move.HasAnimatedProperties && Math.Abs(_lastWidth - width) < .5) return; // a slide is already on its way
        _lastWidth = width;
        Motion.Animate(_move, TranslateTransform.XProperty, Math.Max(0, SelectedIndex) * each, ms, Motion.Spring);
    }

    private double _lastWidth;
}

/// <summary>Asks once by changing itself: the first click arms it, a second within three seconds goes through.</summary>
public sealed class ConfirmButton : Button
{
    public static readonly DependencyProperty IsArmedProperty = DependencyProperty.Register(nameof(IsArmed), typeof(bool), typeof(ConfirmButton));
    public static readonly DependencyProperty ArmedContentProperty = DependencyProperty.Register(nameof(ArmedContent), typeof(object), typeof(ConfirmButton));
    public bool IsArmed { get => (bool)GetValue(IsArmedProperty); set => SetValue(IsArmedProperty, value); }
    public object? ArmedContent { get => GetValue(ArmedContentProperty); set => SetValue(ArmedContentProperty, value); }

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };

    public ConfirmButton() => _timer.Tick += (_, _) => Disarm();

    protected override void OnClick()
    {
        if (!IsArmed) { IsArmed = true; _timer.Start(); return; }
        Disarm();
        base.OnClick();
    }

    private void Disarm() { _timer.Stop(); IsArmed = false; }
}

/// <summary>Glide's DPI ruler as a read-out: the scale slides under a fixed needle.</summary>
public sealed class Gauge : FrameworkElement
{
    private const double Spacing = 9;
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(Gauge), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public Gauge()
    {
        Height = 52;
        ClipToBounds = true;
        OpacityMask = new LinearGradientBrush([new(Colors.Transparent, 0), new(Colors.Black, .25), new(Colors.Black, .75), new(Colors.Transparent, 1)], 0);
    }

    public void RollTo(double value) => Motion.Animate(this, ValueProperty, value, 900, Motion.Spring);

    protected override void OnRender(DrawingContext dc)
    {
        Brush Get(string name) => (Brush)FindResource(name);
        dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize)); // keeps the fade centered on the needle
        double center = ActualWidth / 2, dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface((FontFamily)FindResource("NumberFont"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        for (var i = Math.Max(0, (int)(Value - center / Spacing) - 1); i <= Value + center / Spacing + 1; i++)
        {
            double offset = i - Value, x = center + offset * Spacing;
            var major = i % 10 == 0;
            dc.DrawRoundedRectangle(Get(major ? "Muted" : "Track"), null, new(x - .75, 2, 1.5, (major ? 20 : 11) + 8 * Math.Exp(-offset * offset / 5)), .75, .75);
            if (!major) continue;
            var text = new FormattedText(i.ToString(), System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 11, Get("Muted"), dpi);
            dc.DrawText(text, new(x - text.Width / 2, 36));
        }
        dc.DrawRoundedRectangle(Get("Accent"), null, new(center - 1.5, 0, 3, 32), 1.5, 1.5);
    }
}

/// <summary>The four corner marks of a viewfinder. They close in when there's nothing left to clear.</summary>
public sealed class Finder : FrameworkElement
{
    public static readonly DependencyProperty InsetProperty = DependencyProperty.Register(nameof(Inset), typeof(double), typeof(Finder), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Inset { get => (double)GetValue(InsetProperty); set => SetValue(InsetProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        const double arm = 20;
        var pen = new Pen((Brush)FindResource("Muted"), 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        double l = Inset * 2 + 1, t = Inset + 1, r = ActualWidth - l, b = ActualHeight - t;
        foreach (var (x, y, dx, dy) in new[] { (l, t, 1, 1), (r, t, -1, 1), (l, b, 1, -1), (r, b, -1, -1) })
        {
            var g = new StreamGeometry();
            using (var c = g.Open()) { c.BeginFigure(new(x, y + dy * arm), false, false); c.LineTo(new(x, y), true, true); c.LineTo(new(x + dx * arm, y), true, true); }
            dc.DrawGeometry(null, pen, g);
        }
    }
}

/// <summary>A tick box that also works from a screen reader.</summary>
public sealed class Tick : CheckBox
{
    protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer() => new Pressed(this, OnClick);
}

/// <summary>WPF flips a switch for a screen reader without telling the program. This presses it the way the mouse does.</summary>
internal sealed class Pressed(ToggleButton owner, Action press) : System.Windows.Automation.Peers.ToggleButtonAutomationPeer(owner), System.Windows.Automation.Provider.IToggleProvider
{
    protected override string GetClassNameCore() => "Button";
    void System.Windows.Automation.Provider.IToggleProvider.Toggle()
    {
        if (!IsEnabled()) throw new System.Windows.Automation.ElementNotEnabledException();
        Owner.Dispatcher.BeginInvoke(press);
    }
}

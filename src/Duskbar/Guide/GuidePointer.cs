// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Duskbar.UI;
using Path = System.Windows.Shapes.Path;

namespace Duskbar.Notch;

/// <summary>
/// The virtual cursor with its few words, and a ring around the thing to click. Two small windows that let every click through.
/// Moving a small window costs far less than drawing over the whole screen.
/// </summary>
internal sealed class GuidePointer : Window
{
    private const double Wide = 420, High = 160, Tip = 150, TipY = 66;
    private readonly Path _arrow = new() { Data = Geometry.Parse("M0,0 L0,21 L5.6,16.2 L9.6,25 L13.6,23.2 L9.7,14.7 L17,14.2 Z"), StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
    private readonly Border _bubble = new() { CornerRadius = new(13), Padding = new(12, 6, 12, 7), MaxWidth = Wide - Tip - 16, BorderThickness = new(1) };
    private readonly TextBlock _text = Look.Say("", 13, null, true);
    private readonly TranslateTransform _shake = new();
    private readonly Canvas _all = new();
    private readonly Ring _ring = new();
    private double _x, _y, _fromX, _fromY, _toX, _toY, _dpi = 1;
    private Rect _box;
    private DateTime _began;
    private bool _moving, _shown;

    /// <summary>The ring lives in its own window, sized to the button.</summary>
    private sealed class Ring : Window
    {
        public readonly Border Line = new() { BorderThickness = new(3) };
        public Ring() { Title = "Duskbar ring"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false; Width = Height = 10; Left = Top = -4000; Content = Line; }
        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Native.Mark(this, Native.ToolWindow | Native.NoActivate | Native.ClickThrough); Guide.Unseen(this); }
    }

    public GuidePointer()
    {
        Title = "Duskbar pointer"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ShowInTaskbar = false; ShowActivated = false; Topmost = true; ResizeMode = ResizeMode.NoResize; IsHitTestVisible = false; FontFamily = Look.Font;
        Width = Wide; Height = High; Left = Top = -4000;
        _text.TextWrapping = TextWrapping.Wrap; _text.TextTrimming = TextTrimming.None; // the words are the help, so never cut them
        _bubble.Child = _text; _all.RenderTransform = _shake;
        _all.Children.Add(_arrow); _all.Children.Add(_bubble); Content = _all;
        Closed += (_, _) => { CompositionTarget.Rendering -= Step; _ring.Close(); };
    }

    protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); Native.Mark(this, Native.ToolWindow | Native.NoActivate | Native.ClickThrough); Guide.Unseen(this); }

    private void Paint(Brush color, Brush on)
    {
        _arrow.Fill = color; _arrow.Stroke = on; _bubble.Background = Look.Card; _bubble.BorderBrush = Look.CardHover; _ring.Line.BorderBrush = color;
    }

    /// <summary>Glides from the real mouse, or from where it was, to the middle of this box in screen pixels.</summary>
    public void Go(Rect box, string words)
    {
        if (!_shown) { _ring.Show(); Show(); _shown = true; _dpi = VisualTreeHelper.GetDpi(this).DpiScaleX; Native.GetCursorPos(out var m); (_x, _y) = (m.X, m.Y); }
        Paint(Look.Accent, Look.OnAccent); _text.Text = words; Fade(false); _ring.Opacity = 0;
        Aim(box); (_fromX, _fromY, _began) = (_x, _y, DateTime.UtcNow);
        if (!_moving) { _moving = true; CompositionTarget.Rendering += Step; }
    }

    /// <summary>The words stay on the screen, whichever side the button is on.</summary>
    private void Aim(Rect box)
    {
        _box = box; var (w, h) = Eyes.Screen;
        // On a wide field the middle hides what is typed, so the tip rests nearer its end.
        (_toX, _toY) = (box.X + Math.Min(box.Width * .5, Math.Max(box.Width - 40 * _dpi, box.Width * .5)), box.Y + box.Height * (box.Height > 60 * _dpi ? .5 : .62));
        bool left = _toX > w - 200 * _dpi, up = _toY > h - 90 * _dpi;
        Look.At(_arrow, Tip, TipY);
        _bubble.MaxWidth = left ? Tip - 8 : Wide - Tip - 20;
        _bubble.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        Look.At(_bubble, left ? Tip - 8 - Math.Min(_bubble.DesiredSize.Width, Tip - 8) : Tip + 18, up ? Math.Max(0, TipY + 2 - _bubble.DesiredSize.Height) : TipY + 24);
    }

    private void Step(object? s, EventArgs e)
    {
        var t = Motion.Enabled ? Math.Min(1, (DateTime.UtcNow - _began).TotalMilliseconds / 620) : 1;
        var k = 1 - Math.Pow(1 - t, 3); var bend = Math.Sin(t * Math.PI) * Math.Min(60, Math.Abs(_toX - _fromX) * .08);
        Place(_fromX + (_toX - _fromX) * k, _fromY + (_toY - _fromY) * k - bend);
        if (t < 1) return;
        CompositionTarget.Rendering -= Step; _moving = false; Encircle(true);
    }

    private void Place(double x, double y)
    {
        (_x, _y) = (x, y);
        Native.SetWindowPos(new WindowInteropHelper(this).Handle, (IntPtr)(-1), (int)Math.Round(x - Tip * _dpi), (int)Math.Round(y - TipY * _dpi), 0, 0, 0x11);
    }

    private void Encircle(bool pulse)
    {
        var pad = 6 * _dpi; var h = new WindowInteropHelper(_ring).Handle;
        _ring.Line.CornerRadius = new(Math.Min(14, (_box.Height / 2 + pad) / _dpi));
        Native.SetWindowPos(h, (IntPtr)(-1), (int)(_box.X - pad), (int)(_box.Y - pad), (int)(_box.Width + pad * 2), (int)(_box.Height + pad * 2), 0x10);
        if (!pulse || !Motion.Enabled) { _ring.BeginAnimation(OpacityProperty, null); _ring.Opacity = 1; return; }
        // Three soft pulses, then it stays lit and costs nothing.
        _ring.BeginAnimation(OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromMilliseconds(420)) { AutoReverse = false, RepeatBehavior = new(3), FillBehavior = FillBehavior.HoldEnd });
    }

    public void Jump(Rect box) { Aim(box); if (_moving) return; Place(_toX, _toY); Encircle(false); }

    /// <summary>A right click: a tick, then gone.</summary>
    public void Yes()
    {
        Paint(Good, Look.Of("#101010")); _text.Text = "Yes, that's it";
        var gone = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) }; var was = _began;
        gone.Tick += (_, _) => { gone.Stop(); if (_began == was) Leave(); }; gone.Start();
    }
    private static readonly Brush Good = Look.Of("#5FD38D");

    /// <summary>A wrong click: it shakes its head and stays where the right button is.</summary>
    public void No()
    {
        if (!_shown) return;
        Paint(Look.Red, Look.Of("#101010")); _text.Text = "Not that one. It's here";
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
        foreach (var (v, i) in new double[] { -9, 8, -6, 4, 0 }.Select((v, i) => (v, i))) a.KeyFrames.Add(new LinearDoubleKeyFrame(v, KeyTime.FromPercent((i + 1) / 5.0)));
        if (Motion.Enabled) _shake.BeginAnimation(TranslateTransform.XProperty, a);
        if (!_moving) Encircle(true);
    }

    public void Fade(bool away) { Opacity = away ? 0 : 1; if (away) { _ring.BeginAnimation(OpacityProperty, null); _ring.Opacity = 0; } else if (!_moving && _ring.Opacity == 0 && !_box.IsEmpty) Encircle(false); }
    public void Leave() { CompositionTarget.Rendering -= Step; _moving = false; _box = Rect.Empty; Opacity = 0; _ring.BeginAnimation(OpacityProperty, null); _ring.Opacity = 0; }

    internal UIElement Picture => _all;
    internal (double X, double Y) At => (_x, _y);
    internal string Words => _text.Text;
}

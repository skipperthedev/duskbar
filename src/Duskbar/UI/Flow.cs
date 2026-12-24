// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Duskbar.UI;

namespace Duskbar.Notch;

/// <summary>A soft gradient from the cover's main colours that drifts slowly while music plays. Nothing of the picture itself is shown.</summary>
internal sealed class Flow : Canvas
{
    private static readonly (double X, double Y, double W, double H, double DX, double DY, double Seconds)[] Spots =
        [(-.25, -.75, .95, 2.2, .34, .30, 13), (.42, -.55, .95, 2.1, -.30, .38, 17), (.08, .15, 1.0, 1.9, .26, -.42, 21)];
    private readonly List<(Ellipse Shape, TranslateTransform Move)> _spots = [];
    private Color[] _colors = [];
    private bool _moving;

    public Flow()
    {
        ClipToBounds = true; IsHitTestVisible = false;
        foreach (var _ in Spots) { var move = new TranslateTransform(); var e = new Ellipse { RenderTransform = move }; _spots.Add((e, move)); Children.Add(e); }
        SizeChanged += (_, _) => Place();
    }

    public void Use(Color[] colors)
    {
        if (colors.SequenceEqual(_colors)) return;
        _colors = colors;
        if (colors.Length < 3) return;
        var (r, g, b) = (colors[0].R, colors[0].G, colors[0].B);
        Background = Look.Of(Color.FromRgb((byte)(r * .32), (byte)(g * .32), (byte)(b * .32)));
        for (var i = 0; i < _spots.Count; i++)
        {
            // Many small steps toward clear, so no edge or ring can be seen.
            var brush = new RadialGradientBrush();
            for (var s = 0; s <= 8; s++) { var t = s / 8.0; brush.GradientStops.Add(new(Color.FromArgb((byte)(235 * Math.Pow(Math.Cos(t * Math.PI / 2), 2)), colors[i].R, colors[i].G, colors[i].B), t)); }
            brush.Freeze(); _spots[i].Shape.Fill = brush;
        }
    }

    private void Place()
    {
        for (var i = 0; i < _spots.Count; i++)
        {
            var (x, y, w, h, _, _, _) = Spots[i]; var e = _spots[i].Shape;
            e.Width = ActualWidth * w; e.Height = ActualHeight * h; SetLeft(e, ActualWidth * x); SetTop(e, ActualHeight * y);
        }
        if (_moving) { _moving = false; Move(true); }
    }

    public void Move(bool on)
    {
        on &= Motion.Enabled && Host.Now.Prefs.ArtMoves && ActualWidth > 0;
        if (on == _moving) return;
        _moving = on;
        for (var i = 0; i < _spots.Count; i++)
        {
            var (_, _, _, _, dx, dy, seconds) = Spots[i]; var move = _spots[i].Move;
            Drift(TranslateTransform.XProperty, dx * ActualWidth, seconds); Drift(TranslateTransform.YProperty, dy * ActualHeight, seconds * .73);
            void Drift(DependencyProperty p, double to, double time)
            {
                var now = (double)move.GetValue(p);
                if (!on) { move.BeginAnimation(p, null); move.SetValue(p, now); return; } // rests where it is
                var a = new DoubleAnimation(now, Math.Abs(now - to) < 1 ? 0 : to, TimeSpan.FromSeconds(time)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Ease };
                Timeline.SetDesiredFrameRate(a, 30);
                move.BeginAnimation(p, a);
            }
        }
    }

    private static readonly SineEase Ease = Make();
    private static SineEase Make() { var e = new SineEase { EasingMode = EasingMode.EaseInOut }; e.Freeze(); return e; }
}

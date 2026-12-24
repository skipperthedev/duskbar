// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Duskbar.UI;

/// <summary>A slightly underdamped spring: quick to leave, a touch of overshoot, soft landing.</summary>
public sealed class SpringEase : EasingFunctionBase
{
    private const double Frequency = 10.5, Damping = .8;
    private static readonly double Damped = Frequency * Math.Sqrt(1 - Damping * Damping);

    public SpringEase() => EasingMode = EasingMode.EaseIn; // use the curve as written
    protected override Freezable CreateInstanceCore() => new SpringEase();
    protected override double EaseInCore(double t) => t >= 1 ? 1 :
        1 - Math.Exp(-Damping * Frequency * t) * (Math.Cos(Damped * t) + Damping * Frequency / Damped * Math.Sin(Damped * t));
}

public static class Motion
{
    public static readonly SpringEase Spring = Frozen(new SpringEase());
    public static readonly CubicEase Out = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });

    /// <summary>Off when the user turned animation effects off in Windows.</summary>
    public static bool Enabled => SystemParameters.ClientAreaAnimation;

    public static void Animate(IAnimatable target, DependencyProperty property, double to, int ms, IEasingFunction? ease = null, Action? done = null, double? from = null)
    {
        var a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(Enabled ? ms : 0)) { EasingFunction = ease ?? Out, From = from };
        if (done is not null) a.Completed += (_, _) => done();
        target.BeginAnimation(property, a);
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
}

/// <summary>Pages stacked in one place. Changing the index slides the old one out and the new one in.</summary>
public sealed class PageHost : Grid
{
    public static readonly DependencyProperty SelectedIndexProperty = DependencyProperty.Register(nameof(SelectedIndex), typeof(int), typeof(PageHost),
        new FrameworkPropertyMetadata(0, (d, e) => ((PageHost)d).Change((int)e.OldValue, (int)e.NewValue)));

    public int SelectedIndex { get => (int)GetValue(SelectedIndexProperty); set => SetValue(SelectedIndexProperty, value); }

    public PageHost()
    {
        ClipToBounds = true;
        Loaded += (_, _) => { for (var i = 0; i < Children.Count; i++) Children[i].Visibility = i == SelectedIndex ? Visibility.Visible : Visibility.Collapsed; };
    }

    private void Change(int from, int to)
    {
        if (!IsLoaded || from == to || from < 0 || to < 0 || to >= Children.Count) return;
        var direction = Math.Sign(to - from);
        for (var i = 0; i < Children.Count; i++)
        {
            var page = Children[i];
            if (page.RenderTransform is not TranslateTransform move || move.IsFrozen) page.RenderTransform = move = new();
            if (i == to)
            {
                page.Visibility = Visibility.Visible;
                page.IsHitTestVisible = true;
                Motion.Animate(page, OpacityProperty, 1, 200, from: 0);
                Motion.Animate(move, TranslateTransform.XProperty, 0, 520, Motion.Spring, from: direction * 44);
            }
            else if (page.Visibility == Visibility.Visible)
            {
                page.IsHitTestVisible = false;
                Motion.Animate(move, TranslateTransform.XProperty, -direction * 44, 200);
                Motion.Animate(page, OpacityProperty, 0, 130, done: () => { if (Children.IndexOf(page) != SelectedIndex) page.Visibility = Visibility.Collapsed; });
            }
        }
    }
}

/// <summary>Set SmoothScroll.Enabled on a ScrollViewer to make the wheel glide instead of jump.</summary>
public static class SmoothScroll
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached("Enabled", typeof(bool), typeof(SmoothScroll), new(false, OnEnabled));
    private static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(SmoothScroll),
        new(0.0, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));
    private static readonly DependencyProperty TargetProperty = DependencyProperty.RegisterAttached("Target", typeof(double), typeof(SmoothScroll), new(double.NaN));

    public static bool GetEnabled(DependencyObject d) => (bool)d.GetValue(EnabledProperty);
    public static void SetEnabled(DependencyObject d, bool value) => d.SetValue(EnabledProperty, value);

    private static void OnEnabled(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((ScrollViewer)d).MouseWheel += OnWheel;

    private static void OnWheel(object sender, MouseWheelEventArgs e)
    {
        var viewer = (ScrollViewer)sender;
        if (viewer.ScrollableHeight <= 0 || !Motion.Enabled) return;
        e.Handled = true;
        var from = (double)viewer.GetValue(TargetProperty);
        if (double.IsNaN(from)) from = viewer.VerticalOffset;
        var to = Polyfill.Clamp(from - e.Delta * .6, 0, viewer.ScrollableHeight);
        viewer.SetValue(TargetProperty, to);
        Motion.Animate(viewer, OffsetProperty, to, 280, from: viewer.VerticalOffset, done: () =>
        {
            if ((double)viewer.GetValue(TargetProperty) != to) return;
            viewer.SetValue(TargetProperty, double.NaN);
        });
    }
}

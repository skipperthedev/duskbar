// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;

namespace Duskbar.UI;

public sealed class TweaksPage : ColumnPage
{
    private readonly Dictionary<Tweak, Toggle> _switches = [];
    private readonly StackPanel _advanced = new() { Visibility = Visibility.Collapsed };

    public TweaksPage()
    {
        Body.Children.Add(Heading("Recommended"));
        Body.Children.Add(Muted("Safe on any PC. Optimize turns these on."));
        Body.Children.Add(Rows("recommended"));
        Body.Children.Add(Heading("More speed and space"));
        Body.Children.Add(Rows("more"));
        Body.Children.Add(Heading("Power"));
        Body.Children.Add(Group(Line("Ultimate Performance plan", "Keeps the processor at full speed. Uses more power, and little changes on most PCs.", Pair(
            Push("Turn on", () => Power("ultimate-on", "Ultimate Performance is on")), Push("Turn off", () => Power("ultimate-off", "Balanced is on"))))));
        Body.Children.Add(Heading("Preferences"));
        Body.Children.Add(Rows("preference"));

        var open = Push("Show advanced tweaks", () => { });
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new(0, 18, 0, 0);
        open.Click += (_, _) => { _advanced.Visibility = Visibility.Visible; open.Visibility = Visibility.Collapsed; };
        Body.Children.Add(open);
        _advanced.Children.Add(Heading("Advanced"));
        _advanced.Children.Add(Muted("Only turn these on when you know you need them."));
        _advanced.Children.Add(Rows("advanced"));
        Body.Children.Add(_advanced);
    }

    private static StackPanel Pair(Button a, Button b)
    {
        b.Margin = new(8, 0, 0, 0);
        var p = new StackPanel { Orientation = Orientation.Horizontal };
        p.Children.Add(a); p.Children.Add(b);
        return p;
    }

    private static async void Power(string script, string done) { if (await Host.RunScript("Changing the power plan", script)) Host.Window.Toast(done); }

    private Border Rows(string group)
    {
        // The big removals live under Debloat.
        var removals = new[] { "WPFTweaksWindowsAI", "WPFTweaksRemoveOneDrive", "WPFTweaksRemoveEdge" };
        return Group([.. Catalog.Tweaks.Where(t => t.Group == group && !removals.Contains(t.Id)).Select(t =>
        {
            if (t.IsAction) return (UIElement)Line(t.Name, t.Note, Push(t.Action!, () => RunAction(t)));
            var s = _switches[t] = Switch(false, on => _ = Host.Jobs.Run(t.Name, job => Host.Engine.Set(t, on, job.Cancel)));
            var note = t.Id == "WPFTweaksHiber" && Pc.HasBattery ? t.Note + " This looks like a laptop." : t.Note;
            return Line(t.Name, note, s);
        })]);
    }

    public override void Refresh() { foreach (var pair in _switches) pair.Value.IsChecked = Host.Engine.IsOn(pair.Key); }
}

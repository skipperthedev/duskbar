// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Duskbar.Core;

namespace Duskbar.UI;

public abstract class Page : ContentControl
{
    /// <summary>Called when the page is shown and after every job.</summary>
    public virtual void Refresh() { }
}

/// <summary>A scrolling column of groups. Pages are built in code because nearly every row comes from a list.</summary>
public abstract class ColumnPage : Page
{
    protected readonly StackPanel Body = new() { MaxWidth = 660, Margin = new(28, 6, 28, 28) };

    protected ColumnPage()
    {
        Focusable = false;
        Content = new ScrollViewer { Style = (Style)Application.Current.FindResource("Page"), Content = Body };
    }

    protected static TextBlock Heading(string text) => Text(text, "Heading");
    protected static TextBlock Muted(string text) { var t = Text(text, "MutedText"); t.TextWrapping = TextWrapping.Wrap; t.Margin = new(4, 0, 4, 10); return t; }
    private static TextBlock Text(string text, string style) => new() { Text = text, Style = (Style)Application.Current.FindResource(style) };

    protected static Border Group(params UIElement[] rows)
    {
        var stack = new StackPanel();
        var group = new Border { Style = (Style)Application.Current.FindResource("Panel"), Child = stack };
        Fill(group, rows);
        return group;
    }

    protected static void Fill(Border group, IEnumerable<UIElement> rows)
    {
        var stack = (StackPanel)group.Child;
        stack.Children.Clear();
        foreach (var row in rows) { if (row is Row r) r.First = stack.Children.Count == 0; stack.Children.Add(row); }
        group.Visibility = stack.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    protected static Row Line(string title, string? note, object? content = null)
    {
        if (content is DependencyObject d && string.IsNullOrEmpty(AutomationProperties.GetName(d))) AutomationProperties.SetName(d, content is Button b ? b.Content + ": " + title : title);
        return new() { Title = title, Note = note, Content = content };
    }

    protected static Button Push(string label, Action click, bool primary = false)
    {
        var b = new Button { Content = label };
        if (primary) b.Style = (Style)Application.Current.FindResource("Primary"); else b.Background = (System.Windows.Media.Brush)Application.Current.FindResource("Thumb");
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A switch that reports only the user's own clicks.</summary>
    protected static Toggle Switch(bool on, Action<bool>? click = null)
    {
        var t = new Toggle { IsChecked = on };
        if (click is not null) t.Click += (_, _) => click(t.IsChecked == true);
        return t;
    }

    protected static string Size(double bytes) => bytes >= 1e9 ? $"{bytes / (1 << 30):0.0} GB" : $"{bytes / (1 << 20):0} MB";

    /// <summary>A few names, then "and 4 more".</summary>
    protected static string Names(IReadOnlyList<string> names, int most = 4) =>
        names.Count <= most ? string.Join(", ", names) : string.Join(", ", names.Take(most - 1)) + $" and {names.Count - most + 1} more";

    /// <summary>Makes a restore point. If Windows can't, asks whether to go on without one.</summary>
    protected static async Task<bool> RestorePoint() =>
        await Host.RunScript("Making a restore point", "restore-point") ||
        await Host.Window.Ask("Continue without a restore point?", "Windows couldn't make one. Duskbar keeps its own record of every setting it changes, so Undo still works. Removed apps have to be installed again.", "Continue");

    /// <summary>Runs a tweak that can't be switched back, after a clear warning.</summary>
    protected static async void RunAction(Tweak t)
    {
        if (t.Warn is not null)
        {
            if (!await Host.Window.Ask(t.Name + "?", t.Warn, t.Action!, danger: true, check: "Make a restore point first")) return;
            if (Host.Window.Checked && !await RestorePoint()) return;
        }
        if (await Host.Jobs.Run(t.Name, job => Host.Engine.Set(t, true, job.Cancel))) Host.Window.Toast("Done");
    }
}

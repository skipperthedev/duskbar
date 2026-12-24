// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;

namespace Duskbar.Notch;

/// <summary>Reminders and a to-do list in one: add a time and the notch opens then.</summary>
internal sealed class RemindersTab : Tab
{
    public override string Id => "reminders"; public override string Name => "Reminders"; public override string Glyph => "\uE73A"; public override double Height => 318;
    private readonly StackPanel _list = new();
    private readonly Grid _room = new() { Margin = new(0, 46, 0, 14) };

    protected override FrameworkElement Build()
    {
        TextBox box = null!;
        box = Look.Field("Tea in 10 min, call Sam 17:30, stretch every day 9:00", text => { if (text.Length == 0) return; Host.Remind(Reminder.Understand(text, DateTime.Now)); box.Text = ""; Fill(); });
        box.VerticalAlignment = VerticalAlignment.Top; box.MaxLength = 160;
        return new Grid { Children = { box, _room } };
    }

    public override void Shown() => Fill();

    public void Fill()
    {
        _list.Children.Clear(); _room.Children.Clear();
        var now = DateTime.Now;
        var all = Host.Prefs.Reminders.Select(r => (Line: r, Item: Reminder.Read(r))).Where(r => r.Item is not null).OrderBy(r => r.Item!.When ?? DateTime.MaxValue).ToList();
        if (all.Count == 0) { _room.Children.Add(Empty("\uE73A", "Nothing to remember", "Write it above and press Enter. Without a time it stays here as a to-do.")); return; }
        foreach (var (line, r) in all)
        {
            var due = r!.When <= now;
            var done = Look.IconButton("\uE73E", "Done: " + r.Text, () => { Host.Done(line); Fill(); }, 14, 34);
            var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (due) side.Children.Add(Look.Pill("Snooze 10 min", () => { Host.Snooze(line, 10); Fill(); }));
            side.Children.Add(done);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new(4, 0, 0, 0), Children = { Look.Say(r.Text, 14) } };
            if (r.When is { } t) words.Children.Add(Look.Say((due ? "Now" : t.Date == now.Date ? "Today " + Look.Time(t) : t.Date == now.Date.AddDays(1) ? "Tomorrow " + Look.Time(t) : t.ToString("ddd d MMM ") + Look.Time(t)) + (r.Daily ? ", every day" : ""), 12.5, due ? Look.Red : Look.Dim));
            var row = new DockPanel(); DockPanel.SetDock(side, Dock.Right); row.Children.Add(side); row.Children.Add(words);
            var card = Card(row, new(12, 8, 8, 8), 16); card.Margin = new(0, 0, 0, 8); card.MinHeight = 50; _list.Children.Add(card);
        }
        _room.Children.Add(new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false });
        (_list.Parent as ScrollViewer)?.ScrollToTop();
    }
}

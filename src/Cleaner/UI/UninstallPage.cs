// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Duskbar.Core;

namespace Duskbar.UI;

/// <summary>Removes a program, then shows what it left behind so nothing stays.</summary>
public sealed class UninstallPage : ColumnPage
{
    private readonly Uninstaller _tool = new(Host.Registry, Places.Of(Host.Registry));
    private readonly TextBlock _leftHeading = Heading(""), _leftNote = Muted("");
    private readonly Border _left = Group(), _list = Group();
    private readonly Button _clean, _keep;
    private readonly DockPanel _buttons;
    private readonly Row _dead;
    private readonly TextBox _search = new() { Style = (Style)Application.Current.FindResource("Field"), Margin = new(0, 8, 0, 8), Tag = "Search programs" };
    private readonly HashSet<Leftover> _picked = [];
    private IReadOnlyList<Leftover> _found = [], _gone = [];
    private IReadOnlyList<InstalledProgram> _programs = [];
    private string _shown = "?";

    public UninstallPage()
    {
        _clean = Push("Remove", Clean, true);
        _keep = Push("Keep them", () => Show(null, []));
        _keep.HorizontalAlignment = HorizontalAlignment.Right;
        _keep.Margin = new(0, 0, 8, 0);
        _buttons = new() { Margin = new(0, 10, 0, 0) };
        DockPanel.SetDock(_clean, Dock.Right);
        _buttons.Children.Add(_clean);
        _buttons.Children.Add(_keep);
        _dead = Line("Entries of programs that are gone", "Looking", Push("Show", () => Show("Entries of programs that are gone", _gone)));
        AutomationProperties.SetName(_search, "Search programs");
        _search.TextChanged += (_, _) => List();

        Body.Children.Add(_leftHeading);
        Body.Children.Add(_leftNote);
        Body.Children.Add(_left);
        Body.Children.Add(_buttons);
        Body.Children.Add(Heading("Uninstall a program"));
        Body.Children.Add(Muted("Duskbar runs the program's own uninstaller, then looks for files, settings, services and shortcuts it left behind. You see them before anything is removed."));
        Body.Children.Add(Group(_dead));
        Body.Children.Add(_search);
        Body.Children.Add(_list);
        Show(null, []);
    }

    public override async void Refresh()
    {
        _tool.Forget();
        var (programs, gone) = await Task.Run(() => (_tool.Find(), _tool.Dead()));
        (_programs, _gone) = (programs, gone);
        _dead.Note = gone.Count == 0 ? "None found" : Names([.. gone.Select(g => g.Note.Split(',')[0]).Distinct()]);
        ((Button)_dead.Content).IsEnabled = gone.Count > 0;
        List();
    }

    private void List()
    {
        var text = _search.Text.Trim();
        var match = _programs.Where(p => text.Length == 0 || p.Name.Has(text) || (p.Publisher ?? "").Has(text)).ToList();
        var key = text + "|" + string.Join("|", match.Select(p => p.Key));
        if (key == _shown) return;
        _shown = key;
        Fill(_list, match.Count == 0 ? [Line("No programs found", null)] : match.Select(p => (UIElement)Line(p.Name,
            string.Join(" \u00b7 ", new[] { p.Publisher, p.Bytes > 1 << 20 ? Size(p.Bytes) : null }.Where(x => x is not null)), Push("Uninstall", () => Remove(p)))));
    }

    private async void Remove(InstalledProgram p)
    {
        if (!await Host.Window.Ask($"Uninstall {p.Name}?", "Its own uninstaller runs first and may open a window. After that you choose which leftovers to remove.", "Uninstall", danger: true)) return;
        // The search needs the program's folder and names, so what else is installed is read before it goes.
        var others = _programs;
        var gone = false;
        IReadOnlyList<Leftover> left = [];
        var ok = await Host.Jobs.Run("Uninstalling " + p.Name, async job =>
        {
            job.Say("Waiting for its uninstaller");
            gone = await _tool.Remove(p, job.Line, job.Cancel);
            if (!gone) return;
            job.Say("Looking for leftovers");
            _tool.Forget();
            left = _tool.Leftovers(p, others, job.Cancel);
        });
        if (!ok) return;
        if (!gone) { Host.Window.Toast(p.Name + " is still installed. Finish or restart its uninstaller, then try again.", true); return; }
        if (left.Count == 0) { Host.Window.Toast(p.Name + " is gone and left nothing behind"); return; }
        Show("Left behind by " + p.Name, left);
        Host.Window.Toast($"{p.Name} is gone. {Count(left.Count)} left behind.");
    }

    private void Show(string? title, IReadOnlyList<Leftover> items)
    {
        _found = items;
        _picked.Clear();
        foreach (var x in items.Where(i => i.Sure)) _picked.Add(x);
        _leftHeading.Text = title ?? "";
        _leftNote.Text = "Files go to the Recycle Bin. Registry entries are saved first, so both can come back.";
        _leftHeading.Visibility = _leftNote.Visibility = _buttons.Visibility = items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Fill(_left, items.Select(x =>
        {
            var box = new Tick { IsChecked = x.Sure };
            box.Click += (_, _) => { if (box.IsChecked == true) _picked.Add(x); else _picked.Remove(x); Label(); };
            return (UIElement)Line(x.Place + (x.Value is null ? "" : " > " + x.Value), x.Note + (x.Bytes > 1 << 20 ? " \u00b7 " + Size(x.Bytes) : ""), box);
        }));
        Label();
        if (items.Count > 0) ((ScrollViewer)Content).ScrollToTop();
    }

    private void Label()
    {
        var bytes = _picked.Sum(x => x.Bytes);
        _clean.Content = "Remove " + Count(_picked.Count) + (bytes > 1 << 20 ? ", " + Size(bytes) : "");
        _clean.IsEnabled = _picked.Count > 0;
    }

    private static string Count(int n) => n == 1 ? "1 item" : n + " items";

    private async void Clean()
    {
        var items = _found.Where(_picked.Contains).ToList();
        IReadOnlyList<Leftover> stuck = [];
        if (!await Host.Jobs.Run("Removing leftovers", async job => stuck = await _tool.Delete(items, job.Line, job.Cancel))) return;
        if (stuck.Count == 0) { Show(null, []); Host.Window.Toast(Count(items.Count) + " removed"); }
        else { Show("Couldn't be removed", stuck); Host.Window.Toast(Count(stuck.Count) + " may be in use. Restart Windows and try again.", true); }
        Refresh();
    }
}

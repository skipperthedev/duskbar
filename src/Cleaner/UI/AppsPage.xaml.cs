// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using Duskbar.Core;

namespace Duskbar.UI;

public sealed record AppHeader(string Title);
public sealed record AppRow(IReadOnlyList<AppItem> Tiles);

public sealed class AppItem(AppInfo app, Action changed) : INotifyPropertyChanged
{
    private bool _picked, _installed;

    public AppInfo App => app;
    public bool IsPicked { get => _picked; set { _picked = value; Raise(nameof(IsPicked)); changed(); } }
    public bool IsInstalled { get => _installed; set { _installed = value; Raise(nameof(State)); } }
    public string State => _installed ? "Installed" : app.Free ? "Free and open source" : app.Category;

    // Other companies' logos aren't ours to hand out, so each app gets its first letter.
    private static readonly Brush[] Shades = [.. new[] { "#4A5D7E", "#5B4F7C", "#3F6B63", "#7A5648", "#6B5A3E", "#4F6A48", "#74495F" }.Select(c => { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(c)); b.Freeze(); return (Brush)b; })];
    public string Letter { get; } = app.Name.FirstOrDefault(char.IsLetterOrDigit) is var c and not '\0' ? char.ToUpperInvariant(c).ToString() : "?";
    public Brush Shade => Shades[app.Name.Sum(c => c) % Shades.Length];

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string name) => PropertyChanged?.Invoke(this, new(name));
}

public partial class AppsPage : Page
{
    private readonly List<AppItem> _apps;
    private bool _checked, _checking;

    public AppsPage()
    {
        InitializeComponent();
        _apps = [.. Catalog.Apps.Select(a => new AppItem(a, Count))];
        Category.ItemsSource = new[] { "All apps", "Popular", "Installed" }.Concat(Catalog.Apps.Select(a => a.Category).Distinct()).ToList();
        Category.SelectedIndex = 0;
        Count();
    }

    public override void Refresh() { if (!_checked) _ = Check(); }

    private async Task Check()
    {
        if (_checking) return;
        _checking = true;
        Count();
        var found = await Task.Run(() => Winget.Installed());
        foreach (var a in _apps) a.IsInstalled = found.Contains(a.App.Winget);
        (_checked, _checking) = (true, false);
        Count();
        if (Category.SelectedIndex == 2) Filter();
    }

    /// <summary>Ticks the apps from a saved list.</summary>
    public void Pick(IEnumerable<string> ids) { var set = new HashSet<string>(ids); foreach (var a in _apps) if (set.Contains(a.App.Id)) a.IsPicked = true; }
    public IEnumerable<string> PickedIds => _apps.Where(a => a.IsPicked).Select(a => a.App.Id);

    private void OnFilter(object sender, EventArgs e) => Filter();

    private void Filter()
    {
        if (_apps is null) return;
        var text = Search.Text.Trim();
        Hint.Visibility = Search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var category = Category.SelectedItem as string;
        var rows = new List<object>();
        void Add(string title, IEnumerable<AppItem> items)
        {
            var list = items.ToList();
            if (list.Count == 0) return;
            rows.Add(new AppHeader(title));
            for (var i = 0; i < list.Count; i += 3) rows.Add(new AppRow([.. list.Skip(i).Take(3)]));
        }
        var match = _apps.Where(a => text.Length == 0 || a.App.Name.Has(text) || a.App.Note.Has(text)).ToList();
        if (text.Length > 0) match = [.. match.OrderByDescending(a => a.App.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase)).ThenByDescending(a => a.App.Name.Has(text))];
        if (category == "Popular") Add("Popular", match.Where(a => a.App.Popular));
        else if (category == "Installed") Add("Installed", match.Where(a => a.IsInstalled));
        else if (category is not null && category != "All apps") Add(category, match.Where(a => a.App.Category == category));
        else if (text.Length > 0) Add("Results", match);
        else { Add("Popular", match.Where(a => a.App.Popular)); foreach (var g in match.Where(a => !a.App.Popular).GroupBy(a => a.App.Category)) Add(g.Key, g); }
        if (rows.Count == 0) rows.Add(new AppHeader("No apps found"));
        List.ItemsSource = rows;
    }

    private void Count()
    {
        if (_apps is null) return;
        var picked = _apps.Where(a => a.IsPicked).ToList();
        int fresh = picked.Count(a => !a.IsInstalled), old = picked.Count - fresh;
        Install.Content = fresh > 0 ? $"Install {fresh}" : "Install";
        Uninstall.Content = $"Remove {old}";
        Install.IsEnabled = fresh > 0;
        Uninstall.Visibility = old > 0 ? Visibility.Visible : Visibility.Collapsed;
        Clear.Visibility = picked.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        Summary.Text = _checking ? "Checking what's installed" : picked.Count > 0 ? string.Join(", ", picked.Select(a => a.App.Name)) : "Pick apps to install. By installing one you accept its maker's license.";
    }

    private void OnClear(object sender, RoutedEventArgs e) { foreach (var a in _apps) if (a.IsPicked) a.IsPicked = false; }
    private void OnInstall(object sender, RoutedEventArgs e) => _ = Do("install", "Installing", [.. _apps.Where(a => a.IsPicked && !a.IsInstalled)]);

    private async void OnUninstall(object sender, RoutedEventArgs e)
    {
        List<AppItem> apps = [.. _apps.Where(a => a.IsPicked && a.IsInstalled)];
        if (await Host.Window.Ask(apps.Count == 1 ? $"Remove {apps[0].App.Name}?" : $"Remove {apps.Count} apps?", string.Join(", ", apps.Select(a => a.App.Name)), "Remove", danger: true)) await Do("uninstall", "Removing", apps);
    }

    private async Task Do(string verb, string doing, List<AppItem> apps)
    {
        var failed = new List<string>();
        var restart = false;
        var done = 0;
        await Host.Jobs.Run(doing + " apps", async job =>
        {
            for (var i = 0; i < apps.Count; i++)
            {
                job.Cancel.ThrowIfCancellationRequested();
                job.Say($"{doing} {apps[i].App.Name} ({i + 1} of {apps.Count})", (double)i / apps.Count);
                // Stop waits for this one to finish: ending an installer halfway can break the app.
                var (result, problem) = await Winget.Do(verb, apps[i].App.Winget, job.Line, CancellationToken.None);
                if (result == Outcome.Failed) { failed.Add($"{apps[i].App.Name} ({problem})"); continue; }
                restart |= result == Outcome.Restart;
                done++;
                var item = apps[i];
                _ = Dispatcher.BeginInvoke(() => { item.IsInstalled = verb == "install"; item.IsPicked = false; });
            }
        });
        if (failed.Count > 0) Host.Window.Toast("Didn't work: " + string.Join(", ", failed), true);
        else if (done > 0) Host.Window.Toast((done == 1 ? "1 app" : $"{done} apps") + (verb == "install" ? " installed" : " removed") + (restart ? ". Restart Windows to finish." : ""));
    }

    private async void OnUpdateAll(object sender, RoutedEventArgs e)
    {
        if (!await Host.Window.Ask("Update every app?", "WinGet updates all apps it recognizes, including ones you didn't install with Duskbar. Open apps may close.", "Update")) return;
        var ok = await Host.Jobs.Run("Updating apps", async job =>
        {
            job.Say("This can take a while");
            var (result, problem) = await Winget.Do("upgrade", "all", job.Line, job.Cancel);
            if (result == Outcome.Failed) throw new ScriptException("Some apps didn't update: " + problem);
        });
        if (ok) Host.Window.Toast("Apps are up to date");
    }
}

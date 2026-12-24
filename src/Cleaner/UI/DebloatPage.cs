// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;

namespace Duskbar.UI;

public sealed class DebloatPage : ColumnPage
{
    private readonly Border _here = Group(), _gone = Group();
    private readonly TextBlock _goneHeading = Heading("Not installed");
    private readonly Button _remove;
    private readonly Row _temp;
    private readonly HashSet<string> _picked = [.. Catalog.StoreApps.Where(a => a.Junk).Select(a => a.Id)];
    private string _shown = "";

    public DebloatPage()
    {
        _remove = Push("Remove", Remove, true);
        _remove.HorizontalAlignment = HorizontalAlignment.Right;
        _remove.Margin = new(0, 10, 0, 0);
        _temp = Line("Temporary files", "Measuring", Push("Delete", CleanTemp));

        Body.Children.Add(Heading("Windows apps"));
        Body.Children.Add(Muted("The ones most people never open are ticked. You can get any of them back below."));
        Body.Children.Add(_here);
        Body.Children.Add(_remove);
        Body.Children.Add(Heading("Bigger removals"));
        Body.Children.Add(Group([.. new[] { "WPFTweaksWindowsAI", "WPFTweaksRemoveOneDrive", "WPFTweaksRemoveEdge" }.Select(Catalog.Tweak).Select(t => (UIElement)Line(t.Name, t.Note, Push(t.Action!, () => RunAction(t))))]));
        Body.Children.Add(Heading("Disk space"));
        Body.Children.Add(Group(_temp, Line("Old update files", "Copies of files that newer updates replaced. Takes up to 10 minutes.",
            Push("Delete", async () => { if (await Host.RunScript("Deleting old update files", "old-updates")) Host.Window.Toast("Old update files deleted"); }))));
        Body.Children.Add(_goneHeading);
        Body.Children.Add(_gone);
        Measure();
    }

    public override void Refresh()
    {
        var have = StoreApps.Installed(Host.Registry);
        var here = Catalog.StoreApps.Where(a => have.Contains(a.Id)).ToList();
        var key = string.Join("|", here.Select(a => a.Id));
        if (key == _shown) return;
        _shown = key;
        Fill(_here, here.Count == 0 ? [Line("Nothing left to remove", null)] : here.OrderByDescending(a => a.Junk).Select(a =>
        {
            var box = new Tick { IsChecked = _picked.Contains(a.Id) };
            box.Click += (_, _) => { if (box.IsChecked == true) _picked.Add(a.Id); else _picked.Remove(a.Id); Label(); };
            return (UIElement)Line(a.Name, a.Note, box);
        }));
        Fill(_gone, Catalog.StoreApps.Where(a => !have.Contains(a.Id) && a.StoreId is not null).Select(a => (UIElement)Line(a.Name, a.Note, Push("Get", () => Restore(a)))));
        _goneHeading.Visibility = _gone.Visibility;
        Label();
    }

    private List<StoreApp> Picked() { var have = StoreApps.Installed(Host.Registry); return [.. Catalog.StoreApps.Where(a => _picked.Contains(a.Id) && have.Contains(a.Id))]; }

    private void Label()
    {
        var n = Picked().Count;
        _remove.Content = n == 1 ? "Remove 1 app" : $"Remove {n} apps";
        _remove.IsEnabled = n > 0;
    }

    private async void Remove()
    {
        var apps = Picked();
        if (await Host.Jobs.Run("Removing apps", job => StoreApps.Remove(apps, job.Line, job.Cancel))) Host.Window.Toast(apps.Count == 1 ? "1 app removed" : $"{apps.Count} apps removed");
    }

    private static async void Restore(StoreApp app)
    {
        var ok = await Host.Jobs.Run("Getting " + app.Name, async job =>
        {
            job.Say("Looking for the copy Windows keeps");
            try { await StoreApps.Restore(app, job.Line, job.Cancel); return; } catch (ScriptException e) { job.Line(e.Message); }
            job.Say("Downloading from the Microsoft Store");
            var (result, problem) = await Winget.Do("install", "msstore:" + app.StoreId, job.Line, CancellationToken.None);
            if (result == Outcome.Failed) throw new ScriptException(problem!);
        });
        if (ok) Host.Window.Toast(app.Name + " is back");
    }

    private async void Measure() { var size = await Task.Run(() => Cleaner.Measure(Cleaner.Folders)); _temp.Note = size < 1 << 20 ? "Nothing older than a day" : Size(size) + " older than a day"; }

    private async void CleanTemp()
    {
        long freed = 0;
        if (await Host.Jobs.Run("Deleting temporary files", job => { if (!Host.Practice) freed = Cleaner.Clean(Cleaner.Folders, job.Cancel); return Task.CompletedTask; }))
            Host.Window.Toast(Size(freed) + " deleted");
        Measure();
    }
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;
using Microsoft.Win32;

namespace Duskbar.UI;

public sealed class HomePage : ColumnPage
{
    private const string Store = @"HKLM:\SOFTWARE\Duskbar";
    private readonly TextBlock _number = new() { FontSize = 58, HorizontalAlignment = HorizontalAlignment.Center }, _caption = new() { FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Gauge _gauge = new() { Margin = new(40, 14, 40, 0) };
    private readonly Finder _finder = new();
    private readonly Button _go;
    private readonly Toggle _tweaks = Switch(true), _junk = Switch(true), _temp = Switch(true), _point = Switch(true);
    private readonly Row _tweakRow, _junkRow, _tempRow, _startRow;
    private readonly Border _numbers = Group();
    private readonly ConfirmButton _undo = new() { Content = "Undo everything", ArmedContent = "Click again to undo", HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 18, 0, 0) };
    private long? _tempSize;

    public HomePage()
    {
        _number.FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("NumberFont");
        _caption.Foreground = (System.Windows.Media.Brush)Application.Current.FindResource("Muted");
        _go = Push("Optimize", Optimize, true);
        (_go.Height, _go.Width, _go.FontSize, _go.FontWeight, _go.Margin) = (46, 240, 15, FontWeights.SemiBold, new(0, 14, 0, 0));

        var view = new Grid { Height = 176, Margin = new(0, 8, 0, 0) };
        view.Children.Add(_finder);
        var readout = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        readout.Children.Add(_number); readout.Children.Add(_caption); readout.Children.Add(_gauge);
        view.Children.Add(readout);
        Body.Children.Add(view);
        Body.Children.Add(_go);

        _tweakRow = Line("Speed and privacy settings", "", _tweaks);
        _junkRow = Line("Windows junk apps", "", _junk);
        _tempRow = Line("Temporary files", "Measuring", _temp);
        _startRow = Line("Startup apps", "", Push("Choose", () => Host.Window.GoTo(3)));
        Body.Children.Add(Heading("What Optimize does"));
        Body.Children.Add(Group(_tweakRow, _junkRow, _tempRow, Line("Restore point first", "Takes about a minute. Lets Windows go back even without Duskbar.", _point)));
        Body.Children.Add(Heading("Up to you"));
        Body.Children.Add(Group(_startRow));
        Body.Children.Add(Heading("This PC"));
        Body.Children.Add(_numbers);
        _undo.Click += (_, _) => Undo();
        Body.Children.Add(_undo);
        Measure();
    }

    private static List<Tweak> Left() => [.. Catalog.Tweaks.Where(t => t.Group == "recommended" && !Host.Engine.IsOn(t))];
    private static List<StoreApp> Junk() { var have = StoreApps.Installed(Host.Registry); return [.. Catalog.StoreApps.Where(a => a.Junk && have.Contains(a.Id))]; }

    public override void Refresh()
    {
        List<Tweak> left = Left();
        var junk = Junk();
        _tweakRow.Note = left.Count == 0 ? "All on" : $"{left.Count} to turn on: {Names([.. left.Select(t => t.Name)], 3)}";
        _junkRow.Note = junk.Count == 0 ? "None left" : $"{junk.Count} to remove: {Names([.. junk.Select(a => a.Name)])}";
        var start = StartupApps.Find(Host.Registry).Count(a => StartupApps.IsOn(Host.Registry, a));
        _startRow.Note = start == 0 ? "Nothing starts with Windows" : $"{start} open every time Windows starts. Turning off the ones you don't need usually helps the most.";
        Count(left.Count + junk.Count);
        _undo.Visibility = Host.Engine.Changed().Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowNumbers();
    }

    private void Count(int things)
    {
        _number.Text = things == 0 ? "Clear" : things.ToString();
        _caption.Text = things switch { 0 => "Nothing left to clear", 1 => "thing to clear", _ => "things to clear" };
        _gauge.RollTo(things);
        Motion.Animate(_finder, Finder.InsetProperty, things == 0 ? 16 : 0, 700, Motion.Spring);
    }

    private async void Measure()
    {
        _tempSize = await Task.Run(() => Cleaner.Measure(Cleaner.Folders));
        _tempRow.Note = _tempSize < 1 << 20 ? "Nothing older than a day" : Size(_tempSize.Value) + " older than a day";
    }

    private void ShowNumbers()
    {
        var now = Stats.Now();
        var before = (Host.Registry.Get(Store, "Before")?.Data ?? "").Split('|');
        double Was(int i) => before.Length == 3 && double.TryParse(before[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;
        static object Pair(double was, double now, string format)
        {
            var text = double.IsNaN(was) ? now.ToString(format) : $"{was.ToString(format)}  \u2192  {now.ToString(format)}";
            return new TextBlock { Text = text, FontSize = 16, FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("NumberFont") };
        }
        var compared = before.Length == 3;
        Fill(_numbers, [
            Line("Memory in use", compared ? "Before Optimize, and now. Depends on which apps are open." : $"Of {now.MemoryTotalGB:0} GB", Pair(Was(0), now.MemoryUsedGB, "0.0 GB")),
            Line("Running processes", compared ? "Restart Windows for a fair comparison." : "Apps, services and background helpers", Pair(Was(1), now.Processes, "0")),
            Line("Free space", "On the Windows drive", Pair(Was(2), now.FreeDiskGB, "0.0 GB")),
        ]);
    }

    private async void Optimize()
    {
        if (Host.Jobs.Current is not null) { Host.Window.Toast("Wait for the current job to finish"); return; }
        bool tweaks = _tweaks.IsChecked == true, apps = _junk.IsChecked == true, temp = _temp.IsChecked == true;
        List<Tweak> left = tweaks ? Left() : [];
        List<StoreApp> junk = apps ? Junk() : [];
        if (left.Count + junk.Count == 0 && !temp) { Host.Window.Toast("There's nothing to do"); return; }
        _go.IsEnabled = false;
        try
        {
            var s = Stats.Now();
            if (_point.IsChecked == true && left.Count + junk.Count > 0 && !await RestorePoint()) return;
            // The first run is the real "before".
            if (Host.Registry.Get(Store, "Before") is null)
                Host.Registry.Set(Store, "Before", new(RegistryValueKind.String, string.Join("|", new[] { s.MemoryUsedGB, s.Processes, s.FreeDiskGB }.Select(v => v.ToString("0.##", CultureInfo.InvariantCulture)))));

            var things = Left().Count + Junk().Count;
            long freed = 0;
            var problems = new List<string>();
            var done = await Host.Jobs.Run("Optimizing", async job =>
            {
                for (var i = 0; i < left.Count; i++)
                {
                    job.Cancel.ThrowIfCancellationRequested();
                    job.Say(left[i].Name, .3 * i / left.Count);
                    try { await Host.Engine.Set(left[i], true, job.Cancel); }
                    catch (Exception e) when (e is not OperationCanceledException) { problems.Add(left[i].Name); job.Line(e.Message); }
                    var now = --things;
                    _ = Dispatcher.BeginInvoke(() => Count(now));
                }
                if (junk.Count > 0)
                {
                    job.Say("Removing junk apps", .3);
                    try { await StoreApps.Remove(junk, job.Line, job.Cancel); }
                    catch (ScriptException e) { problems.Add(e.Message); job.Line(e.Message); }
                }
                if (temp)
                {
                    job.Say("Deleting temporary files", .85);
                    if (!Host.Practice) freed = Cleaner.Clean(Cleaner.Folders, job.Cancel);
                }
                if ((Host.Engine.Pending & Needs.Explorer) != 0)
                {
                    job.Say("Refreshing the taskbar", .95);
                    if (!Host.Practice) await Pc.RestartExplorer();
                    Host.Engine.ClearPending(Needs.Explorer);
                }
            });
            Measure();
            if (!done) return;
            if (problems.Count > 0) Host.Window.Toast("Finished, except: " + Names(problems), true);
            else Host.Window.Toast(freed > 1 << 20 ? $"Done. {Size(freed)} of temporary files deleted. Restart Windows to feel the difference." : "Done. Restart Windows to feel the difference.");
        }
        finally { _go.IsEnabled = true; }
    }

    private async void Undo()
    {
        var changed = Host.Engine.Changed();
        var ok = await Host.Jobs.Run("Undoing everything", async job =>
        {
            for (var i = 0; i < changed.Count; i++)
            {
                job.Cancel.ThrowIfCancellationRequested();
                job.Say(changed[i].Name, (double)i / changed.Count);
                await Host.Engine.Restore(changed[i], job.Cancel);
            }
            Host.Registry.Delete(Store, "Before");
        });
        if (ok) Host.Window.Toast("Your settings are back. Removed apps can be reinstalled under Debloat.");
    }
}

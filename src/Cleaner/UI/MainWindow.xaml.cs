// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Duskbar.Core;

namespace Duskbar.UI;

public partial class MainWindow : Window
{
    private static readonly Func<Page>[] Make = [() => new HomePage(), () => new DebloatPage(), () => new UninstallPage(), () => new StartupPage(), () => new TweaksPage(), () => new AppsPage(), () => new RepairPage(), () => new MorePage()];
    private readonly DispatcherTimer _toast = new(), _strip = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private TaskCompletionSource<bool>? _answer;
    private bool _offerLog;

    public MainWindow()
    {
        InitializeComponent();
        if (Host.Practice) Brand.Text = "Duskbar Cleaner (practice)";
        foreach (var _ in Make) Pages.Children.Add(new Border());
        Tabs.SelectedIndex = 0;
        _toast.Tick += (_, _) => { _toast.Stop(); ShowToast(false); };
        _strip.Tick += (_, _) => { _strip.Stop(); ShowStrip(); };
        Host.Jobs.Changed += () => Dispatcher.BeginInvoke(OnJob);
        Host.Jobs.Finished += (title, problem) => Dispatcher.BeginInvoke(() =>
        {
            _offerLog = problem is not null and not OperationCanceledException;
            if (_offerLog) Toast($"{title}: {problem!.Message}", true); else if (problem is not null) Toast("Stopped");
            Current?.Refresh();
            ShowStrip();
        });
        StateChanged += (_, _) =>
        {
            Root.Margin = new(WindowState == WindowState.Maximized ? 7 : 0); // Windows pushes a maximized window past the screen edge
            Max.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape && _answer is not null) { Answer(false); e.Handled = true; } };
        Closing += (_, e) =>
        {
            if (Host.Jobs.Current is not { } job) return;
            e.Cancel = true;
            _ = AskToClose(job.Title);
        };
    }

    private const string Terms = @"SOFTWARE\Duskbar";

    /// <summary>Asked once, before anything can be changed.</summary>
    protected override async void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        using (var had = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(Terms)) if (Host.Practice || had?.GetValue("Agreed") is not null) return;
        if (!await Ask("Before you start", "Duskbar Cleaner changes Windows settings, removes apps and deletes temporary files. Settings can be put back here. Removed programs and deleted files can't, so keep a backup of what matters to you.\n\nIt is free and comes without any warranty. By pressing Agree you accept its terms and license, which are on github.com/acemakesgames/duskbar.", "Agree", no: "Close")) { Close(); return; }
        using var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(Terms); key.SetValue("Agreed", 1);
    }

    /// <summary>Draws the pages that show nothing personal to pictures, for the project's page: --practice --shots folder.</summary>
    internal async void Pictures(string folder)
    {
        Brand.Text = "Duskbar Cleaner"; WindowStartupLocation = WindowStartupLocation.Manual; (Left, Top) = (-4000, 0);
        foreach (var (page, name) in new[] { (0, "home"), (1, "debloat"), (4, "tweaks"), (5, "apps"), (6, "repair") })
        {
            Tabs.SelectedIndex = page; await Task.Delay(page == 0 ? 6000 : 3000);
            var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(ActualWidth * 2), (int)(ActualHeight * 2), 192, 192, PixelFormats.Pbgra32); b.Render(this);
            var png = new System.Windows.Media.Imaging.PngBitmapEncoder(); png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b));
            using var f = System.IO.File.Create(System.IO.Path.Combine(folder, $"cleaner {name}.png")); png.Save(f);
        }
        Close();
    }

    private async Task AskToClose(string title)
    {
        if (!await Ask("Stop and close?", $"Still busy: {title}. Closing now can leave it half done.", "Stop and close", danger: true)) return;
        Host.Jobs.Stop();
        Application.Current.Shutdown();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        int dark = 1, round = 2;
        DwmSetWindowAttribute(h, 20, ref dark, 4);
        DwmSetWindowAttribute(h, 33, ref round, 4);
    }

    // ---- Pages

    private Page? Current => Tabs.SelectedIndex < 0 ? null : (Page?)((Border)Pages.Children[Tabs.SelectedIndex]).Child;

    private const int AppsTab = 5;
    public IEnumerable<string> PickedApps => ((Border)Pages.Children[AppsTab]).Child is AppsPage a ? a.PickedIds : [];
    public void PickApps(IEnumerable<string> ids) => ((AppsPage)(((Border)Pages.Children[AppsTab]).Child ??= Make[AppsTab]())).Pick(ids);

    public void GoTo(int index) => Tabs.SelectedIndex = index;

    private void OnTab(object sender, SelectionChangedEventArgs e)
    {
        var i = Tabs.SelectedIndex;
        if (i < 0 || e.OriginalSource != Tabs) return;
        var place = (Border)Pages.Children[i];
        var page = (Page)(place.Child ??= Make[i]());
        Pages.SelectedIndex = i;
        page.Refresh();
    }

    // ---- Strip

    private void OnJob()
    {
        // Quick changes finish before the strip would even appear.
        if (Host.Jobs.Current is null || Strip.Visibility == Visibility.Visible) ShowStrip();
        else if (!_strip.IsEnabled) _strip.Start();
    }

    private void ShowStrip()
    {
        var job = Host.Jobs.Current;
        var needs = Host.Engine.Pending;
        Strip.Visibility = job is not null || needs != 0 || _offerLog ? Visibility.Visible : Visibility.Collapsed;
        LogButton.Visibility = job is not null || _offerLog ? Visibility.Visible : Visibility.Collapsed;
        Bar.Visibility = job?.Progress is null ? Visibility.Hidden : Visibility.Visible;
        if (job is not null)
        {
            (StripTitle.Text, StripText.Text, StripButton.Content) = (job.Title, job.Status.Length > 0 ? job.Status : "Working", "Stop");
            if (job.Progress is { } p) Motion.Animate(Bar, WidthProperty, ActualWidth * p, 300);
        }
        else
        {
            Bar.BeginAnimation(WidthProperty, null);
            Bar.Width = 0;
            (StripTitle.Text, StripText.Text, StripButton.Content) =
                (needs & Needs.Restart) != 0 ? ("Restart to finish", "Some changes take effect after Windows restarts.", "Restart Windows") :
                (needs & Needs.SignOut) != 0 ? ("Sign out to finish", "Some changes take effect the next time you sign in.", "Sign out") :
                (needs & Needs.Explorer) != 0 ? ("Refresh the taskbar to finish", "It disappears for a moment, and open folders close.", "Refresh") : ("Something didn't work", "Details shows what Windows said.", "Dismiss");
        }
    }

    private async void OnStripButton(object sender, RoutedEventArgs e)
    {
        var needs = Host.Engine.Pending;
        if (Host.Jobs.Current is not null) { Host.Jobs.Stop(); StripText.Text = "Stopping after this step"; }
        else if ((needs & (Needs.Restart | Needs.SignOut)) != 0)
        {
            var restart = (needs & Needs.Restart) != 0;
            if (!await Ask(restart ? "Restart Windows now?" : "Sign out now?", "Save your work first. All open apps close.", restart ? "Restart" : "Sign out")) return;
            await Shell.Run(Path.Combine(Shell.System32, "shutdown.exe"), restart ? "/r /t 0" : "/l");
        }
        else if (needs != 0) await Host.Jobs.Run("Refreshing the taskbar", async _ => { if (!Host.Practice) await Pc.RestartExplorer(); Host.Engine.ClearPending(Needs.Explorer); });
        else { _offerLog = false; ShowStrip(); }
    }

    private async void OnLog(object sender, RoutedEventArgs e)
    {
        var log = Host.Jobs.Log;
        if (await Ask("Details", log.Length > 6000 ? "…" + log.Substring(log.Length - 6000) : log, "Copy", no: "Close")) Clipboard.SetText(log);
    }

    // ---- Questions

    /// <param name="check">Shows a ticked box with this text. <see cref="Checked"/> tells whether it stayed ticked.</param>
    public Task<bool> Ask(string title, string text, string yes, bool danger = false, string? check = null, string no = "Cancel")
    {
        _answer?.TrySetResult(false);
        var answer = _answer = new();
        (SheetTitle.Text, SheetText.Text, SheetYes.Content, SheetNo.Content) = (title, text, yes, no);
        SheetYes.Background = (Brush)FindResource(danger ? "Danger" : "Accent");
        SheetCheck.Visibility = check is null ? Visibility.Collapsed : Visibility.Visible;
        (SheetCheck.Content, SheetCheck.IsChecked) = (check, check is not null);
        Scrim.Visibility = Sheet.Visibility = Visibility.Visible;
        Motion.Animate(Scrim, OpacityProperty, 1, 200);
        Motion.Animate(Sheet, OpacityProperty, 1, 160, from: 0);
        Motion.Animate((TranslateTransform)Sheet.RenderTransform, TranslateTransform.YProperty, 0, 480, Motion.Spring, from: 40);
        (danger ? SheetNo : SheetYes).Focus();
        return answer.Task;
    }

    public bool Checked => SheetCheck.IsChecked == true;

    private void Answer(bool yes)
    {
        var answer = _answer;
        _answer = null;
        Motion.Animate(Sheet, OpacityProperty, 0, 120);
        Motion.Animate(Scrim, OpacityProperty, 0, 160, done: () => { if (_answer is null) Scrim.Visibility = Sheet.Visibility = Visibility.Collapsed; });
        answer?.TrySetResult(yes);
    }

    private void OnSheetYes(object sender, RoutedEventArgs e) => Answer(true);
    private void OnSheetNo(object sender, RoutedEventArgs e) => Answer(false);
    private void OnScrim(object sender, MouseButtonEventArgs e) => Answer(false);

    // ---- Messages

    public void Toast(string text, bool error = false)
    {
        ToastText.Text = text;
        ToastText.Foreground = (Brush)FindResource(error ? "Danger" : "Text");
        _toast.Stop();
        _toast.Interval = TimeSpan.FromSeconds(error ? 8 : 4);
        _toast.Start();
        ShowToast(true);
    }

    private void ShowToast(bool open)
    {
        Motion.Animate(ToastPill, OpacityProperty, open ? 1 : 0, 180);
        Motion.Animate((TranslateTransform)ToastPill.RenderTransform, TranslateTransform.YProperty, open ? 0 : 60, open ? 520 : 260, open ? Motion.Spring : null);
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
}

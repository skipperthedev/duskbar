// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using Duskbar.Core;
using Duskbar.UI;

namespace Duskbar;

/// <summary>Everything the pages share.</summary>
public static class Host
{
    public static IRegistry Registry { get; private set; } = null!;
    public static TweakEngine Engine { get; private set; } = null!;
    public static Jobs Jobs { get; } = new();
    public static MainWindow Window { get; internal set; } = null!;
    public static bool Practice { get; private set; }

    public static void Start(bool practice)
    {
        Shell.Practice = Practice = practice;
        IRegistry registry = new WindowsRegistry();
        IServices services = new WindowsServices(registry);
        if (practice) (registry, services) = (new PracticeRegistry(registry), new PracticeServices(services));
        Registry = registry;
        Engine = new(registry, services, (script, cancel) => RunScript(script, Jobs.Current is { } job ? job.Line : null, cancel), live: !practice);
    }

    /// <summary>"#name" is a file in Scripts. Anything else is a command line.</summary>
    public static Task RunScript(string script, Action<string>? line, CancellationToken cancel) => script.StartsWith("#", StringComparison.Ordinal)
        ? Shell.PowerShell(Catalog.Text(script.Substring(1) + ".ps1"), line, cancel) : Shell.Command(script, line, cancel, 3010);

    public static Task<bool> RunScript(string title, string script, params (string, string)[] values) =>
        Jobs.Run(title, job => Shell.PowerShell(Catalog.Text(script + ".ps1"), job.Line, job.Cancel, values));

    /// <summary>Opens a page or a Windows tool.</summary>
    public static void Open(string target, string arguments = "")
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target, arguments) { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception e) { Window.Toast(e.Message, true); }
    }
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var single = new Mutex(true, "DuskbarCleaner.SingleInstance", out var first);
        if (!first) { MessageBox.Show("Duskbar Cleaner is already open.", "Duskbar Cleaner"); return; }

        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/DuskbarCleaner;component/UI/Styles.xaml", UriKind.Relative) });
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            if (Host.Window is { IsLoaded: true } w) w.Toast(e.Exception.Message, true);
            else { MessageBox.Show(e.Exception.ToString(), "Duskbar Cleaner couldn't start"); app.Shutdown(1); }
        };
        // The first page is made before Run starts, and what it awaits has to come back to this thread.
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher));
        if (!args.Contains("--practice") && Pc.IsAdministrator) Renamed.MoveAll(Microsoft.Win32.Registry.LocalMachine);
        // Without administrator rights nothing can be changed, so it only practices.
        Host.Start(args.Contains("--practice") || !Pc.IsAdministrator);
        Host.Window = new MainWindow();
        if (Host.Practice && args.Length == 3 && args[1] == "--shots") Host.Window.Pictures(args[2]);
        app.Run(Host.Window);
    }
}

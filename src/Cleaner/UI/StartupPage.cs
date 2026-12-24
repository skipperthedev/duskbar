// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Windows;
using System.Windows.Controls;
using Duskbar.Core;

namespace Duskbar.UI;

public sealed class StartupPage : ColumnPage
{
    private readonly Border _list = Group();

    public StartupPage()
    {
        Body.Children.Add(Heading("Apps that open with Windows"));
        Body.Children.Add(Muted("Turn off what you don't need right away. The app still works when you open it yourself. Leave on sound, touchpad and graphics helpers if you use their shortcuts."));
        Body.Children.Add(_list);
    }

    public override void Refresh()
    {
        var apps = StartupApps.Find(Host.Registry);
        Fill(_list, apps.Count == 0 ? [Line("Nothing starts with Windows", null)] : apps.Select(a => (UIElement)Line(a.Name, a.Publisher ?? a.File ?? "Unknown publisher",
            Switch(StartupApps.IsOn(Host.Registry, a), on =>
            {
                try { StartupApps.Set(Host.Registry, a, on); }
                catch (Exception e) when (e is UnauthorizedAccessException or System.Security.SecurityException or IOException) { Host.Window.Toast(e.Message, true); Refresh(); }
            }))));
    }
}

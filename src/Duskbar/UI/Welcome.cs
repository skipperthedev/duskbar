// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Duskbar.Notch;

/// <summary>Shown once before anything on the PC changes: what Duskbar does, the terms, and the choice about updates.</summary>
internal sealed class Welcome : Window
{
    public bool Agreed { get; private set; }

    public Welcome(Prefs p)
    {
        Title = "Welcome to Duskbar"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = null; ResizeMode = ResizeMode.NoResize; FontFamily = Look.Font;
        Width = 520; SizeToContent = SizeToContent.Height; WindowStartupLocation = WindowStartupLocation.CenterScreen; Icon = BitmapFrame.Create(new Uri("pack://application:,,,/duskbar.ico"));
        TextBlock Text(string t, double size, Brush color, double below) { var s = Look.Say(t, size, color); s.TextWrapping = TextWrapping.Wrap; s.TextTrimming = TextTrimming.None; s.Margin = new(0, 0, 0, below); s.LineHeight = size * 1.45; return s; }
        FrameworkElement Tick(string name, string note, bool on, Action<bool> set)
        {
            var mark = Look.Icon("\uE73E", 13, Look.OnAccent); var box = new Border { Width = 22, Height = 22, CornerRadius = new(7), Child = mark, Margin = new(0, 0, 12, 0) };
            var words = new StackPanel { Children = { Look.Say(name, 14), Look.Say(note, 12.5, Look.Dim) } };
            Button b = null!;
            void Draw() { box.Background = on ? Look.Accent : Look.CardHover; mark.Visibility = on ? Visibility.Visible : Visibility.Hidden; AutomationProperties.SetName(b, name + (on ? ", on" : ", off")); }
            b = Look.Press(new StackPanel { Orientation = Orientation.Horizontal, Children = { box, words } }, name, () => { on = !on; set(on); Draw(); }, Look.Card, Look.CardHover, 14);
            b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new(14, 11, 14, 12); b.Margin = new(0, 0, 0, 8); b.Focusable = true; Draw(); return b;
        }
        Button Link(string name, string file) { var b = Look.Press(Look.Say(name, 12.5, Look.Dim), name, () => Process.Start(new ProcessStartInfo($"{Update.Page}/blob/main/{file}") { UseShellExecute = true })?.Dispose()); b.Margin = new(0, 0, 18, 0); b.Focusable = true; return b; }

        var go = Look.Pill("Agree and start", () => { Agreed = true; Close(); }, true); go.Focusable = true; go.IsDefault = true;
        var no = Look.Pill("Not now", Close); no.Focusable = true; no.Margin = new(0, 0, 8, 0);
        var foot = new DockPanel { Margin = new(0, 14, 0, 0) }; var right = new StackPanel { Orientation = Orientation.Horizontal, Children = { no, go } }; DockPanel.SetDock(right, Dock.Right);
        foot.Children.Add(right); foot.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { Link("Terms", "TERMS.md"), Link("License", "LICENSE.md"), Link("Privacy", "PRIVACY.md") } });
        Content = new Border
        {
            Background = Look.Back, BorderBrush = Look.Edge, BorderThickness = new(1), CornerRadius = new(26), Padding = new(30, 26, 30, 24),
            Child = new StackPanel { Children = {
                Text("Welcome to Duskbar", 24, Look.Text, 8),
                Text("Duskbar puts a notch at the top of your screen and a dock in place of the taskbar. It also replaces the Start menu and colours your windows to match. Quit it, and the taskbar and your colours come back.", 14, Look.Dim, 16),
                Tick("Start with Windows", "So the notch and dock are there every time.", false, v => SettingsWindow.StartWithWindows(v)),
                Tick("Update by itself", "Asks GitHub once a day for a newer version.", p.Updates == "Automatic", v => p.Updates = v ? "Automatic" : "Off"),
                Text("Duskbar is free and comes without any warranty. By pressing Agree you accept its terms and license.", 12.5, Look.Dim, 0) , foot } },
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
    }
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace Duskbar.Notch;

/// <summary>A page of Windows' own Settings. Ours is the page here that covers the same thing, if there is one.</summary>
internal sealed record WinPage(string Group, string Name, string Address, string Words = "", string? Ours = null);

internal static class WinPages
{
    public static readonly WinPage[] All =
    [
        new("System", "Display", "display", "screen resolution refresh rate hz scale monitor hdr"), new("System", "Night light", "nightlight", "blue warm colours"), new("System", "Graphics", "display-advancedgraphics", "gpu games"),
        new("System", "Sound", "sound", "volume speakers headphones", "System"), new("System", "Volume of each app", "apps-volume", "mixer"), new("System", "Notifications", "notifications", "banners do not disturb"),
        new("System", "Power", "powersleep", "sleep screen off timeout", "System"), new("System", "Storage", "storagesense", "disk space clean"), new("System", "Multitasking", "multitasking", "snap alt tab virtual desktops"),
        new("System", "Clipboard", "clipboard", "history copy"), new("System", "Remote Desktop", "remotedesktop"), new("System", "About this PC", "about", "version rename name specifications", "System"),
        new("System", "Recovery", "recovery", "reset advanced startup"), new("System", "Activation", "activation", "product key licence"), new("System", "Troubleshoot", "troubleshoot", "fix problems"),
        new("Devices", "Bluetooth", "bluetooth", "pair headset controller", "Devices"), new("Devices", "Connected devices", "connecteddevices", "add"), new("Devices", "Printers and scanners", "printers", "print"),
        new("Devices", "Mouse", "mousetouchpad", "pointer speed scroll", "Devices"), new("Devices", "Typing", "typing", "keyboard autocorrect"), new("Devices", "Pen", "pen", "ink"), new("Devices", "AutoPlay", "autoplay", "usb"), new("Devices", "USB", "usb"),
        new("Network", "Network status", "network-status", "internet connection", "Network"), new("Network", "Wi-Fi", "network-wifi", "wireless", "Network"), new("Network", "Ethernet", "network-ethernet", "cable"), new("Network", "Mobile hotspot", "network-mobilehotspot", "share internet"), new("Network", "Data usage", "datausage"),
        new("Personalize", "Wallpaper", "personalization-background", "background picture", "Look"), new("Personalize", "Colours", "colors", "accent dark light mode", "Look"), new("Personalize", "Lock screen", "lockscreen"), new("Personalize", "Themes", "themes"), new("Personalize", "Fonts", "fonts"), new("Personalize", "Windows' taskbar", "taskbar", "icons"), new("Personalize", "Windows' Start", "personalization-start"),
        new("Apps", "Installed apps", "appsfeatures", "uninstall remove programs"), new("Apps", "Default apps", "defaultapps", "browser open with"), new("Apps", "Startup", "startupapps", "start with windows autostart", "Apps"), new("Apps", "Windows features", "optionalfeatures", "optional"),
        new("Accounts", "Your account", "yourinfo", "picture name profile"), new("Accounts", "Sign-in options", "signinoptions", "password pin hello"), new("Accounts", "Email and accounts", "emailandaccounts"), new("Accounts", "Family", "family-group"), new("Accounts", "Other users", "otherusers"), new("Accounts", "Backup", "backup", "sync onedrive"),
        new("Time and language", "Date and time", "dateandtime", "clock timezone"), new("Time and language", "Language and region", "regionlanguage", "keyboard layout format"), new("Time and language", "Speech", "speech", "voice"),
        new("Gaming", "Game Bar", "gaming-gamebar", "xbox"), new("Gaming", "Captures", "gaming-gamedvr", "record clips"), new("Gaming", "Game Mode", "gaming-gamemode"),
        new("Accessibility", "Text size", "easeofaccess-display", "bigger"), new("Accessibility", "Visual effects", "easeofaccess-visualeffects", "animations transparency"), new("Accessibility", "Mouse pointer", "easeofaccess-mousepointer", "cursor size colour"), new("Accessibility", "Magnifier", "easeofaccess-magnifier", "zoom"), new("Accessibility", "Contrast themes", "easeofaccess-highcontrast"), new("Accessibility", "Narrator", "easeofaccess-narrator", "screen reader"), new("Accessibility", "Captions", "easeofaccess-closedcaptioning", "subtitles"), new("Accessibility", "Keyboard help", "easeofaccess-keyboard", "sticky keys"),
        new("Privacy and security", "Windows Security", "windowsdefender", "virus defender firewall"), new("Privacy and security", "Privacy", "privacy", "tracking diagnostics"), new("Privacy and security", "Location", "privacy-location"), new("Privacy and security", "Camera", "privacy-webcam"), new("Privacy and security", "Microphone", "privacy-microphone"), new("Privacy and security", "For developers", "developers", "developer mode"), new("Privacy and security", "Search permissions", "search-permissions"),
        new("Windows Update", "Windows Update", "windowsupdate", "updates"), new("Windows Update", "Update history", "windowsupdate-history"), new("Windows Update", "Advanced update options", "windowsupdate-options", "active hours"),
        new("Duskbar", "Notch", "", "island shape size corners opening", "Notch"), new("Duskbar", "Tabs in the notch", "", "clipboard history order", "Tabs"), new("Duskbar", "Dock", "", "taskbar hide icons float", "Dock"), new("Duskbar", "Start menu", "", "windows key", "Start"),
        new("Duskbar", "Desktop clock", "", "font 24 hours", "Clock"), new("Duskbar", "Live help", "", "ai guide gemini chatgpt claude assistant key", "Live help"), new("Duskbar", "Weather, second clock and game strip", "", "widgets microphone fps", "Extras"), new("Duskbar", "Updates and backup of your settings", "", "version about terms license export import", "General"),
    ];

    public static IEnumerable<WinPage> Find(string text)
    {
        var words = text.Split([' '], StringSplitOptions.RemoveEmptyEntries);
        return All.Where(p => words.All(w => p.Name.Has(w) || p.Words.Has(w) || p.Group.Has(w))).OrderBy(p => p.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : p.Name.Has(text) ? 1 : 2);
    }

    /// <summary>Opens our page when there is one, or else Windows' own.</summary>
    public static void Open(WinPage page) { if (page.Ours is { } ours) Host.Now.OpenSettings(ours); else OpenApps.Launch("ms-settings:" + page.Address); }
}

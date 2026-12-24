// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using Duskbar.Core;

namespace Duskbar.Notch;

/// <summary>Everything the settings page can change. Kept as a small JSON file next to nothing else.</summary>
public sealed class Prefs
{
    public bool Agreed { get; set; }                       // to the terms, asked once
    public string Updates { get; set; } = "Off";           // Automatic, Ask, Off
    public bool Notch { get; set; } = true;
    public string Shape { get; set; } = "Notch";          // Notch, Island
    public double OpenSize { get; set; } = .75;
    public double RestSize { get; set; } = .8;
    public double RestWidth { get; set; } = 1;
    public double Corners { get; set; } = 1;
    public double Opacity { get; set; } = 1;
    public bool Outline { get; set; }
    public string Place { get; set; } = "Centre";          // Left, Centre, Right
    public string Middle { get; set; } = "Clock";          // Clock, Song, Nothing
    public bool RestCover { get; set; } = true;
    public bool RestBars { get; set; } = true;
    public string Maximized { get; set; } = "Line";        // Line, Stay, Hide
    public bool OnlyMusic { get; set; }                    // no notch while nothing plays
    public double OpenDelay { get; set; } = 110;
    public double CloseDelay { get; set; } = 320;
    public string Speed { get; set; } = "Normal";          // Calm, Normal, Quick
    public double PeekSeconds { get; set; } = 3;
    public bool StartOnMusic { get; set; }
    public bool WheelVolume { get; set; } = true;
    public bool MiddlePlay { get; set; } = true;
    public bool MusicVolume { get; set; }
    public bool MusicBadge { get; set; }
    public bool MusicWave { get; set; } = true;
    public bool Glide { get; set; } = true;                // a button for Glide, when this PC has it
    public string GlidePath { get; set; } = "";
    public bool PaintWindows { get; set; } = true;
    public List<string> WindowsBefore { get; set; } = [];  // Windows' colours from before, to put back
    public List<string> PinsSeen { get; set; } = [];       // taskbar pins already passed to the dock
    public bool Lyrics { get; set; }                       // asks lrclib.net
    public string WeatherPlace { get; set; } = "";         // asks open-meteo.com once a town is set
    public string Degrees { get; set; } = "Celsius";
    public string WorldClock { get; set; } = "";
    public string WorldName { get; set; } = "";
    public List<string> Reminders { get; set; } = [];
    public bool GameStrip { get; set; }
    public string GamePlace { get; set; } = "Centre";
    public bool MicKey { get; set; }
    public bool Guide { get; set; } = true;                // the AI helper's button on the dock
    public string GuideAi { get; set; } = "Gemini";        // Gemini, ChatGPT, Claude, Other. The keys are kept apart, see Keys
    public string GuideGemini { get; set; } = "";          // another model than the usual one
    public string GuideChatGpt { get; set; } = "";
    public string GuideClaude { get; set; } = "";
    public string GuideOther { get; set; } = "";
    public string GuideAddress { get; set; } = "";
    public bool GuideSpeaks { get; set; } = true;
    public bool GuideThink { get; set; } = true;           // reasons before each step, a little slower and smarter
    public bool GuideMic { get; set; }
    public bool GuideShortcut { get; set; }                     // Ctrl+Alt+H opens it
    public bool GuideInterrupt { get; set; }
    public string GuideUse { get; set; } = "Light";        // Light, Normal, Full: how much of the AI's limit it may use
    public string Hours { get; set; } = "Windows";         // Windows, 12, 24
    public List<string> TabOrder { get; set; } = [];
    public string OpenOn { get; set; } = "Hover";          // Hover, Click
    public bool Announce { get; set; } = true;             // shows the song for a moment when it changes
    public bool Bars { get; set; } = true;
    public string Tab { get; set; } = "music";
    public List<string> HiddenTabs { get; set; } = [];

    public bool Dock { get; set; } = true;
    public string DockHide { get; set; } = "Smart";        // Smart, Never, Always
    public double DockSize { get; set; } = 1;
    public bool DockMedia { get; set; } = true;
    public bool DockSeconds { get; set; }
    public bool DockFloat { get; set; }
    public double DockIcon { get; set; } = 30;
    public double DockGap { get; set; } = 3;
    public double DockDelay { get; set; } = 450;
    public bool DockDots { get; set; } = true;
    public bool DockHidden { get; set; } = true;
    public bool DockNet { get; set; } = true;
    public bool DockVolume { get; set; } = true;
    public bool DockClock { get; set; } = true;
    public bool DockDate { get; set; } = true;
    public bool DockBell { get; set; } = true;
    public List<string> Pins { get; set; } = [];
    public bool PinsRead { get; set; }

    public bool Start { get; set; } = true;                // our Start menu instead of Windows'
    public bool WinSettings { get; set; } = true;          // Win+I opens our settings
    public double StartSize { get; set; } = 1;
    public bool StartAll { get; set; } = true;
    public List<string> StartPins { get; set; } = [];
    public bool StartPinsRead { get; set; }

    public string Theme { get; set; } = "Black";           // Black, Graphite
    public string Accent { get; set; } = "#F2F1EE";
    public bool ArtColors { get; set; } = true;
    public bool ArtMoves { get; set; } = true;
    public double ArtStrength { get; set; } = .9;
    public bool DesktopClock { get; set; } = true;
    public double ClockSize { get; set; } = .8;
    public double ClockOpacity { get; set; } = 1;
    public string ClockPlace { get; set; } = "Middle";     // Top, Middle, Bottom
    public string ClockFont { get; set; } = "Bahnschrift";
    public bool ClockWhite { get; set; }
    public bool ClockDay { get; set; } = true;
    public bool ClockDate { get; set; } = true;
    public bool ClockTime { get; set; } = true;

    public bool Clipboard { get; set; } = true;
    public List<string> Shelf { get; set; } = [];
    public List<string> Sites { get; set; } = ["https://music.youtube.com", "https://www.youtube.com", "https://open.spotify.com"];
    public string Channel { get; set; } = "";

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Duskbar");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    public static Prefs Load()
    {
        // The settings of this program under its earlier names.
        foreach (var name in new[] { "WinDock", "Defog Notch" })
        {
            var old = Path.Combine(Path.GetDirectoryName(Folder), name);
            try { if (!Directory.Exists(Folder) && Directory.Exists(old)) Directory.Move(old, Folder); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        try { var p = Read(File.ReadAllText(FilePath)); p.Agreed |= p.PinsRead && !File.ReadAllText(FilePath).Contains("\"Agreed\""); return p; } // from before it was asked
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException) { return new(); }
    }

    /// <summary>How far each slider goes, and the limits for a file edited by hand.</summary>
    public static readonly (string Name, double Low, double High)[] Ranges =
    [
        (nameof(OpenSize), .5, 1.3), (nameof(RestSize), .5, 1.3), (nameof(RestWidth), .7, 1.8), (nameof(Corners), 0, 1.4), (nameof(Opacity), .4, 1), (nameof(OpenDelay), 0, 800), (nameof(CloseDelay), 100, 2000), (nameof(PeekSeconds), 1, 10),
        (nameof(DockSize), .6, 1.3), (nameof(DockIcon), 20, 38), (nameof(DockGap), 0, 12), (nameof(DockDelay), 100, 2000), (nameof(StartSize), .75, 1.2), (nameof(ClockSize), .3, 1.4), (nameof(ClockOpacity), .15, 1), (nameof(ArtStrength), .2, 1),
    ];

    /// <summary>Unknown or damaged entries keep their normal value, so a bad file never stops the notch.</summary>
    public static Prefs Read(string json)
    {
        var prefs = new Prefs();
        if (Json.Parse(json) is not Dictionary<string, object?> map) return prefs;
        foreach (var p in typeof(Prefs).GetProperties().Where(p => p.CanWrite && !p.GetGetMethod().IsStatic))
        {
            if (!map.TryGetValue(p.Name, out var v) || v is null) continue;
            if (p.PropertyType == typeof(List<string>)) { if (v is List<object?> l) p.SetValue(prefs, l.OfType<string>().ToList()); }
            else if (v.GetType() == p.PropertyType) p.SetValue(prefs, v);
        }
        foreach (var (name, low, high) in Ranges)
        {
            var p = typeof(Prefs).GetProperty(name);
            var v = (double)p.GetValue(prefs);
            p.SetValue(prefs, double.IsNaN(v) ? p.GetValue(new Prefs()) : Polyfill.Clamp(v, low, high));
        }
        return prefs;
    }

    public string Write() => Json.Write(typeof(Prefs).GetProperties().Where(p => p.CanWrite && !p.GetGetMethod().IsStatic).ToDictionary(p => p.Name, p => (object?)p.GetValue(this)));

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var fresh = FilePath + ".new";
            File.WriteAllText(fresh, Write());
            if (File.Exists(FilePath)) File.Replace(fresh, FilePath, null); else File.Move(fresh, FilePath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

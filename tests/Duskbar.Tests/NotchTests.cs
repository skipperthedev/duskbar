using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Duskbar.Notch;
using Xunit;

public class NotchTests
{
    private static readonly Native.Box Screen = new() { Right = 1920, Bottom = 1080 };

    [Theory]
    [InlineData(0, 0, 1920, 1080, false, false, Front.Fullscreen)]   // a borderless game
    [InlineData(0, 0, 1920, 1080, false, true, Front.Fullscreen)]
    [InlineData(-8, -8, 1928, 1088, true, true, Front.Maximized)]    // a maximized window while the taskbar is away
    [InlineData(0, 0, 1920, 1080, true, false, Front.Fullscreen)]
    [InlineData(200, 100, 1400, 900, false, true, Front.Window)]
    [InlineData(0, 0, 1920, 1040, false, true, Front.Window)]
    public void Tells_a_game_from_a_maximized_window(int l, int t, int r, int b, bool zoomed, bool framed, Front want) =>
        Assert.Equal(want, Watch.Judge(new() { Left = l, Top = t, Right = r, Bottom = b }, Screen, zoomed, framed));

    [Fact]
    public void An_icon_that_was_missing_is_looked_up_again()
    {
        var f = Path.Combine(Path.GetTempPath(), "Duskbar icon " + Guid.NewGuid().ToString("N") + ".txt");
        Assert.Null(ShellImage.Get(f, 48, false)); File.WriteAllText(f, "x");
        try { Assert.NotNull(ShellImage.Get(f, 48, false)); } finally { File.Delete(f); }
    }

    [Fact]
    public void Key_presses_have_the_layout_Windows_expects() => Assert.Equal((40, 8, 12),
        (System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.Key)), (int)System.Runtime.InteropServices.Marshal.OffsetOf(typeof(Native.Key), "Code"), (int)System.Runtime.InteropServices.Marshal.OffsetOf(typeof(Native.Key), "Flags")));

    [Fact]
    public void Settings_survive_a_round_trip()
    {
        var p = new Prefs { Dock = false, OpenSize = 1.15, Accent = "#E5314B", HiddenTabs = ["chat"], Sites = ["https://a.b"], Channel = "quote\"\\é" };
        var q = Prefs.Read(p.Write());
        Assert.Equal((false, 1.15, "#E5314B", "quote\"\\é"), (q.Dock, q.OpenSize, q.Accent, q.Channel));
        Assert.Equal(["chat"], q.HiddenTabs);
        Assert.Equal(p.Write(), q.Write());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"Dock\":\"yes\",\"OpenSize\":900,\"HiddenTabs\":3,\"Unknown\":1,\"Accent\":null}")]
    public void Damaged_settings_fall_back(string json)
    {
        var p = Prefs.Read(json);
        Assert.True(p.Dock); Assert.InRange(p.OpenSize, .5, 1.3); Assert.Empty(p.HiddenTabs); Assert.Equal("#F2F1EE", p.Accent);
    }

    [Theory]
    [InlineData("youtube.com", "https://youtube.com")]
    [InlineData("https://a.b/c/", "https://a.b/c")]
    [InlineData("", null)]
    [InlineData("javascript://alert(1)", null)]
    [InlineData("file://C:/x", null)]
    [InlineData("hello", null)]
    public void Only_web_addresses_become_sites(string typed, string? want) => Assert.Equal(want, SitesTab.Clean(typed));

    [Fact]
    public void Password_managers_stay_out_of_the_clipboard_list()
    {
        var hidden = new DataObject(DataFormats.UnicodeText, "hunter2"); hidden.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream([1]));
        var kept = new DataObject(DataFormats.UnicodeText, "hunter2"); kept.SetData("CanIncludeInClipboardHistory", new MemoryStream([0, 0, 0, 0]));
        Assert.Null(Clips.Take(hidden)); Assert.Null(Clips.Take(kept)); Assert.Null(Clips.Take(null));
        Assert.Equal(ClipKind.Text, Clips.Take(new DataObject(DataFormats.UnicodeText, "hello there"))!.Kind);
        Assert.Equal(ClipKind.Link, Clips.Take(new DataObject(DataFormats.UnicodeText, "https://a.b/c"))!.Kind);
    }

    [Fact]
    public void The_clipboard_list_stays_short_and_has_no_doubles()
    {
        var clips = new Clips();
        for (var i = 0; i < 100; i++) clips.Add(new(ClipKind.Text, "copy " + i % 60));
        Assert.Equal(Clips.Most, clips.Items.Count);
        Assert.Equal(clips.Items.Count, clips.Items.Select(c => c.Text).Distinct().Count());
        for (var i = 0; i < 20; i++) clips.Add(new(ClipKind.Image, "") { Picture = new byte[i + 1] });
        Assert.Equal(Clips.MostPictures, clips.Items.Count(c => c.Kind == ClipKind.Image));
    }

    [Theory]
    [InlineData(0, 0, 0)] [InlineData(20, 20, 90)] [InlineData(120, 0, 0)] [InlineData(255, 255, 255)]
    public void Cover_colours_are_always_readable_on_black(byte r, byte g, byte b)
    {
        var pixels = new byte[64 * 64 * 4];
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (b, g, r, 255);
        var c = Media.TintOf(BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 256));
        Assert.True(.3 * c.R + .59 * c.G + .11 * c.B > 140, c.ToString());
    }

    [Theory]
    [InlineData("photo.png", "photo.png")]
    [InlineData("a very long file name.mp4", "a very....mp4")]
    public void Long_names_keep_their_ending(string name, string want) => Assert.Equal(want, ShelfTab.Short(name));

    private const int Win = 0x5B, I = 0x49, S = 0x53, E = 0x45;
    private static WinKeyRules Rules() => new() { Start = true, Settings = true };

    [Fact]
    public void The_Windows_key_alone_opens_Start()
    {
        var r = Rules();
        Assert.Equal(KeyAct.Pass, r.See(Win, true, false, false)); Assert.Equal(KeyAct.Pass, r.See(Win, true, true, false)); // held for a moment
        Assert.Equal(KeyAct.Start, r.See(Win, false, true, false));
    }

    [Fact]
    public void Win_and_a_letter_never_opens_Start_and_other_shortcuts_reach_Windows()
    {
        var r = Rules();
        r.See(Win, true, false, false);
        Assert.Equal(KeyAct.Pass, r.See(E, true, true, false)); Assert.Equal(KeyAct.Pass, r.See(E, false, true, false));
        Assert.Equal(KeyAct.Pass, r.See(Win, false, true, false));
    }

    [Fact]
    public void Win_I_opens_Settings_once_and_the_letter_is_not_typed()
    {
        var r = Rules();
        r.See(Win, true, false, false);
        Assert.Equal(KeyAct.Settings, r.See(I, true, true, false)); Assert.Equal(KeyAct.Eat, r.See(I, true, true, false)); Assert.Equal(KeyAct.Eat, r.See(I, false, true, false));
        Assert.Equal(KeyAct.Pass, r.See(Win, false, true, false));
        Assert.Equal(KeyAct.Pass, r.See(I, true, false, false)); Assert.Equal(KeyAct.Pass, r.See(I, false, false, false)); // plain typing afterwards
    }

    [Fact]
    public void Screenshots_games_and_switched_off_settings_are_left_alone()
    {
        var r = Rules();
        r.See(Win, true, false, false);
        Assert.Equal(KeyAct.Pass, r.See(0x10, true, true, false)); Assert.Equal(KeyAct.Pass, r.See(S, true, true, true)); // Win+Shift+S
        r.See(Win, false, true, true);
        r.Quiet = true; r.See(Win, true, false, false); Assert.Equal(KeyAct.Pass, r.See(Win, false, true, false));
        var off = new WinKeyRules(); off.See(Win, true, false, false); Assert.Equal(KeyAct.Pass, off.See(I, true, true, false)); Assert.Equal(KeyAct.Pass, off.See(Win, false, true, false));
    }

    [Fact]
    public void A_missed_release_does_not_confuse_the_next_press()
    {
        var r = Rules();
        r.See(Win, true, false, false); r.See(0x4C, true, true, false); // Win+L: the release happens on the lock screen, unseen
        Assert.Equal(KeyAct.Pass, r.See(I, true, false, false));
        r.See(Win, true, false, false); Assert.Equal(KeyAct.Start, r.See(Win, false, true, false));
    }

    [Theory]
    [InlineData("resolution", "Display")] [InlineData("mouse", "Mouse")] [InlineData("wallpaper", "Wallpaper")] [InlineData("uninstall", "Installed apps")]
    public void Settings_are_found_by_everyday_words(string typed, string first) => Assert.Equal(first, WinPages.Find(typed).First().Name);

    [Fact]
    public void The_background_uses_the_covers_own_colours()
    {
        var pixels = new byte[60 * 60 * 4];
        for (var i = 0; i < 3600; i++) (pixels[i * 4], pixels[i * 4 + 1], pixels[i * 4 + 2]) = (i % 60) switch { < 20 => ((byte)20, (byte)20, (byte)220), < 40 => ((byte)220, (byte)40, (byte)20), _ => ((byte)30, (byte)200, (byte)40) };
        var c = Media.PaletteOf(BitmapSource.Create(60, 60, 96, 96, PixelFormats.Bgr32, null, pixels, 240));
        Assert.Equal(3, c.Length);
        Assert.Contains(c, x => x.R > x.G && x.R > x.B); Assert.Contains(c, x => x.G > x.R && x.G > x.B); Assert.Contains(c, x => x.B > x.R && x.B > x.G);
        Assert.All(c, x => Assert.True(.3 * x.R + .59 * x.G + .11 * x.B < 110)); // white text stays readable
        Assert.Equal(3, Media.PaletteOf(BitmapSource.Create(60, 60, 96, 96, PixelFormats.Bgr32, null, new byte[60 * 60 * 4], 240)).Length); // an all-black cover
    }

    [Fact]
    public void Every_slider_starts_inside_its_range()
    {
        var p = new Prefs();
        foreach (var (name, low, high) in Prefs.Ranges) Assert.InRange((double)typeof(Prefs).GetProperty(name).GetValue(p), low, high);
    }

    [Theory]
    [InlineData("tea in 10 min", "tea", "2026-12-23T10:10", false)]
    [InlineData("in 2 hours call mum", "call mum", "2026-12-23T12:00", false)]
    [InlineData("call Sam at 17:30", "call Sam", "2026-12-23T17:30", false)]
    [InlineData("call Sam 9:15", "call Sam", "2026-12-24T09:15", false)]
    [InlineData("bins tomorrow 7pm", "bins", "2026-12-24T19:00", false)]
    [InlineData("stretch every day 9:00", "stretch", "2026-12-24T09:00", true)]
    [InlineData("lunch 12am", "lunch", "2026-12-24T00:00", false)]
    [InlineData("buy 3 eggs", "buy 3 eggs", null, false)]
    public void Reminders_understand_plain_words(string text, string words, string? when, bool daily)
    {
        var r = Reminder.Understand(text, new(2026, 12, 23, 10, 0, 0));
        Assert.Equal((words, when, daily), (r.Text, r.When?.ToString("yyyy-MM-ddTHH:mm"), r.Daily));
        Assert.Equal(r, Reminder.Read(r.Write()));
    }

    [Fact]
    public void A_daily_reminder_comes_back_and_a_single_one_does_not()
    {
        var now = new DateTime(2026, 12, 23, 10, 0, 0);
        Assert.Equal(now.Date.AddDays(1).AddHours(9), new Reminder(now.Date.AddDays(-3).AddHours(9), true, "x").Next(now)!.When);
        Assert.Null(new Reminder(now, false, "x").Next(now));
        Assert.Null(Reminder.Read("nonsense")); Assert.Null(Reminder.Read("||")); Assert.Null(Reminder.Read("not a date||milk")!.When);
    }

    [Theory]
    [InlineData("12*(3+4)", 84d)] [InlineData("2+3*4", 14d)] [InlineData("-2^2", -4d)] [InlineData("15% * 200", 30d)] [InlineData("1,5+1", 2.5)] [InlineData("7/2=", 3.5)]
    [InlineData("1/0", null)] [InlineData("2026", null)] [InlineData("discord", null)] [InlineData("2026-12-23", null)] [InlineData("3+", null)] [InlineData("(1+2", null)]
    public void Start_works_out_sums(string text, double? answer) => Assert.Equal(answer, Sum.Of(text) is { } v ? Math.Round(v, 9) : null);

    [Fact]
    public void Lyrics_are_read_in_order()
    {
        var l = Lyrics.Parse("[ar: Someone]\n[00:12.50]Second\n[00:01.00][01:00.00]First\n[00:20.00]\nno time");
        Assert.Equal([(1d, "First"), (12.5, "Second"), (20d, ""), (60d, "First")], l);
    }

    /// <summary>Reads the picture back the way a phone does: unmask, follow the zigzag, check the correction bytes, then the text.</summary>
    [Theory]
    [InlineData("http://192.168.100.100:65535/0123456789abcdef01234567/")] [InlineData("a")]
    public void The_phone_code_reads_back(string text)
    {
        var q = Qr.Make(text);
        var taken = new bool[33, 33];
        for (var x = 0; x < 33; x++) for (var y = 0; y < 33; y++) taken[x, y] = x == 6 || y == 6 || x < 9 && y < 9 || x > 24 && y < 9 || x < 9 && y > 24 || x is >= 24 and <= 28 && y is >= 24 and <= 28;
        var bits = Qr.Path(taken).Select(p => q[p.X, p.Y] ^ (p.X + p.Y) % 2 == 0).ToList();
        Assert.Equal(807, bits.Count); // 100 bytes and 7 spare, as the standard says for version 4
        var bytes = Enumerable.Range(0, 100).Select(i => Enumerable.Range(0, 8).Aggregate(0, (a, b) => a << 1 | (bits[i * 8 + b] ? 1 : 0))).ToArray();
        for (int i = 0, root = 1; i < 20; i++, root = Qr.Times(root, 2)) Assert.Equal(0, bytes.Aggregate(0, (a, b) => Qr.Times(a, root) ^ b));
        Assert.Equal(4, bytes[0] >> 4);
        var n = (bytes[0] & 15) << 4 | bytes[1] >> 4;
        Assert.Equal(text, new string([.. Enumerable.Range(0, n).Select(i => (char)((bytes[i + 1] & 15) << 4 | bytes[i + 2] >> 4))]));
    }

    [Fact]
    public async Task Files_go_only_to_whoever_has_the_code()
    {
        var file = Path.Combine(Path.GetTempPath(), "notch test é.bin"); var body = new byte[300_000]; new Random(5).NextBytes(body); File.WriteAllBytes(file, body);
        var ended = false; string address;
        using (var phone = new Phone([file], System.Net.IPAddress.Loopback, TimeSpan.FromMinutes(1)))
        using (var web = new System.Net.WebClient())
        {
            phone.Ended += () => ended = true; address = phone.Address;
            Assert.Contains("notch test", await web.DownloadStringTaskAsync(address));
            Assert.Equal(body, await web.DownloadDataTaskAsync(address + "0"));
            foreach (var bad in new[] { address + "1", address + "../x", address + "-1", new Uri(new Uri(address), "/").ToString(), address.Replace(address.Substring(address.Length - 4), "zzz/") })
                Assert.Equal(System.Net.HttpStatusCode.NotFound, ((System.Net.HttpWebResponse)(await Assert.ThrowsAsync<System.Net.WebException>(() => web.DownloadStringTaskAsync(bad))).Response).StatusCode);
        }
        Assert.True(ended);
        await Assert.ThrowsAsync<System.Net.WebException>(() => new System.Net.WebClient().DownloadStringTaskAsync(address));
        File.Delete(file);
    }

    [Fact]
    public void Bare_errors_from_Windows_are_caught()
    {
        Assert.True(new Exception("Element not found.").IsWindows());
        Assert.True(new System.Runtime.InteropServices.COMException().IsWindows());
        Assert.False(new NullReferenceException().IsWindows()); // a mistake of ours must still be reported
    }

    [Fact]
    public void New_taskbar_pins_reach_the_dock_and_removed_ones_leave()
    {
        List<string> dock = ["a.lnk", "own.exe"], seen = [];
        Assert.True(OpenApps.Sync(dock, seen, ["A.lnk", "b.lnk"]));
        Assert.Equal(["a.lnk", "own.exe", "b.lnk"], dock);
        dock.Remove("b.lnk"); // taken off the dock by hand
        Assert.False(OpenApps.Sync(dock, seen, ["A.lnk", "b.lnk"])); Assert.DoesNotContain("b.lnk", dock);
        Assert.True(OpenApps.Sync(dock, seen, ["b.lnk"])); Assert.Equal(["own.exe"], dock);
        Assert.True(OpenApps.Sync(dock, seen, ["b.lnk", "a.lnk"])); Assert.Equal(["own.exe", "a.lnk"], dock); // pinned again
    }

    [Fact]
    public void The_palette_for_Windows_goes_from_light_to_dark()
    {
        var p = Paint.PaletteOf(Color.FromRgb(200, 100, 50));
        Assert.Equal(32, p.Length); Assert.Equal([200, 100, 50, 0], p.Skip(12).Take(4).Select(b => (int)b));
        for (var i = 4; i < 28; i += 4) Assert.True(p[i] < p[i - 4]);
        Assert.Equal(0x0B0A09, Paint.Bgr("#090A0B"));
    }

    [Theory]
    [InlineData(@"C:\D\Discord.exe", @"C:\D\app-1.0.9\Discord.exe", true)] [InlineData(@"C:\D\Update.exe", @"C:\D\app-1.0.9\Discord.exe", true)] [InlineData(@"C:\D\a.exe", @"C:\d\A.exe", true)]
    [InlineData(@"C:\D\Discord.exe", @"C:\D\app-1.0.9\Other.exe", false)] [InlineData(@"C:\D\Discord.exe", @"C:\E\app-1\Discord.exe", false)]
    public void An_app_that_updates_itself_stays_under_its_pin(string pinned, string running, bool same) => Assert.Equal(same, Pin.Same(pinned, running));

    [Fact]
    public void A_screen_reader_can_really_flip_a_switch()
    {
        var clicks = 0; bool? on = null;
        var t = new Thread(() =>
        {
            var s = new Duskbar.UI.Toggle(); s.Click += (_, _) => clicks++;
            ((System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(s).GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)).Toggle();
            s.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); on = s.IsChecked;
        });
        t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join();
        Assert.Equal((1, true), (clicks, on));
    }
}

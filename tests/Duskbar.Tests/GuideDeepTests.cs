using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Duskbar.Notch;
using Frame = Duskbar.Notch.Frame;
using Map = System.Collections.Generic.Dictionary<string, object?>;

/// <summary>Whole sessions against a stand-in AI, with real windows on the screen and pretended clicks.</summary>
[Collection("Guide")]
public class GuideDeepTests
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static void Set(object o, string field, object? value) => o.GetType().GetField(field, Any)!.SetValue(o, value);
    private static T Get<T>(object o, string field) => (T)o.GetType().GetField(field, Any)!.GetValue(o)!;
    private static IEnumerable<string> Hello(Map m) => m.ContainsKey("setup") ? ["{\"setupComplete\":{}}"] : [];
    private static Ai Gemini(FakeAi f) => Ai.All[0] with { Address = $"ws://{f.At}/live" };
    private static Rect Of(FrameworkElement e) => new(e.PointToScreen(new(0, 0)), e.PointToScreen(new(e.ActualWidth, e.ActualHeight)));
    private static Point Mid(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
    private static string? TextOf(Map m) => m.In("realtimeInput").At<string>("text");
    private static bool IsPicture(Map m) => m.In("realtimeInput").In("video") is not null;

    /// <summary>One window thread for all of them, as in the app.</summary>
    private static readonly Dispatcher Ui = Begin();
    private static Exception? _loose;
    private static Dispatcher Begin()
    {
        var up = new BlockingCollection<Dispatcher>();
        var t = new Thread(() => { var d = Dispatcher.CurrentDispatcher; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(d)); d.UnhandledException += (_, e) => { _loose ??= e.Exception; e.Handled = true; }; up.Add(d); Dispatcher.Run(); }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA); t.Start(); return up.Take();
    }
    internal static async Task Run(Func<Task> play, int ms = 60000)
    {
        _loose = null; var work = Ui.InvokeAsync(play).Task.Unwrap();
        Assert.True(await Task.WhenAny(work, Task.Delay(ms)) == work, "It hung."); await work; Assert.True(_loose is null, _loose?.ToString());
    }

    private static async Task Until(Func<bool> ok, string what, int ms = 6000) { for (var i = 0; i < ms / 40 && !ok(); i++) await Task.Delay(40); Assert.True(ok(), what); }
    private static Task<Map> Next(FakeAi ai, Func<Map, bool> want, int ms = 8000) => Task.Run(() => ai.Wait(want, ms));
    private static void Empty(FakeAi ai) { while (ai.Got.TryTake(out _)) { } }

    private sealed class Stage : IDisposable
    {
        public readonly FakeAi Ai = new() { Answer = Hello };
        public readonly Host Host = new(false);
        public readonly Guide Guide;
        public readonly Window Page;
        public readonly Dictionary<string, Button> Buttons = [];
        public Stage(params string[] names)
        {
            Host.Prefs.GuideSpeaks = false; Guide = new(Host) { Pretend = true };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var n in names) { var b = new Button { Content = n, Width = 130, Height = 40, Margin = new(15) }; row.Children.Add(b); Buttons[n] = b; }
            Page = new() { Title = "Duskbar test page", WindowStyle = WindowStyle.None, ShowInTaskbar = false, Topmost = true, ShowActivated = false, Left = 260, Top = 220, Width = 190 * Math.Max(2, names.Length), Height = 170, Content = row, Background = Brushes.White };
        }
        public async Task Open(string use = "Light")
        {
            Host.Prefs.GuideUse = use; Page.Show(); await Task.Delay(300); Set(Guide, "_front", new WindowInteropHelper(Page).Handle);
            Assert.True(Guide.Start(Gemini(Ai), "k")); await Until(() => Guide.State == GuideState.On, "It never connected."); await Next(Ai, IsPicture);
        }
        public async Task Point(string name, string act = "click")
        {
            var (w, h) = Eyes.Screen; var p = Mid(Of(Buttons[name]));
            await Ai.Send($"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"1\",\"name\":\"point_at\",\"args\":{{\"x\":{(int)(p.X * 1000 / w)},\"y\":{(int)(p.Y * 1000 / h)},\"label\":\"{name}\",\"action\":\"{act}\"}}}}]}}}}");
            await Until(() => !Guide.Target.IsEmpty, "It never pointed.");
        }
        public void Click(string name) { var p = Mid(Of(Buttons[name])); Guide.Clicked((int)p.X, (int)p.Y); }
        public GuidePointer? Pointer => Get<GuidePointer?>(Guide, "_pointer");
        public void Dispose() { Guide.Dispose(); Page.Close(); Ai.Dispose(); }
    }

    [Fact]
    public Task A_closed_notch_leaves_memory() => Run(async () =>
    {
        var host = new Host(false); var old = new List<WeakReference>();
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        async Task Once() { var n = new NotchWindow(host) { Left = -4000 }; n.Show(); foreach (var t in Tab.All()) { n.Open(t.Id); await Task.Delay(30); } n.Close(); old.Add(new(n)); }
        for (var i = 0; i < 6; i++) await Once();
        for (var i = 0; i < 12 && old.Count(w => w.IsAlive) > 1; i++) { await Task.Delay(300); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
        Assert.InRange(old.Count(w => w.IsAlive), 0, 1);
    });

    // ---- What a service might send

    [Theory]
    [InlineData("")] [InlineData("nonsense")] [InlineData("[1,2]")] [InlineData("null")] [InlineData("{\"serverContent\":5}")] [InlineData("{\"toolCall\":{\"functionCalls\":\"x\"}}")]
    [InlineData("{\"toolCall\":{\"functionCalls\":[{}]}}")] [InlineData("{\"toolCall\":{\"functionCalls\":[{\"id\":\"1\",\"name\":\"point_at\",\"args\":{\"x\":\"left\",\"y\":null}}]}}")]
    [InlineData("{\"toolCall\":{\"functionCalls\":[{\"id\":\"1\",\"name\":\"format_disk\",\"args\":{}}]}}")]
    [InlineData("{\"serverContent\":{\"modelTurn\":{\"parts\":[{\"inlineData\":{\"data\":\"%%%\"}}]}}}")] [InlineData("{\"serverContent\":{\"outputTranscription\":{\"text\":7}}}")]
    [InlineData("{\"sessionResumptionUpdate\":{\"resumable\":\"yes\"}}")] [InlineData("{\"goAway\":{\"timeLeft\":\"5s\"}}")]
    public async Task Odd_messages_do_no_harm(string odd)
    {
        using var ai = new FakeAi { Answer = Hello }; var ready = new BlockingCollection<int>(); var words = new BlockingCollection<string>(); var hints = 0; string? failed = null;
        using var t = Talk.With(Gemini(ai), "k", "Light"); t.Ready = () => ready.Add(1); t.Said = words.Add; t.Pointed = _ => hints++; t.Failed = w => failed = w; t.Open(); Assert.True(ready.TryTake(out _, 8000));
        await ai.Send(odd); await ai.Send("{\"serverContent\":{\"outputTranscription\":{\"text\":\"still here\"}}}");
        Assert.True(words.TryTake(out var w, 8000)); Assert.Equal(("still here", 0, null), (w, hints, failed));
    }

    [Theory]
    [InlineData("{\"x\":0,\"y\":0}", true)] [InlineData("{\"x\":1000,\"y\":1000}", true)] [InlineData("{\"x\":1001,\"y\":5}", false)] [InlineData("{\"x\":-1,\"y\":5}", false)] [InlineData("{\"x\":5}", false)] [InlineData("{\"x\":\"5\",\"y\":\"5\"}", false)]
    public void Only_points_on_the_screen_count(string args, bool ok) => Assert.Equal(ok, Talk.Read((Map)Json.Parse(args)!, 1000, 1000) is not null);

    [Fact]
    public void A_line_that_keeps_dropping_ends_with_a_clear_word()
    {
        using var ai = new FakeAi(); ai.Answer = m => { Task.Run(async () => { await Task.Delay(60); ai.Drop(); }); return Hello(m); };
        var failed = new BlockingCollection<string>(); using var t = Talk.With(Gemini(ai), "k", "Light"); t.Failed = failed.Add; t.Open();
        Assert.True(failed.TryTake(out var why, 20000)); Assert.Contains("Gemini", why); Assert.InRange(ai.Calls.Count, 2, 5);
    }

    [Fact]
    public void Nobody_there_is_said_plainly()
    {
        var failed = new BlockingCollection<string>(); using var t = Talk.With(Ai.All[0] with { Address = "ws://localhost:9/x" }, "s3cret-key", "Light"); t.Failed = failed.Add; t.Open();
        Assert.True(failed.TryTake(out var why, 20000)); Assert.DoesNotContain("s3cret", why);
        using var h = Talk.With(Ai.All[3] with { Address = "http://localhost:9/v1", Model = "m" }, "", "Light"); h.Failed = failed.Add; h.Tell("x", true);
        Assert.True(failed.TryTake(out why, 20000)); Assert.Contains("isn't running", why);
    }

    [Fact]
    public void A_key_is_never_sent_on_to_another_address()
    {
        using var thief = new FakeAi(); using var ai = new FakeAi { Page = (_, _) => (307, $"http://{thief.At}/") };
        var failed = new BlockingCollection<string>(); using var t = Talk.With(Ai.All[2] with { Address = $"http://{ai.At}/v1/messages" }, "secret", "Light"); t.Failed = failed.Add; t.Tell("x", true);
        Assert.True(failed.TryTake(out _, 8000)); Assert.Empty(thief.Calls);
    }

    [Fact]
    public void A_newer_question_replaces_a_slow_one()
    {
        var n = 0; using var ai = new FakeAi(); ai.Page = (_, _) => { var mine = Interlocked.Increment(ref n); if (mine == 1) Thread.Sleep(1200); return (200, "{\"choices\":[{\"message\":{\"content\":\"{\\\"say\\\":\\\"answer " + mine + "\\\",\\\"point\\\":false}\"}}]}"); };
        var words = new BlockingCollection<string>(); var failed = new BlockingCollection<string>(); using var t = Talk.With(Ai.All[3] with { Address = $"http://{ai.At}/v1", Model = "m" }, "", "Light"); t.Said = words.Add; t.Failed = failed.Add;
        t.Tell("one", true); Thread.Sleep(300); t.Tell("two", true); Assert.True(words.TryTake(out var w, 8000)); Assert.Equal("answer 2", w); Assert.False(words.TryTake(out _, 1500)); Assert.Empty(failed);
    }

    [Fact]
    public void A_long_talk_stays_small()
    {
        using var ai = new FakeAi { Page = (_, _) => (200, "{\"choices\":[{\"message\":{\"content\":\"{\\\"say\\\":\\\"ok\\\"}\"}}]}") }; var ends = new BlockingCollection<int>();
        using var t = Talk.With(Ai.All[3] with { Address = $"http://{ai.At}/v1", Model = "m" }, "", "Light"); t.TurnEnded = () => ends.Add(1);
        for (var i = 0; i < 60; i++) { t.Show(new([1], 10, 10, [])); t.Tell("step " + i, true); Assert.True(ends.TryTake(out _, 8000)); }
        var last = ai.Got.Last().Maps("messages").ToList(); Assert.InRange(last.Count, 10, 26); Assert.Equal("system", last[0].Str("role")); Assert.Equal("user", last[1].Str("role"));
        for (var i = 2; i < last.Count; i++) Assert.NotEqual(last[i - 1].Str("role"), last[i].Str("role"));
    }

    // ---- What a person might do

    [Fact]
    public Task Typing_waits_for_Enter_and_scrolling_for_the_page_to_move() => Run(async () =>
    {
        using var s = new Stage("Search", "Other"); await s.Open();
        await s.Point("Search", "type"); Assert.Equal("Type in Search", s.Pointer!.Words); Empty(s.Ai);
        s.Click("Search"); var note = await Next(s.Ai, m => m.ContainsKey("clientContent")); Assert.Contains("is typing", Json.Write(note)); Assert.DoesNotContain(s.Ai.Got, m => TextOf(m) is not null);
        typeof(Guide).GetMethod("Note", Any)!.Invoke(s.Guide, ["[Duskbar] The person pressed Enter. Give the next step.", true, null]); Assert.Contains("Enter", TextOf(await Next(s.Ai, m => TextOf(m) is not null)));

        await s.Point("Other", "scroll"); Assert.Equal("Scroll here", s.Pointer!.Words); await Task.Delay(600); Empty(s.Ai);
        s.Click("Search"); await Task.Delay(100); Assert.NotEqual("Not that one. It's here", s.Pointer.Words); // a click isn't wrong while scrolling
        await Task.Delay(1500); s.Page.Background = Brushes.Black; Assert.Contains("scrolled", TextOf(await Next(s.Ai, m => TextOf(m) is not null, 10000)));
    });

    [Fact]
    public Task Many_fast_clicks_become_one_question() => Run(async () =>
    {
        using var s = new Stage("Go", "Wrong"); await s.Open(); await s.Point("Go"); Empty(s.Ai);
        for (var i = 0; i < 8; i++) { s.Click("Wrong"); await Task.Delay(60); } s.Page.Background = Brushes.SteelBlue;
        var text = TextOf(await Next(s.Ai, m => TextOf(m) is not null))!; Assert.InRange(text.Split('\n').Length, 1, 6); await Task.Delay(1500); Assert.DoesNotContain(s.Ai.Got, m => TextOf(m) is not null);
        Assert.False(s.Guide.Target.IsEmpty); // still shows the right one
    });

    [Fact]
    public Task Jumping_ahead_is_followed_with_the_goal_in_mind() => Run(async () =>
    {
        using var s = new Stage("Menu", "Later step"); await s.Open(); s.Guide.Ask("Change my picture"); await Next(s.Ai, m => TextOf(m) == "Change my picture"); await s.Point("Menu"); Empty(s.Ai);
        s.Click("Later step"); s.Page.Background = Brushes.SteelBlue; Assert.NotEqual("Not that one. It's here", s.Pointer!.Words);
        var said = TextOf(await Next(s.Ai, m => TextOf(m) is not null))!; Assert.Contains("ahead of you", said); Assert.Contains("\"Later step\"", said); Assert.Contains("The goal: \"Change my picture\"", said); Assert.DoesNotContain("Wrong", said);
        // Without anything pointed at, moving on alone is followed too, and the steps so far are kept.
        s.Guide.Ask("and then?"); said = TextOf(await Next(s.Ai, m => TextOf(m) is not null))!; Assert.StartsWith("and then?", said); Assert.Contains("Change my picture", said); Assert.Contains("clicked \"Later step\"", said);
        await Task.Delay(700); Empty(s.Ai); s.Click("Menu"); s.Page.Background = Brushes.Gold; said = TextOf(await Next(s.Ai, m => TextOf(m) is not null))!; Assert.Contains("clicked \"Later step\"; clicked \"Menu\"", said);
    });

    [Fact]
    public Task A_click_never_cuts_a_sentence_off() => Run(async () =>
    {
        using var s = new Stage("Go", "Other"); await s.Open(); await s.Point("Go");
        await s.Ai.Send("{\"serverContent\":{\"outputTranscription\":{\"text\":\"Click Go, it is the \"}}}"); await Until(() => s.Guide.Line.Length > 0, "It said nothing."); Set(s.Guide, "_spoke", DateTime.UtcNow.AddMinutes(1)); Empty(s.Ai);
        s.Click("Go"); await Task.Delay(2600); Assert.DoesNotContain(s.Ai.Got, m => TextOf(m) is not null); Assert.Equal("Click Go, it is the ", s.Guide.Line);
        await s.Ai.Send("{\"serverContent\":{\"outputTranscription\":{\"text\":\"first one.\"},\"turnComplete\":true}}"); Assert.Contains("Right", TextOf(await Next(s.Ai, m => TextOf(m) is not null, 3000)));
        Assert.Equal("Click Go, it is the first one.", s.Guide.Line);
    });

    [Fact]
    public Task An_answer_about_an_old_screen_is_let_go() => Run(async () =>
    {
        using var s = new Stage("Go", "Other"); await s.Open(); await s.Point("Go"); Empty(s.Ai); s.Click("Go");
        var (w, h) = Eyes.Screen; var p = Mid(Of(s.Buttons["Go"])); await s.Ai.Send($"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"9\",\"name\":\"point_at\",\"args\":{{\"x\":{(int)(p.X * 1000 / w)},\"y\":{(int)(p.Y * 1000 / h)},\"label\":\"Go\",\"action\":\"click\"}}}}]}}}}");
        await Next(s.Ai, m => TextOf(m) is not null); Assert.True(s.Guide.Target.IsEmpty); await s.Point("Other"); Assert.Equal("Click Other", s.Pointer!.Words);
    });

    [Fact]
    public Task A_question_and_a_click_at_once_make_one_message() => Run(async () =>
    {
        using var s = new Stage("Go"); await s.Open(); await s.Point("Go"); Empty(s.Ai); s.Click("Go"); await Task.Delay(620); s.Guide.Ask("What is this?");
        var said = TextOf(await Next(s.Ai, m => TextOf(m) is not null))!; Assert.Contains("Right", said); Assert.Contains("What is this?", said); await Task.Delay(1800); Assert.DoesNotContain(s.Ai.Got, m => TextOf(m) is not null);
    });

    [Fact]
    public Task A_double_click_counts_once() => Run(async () =>
    {
        using var s = new Stage("Go"); await s.Open(); await s.Point("Go", "double-click"); Empty(s.Ai); s.Click("Go"); s.Click("Go");
        var said = TextOf(await Next(s.Ai, m => TextOf(m) is not null))!; Assert.Single(said.Split('\n'));
    });

    [Fact]
    public Task Silence_from_the_service_is_said() => Run(async () =>
    {
        using var s = new Stage("Go"); await s.Open(); s.Guide.Ask("Hello"); await Next(s.Ai, m => TextOf(m) is not null); await Task.Delay(100); Set(s.Guide, "_asked", DateTime.UtcNow.AddSeconds(-30));
        await Until(() => s.Guide.Trouble is not null, "It looked forever."); Assert.Contains("No answer", s.Guide.Trouble); Assert.False(s.Guide.IsThinking);
        await s.Ai.Send("{\"serverContent\":{\"outputTranscription\":{\"text\":\"Sorry, here I am.\"}}}"); await Until(() => s.Guide.Trouble is null, "The old trouble stayed.");
    });

    [Fact]
    public Task A_miss_on_nothing_costs_nothing() => Run(async () =>
    {
        using var s = new Stage("Go"); await s.Open(); await s.Point("Go"); await Task.Delay(1200); Empty(s.Ai);
        var r = Of((FrameworkElement)s.Page.Content); s.Guide.Clicked((int)r.Right - 12, (int)r.Bottom - 6);
        await Until(() => s.Pointer!.Words == "Not that one. It's here", "It said nothing about the miss."); await Task.Delay(1500); Assert.DoesNotContain(s.Ai.Got, m => TextOf(m) is not null); Assert.False(s.Guide.IsThinking);
    });

    [Fact]
    public Task Something_moving_elsewhere_is_not_taken_for_an_effect() => Run(async () =>
    {
        using var s = new Stage("Go"); await s.Open(); await s.Point("Go"); await Task.Delay(1200); Empty(s.Ai);
        var video = new Window { WindowStyle = WindowStyle.None, ShowInTaskbar = false, Topmost = true, ShowActivated = false, Left = 1100, Top = 560, Width = 400, Height = 260 }; video.Show();
        var n = 0; var play = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) }; play.Tick += (_, _) => video.Background = n++ % 2 == 0 ? Brushes.Black : Brushes.Orange; play.Start();
        try
        {
            var r = Of((FrameworkElement)s.Page.Content); s.Guide.Clicked((int)r.Right - 12, (int)r.Bottom - 6);
            await Until(() => s.Pointer!.Words == "Not that one. It's here", "A video was taken for an effect."); Assert.DoesNotContain(s.Ai.Got, m => TextOf(m) is not null);
        }
        finally { play.Stop(); video.Close(); }
    });

    [Fact]
    public Task The_cursor_hides_when_its_button_goes_away_and_returns_with_it() => Run(async () =>
    {
        using var s = new Stage("Go", "Other"); await s.Open(); await s.Point("Go"); await Task.Delay(900); Assert.Equal(1, s.Pointer!.Opacity);
        s.Page.WindowState = WindowState.Minimized; await Until(() => s.Pointer.Opacity == 0, "It stayed on an empty spot.");
        s.Page.WindowState = WindowState.Normal; await Until(() => s.Pointer.Opacity == 1, "It didn't come back.");
        s.Page.Close(); await Until(() => s.Pointer.Opacity == 0, "It stayed after the window closed.");
    });

    [Fact]
    public void Two_buttons_with_one_name_the_nearest_is_meant()
    {
        Thing T(double x, string n) => new(n, new(x, 100, 80, 30), null);
        Assert.Equal(700, Finder.Best([T(100, "Open"), T(700, "Open"), T(1500, "Open")], 760, 130, "Open")!.Box.X);
        Assert.Equal(100, Finder.Best([T(100, "Open"), T(180, "Open file")], 200, 115, "Open")!.Box.X);
        Assert.Null(Finder.Best([T(100, "Close"), new("Open", Rect.Empty, null)], 100, 100, "Open"));
    }

    [Fact]
    public Task Stops_by_itself_when_left_alone_and_starts_again() => Run(async () =>
    {
        using var s = new Stage("Go"); await s.Open(); await s.Point("Go"); Set(s.Guide, "_alive", DateTime.UtcNow.AddMinutes(-4));
        await Until(() => s.Guide.State == GuideState.Off, "It kept watching."); Assert.Contains("three quiet minutes", s.Guide.Trouble); Assert.Null(s.Pointer);
        Empty(s.Ai); await Task.Delay(1500); Assert.Empty(s.Ai.Got);
        Assert.True(s.Guide.Start(Gemini(s.Ai), "k")); await Until(() => s.Guide.State == GuideState.On, "It didn't start again."); Assert.Null(s.Guide.Trouble);
    });

    [Fact]
    public Task Stopping_at_any_moment_is_safe() => Run(async () =>
    {
        using var s = new Stage("Go"); s.Page.Show(); await Task.Delay(200); var rnd = new Random(7);
        for (var i = 0; i < 25; i++) { s.Guide.Start(Gemini(s.Ai), "k"); await Task.Delay(rnd.Next(0, 130)); s.Guide.Ask("x"); s.Click("Go"); s.Guide.Next(); await Task.Delay(rnd.Next(0, 130)); s.Guide.Stop(); Assert.Equal(GuideState.Off, s.Guide.State); }
        await Task.Delay(1500); Empty(s.Ai); await Task.Delay(1500); Assert.Empty(s.Ai.Got);
    });

    [Fact]
    public Task Many_sessions_leave_nothing_behind() => Run(async () =>
    {
        using var s = new Stage("Go"); using var me = Process.GetCurrentProcess();
        async Task Once() { await s.Open(); await s.Point("Go"); await Task.Delay(150); s.Guide.Stop(); Empty(s.Ai); }
        async Task<(int Handles, uint Gdi, uint User)> Count() { await Task.Delay(1800); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await Task.Delay(300); me.Refresh(); return (me.HandleCount, GetGuiResources(me.Handle, 0), GetGuiResources(me.Handle, 1)); }
        for (var i = 0; i < 4; i++) await Once(); var a = await Count();
        for (var i = 0; i < 14; i++) await Once(); var b = await Count();
        Assert.True(b.Gdi <= a.Gdi + 6 && b.User <= a.User + 6 && b.Handles <= a.Handles + 60, $"{a} became {b}");
    });
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetGuiResources(IntPtr process, uint what);

    [Fact]
    public Task Light_use_is_quiet_and_full_use_is_live() => Run(async () =>
    {
        using var s = new Stage("Go"); var n = 0; var flip = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) }; flip.Tick += (_, _) => s.Page.Background = n++ % 2 == 0 ? Brushes.Black : Brushes.White;
        async Task<int> Count(string use) { await s.Open(use); flip.Start(); Empty(s.Ai); await Task.Delay(8000); flip.Stop(); var c = s.Ai.Got.Count(IsPicture); s.Guide.Stop(); Empty(s.Ai); return c; }
        var light = await Count("Light"); var full = await Count("Full"); Assert.InRange(light, 1, 2); Assert.InRange(full, 5, 8);
    });

    // ---- Where the cursor and the box go

    [Fact]
    public Task The_words_stay_on_the_screen_at_every_edge() => Run(async () =>
    {
        var (w, h) = Eyes.Screen; var p = new GuidePointer();
        foreach (var (x, y) in new[] { (0, 0), (w - 40, 0), (0, h - 30), (w - 40, h - 30), (w / 2, h - 30), (w - 40, h / 2), (w / 2, h / 2) })
        {
            var box = new Rect(x, y, 40, 30); p.Go(box, "Click Continue with your Google acc…"); await Task.Delay(800);
            Assert.True(box.Contains(new Point(p.At.X, p.At.Y)), $"The tip is off at {x},{y}: {p.At}");
            var bubble = Get<Border>(p, "_bubble"); var r = Of(bubble); Assert.True(r.X >= -1 && r.Y >= -1 && r.Right <= w + 1 && r.Bottom <= h + 1, $"The words leave the screen at {x},{y}: {r}");
            var room = Of((FrameworkElement)p.Content); Assert.True(r.X >= room.X - 1 && r.Right <= room.Right + 1 && r.Bottom <= room.Bottom + 1 && r.Y >= room.Y - 1, $"The words are cut off at {x},{y}: {r} in {room}");
        }
        p.Close();
    });

    [Fact]
    public Task Clicks_go_through_the_cursor_and_the_ring() => Run(async () =>
    {
        using var s = new Stage("Go"); await s.Open(); await s.Point("Go"); await Task.Delay(1000);
        var p = s.Pointer!.At; Assert.Equal(new WindowInteropHelper(s.Page).Handle, At((int)p.X + 3, (int)p.Y + 5)); var b = s.Guide.Target; Assert.Equal(new WindowInteropHelper(s.Page).Handle, At((int)b.X - 4, (int)b.Y + 12));
    });
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.Spot p);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint how);
    private static IntPtr At(int x, int y) => GetAncestor(WindowFromPoint(new() { X = x, Y = y }), 2);

    [Fact]
    public Task The_box_makes_way_for_the_thing_to_click() => Run(async () =>
    {
        using var s = new Stage("Go"); var box = new GuideBox(s.Host, s.Guide); box.Show(); await Task.Delay(300); var was = Of((FrameworkElement)box.Content);
        s.Page.Show(); s.Page.Left = was.X + 60; s.Page.Top = was.Y - 40; await Task.Delay(200); await s.Open(); await s.Point("Go"); await Task.Delay(400);
        Assert.False(Of((FrameworkElement)box.Content).IntersectsWith(s.Guide.Target)); box.Close(); Assert.Equal(GuideState.Off, s.Guide.State);
    });

    // ---- A real web page in a real browser

    [Fact]
    public async Task Finds_links_on_a_web_page()
    {
        var edge = new[] { @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", @"C:\Program Files\Microsoft\Edge\Application\msedge.exe" }.FirstOrDefault(File.Exists); if (edge is null) return;
        var dir = Path.Combine(Path.GetTempPath(), "Duskbar web " + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "p.html"); File.WriteAllText(file, "<title>Duskbar web test</title><body style='margin:0;font:18px sans-serif'><a href='#a' style='position:absolute;left:60px;top:60px'>Courses</a><button style='position:absolute;left:300px;top:55px;width:120px;height:40px'>Log in</button><input aria-label='Search' style='position:absolute;left:60px;top:160px;width:300px;height:36px'>");
        using var p = Process.Start(new ProcessStartInfo(edge, $"--user-data-dir=\"{dir}\\u\" --no-first-run --no-default-browser-check --window-position=240,160 --window-size=760,460 --app=\"{new Uri(file)}\"") { UseShellExecute = false })!;
        try
        {
            var h = IntPtr.Zero; for (var i = 0; i < 150 && h == IntPtr.Zero; i++) { await Task.Delay(100); p.Refresh(); h = p.MainWindowHandle; }
            Assert.NotEqual(IntPtr.Zero, h); Native.GetWindowRect(h, out var r); Thing? login = null;
            for (var i = 0; i < 12 && login is null; i++) { await Task.Delay(500); login = await Finder.Match(r.Left + 300, r.Top + 300, "Log in", h, 4000); if (login?.Name != "Log in") login = null; }
            Assert.NotNull(login); Assert.InRange(login!.Box.Width, 110, 135); Assert.InRange(login.Box.X - r.Left, 290, 325);
            Assert.Equal("Courses", (await Finder.Match(login.Box.X - 200, login.Box.Y + 10, "Courses", h, 4000))?.Name); Assert.Equal("Search", (await Finder.Match(login.Box.X - 100, login.Box.Y + 100, "Search", h, 4000))?.Name);
            Assert.Equal("Log in", (await Finder.At(login.Box.X + 20, login.Box.Y + 20, 3000))?.Name);
        }
        finally { try { p.CloseMainWindow(); if (!p.WaitForExit(6000)) p.Kill(); } catch (InvalidOperationException) { } await Task.Delay(800); try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }

    // ---- Sound without a sound

    [Fact]
    public void The_voice_stops_at_once()
    {
        using var s = new Speaker(); Assert.False(s.IsPlaying); for (var i = 0; i < 20; i++) s.Play(new byte[9600]);
        if (!s.IsPlaying) return; // no speakers here
        var w = Stopwatch.StartNew(); s.Clear(); Assert.InRange(w.ElapsedMilliseconds, 0, 400); Assert.False(s.IsPlaying);
        s.Play(new byte[2400]); Assert.True(s.IsPlaying); Thread.Sleep(1200); Assert.False(s.IsPlaying);
    }
}

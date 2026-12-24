using System.Collections.Concurrent;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Duskbar.Notch;
using Frame = Duskbar.Notch.Frame;
using Map = System.Collections.Generic.Dictionary<string, object?>;

/// <summary>A stand-in for an AI service, on this PC only.</summary>
internal sealed class FakeAi : IDisposable
{
    private readonly HttpListener _door = new();
    private WebSocket? _line;
    public readonly BlockingCollection<Map> Got = [];
    public readonly ConcurrentQueue<(System.Collections.Specialized.NameValueCollection Headers, string Url)> Calls = new();
    public Func<int, string?> Refuse = _ => null;                  // a reason to close line n right after its first message
    public Func<Map, IEnumerable<string>> Answer = _ => [];
    public Func<HttpListenerRequest, string, (int Code, string Body)> Page = (_, _) => (200, "{}");
    public readonly string At;
    private int _lines;

    public FakeAi()
    {
        var free = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0); free.Start(); var port = ((IPEndPoint)free.LocalEndpoint).Port; free.Stop();
        At = $"localhost:{port}"; _door.Prefixes.Add($"http://{At}/"); _door.Start(); Task.Run(Run);
    }

    private async Task Run()
    {
        try
        {
            while (true)
            {
                var c = await _door.GetContextAsync(); Calls.Enqueue((c.Request.Headers, c.Request.Url.PathAndQuery));
                if (c.Request.IsWebSocketRequest) { _ = Line(c, ++_lines); continue; }
                _ = Task.Run(() =>
                {
                    try
                    {
                        var asked = new StreamReader(c.Request.InputStream, Encoding.UTF8).ReadToEnd();
                        if (asked.Length > 0) Got.Add((Map)Json.Parse(asked)!);
                        var (code, body) = Page(c.Request, asked); var b = Encoding.UTF8.GetBytes(body);
                        if (code == 307) c.Response.RedirectLocation = body;
                        c.Response.StatusCode = code; c.Response.OutputStream.Write(b, 0, b.Length); c.Response.Close();
                    }
                    catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException or IOException) { } // the asker hung up
                });
            }
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { }
    }

    private async Task Line(HttpListenerContext c, int n)
    {
        _line = (await c.AcceptWebSocketAsync(null)).WebSocket; var line = _line; var part = new byte[65536]; var all = new MemoryStream(); var first = true;
        try
        {
            while (line.State == WebSocketState.Open)
            {
                var r = await line.ReceiveAsync(new(part), default);
                if (r.MessageType == WebSocketMessageType.Close) return;
                all.Write(part, 0, r.Count); if (!r.EndOfMessage) continue;
                var m = (Map)Json.Parse(Encoding.UTF8.GetString(all.ToArray()))!; all.SetLength(0); Got.Add(m);
                if (first && Refuse(n) is { } why) { await line.CloseOutputAsync(WebSocketCloseStatus.PolicyViolation, why, default); return; }
                first = false;
                foreach (var a in Answer(m)) await Send(a);
            }
        }
        catch (Exception e) when (e is WebSocketException or ObjectDisposedException or HttpListenerException) { }
    }

    private readonly SemaphoreSlim _turn = new(1);
    public async Task Send(string text) { await _turn.WaitAsync(); try { await _line!.SendAsync(new(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, default); } finally { _turn.Release(); } }
    public void Drop() => _line!.Abort();
    public Map Wait(Func<Map, bool> want, int ms = 8000)
    {
        var end = DateTime.UtcNow.AddMilliseconds(ms);
        while (Got.TryTake(out var m, Math.Max(1, (int)(end - DateTime.UtcNow).TotalMilliseconds))) if (want(m)) return m;
        throw new TimeoutException("The AI never got that message.");
    }
    public void Dispose() => _door.Abort();
}

[CollectionDefinition("Guide", DisableParallelization = true)] public class GuideAlone;

[Collection("Guide")]
public class GuideTests
{
    private static readonly Frame Still = new([1, 2, 3], 1440, 810, []);
    private static Ai Gemini(FakeAi f) => Ai.All[0] with { Address = $"ws://{f.At}/live" };
    private static IEnumerable<string> Setup_(Map m) => m.ContainsKey("setup") ? ["{\"setupComplete\":{}}"] : [];
    private static T Wait<T>(BlockingCollection<T> from) => from.TryTake(out var v, 8000) ? v : throw new TimeoutException("Nothing came.");

    [Theory]
    [InlineData("Light", "20000", "MEDIA_RESOLUTION_HIGH", false, true)]
    [InlineData("Full", "60000", "MEDIA_RESOLUTION_HIGH", true, true)]
    public void Gemini_is_set_up_for_a_long_talk(string use, string most, string sharp, bool alone, bool hears)
    {
        using var ai = new FakeAi { Answer = Setup_ }; var ready = new BlockingCollection<int>();
        using var t = Talk.With(Gemini(ai), "a key&x", use); t.Ready = () => ready.Add(1); t.Open(); Wait(ready);
        var s = ai.Wait(m => m.ContainsKey("setup")).In("setup")!;
        Assert.Equal("models/gemini-4-live", s.Str("model"));
        Assert.Equal(most, s.In("contextWindowCompression").At<string>("triggerTokens"));
        Assert.Equal(sharp, s.In("generationConfig").At<string>("mediaResolution"));
        Assert.Equal((alone, hears), (s.ContainsKey("proactivity"), s.ContainsKey("inputAudioTranscription")));
        Assert.Equal(["point_at", "finished"], s.Maps("tools").Single().Maps("functionDeclarations").Select(f => f.Str("name")!));
        Assert.True(ai.Calls.TryPeek(out var call)); Assert.Contains("key=a%20key%26x", call.Url);
    }

    [Fact]
    public async Task Gemini_sees_hears_points_and_speaks()
    {
        using var ai = new FakeAi { Answer = Setup_ };
        var ready = new BlockingCollection<int>(); var hints = new BlockingCollection<Hint>(); var words = new BlockingCollection<string>(); var sound = new BlockingCollection<byte[]>(); var ends = new BlockingCollection<string>();
        using var t = Talk.With(Gemini(ai), "k", "Light");
        t.Ready = () => ready.Add(1); t.Pointed = hints.Add; t.Said = words.Add; t.Sound = sound.Add; t.TurnEnded = () => ends.Add("end"); t.Interrupted = () => ends.Add("stop");
        t.Open(); Wait(ready);
        t.Show(Still); Assert.Equal("AQID", ai.Wait(m => m.ContainsKey("realtimeInput")).In("realtimeInput").In("video").At<string>("data"));
        t.Hear([4, 5]); Assert.Equal("audio/pcm;rate=16000", ai.Wait(m => m.ContainsKey("realtimeInput")).In("realtimeInput").In("audio").At<string>("mimeType"));
        t.Tell("Where is it?", true); Assert.Equal("Where is it?", ai.Wait(m => m.ContainsKey("realtimeInput")).In("realtimeInput").At<string>("text"));
        t.Tell("[Duskbar] note", false); Assert.False(ai.Wait(m => m.ContainsKey("clientContent")).In("clientContent")!.Flag("turnComplete"));
        await ai.Send("{\"toolCall\":{\"functionCalls\":[{\"id\":\"7\",\"name\":\"point_at\",\"args\":{\"x\":250,\"y\":500,\"label\":\"Sign in\",\"action\":\"click\"}},{\"id\":\"8\",\"name\":\"point_at\",\"args\":{\"x\":2500,\"y\":5}}]}}");
        Assert.Equal(new Hint(.25, .5, "Sign in", "click"), Wait(hints));
        var back = ai.Wait(m => m.ContainsKey("toolResponse")).In("toolResponse")!.Maps("functionResponses").ToList();
        Assert.Equal(("7", true, "8", true), (back[0].Str("id"), back[0].In("response")!.ContainsKey("result"), back[1].Str("id"), back[1].In("response")!.ContainsKey("error")));
        await ai.Send("{\"serverContent\":{\"modelTurn\":{\"parts\":[{\"inlineData\":{\"data\":\"AQI=\"}}]},\"outputTranscription\":{\"text\":\"Click Sign in.\"}}}");
        Assert.Equal([1, 2], Wait(sound)); Assert.Equal("Click Sign in.", Wait(words));
        await ai.Send("{\"serverContent\":{\"interrupted\":true}}"); await ai.Send("{\"serverContent\":{\"turnComplete\":true}}");
        Assert.Equal(("stop", "end"), (Wait(ends), Wait(ends)));
    }

    [Fact]
    public async Task Gemini_drops_options_a_model_does_not_know_and_picks_up_after_a_lost_line()
    {
        using var ai = new FakeAi { Answer = Setup_, Refuse = n => n == 1 ? "Request contains an invalid argument." : null };
        var ready = new BlockingCollection<int>(); var failed = new BlockingCollection<string>();
        using var t = Talk.With(Gemini(ai), "k", "Full"); t.Ready = () => ready.Add(1); t.Failed = failed.Add; t.Open(); Wait(ready);
        Assert.True(ai.Wait(m => m.ContainsKey("setup")).In("setup")!.ContainsKey("proactivity"));
        Assert.False(ai.Wait(m => m.ContainsKey("setup")).In("setup")!.ContainsKey("proactivity"));
        await ai.Send("{\"sessionResumptionUpdate\":{\"resumable\":true,\"newHandle\":\"h1\"}}"); await Task.Delay(200); ai.Drop();
        Assert.Equal("h1", ai.Wait(m => m.ContainsKey("setup")).In("setup").In("sessionResumption").At<string>("handle"));
        Assert.Empty(failed);
    }

    [Theory]
    [InlineData("API key not valid. Please pass a valid API key.", "didn't accept the key")]
    [InlineData("You exceeded your current quota", "limit is reached")]
    [InlineData("models/x is not found for API version", "doesn't know that model")]
    public void A_refusal_is_said_in_plain_words(string why, string plain)
    {
        using var ai = new FakeAi { Refuse = _ => why }; var failed = new BlockingCollection<string>();
        using var t = Talk.With(Gemini(ai), "k", "Light"); t.Failed = failed.Add; t.Open();
        Assert.Contains(plain, Wait(failed)); Thread.Sleep(900); Assert.Single(ai.Calls);
    }

    [Fact]
    public async Task ChatGpt_keeps_only_the_newest_picture_and_gives_one_answer_at_a_time()
    {
        using var ai = new FakeAi { Answer = m => m.Str("type") == "session.update" ? ["{\"type\":\"session.updated\"}"] : [] };
        var ready = new BlockingCollection<int>(); var hints = new BlockingCollection<Hint>();
        using var t = Talk.With(Ai.All[1] with { Address = $"ws://{ai.At}/live" }, "secret", "Light"); t.Ready = () => ready.Add(1); t.Pointed = hints.Add; t.Open(); Wait(ready);
        Assert.True(ai.Calls.TryPeek(out var call)); Assert.Equal(("Bearer secret", "/live?model=gpt-realtime-2.1"), (call.Headers["Authorization"], call.Url));
        t.Show(Still); Assert.Equal("screen1", ai.Wait(m => m.Str("type") == "conversation.item.create").In("item").At<string>("id"));
        t.Show(Still); Assert.Equal("screen1", ai.Wait(m => m.Str("type") == "conversation.item.delete").Str("item_id"));
        t.Tell("Help", true); ai.Wait(m => m.Str("type") == "response.create");
        await ai.Send("{\"type\":\"response.created\"}"); await Task.Delay(150);
        t.Tell("Wrong", true); ai.Wait(m => m.Str("type") == "response.cancel"); Assert.DoesNotContain(ai.Got, m => m.Str("type") == "response.create");
        await ai.Send("{\"type\":\"response.done\",\"response\":{\"status\":\"cancelled\",\"output\":[]}}"); ai.Wait(m => m.Str("type") == "response.create");
        await ai.Send("{\"type\":\"response.done\",\"response\":{\"status\":\"completed\",\"output\":[{\"type\":\"function_call\",\"name\":\"point_at\",\"call_id\":\"c\",\"arguments\":\"{\\\"x\\\":720,\\\"y\\\":81,\\\"label\\\":\\\"Go\\\",\\\"action\\\":\\\"click\\\"}\"}]}}");
        Assert.Equal(new Hint(.5, .1, "Go", "click"), Wait(hints));
        Assert.Equal("c", ai.Wait(m => m.In("item").At<string>("type") == "function_call_output").In("item").At<string>("call_id"));
        ai.Wait(m => m.Str("type") == "response.create"); // it pointed without a word, so it is asked to say the step
    }

    [Fact]
    public void Claude_gets_one_picture_and_answers_in_a_fixed_shape()
    {
        using var ai = new FakeAi { Page = (_, _) => (200, "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"thinking\",\"thinking\":\"\"},{\"type\":\"text\",\"text\":\"{\\\"say\\\":\\\"Click Log in.\\\",\\\"point\\\":true,\\\"x\\\":144,\\\"y\\\":405,\\\"label\\\":\\\"Log in\\\",\\\"action\\\":\\\"click\\\",\\\"done\\\":false}\"}]}") };
        var hints = new BlockingCollection<Hint>(); var words = new BlockingCollection<string>(); var ends = new BlockingCollection<int>();
        using var t = Talk.With(Ai.All[2] with { Address = $"http://{ai.At}/v1/messages" }, "secret", "Light"); t.Pointed = hints.Add; t.Said = words.Add; t.TurnEnded = () => ends.Add(1);
        t.Show(Still); t.Tell("Log me in", true);
        Assert.Equal("Click Log in.", Wait(words)); Assert.Equal(new Hint(.1, .5, "Log in", "click"), Wait(hints)); Wait(ends);
        t.Tell("[Duskbar] Right", true); Wait(ends);
        Assert.True(ai.Calls.TryPeek(out var call)); Assert.Equal(("secret", "2026-10-21"), (call.Headers["x-api-key"], call.Headers["anthropic-version"]));
        ai.Got.Take(); var second = ai.Got.Take(); var turns = second.Maps("messages").ToList();
        Assert.Equal(["user", "assistant", "user"], turns.Select(m => m.Str("role")!)); Assert.Equal("Log me in", turns[0].Str("content"));
        Assert.Equal(1, turns.Sum(m => m.Maps("content").Count(c => c.Str("type") == "image")));
        Assert.Equal("low", second.In("output_config").At<string>("effort"));
    }

    [Theory]
    [InlineData(401, "{}", "didn't accept the key")]
    [InlineData(429, "{}", "limit is reached")]
    [InlineData(400, "{\"error\":{\"message\":\"Your credit balance is too low\"}}", "no credit")]
    public void Claude_errors_are_said_in_plain_words(int code, string body, string plain)
    {
        using var ai = new FakeAi { Page = (_, _) => (code, body) }; var failed = new BlockingCollection<string>();
        using var t = Talk.With(Ai.All[2] with { Address = $"http://{ai.At}/v1/messages" }, "k", "Light"); t.Failed = failed.Add; t.Tell("x", true);
        Assert.Contains(plain, Wait(failed));
    }

    [Fact]
    public void Another_AI_may_wrap_its_answer_in_words()
    {
        using var ai = new FakeAi { Page = (_, _) => (200, "{\"choices\":[{\"message\":{\"content\":\"Sure! ```json\\n{\\\"say\\\":\\\"There.\\\",\\\"point\\\":true,\\\"x\\\":100,\\\"y\\\":900,\\\"label\\\":\\\"OK\\\",\\\"action\\\":\\\"click\\\"}\\n```\"}}]}") }; var hints = new BlockingCollection<Hint>();
        using var t = Talk.With(Ai.All[3] with { Address = $"http://{ai.At}/v1", Model = "m" }, "", "Light"); t.Pointed = hints.Add; t.Show(Still); t.Tell("x", true);
        Assert.Equal(new Hint(.1, .9, "OK", "click"), Wait(hints)); Assert.True(ai.Calls.TryPeek(out var c)); Assert.Equal("/v1/chat/completions", c.Url); Assert.Null(c.Headers["Authorization"]);
    }

    // ---- Connecting

    [Theory]
    [InlineData("AIza" + "SyA1234567890abcdefghijklmnopqrstuv", "Gemini")]
    [InlineData("AQ.Ab8RN6Jabcdefghijklmnopqrstuvwxyz0123", "Gemini")]
    [InlineData(" sk-ant-" + "api03-abcdefghijklmnopqrstuvwx ", "Claude")]
    [InlineData("sk-or-v1-abcdefghijklmnopqrstuvwxyz", "Other")]
    [InlineData("sk-proj-abcdefghijklmnopqrstuvwxyz", "ChatGPT")]
    [InlineData("sk-is what I wrote in my notes today", null)]
    [InlineData("https://aistudio.google.com/apikey", null)]
    [InlineData(null, null)]
    public void Knows_whose_key_was_copied(string? text, string? who) => Assert.Equal(who, Setup.KeyFor(text));

    [Fact]
    public async Task Finds_AIs_on_this_PC_that_can_see()
    {
        using var ai = new FakeAi { Page = (r, body) => (200, r.Url.AbsolutePath switch { "/api/tags" => "{\"models\":[{\"name\":\"see:4b\"},{\"name\":\"blind:4b\"}]}", "/api/show" => body.Contains("see:4b") ? "{\"capabilities\":[\"completion\",\"vision\"]}" : "{\"capabilities\":[\"completion\"]}", _ => "{\"data\":[{\"id\":\"a\",\"type\":\"vlm\"},{\"id\":\"b\",\"type\":\"llm\"}]}" }) };
        var found = await Setup.Ollama($"http://{ai.At}"); Assert.Equal(("see:4b", "Other", $"http://{ai.At}/v1"), (found.Single().Model, found[0].Ai, found[0].Address));
        Assert.Equal("a", (await Setup.Studio($"http://{ai.At}")).Single().Model);
        Assert.Empty(await Setup.Ollama("http://localhost:9"));
    }

    [Fact]
    public async Task A_key_is_tried_without_asking_anything()
    {
        using var good = new FakeAi { Answer = Setup_ }; Assert.Null(await Setup.Try(Gemini(good), "k", "Light")); Assert.Single(good.Got);
        using var bad = new FakeAi { Refuse = _ => "API key not valid" }; Assert.Contains("didn't accept", await Setup.Try(Gemini(bad), "k", "Light"));
        using var claude = new FakeAi(); Assert.Null(await Setup.Try(Ai.All[2] with { Address = $"http://{claude.At}/v1/messages" }, "k", "Light")); Assert.True(claude.Calls.TryPeek(out var c)); Assert.Equal("/v1/models", c.Url);
    }

    [Fact]
    public void Picks_a_free_model_that_can_see() => Assert.Equal("b:free", Setup.Pick(((Map)Json.Parse("{\"d\":[{\"id\":\"a:free\",\"context_length\":9,\"architecture\":{\"input_modalities\":[\"text\"]}},{\"id\":\"b:free\",\"context_length\":5,\"architecture\":{\"input_modalities\":[\"text\",\"image\"]}},{\"id\":\"c\",\"context_length\":99,\"architecture\":{\"input_modalities\":[\"image\"]}}]}")!).Maps("d")));

    [Fact]
    public void Keys_are_encrypted_and_never_in_the_settings()
    {
        var was = Keys.FilePath; Keys.FilePath = Path.Combine(Path.GetTempPath(), "Duskbar test " + Guid.NewGuid().ToString("N"), "keys.json");
        try
        {
            Assert.True(Keys.Set("Gemini", " AIza-secret ")); Assert.Equal("AIza-secret", Keys.Get("Gemini")); Assert.DoesNotContain("secret", File.ReadAllText(Keys.FilePath));
            var other = Ai.Chosen(new() { GuideAi = "Other", GuideAddress = "https://a.example/v1/", GuideOther = "m" }); Keys.Set(other.KeyName, "k-one"); Assert.Null(other.Missing());
            Assert.NotNull((other with { Address = "https://evil.example/v1" }).Missing()); // a changed address doesn't get the old key
            Assert.NotNull((other with { Address = "http://a.example/v1" }).Missing());
            Assert.Null((other with { Address = "http://localhost:11434/v1" }).Missing());
            Keys.Set("Gemini", null); Assert.False(Keys.Has("Gemini")); Assert.DoesNotContain(typeof(Prefs).GetProperties(), p => p.Name.StartsWith("Guide") && p.Name.Contains("Key"));
        }
        finally { Directory.Delete(Path.GetDirectoryName(Keys.FilePath), true); Keys.FilePath = was; }
    }

    [Fact]
    public void Gemini_thinks_and_steps_back_when_a_model_cannot()
    {
        using var ai = new FakeAi { Answer = Setup_, Refuse = n => n < 3 ? "Thinking level is not supported for this model." : null };
        var ready = new BlockingCollection<int>(); using var t = Talk.With(Gemini(ai), "k", "Light", true); t.Ready = () => ready.Add(1); t.Open(); Wait(ready);
        Map Next() => ai.Wait(m => m.ContainsKey("setup")).In("setup")!;
        bool Blocks(Map s) => s.Maps("tools").Single().Maps("functionDeclarations").Any(f => f.Str("behavior") == "BLOCKING");
        var one = Next(); Assert.Equal("LOW", one.In("generationConfig").In("thinkingConfig").At<string>("thinkingLevel")); Assert.False(Blocks(one)); Assert.True(one.ContainsKey("realtimeInputConfig"));
        var two = Next(); Assert.False(two.In("generationConfig")!.ContainsKey("thinkingConfig")); Assert.True(Blocks(two)); Assert.Equal("MEDIA_RESOLUTION_HIGH", two.In("generationConfig").At<string>("mediaResolution"));
        var three = Next(); Assert.False(Blocks(three)); Assert.False(three.In("generationConfig")!.ContainsKey("mediaResolution")); Assert.False(three.ContainsKey("realtimeInputConfig"));
    }

    // ---- Small judgements

    [Theory]
    [InlineData(140, 105, true)] [InlineData(92, 100, true)] [InlineData(60, 100, false)] [InlineData(140, 140, false)]
    public void Tells_a_right_click_from_a_wrong_one(double x, double y, bool right) => Assert.Equal(right ? Hit.Right : Hit.Wrong, Guide.Judge(new(100, 90, 80, 30), x, y));
    [Fact] public void A_click_without_a_target_is_free() => Assert.Equal(Hit.Free, Guide.Judge(Rect.Empty, 1, 1));

    [Fact]
    public void Quiet_rooms_cost_nothing_and_speech_gets_through()
    {
        byte[] Sound(int loud) { var b = new byte[3200]; for (var i = 0; i < 1600; i++) { var v = (short)(loud * Math.Sin(i * .3)); b[i * 2] = (byte)v; b[i * 2 + 1] = (byte)(v >> 8); } return b; }
        var g = new Gate(); Assert.Equal(0, Enumerable.Range(0, 50).Sum(_ => g.Pass(Sound(60)).Count()));
        Assert.Empty(g.Pass(Sound(9000))); Assert.Empty(g.Pass(Sound(60))); Assert.False(g.IsOpen);  // a mouse click isn't speech
        Assert.Empty(g.Pass(Sound(4000))); Assert.Equal(3, g.Pass(Sound(4000)).Count());       // with the moment before it
        Assert.Equal(12, Enumerable.Range(0, 60).Sum(_ => g.Pass(Sound(60)).Count()));      // the silence that tells the AI you finished
        Assert.False(g.IsOpen);
    }

    [Fact]
    public void Light_use_sends_far_fewer_pictures() => Assert.Equal((1d, 6d, 18d, 18d), (Guide.Gap("Full", true, 0), Guide.Gap("Light", true, 0), Guide.Gap("Light", true, 9), Guide.Gap("Light", false, 0)));

    [Theory]
    [InlineData(@"C:\x\1Password.exe", true)] [InlineData(@"C:\x\KeePassXC.exe", true)] [InlineData(@"C:\x\chrome.exe", false)] [InlineData(null, false)]
    public void Looks_away_from_password_programs(string? exe, bool want) => Assert.Equal(want, Guide.IsPrivateName(exe));

    [Theory]
    [InlineData("Sign in", "sign in ", 2)] [InlineData("Sign in to Udemy", "Sign in", 1)] [InlineData("Log out", "Sign in", 0)] [InlineData("", "x", 0)]
    public void Compares_names(string a, string b, int want) => Assert.Equal(want, Finder.Likeness(a, b));

    // ---- The whole thing: a real window, a live talk, a wrong click and a right one

    [Fact]
    public Task Guides_through_a_real_window() => GuideDeepTests.Run(() => Walk([]));

    private static async Task Walk(List<string> log)
    {
        using var ai = new FakeAi { Answer = Setup_ };
        Button B(string s) => new() { Content = s, Width = 150, Height = 44, Margin = new(20) };
        Button go = B("Sign in"), other = B("Blog"); var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { go, other } };
        var page = new Window { Title = "Duskbar test page", Topmost = true, Left = 300, Top = 200, Width = 460, Height = 200, Content = row, Background = Brushes.White, ShowActivated = false, WindowStyle = WindowStyle.None, ShowInTaskbar = false }; page.Show();
        await Task.Delay(500);
        Rect Of(FrameworkElement e) => new(e.PointToScreen(new(0, 0)), e.PointToScreen(new(e.ActualWidth, e.ActualHeight)));
        Point Mid(Rect r) => new(r.X + r.Width / 2, r.Y + r.Height / 2);
        var host = new Host(false); host.Prefs.GuideSpeaks = false;
        using var g = new Guide(host) { Pretend = true };
        Assert.True(g.Start(Gemini(ai), "k")); g.Ask("Sign me in");
        async Task<Map> Next(Func<Map, bool> want) => await Task.Run(() => ai.Wait(want));
        async Task Until(Func<bool> ok, string what) { for (var i = 0; i < 100 && !ok(); i++) await Task.Delay(50); Assert.True(ok(), what); }
        var jpeg = Convert.FromBase64String((await Next(m => m.In("realtimeInput").In("video") is not null)).In("realtimeInput").In("video").At<string>("data")!); log.Add($"picture {jpeg.Length / 1024} KB"); Assert.True(jpeg.Length > 5000);
        await Next(m => m.In("realtimeInput").At<string>("text") == "Sign me in");

        // It points a good way beside the button, but with the right words.
        var (w, h) = Eyes.Screen; var off = Mid(Of(go)); off.Y += 60;
        string Point(Point p, string label, string act = "click") => $"{{\"toolCall\":{{\"functionCalls\":[{{\"id\":\"1\",\"name\":\"point_at\",\"args\":{{\"x\":{(int)(p.X * 1000 / w)},\"y\":{(int)(p.Y * 1000 / h)},\"label\":\"{label}\",\"action\":\"{act}\"}}}}]}}}}";
        typeof(Guide).GetField("_front", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(g, new WindowInteropHelper(page).Handle);
        await ai.Send(Point(off, "Sign in")); await Until(() => !g.Target.IsEmpty, "It never pointed.");
        log.Add($"button {Of(go)}, target {g.Target}"); Assert.True(Math.Abs(g.Target.X - Of(go).X) < 3 && Math.Abs(g.Target.Width - Of(go).Width) < 3);
        await Task.Delay(1200);
        var pointer = (GuidePointer)typeof(Guide).GetField("_pointer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(g); Assert.Equal("Click Sign in", pointer.Words);
        Assert.True(Of(go).Contains(new Point(pointer.At.X, pointer.At.Y)), $"The cursor is at {pointer.At}.");

        // The AI must see the page, not the cursor drawn over it.
        // Only the test page counts, as the rest of the screen may be in use.
        var area = Of(row); byte[] Page() => [.. Eyes.Take(w, false)!.Mini.Where((_, i) => area.Contains(new Point((i % 96 + .5) * w / 96, (i / 96 + .5) * h / 54)))];
        var seen = Page(); Assert.True(seen.Length > 60); pointer.Opacity = 0; await Task.Delay(200); Assert.False(Frame.Differs(seen, Page()), "The cursor shows up in the picture."); pointer.Opacity = 1;

        // The window moves, the cursor follows.
        page.Left += 60; await Task.Delay(1200); Assert.True(Math.Abs(g.Target.X - Of(go).X) < 3, "It didn't follow."); 

        var miss = Mid(Of(other)); g.Clicked((int)miss.X, (int)miss.Y); page.Background = Brushes.LightSteelBlue;
        var said = (await Next(m => m.In("realtimeInput").At<string>("text") is not null)).In("realtimeInput").At<string>("text")!; log.Add(said); Assert.Contains("by themselves", said); Assert.Contains("\"Blog\"", said); Assert.Contains("The goal: \"Sign me in\"", said); Assert.False(g.Target.IsEmpty);

        var hit = Mid(Of(go)); g.Clicked((int)hit.X, (int)hit.Y); Assert.True(g.Target.IsEmpty);
        said = (await Next(m => m.In("realtimeInput").At<string>("text") is not null)).In("realtimeInput").At<string>("text")!; log.Add(said); Assert.Contains("Right", said);

        // Once finished, nothing more is sent.
        await ai.Send("{\"toolCall\":{\"functionCalls\":[{\"id\":\"2\",\"name\":\"finished\",\"args\":{}}]}}"); await Next(m => m.ContainsKey("toolResponse"));
        await Task.Delay(300); while (ai.Got.TryTake(out _)) { }
        g.Clicked((int)hit.X, (int)hit.Y); page.Background = Brushes.Black; await Task.Delay(7500); Assert.Empty(ai.Got);
        g.Stop(); Assert.Equal(GuideState.Off, g.State); page.Close();
    }
}

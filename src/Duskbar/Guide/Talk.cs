// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Net.Http;
using System.Net.WebSockets;
using System.Text;
using Duskbar.Core;
using Map = System.Collections.Generic.Dictionary<string, object?>;

namespace Duskbar.Notch;

/// <summary>A conversation with an AI. Its events come from other threads.</summary>
internal abstract class Talk(Ai ai, string key) : IDisposable
{
    protected readonly Ai Ai = ai;
    protected readonly string Key = key;
    protected readonly CancellationTokenSource Over = new();

    public Action Ready = () => { };
    public Action<string> Said = _ => { };       // the next piece of what it says
    public Action<string> Heard = _ => { };      // the next piece of what it understood
    public Action<byte[]> Sound = _ => { };      // 24 kHz, 16 bit, mono
    public Action<Hint> Pointed = _ => { };
    public Action TurnEnded = () => { };
    public Action Interrupted = () => { };
    public Action Finished = () => { };
    public Action<string> Failed = _ => { };

    /// <summary>Whether it takes the screen as running video, about one picture a second.</summary>
    public virtual bool TakesVideo => false;
    /// <summary>The microphone's rate it wants, or 0 when it can't hear.</summary>
    public virtual int MicRate => 0;
    public virtual int Wide => 1440;

    public abstract void Open();
    public abstract void Show(Frame frame);
    public virtual void Hear(byte[] sound) { }
    /// <summary>Passes words on. Without <paramref name="answer"/> it only takes note.</summary>
    public abstract void Tell(string text, bool answer);
    public virtual void Dispose() => Over.Cancel();

    protected static Map M(params (string Name, object? Value)[] parts) => parts.ToDictionary(p => p.Name, p => p.Value);

    /// <summary>The two things an AI can do here. Google writes its types in capitals.</summary>
    protected static List<object?> Tools(bool capitals, string scale, bool blocking = false, bool typed = false)
    {
        string T(string t) => capitals ? t.ToUpperInvariant() : t;
        Map One(string name, string what, Map fields, string[] need)
        {
            var m = M(("name", name), ("description", what), ("parameters", M(("type", T("object")), ("properties", fields), ("required", need.ToList<object?>()))));
            if (typed) m["type"] = "function";
            if (blocking) m["behavior"] = "BLOCKING";
            return m;
        }
        return
        [
            One("point_at", "Moves the virtual cursor to the one thing the person should click now. " + scale, M(
                ("x", M(("type", T("integer")), ("description", "Horizontal centre of the thing"))), ("y", M(("type", T("integer")), ("description", "Vertical centre of the thing"))),
                ("label", M(("type", T("string")), ("description", "The exact words written on it, or its usual name when it is only an icon"))),
                ("action", M(("type", T("string")), ("enum", new List<object?> { "click", "double-click", "right-click", "type", "scroll" })))), ["x", "y", "label", "action"]),
            One("finished", "Call this once the person has reached what they asked for.", M(), []),
        ];
    }

    protected bool Act(string? name, object? args, double w, double h)
    {
        if (name == "finished") { Finished(); return true; }
        if (name != "point_at" || args is not Map a || Read(a, w, h) is not { } hint) return false;
        Pointed(hint);
        return true;
    }

    internal static Hint? Read(Map a, double w, double h)
    {
        if (!a.TryGetValue("x", out var x) || !a.TryGetValue("y", out var y) || x is not double px || y is not double py || w <= 0 || h <= 0) return null;
        if (px < 0 || py < 0 || px > w || py > h) return null;
        return new(px / w, py / h, a.Str("label") ?? "", a.Str("action") ?? "click");
    }

    /// <summary>A server's own words in ones a person can act on.</summary>
    internal static string Plain(string? why, string name)
    {
        why ??= "";
        if (why.Has("api key") || why.Has("api_key") || why.Has("unauthenticated") || why.Has("x-api-key") || why.Has("401")) return $"{name} didn't accept the key. Check it in settings.";
        if (why.Has("quota") || why.Has("rate limit") || why.Has("rate_limit") || why.Has("resource_exhausted") || why.Has("429")) return $"{name}'s limit is reached for now. Wait a moment, or check your plan there.";
        if (why.Has("credit") || why.Has("billing")) return $"Your {name} account has no credit for this. Add some there, or pick another AI.";
        if (why.Has("not found") || why.Has("not_found") || why.Has("404") || why.Has("does not exist")) return $"{name} doesn't know that model. Check its name in settings.";
        return why.Length == 0 ? $"The connection to {name} was lost. Try again." : $"{name} said: {(why.Length > 160 ? why.Substring(0, 160) + "…" : why)}";
    }

    public static Talk With(Ai ai, string key, string use, bool think = false) => ai.Kind switch { AiKind.Gemini => new GeminiTalk(ai, key, use, think), AiKind.OpenAi => new OpenAiTalk(ai, key), _ => new TurnTalk(ai, key, use, think) };
}

/// <summary>One open line to a live AI, with a new one when it drops.</summary>
internal abstract class LineTalk(Ai ai, string key) : Talk(ai, key)
{
    private ClientWebSocket? _line;
    private readonly SemaphoreSlim _turn = new(1);
    protected bool IsReady;
    private int _waiting;

    protected abstract Uri Where();
    protected virtual void Prepare(ClientWebSocketOptions o) { }
    protected abstract Map Hello();
    protected abstract void Got(Map message);
    /// <summary>Whether to try once more after the line closed for this reason.</summary>
    protected abstract bool Again(string why);

    public override void Open() => Task.Run(Run);

    private async Task Run()
    {
        while (!Over.IsCancellationRequested)
        {
            var why = "";
            using (var line = new ClientWebSocket())
            {
                try
                {
                    Prepare(line.Options);
                    using (var late = CancellationTokenSource.CreateLinkedTokenSource(Over.Token)) { late.CancelAfter(15000); await line.ConnectAsync(Where(), late.Token); }
                    _line = line;
                    await Send(Hello(), true);
                    var part = new byte[32768]; var all = new MemoryStream();
                    while (line.State == WebSocketState.Open)
                    {
                        var got = await line.ReceiveAsync(new(part), Over.Token);
                        if (got.MessageType == WebSocketMessageType.Close) { why = got.CloseStatusDescription ?? ""; break; }
                        all.Write(part, 0, got.Count);
                        if (all.Length > 40_000_000) { why = "The answer was too long."; break; }
                        if (!got.EndOfMessage) continue;
                        var text = Encoding.UTF8.GetString(all.GetBuffer(), 0, (int)all.Length); all.SetLength(0);
                        try { if (Json.Parse(text) is Map m) Got(m); } catch (FormatException) { }
                    }
                }
                catch (OperationCanceledException) { if (!Over.IsCancellationRequested) why = $"{Ai.Name} didn't answer. Check your internet connection."; }
                catch (Exception e) when (e is WebSocketException or IOException or ObjectDisposedException or HttpRequestException or InvalidOperationException) { why = (e.InnerException ?? e).Message; }
                _line = null; IsReady = false;
            }
            if (Over.IsCancellationRequested) return;
            if (!Again(why)) { Failed(Plain(why, Ai.Name)); return; }
            try { await Task.Delay(600, Over.Token); } catch (OperationCanceledException) { return; }
        }
    }

    /// <summary>Sends in order. Pictures and sound are dropped rather than piled up when the internet is slow.</summary>
    protected async Task Send(Map message, bool must)
    {
        if (!must && Volatile.Read(ref _waiting) > 8) return;
        Interlocked.Increment(ref _waiting);
        try
        {
            var bytes = Encoding.UTF8.GetBytes(Json.Write(message));
            await _turn.WaitAsync(Over.Token);
            try { if (_line is { State: WebSocketState.Open } l) await l.SendAsync(new(bytes), WebSocketMessageType.Text, true, Over.Token); }
            finally { _turn.Release(); }
        }
        catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException or InvalidOperationException or IOException) { }
        finally { Interlocked.Decrement(ref _waiting); }
    }

    public override void Dispose()
    {
        var line = _line;
        Task.Run(async () =>
        {
            // A clean goodbye, so the service stops counting at once.
            try { if (line is { State: WebSocketState.Open }) { using var soon = new CancellationTokenSource(1200); await line.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", soon.Token); } }
            catch (Exception e) when (e is OperationCanceledException or WebSocketException or ObjectDisposedException or InvalidOperationException or IOException) { }
            Over.Cancel();
        });
    }
}

/// <summary>Gemini Live: running video of the screen, voice both ways, and it may speak up by itself.</summary>
internal sealed class GeminiTalk(Ai ai, string key, string use, bool think = false) : LineTalk(ai, key)
{
    private string? _handle;
    /// <summary>0 with everything, 1 without thinking, 2 with only what every model knows.</summary>
    private int _less = think ? 0 : 1;
    private bool _was;
    private int _tries;
    public override bool TakesVideo => true;
    public override int MicRate => 16000;

    protected override Uri Where() => new(Ai.Address + "?key=" + Uri.EscapeDataString(Key));

    protected override Map Hello()
    {
        bool _plain = _less == 2, thinks = _less == 0;
        // A video picture counts 280 tokens in high detail and 70 otherwise, which is too coarse to read buttons.
        var way = _plain ? M(("responseModalities", new List<object?> { "AUDIO" })) : M(("responseModalities", new List<object?> { "AUDIO" }), ("mediaResolution", "MEDIA_RESOLUTION_HIGH"));
        if (thinks) way["thinkingConfig"] = M(("thinkingLevel", use == "Light" ? "LOW" : "MEDIUM"));
        var setup = M(
            ("model", "models/" + Ai.Model),
            ("generationConfig", way),
            ("systemInstruction", M(("parts", new List<object?> { M(("text", Ai.Rules + "\nTo point, call point_at and say the step once. Don't say it again after point_at has answered.")) }))),
            ("tools", new List<object?> { M(("functionDeclarations", Tools(true, "x and y go from 0 to 1000: x from the left edge to the right edge, y from the top to the bottom.", _less == 1))) }),
            ("outputAudioTranscription", M()), ("inputAudioTranscription", M()), // the goal is remembered from it
            // Every turn is charged for all that is still remembered, so older pictures are let go early.
            ("contextWindowCompression", _plain ? M(("slidingWindow", M())) : M(("triggerTokens", Remember(use).Most), ("slidingWindow", M(("targetTokens", Remember(use).Keep))))),
            ("sessionResumption", _handle is null ? M() : M(("handle", _handle))));
        // A mouse click or a cough isn't someone speaking.
        if (!_plain) setup["realtimeInputConfig"] = M(("automaticActivityDetection", M(("startOfSpeechSensitivity", "START_SENSITIVITY_LOW"), ("silenceDurationMs", 700))));
        if (use == "Full" && !_plain) setup["proactivity"] = M(("proactiveAudio", true), ("proactiveVideo", true));
        return M(("setup", setup));
    }

    internal static (string Most, string Keep) Remember(string use) => use switch { "Full" => ("60000", "24000"), "Normal" => ("25000", "8000"), _ => ("20000", "8000") };

    protected override bool Again(string why)
    {
        // An older or newer model may not know the extra options, so the second try leaves them out.
        if (!_was && _less < 2 && (why.Has("invalid") || why.Has("unknown") || why.Has("not supported") || why.Has("unsupported") || why.Has("thinking") || why.Has("allowed") || why.Has("precondition")) && !why.Has("api key")) { _less++; return true; }
        return _was && !why.Has("quota") && ++_tries <= 3;
    }

    protected override void Got(Map m)
    {
        if (m.ContainsKey("setupComplete")) { var first = !_was; IsReady = _was = true; if (first) Ready(); }
        if (m.In("sessionResumptionUpdate") is { } u && u.Flag("resumable") && u.Str("newHandle") is { Length: > 0 } h) { _handle = h; _tries = 0; }
        if (m.In("toolCall") is { } call)
        {
            var answers = new List<object?>();
            foreach (var f in call.Maps("functionCalls"))
            {
                var done = Act(f.Str("name"), f.In("args") ?? [], 1000, 1000);
                answers.Add(M(("id", f.Str("id")), ("name", f.Str("name")), ("response", done ? M(("result", "shown")) : M(("error", "x and y must be whole numbers from 0 to 1000")))));
            }
            _ = Send(M(("toolResponse", M(("functionResponses", answers)))), true);
        }
        if (m.In("serverContent") is not { } c) return;
        if (c.Flag("interrupted")) Interrupted();
        if (c.In("inputTranscription").At<string>("text") is { Length: > 0 } heard) Heard(heard);
        if (c.In("outputTranscription").At<string>("text") is { Length: > 0 } said) Said(said);
        if (c.In("modelTurn") is { } turn) foreach (var p in turn.Maps("parts")) if (p.In("inlineData").At<string>("data") is { } sound) try { Sound(Convert.FromBase64String(sound)); } catch (FormatException) { }
        if (c.Flag("turnComplete")) TurnEnded();
    }

    private void Input(string what, object? value, bool must = false) { if (IsReady) _ = Send(M(("realtimeInput", M((what, value)))), must); }
    public override void Show(Frame f) => Input("video", M(("data", Convert.ToBase64String(f.Jpeg)), ("mimeType", "image/jpeg")));
    public override void Hear(byte[] sound) => Input("audio", M(("data", Convert.ToBase64String(sound)), ("mimeType", "audio/pcm;rate=16000")));
    public override void Tell(string text, bool answer)
    {
        if (answer) Input("text", text, true);
        else if (IsReady) _ = Send(M(("clientContent", M(("turns", new List<object?> { M(("role", "user"), ("parts", new List<object?> { M(("text", text)) })) }), ("turnComplete", false)))), true);
    }
}

/// <summary>OpenAI's live voice AI. It takes single pictures instead of video, so it gets one whenever something happens.</summary>
internal sealed class OpenAiTalk(Ai ai, string key) : LineTalk(ai, key)
{
    private double _w = 1440, _h = 810;
    private bool _was, _busy, _then;
    public override int MicRate => 24000;

    protected override Uri Where() => new(Ai.Address + "?model=" + Uri.EscapeDataString(Ai.Model));
    protected override void Prepare(ClientWebSocketOptions o) => o.SetRequestHeader("Authorization", "Bearer " + Key);

    protected override Map Hello()
    {
        var pcm = M(("type", "audio/pcm"), ("rate", 24000));
        return M(("type", "session.update"), ("session", M(
            ("type", "realtime"), ("instructions", Ai.Rules + "\nTo point, call point_at and say the step in the same answer."), ("output_modalities", new List<object?> { "audio" }),
            ("audio", M(("input", M(("format", pcm), ("turn_detection", M(("type", "server_vad"), ("silence_duration_ms", 600))))), ("output", M(("format", pcm))))),
            ("tools", Tools(false, "x and y are pixels in the newest picture, counted from its top left corner. Each picture comes with its size.", typed: true)), ("tool_choice", "auto"))));
    }

    protected override bool Again(string why) => false; // a new line would have forgotten everything said so far

    protected override void Got(Map m)
    {
        switch (m.Str("type"))
        {
            case "session.updated": if (!_was) { IsReady = _was = true; Ready(); } break;
            case "error": if (!_was) { var why = m.In("error").At<string>("message"); Failed(Plain(why, Ai.Name)); Over.Cancel(); } break;
            case "response.created": _busy = true; break;
            case "input_audio_buffer.speech_started": Interrupted(); break;
            case "response.output_audio.delta": if (m.Str("delta") is { } d) try { Sound(Convert.FromBase64String(d)); } catch (FormatException) { } break;
            case "response.output_audio_transcript.delta": if (m.Str("delta") is { } t) Said(t); break;
            case "response.done":
                _busy = false;
                if (_then) { _then = false; _ = Send(M(("type", "response.create")), true); break; }
                if (m.In("response").At<string>("status") == "failed") { Failed(Plain(m.In("response").In("status_details").In("error").At<string>("message") ?? m.In("response").In("status_details").In("error").At<string>("code"), Ai.Name)); break; }
                bool spoke = false, called = false;
                foreach (var item in m.In("response")?.Maps("output") ?? [])
                {
                    if (item.Str("type") == "message") spoke = true;
                    if (item.Str("type") != "function_call") continue;
                    called = true;
                    object? args = null; try { args = Json.Parse(item.Str("arguments") ?? ""); } catch (FormatException) { }
                    var done = Act(item.Str("name"), args, _w, _h);
                    _ = Send(M(("type", "conversation.item.create"), ("item", M(("type", "function_call_output"), ("call_id", item.Str("call_id")), ("output", done ? "shown" : "x and y must lie inside the newest picture")))), true);
                    spoke |= item.Str("name") == "finished";
                }
                if (called && !spoke) _ = Send(M(("type", "response.create")), true); else TurnEnded();
                break;
        }
    }

    private void Item(string? id, params object?[] parts)
    {
        if (!IsReady) return;
        var item = M(("type", "message"), ("role", "user"), ("content", parts.ToList())); if (id is not null) item["id"] = id;
        _ = Send(M(("type", "conversation.item.create"), ("item", item)), true);
    }
    private int _pictures;
    // Only the newest picture is kept there, because all that is remembered is charged again each turn.
    public override void Show(Frame f) { (_w, _h) = (f.W, f.H); if (_pictures > 0 && IsReady) _ = Send(M(("type", "conversation.item.delete"), ("item_id", "screen" + _pictures)), true); Item("screen" + ++_pictures, M(("type", "input_text"), ("text", $"[Duskbar] The screen now, {f.W} by {f.H} pixels.")), M(("type", "input_image"), ("image_url", "data:image/jpeg;base64," + Convert.ToBase64String(f.Jpeg)))); }
    public override void Hear(byte[] sound) { if (IsReady) _ = Send(M(("type", "input_audio_buffer.append"), ("audio", Convert.ToBase64String(sound))), false); }
    public override void Tell(string text, bool answer)
    {
        Item(null, M(("type", "input_text"), ("text", text)));
        if (!answer || !IsReady) return;
        // It gives one answer at a time, so a running one is stopped first.
        if (_busy) { _then = true; Interrupted(); _ = Send(M(("type", "response.cancel")), true); }
        else _ = Send(M(("type", "response.create")), true);
    }
}

/// <summary>Claude, and any AI behind the widely copied chat format: a fresh picture with each question and after each click.</summary>
internal sealed class TurnTalk(Ai ai, string key, string use = "Light", bool think = false) : Talk(ai, key)
{
    internal static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(90) };
    private readonly List<(bool Mine, string Text)> _past = [];
    private Frame? _frame;
    private CancellationTokenSource? _asking;
    private bool Claude => Ai.Kind == AiKind.Claude;
    public override int Wide => Claude && use == "Full" && !Ai.Model.Has("haiku") ? 1920 : 1440;

    public override void Open() => Ready();
    public override void Show(Frame f) => _frame = f;
    public override void Dispose() { base.Dispose(); _asking?.Cancel(); }

    public override void Tell(string text, bool answer)
    {
        lock (_past)
        {
            // Two notes in a row become one, as these AIs expect turns to alternate.
            if (_past.Count > 0 && !_past[_past.Count - 1].Mine) { text = _past[_past.Count - 1].Text + "\n" + text; _past.RemoveAt(_past.Count - 1); }
            _past.Add((false, text));
            while (_past.Count > 24) _past.RemoveRange(0, 2);
        }
        if (!answer) return;
        _asking?.Cancel(); _asking = CancellationTokenSource.CreateLinkedTokenSource(Over.Token);
        var token = _asking.Token;
        Task.Run(() => Ask(token, true));
    }

    private const string Shape = """
        Answer with one JSON object and nothing else:
        {"say": "the step in one short sentence", "point": true, "x": 0, "y": 0, "label": "the exact words on the thing", "action": "click", "done": false}
        action is click, double-click, right-click, type or scroll. Set point to false when there is nothing to show. Set done to true once the person has reached what they asked for.
        """;

    internal Map Body(Frame? f, List<(bool Mine, string Text)> past)
    {
        var scale = Claude ? $"x and y are pixels in the picture, counted from its top left corner. The picture is {f?.W} by {f?.H} pixels." : "x and y go from 0 to 1000: x from the left edge of the picture to the right edge, y from the top to the bottom.";
        var system = Ai.Rules + "\n" + Shape + "\n" + scale;
        var turns = new List<object?>();
        for (var i = 0; i < past.Count; i++)
        {
            var (mine, text) = past[i];
            if (i < past.Count - 1 || f is null) { turns.Add(M(("role", mine ? "assistant" : "user"), ("content", text))); continue; }
            var data = Convert.ToBase64String(f.Jpeg);
            var picture = Claude ? M(("type", "image"), ("source", M(("type", "base64"), ("media_type", "image/jpeg"), ("data", data)))) : M(("type", "image_url"), ("image_url", M(("url", "data:image/jpeg;base64," + data))));
            turns.Add(M(("role", "user"), ("content", new List<object?> { picture, M(("type", "text"), ("text", text)) })));
        }
        if (!Claude) { turns.Insert(0, M(("role", "system"), ("content", system))); return M(("model", Ai.Model), ("messages", turns)); }
        Map Of(string type) => M(("type", type));
        var body = M(("model", Ai.Model), ("max_tokens", 4000), ("system", system), ("messages", turns),
            ("output_config", M(("effort", !think ? "low" : use == "Full" ? "high" : "medium"), ("format", M(("type", "json_schema"), ("schema", M(("type", "object"), ("additionalProperties", false),
                ("properties", M(("say", Of("string")), ("point", Of("boolean")), ("x", Of("integer")), ("y", Of("integer")), ("label", Of("string")), ("action", M(("type", "string"), ("enum", new List<object?> { "click", "double-click", "right-click", "type", "scroll" }))), ("done", Of("boolean")))),
                ("required", new List<object?> { "say", "point", "x", "y", "label", "action", "done" }))))))));
        if (!Ai.Model.Has("haiku")) body["fallbacks"] = "default"; // another Claude answers if a safety check stops this one by mistake
        return body;
    }

    private async Task Ask(CancellationToken stop, bool again)
    {
        try
        {
            List<(bool, string)> past; lock (_past) past = [.. _past];
            var frame = _frame;
            using var ask = new HttpRequestMessage(HttpMethod.Post, Claude ? Ai.Address : Ai.Address + "/chat/completions") { Content = new StringContent(Json.Write(Body(frame, past)), Encoding.UTF8, "application/json") };
            if (Claude) { ask.Headers.Add("x-api-key", Key); ask.Headers.Add("anthropic-version", "2026-10-21"); if (!Ai.Model.Has("haiku")) ask.Headers.Add("anthropic-beta", "server-side-fallback-2026-07-01"); }
            else if (Key.Length > 0) ask.Headers.TryAddWithoutValidation("Authorization", "Bearer " + Key);
            using var got = await Http.SendAsync(ask, stop);
            var text = await got.Content.ReadAsStringAsync();
            Map? m = null; try { m = Json.Parse(text) as Map; } catch (FormatException) { }
            if (!got.IsSuccessStatusCode) { Failed(Plain((int)got.StatusCode is 401 or 404 or 429 ? ((int)got.StatusCode).ToString() : m.In("error").At<string>("message") ?? $"error {(int)got.StatusCode}", Ai.Name)); return; }
            var stopped = m?.Str("stop_reason");
            if (stopped == "refusal") { Said("I can't help with that one."); TurnEnded(); return; }
            var words = Claude ? string.Concat(m?.Maps("content").Where(c => c.Str("type") == "text").Select(c => c.Str("text")) ?? []) : m?.Maps("choices").FirstOrDefault().In("message").At<string>("content") ?? "";
            if (stopped == "schema_enforcement_failed" || Object(words) is not { } o)
            {
                if (again) { await Ask(stop, false); return; }
                Said(words.Length is > 0 and < 400 && words.IndexOf('{') < 0 ? words : "I didn't get a clear answer. Ask once more."); TurnEnded(); return;
            }
            if (stop.IsCancellationRequested) return;
            lock (_past) _past.Add((true, Json.Write(o)));
            if (o.Str("say") is { Length: > 0 } say) Said(say);
            if (o.Flag("point") && (Claude ? Read(o, frame?.W ?? 0, frame?.H ?? 0) : Read(o, 1000, 1000)) is { } hint) Pointed(hint);
            if (o.Flag("done")) Finished();
            TurnEnded();
        }
        catch (OperationCanceledException) { if (!stop.IsCancellationRequested) Failed($"{Ai.Name} took too long to answer. Try again."); }
        catch (Exception e) when (e is HttpRequestException or IOException) { Failed(Ai.IsHere ? "The AI on this PC isn't running. Start it and try again." : $"{Ai.Name} can't be reached. Check your internet connection."); }
    }

    /// <summary>The JSON object in an answer, even when the AI wrapped words around it.</summary>
    internal static Map? Object(string text)
    {
        int a = text.IndexOf('{'), b = text.LastIndexOf('}');
        if (a < 0 || b <= a) return null;
        try { return Json.Parse(text.Substring(a, b - a + 1)) as Map; } catch (FormatException) { return null; }
    }
}

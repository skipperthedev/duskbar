// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Duskbar.Core;
using Map = System.Collections.Generic.Dictionary<string, object?>;

namespace Duskbar.Notch;

/// <summary>An AI that is ready to use on this PC.</summary>
internal sealed record Found(string Title, string Note, string Ai, string Address, string Model, string? Key);

/// <summary>Finds AIs this PC already has, and connects a new one from a copied key. It never looks into browsers or other programs' sign-ins.</summary>
internal static class Setup
{
    private static readonly (string Variable, string Ai, string Address, string Model)[] Saved =
    [
        ("GEMINI_API_KEY", "Gemini", "", ""), ("GOOGLE_API_KEY", "Gemini", "", ""), ("OPENAI_API_KEY", "ChatGPT", "", ""), ("ANTHROPIC_API_KEY", "Claude", "", ""),
    ];

    public static async Task<List<Found>> Look()
    {
        var all = new List<Found>();
        foreach (var (v, ai, address, model) in Saved)
            if (Variable(v) is { Length: > 8 } key && all.All(f => f.Ai != ai)) all.Add(new(ai, $"You saved a key for it in Windows ({v}).", ai, address, model, key));
        var here = await Task.WhenAll(Ollama("http://localhost:11434"), Studio("http://localhost:1234"));
        all.AddRange(here.SelectMany(f => f));
        return all;
    }

    private static string? Variable(string name) => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User) ?? Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);

    internal static async Task<List<Found>> Ollama(string at)
    {
        var list = new List<Found>();
        foreach (var m in (await Ask(at + "/api/tags"))?.Maps("models").Take(12) ?? [])
            if (m.Str("name") is { } name && (await Ask(at + "/api/show", new() { ["model"] = name })).At<List<object?>>("capabilities")?.Contains("vision") == true)
                list.Add(new(name, "Runs on this PC with Ollama. Free, and your screen stays here.", "Other", at + "/v1", name, null));
        return list;
    }

    internal static async Task<List<Found>> Studio(string at) =>
        [.. ((await Ask(at + "/api/v0/models"))?.Maps("data") ?? []).Where(m => m.Str("type") == "vlm" && m.Str("id") is not null).Take(6)
            .Select(m => new Found(m.Str("id")!, "Runs on this PC with LM Studio. Free, and your screen stays here.", "Other", at + "/v1", m.Str("id")!, null))];

    private static async Task<Map?> Ask(string address, Map? body = null)
    {
        try
        {
            using var soon = new CancellationTokenSource(body is null && address.StartsWith("https") ? 8000 : 1500);
            using var ask = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, address);
            if (body is not null) ask.Content = new StringContent(Json.Write(body), Encoding.UTF8, "application/json");
            using var got = await TurnTalk.Http.SendAsync(ask, soon.Token);
            return got.IsSuccessStatusCode ? Json.Parse(await got.Content.ReadAsStringAsync()) as Map : null;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException or FormatException) { return null; }
    }

    public const string Router = "https://openrouter.ai/api/v1";

    /// <summary>A free model there that understands pictures and can keep a longer talk, or "" when none is listed.</summary>
    public static async Task<string> FreeModel(string at = Router) => Pick((await Ask(at + "/models"))?.Maps("data") ?? []);
    internal static string Pick(IEnumerable<Map> all) => all.Where(m => m.Str("id")?.EndsWith(":free") == true && m.In("architecture").At<List<object?>>("input_modalities")?.Contains("image") == true)
        .OrderByDescending(m => m.At<double>("context_length")).Select(m => m.Str("id")!).FirstOrDefault() ?? "";

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
    /// <summary>Goes up with every copy, also of the same text.</summary>
    public static uint Copies => GetClipboardSequenceNumber();

    // ---- Keys on the clipboard

    /// <summary>Which AI a copied text is a key for, or null when it isn't one.</summary>
    internal static string? KeyFor(string? text)
    {
        text = text?.Trim() ?? "";
        if (text.Length is < 24 or > 400) return null;
        if (Regex.IsMatch(text, @"^(AIza[\w-]{30,}|AQ\.[\w.-]{20,})$")) return "Gemini";
        if (Regex.IsMatch(text, @"^sk-ant-[\w-]{20,}$")) return "Claude";
        if (Regex.IsMatch(text, @"^sk-or-[\w-]{20,}$")) return "Other";
        return Regex.IsMatch(text, @"^sk-[\w-]{20,}$") ? "ChatGPT" : null;
    }

    public static string? Copied()
    {
        try { return Clipboard.ContainsText() ? Clipboard.GetText().Trim() : null; }
        catch (System.Runtime.InteropServices.COMException) { return null; }
    }

    // ---- A test that asks nothing, so it costs nothing

    /// <summary>Null when the AI answers, else what is wrong in plain words.</summary>
    public static async Task<string?> Try(Ai ai, string key, string use)
    {
        if (!ai.IsLive)
        {
            try
            {
                using var soon = new CancellationTokenSource(12000);
                using var ask = new HttpRequestMessage(HttpMethod.Get, ai.Kind == AiKind.Claude ? ai.Address.Replace("/messages", "/models") : ai.Address + (ai.Address == Router ? "/key" : "/models")); // the list of models there is open to all
                if (ai.Kind == AiKind.Claude) { ask.Headers.Add("x-api-key", key); ask.Headers.Add("anthropic-version", "2026-10-21"); }
                else if (key.Length > 0) ask.Headers.TryAddWithoutValidation("Authorization", "Bearer " + key);
                using var got = await TurnTalk.Http.SendAsync(ask, soon.Token);
                return got.IsSuccessStatusCode ? null : Talk.Plain(((int)got.StatusCode).ToString(), ai.Name);
            }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or IOException) { return ai.IsHere ? "The AI on this PC isn't running. Start it and try again." : $"{ai.Name} can't be reached. Check your internet connection."; }
        }
        var done = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var t = Talk.With(ai, key, use);
        t.Ready = () => done.TrySetResult(null); t.Failed = why => done.TrySetResult(why);
        t.Open();
        return await Task.WhenAny(done.Task, Task.Delay(20000)) == done.Task ? await done.Task : $"{ai.Name} didn't answer. Check your internet connection.";
    }
}

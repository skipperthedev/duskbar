// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Duskbar.Notch;

/// <summary>The settings page of the guide.</summary>
internal sealed partial class SettingsWindow
{
    private UIElement Guide_()
    {
        var ai = Ai.Chosen(P); var other = ai.Kind == AiKind.Other;
        var missing = ai.Missing() is not null;
        TextBox Text(string now, string hint, double width, Action<string> set)
        {
            var t = new TextBox { Style = (Style)Resources["Field"], Width = width, Text = now, Tag = hint, MaxLength = 300 };
            void Keep() { if (t.Text.Trim() == now) return; now = t.Text.Trim(); set(now); _host.Save(); _host.Guide.Stop(); }
            t.LostKeyboardFocus += (_, _) => Keep(); t.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Keep(); Go("Live help"); } };
            return t;
        }
        var rows = new List<UIElement> { Line("AI", null, Choice([.. Ai.All.Select(a => a.Name)], ai.Name, v => { P.GuideAi = v; _host.Save(); _host.Guide.Stop(); Go("Live help"); }, 82)) };
        if (other) rows.Add(Line("Address", "Any AI with the OpenAI chat format, such as OpenRouter or Ollama.", Text(P.GuideAddress, "https://openrouter.ai/api/v1", 250, v => P.GuideAddress = v)));
        rows.Add(Line("Model", other ? "It has to understand pictures." : "Leave it empty for the recommended one.", Text(Ai.ModelOf(P, ai.Name), Ai.All.First(a => a.Name == ai.Name).Model, 250, v => { switch (ai.Name) { case "ChatGPT": P.GuideChatGpt = v; break; case "Claude": P.GuideClaude = v; break; case "Other": P.GuideOther = v; break; default: P.GuideGemini = v; break; } })));

        if (!missing) rows.Add(Line("Another AI", "Finds or connects one step by step.", Button_("Set up", () => { _connect = true; Go("Live help"); })));
        if (Keys.Has(ai.KeyName)) rows.Add(Line("Your key", "Saved and encrypted on this PC.", Button_("Remove", () => { Keys.Set(ai.KeyName, null); _host.Guide.Stop(); Go("Live help"); })));
        else
        {
            var key = new PasswordBox { Width = 170, Height = 32, Padding = new(8, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, BorderThickness = new(0), Foreground = Look.Text, CaretBrush = Look.Text, MaxLength = 400 };
            AutomationProperties.SetName(key, "Your key");
            void Save() { if (key.Password.Trim().Length < 8) return; if (Keys.Set(ai.KeyName, key.Password)) Go("Live help"); else MessageBox.Show(this, "The key couldn't be saved. Check that your drive isn't full.", Title); }
            key.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Save(); } };
            var save = Button_("Save", Save, true); save.Margin = new(8, 0, 0, 0);
            rows.Add(Line("Your key", ai.IsHere ? "Not needed for an AI on this PC." : "Paste it here. It is encrypted and stays on this PC.", new StackPanel { Orientation = Orientation.Horizontal, Children = { new Border { Child = key, CornerRadius = new(10), BorderThickness = new(1), BorderBrush = (Brush)Resources["Line"] }, save } }));
        }
        if (ai.KeyPage.Length > 0) rows.Add(Line($"Get a key from {ai.Maker}", ai.Kind == AiKind.Gemini ? "Google offers a free one with limits." : "Paid by use, apart from a normal chat plan.", Button_("Open page", () => Process.Start(new ProcessStartInfo(ai.KeyPage) { UseShellExecute = true })?.Dispose())));

        var easy = new StackPanel();
        if (missing || _connect) { _connect = true; Easy(easy, ai); }
        return Column(
            easy,
            Head("Live help"),
            Group(
                Line("Button on the dock", "Ask for help. An AI looks at your screen and shows you where to click.", Switch(P.Guide, v => { P.Guide = v; if (!v) _host.CloseGuide(); _host.Apply(Part.Dock); })),
                Line("Open it now", null, Button_("Open", _host.OpenGuide)),
                Line("Ctrl+Alt+H opens and closes it", _host.GuideKeyTaken ? "Another program already uses these keys." : null, Switch(P.GuideShortcut, v => { P.GuideShortcut = v; _host.Save(); _host.HearKeys(); if (_host.GuideKeyTaken) Go("Live help"); })),
                Line("Use of your AI's limit", "Light lasts longest. Every click and question is still seen at once.", Pick(["Light", "Normal", "Full"], nameof(Prefs.GuideUse), 0)),
                Line("Think before each step", "Fewer mistakes when you jump ahead. Answers come a little later.", Switch(P.GuideThink, v => { P.GuideThink = v; _host.Save(); _host.Guide.Stop(); }))),
            Head(missing ? "Or set it up by hand" : "Your AI"), Group([.. rows]),
            Note(ai.Kind switch
            {
                AiKind.Gemini => "Live: sees your screen as it changes, hears you and talks back. On Full it may also speak up before you click wrong.",
                AiKind.OpenAi => "Live voice. It gets a new picture when you speak, when you click, and when the screen changes.",
                AiKind.Claude => "Claude has no live voice or video. It looks after every click, and Windows reads its answers aloud. The model claude-haiku-5-5 costs about 40 times less for each look.",
                _ => "It looks after every click, and Windows reads its answers aloud.",
            }),
            Head("Voice"),
            Group(
                Line("Speak the steps aloud", null, Switch(P.GuideSpeaks, v => { P.GuideSpeaks = v; if (!v) _host.Guide.Hush(); _host.Save(); })),
                Line("Start with the microphone on", "Otherwise press the microphone when you want to talk.", Switch(P.GuideMic, v => { P.GuideMic = v; _host.Save(); })),
                Line("Let me talk over it", "Only with headphones. With speakers it would hear itself.", Switch(P.GuideInterrupt, v => { P.GuideInterrupt = v; _host.Save(); }))),
            Note((ai.IsHere ? "This AI runs on your PC, so your screen stays here. " : $"While the box is open and helping, {ai.Maker} receives everything on your main screen{(ai.IsLive ? ", and your voice while the microphone is lit" : "")}. " + (ai.Kind == AiKind.Gemini ? "With a free key, Google may use it to improve its products. " : "")) +
                "Nothing is saved to disk. It pauses while a password program is in front, and stops after three quiet minutes. It can't click or type."));
    }

    // ---- Connecting an AI in a few clicks

    private bool _connect;
    private uint _tried;

    /// <summary>What this PC already has, then three steps for a new one. A key copied while this is open connects by itself.</summary>
    private void Easy(StackPanel to, Ai ai)
    {
        var state = Note("Looking for AIs on this PC…"); var found = Group(); found.Visibility = Visibility.Collapsed;
        to.Children.Add(Head("Set up your AI")); to.Children.Add(found); to.Children.Add(state);
        _ = List();

        async Task List()
        {
            var all = await Setup.Look();
            if (all.Count > 0) { Fill(found, all.Select(f => (UIElement)Line(f.Title, f.Note, Button_("Use", () => _ = Connect(f.Ai, f.Key, f.Address, f.Model, state), true)))); found.Visibility = Visibility.Visible; }
            if (!_testing) state.Text = all.Count > 0 ? "Found on this PC. Or connect another one:" : "There is no ready AI on this PC yet. Connect one here, it takes about a minute:";
        }

        var kind = ai.Kind == AiKind.Other ? Ai.All[0] : ai;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new(0, 10, 0, 10) };
        foreach (var a in Ai.All.Where(a => a.Kind != AiKind.Other))
        {
            var b = Button_(a.Kind == AiKind.Gemini ? "Gemini, free to start" : a.Name, () => { P.GuideAi = a.Name; _host.Save(); _host.Guide.Stop(); Go("Live help"); }, a.Name == kind.Name); b.Margin = new(0, 0, 8, 0); row.Children.Add(b);
        }
        to.Children.Add(row);
        var (create, pay) = kind.Kind switch
        {
            AiKind.Gemini => ("Sign in with your Google account, accept Google's terms if it asks, then press Create API key.", "Free with limits, also without a Gemini subscription. Google AI Pro and Ultra include monthly credit for more, which you claim on that same site; Google AI Plus doesn't."),
            AiKind.OpenAi => ("Sign in with your ChatGPT account, then press Create new secret key.", "OpenAI bills this apart from ChatGPT Plus, so the account needs some credit under Billing."),
            _ => ("Sign in, then press Create key and give it a name such as Duskbar.", "Anthropic bills this apart from the Claude app, so the account needs some credit under Billing."),
        };
        to.Children.Add(Group(
            Line($"1. Open {kind.Maker}'s key page", "It opens in your browser, where you may already be signed in.", Button_("Open page", () => Process.Start(new ProcessStartInfo(kind.KeyPage) { UseShellExecute = true })?.Dispose(), true)),
            Line("2. Make a key", create),
            Line("3. Press copy next to the key", "Duskbar notices it, tests it and connects. There is nothing to paste.")));
        to.Children.Add(Note(pay + " A key works like a password: don't share it. Duskbar looks at what you copy only while this page is open, and only for a key."));

        _refresh = () =>
        {
            if (_testing || Setup.Copies == _tried) return;
            _tried = Setup.Copies;
            if (Setup.Copied() is { } text && Setup.KeyFor(text) is { } name) _ = Connect(name, text, name == "Other" ? Setup.Router : "", "", state);
        };
    }

    private bool _testing;
    private async Task Connect(string name, string? key, string address, string model, TextBlock state)
    {
        var ai = Ai.All.First(a => a.Name == name); var other = ai.Kind == AiKind.Other;
        ai = ai with { Address = other ? address : ai.Address, Model = other ? model : Ai.ModelOf(P, name) is { Length: > 0 } m ? m : ai.Model };
        _testing = true; state.Foreground = Look.Text; state.Text = key is null ? $"Connecting to {model}…" : $"Found a key for {(other ? "OpenRouter" : name)}. Testing it…";
        var wrong = await Setup.Try(ai, key ?? "", P.GuideUse);
        if (wrong is null && other && model.Length == 0) model = await Setup.FreeModel();
        _testing = false;
        if (wrong is not null && !wrong.Has("limit")) { state.Text = wrong + (wrong.Has("accept the key") ? " A new key can take a minute to start working. Copy it again to retry." : ""); state.Foreground = Look.Of("#FFB4A8"); return; }
        if (key is not null && !Keys.Set(ai.KeyName, key)) { state.Text = "The key couldn't be saved. Check that your drive isn't full."; return; }
        P.GuideAi = name; if (other) (P.GuideAddress, P.GuideOther) = (address, model);
        _host.Save(); _host.Guide.Stop(); _connect = false;
        // The key doesn't stay behind on the clipboard.
        if (key is not null && Setup.Copied() == key) try { Clipboard.Clear(); } catch (System.Runtime.InteropServices.COMException) { }
        if (!IsLoaded) return;
        if (_now == "Live help") Go("Live help");
        _host.OpenGuide();
    }
}

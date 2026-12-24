// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Duskbar.Notch;

internal enum GuideState { Off, Joining, On }
internal enum Hit { Right, Wrong, Free }

/// <summary>One helping session: shows the AI the screen while it runs, watches where the person clicks, and moves the virtual cursor. It never clicks itself.</summary>
internal sealed class Guide : IDisposable
{
    private readonly Host _host;
    private readonly DispatcherTimer _look = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) }, _follow = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly List<string> _notes = [];
    private GuidePointer? _pointer;
    private Talk? _talk;
    private Ai _ai = Ai.All[0];
    private Mic? _mic;
    private Speaker? _speaker;
    private LocalVoice? _voice;
    private CancellationTokenSource? _over, _settling;
    private Thing? _target;
    private Rect _box = Rect.Empty;
    private string _label = "", _ask = "", _words = "";
    private bool _fresh = true, _following, _done;
    private string _act = "", _goal = "", _later = "";
    private readonly List<string> _steps = [];
    private bool _reached, _saying;
    private DateTime _spoke, _asked, _rightAt;
    private Rect _rightBox = Rect.Empty;
    private int _pointing;
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private byte[]? _sent;
    private DateTime _sentAt, _alive;
    private IntPtr _front;
    /// <summary>Only for the tests: where clicks come from.</summary>
    internal bool Pretend;

    public GuideState State { get; private set; }
    public string Line { get; private set; } = "";
    public string Heard { get; private set; } = "";
    public string? Trouble { get; private set; }
    public bool IsListening { get; private set; }
    public bool IsPaused { get; private set; }
    public bool IsThinking { get; private set; }
    public Ai Ai => State == GuideState.Off ? Ai.Chosen(_host.Prefs) : _ai;
    public Rect Target => _box;
    public event Action? Changed;

    public Guide(Host host)
    {
        _host = host;
        _look.Tick += (_, _) => Look();
        _follow.Tick += (_, _) => Follow();
    }

    private void Post(Talk from, Action act) => _ui.BeginInvoke(new Action(() => { if (_talk == from) act(); }));

    /// <summary>Starts if needed, and asks. Empty words only open the line, for talking.</summary>
    public void Ask(string text)
    {
        text = text.Trim(); Trouble = null; Heard = ""; _alive = DateTime.UtcNow;
        if (State == GuideState.Off && !Start(Ai.Chosen(_host.Prefs))) { Changed?.Invoke(); return; }
        if (text.Length > 0)
        {
            Hush(); Line = ""; _fresh = true; IsThinking = true; _done = false; Unpoint(); Remember(text);
            if (State == GuideState.On) Send(Waiting() + text); else _ask = text;
        }
        Changed?.Invoke();
    }

    /// <summary>The very first time, before an AI is connected.</summary>
    public void Welcome() { Trouble = "Connect an AI first. It takes about a minute, and Google offers a free one."; Changed?.Invoke(); }

    /// <summary>For steps without a click, such as typing or scrolling.</summary>
    public void Next()
    {
        if (State != GuideState.On) return;
        Trouble = null; IsThinking = true; _alive = DateTime.UtcNow; _done = false; Hush(); Unpoint();
        Step("said a step was done"); Send(Waiting() + "[Duskbar] The person says this step is done. Look at the screen and give the next one.");
        Changed?.Invoke();
    }

    // ---- What it must not forget

    /// <summary>The first wish stays the goal until it is reached. Later words are kept beside it.</summary>
    private void Remember(string text)
    {
        if (text.Length > 300) text = text.Substring(0, 300);
        if (_goal.Length == 0 || _reached) { (_goal, _later, _reached) = (text, "", false); _steps.Clear(); } else _later = text;
    }

    private void Step(string what) { _steps.Add(what); if (_steps.Count > 8) _steps.RemoveAt(0); }

    /// <summary>Goes along with every question. The AI lets go of older parts of the talk to save the limit, and this way never of the goal.</summary>
    internal string Recall() => _goal.Length == 0 ? "" : $"\n[Duskbar] The goal: \"{_goal}\"." + (_later.Length > 0 ? $" Their latest words: \"{_later}\"." : "") + (_steps.Count > 0 ? " What they did so far, oldest first: " + string.Join("; ", _steps) + "." : "");

    /// <summary>Takes over what was about to be sent, so two questions never cut each other off.</summary>
    private string Waiting()
    {
        _settling?.Cancel(); _answer = false; _was = null;
        lock (_notes) { var all = _notes.Count == 0 ? "" : string.Join("\n", _notes) + "\n"; _notes.Clear(); return all; }
    }

    /// <summary>Still talking, or a sentence is still arriving.</summary>
    private bool IsSpeaking => _speaker?.IsPlaying == true || _voice?.IsSpeaking == true || _saying && (DateTime.UtcNow - _spoke).TotalSeconds < 3;

    internal bool Start(Ai ai, string? key = null)
    {
        if (key is null && ai.Missing() is { } missing) { Trouble = missing; return false; }
        _ai = ai; Trouble = null; State = GuideState.Joining; _over = new(); _sent = null; _alive = DateTime.UtcNow; _words = ""; _done = false; _down = _enter = true; // a press from before doesn't count
        var t = _talk = Talk.With(ai, key ?? Keys.Get(ai.KeyName) ?? "", _host.Prefs.GuideUse, _host.Prefs.GuideThink); _busy = 0; _gate = new();
        t.Ready = () => Post(t, OnReady);
        t.Said = s => Post(t, () => { if (_fresh) { Line = ""; _fresh = false; } Line += s; _words += s; IsThinking = false; Trouble = null; _saying = true; _spoke = _alive = DateTime.UtcNow; Changed?.Invoke(); });
        t.Heard = s => Post(t, () => { Heard += s; _alive = DateTime.UtcNow; Changed?.Invoke(); });
        t.Sound = b => { if (_talk == t && _host.Prefs.GuideSpeaks) (_speaker ??= new()).Play(b); };
        t.Pointed = h => Post(t, () => Point(h));
        t.TurnEnded = () => Post(t, () =>
        {
            if (Heard.Trim().Length > 0) Remember(Heard.Trim());
            _fresh = true; IsThinking = _saying = false; Heard = "";
            if (t.MicRate == 0 && _host.Prefs.GuideSpeaks && _words.Length > 0) (_voice ??= Voice()).Say(_words);
            _words = ""; Changed?.Invoke();
        });
        t.Interrupted = () => { _speaker?.Clear(); Post(t, () => { _fresh = true; _saying = false; }); };
        t.Finished = () => Post(t, () => { _done = _reached = true; Unpoint(); Changed?.Invoke(); });
        t.Failed = why => Post(t, () => { if (t is TurnTalk) { Trouble = why; IsThinking = false; } else Stop(why); Changed?.Invoke(); });
        t.Open();
        _look.Start();
        return true;
    }

    private LocalVoice Voice() => new(text => _ui.BeginInvoke(new Action(() => { if (IsListening) Ask(text); })));

    private void OnReady()
    {
        State = GuideState.On;
        _ = Stream(_talk!, _over!.Token);
        if (_host.Prefs.GuideMic && !IsListening) Listen(true);
        if (_ask.Length > 0) { Send(_ask); _ask = ""; } else Picture(_talk!);
        Changed?.Invoke();
    }

    /// <summary>A picture first, then the words about it.</summary>
    private async void Send(string text)
    {
        var t = _talk; if (t is null) return;
        await Task.Run(() => Picture(t));
        if (_talk == t) { _asked = DateTime.UtcNow; t.Tell(text == _goal && _steps.Count == 0 ? text : text + Recall(), true); }
    }

    private const int Small = 480;
    private void Picture(Talk t)
    {
        if (IsPrivate(Native.GetForegroundWindow()) || IsPrivate(_front) || Eyes.Take(t.Wide) is not { } f) return;
        t.Show(f); _sent = Eyes.Take(Small, false)?.Mini; _sentAt = DateTime.UtcNow;
    }

    /// <summary>The running view: up to one picture a second to an AI that takes video, and none while nothing moves.</summary>
    private async Task Stream(Talk t, CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                await Task.Delay(1000, stop);
                if ((DateTime.UtcNow - _alive).TotalMinutes > 3) { Stop("Stopped after three quiet minutes, to save your limit. Ask again any time."); Changed?.Invoke(); return; }
                var hidden = IsPrivate(Native.GetForegroundWindow()) || IsPrivate(_front);
                if (hidden != IsPaused) { IsPaused = hidden; Changed?.Invoke(); }
                if (IsThinking && t.MicRate > 0 && (DateTime.UtcNow - _asked).TotalSeconds > 25) { IsThinking = false; Trouble = "No answer came. Ask once more, or press the next button."; _asked = DateTime.UtcNow; Changed?.Invoke(); }
                if (hidden || _done) continue; // nothing is sent once the goal is reached
                if (_act == "scroll" && await Task.Run(() => Eyes.Take(Small, false)) is { } now && Frame.Differs(_sent, now.Mini)) { Unpoint(); Step("scrolled"); Note("[Duskbar] The person scrolled. Give the next step.", true); continue; }
                await Task.Run(() =>
                {
                    // Live voice AIs without video still get a new picture when the screen changed, only less often.
                    var old = (DateTime.UtcNow - _sentAt).TotalSeconds;
                    if (t.MicRate == 0 || old < Gap(_host.Prefs.GuideUse, t.TakesVideo, _busy) - .3) return;
                    // A small look first. The full picture is only made when something changed.
                    if (Eyes.Take(Small, false) is not { } small) return;
                    if (!Frame.Differs(_sent, small.Mini) && old < 90) { _busy = 0; return; } // the line closes after two silent minutes
                    _busy++; Picture(t);
                });
            }
        }
        catch (OperationCanceledException) { }
    }

    private int _busy;
    /// <summary>Seconds between pictures of a changing screen. While a video plays they come further apart. A click or a question always sends one at once.</summary>
    internal static double Gap(string use, bool video, int busy) => use switch { "Full" => 1, "Normal" => 2.5, _ => 6 } * (video ? 1 : 3) * (busy > 5 && use != "Full" ? 3 : 1);

    private static readonly string[] Private = ["1password", "bitwarden", "keepass", "keepassxc", "dashlane", "lastpass", "protonpass", "nordpass", "enpass", "roboform"];
    internal static bool IsPrivateName(string? exe) => exe is not null && Private.Any(p => Path.GetFileNameWithoutExtension(exe).Replace(" ", "").StartsWith(p, StringComparison.OrdinalIgnoreCase));
    private static bool IsPrivate(IntPtr h) { if (h == IntPtr.Zero) return false; Native.GetWindowThreadProcessId(h, out var id); return IsPrivateName(Native.PathOf(id)); }

    // ---- The virtual cursor

    private async void Point(Hint hint)
    {
        var (w, h) = Eyes.Screen; double x = hint.X * w, y = hint.Y * h;
        var t = _talk; var mine = ++_pointing;
        if (_answer) return; // the person has already moved on, and a newer answer is on its way
        var thing = await Finder.Match(x, y, hint.Label, _front);
        if (_talk != t || t is null || mine != _pointing || _answer) return;
        _act = hint.Act; _target = thing; _label = hint.Label.Length > 0 ? hint.Label : thing?.Name ?? "";
        _box = thing?.Box ?? new Rect(x - 24, y - 24, 48, 48);
        (_pointer ??= new()).Go(_box, Say(hint.Act, _label));
        _follow.Start(); _alive = DateTime.UtcNow;
        Changed?.Invoke();
    }

    internal static string Say(string act, string label)
    {
        if (label.Length > 34) label = label.Substring(0, 33) + "…";
        var what = act switch { "double-click" => "Double-click", "right-click" => "Right-click", "type" => "Type in", "scroll" => "Scroll", _ => "Click" };
        return label.Length == 0 || act == "scroll" ? what + " here" : $"{what} {label}";
    }

    private void Unpoint() { _pointing++; _target = null; _box = Rect.Empty; _label = _act = ""; _follow.Stop(); _pointer?.Leave(); }

    /// <summary>Stays on the button while the page scrolls or the window moves.</summary>
    private async void Follow()
    {
        if (_following || _target?.Element is not { } e) return;
        _following = true;
        var (w, h) = Eyes.Screen;
        var box = await Task.Run(() => { try { return e.Current.IsOffscreen ? Rect.Empty : e.Current.BoundingRectangle; } catch (Exception x) when (x is System.Windows.Automation.ElementNotAvailableException || x.IsWindows()) { return Rect.Empty; } });
        _following = false;
        if (_target?.Element != e) return;
        if (box.IsEmpty || !box.IntersectsWith(new(0, 0, w, h))) { _pointer?.Fade(true); return; }
        _pointer?.Fade(false);
        if (Math.Abs(box.X - _box.X) + Math.Abs(box.Y - _box.Y) + Math.Abs(box.Width - _box.Width) < 3) return;
        _box = box; _pointer?.Jump(box); Changed?.Invoke();
    }

    // ---- What the person does

    internal static Hit Judge(Rect target, double x, double y)
    {
        if (target.IsEmpty) return Hit.Free;
        target.Inflate(10, 10);
        return target.Contains(x, y) ? Hit.Right : Hit.Wrong;
    }

    private void Look()
    {
        var front = Native.GetForegroundWindow();
        if (front != IntPtr.Zero && !IsOwn(front)) _front = front;
        // Only the mouse buttons and Enter are looked at. What is typed is never read.
        bool left = (GetAsyncKeyState(1) & 0x8001) != 0, right = (GetAsyncKeyState(2) & 0x8001) != 0, enter = (GetAsyncKeyState(13) & 0x8001) != 0;
        var down = left || right;
        if (Pretend) return;
        if (enter && !_enter && !IsOwn(front) && !_done)
        {
            var typed = _act == "type"; if (typed) Unpoint();
            Step("pressed Enter"); Note("[Duskbar] The person pressed Enter." + (typed ? " Give the next step." : ""), typed);
        }
        if (down && !_down && Native.GetCursorPos(out var p)) Clicked(p.X, p.Y, right && !left);
        (_down, _enter) = (down, enter);
    }
    private bool _down, _enter;

    /// <summary>The box, the settings and the cursor itself aren't part of the task.</summary>
    private static bool IsOwn(IntPtr h) => Application.Current?.Windows.OfType<Window>().Any(w => w is GuideBox or SettingsWindow or GuidePointer && new System.Windows.Interop.WindowInteropHelper(w).Handle == h) == true;

    internal async void Clicked(int x, int y, bool right = false)
    {
        var under = GetAncestor(WindowFromPoint(new() { X = x, Y = y }), 2);
        if (State != GuideState.On || _done || IsOwn(under)) return;
        // The second half of a double-click says nothing new.
        if ((DateTime.UtcNow - _rightAt).TotalMilliseconds < 650 && _rightBox.Contains(x, y)) return;
        // Scrolling and typing need clicks of their own, so only a click on the field itself is judged there.
        var hit = _act == "scroll" ? Hit.Free : Judge(_box, x, y); var typing = _act == "type"; var label = _label; var t = _talk;
        if (typing && hit == Hit.Wrong) hit = Hit.Free;
        // People jump ahead or know a shorter way. Whether a click led somewhere shows on the screen, so it is compared with how it looked right now.
        var led = hit == Hit.Wrong || hit == Hit.Free && _act.Length == 0 && _goal.Length > 0 && !_reached;
        var before = led ? Eyes.Take(Small, false)?.Mini : null; // right here, as the page may change within a few milliseconds
        // What a click does shows in the window that was clicked, around the mouse if that is only a bar, or as another window in front.
        if (_was is null) { _near = Of(under); if (_near.IsEmpty || _near.Height < 150) _near.Union(new Rect(x - 200, y - 200, 400, 400)); _ahead = InFront(); }
        if (hit == Hit.Right) { _pointer?.Yes(); (_rightAt, _rightBox) = (DateTime.UtcNow, _box); _target = null; _box = Rect.Empty; _label = ""; _follow.Stop(); if (!typing) _act = ""; }
        // Read what was under the mouse at once, before the page moves on.
        var thing = await Finder.At(x, y, 500);
        if (_talk != t) return;
        var on = thing is { Name.Length: > 0 } ? $"\"{(thing.Name.Length > 80 ? thing.Name.Substring(0, 80) : thing.Name)}\"" : "something without a name";
        var how = right ? "right-clicked" : "clicked"; var meant = label.Length > 0 ? $"\"{label}\"" : "where you pointed";
        if (hit == Hit.Right || thing is { Name.Length: > 0 }) Step(how + " " + (hit == Hit.Right && label.Length > 0 ? meant : on));
        var (w, h) = Eyes.Screen;
        Note(hit switch
        {
            Hit.Right when typing => $"[Duskbar] Right: the person {how} the field {(label.Length > 0 ? meant : "you pointed at")} and is typing now. Wait until they press Enter or say they are done.",
            Hit.Right => $"[Duskbar] Right: the person {how} {meant}. Give the next step.",
            _ when led => $"[Duskbar] The person {how} {on} by themselves{(hit == Hit.Wrong ? $", not {meant}" : "")}, {100 * x / w}% from the left and {100 * y / h}% from the top. The screen changed. They may be ahead of you or know another way, so go on from the screen as it is now.",
            _ => $"[Duskbar] The person {how} {on}.",
        }, hit == Hit.Right && !typing, before);
    }

    private bool _answer;
    private byte[]? _was;
    private Rect _near = Rect.Empty;
    private IntPtr _ahead;
    private static Rect Of(IntPtr h) => h != IntPtr.Zero && Native.GetWindowRect(h, out var b) ? new(b.Left, b.Top, Math.Max(0, b.Right - b.Left), Math.Max(0, b.Bottom - b.Top)) : Rect.Empty;
    /// <summary>Where the page is that they work on, so that a video elsewhere neither delays an answer nor looks like an effect.</summary>
    private Rect? Near() => _near.IsEmpty ? null : Rect.Union(_near, Of(InFront()));
    private IntPtr InFront() => Pretend ? _front : Native.GetForegroundWindow();

    /// <summary>Waits for the page to finish and for the voice to end its sentence, then passes on everything that happened with a fresh picture.</summary>
    /// <param name="before">How the screen looked before a click that wasn't asked for. When nothing changed since, the cursor says so and the AI needn't be asked.</param>
    private async void Note(string text, bool answer = false, byte[]? before = null)
    {
        if (State != GuideState.On || _talk is not { } t) return;
        lock (_notes) { _notes.Add(text); if (_notes.Count > 6) _notes.RemoveAt(0); }
        _answer |= answer; _was ??= before; _alive = DateTime.UtcNow;
        if (_answer) { IsThinking = true; _asked = _alive; Changed?.Invoke(); }
        _settling?.Cancel(); var mine = _settling = CancellationTokenSource.CreateLinkedTokenSource(_over!.Token);
        try
        {
            await Eyes.Settle(mine.Token, where: Near);
            if (_was is { } was)
            {
                var now = await Task.Run(() => Eyes.Take(Small, false)); mine.Token.ThrowIfCancellationRequested(); _was = null;
                var front = InFront();
                if (now is not null && (front != _ahead && !IsOwn(front) || Frame.Differs(was, now.Mini, _near))) { _answer = IsThinking = true; _asked = DateTime.UtcNow; if (_target?.Element is null) Unpoint(); Changed?.Invoke(); }
                else if (!_answer) { lock (_notes) _notes.Clear(); if (!_box.IsEmpty) _pointer?.No(); return; }
            }
            // A click never cuts a sentence off. The next step follows once it is spoken.
            for (var i = 0; _answer && i < 100 && IsSpeaking; i++) await Task.Delay(120, mine.Token);
            await Task.Run(() => Picture(t));
            if (mine.IsCancellationRequested || _talk != t) return;
        }
        catch (OperationCanceledException) { return; }
        string all; lock (_notes) { all = string.Join("\n", _notes); _notes.Clear(); }
        if (_answer) { _fresh = true; _asked = DateTime.UtcNow; }
        t.Tell(_answer ? all + Recall() : all, _answer); _answer = false;
    }

    // ---- Sound

    public void Listen(bool on)
    {
        if (!on) { _mic?.Dispose(); _mic = null; _voice?.Listen(false); IsListening = false; Changed?.Invoke(); return; }
        if (State == GuideState.Off) { Ask(""); if (State == GuideState.Off) return; }
        var t = _talk!;
        if (t.MicRate == 0) IsListening = (_voice ??= Voice()).Listen(true);
        else
        {
            _mic?.Dispose();
            _mic = Mic.Open(t.MicRate, sound =>
            {
                if (_talk != t) return;
                // Without headphones the microphone would hear the AI and it would answer itself.
                if (!_host.Prefs.GuideInterrupt && _speaker?.IsPlaying == true) Array.Clear(sound, 0, sound.Length);
                var was = _gate.IsOpen;
                foreach (var s in _gate.Pass(sound)) t.Hear(s);
                if (was || !_gate.IsOpen) return;
                _done = false; _alive = DateTime.UtcNow; Task.Run(() => Picture(t)); // a question is about the screen of this moment
            });
            IsListening = _mic is not null;
        }
        Trouble = IsListening ? null : "Windows didn't give access to a microphone. Check Privacy in Windows' settings.";
        Changed?.Invoke();
    }

    private Gate _gate = new();
    public void Hush() { _speaker?.Clear(); _voice?.Hush(); }

    public void Stop(string? why = null)
    {
        var t = _talk; _talk = null; t?.Dispose();
        _over?.Cancel(); _settling?.Cancel(); _look.Stop(); _follow.Stop();
        _mic?.Dispose(); _mic = null; _speaker?.Dispose(); _speaker = null; _voice?.Dispose(); _voice = null;
        _pointer?.Close(); _pointer = null; _target = null; _box = Rect.Empty; _label = _ask = _words = _goal = _later = ""; _steps.Clear(); _was = null; _reached = _saying = false; lock (_notes) _notes.Clear();
        _act = ""; _answer = _done = IsListening = IsPaused = IsThinking = false; _fresh = true; State = GuideState.Off; Trouble = why; Heard = ""; Task.Run(Eyes.Forget);
        Changed?.Invoke();
    }

    public void Dispose() => Stop();

    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Native.Spot p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint how);
    [DllImport("user32.dll")] private static extern bool SetWindowDisplayAffinity(IntPtr h, uint how);
    /// <summary>Keeps a window out of the pictures, so the AI sees the page and not its own cursor.</summary>
    internal static bool Unseen(Window w) => SetWindowDisplayAffinity(new System.Windows.Interop.WindowInteropHelper(w).Handle, 0x11);
}

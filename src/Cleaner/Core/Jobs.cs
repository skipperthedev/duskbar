// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace Duskbar.Core;

/// <summary>What a running job can report.</summary>
public sealed class Job(string title, CancellationToken cancel, Action<Job> changed, Action<string> log)
{
    public string Title => title;
    public CancellationToken Cancel => cancel;
    public string Status { get; private set; } = "";
    /// <summary>0 to 1, or null when there's no telling.</summary>
    public double? Progress { get; private set; }

    public void Say(string status, double? progress = null) { Status = status; Progress = progress; log(status); changed(this); }

    /// <summary>Takes a line of script output: "::40 Copying files" is progress, the rest is for the log.</summary>
    public void Line(string text)
    {
        if (!text.StartsWith("::", StringComparison.Ordinal)) { log("  " + text); return; }
        var cut = text.IndexOf(' ');
        var number = cut > 2 && int.TryParse(text.Substring(2, cut - 2), out var n) ? n / 100.0 : (double?)null;
        Say(text.Substring(cut < 0 ? 2 : cut + 1), number);
    }
}

/// <summary>One thing at a time, in the order asked. Windows installers and settings don't like company.</summary>
public sealed class Jobs
{
    private readonly SemaphoreSlim _turn = new(1);
    private CancellationTokenSource? _cancel;
    private readonly List<string> _log = [];

    public Job? Current { get; private set; }
    public event Action? Changed;
    /// <summary>The job's title, and what went wrong if anything did.</summary>
    public event Action<string, Exception?>? Finished;

    public string Log { get { lock (_log) return string.Join(Environment.NewLine, _log); } }

    /// <returns>False when it failed or was cancelled.</returns>
    public async Task<bool> Run(string title, Func<Job, Task> work)
    {
        await _turn.WaitAsync();
        Exception? problem = null;
        using (var cancel = _cancel = new CancellationTokenSource())
        {
            Write("== " + title);
            Current = new Job(title, cancel.Token, _ => Changed?.Invoke(), Write);
            Changed?.Invoke();
            try { await Task.Run(() => work(Current)); }
            catch (Exception e) { problem = e; Write(e is OperationCanceledException ? "Cancelled" : "Failed: " + e.Message); }
            _cancel = null;
        }
        Current = null;
        _turn.Release();
        Changed?.Invoke();
        Finished?.Invoke(title, problem);
        return problem is null;
    }

    public void Stop() { try { _cancel?.Cancel(); } catch (ObjectDisposedException) { } }

    private void Write(string line) { lock (_log) { _log.Add($"{DateTime.Now:HH:mm:ss}  {line}"); if (_log.Count > 5000) _log.RemoveRange(0, 1000); } }
}

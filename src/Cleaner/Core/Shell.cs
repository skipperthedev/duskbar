// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using System.Diagnostics;
using System.Text;

namespace Duskbar.Core;

public sealed class ScriptException(string message, int code = 1) : Exception(message) { public int Code => code; }

/// <summary>Runs Windows' own tools without a window and passes on what they print.</summary>
public static class Shell
{
    public static readonly string System32 = Environment.SystemDirectory;
    private static readonly string PowerShellExe = Path.Combine(System32, @"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>
    /// Runs a script from the Scripts folder. The text travels in an environment variable: no temporary file that
    /// another program could swap, and no command line limit of 32,000 characters.
    /// Lines starting with "::" are progress ("::40 Copying files"). Everything else goes to the log.
    /// </summary>
    public static Task PowerShell(string script, Action<string>? line = null, CancellationToken cancel = default, params (string Name, string Value)[] values) => Script(Run, script, line, cancel, values);
    public static Task ReadPowerShell(string script, Action<string>? line = null, CancellationToken cancel = default, params (string Name, string Value)[] values) => Script(Read, script, line, cancel, values);

    private delegate Task<int> Runner(string exe, string arguments, Action<string>? line, CancellationToken cancel, params (string Name, string Value)[] values);
    private static async Task Script(Runner start, string script, Action<string>? line, CancellationToken cancel, params (string Name, string Value)[] values)
    {
        // A missing optional thing shouldn't stop a script, so scripts say "Stop" themselves where it matters.
        const string run = "$ErrorActionPreference='Continue';$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;" +
            "try{& ([scriptblock]::Create($env:DUSKBAR_SCRIPT));exit 0}catch{Write-Output ('!!'+$_.Exception.Message);exit 1}";
        string? problem = null;
        var all = values.Concat([("DUSKBAR_SCRIPT", script)]).ToArray();
        var code = await start(PowerShellExe, $"-NoLogo -NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{run}\"",
            l => { if (l.StartsWith("!!", StringComparison.Ordinal)) problem = l.Substring(2); else line?.Invoke(l); }, cancel, all);
        if (code != 0) throw new ScriptException(problem ?? $"PowerShell stopped with code {code}.", code);
    }

    /// <summary>Runs a command line such as "powercfg.exe /hibernate off" from System32.</summary>
    public static async Task Command(string command, Action<string>? line = null, CancellationToken cancel = default, params int[] alsoFine)
    {
        var cut = command.IndexOf(' ');
        var exe = cut < 0 ? command : command.Substring(0, cut);
        if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) exe += ".exe";
        var code = await Run(Path.Combine(System32, exe), cut < 0 ? "" : command.Substring(cut + 1), line, cancel);
        if (code != 0 && !alsoFine.Contains(code)) throw new ScriptException($"{exe} stopped with code {code}.", code);
    }

    /// <summary>Practice mode: nothing that could change the PC is started, only written to the log.</summary>
    public static bool Practice { get; set; }

    public static async Task<int> Run(string exe, string arguments, Action<string>? line = null, CancellationToken cancel = default, params (string Name, string Value)[] values)
    {
        if (!Practice) return await Read(exe, arguments, line, cancel, values).ConfigureAwait(false);
        line?.Invoke("Practice, not started: " + Path.GetFileName(exe) + (values.Length > 0 ? "" : " " + arguments));
        await Task.Delay(250, cancel).ConfigureAwait(false);
        return 0;
    }

    /// <summary>Like Run, for programs that only look. Runs in practice mode too.</summary>
    public static async Task<int> Read(string exe, string arguments, Action<string>? line = null, CancellationToken cancel = default, params (string Name, string Value)[] values)
    {
        cancel.ThrowIfCancellationRequested();
        using var p = new Process
        {
            EnableRaisingEvents = true,
            StartInfo = new(exe, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8, WorkingDirectory = System32,
            },
        };
        foreach (var (name, value) in values) p.StartInfo.EnvironmentVariables[name] = value;
        var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        p.Exited += (_, _) => exited.TrySetResult(true);
        void Pass(object _, DataReceivedEventArgs e) { if (Clean(e.Data) is { Length: > 0 } text) line?.Invoke(text); }
        p.OutputDataReceived += Pass;
        p.ErrorDataReceived += Pass;
        p.Start();
        p.StandardInput.Close();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        using (cancel.Register(() => { try { KillTree(p.Id); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { } }))
            await exited.Task.ConfigureAwait(false);
        p.WaitForExit(2000); // lets the last lines arrive, without hanging on a child that kept the pipe
        cancel.ThrowIfCancellationRequested();
        return p.ExitCode;
    }

    private static void KillTree(int id)
    {
        using var kill = Process.Start(new ProcessStartInfo(Path.Combine(System32, "taskkill.exe"), $"/T /F /PID {id}") { UseShellExecute = false, CreateNoWindow = true });
        kill?.WaitForExit(5000);
    }

    /// <summary>sfc prints UTF-16, and WinGet and DISM draw progress bars.</summary>
    private static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var b = new StringBuilder(text!.Length);
        foreach (var c in text) if (c is >= ' ' and < '\u2580' or > '\u259F' && c != '\uFFFD') b.Append(c);
        var clean = b.ToString().Trim();
        return clean.Trim('-', '\\', '|', '/', ' ').Length == 0 ? "" : clean;
    }
}

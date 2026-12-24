namespace Duskbar.Tests;

public class ToolTests
{
    [Fact]
    public void Json_round_trips()
    {
        var text = Json.Write(new Dictionary<string, object?> { ["a"] = new List<object?> { 1.5, true, null, "q\"\\\n\u00e9" }, ["b"] = new Dictionary<string, object?>(), ["c"] = new List<object?>() });
        Assert.Equal(text, Json.Write(Json.Parse(text)));
        Assert.Equal("\u00e9\t/", ((List<object?>)Json.Parse(" [\"\\u00e9\\t\\/\"] ")!)[0]);
    }

    [Theory]
    [InlineData("")] [InlineData("{")] [InlineData("[1,")] [InlineData("\"abc")] [InlineData("[1 2]")] [InlineData("{\"a\"}")] [InlineData("[1]x")] [InlineData("nope")] [InlineData("\"\\u12\"")]
    public void Bad_json_is_refused(string text) => Assert.Throws<FormatException>(() => Json.Parse(text));

    [Fact]
    public void Lists_load() { Assert.InRange(Catalog.Apps.Count, 200, 260); Assert.InRange(Catalog.Tweaks.Count, 50, 80); Assert.InRange(Catalog.StoreApps.Count, 30, 40); }

    [Fact]
    public void Every_app_makes_a_valid_WinGet_command() => Assert.All(Catalog.Apps, a => Assert.Contains("--exact", Winget.Arguments("install", a.Winget)));

    [Fact]
    public void Package_names_cannot_smuggle_in_options() => Assert.Throws<ArgumentException>(() => Winget.Arguments("install", "x --override evil"));

    [Fact]
    public void Store_apps_come_from_the_store() => Assert.Contains("--id 9NBLGGH4QGHW --exact --source msstore", Winget.Arguments("install", "msstore:9NBLGGH4QGHW"));

    [Theory]
    [InlineData(0, Outcome.Done)] [InlineData(3010, Outcome.Restart)] [InlineData(-1978335189, Outcome.AlreadyFine)] [InlineData(-1978335135, Outcome.AlreadyFine)] [InlineData(5, Outcome.Failed)]
    public void Exit_codes(int code, Outcome expected) => Assert.Equal(expected, Winget.Read(code, "install").Item1);

    [Theory]
    [InlineData("\"C:\\A b\\c.exe\" -x", "C:\\A b\\c.exe")]
    [InlineData("C:\\A b\\c.exe /tray", "C:\\A b\\c.exe")]
    [InlineData("rundll32", null)]
    public void Finds_the_program_in_a_command(string command, string? file) => Assert.Equal(file, StartupApps.FileOf(command));

    [Fact]
    public void Startup_apps_switch_the_way_Task_Manager_does()
    {
        var reg = new PracticeRegistry();
        reg.Set(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "Thing", new(Microsoft.Win32.RegistryValueKind.String, "\"C:\\nowhere\\thing.exe\""));
        var app = StartupApps.Find(reg).Single(a => a.Name == "Thing");
        Assert.True(StartupApps.IsOn(reg, app));
        StartupApps.Set(reg, app, false);
        Assert.False(StartupApps.IsOn(reg, app));
        Assert.StartsWith("03000000", reg.Get(app.Path, app.Value)!.Data);
        Assert.Equal(24, reg.Get(app.Path, app.Value)!.Data.Length);
        StartupApps.Set(reg, app, true);
        Assert.True(StartupApps.IsOn(reg, app));
    }

    [Fact]
    public void Cleaning_keeps_new_files_and_never_follows_links()
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "defog-clean-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string temp = Path.Combine(root, "temp"), outside = Path.Combine(root, "outside"), old = DateTime.Now.AddDays(-9).ToString("s");
            void Put(string path, bool isOld)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path, "12345");
                if (isOld) { File.SetCreationTime(path, DateTime.Parse(old)); File.SetLastWriteTime(path, DateTime.Parse(old)); }
            }
            Put(Path.Combine(temp, "sub", "old.txt"), true); Put(Path.Combine(temp, "new.txt"), false); Put(Path.Combine(outside, "precious.txt"), true);
            Directory.SetCreationTime(Path.Combine(temp, "sub"), DateTime.Parse(old));
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{temp}\\link\" \"{outside}\"") { UseShellExecute = false, CreateNoWindow = true }).WaitForExit();
            Assert.True(Directory.Exists(Path.Combine(temp, "link")));

            Assert.Equal(5, Cleaner.Measure([temp]));
            Assert.True(File.Exists(Path.Combine(temp, "sub", "old.txt")));
            Assert.Equal(5, Cleaner.Clean([temp]));
            Assert.False(Directory.Exists(Path.Combine(temp, "sub")));
            Assert.True(File.Exists(Path.Combine(temp, "new.txt")));
            Assert.True(File.Exists(Path.Combine(outside, "precious.txt")));
        }
        finally { Directory.Delete(Path.Combine(root, "temp", "link")); Directory.Delete(root, true); }
    }

    [Fact]
    public void Reads_WinUtil_files_and_skips_removals()
    {
        var c = Choices.Read("{\"WPFTweaks\":[\"WPFTweaksTelemetry\",\"WPFTweaksRemoveEdge\"],\"WPFInstall\":[\"WPFInstallvlc\"],\"x\":\"WPFTweaksLocation\"}");
        Assert.Equal(["WPFTweaksTelemetry", "WPFTweaksLocation"], c.On.Select(t => t.Id));
        Assert.Equal(["vlc"], c.Apps);
        var mine = Choices.Read("{\"defog\":1,\"on\":[\"WPFToggleDarkMode\"],\"off\":[\"WPFToggleNumLock\"]}");
        Assert.Equal("WPFToggleDarkMode", mine.On.Single().Id);
        Assert.Equal("WPFToggleNumLock", mine.Off.Single().Id);
    }

    [Fact]
    public async Task Jobs_run_one_at_a_time_and_report_trouble()
    {
        var jobs = new Jobs();
        int now = 0, most = 0;
        async Task Work(Job j) { most = Math.Max(most, Interlocked.Increment(ref now)); await Task.Delay(30); Interlocked.Decrement(ref now); }
        Assert.All(await Task.WhenAll(jobs.Run("a", Work), jobs.Run("b", Work), jobs.Run("c", Work)), Assert.True);
        Assert.Equal(1, most);
        Assert.False(await jobs.Run("bad", _ => throw new ScriptException("broken")));
        Assert.Contains("broken", jobs.Log);
        var slow = jobs.Run("slow", j => Task.Delay(20000, j.Cancel));
        await Task.Delay(50); jobs.Stop();
        Assert.False(await slow);
    }

    [Fact]
    public async Task Scripts_pass_on_progress_and_errors()
    {
        var lines = new List<string>();
        await Shell.ReadPowerShell("'::40 Copying'; $env:X; 'caf\u00e9'", lines.Add, default, ("X", "a \"quoted\" & value"));
        Assert.Equal(["::40 Copying", "a \"quoted\" & value", "caf\u00e9"], lines);
        Assert.Equal("Told you", (await Assert.ThrowsAsync<ScriptException>(() => Shell.ReadPowerShell("throw 'Told you'"))).Message);
    }

    [Fact]
    public void Reads_this_PC()
    {
        var s = Stats.Now();
        Assert.InRange(s.MemoryTotalGB, 1, 4096);
        Assert.InRange(s.Processes, 20, 5000);
        Assert.NotEmpty(StoreApps.Installed(new WindowsRegistry()));
    }
}

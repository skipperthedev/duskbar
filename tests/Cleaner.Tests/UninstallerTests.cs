using Microsoft.Win32;

namespace Duskbar.Tests;

/// <summary>Finding leftovers, on made-up folders and a made-up registry.</summary>
public sealed class UninstallerTests : IDisposable
{
    private const string List = @"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";
    private readonly string _root = Path.Combine(Path.GetTempPath(), "Duskbar-tests-" + Guid.NewGuid().ToString("N"));
    private readonly PracticeRegistry _reg = new();
    private readonly Uninstaller _tool;
    private string Pf => Path.Combine(_root, "Program Files");
    private string Data => Path.Combine(_root, "AppData");

    public UninstallerTests()
    {
        foreach (var d in new[] { Pf, Data, Path.Combine(_root, "Menu") }) Directory.CreateDirectory(d);
        _tool = new(_reg, new([Pf], [Data], [Path.Combine(_root, "Menu")]));
    }

    public void Dispose() => Directory.Delete(_root, true);

    private void Set(string key, string name, string value) => _reg.Set(key, name, new(RegistryValueKind.String, value));

    private InstalledProgram Install(string id, string name, string maker, string? folder = null)
    {
        folder ??= Make(Pf, name);
        Set(List + id, "DisplayName", name); Set(List + id, "Publisher", maker);
        Set(List + id, "InstallLocation", folder); Set(List + id, "UninstallString", $"\"{folder}\\uninstall.exe\" /x");
        return _tool.Find().Single(p => p.Key == List + id);
    }

    private static string Make(params string[] parts) { var d = Path.Combine(parts); Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "a.txt"), "x"); return d; }
    private string[] Left(InstalledProgram p) => [.. _tool.Leftovers(p, _tool.Find()).Select(l => l.Place + (l.Value is null ? "" : ">" + l.Value))];

    [Fact]
    public void Finds_files_settings_services_and_startup()
    {
        var p = Install("Blob", "Blobber 3.2 (x64)", "Acme Ltd", Make(Pf, "Blobber"));
        var data = Make(Data, "Blobber");
        var inner = Make(Data, "Acme Ltd", "Blobber");
        Set(@"HKCU:\Software\Blobber", "a", "1");
        Set(@"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "Blob", $"\"{p.Folder}\\tray.exe\" -min");
        Set(@"HKLM:\SYSTEM\CurrentControlSet\Services\BlobSvc", "ImagePath", $"\"{p.Folder}\\svc.exe\"");
        var left = Left(p);
        foreach (var x in new[] { p.Folder!, data, inner, @"HKCU:\Software\Blobber", @"HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Run>Blob", "BlobSvc", p.Key }) Assert.Contains(x, left);
        Assert.Equal(7, left.Length);
    }

    [Fact]
    public void Part_of_a_name_is_not_enough()
    {
        var p = Install("Blob", "Blobber", "Acme");
        Make(Data, "Blobber Pro"); Make(Data, "Blob"); Make(Data, "Acme", "Other"); Set(@"HKCU:\Software\BlobberTools", "a", "1");
        Assert.Equal([p.Folder!, p.Key], Left(p));
    }

    [Fact]
    public void What_another_program_still_uses_stays()
    {
        var one = Install("A", "Blobber 1.0", "Acme", Make(Pf, "Blobber", "1"));
        Install("B", "Blobber 2.0", "Acme", Make(Pf, "Blobber", "2"));
        Make(Data, "Blobber");
        Assert.Equal([one.Folder!, one.Key], Left(one).Where(x => x != Path.Combine(Pf, "Blobber")).ToArray());
        Assert.DoesNotContain(Path.Combine(Pf, "Blobber"), Left(one));
    }

    [Theory]
    [InlineData("Microsoft")] [InlineData("Windows")] [InlineData("Common Files")] [InlineData("Home DNS Guard")] [InlineData("MyDNS")] [InlineData("Google")] [InlineData("Packages")]
    public void Shared_folders_are_never_leftovers(string name)
    {
        var p = Install("X", name, "Someone", Make(Pf, name));
        Make(Data, name);
        Assert.Equal([p.Key], Left(p));
    }

    [Fact]
    public void Roots_Windows_and_personal_folders_are_refused()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var bad in new[] { Pf, Data, _root, @"C:\", @"C:\Windows", @"C:\Windows\System32\Blobber", home, home + @"\Documents\Blobber", Pf + @"\Blobber\..\..", "Blobber" }) Assert.False(_tool.Allowed(bad), bad);
        Assert.True(_tool.Allowed(Path.Combine(Pf, "Blobber")));
    }

    [Fact]
    public void Folders_with_saves_start_unticked()
    {
        var p = Install("Blob", "Blobber", "Acme");
        Make(Data, "Blobber", "Saves");
        Assert.False(_tool.Leftovers(p, []).Single(l => l.Place == Path.Combine(Data, "Blobber")).Sure);
    }

    [Fact]
    public void Links_are_never_followed()
    {
        var p = Install("Blob", "Blobber", "Acme");
        var target = Make(_root, "Precious");
        var link = Path.Combine(Data, "Blobber");
        using (var mk = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true })!) mk.WaitForExit();
        Assert.True(Directory.Exists(link));
        try { Assert.DoesNotContain(link, Left(p)); Assert.False(_tool.Allowed(link)); } finally { Directory.Delete(link); }
    }

    [Fact]
    public void Dead_entries_are_only_those_whose_file_is_missing()
    {
        Install("Gone", "Gone", "Acme", Path.Combine(Pf, "Gone"));
        var here = Install("Here", "Here", "Acme"); File.WriteAllText(Path.Combine(here.Folder!, "uninstall.exe"), "");
        Set(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "Old", Path.Combine(Pf, "nope.exe"));
        Set(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run", "Unplugged", @"Q:\app\nope.exe");
        Assert.Equal([List + "Gone", @"HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"], _tool.Dead().Select(d => d.Place).ToArray());
    }

    [Theory]
    [InlineData("Krita (x64) 5.3.4 (git c5b23e3)", "krita")] [InlineData("JetBrains Rider 2026.1.2", "jetbrainsrider")] [InlineData("Miro 0.11.208", "miro")] [InlineData("Project Lightning version 5.1.0.0", "projectlightning")] [InlineData("7-Zip 26.00 (x64)", "7zip")]
    public void Names_lose_their_version(string name, string plain) => Assert.Contains(plain, Uninstaller.NamesOf(new(name, null, null, null, "x", null, "k", 0)));

    [Theory]
    [InlineData("\"C:\\A b\\un.exe\" /S /x", "C:\\A b\\un.exe", "/S /x")] [InlineData("C:\\A b\\un.exe /S", "C:\\A b\\un.exe", "/S")] [InlineData("msiexec.exe /x{1}", "msiexec.exe", "/x{1}")]
    public void Splits_the_uninstall_command(string command, string exe, string arguments) => Assert.Equal((exe, arguments), Uninstaller.Split(command));

    [Fact]
    public async Task Files_go_to_the_Recycle_Bin_and_nothing_else_does()
    {
        var gone = Make(Data, "Blobber"); var stays = Make(Data, "Other");
        var stuck = await _tool.Delete([new(LeftoverKind.Folder, gone, null, "", 0, true), new(LeftoverKind.Folder, Data, null, "", 0, true)], _ => { }, default);
        Assert.False(Directory.Exists(gone)); Assert.True(Directory.Exists(stays));
        Assert.Equal(Data, Assert.Single(stuck).Place);
    }
}

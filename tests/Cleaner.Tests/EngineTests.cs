using Microsoft.Win32;

namespace Duskbar.Tests;

public class EngineTests
{
    private readonly PracticeRegistry _reg = new();
    private readonly PracticeServices _svc = new();
    private readonly List<string> _ran = [];
    private readonly TweakEngine _engine;

    public EngineTests() => _engine = new(_reg, _svc, (s, _) => { _ran.Add(s); return Task.CompletedTask; });

    private static Tweak Make(string id, RegEdit[] reg, ServiceEdit[]? svc = null) => new(id, "more", id, null, reg, svc ?? [], null, null, null, null, null);
    private static RegEdit Edit(string value, string? undo = null) => new(@"HKLM:\SOFTWARE\Test\Deep", "V", "DWord", value, undo, false);

    [Fact]
    public async Task Undo_brings_back_the_value_that_was_there_not_a_default()
    {
        _reg.Set(@"HKLM:\SOFTWARE\Test\Deep", "V", new(RegistryValueKind.DWord, "7"));
        var t = Make("a", [Edit("1", "0")]);
        await _engine.Set(t, true);
        Assert.True(_engine.IsOn(t));
        await _engine.Set(t, false);
        Assert.Equal("7", _reg.Get(@"HKLM:\SOFTWARE\Test\Deep", "V")!.Data);
    }

    [Fact]
    public async Task Undo_leaves_no_keys_behind()
    {
        var t = Make("a", [Edit("1")]);
        await _engine.Set(t, true);
        await _engine.Set(t, false);
        Assert.Null(_reg.Get(@"HKLM:\SOFTWARE\Test\Deep", "V"));
        Assert.False(_reg.KeyExists(@"HKLM:\SOFTWARE\Test"));
    }

    [Fact]
    public async Task Undo_keeps_what_the_user_changed_afterwards()
    {
        var t = Make("a", [Edit("1")]);
        await _engine.Set(t, true);
        _reg.Set(@"HKLM:\SOFTWARE\Test\Deep", "V", new(RegistryValueKind.DWord, "5"));
        await _engine.Set(t, false);
        Assert.Equal("5", _reg.Get(@"HKLM:\SOFTWARE\Test\Deep", "V")!.Data);
    }

    [Fact]
    public async Task Tweaks_that_share_a_value_undo_in_any_order()
    {
        _reg.Set(@"HKLM:\SOFTWARE\Test\Deep", "V", new(RegistryValueKind.DWord, "9"));
        Tweak a = Make("a", [Edit("1")]), b = Make("b", [Edit("2")]);
        await _engine.Set(a, true);
        await _engine.Set(b, true);
        await _engine.Set(b, false);
        Assert.True(_engine.IsOn(a));
        await _engine.Set(b, true);
        await _engine.Set(a, false);
        Assert.True(_engine.IsOn(b));
        await _engine.Set(b, false);
        Assert.Equal("9", _reg.Get(@"HKLM:\SOFTWARE\Test\Deep", "V")!.Data);
    }

    [Fact]
    public async Task A_tweak_WinUtil_turned_on_goes_back_to_the_default()
    {
        _reg.Set(@"HKLM:\SOFTWARE\Test\Deep", "V", new(RegistryValueKind.DWord, "1"));
        await _engine.Set(Make("a", [Edit("1", "3")]), false);
        Assert.Equal("3", _reg.Get(@"HKLM:\SOFTWARE\Test\Deep", "V")!.Data);
    }

    [Fact]
    public async Task Services_are_never_loosened_and_come_back()
    {
        _svc.SetStart("strict", 4); _svc.SetStart("loose", 2); _svc.Run("loose", true);
        var t = Make("a", [], [new("strict", 3, 2), new("loose", 4, 2), new("missing", 4, 2)]);
        await _engine.Set(t, true);
        Assert.Equal(4, _svc.Start("strict"));
        Assert.Equal(4, _svc.Start("loose"));
        Assert.False(_svc.IsRunning("loose"));
        Assert.True(_engine.IsOn(t));
        await _engine.Set(t, false);
        Assert.Equal(4, _svc.Start("strict"));
        Assert.Equal(2, _svc.Start("loose"));
        Assert.True(_svc.IsRunning("loose"));
    }

    [Fact]
    public async Task Every_tweak_in_the_list_turns_on_and_back_off_without_a_trace()
    {
        foreach (var t in Catalog.Tweaks.Where(t => !t.IsAction))
        {
            // Something odd in every value first, so "restored" can't pass by luck.
            foreach (var r in t.Registry) _reg.Set(r.Path, r.Name, r.Type switch { "DWord" => new(RegistryValueKind.DWord, "77"), "Binary" => new(RegistryValueKind.Binary, "ABCD"), _ => new(RegistryValueKind.String, "odd") });
            foreach (var s in t.Services) _svc.SetStart(s.Name, 2);
            await _engine.Set(t, true);
            Assert.True(_engine.IsOn(t), t.Id + " isn't on");
            Assert.Contains(t, _engine.Changed());
            await _engine.Restore(t);
            foreach (var r in t.Registry) Assert.Contains(_reg.Get(r.Path, r.Name)!.Data, new[] { "77", "ABCD", "odd" });
            foreach (var s in t.Services) Assert.Equal(2, _svc.Start(s.Name));
        }
        Assert.Empty(_engine.Changed());
        Assert.Empty(_reg.Names(@"HKLM:\SOFTWARE\Duskbar\Undo"));
    }

    [Fact]
    public async Task Preferences_switch_both_ways()
    {
        foreach (var t in Catalog.Tweaks.Where(t => t.IsPreference))
        {
            await _engine.Set(t, true); Assert.True(_engine.IsOn(t), t.Id);
            await _engine.Set(t, false); Assert.False(_engine.IsOn(t), t.Id);
        }
    }

    [Fact]
    public async Task Hibernation_runs_its_commands()
    {
        var t = Catalog.Tweak("WPFTweaksHiber");
        await _engine.Set(t, true);
        await _engine.Set(t, false);
        Assert.Equal(["powercfg.exe /hibernate off", "powercfg.exe /hibernate on"], _ran);
    }

    [Theory]
    [InlineData("DWord", "4294967295")]
    [InlineData("QWord", "18446744073709551615")]
    [InlineData("Binary", "9012038010000000")]
    [InlineData("String", "")]
    [InlineData("MultiString", "a\nb")]
    public void Values_survive_a_real_registry(string type, string data)
    {
        const string path = @"HKCU:\Software\Duskbar.Tests";
        var real = new WindowsRegistry();
        real.Set(path, type, RegValue.Of(type, data));
        try { Assert.Equal(RegValue.Of(type, data), real.Get(path, type)); }
        finally { real.Delete(path, type); real.DeleteEmptyKey(path); }
        Assert.Null(real.Get(path, type));
    }

    [Fact]
    public void Undo_moves_along_when_the_program_is_renamed()
    {
        const string old = @"Software\Duskbar.Tests.Old", fresh = @"Software\Duskbar.Tests.New"; var user = Microsoft.Win32.Registry.CurrentUser;
        try
        {
            using (var k = user.CreateSubKey(old + @"\Undo")) { k.SetValue("a", "%PATH% x", Microsoft.Win32.RegistryValueKind.ExpandString); k.SetValue("b", 5); k.SetValue("both", "old"); }
            using (var k = user.CreateSubKey(fresh + @"\Undo")) k.SetValue("both", "new");
            Assert.True(Renamed.Move(user, old, fresh));
            Assert.Null(user.OpenSubKey(old));
            using (var k = user.OpenSubKey(fresh + @"\Undo"))
            {
                Assert.Equal("%PATH% x", k.GetValue("a", null, Microsoft.Win32.RegistryValueOptions.DoNotExpandEnvironmentNames)); Assert.Equal(Microsoft.Win32.RegistryValueKind.ExpandString, k.GetValueKind("a"));
                Assert.Equal(5, k.GetValue("b")); Assert.Equal("new", k.GetValue("both"));
            }
            Assert.False(Renamed.Move(user, old, fresh));
        }
        finally { user.DeleteSubKeyTree(old, false); user.DeleteSubKeyTree(fresh, false); }
    }
}

using System.Security.Cryptography;
using System.Text;
using Duskbar.Notch;

/// <summary>What stands between a stranger and everyone's PC.</summary>
public class UpdateTests
{
    private static readonly RSACng Mine = new(3072);
    private static readonly string Public = Mine.ToXmlString(false);
    private static readonly string A = new('a', 64);
    private static string List(string version = "2.0.0", string app = "Duskbar", string one = "Duskbar.exe", string two = "DuskbarCleaner.exe", string? hash = null, string size = "5") => $"{{\"app\":\"{app}\",\"version\":\"{version}\",\"files\":[{{\"name\":\"{one}\",\"sha256\":\"{hash ?? A}\",\"size\":{size}}},{{\"name\":\"{two}\",\"sha256\":\"{A}\",\"size\":5}}]}}";
    private static string Sign(string list, RSA? by = null) => Convert.ToBase64String((by ?? Mine).SignData(Encoding.UTF8.GetBytes(list), HashAlgorithmName.SHA256, RSASignaturePadding.Pss));
    private static Release? Check(string list, string? sign = null, string? now = null) => Update.Check(Encoding.UTF8.GetBytes(list), sign ?? Sign(list), new(now ?? "1.0.0"), Public);

    [Fact] public void A_signed_newer_version_counts() { var r = Check(List())!; Assert.Equal((new Version(2, 0, 0), 2), (r.Version, r.Files.Count)); }

    [Fact]
    public void Anything_changed_or_signed_by_another_does_not()
    {
        var list = List(); var sign = Sign(list); using var thief = new RSACng(3072);
        Assert.Null(Check(list.Replace("2.0.0", "2.0.1"), sign)); Assert.Null(Check(list, Sign(list, thief))); Assert.Null(Check(list, "")); Assert.Null(Check(list, "not base64!")); Assert.Null(Check(list, Convert.ToBase64String(new byte[384])));
        Assert.Null(Check(list, Convert.ToBase64String(Mine.SignData(Encoding.UTF8.GetBytes(list), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))));
    }

    [Theory] [InlineData("1.0.0")] [InlineData("0.9.9")] [InlineData("2")] [InlineData("2.0")] [InlineData("x")] [InlineData("")]
    public void An_old_or_odd_version_does_not(string v) => Assert.Null(Check(List(v)));

    [Fact]
    public void Only_our_two_files_can_be_written()
    {
        Assert.Null(Check(List(one: @"..\\evil.exe"))); Assert.Null(Check(List(two: "Duskbar.exe"))); Assert.Null(Check(List(one: "duskbar.EXE"))); Assert.Null(Check(List(app: "Other"))); Assert.Null(Check(List(hash: "abc")));
        Assert.Null(Check(List(size: "0"))); Assert.Null(Check(List(size: "90000000"))); Assert.Null(Check("[]")); Assert.Null(Check("{")); Assert.Null(Check("{\"app\":\"Duskbar\",\"version\":\"2.0.0\"}"));
    }

    [Theory]
    [InlineData("https://github.com/a/b", true)] [InlineData("https://release-assets.githubusercontent.com/x", true)] [InlineData("http://github.com/a", false)] [InlineData("https://github.com.evil.net/a", false)]
    [InlineData("https://evilgithubusercontent.com/x", false)] [InlineData("https://github.com:8443/a", false)] [InlineData("file:///c:/x", false)] [InlineData("https://github.com@evil.net/", false)]
    public void Only_GitHub_is_asked(string address, bool ok) => Assert.Equal(ok, Update.IsGitHub(new(address)));

    [Fact]
    public void The_key_in_the_app_is_strong_and_public_only()
    {
        using var rsa = new RSACng(); rsa.FromXmlString(Update.Signer); Assert.Equal(3072, rsa.KeySize); Assert.DoesNotContain("<D>", Update.Signer); Assert.DoesNotContain("<P>", Update.Signer);
        Assert.Null(Update.Check(Encoding.UTF8.GetBytes(List()), Sign(List()), new(1, 0, 0))); // the test's key means nothing to the real app
    }

    private static string Folder() { var d = Path.Combine(Path.GetTempPath(), "Duskbar update " + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(d); return d; }
    private static Release Put(string d, string text) => new(new(2, 0, 0), [.. Update.Programs.Select(p => { var b = Encoding.ASCII.GetBytes(text + p); File.WriteAllBytes(Path.Combine(d, p + ".new"), b); return (p, Update.Hash(b), (long)b.Length); })]);
    private static string Read(string d, int i) => File.ReadAllText(Path.Combine(d, Update.Programs[i]));

    [Fact]
    public void Swaps_a_program_that_is_running_and_can_go_back()
    {
        var d = Folder(); foreach (var p in Update.Programs) File.WriteAllText(Path.Combine(d, p), "old");
        // A running program is held open just like this: it can be renamed, not written to.
        using (File.Open(Path.Combine(d, Update.Programs[0]), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
        {
            Assert.True(Update.Swap(d, Put(d, "new "))); Assert.Equal("new Duskbar.exe", Read(d, 0)); Assert.Equal("new DuskbarCleaner.exe", Read(d, 1));
            Update.Back(Update.Programs.Select(p => Path.Combine(d, p))); Assert.Equal(("old", "old"), (Read(d, 0), Read(d, 1)));
        }
        Directory.Delete(d, true);
    }

    [Fact]
    public void A_file_changed_after_the_download_is_refused()
    {
        var d = Folder(); foreach (var p in Update.Programs) File.WriteAllText(Path.Combine(d, p), "old"); var r = Put(d, "new "); File.AppendAllText(Path.Combine(d, Update.Programs[1] + ".new"), "x");
        Assert.False(Update.Swap(d, r)); Assert.Equal(("old", "old"), (Read(d, 0), Read(d, 1))); Directory.Delete(d, true);
    }

    [Fact]
    public void A_swap_that_fails_halfway_puts_everything_back()
    {
        var d = Folder(); foreach (var p in Update.Programs) File.WriteAllText(Path.Combine(d, p), "old"); var r = Put(d, "new ");
        using (File.Open(Path.Combine(d, Update.Programs[1]), FileMode.Open, FileAccess.Read, FileShare.Read)) Assert.False(Update.Swap(d, r)); // someone holds the second file fast
        Assert.Equal(("old", "old"), (Read(d, 0), Read(d, 1))); Directory.Delete(d, true);
    }
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace Duskbar.Core;

public sealed record AppInfo(string Id, string Name, string Note, string Category, string Winget, string Link, bool Free, bool Popular);
public sealed record StoreApp(string Id, string Name, string Note, string? StoreId, bool Junk);
/// <param name="Value">What the tweak writes. Null means "delete the value".</param>
/// <param name="Undo">Windows' own default, used only when Duskbar didn't record what was there before.</param>
/// <param name="On">For preferences: whether a missing value counts as on.</param>
public sealed record RegEdit(string Path, string Name, string Type, string? Value, string? Undo, bool On);
public sealed record ServiceEdit(string Name, int Start, int Undo);

public sealed record Tweak(string Id, string Group, string Name, string? Note, IReadOnlyList<RegEdit> Registry, IReadOnlyList<ServiceEdit> Services,
    string? Apply, string? UndoScript, string? After, string? Action, string? Warn)
{
    public bool IsPreference => Group == "preference";
    /// <summary>Has a button instead of a switch, and can't be undone from inside Duskbar.</summary>
    public bool IsAction => Action is not null;
}

/// <summary>The built-in lists. Each is read the first time something asks for it.</summary>
public static class Catalog
{
    private static readonly Lazy<IReadOnlyList<Tweak>> LazyTweaks = new(() => [.. Load("tweaks.json").Select(ToTweak)]);
    private static readonly Lazy<IReadOnlyList<AppInfo>> LazyApps = new(() => [.. Load("apps.json").Select(m =>
        new AppInfo(m.Str("id")!, m.Str("name")!, m.Str("note") ?? "", m.Str("category")!, m.Str("winget")!, m.Str("link") ?? "", m.Flag("free"), m.Flag("popular")))]);
    private static readonly Lazy<IReadOnlyList<StoreApp>> LazyStore = new(() => [.. Load("appx.json").Select(m =>
        new StoreApp(m.Str("id")!, m.Str("name")!, m.Str("note") ?? "", m.Str("store"), m.Flag("junk")))]);

    public static IReadOnlyList<Tweak> Tweaks => LazyTweaks.Value;
    public static IReadOnlyList<AppInfo> Apps => LazyApps.Value;
    public static IReadOnlyList<StoreApp> StoreApps => LazyStore.Value;
    public static Tweak Tweak(string id) => Tweaks.First(t => t.Id == id);

    private static IEnumerable<Dictionary<string, object?>> Load(string name) => ((List<object?>)Json.Parse(Text(name))!).Cast<Dictionary<string, object?>>();

    public static string Text(string name) { using var r = new StreamReader(Open(name)); return r.ReadToEnd(); }
    public static Stream Open(string name) => typeof(Catalog).Assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name);

    private static Tweak ToTweak(Dictionary<string, object?> m) => new(m.Str("id")!, m.Str("group")!, m.Str("name")!, m.Str("note"),
        [.. m.Maps("reg").Select(r => new RegEdit(r.Str("path")!, r.Str("name")!, r.Str("type")!, r.Str("value"), r.Str("undo"), r.Flag("on")))],
        [.. m.Maps("svc").Select(s => new ServiceEdit(s.Str("name")!, Start(s.Str("start")), Start(s.Str("undo"))))],
        m.Str("apply"), m.Str("undo"), m.Str("after"), m.Str("action"), m.Str("warn"));

    private static int Start(string? name) => name switch { "Automatic" => 2, "Manual" => 3, "Disabled" => 4, _ => throw new FormatException($"Unknown start type {name}") };
}

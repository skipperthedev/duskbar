// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace Duskbar.Core;

/// <summary>A saved set of choices. WinUtil's files list the same names in other places, so every name that's recognized counts.</summary>
public sealed record Choices(IReadOnlyList<Tweak> On, IReadOnlyList<Tweak> Off, IReadOnlyList<string> Apps)
{
    public static Choices Read(string json)
    {
        var root = Json.Parse(json);
        var off = root is Dictionary<string, object?> m && (m.ContainsKey("duskbar") || m.ContainsKey("windock") || m.ContainsKey("defog")) && m.TryGetValue("off", out var o) ? new HashSet<string>(Strings(o)) : [];
        var names = new HashSet<string>(Strings(root), StringComparer.OrdinalIgnoreCase);
        // Removals never come from a file. Those need a person.
        var tweaks = Catalog.Tweaks.Where(t => !t.IsAction && names.Contains(t.Id)).ToList();
        return new([.. tweaks.Where(t => !off.Contains(t.Id))], [.. tweaks.Where(t => off.Contains(t.Id))],
            [.. Catalog.Apps.Where(a => names.Contains(a.Id) || names.Contains("WPFInstall" + a.Id)).Select(a => a.Id)]);
    }

    private static IEnumerable<string> Strings(object? value) => value switch
    {
        string s => [s],
        List<object?> l => l.SelectMany(Strings),
        Dictionary<string, object?> d => d.Values.SelectMany(Strings),
        _ => [],
    };
}

// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using Microsoft.Win32;

namespace Duskbar.Core;

[Flags] public enum Needs { Nothing = 0, Explorer = 1, SignOut = 2, Restart = 4 }

/// <summary>
/// Turns tweaks on and off. Before the first change to a value, what was there is written down under
/// HKLM\SOFTWARE\Duskbar\Undo, where only administrators can write, so nobody else can plant a value for Duskbar to "restore".
/// Two tweaks can share a value. The record lists every tweak that uses it, and the original comes back with the last one.
/// </summary>
public sealed class TweakEngine(IRegistry registry, IServices services, Func<string, CancellationToken, Task> runScript, bool live = false)
{
    private const string Store = @"HKLM:\SOFTWARE\Duskbar\Undo";
    private const string TweakMark = "tweak|";

    public Needs Pending { get; private set; }
    public void ClearPending(Needs done) => Pending &= ~done;

    // ---- State

    public bool IsOn(Tweak t)
    {
        if (t.IsAction) return false;
        if (t.Registry.Count == 0 && t.Services.Count == 0) return registry.Get(Store, TweakMark + t.Id) is not null;
        foreach (var r in t.Registry)
        {
            var now = registry.Get(r.Path, r.Name);
            if (now is null) { if (t.IsPreference ? !r.On : Resolve(r.Value) is not null) return false; }
            else if (!Same(now, Resolve(r.Value))) return false;
        }
        // A service that's stricter than asked, or missing, is fine.
        return t.Services.All(s => services.Start(s.Name) is not { } start || start >= s.Start);
    }

    /// <summary>Everything Duskbar has changed and can put back.</summary>
    public IReadOnlyList<Tweak> Changed()
    {
        var marks = registry.Names(Store).Where(n => n.StartsWith(TweakMark, StringComparison.Ordinal)).Select(n => n.Substring(TweakMark.Length)).ToList();
        return [.. Catalog.Tweaks.Where(t => marks.Contains(t.Id))];
    }

    // ---- Changes

    public async Task Set(Tweak t, bool on, CancellationToken cancel = default)
    {
        if (t.IsAction) { await runScript(t.Apply!, cancel); return; }
        if (t.IsPreference || on)
        {
            // Marked first: if something fails halfway, "Undo everything" still knows about it.
            registry.Set(Store, TweakMark + t.Id, new(RegistryValueKind.String, DateTime.UtcNow.ToString("s")));
            foreach (var r in t.Registry) Write(t.Id, r, Resolve(on ? r.Value : r.Undo));
            foreach (var s in t.Services) Limit(t.Id, s);
            if (on && t.Apply is not null) await runScript(t.Apply, cancel);
        }
        else await Restore(t, cancel);
        After(t);
    }

    /// <summary>Puts a tweak or preference back to how it was before Duskbar touched it.</summary>
    public async Task Restore(Tweak t, CancellationToken cancel = default)
    {
        foreach (var r in t.Registry) RestoreValue(t.Id, r);
        foreach (var s in t.Services) RestoreService(t.Id, s);
        if (t.UndoScript is not null) await runScript(t.UndoScript, cancel);
        registry.Delete(Store, TweakMark + t.Id);
        After(t);
    }

    private void After(Tweak t)
    {
        Pending |= t.After switch { "explorer" => Needs.Explorer, "signout" => Needs.SignOut, "restart" => Needs.Restart, _ => Needs.Nothing };
        if (!live) return; // practice mode and tests must not touch the running session
        if (t.After == "theme") Pc.Announce("ImmersiveColorSet");
        if (t.After == "mouse") Pc.SetMouseAcceleration(IsOn(t));
    }

    private static string? Resolve(string? value) => value == "@memoryKB" ? Pc.InstalledMemoryKB.ToString() : value;

    private static bool Same(RegValue? now, string? wanted) => now is null ? wanted is null : wanted is not null && string.Equals(now.Data, wanted, StringComparison.OrdinalIgnoreCase);

    // ---- Registry values

    private void Write(string id, RegEdit r, string? value)
    {
        var key = "reg|" + r.Path + "|" + r.Name;
        var note = ReadNote(key);
        if (note is null)
        {
            var before = registry.Get(r.Path, r.Name);
            note = new Note { Kind = before?.Kind.ToString(), Data = before?.Data, Created = registry.KeyExists(r.Path) ? null : FirstMissing(r.Path) };
        }
        note.Users.RemoveAll(u => u.Key == id);
        note.Users.Add(new(id, value));
        note.Last = value;
        SaveNote(key, note);
        Put(r, value);
    }

    private void Put(RegEdit r, string? value)
    {
        if (value is null) { registry.Delete(r.Path, r.Name); return; }
        // Windows keeps a few numbers as text. Keep whatever kind is there already.
        var kind = registry.Get(r.Path, r.Name)?.Kind.ToString();
        registry.Set(r.Path, r.Name, RegValue.Of(kind == "String" && r.Type == "DWord" ? kind : r.Type, value));
    }

    private void RestoreValue(string id, RegEdit r)
    {
        var key = "reg|" + r.Path + "|" + r.Name;
        var now = registry.Get(r.Path, r.Name);
        if (ReadNote(key) is not { } note)
        {
            // Turned on by something else, such as WinUtil. Windows' default is the best there is.
            if (!Same(now, Resolve(r.Value))) return;
            Put(r, r.Undo);
            if (r.Undo is null && r.Name.Length == 0) { registry.DeleteEmptyKey(r.Path); registry.DeleteEmptyKey(Parent(r.Path)); }
            return;
        }
        note.Users.RemoveAll(u => u.Key == id);
        var untouched = Same(now, note.Last); // false when someone changed it after Duskbar did: then it's theirs, leave it
        if (note.Users.Count > 0)
        {
            if (untouched) { note.Last = note.Users[note.Users.Count - 1].Value; Put(r, note.Last); }
            SaveNote(key, note);
            return;
        }
        if (untouched)
        {
            if (note.Kind is null) registry.Delete(r.Path, r.Name);
            else registry.Set(r.Path, r.Name, RegValue.Of(note.Kind, note.Data!));
            if (note.Created is not null)
                for (var p = r.Path; p.Length >= note.Created.Length; p = Parent(p)) registry.DeleteEmptyKey(p);
        }
        registry.Delete(Store, key);
    }

    private string FirstMissing(string path)
    {
        while (Parent(path) is var up && up.IndexOf('\\') > 0 && !registry.KeyExists(up)) path = up;
        return path;
    }

    private static string Parent(string path) => path.Substring(0, Math.Max(0, path.LastIndexOf('\\')));

    // ---- Services

    private void Limit(string id, ServiceEdit s)
    {
        if (services.Start(s.Name) is not { } now || now >= s.Start) return; // missing, or already at least this strict
        var key = "svc|" + s.Name.ToLowerInvariant();
        var note = ReadNote(key) ?? new Note { Kind = services.IsRunning(s.Name) ? "running" : "stopped", Data = now.ToString() };
        note.Users.RemoveAll(u => u.Key == id);
        note.Users.Add(new(id, s.Start.ToString()));
        note.Last = s.Start.ToString();
        SaveNote(key, note);
        services.SetStart(s.Name, s.Start);
        if (s.Start == 4) services.Run(s.Name, false);
    }

    private void RestoreService(string id, ServiceEdit s)
    {
        if (services.Start(s.Name) is not { } now) return;
        var key = "svc|" + s.Name.ToLowerInvariant();
        if (ReadNote(key) is not { } note) { if (now == s.Start) services.SetStart(s.Name, s.Undo); return; }
        note.Users.RemoveAll(u => u.Key == id);
        var untouched = now.ToString() == note.Last;
        if (note.Users.Count > 0)
        {
            if (untouched) { note.Last = note.Users.Max(u => u.Value); services.SetStart(s.Name, int.Parse(note.Last!)); }
            SaveNote(key, note);
            return;
        }
        if (untouched)
        {
            services.SetStart(s.Name, int.Parse(note.Data!));
            if (note.Kind == "running") services.Run(s.Name, true);
        }
        registry.Delete(Store, key);
    }

    // ---- The record

    private sealed class Note
    {
        public string? Kind, Data, Created, Last;
        public List<KeyValuePair<string, string?>> Users = [];
    }

    private Note? ReadNote(string key)
    {
        if (registry.Get(Store, key) is not { } saved || Json.Parse(saved.Data) is not Dictionary<string, object?> m) return null;
        return new Note
        {
            Kind = m.Str("kind"), Data = m.Str("data"), Created = m.Str("created"), Last = m.Str("last"),
            Users = [.. m.Maps("users").Select(u => new KeyValuePair<string, string?>(u.Str("id")!, u.Str("value")))],
        };
    }

    private void SaveNote(string key, Note n) => registry.Set(Store, key, new(RegistryValueKind.String, Json.Write(new Dictionary<string, object?>
    {
        ["kind"] = n.Kind, ["data"] = n.Data, ["created"] = n.Created, ["last"] = n.Last,
        ["users"] = n.Users.Select(u => new Dictionary<string, object?> { ["id"] = u.Key, ["value"] = u.Value }).ToList(),
    })));
}

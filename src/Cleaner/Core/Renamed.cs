// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
using Microsoft.Win32;

namespace Duskbar.Core;

/// <summary>This program had two earlier names, Defog and WinDock. What it needs for Undo moves along to the new name.</summary>
public static class Renamed
{
    public static void MoveAll(RegistryKey root) { foreach (var old in new[] { "WinDock", "Defog" }) Move(root, @"SOFTWARE\" + old, @"SOFTWARE\Duskbar"); }

    /// <summary>Copies everything first, checks it, and only then removes the old key. Values already under the new name win.</summary>
    public static bool Move(RegistryKey root, string from, string to)
    {
        using (var old = root.OpenSubKey(from))
        {
            if (old is null) return false;
            using var fresh = root.CreateSubKey(to);
            if (fresh is null || !Copy(old, fresh)) return false;
        }
        root.DeleteSubKeyTree(from, false);
        return true;
    }

    private static bool Copy(RegistryKey from, RegistryKey to)
    {
        var there = new HashSet<string>(to.GetValueNames(), StringComparer.OrdinalIgnoreCase);
        foreach (var name in from.GetValueNames())
            if (!there.Contains(name)) to.SetValue(name, from.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames), from.GetValueKind(name));
        if (from.GetValueNames().Except(to.GetValueNames(), StringComparer.OrdinalIgnoreCase).Any()) return false;
        foreach (var name in from.GetSubKeyNames())
        {
            using var a = from.OpenSubKey(name); using var b = to.CreateSubKey(name);
            if (a is null || b is null || !Copy(a, b)) return false;
        }
        return true;
    }
}

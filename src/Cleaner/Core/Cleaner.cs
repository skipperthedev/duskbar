// Duskbar. Copyright (c) 2026 Tristan Liebenberg. Free to use, change and share, not to sell. See LICENSE.md.
namespace Duskbar.Core;

/// <summary>Empties the two temporary folders. Anything changed in the last day may still be in use and stays.</summary>
public static class Cleaner
{
    public static IReadOnlyList<string> Folders => [.. new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") }
        .Select(p => p.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase)];

    public static long Measure(IEnumerable<string> folders, CancellationToken cancel = default) => folders.Sum(f => Walk(f, false, DateTime.UtcNow.AddDays(-1), cancel).Bytes);
    public static long Clean(IEnumerable<string> folders, CancellationToken cancel = default) => folders.Sum(f => Walk(f, true, DateTime.UtcNow.AddDays(-1), cancel).Bytes);

    private static (long Bytes, bool Empty) Walk(string folder, bool delete, DateTime before, CancellationToken cancel)
    {
        long bytes = 0;
        var empty = true;
        FileSystemInfo[] items;
        try { items = new DirectoryInfo(folder).GetFileSystemInfos(); }
        catch (Exception e) when (Expected(e)) { return (0, false); }
        foreach (var item in items)
        {
            cancel.ThrowIfCancellationRequested();
            try
            {
                // Never follow a link: it could lead out of the temporary folder.
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0) { empty = false; continue; }
                if (item is DirectoryInfo)
                {
                    var (size, gone) = Walk(item.FullName, delete, before, cancel);
                    bytes += size;
                    if (delete && gone && item.CreationTimeUtc < before) Directory.Delete(item.FullName); else empty = false;
                }
                else if (item.LastWriteTimeUtc < before && item.CreationTimeUtc < before)
                {
                    var size = ((FileInfo)item).Length;
                    if (delete) item.Delete();
                    bytes += size;
                }
                else empty = false;
            }
            catch (Exception e) when (Expected(e)) { empty = false; }
        }
        return (bytes, empty);
    }

    private static bool Expected(Exception e) => e is IOException or UnauthorizedAccessException or System.Security.SecurityException;
}

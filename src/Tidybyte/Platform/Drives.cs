using System.IO;

namespace Tidybyte.Platform;

public sealed record DriveSnapshot(
    string Letter,
    string Label,
    DriveType DriveType,
    long TotalBytes,
    long FreeBytes,
    bool IsRemovable,
    bool IsNetwork);

public static class Drives
{
    public static IReadOnlyList<DriveSnapshot> FixedAndRemovable(bool includeRemovable = true)
    {
        var list = new List<DriveSnapshot>();
        foreach (var d in DriveInfo.GetDrives())
        {
            if (!d.IsReady) continue;
            if (d.DriveType == DriveType.Network) continue;
            if (!includeRemovable && d.DriveType == DriveType.Removable) continue;
            if (d.DriveType != DriveType.Fixed && d.DriveType != DriveType.Removable) continue;
            list.Add(new DriveSnapshot(
                Letter: d.Name.TrimEnd('\\'),
                Label: string.IsNullOrEmpty(d.VolumeLabel) ? d.Name : d.VolumeLabel,
                DriveType: d.DriveType,
                TotalBytes: d.TotalSize,
                FreeBytes: d.AvailableFreeSpace,
                IsRemovable: d.DriveType == DriveType.Removable,
                IsNetwork: false));
        }
        return list;
    }

    public static IReadOnlyList<DriveSnapshot> Fixed() => FixedAndRemovable(includeRemovable: false);

    public static string? DriveLetterOf(string path)
    {
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root)) return null;
        return root.TrimEnd('\\', '/');
    }

    // Drive type never changes during a run; asking Windows per file is expensive.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> NetworkRoots =
        new(StringComparer.OrdinalIgnoreCase);

    public static bool IsMappedOrNetwork(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root)) return false;
            if (root.StartsWith(@"\\")) return true;
            return NetworkRoots.GetOrAdd(root, r =>
            {
                try { return new DriveInfo(r).DriveType == DriveType.Network; }
                catch { return false; }
            });
        }
        catch { return false; }
    }

    public static bool IsRemovable(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root)) return false;
            var di = new DriveInfo(root);
            return di.DriveType == DriveType.Removable;
        }
        catch { return false; }
    }
}

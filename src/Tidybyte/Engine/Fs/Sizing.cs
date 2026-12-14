namespace Tidybyte.Engine.Fs;

public static class Sizing
{
    public sealed record FolderMeasure(long Bytes, DateTime MaxLastWrite, int FileCount);

    private static readonly EnumerationOptions Deep = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint, // never follow junctions / symlinks
        ReturnSpecialDirectories = false,
    };

    /// <summary>
    /// Total size, file count and newest write time under <paramref name="folder"/>.
    /// Reads sizes straight from directory entries: no FileInfo per file.
    /// </summary>
    public static FolderMeasure MeasureFolder(string folder, CancellationToken ct = default)
    {
        long bytes = 0;
        long maxTicks = 0;
        int count = 0;
        try
        {
            var e = new System.IO.Enumeration.FileSystemEnumerable<(long Len, long Ticks)>(folder,
                (ref System.IO.Enumeration.FileSystemEntry x) => (x.Length, x.LastWriteTimeUtc.UtcTicks), Deep)
            {
                ShouldIncludePredicate = (ref System.IO.Enumeration.FileSystemEntry x) => !x.IsDirectory,
            };
            foreach (var (len, ticks) in e)
            {
                if ((count & 1023) == 0) ct.ThrowIfCancellationRequested();
                bytes += len;
                count++;
                if (ticks > maxTicks) maxTicks = ticks;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        var max = maxTicks == 0 ? DateTime.MinValue : new DateTime(maxTicks, DateTimeKind.Utc);
        return new FolderMeasure(bytes, max, count);
    }

    public static string Humanize(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int u = 0;
        while (v >= 1024 && u < units.Length - 1) { v /= 1024; u++; }
        return v >= 100 ? $"{v:0} {units[u]}" : v >= 10 ? $"{v:0.0} {units[u]}" : $"{v:0.00} {units[u]}";
    }
}

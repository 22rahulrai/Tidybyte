using Tidybyte.Engine.Fs;

namespace Tidybyte.Engine.Space;

public sealed record SpaceNode(
    string Name,
    string FullPath,
    long Bytes,
    int FileCount,
    bool ReadOnlyForCleaner)
{
    public IReadOnlyList<SpaceNode>? Children { get; init; }
}

public static class FolderTree
{
    public static SpaceNode ExpandOne(string folder, CancellationToken ct = default)
    {
        var children = new List<SpaceNode>();
        long total = 0;
        int files = 0;

        foreach (var d in Enumerate.SafeEnumerateDirs(folder))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var di = new DirectoryInfo(d);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                var m = Sizing.MeasureFolder(d, ct);
                total += m.Bytes;
                files += m.FileCount;
                var ro = !Fs.SafePath.IsAllowed(d);
                children.Add(new SpaceNode(di.Name, d, m.Bytes, m.FileCount, ro));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        foreach (var f in Enumerate.SafeEnumerateFiles(folder))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var fi = new FileInfo(f);
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                total += fi.Length;
                files++;
            }
            catch (IOException) { }
        }

        children.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
        var rootInfo = new DirectoryInfo(folder);
        return new SpaceNode(rootInfo.Name, folder, total, files, !Fs.SafePath.IsAllowed(folder))
        {
            Children = children
        };
    }
}

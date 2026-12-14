using Microsoft.Extensions.FileSystemGlobbing.Abstractions;

namespace Tidybyte.Engine.Rules;

/// Wraps DirectoryInfoWrapper so junctions/reparse points and ACL-denied
/// directories are silently skipped instead of throwing out of the globber.
internal sealed class SafeDirInfo : DirectoryInfoBase
{
    private readonly DirectoryInfo _dir;
    public SafeDirInfo(DirectoryInfo dir) { _dir = dir; }

    public override string Name => _dir.Name;
    public override string FullName => _dir.FullName;
    public override DirectoryInfoBase? ParentDirectory =>
        _dir.Parent is null ? null : new SafeDirInfo(_dir.Parent);

    public override IEnumerable<FileSystemInfoBase> EnumerateFileSystemInfos()
    {
        IEnumerable<FileSystemInfo> items;
        try { items = _dir.EnumerateFileSystemInfos(); }
        catch (UnauthorizedAccessException) { yield break; }
        catch (DirectoryNotFoundException) { yield break; }
        catch (IOException) { yield break; }

        using var e = items.GetEnumerator();
        while (true)
        {
            bool moved;
            FileSystemInfo? cur;
            try
            {
                moved = e.MoveNext();
                cur = moved ? e.Current : null;
            }
            catch (UnauthorizedAccessException) { continue; }
            catch (IOException) { continue; }
            if (!moved || cur is null) yield break;

            FileAttributes attrs;
            try { attrs = cur.Attributes; }
            catch { continue; }
            if ((attrs & FileAttributes.ReparsePoint) != 0) continue;
            if ((attrs & FileAttributes.System) != 0 && (attrs & FileAttributes.Directory) != 0) continue;

            if (cur is DirectoryInfo di) yield return new SafeDirInfo(di);
            else if (cur is FileInfo fi) yield return new FileInfoWrapper(fi);
        }
    }

    public override DirectoryInfoBase GetDirectory(string name)
        => new SafeDirInfo(new DirectoryInfo(Path.Combine(_dir.FullName, name)));

    public override FileInfoBase GetFile(string name)
        => new FileInfoWrapper(new FileInfo(Path.Combine(_dir.FullName, name)));
}

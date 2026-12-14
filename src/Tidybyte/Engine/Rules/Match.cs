using Tidybyte.Platform;
using Microsoft.Extensions.FileSystemGlobbing;

namespace Tidybyte.Engine.Rules;

public static class Match
{
    public sealed record ResolvedPath(string Base, string Glob, string? DriveLetter);

    public static IEnumerable<ResolvedPath> Resolve(PathSpec spec, IReadOnlyList<DriveSnapshot> drives)
    {
        var baseStr = spec.Base ?? "";
        if (baseStr.StartsWith("env:", StringComparison.OrdinalIgnoreCase))
        {
            var name = baseStr[4..];
            var root = Env.ResolveEnv(name);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) yield break;
            yield return new ResolvedPath(root, spec.Glob, Drives.DriveLetterOf(root));
            yield break;
        }
        if (baseStr.StartsWith("user:", StringComparison.OrdinalIgnoreCase))
        {
            var name = baseStr[5..];
            var root = Env.ResolveUser(name);
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) yield break;
            yield return new ResolvedPath(root, spec.Glob, Drives.DriveLetterOf(root));
            yield break;
        }
        if (baseStr.StartsWith("drive:", StringComparison.OrdinalIgnoreCase))
        {
            var sub = baseStr[6..].TrimStart('/', '\\');
            foreach (var d in drives)
            {
                var root = Path.Combine(d.Letter + "\\", sub);
                if (!Directory.Exists(root)) continue;
                yield return new ResolvedPath(root, spec.Glob, d.Letter);
            }
            yield break;
        }
        if (Directory.Exists(baseStr))
            yield return new ResolvedPath(baseStr, spec.Glob, Drives.DriveLetterOf(baseStr));
    }

    public static IEnumerable<string> GlobFiles(string root, string glob)
    {
        if (string.IsNullOrWhiteSpace(glob)) yield break;
        var m = new Matcher(StringComparison.OrdinalIgnoreCase);
        m.AddInclude(glob);
        Microsoft.Extensions.FileSystemGlobbing.PatternMatchingResult result;
        try
        {
            result = m.Execute(new SafeDirInfo(new DirectoryInfo(root)));
        }
        catch (UnauthorizedAccessException) { yield break; }
        catch (DirectoryNotFoundException) { yield break; }
        catch (IOException) { yield break; }
        if (!result.HasMatches) yield break;
        foreach (var f in result.Files)
            yield return Path.GetFullPath(Path.Combine(root, f.Path));
    }

    /// <summary>
    /// Folders a whole-folder rule targets. "Windows.old/**/*" means the folder Windows.old itself;
    /// "Steam/*/cache/**/*" means each matching cache folder. Each folder is returned once, never
    /// its subfolders (those are measured as part of it).
    /// </summary>
    public static IEnumerable<string> GlobFolders(string root, string glob)
    {
        if (string.IsNullOrWhiteSpace(glob)) yield break;
        var folderGlob = glob.Replace(Path.DirectorySeparatorChar, '/');
        if (folderGlob.EndsWith("/**/*")) folderGlob = folderGlob[..^5];
        else if (folderGlob.EndsWith("/**")) folderGlob = folderGlob[..^3];
        folderGlob = folderGlob.TrimEnd('/');
        if (folderGlob.Length == 0) yield break;

        // Plain path: no need to walk anything.
        if (folderGlob.IndexOfAny(new[] { '*', '?' }) < 0)
        {
            var dir = Path.Combine(root, folderGlob.Replace('/', Path.DirectorySeparatorChar));
            if (Directory.Exists(dir)) yield return Path.GetFullPath(dir);
            yield break;
        }

        // Wildcards: cut every matching file back to the folder pattern's depth.
        var depth = folderGlob.Split('/').Length;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in GlobFiles(root, glob))
        {
            var rel = Path.GetRelativePath(root, f).Split(Path.DirectorySeparatorChar);
            if (rel.Length <= depth) continue;
            var dir = Path.Combine(new[] { root }.Concat(rel.Take(depth)).ToArray());
            if (seen.Add(dir)) yield return dir;
        }
    }
}

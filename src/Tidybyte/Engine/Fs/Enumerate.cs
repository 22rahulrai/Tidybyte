using System.IO;

namespace Tidybyte.Engine.Fs;

public static class Enumerate
{
    public static readonly EnumerationOptions DefaultOptions = new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        RecurseSubdirectories = false,
        ReturnSpecialDirectories = false,
    };

    public static EnumerationOptions Recursive(int? maxDepth = null) => new()
    {
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System,
        RecurseSubdirectories = true,
        ReturnSpecialDirectories = false,
        MaxRecursionDepth = maxDepth ?? int.MaxValue,
    };

    public static IEnumerable<string> SafeEnumerateFiles(string root, string pattern = "*",
        EnumerationOptions? opts = null)
    {
        if (!Directory.Exists(root)) yield break;
        IEnumerable<string> src;
        try { src = Directory.EnumerateFiles(root, pattern, opts ?? DefaultOptions); }
        catch (DirectoryNotFoundException) { yield break; }
        catch (UnauthorizedAccessException) { yield break; }
        foreach (var f in src) yield return f;
    }

    public static IEnumerable<string> SafeEnumerateDirs(string root, string pattern = "*",
        EnumerationOptions? opts = null)
    {
        if (!Directory.Exists(root)) yield break;
        IEnumerable<string> src;
        try { src = Directory.EnumerateDirectories(root, pattern, opts ?? DefaultOptions); }
        catch (DirectoryNotFoundException) { yield break; }
        catch (UnauthorizedAccessException) { yield break; }
        foreach (var d in src) yield return d;
    }
}

using System.IO.Enumeration;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Scanners;

/// <summary>
/// Finds hiberfil.sys. Reads its size from the drive root's directory listing, which needs no
/// admin rights (opening the file itself would be refused: Windows holds it).
/// </summary>
public sealed class HibernationScanner : IScanner
{
    public string Name => "hibernation";

    public Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var root = Env.SystemDrive;
        var size = HiberfilSize(root);
        if (size <= 0) return Task.FromResult(Finding.Empty(rule.Id));
        var path = Path.Combine(root, "hiberfil.sys");
        var it = new FindingItem(path, size, DateTime.UtcNow, false);
        return Task.FromResult(new Finding(rule.Id, Drives.DriveLetterOf(path), new[] { it }, size, 1));
    }

    public static long HiberfilSize(string root)
    {
        try
        {
            var opts = new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = true };
            var sizes = new FileSystemEnumerable<long>(root, (ref FileSystemEntry e) => e.Length, opts)
            {
                ShouldIncludePredicate = (ref FileSystemEntry e) =>
                    !e.IsDirectory && e.FileName.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase),
            };
            foreach (var s in sizes) return s;
        }
        catch { }
        return 0;
    }
}

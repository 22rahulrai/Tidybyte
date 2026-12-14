using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Scanners;

public sealed class BigDownloadsScanner : IScanner
{
    public string Name => "big-downloads";
    private const long MinBytes = 250L * 1024 * 1024;
    private static readonly string[] InstallerExts =
    {
        ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle"
    };

    public Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var items = new List<FindingItem>();
        long total = 0;
        var minAge = rule.Filters?.MinAgeDays ?? 30;
        var root = Env.ResolveUser("DOWNLOADS");
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            return Task.FromResult(Finding.Empty(rule.Id));

        foreach (var file in Enumerate.SafeEnumerateFiles(root, "*", Enumerate.Recursive(maxDepth: 6)))
        {
            ct.ThrowIfCancellationRequested();
            var ext = Path.GetExtension(file);
            if (InstallerExts.Contains(ext, StringComparer.OrdinalIgnoreCase)) continue;
            FileInfo fi;
            try { fi = new FileInfo(file); }
            catch (IOException) { continue; }
            if (fi.Length < MinBytes) continue;
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            var touched = Max(fi.CreationTimeUtc, fi.LastWriteTimeUtc, fi.LastAccessTimeUtc);
            if ((ctx.NowUtc - touched).TotalDays < minAge) continue;
            SafePath.AllowScannerException(Name, file);
            items.Add(new FindingItem(file, fi.Length, touched, false));
            total += fi.Length;
        }
        return Task.FromResult(new Finding(rule.Id, null, items, total, items.Count));
    }

    private static DateTime Max(DateTime a, DateTime b, DateTime c)
    {
        var m = a > b ? a : b;
        return c > m ? c : m;
    }
}

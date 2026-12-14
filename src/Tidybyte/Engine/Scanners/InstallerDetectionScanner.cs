using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Scanners;

public sealed class InstallerDetectionScanner : IScanner
{
    public string Name => "installer-detection";
    private static readonly string[] Exts =
    {
        ".exe", ".msi", ".msix", ".msixbundle", ".appx", ".appxbundle"
    };

    public Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var items = new List<FindingItem>();
        long total = 0;
        var minAge = rule.Filters?.MinAgeDays ?? 7;
        var root = Env.ResolveUser("DOWNLOADS");
        if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            return Task.FromResult(Finding.Empty(rule.Id));

        foreach (var file in Enumerate.SafeEnumerateFiles(root))
        {
            ct.ThrowIfCancellationRequested();
            var ext = Path.GetExtension(file);
            if (!Exts.Contains(ext, StringComparer.OrdinalIgnoreCase)) continue;
            FileInfo fi;
            try { fi = new FileInfo(file); }
            catch (IOException) { continue; }
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            var touched = fi.CreationTimeUtc > fi.LastWriteTimeUtc ? fi.CreationTimeUtc : fi.LastWriteTimeUtc;
            if ((ctx.NowUtc - touched).TotalDays < minAge) continue;
            SafePath.AllowScannerException(Name, file);
            items.Add(new FindingItem(file, fi.Length, touched, false));
            total += fi.Length;
        }
        return Task.FromResult(new Finding(rule.Id, null, items, total, items.Count));
    }
}

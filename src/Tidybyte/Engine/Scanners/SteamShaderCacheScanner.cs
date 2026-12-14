using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Hosts;

namespace Tidybyte.Engine.Scanners;

public sealed class SteamShaderCacheScanner : IScanner
{
    public string Name => "steam-shadercache";

    public Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var items = new List<FindingItem>();
        long total = 0;

        foreach (var lib in SteamLibrary.LibraryFolders())
        {
            ct.ThrowIfCancellationRequested();
            var dir = Path.Combine(lib, "steamapps", "shadercache");
            if (!Directory.Exists(dir)) continue;
            foreach (var f in Enumerate.SafeEnumerateFiles(dir, "*", Enumerate.Recursive()))
            {
                ct.ThrowIfCancellationRequested();
                FileInfo fi;
                try { fi = new FileInfo(f); }
                catch (IOException) { continue; }
                if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                SafePath.AllowScannerException(Name, f);
                items.Add(new FindingItem(f, fi.Length, fi.LastWriteTimeUtc, false));
                total += fi.Length;
            }
        }

        return Task.FromResult(new Finding(rule.Id, null, items, total, items.Count));
    }
}

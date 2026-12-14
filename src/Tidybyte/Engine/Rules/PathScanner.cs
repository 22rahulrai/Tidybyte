using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Rules;

public static class PathScanner
{
    public static Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var items = new List<FindingItem>();
        long total = 0;
        string? driveSingle = null;

        if (rule.Paths is null) return Task.FromResult(Finding.Empty(rule.Id));

        foreach (var spec in rule.Paths)
        {
            foreach (var resolved in Match.Resolve(spec, ctx.Drives))
            {
                ct.ThrowIfCancellationRequested();
                if (ctx.TargetDrive is not null && resolved.DriveLetter is not null
                    && !resolved.DriveLetter.Equals(ctx.TargetDrive, StringComparison.OrdinalIgnoreCase))
                    continue;
                driveSingle ??= resolved.DriveLetter;
                if (driveSingle != resolved.DriveLetter) driveSingle = null;

                if (rule.Filters?.WholeFolder == true)
                    ScanWholeFolders(rule, resolved, ctx, items, ref total, progress, ct);
                else
                    ScanFiles(rule, resolved, ctx, items, ref total, progress, ct);
            }
        }

        return Task.FromResult(new Finding(rule.Id, driveSingle, items, total, items.Count));
    }

    /// <summary>Mid-rule update so the live total climbs while a big rule runs.</summary>
    private static void ReportRunning(IProgress<ScanProgress>? progress, Rule rule, long total) =>
        progress?.Report(new ScanProgress(rule.Id, null, 0, 0, 0, ScanPhase.Running, total));

    private static void ScanFiles(Rule rule, Match.ResolvedPath r, ScanContext ctx,
        List<FindingItem> items, ref long total, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        foreach (var file in Match.GlobFiles(r.Base, r.Glob))
        {
            ct.ThrowIfCancellationRequested();
            if (!SafePath.IsAllowed(file)) continue;
            FileInfo fi;
            try { fi = new FileInfo(file); }
            catch (IOException) { continue; }
            if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            var it = new FindingItem(file, fi.Length, fi.LastWriteTimeUtc, false);
            if (!Filters.Passes(it, rule.Filters, ctx.NowUtc)) continue;
            items.Add(it);
            total += fi.Length;
            if ((items.Count & 255) == 0) ReportRunning(progress, rule, total);
        }
    }

    private static void ScanWholeFolders(Rule rule, Match.ResolvedPath r, ScanContext ctx,
        List<FindingItem> items, ref long total, IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        foreach (var folder in Match.GlobFolders(r.Base, r.Glob))
        {
            ct.ThrowIfCancellationRequested();
            if (!SafePath.IsAllowed(folder)) continue;
            var m = Sizing.MeasureFolder(folder, ct);
            if (m.FileCount == 0) continue;
            var it = new FindingItem(folder, m.Bytes, m.MaxLastWrite, true);
            if (!Filters.Passes(it, rule.Filters, ctx.NowUtc)) continue;
            items.Add(it);
            total += m.Bytes;
            ReportRunning(progress, rule, total);
        }
    }
}

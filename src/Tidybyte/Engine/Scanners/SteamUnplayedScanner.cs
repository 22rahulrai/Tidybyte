using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Hosts;

namespace Tidybyte.Engine.Scanners;

public sealed class SteamUnplayedScanner : IScanner
{
    public string Name => "steam-unplayed";

    public Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var apps = SteamLibrary.FindUnplayed(rule.Filters?.MinAgeDays ?? 90, ctx.NowUtc, ct);
        if (apps.Count == 0) return Task.FromResult(Finding.Empty(rule.Id));
        var items = apps
            .Select(a => new FindingItem(a.AppId, a.SizeOnDisk, a.LastPlayed, false))
            .ToList();
        var total = items.Sum(i => i.Size);
        return Task.FromResult(new Finding(rule.Id, null, items, total, items.Count));
    }
}

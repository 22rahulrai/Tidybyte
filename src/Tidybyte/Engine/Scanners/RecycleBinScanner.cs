using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Hosts;

namespace Tidybyte.Engine.Scanners;

public sealed class RecycleBinScanner : IScanner
{
    public string Name => "recycle-bin";

    public Task<Finding> ScanAsync(Rule rule, ScanContext ctx,
        IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var (bytes, count) = RecycleBin.Measure();
        if (count == 0) return Task.FromResult(Finding.Empty(rule.Id));
        var it = new FindingItem("$Recycle.Bin (current user)", bytes, DateTime.UtcNow, true);
        return Task.FromResult(new Finding(rule.Id, null, new[] { it }, bytes, count));
    }
}

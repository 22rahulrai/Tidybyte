using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Hosts;

namespace Tidybyte.Engine.Actions;

public sealed class EmptyRecycleBinAction : IAction
{
    public string Name => "empty-recycle-bin";

    public Task<CleanOutcome> ExecuteAsync(Rule rule, IReadOnlyList<FindingItem> items,
        IProgress<CleanProgress>? progress, CancellationToken ct)
    {
        // Measure the bin itself before and after: report what really went, not what the scan saw.
        var (beforeBytes, beforeCount) = RecycleBin.Measure();
        var (ok, err) = RecycleBin.Empty();
        var (afterBytes, afterCount) = RecycleBin.Measure();
        var freed = Math.Max(0, beforeBytes - afterBytes);
        var removed = Math.Max(0, beforeCount - afterCount);
        if (!ok && freed == 0)
            return Task.FromResult(CleanOutcome.Failed(rule.Id, err ?? "recycle empty failed"));
        return Task.FromResult(CleanOutcome.Ok(rule.Id, freed, removed));
    }
}

using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Actions;

public sealed class OpenSettingsAction : IAction
{
    public string Name => "open-settings";

    public Task<CleanOutcome> ExecuteAsync(Rule rule, IReadOnlyList<FindingItem> items,
        IProgress<CleanProgress>? progress, CancellationToken ct)
    {
        Native.OpenShell("ms-settings:storagesense");
        return Task.FromResult(CleanOutcome.Ok(rule.Id, 0, 0));
    }
}

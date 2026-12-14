using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Engine.Scanners;
using Tidybyte.Hosts;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Actions;

/// <summary>
/// Turns hibernation off via powercfg (Windows deletes hiberfil.sys itself). Tidybyte never deletes
/// the file directly. Freed space is counted only once the file is really gone.
/// </summary>
public sealed class HibernationOffAction : IAction
{
    public string Name => "hibernation-off";

    public async Task<CleanOutcome> ExecuteAsync(Rule rule, IReadOnlyList<FindingItem> items,
        IProgress<CleanProgress>? progress, CancellationToken ct)
    {
        var before = HibernationScanner.HiberfilSize(Env.SystemDrive);
        var (ok, declined, msg) = await Powercfg.HibernateOffAsync(ct);
        if (declined) return CleanOutcome.Failed(rule.Id, "Hibernation left on: the admin prompt was declined.");
        if (!ok) return CleanOutcome.Failed(rule.Id, msg ?? "powercfg failed");

        var after = HibernationScanner.HiberfilSize(Env.SystemDrive);
        return after == 0
            ? CleanOutcome.Ok(rule.Id, before, 1)
            : CleanOutcome.Failed(rule.Id, "Windows kept the hibernation file.");
    }
}

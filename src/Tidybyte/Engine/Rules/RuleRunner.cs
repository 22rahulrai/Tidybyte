using System.Collections.Concurrent;
using Tidybyte.Engine.Actions;
using Tidybyte.Engine.Model;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Rules;

public sealed class RuleRunner
{
    private readonly ScannerRegistry _scanners;
    private readonly ActionRegistry _actions;

    public RuleRunner(ScannerRegistry scanners, ActionRegistry actions)
    {
        _scanners = scanners;
        _actions = actions;
    }

    public async Task<Report> ScanAsync(
        IReadOnlyList<Rule> rules,
        ScanContext ctx,
        IProgress<ScanProgress>? progress,
        CancellationToken ct)
    {
        var started = DateTimeOffset.Now;
        var findings = new ConcurrentBag<Finding>();
        var errors = new ConcurrentBag<RuleError>();
        var semaphores = new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        SemaphoreSlim SemFor(string drive) =>
            semaphores.GetOrAdd(drive, _ => new SemaphoreSlim(2, 2));

        int done = 0;
        int total = rules.Count;
        long bytesSoFar = 0;

        var systemDrive = Env.SystemDrive.TrimEnd('\\');
        var tasks = rules.Select(async rule =>
        {
            var targetDrive = InferDrive(rule, ctx) ?? systemDrive;
            var sem = SemFor(targetDrive);
            await sem.WaitAsync(ct);
            progress?.Report(new ScanProgress(rule.Id, null,
                Volatile.Read(ref done), total, Volatile.Read(ref bytesSoFar),
                ScanPhase.Started));
            long ruleBytes = 0;
            try
            {
                // Scanners do blocking disk I/O; keep it off the caller's (UI) thread.
                var f = await Task.Run(() => !string.IsNullOrEmpty(rule.Scanner)
                    ? _scanners.Get(rule.Scanner).ScanAsync(rule, ctx, progress, ct)
                    : PathScanner.ScanAsync(rule, ctx, progress, ct), ct);
                findings.Add(f);
                ruleBytes = f.TotalBytes;
                Interlocked.Add(ref bytesSoFar, ruleBytes);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                errors.Add(new RuleError(rule.Id, ex.Message));
            }
            finally
            {
                var d = Interlocked.Increment(ref done);
                progress?.Report(new ScanProgress(rule.Id, null, d, total,
                    Volatile.Read(ref bytesSoFar), ScanPhase.Finished, ruleBytes));
                sem.Release();
            }
        });

        await Task.WhenAll(tasks);

        return new Report(started, DateTimeOffset.Now, findings.ToList(), errors.ToList());
    }

    public async Task<IReadOnlyList<CleanOutcome>> CleanAsync(
        IReadOnlyList<(Rule rule, IReadOnlyList<FindingItem> items)> work,
        IProgress<CleanProgress>? progress,
        CancellationToken ct)
    {
        var outcomes = new List<CleanOutcome>(work.Count);
        // Empty the bin first, so this clean never wipes items it just recycled.
        var ordered = work.OrderBy(w => w.rule.Action == "empty-recycle-bin" ? 0 : 1);
        foreach (var (rule, items) in ordered)
        {
            ct.ThrowIfCancellationRequested();
            var action = _actions.Get(rule.Action);
            var oc = await Task.Run(() => action.ExecuteAsync(rule, items, progress, ct), ct);
            outcomes.Add(oc);
        }
        return outcomes;
    }

    private static string? InferDrive(Rule rule, ScanContext ctx)
    {
        if (ctx.TargetDrive is not null) return ctx.TargetDrive;
        if (rule.Paths is null) return null;
        foreach (var p in rule.Paths)
        {
            if (p.Base.StartsWith("drive:", StringComparison.OrdinalIgnoreCase)) return null;
        }
        return null;
    }
}

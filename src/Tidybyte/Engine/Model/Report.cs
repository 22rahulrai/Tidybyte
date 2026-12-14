namespace Tidybyte.Engine.Model;

public sealed record Report(
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    IReadOnlyList<Finding> Findings,
    IReadOnlyList<RuleError> Errors)
{
    public long TotalBytes => Findings.Sum(f => f.TotalBytes);
    public int TotalItems => Findings.Sum(f => f.ItemCount);
}

public sealed record RuleError(string RuleId, string Message);

/// <summary>Running = mid-rule update; RuleBytes holds what that rule has found so far.</summary>
public enum ScanPhase { Started, Running, Finished }

public sealed record ScanProgress(
    string RuleId,
    string? Current,
    int RulesDone,
    int RulesTotal,
    long BytesSoFar = 0,
    ScanPhase Phase = ScanPhase.Finished,
    long RuleBytes = 0);

public sealed record CleanProgress(
    string RuleId,
    string? Current,
    long BytesSoFar,
    int ItemsSoFar);

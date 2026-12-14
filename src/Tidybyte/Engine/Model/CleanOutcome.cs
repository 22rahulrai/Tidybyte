namespace Tidybyte.Engine.Model;

public sealed record PartialClean(string Path, int RemainingItems, long RemainingBytes);

public sealed record SkippedItem(string Path, string Reason);

/// <param name="BytesFreed">Space actually reclaimed and verified (deleted or bin emptied).</param>
/// <param name="BytesRecycled">Moved to the Recycle Bin: not free yet, the user can restore it.</param>
/// <param name="BytesHandedOff">Passed to another app (e.g. Steam uninstall). Not verified by Tidybyte.</param>
public sealed record CleanOutcome(
    string RuleId,
    long BytesFreed,
    int ItemsRemoved,
    IReadOnlyList<SkippedItem> Skipped,
    IReadOnlyList<PartialClean> PartiallyCleaned,
    bool NeedsElevation,
    string? FailureMessage,
    long BytesRecycled = 0,
    long BytesHandedOff = 0)
{
    public static CleanOutcome Ok(string ruleId, long bytes, int items) =>
        new(ruleId, bytes, items, Array.Empty<SkippedItem>(), Array.Empty<PartialClean>(), false, null);

    public static CleanOutcome HandedOff(string ruleId, long bytes, int items) =>
        new(ruleId, 0, items, Array.Empty<SkippedItem>(), Array.Empty<PartialClean>(), false, null,
            BytesHandedOff: bytes);

    public static CleanOutcome Elevate(string ruleId, string message) =>
        new(ruleId, 0, 0, Array.Empty<SkippedItem>(), Array.Empty<PartialClean>(), true, message);

    public static CleanOutcome Failed(string ruleId, string message) =>
        new(ruleId, 0, 0, Array.Empty<SkippedItem>(), Array.Empty<PartialClean>(), false, message);
}

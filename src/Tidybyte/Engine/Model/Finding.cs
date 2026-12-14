namespace Tidybyte.Engine.Model;

public sealed record FindingItem(
    string Path,
    long Size,
    DateTime LastWrite,
    bool IsDirectory);

public sealed record Finding(
    string RuleId,
    string? DriveLetter,
    IReadOnlyList<FindingItem> Items,
    long TotalBytes,
    int ItemCount)
{
    public static Finding Empty(string ruleId, string? drive = null) =>
        new(ruleId, drive, Array.Empty<FindingItem>(), 0, 0);
}

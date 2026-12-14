using Tidybyte.Platform;

namespace Tidybyte.Engine.Rules;

public sealed record ScanContext(
    IReadOnlyList<DriveSnapshot> Drives,
    string? TargetDrive,
    DateTime NowUtc);

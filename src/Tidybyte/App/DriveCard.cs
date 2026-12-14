using Tidybyte.Engine.Fs;
using Tidybyte.Platform;

namespace Tidybyte.App;

/// <summary>
/// A drive in the sidebar, drawn as a gauge: space Tidybyte will keep, space it found it can
/// reclaim (iris, shown after a scan), and free space.
/// </summary>
public sealed class DriveCard : Observable
{
    public string Letter { get; }
    public string Label { get; }
    public long TotalBytes { get; }
    public long FreeBytes { get; }
    public long UsedBytes => TotalBytes - FreeBytes;
    public double UsedFraction => TotalBytes == 0 ? 0 : (double)UsedBytes / TotalBytes;
    public bool IsRemovable { get; }

    public string UsedText => $"{Sizing.Humanize(UsedBytes)} / {Sizing.Humanize(TotalBytes)}";
    public string FreeText => $"{Sizing.Humanize(FreeBytes)} free of {Sizing.Humanize(TotalBytes)}";

    private long _reclaimBytes;
    /// <summary>What the last scan found on this drive.</summary>
    public long ReclaimBytes
    {
        get => _reclaimBytes;
        set
        {
            if (!Set(ref _reclaimBytes, Math.Min(Math.Max(0, value), UsedBytes))) return;
            Raise(nameof(KeepWeight));
            Raise(nameof(ReclaimWeight));
            Raise(nameof(HasReclaim));
            Raise(nameof(ReclaimText));
        }
    }

    // Star weights for the three gauge segments.
    public double KeepWeight => Math.Max(0, UsedBytes - ReclaimBytes);
    public double ReclaimWeight => ReclaimBytes;
    public double FreeWeight => Math.Max(0, FreeBytes);

    public bool HasReclaim => ReclaimBytes > 0;
    public string ReclaimText => $"{Sizing.Humanize(ReclaimBytes)} can go";

    private bool _isActive;
    /// <summary>Part of the current or last scan.</summary>
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    private bool _scanning;
    public bool Scanning { get => _scanning; set => Set(ref _scanning, value); }

    public DriveCard(DriveSnapshot d)
    {
        Letter = d.Letter;
        Label = FriendlyLabel(d);
        TotalBytes = d.TotalBytes;
        FreeBytes = d.FreeBytes;
        IsRemovable = d.IsRemovable;
    }

    private static string FriendlyLabel(DriveSnapshot d)
    {
        const char sep = '\\';
        var sys = Env.SystemDrive.TrimEnd(sep);
        if (string.Equals(d.Letter.TrimEnd(sep), sys, StringComparison.OrdinalIgnoreCase)) return "Windows";
        if (string.IsNullOrWhiteSpace(d.Label) || d.Label.Contains(':')) return d.IsRemovable ? "USB drive" : "Local disk";
        return d.Label;
    }
}

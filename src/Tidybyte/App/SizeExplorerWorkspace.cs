using System.Collections.ObjectModel;
using System.Windows.Threading;
using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Space;
using Tidybyte.Platform;

namespace Tidybyte.App;

public enum SpaceRowKind { Folder, Files, Hidden, Rest }

/// <summary>One line in the size explorer: a folder, the loose files of a folder, or a summary line.</summary>
public sealed class SpaceRow
{
    public required string Name { get; init; }
    public string Detail { get; init; } = "";
    public bool HasDetail => Detail.Length > 0;
    public required long Bytes { get; init; }
    public required SpaceRowKind Kind { get; init; }
    public MapNode? Node { get; init; }
    public string? RevealPath { get; init; }

    public string SizeText => Sizing.Humanize(Bytes);
    /// <summary>Bar length, relative to the biggest line here.</summary>
    public double BarFraction { get; init; }
    /// <summary>Share of the folder being viewed.</summary>
    public string PercentText { get; init; } = "";
    /// <summary>Resource key of this line's colour in the strip, or null when it's folded into "rest".</summary>
    public string? SwatchKey { get; init; }
    public bool HasSwatch => SwatchKey is not null;

    public bool CanOpen => Kind == SpaceRowKind.Folder && Node is { Children.Count: > 0 };
    public bool CanReveal => RevealPath is not null;
    public string GlyphKey => Kind switch
    {
        SpaceRowKind.Folder => "GlyphFolder",
        SpaceRowKind.Hidden => "GlyphShield",
        SpaceRowKind.Rest => "GlyphList",
        _ => "GlyphFile",
    };

    public RelayCommand RevealCommand => new(() => Native.RevealInExplorer(RevealPath));
}

public sealed record Crumb(string Name, MapNode Node, bool IsLast);

public sealed record StripSegment(double Weight, string SwatchKey, string Tip);

public sealed class BigFileRow
{
    public BigFileRow(MapFile f) { File = f; }
    public MapFile File { get; }
    public string Name => File.Name;
    public string Folder => Path.GetDirectoryName(File.FullPath) ?? "";
    public string SizeText => Sizing.Humanize(File.Size);
    public RelayCommand RevealCommand => new(() => Native.RevealInExplorer(File.FullPath));
}

/// <summary>
/// Size explorer: map a whole drive once (read-only), then browse it instantly. Maps are kept per
/// drive for the session, so switching back is free; Rescan walks the drive again.
/// </summary>
public sealed class SizeExplorerWorkspace : Observable
{
    private static readonly string[] Swatches = { "MapSwatch0", "MapSwatch1", "MapSwatch2", "MapSwatch3", "MapSwatch4" };
    private const int MaxRows = 120;

    private readonly Dictionary<string, (MapNode Root, IReadOnlyList<MapFile> Big)> _maps =
        new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _cts;
    private readonly DispatcherTimer _ticker = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private DriveMapper? _mapper;

    public ObservableCollection<DriveCard> Drives { get; } = new();
    public ObservableCollection<SpaceRow> Rows { get; } = new();
    public ObservableCollection<Crumb> Crumbs { get; } = new();
    public ObservableCollection<BigFileRow> BigFiles { get; } = new();
    public ObservableCollection<StripSegment> Segments { get; } = new();

    private DriveCard? _drive;
    public DriveCard? SelectedDrive
    {
        get => _drive;
        private set
        {
            if (!Set(ref _drive, value)) return;
            foreach (var d in Drives) d.IsActive = ReferenceEquals(d, value);
            Raise(nameof(BigFilesSubtitle));
        }
    }

    private bool _mapping;
    public bool Mapping
    {
        get => _mapping;
        private set
        {
            if (!Set(ref _mapping, value)) return;
            Raise(nameof(ShowMap));
            Raise(nameof(ShowEmpty));
            StopCommand.RaiseCanExecuteChanged();
            RescanCommand.RaiseCanExecuteChanged();
        }
    }

    private MapNode? _current;
    public MapNode? Current
    {
        get => _current;
        private set
        {
            if (!Set(ref _current, value)) return;
            Raise(nameof(ShowMap));
            Raise(nameof(ShowEmpty));
            Raise(nameof(CurrentSizeText));
            Raise(nameof(CanGoUp));
            UpCommand.RaiseCanExecuteChanged();
        }
    }

    public bool ShowMap => Current is not null && !Mapping;
    public bool ShowEmpty => Current is null && !Mapping;
    public bool CanGoUp => Current?.Parent is not null;
    public string CurrentSizeText => Current is null ? "" : Sizing.Humanize(Current.Size);
    public string BigFilesSubtitle => SelectedDrive is null ? "" : $"Single files taking the most room on {SelectedDrive.Letter}";

    // Live mapping progress
    private long _bytesRead;
    public long BytesRead { get => _bytesRead; private set => Set(ref _bytesRead, value); }
    private double _readFraction;
    public double ReadFraction { get => _readFraction; private set => Set(ref _readFraction, value); }
    private string _filesReadText = "";
    public string FilesReadText { get => _filesReadText; private set => Set(ref _filesReadText, value); }
    private string _mappingTitle = "";
    public string MappingTitle { get => _mappingTitle; private set => Set(ref _mappingTitle, value); }
    private string _readOfText = "";
    public string ReadOfText { get => _readOfText; private set => Set(ref _readOfText, value); }

    private string _status = "";
    public string Status { get => _status; private set => Set(ref _status, value); }

    public RelayCommand SelectDriveCommand { get; }
    public RelayCommand RescanCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand UpCommand { get; }
    public RelayCommand OpenCommand { get; }
    public RelayCommand CrumbCommand { get; }

    public SizeExplorerWorkspace()
    {
        foreach (var d in Platform.Drives.Fixed())
            Drives.Add(new DriveCard(d));

        SelectDriveCommand = new RelayCommand(p => { if (p is DriveCard d) _ = Show(d, rescan: false); });
        RescanCommand = new RelayCommand(_ => { if (SelectedDrive is { } d) _ = Show(d, rescan: true); },
            _ => !Mapping && SelectedDrive is not null);
        StopCommand = new RelayCommand(_ => _cts?.Cancel(), _ => Mapping);
        UpCommand = new RelayCommand(_ => { if (Current?.Parent is { } p) Navigate(p); }, _ => CanGoUp);
        OpenCommand = new RelayCommand(p => { if (p is SpaceRow { CanOpen: true, Node: { } n }) Navigate(n); });
        CrumbCommand = new RelayCommand(p => { if (p is Crumb c) Navigate(c.Node); });

        _ticker.Tick += (_, _) => PullProgress();
    }

    /// <summary>First visit to the tab: map the Windows drive without being asked.</summary>
    public void EnsureMapped()
    {
        if (Current is not null || Mapping || Drives.Count == 0) return;
        var system = Env.SystemDrive.TrimEnd('\\');
        var d = Drives.FirstOrDefault(x => string.Equals(x.Letter.TrimEnd('\\'), system, StringComparison.OrdinalIgnoreCase))
                ?? Drives[0];
        _ = Show(d, rescan: false);
    }

    private async Task Show(DriveCard drive, bool rescan)
    {
        if (Mapping)
        {
            if (ReferenceEquals(drive, SelectedDrive)) return;
            _cts?.Cancel(); // switching drive mid-walk: drop the old walk
        }
        SelectedDrive = drive;
        var root = drive.Letter.TrimEnd('\\') + "\\";

        if (!rescan && _maps.TryGetValue(root, out var cached))
        {
            ShowResult(cached.Root, cached.Big);
            return;
        }

        var cts = new CancellationTokenSource();
        _cts = cts;
        var mapper = new DriveMapper();
        _mapper = mapper;
        Current = null;
        MappingTitle = $"Mapping {drive.Letter}";
        BytesRead = 0;
        ReadFraction = 0;
        FilesReadText = "Starting…";
        ReadOfText = $"of {Sizing.Humanize(drive.UsedBytes)} used";
        Mapping = true;
        _ticker.Start();
        try
        {
            var map = await Task.Run(() => mapper.Map(root, cts.Token), cts.Token);
            var big = mapper.BiggestFiles;
            _maps[root] = (map, big);
            if (!ReferenceEquals(_cts, cts)) return; // a newer walk took over
            PullProgress();
            ReadFraction = 1;
            Mapping = false;
            ShowResult(map, big);
        }
        catch (OperationCanceledException)
        {
            if (!ReferenceEquals(_cts, cts)) return;
            Mapping = false;
            Status = "Mapping stopped.";
        }
        finally
        {
            if (ReferenceEquals(_cts, cts)) _ticker.Stop();
        }
    }

    private void PullProgress()
    {
        if (_mapper is null || SelectedDrive is null) return;
        var bytes = _mapper.BytesSeen;
        BytesRead = bytes;
        var used = Math.Max(1, SelectedDrive.UsedBytes);
        // Some used space is locked away from apps, so the walk rarely reaches 100 % by bytes.
        ReadFraction = Math.Min(0.97, (double)bytes / used);
        FilesReadText = $"{_mapper.FilesSeen:N0} files read";
    }

    private void ShowResult(MapNode root, IReadOnlyList<MapFile> big)
    {
        BigFiles.Clear();
        foreach (var f in big) BigFiles.Add(new BigFileRow(f));
        Status = "";
        Navigate(root);
    }

    private void Navigate(MapNode node)
    {
        Current = node;

        Crumbs.Clear();
        var chain = new List<MapNode>();
        for (var n = node; n is not null; n = n.Parent) chain.Add(n);
        chain.Reverse();
        for (int i = 0; i < chain.Count; i++)
            Crumbs.Add(new Crumb(i == 0 ? chain[i].Name : chain[i].Name, chain[i], i == chain.Count - 1));

        BuildRows(node);
    }

    private void BuildRows(MapNode node)
    {
        var lines = new List<(string Name, string Detail, long Bytes, SpaceRowKind Kind, MapNode? Node, string? Reveal)>();
        foreach (var c in node.Children)
            if (c.Size > 0) lines.Add((c.Name, "", c.Size, SpaceRowKind.Folder, c, c.FullPath));

        var isRoot = node.Parent is null;
        if (node.FileBytes > 0)
        {
            if (isRoot)
            {
                var names = string.Join(", ", node.TopFiles.Take(3).Select(f => f.Name));
                lines.Add(("Files on the drive itself", names, node.FileBytes, SpaceRowKind.Files, null, node.FullPath));
            }
            else
            {
                lines.Add(("Files in this folder", node.FileCount == 1 ? "1 file" : $"{node.FileCount:N0} files", node.FileBytes,
                    SpaceRowKind.Files, null, node.FullPath));
            }
        }

        long total = node.Size;
        if (isRoot && SelectedDrive is { } drive)
        {
            var hidden = drive.UsedBytes - node.Size;
            if (hidden > drive.UsedBytes / 100)
            {
                lines.Add(("Hidden from apps", "Restore points and system areas Windows doesn't let apps read",
                    hidden, SpaceRowKind.Hidden, null, null));
                total += hidden;
            }
        }

        lines.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));

        if (lines.Count > MaxRows)
        {
            var rest = lines.Skip(MaxRows - 1).ToList();
            lines = lines.Take(MaxRows - 1).ToList();
            lines.Add(($"{rest.Count:N0} smaller items", "", rest.Sum(r => r.Bytes), SpaceRowKind.Rest, null, null));
        }

        var max = lines.Count == 0 ? 1 : Math.Max(1, lines.Max(l => l.Bytes));
        Rows.Clear();
        Segments.Clear();
        long folded = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            var l = lines[i];
            var swatch = i < Swatches.Length && l.Kind != SpaceRowKind.Rest ? Swatches[i] : null;
            Rows.Add(new SpaceRow
            {
                Name = l.Name,
                Detail = l.Detail,
                Bytes = l.Bytes,
                Kind = l.Kind,
                Node = l.Node,
                RevealPath = l.Reveal,
                BarFraction = (double)l.Bytes / max,
                PercentText = Percent(l.Bytes, total),
                SwatchKey = swatch,
            });
            if (swatch is not null)
                Segments.Add(new StripSegment(l.Bytes, swatch, $"{l.Name}  {Sizing.Humanize(l.Bytes)}"));
            else
                folded += l.Bytes;
        }
        if (folded > 0)
            Segments.Add(new StripSegment(folded, "MapSwatchRest", $"Everything else  {Sizing.Humanize(folded)}"));
    }

    private static string Percent(long part, long whole)
    {
        if (whole <= 0) return "";
        var p = 100.0 * part / whole;
        return p < 1 ? "<1%" : $"{p:0}%";
    }
}

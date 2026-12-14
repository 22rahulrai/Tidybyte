using System.Collections.ObjectModel;
using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;

namespace Tidybyte.App;

public sealed record TopItem(string Path, long Size)
{
    public string DisplayPath => System.IO.Path.GetFileName(Path) is { Length: > 0 } n ? n : Path;
    public string SubPath => System.IO.Path.GetDirectoryName(Path) ?? "";
    public string SizeText => Sizing.Humanize(Size);
    public bool CanReveal { get; } = Native.CanReveal(Path);
    public RelayCommand RevealCommand { get; } = new(() => Native.RevealInExplorer(Path));
}

public sealed class FindingRow : Observable
{
    public Rule Rule { get; }
    public Finding Finding { get; }
    public IReadOnlyList<Subgroup> Subgroups { get; }
    public long TotalBytes => Finding.TotalBytes;
    public int ItemCount => Finding.ItemCount;
    public string SizeText => Sizing.Humanize(TotalBytes);
    public string Title => Rule.Title;
    public string? Description => Rule.Description;
    public bool RequiresAdmin => Rule.RequiresAdmin;
    public bool IsReview => Rule.Safety == Safety.Review;
    public bool IsSafe => !IsReview && !RequiresAdmin;
    public string Category => Rule.Category;
    public bool CanExpand => ItemCount > 0;

    /// <summary>Changes a Windows setting instead of deleting files: own button, no tickbox.</summary>
    public bool HasButton => Rule.Button is not null;
    public bool ShowCheckbox => !HasButton;
    public string ButtonLabel => Rule.Button?.Label ?? "";
    public string ButtonNote => Rule.Button?.Note ?? "";

    public bool HasMultipleSubgroups => !HasButton && Subgroups.Count > 1;
    public bool HasSingleGroupOnly => !HasButton && Subgroups.Count <= 1 && ItemCount > 0;

    public IReadOnlyList<TopItem> TopItems =>
        Finding.Items.OrderByDescending(i => i.Size)
            .Take(30)
            .Select(i => new TopItem(i.Path, i.Size))
            .ToList();
    public string ItemsText =>
        ItemCount == 0 ? "nothing" :
        ItemCount == 1 ? "1 item" :
        $"{ItemCount:N0} items";

    public IReadOnlyList<FindingItem> SelectedItems =>
        Subgroups.Count <= 1
            ? Finding.Items
            : Subgroups.Where(g => g.Selected).SelectMany(g => g.Items).ToList();

    public long SelectedBytes =>
        Subgroups.Count <= 1
            ? TotalBytes
            : Subgroups.Where(g => g.Selected).Sum(g => g.Bytes);

    public string GlyphKey => Rule.Id switch
    {
        "browser-caches" => "GlyphGlobe",
        "windows-user-temp" or "windows-system-temp" => "GlyphClock",
        "windows-update" or "delivery-optimization" => "GlyphDownload",
        "recycle-bin" => "GlyphTrash",
        "app-caches" => "GlyphList",
        "crash-dumps" => "GlyphBug",
        "gpu-shaders" => "GlyphPalette",
        "old-installers" => "GlyphDownload",
        "leftover-appdata" => "GlyphShield",
        "steam-unplayed" => "GlyphGame",
        "windows-old" => "GlyphGear",
        "hibernation" => "GlyphPower",
        _ => "GlyphGear"
    };

    private bool _selected;
    public bool Selected
    {
        get => _selected;
        set
        {
            if (HasButton) value = false; // never part of the bulk clean
            if (!Set(ref _selected, value)) return;
            foreach (var g in Subgroups) g.Selected = value;
        }
    }

    private bool _expanded;
    public bool Expanded { get => _expanded; set => Set(ref _expanded, value); }

    /// <summary>"Chrome is open…" when an app this rule cleans is running, else null.</summary>
    public string? RunningNote { get; }
    public bool HasRunningNote => RunningNote is not null;

    private static string? BuildRunningNote(Rule r, ISet<string> running)
    {
        if (r.AppsToClose is not { Count: > 0 } apps) return null;
        var names = Native.RunningOf(apps.Select(a => (a.Process, a.Name)), running);
        if (names.Count == 0) return null;
        var who = names.Count == 1
            ? names[0]
            : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
        var verb = names.Count == 1 ? "is" : "are";
        return $"{who} {verb} open. Files in use will be skipped. Close {(names.Count == 1 ? "it" : "them")} first for a full clean.";
    }

    public FindingRow(Rule r, Finding f, ISet<string>? running = null)
    {
        Rule = r; Finding = f;
        RunningNote = f.ItemCount > 0 && r.AppsToClose is { Count: > 0 }
            ? BuildRunningNote(r, running ?? Native.RunningProcessNames())
            : null;
        Subgroups = SubgroupBuilder.From(f.Items);
        // Pre-tick only what this session can actually clean.
        _selected = !IsReview && r.EnabledByDefault && f.ItemCount > 0 && r.Button is null
                    && (!RequiresAdmin || Env.IsElevated());
        foreach (var g in Subgroups)
        {
            g.Selected = _selected;
            g.SelectionChanged += OnSubgroupChanged;
        }
    }

    private void OnSubgroupChanged(object? _, EventArgs __)
    {
        var any = Subgroups.Any(g => g.Selected);
        if (_selected != any)
        {
            _selected = any;
            Raise(nameof(Selected));
        }
        Raise(nameof(SelectedBytes));
    }
}

public sealed class CategoryCard : Observable
{
    public string Name { get; }
    public ObservableCollection<FindingRow> Rows { get; } = new();

    public IEnumerable<FindingRow> VisibleRows => Rows.Where(r => r.ItemCount > 0);
    public bool HasAnyVisible => Rows.Any(r => r.ItemCount > 0);

    public long TotalSelectedBytes => Rows.Where(r => r.Selected).Sum(r => r.SelectedBytes);
    public long TotalBytes => Rows.Sum(r => r.TotalBytes);
    public long MaxRowBytes => Rows.Count == 0 ? 0 : Rows.Max(r => r.TotalBytes);
    public string TotalText => Tidybyte.Engine.Fs.Sizing.Humanize(TotalBytes);
    public string DisplayName => Name switch
    {
        "system" => "System",
        "browser" => "Browsers",
        "apps" => "Apps",
        "games" => "Games",
        "leftover" => "Leftover",
        _ => Name
    };
    public string GlyphKey => Name switch
    {
        "system" => "GlyphGear",
        "browser" => "GlyphGlobe",
        "apps" => "GlyphList",
        "games" => "GlyphGame",
        "leftover" => "GlyphShield",
        _ => "GlyphGear"
    };

    public CategoryCard(string name) { Name = name; }

    public void RefreshDerived()
    {
        Raise(nameof(TotalBytes));
        Raise(nameof(MaxRowBytes));
        Raise(nameof(TotalText));
        Raise(nameof(VisibleRows));
        Raise(nameof(HasAnyVisible));
    }
}

using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Platform;

namespace Tidybyte.App;

public sealed class Subgroup : Observable
{
    public string Name { get; }
    public IReadOnlyList<FindingItem> Items { get; }
    public long Bytes { get; }
    public int Count => Items.Count;
    public string SizeText => Sizing.Humanize(Bytes);
    public string CountText => Count == 1 ? "1 file" : $"{Count:N0} files";

    private bool _selected = true;
    public bool Selected
    {
        get => _selected;
        set { if (Set(ref _selected, value)) SelectionChanged?.Invoke(this, EventArgs.Empty); }
    }

    public event EventHandler? SelectionChanged;

    /// <summary>Folder (or single file) this group lives in, for "Show in File Explorer".</summary>
    public string? RevealPath { get; }
    public bool CanReveal { get; }
    public RelayCommand RevealCommand { get; }

    public Subgroup(string name, IReadOnlyList<FindingItem> items)
    {
        Name = name;
        Items = items;
        Bytes = items.Sum(i => i.Size);
        RevealPath = items.Count == 1 ? items[0].Path : CommonFolder(items);
        CanReveal = Native.CanReveal(RevealPath);
        RevealCommand = new RelayCommand(() => Native.RevealInExplorer(RevealPath));
    }

    /// <summary>Deepest folder that contains every item, or null when they share none.</summary>
    public static string? CommonFolder(IEnumerable<FindingItem> items)
    {
        string[]? common = null;
        foreach (var it in items)
        {
            var dir = it.IsDirectory ? it.Path : Path.GetDirectoryName(it.Path);
            if (string.IsNullOrEmpty(dir)) continue;
            var parts = dir.TrimEnd(Sep).Split(Sep);
            if (common is null) { common = parts; continue; }
            int n = 0;
            while (n < common.Length && n < parts.Length
                   && string.Equals(common[n], parts[n], StringComparison.OrdinalIgnoreCase)) n++;
            if (n == 0) return null;
            common = common[..n];
        }
        if (common is null || common.Length == 0) return null;
        var joined = string.Join(Sep, common);
        return joined.Length == 2 && joined[1] == ':' ? joined + Sep : joined;
    }

    private const char Sep = '\\';
}

public static class SubgroupBuilder
{
    private static readonly string[] Bases = BuildBases();

    private static string[] BuildBases() => new[]
    {
        Env.LocalAppData, Env.AppData, Env.Temp, Env.WinDir, Env.UserProfile
    }
    .Where(s => !string.IsNullOrEmpty(s))
    .Select(s => s.TrimEnd('\\'))
    .ToArray();

    public static IReadOnlyList<Subgroup> From(IReadOnlyList<FindingItem> items)
    {
        if (items.Count == 0) return Array.Empty<Subgroup>();

        var groups = new Dictionary<string, List<FindingItem>>(StringComparer.OrdinalIgnoreCase);
        foreach (var it in items)
        {
            var name = KeyFor(it.Path);
            if (!groups.TryGetValue(name, out var list))
            {
                list = new List<FindingItem>();
                groups[name] = list;
            }
            list.Add(it);
        }

        return groups
            .Select(kv => new Subgroup(kv.Key, kv.Value))
            .OrderByDescending(g => g.Bytes)
            .ToList();
    }

    private static string KeyFor(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            foreach (var b in Bases)
            {
                if (full.StartsWith(b + "\\", StringComparison.OrdinalIgnoreCase))
                {
                    var rest = full.Substring(b.Length + 1);
                    return Friendly(FirstTwoSegments(rest));
                }
            }
            return Friendly(Path.GetFileName(Path.GetDirectoryName(full) ?? full)) ?? "other";
        }
        catch { return "other"; }
    }

    private static string FirstTwoSegments(string rel)
    {
        var parts = rel.Split('\\', '/');
        if (parts.Length == 0) return rel;
        if (parts.Length == 1) return parts[0];
        return parts[0] + "\\" + parts[1];
    }

    private static string Friendly(string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return "other";
        return raw.ToLowerInvariant() switch
        {
            "google\\chrome" => "Chrome",
            "microsoft\\edge" => "Edge",
            "microsoft\\teams" => "Teams",
            "bravesoftware\\brave-browser" => "Brave",
            "mozilla\\firefox" => "Firefox",
            "opera software\\opera stable" => "Opera",
            "opera software\\opera gx stable" => "Opera GX",
            "nvidia corporation\\nv_cache" => "NVIDIA (new)",
            "nvidia\\dxcache" => "NVIDIA DX",
            "nvidia\\glcache" => "NVIDIA GL",
            "code\\user" or "code\\cache" or "code\\code cache" or "code\\cacheddata"
                or "code\\gpucache" or "code\\logs" or "code\\cachedextensions"
                or "code\\cachedextensionvsixs" => "VS Code",
            "code - insiders\\cache" or "code - insiders\\logs"
                or "code - insiders\\cacheddata" => "VS Code Insiders",
            "cursor\\cache" or "cursor\\code cache" or "cursor\\gpucache"
                or "cursor\\cacheddata" or "cursor\\logs" => "Cursor",
            "spotify\\data" or "spotify\\storage" or "spotify\\browser" => "Spotify",
            "slack\\cache" or "slack\\code cache" or "slack\\gpucache" => "Slack",
            "discord\\cache" or "discord\\code cache" or "discord\\gpucache" => "Discord",
            "obs-studio\\logs" or "obs-studio\\crashes" => "OBS Studio",
            "zoom\\logs" or "zoom\\data" => "Zoom",
            "npm-cache\\_cacache" or "npm-cache" => "npm cache",
            "nuget\\v3-cache" => "NuGet web cache",
            "nuget\\plugins-cache" => "NuGet plugins cache",
            "pip\\cache" => "pip cache",
            "yarn\\cache" => "Yarn cache",
            "softwaredistribution\\download" => "Windows Update",
            _ => Title(raw)
        };
    }

    private static string Title(string s)
    {
        var first = s.Split('\\')[0];
        if (first.Length == 0) return s;
        return char.ToUpper(first[0]) + first[1..];
    }
}

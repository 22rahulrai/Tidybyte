using System.Text.Json;
using System.Text.Json.Serialization;

namespace Tidybyte.Engine.Rules;

public sealed class RuleLoadException : Exception
{
    public RuleLoadException(string msg) : base(msg) { }
}

public static class RuleLoader
{
    private static readonly JsonSerializerOptions Options = BuildOptions();

    private static JsonSerializerOptions BuildOptions()
    {
        var o = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        return o;
    }

    public static IReadOnlyList<Rule> LoadDirectory(string dir, ISet<string> knownActions, ISet<string> knownScanners)
    {
        if (!Directory.Exists(dir))
            throw new RuleLoadException($"rules directory not found: {dir}");
        var files = Directory.GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly);
        var rules = new List<Rule>(files.Length);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            Rule rule;
            try
            {
                using var fs = File.OpenRead(file);
                var r = JsonSerializer.Deserialize<RuleJson>(fs, Options)
                        ?? throw new RuleLoadException($"empty rule: {file}");
                rule = r.ToRule();
            }
            catch (JsonException ex)
            {
                throw new RuleLoadException($"{Path.GetFileName(file)}: {ex.Message}");
            }
            Validate(rule, knownActions, knownScanners, file);
            if (!seen.Add(rule.Id))
                throw new RuleLoadException($"{Path.GetFileName(file)}: duplicate id '{rule.Id}'");
            rules.Add(rule);
        }
        return rules;
    }

    private static void Validate(Rule rule, ISet<string> actions, ISet<string> scanners, string file)
    {
        var tag = Path.GetFileName(file);
        if (string.IsNullOrWhiteSpace(rule.Id)) throw new RuleLoadException($"{tag}: missing id");
        if (string.IsNullOrWhiteSpace(rule.Title)) throw new RuleLoadException($"{tag}: missing title");
        if (string.IsNullOrWhiteSpace(rule.Action)) throw new RuleLoadException($"{tag}: missing action");
        if (!actions.Contains(rule.Action))
            throw new RuleLoadException($"{tag}: unknown action '{rule.Action}'");
        var hasPaths = rule.Paths is { Count: > 0 };
        var hasScanner = !string.IsNullOrWhiteSpace(rule.Scanner);
        if (hasPaths == hasScanner)
            throw new RuleLoadException($"{tag}: rule must set exactly one of 'paths' or 'scanner'");
        if (hasScanner && !scanners.Contains(rule.Scanner!))
            throw new RuleLoadException($"{tag}: unknown scanner '{rule.Scanner}'");
    }

    private sealed record PathJson(string? @base, string? glob);

    private sealed record AppJson(string? process, string? name);

    private sealed record ButtonJson(string? label, string? note);

    private sealed record FiltersJson(
        int? minAgeDays, string[]? skipExtensions, string[]? skipNames,
        bool? wholeFolder, int? maxDepth);

    private sealed record RuleJson(
        string? id, string? title, string? description, string? glyph,
        string? category, Safety? safety, string? action, string? scanner,
        PathJson[]? paths, FiltersJson? filters,
        bool? requiresAdmin, bool? enabledByDefault, AppJson[]? appsToClose, ButtonJson? button)
    {
        public Rule ToRule() => new(
            Id: id ?? "",
            Title: title ?? "",
            Description: description,
            Glyph: glyph,
            Category: category ?? "system",
            Safety: safety ?? Safety.Safe,
            Action: action ?? "",
            Scanner: scanner,
            Paths: paths?.Select(p => new PathSpec(p.@base ?? "", p.glob ?? "")).ToList(),
            Filters: filters is null ? null : new RuleFilters(
                MinAgeDays: filters.minAgeDays,
                SkipExtensions: filters.skipExtensions,
                SkipNames: filters.skipNames,
                WholeFolder: filters.wholeFolder ?? false,
                MaxDepth: filters.maxDepth),
            RequiresAdmin: requiresAdmin ?? false,
            EnabledByDefault: enabledByDefault ?? true,
            AppsToClose: appsToClose?
                .Where(a => !string.IsNullOrWhiteSpace(a.process))
                .Select(a => new AppToClose(a.process!, string.IsNullOrWhiteSpace(a.name) ? a.process! : a.name!))
                .ToList(),
            Button: string.IsNullOrWhiteSpace(button?.label) ? null : new ActionButton(button.label!, button.note));
    }
}

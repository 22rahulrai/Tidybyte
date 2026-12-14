namespace Tidybyte.Engine.Rules;

public enum Safety { Safe, Review }

public sealed record PathSpec(string Base, string Glob);

/// <summary>An app whose files a rule cleans. If it is running, its open files get skipped.</summary>
public sealed record AppToClose(string Process, string Name);

/// <summary>
/// A rule that changes a Windows setting (instead of deleting files) gets its own button,
/// shown in its row and kept out of the bulk "Clean up".
/// </summary>
public sealed record ActionButton(string Label, string? Note);

public sealed record RuleFilters(
    int? MinAgeDays = null,
    IReadOnlyList<string>? SkipExtensions = null,
    IReadOnlyList<string>? SkipNames = null,
    bool WholeFolder = false,
    int? MaxDepth = null);

public sealed record Rule(
    string Id,
    string Title,
    string? Description,
    string? Glyph,
    string Category,
    Safety Safety,
    string Action,
    string? Scanner,
    IReadOnlyList<PathSpec>? Paths,
    RuleFilters? Filters,
    bool RequiresAdmin,
    bool EnabledByDefault,
    IReadOnlyList<AppToClose>? AppsToClose = null,
    ActionButton? Button = null);

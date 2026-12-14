using System.Text.Json;
using System.Text.Json.Nodes;
using Tidybyte.Platform;

namespace Tidybyte.Settings;

public enum ThemeMode { System, Light, Dark }

public sealed class UserSettings
{
    public int Version { get; set; } = 1;
    /// <summary>Kept and saved in v1 (always Dark there); the v2 Theme card lets the user change it.</summary>
    public ThemeMode Theme { get; set; } = ThemeMode.Dark;
    public Dictionary<string, bool> RuleOverrides { get; set; } = new(StringComparer.Ordinal);
    public DateTimeOffset? LastScan { get; set; }
    public List<string> RemovableDrivesEnabled { get; set; } = new();
    public bool StartOnBoot { get; set; } = false;
    /// <summary>Send "your call" items (Downloads, leftovers) to the Recycle Bin instead of deleting.</summary>
    public bool RecycleReviewItems { get; set; } = true;

    private JsonObject _extra = new();

    public static string DefaultPath => Path.Combine(Env.TidybyteData, "settings.json");

    public static UserSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path)) return new UserSettings();
        try
        {
            using var fs = File.OpenRead(path);
            var node = JsonNode.Parse(fs);
            if (node is not JsonObject obj) return new UserSettings();
            var settings = new UserSettings();
            if (obj["version"] is JsonValue v && v.TryGetValue(out int ver)) settings.Version = ver;
            if (obj["theme"] is JsonValue tv && tv.TryGetValue(out string? ts)
                && Enum.TryParse<ThemeMode>(ts, true, out var tm)) settings.Theme = tm;
            if (obj["ruleOverrides"] is JsonObject ro)
                foreach (var kv in ro)
                    if (kv.Value is JsonValue jv && jv.TryGetValue(out bool b))
                        settings.RuleOverrides[kv.Key] = b;
            if (obj["lastScan"] is JsonValue ls && ls.TryGetValue(out string? lss)
                && DateTimeOffset.TryParse(lss, out var dt)) settings.LastScan = dt;
            if (obj["removableDrivesEnabled"] is JsonArray ra)
                foreach (var el in ra)
                    if (el is JsonValue ev && ev.TryGetValue(out string? s))
                        settings.RemovableDrivesEnabled.Add(s);
            if (obj["startOnBoot"] is JsonValue sb && sb.TryGetValue(out bool bb))
                settings.StartOnBoot = bb;
            if (obj["recycleReviewItems"] is JsonValue rr && rr.TryGetValue(out bool rrb))
                settings.RecycleReviewItems = rrb;
            foreach (var kv in obj)
            {
                if (kv.Key is "version" or "theme" or "ruleOverrides" or "lastScan"
                    or "removableDrivesEnabled" or "startOnBoot" or "recycleReviewItems") continue;
                settings._extra[kv.Key] = kv.Value?.DeepClone();
            }
            return settings;
        }
        catch
        {
            try { File.Move(path, path + ".corrupt.json", overwrite: true); } catch { }
            return new UserSettings();
        }
    }

    public void Save(string? path = null)
    {
        path ??= DefaultPath;
        Env.EnsureDataDir();
        var obj = new JsonObject
        {
            ["version"] = Version,
            ["theme"] = Theme.ToString().ToLowerInvariant(),
            ["ruleOverrides"] = new JsonObject(
                RuleOverrides.Select(kv => KeyValuePair.Create<string, JsonNode?>(kv.Key, kv.Value))),
            ["lastScan"] = LastScan?.ToString("O"),
            ["removableDrivesEnabled"] = new JsonArray(
                RemovableDrivesEnabled.Select(s => (JsonNode?)JsonValue.Create(s)).ToArray()),
            ["startOnBoot"] = StartOnBoot,
            ["recycleReviewItems"] = RecycleReviewItems,
        };
        foreach (var kv in _extra)
            if (!obj.ContainsKey(kv.Key)) obj[kv.Key] = kv.Value?.DeepClone();
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, obj.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, overwrite: true);
    }

    public bool IsRuleEnabled(string ruleId, bool defaultEnabled) =>
        RuleOverrides.TryGetValue(ruleId, out var v) ? v : defaultEnabled;
}

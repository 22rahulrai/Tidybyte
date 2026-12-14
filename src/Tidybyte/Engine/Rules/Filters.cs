using Tidybyte.Engine.Model;

namespace Tidybyte.Engine.Rules;

public static class Filters
{
    public static bool Passes(FindingItem item, RuleFilters? f, DateTime nowUtc)
    {
        if (f is null) return true;
        if (f.MinAgeDays is int days && days > 0)
        {
            if ((nowUtc - item.LastWrite).TotalDays < days) return false;
        }
        if (f.SkipExtensions is { Count: > 0 } ext)
        {
            var e = Path.GetExtension(item.Path);
            foreach (var skip in ext)
                if (string.Equals(e, skip, StringComparison.OrdinalIgnoreCase)) return false;
        }
        if (f.SkipNames is { Count: > 0 } names)
        {
            var n = Path.GetFileName(item.Path);
            foreach (var skip in names)
                if (string.Equals(n, skip, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }
}

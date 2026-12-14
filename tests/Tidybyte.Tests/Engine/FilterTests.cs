using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Xunit;

namespace Tidybyte.Tests.Engine;

public class FilterTests
{
    private static FindingItem It(string path, DateTime last)
        => new(path, 1024, last, false);

    [Fact]
    public void MinAgeDays_filters_recent()
    {
        var now = DateTime.UtcNow;
        var f = new RuleFilters(MinAgeDays: 7);
        Assert.False(Filters.Passes(It("a.tmp", now.AddDays(-1)), f, now));
        Assert.True(Filters.Passes(It("a.tmp", now.AddDays(-8)), f, now));
    }

    [Fact]
    public void SkipExtensions_excludes()
    {
        var f = new RuleFilters(SkipExtensions: new[] { ".log" });
        Assert.False(Filters.Passes(It(@"x\a.log", DateTime.UtcNow.AddDays(-30)), f, DateTime.UtcNow));
        Assert.True(Filters.Passes(It(@"x\a.tmp", DateTime.UtcNow.AddDays(-30)), f, DateTime.UtcNow));
    }

    [Fact]
    public void SkipNames_excludes()
    {
        var f = new RuleFilters(SkipNames: new[] { "keep.me" });
        Assert.False(Filters.Passes(It(@"x\keep.me", DateTime.UtcNow.AddDays(-30)), f, DateTime.UtcNow));
    }
}

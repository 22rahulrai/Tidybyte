using Tidybyte.Engine.Actions;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;
using Xunit;

namespace Tidybyte.Tests.Engine;

public class RuleRunnerTests
{
    [Fact]
    public async Task Scan_finds_tempfile_within_paths()
    {
        var tmp = Path.Combine(Path.GetTempPath(), "tidybyte-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            var junk = Path.Combine(tmp, "junk.tmp");
            File.WriteAllBytes(junk, new byte[8192]);
            File.SetLastWriteTimeUtc(junk, DateTime.UtcNow.AddDays(-30));

            var rule = new Rule(
                Id: "test-rule", Title: "test", Description: null, Glyph: null,
                Category: "system", Safety: Safety.Safe, Action: "delete-files",
                Scanner: null,
                Paths: new[] { new PathSpec(tmp, "**/*") },
                Filters: new RuleFilters(MinAgeDays: 1),
                RequiresAdmin: false, EnabledByDefault: true);

            var actions = new ActionRegistry();
            actions.Register(new DeleteFilesAction());
            var runner = new RuleRunner(new ScannerRegistry(), actions);

            var ctx = new ScanContext(Drives.FixedAndRemovable(), null, DateTime.UtcNow);
            var report = await runner.ScanAsync(new[] { rule }, ctx, null, CancellationToken.None);

            Assert.Empty(report.Errors);
            Assert.Single(report.Findings);
            Assert.Equal(1, report.Findings[0].ItemCount);
            Assert.Equal(8192, report.Findings[0].TotalBytes);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
    }
}

using Tidybyte.Engine.Actions;
using Tidybyte.Engine.Rules;
using Tidybyte.Engine.Scanners;
using Tidybyte.Platform;
using Xunit;
using Xunit.Abstractions;

namespace Tidybyte.Tests.Engine;

public class EndToEndScanTests
{
    private readonly ITestOutputHelper _out;
    public EndToEndScanTests(ITestOutputHelper o) { _out = o; }

    [Fact]
    public async Task Scan_all_shipped_rules_against_real_system_does_not_throw()
    {
        var actions = new ActionRegistry();
        actions.Register(new DeleteFilesAction());
        actions.Register(new EmptyRecycleBinAction());
        actions.Register(new SteamUninstallAction());
        actions.Register(new HibernationOffAction());
        actions.Register(new OpenSettingsAction());

        var scanners = new ScannerRegistry();
        scanners.Register(new HibernationScanner());
        scanners.Register(new RecycleBinScanner());
        scanners.Register(new SteamUnplayedScanner());
        scanners.Register(new InstallerDetectionScanner());
        scanners.Register(new BigDownloadsScanner());
        scanners.Register(new LeftoverFinderScanner());
        scanners.Register(new SteamShaderCacheScanner());

        var dir = Path.Combine(AppContext.BaseDirectory, "rules");
        var rules = RuleLoader.LoadDirectory(dir, actions.Names, scanners.Names);
        _out.WriteLine($"Loaded {rules.Count} rules");

        var runner = new RuleRunner(scanners, actions);
        var ctx = new ScanContext(
            Drives.FixedAndRemovable(includeRemovable: false),
            TargetDrive: null,
            NowUtc: DateTime.UtcNow);

        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        var report = await runner.ScanAsync(rules, ctx, null, cts.Token);

        foreach (var e in report.Errors)
            _out.WriteLine($"ERR {e.RuleId}: {e.Message}");
        foreach (var f in report.Findings)
            _out.WriteLine($"OK  {f.RuleId}: {f.ItemCount} items, {f.TotalBytes} bytes");

        Assert.Empty(report.Errors);
    }
}

using Tidybyte.Engine.Actions;
using Tidybyte.Engine.Rules;
using Tidybyte.Engine.Scanners;
using Xunit;

namespace Tidybyte.Tests.Rules;

public class RuleSchemaTests
{
    private static (ISet<string> actions, ISet<string> scanners) Registries()
    {
        var a = new ActionRegistry();
        a.Register(new DeleteFilesAction());
        a.Register(new EmptyRecycleBinAction());
        a.Register(new SteamUninstallAction());
        a.Register(new HibernationOffAction());
        a.Register(new OpenSettingsAction());

        var s = new ScannerRegistry();
        s.Register(new HibernationScanner());
        s.Register(new RecycleBinScanner());
        s.Register(new SteamUnplayedScanner());
        s.Register(new InstallerDetectionScanner());
        s.Register(new BigDownloadsScanner());
        s.Register(new LeftoverFinderScanner());
        s.Register(new SteamShaderCacheScanner());

        return (a.Names, s.Names);
    }

    private static string RulesDir =>
        Path.Combine(AppContext.BaseDirectory, "rules");

    [Fact]
    public void All_shipped_rules_load_and_validate()
    {
        var (a, s) = Registries();
        var rules = RuleLoader.LoadDirectory(RulesDir, a, s);
        Assert.NotEmpty(rules);
        foreach (var r in rules)
        {
            Assert.False(string.IsNullOrWhiteSpace(r.Id));
            Assert.True(a.Contains(r.Action));
            if (!string.IsNullOrEmpty(r.Scanner)) Assert.Contains(r.Scanner, s);
        }
    }

    [Fact]
    public void Unknown_action_fails()
    {
        var dir = TempRulesDir();
        File.WriteAllText(Path.Combine(dir, "bad.json"),
            """{"id":"bad","title":"x","category":"system","safety":"safe","action":"does-not-exist","paths":[{"base":"env:TEMP","glob":"*.tmp"}]}""");
        var (a, s) = Registries();
        Assert.Throws<RuleLoadException>(() => RuleLoader.LoadDirectory(dir, a, s));
        Cleanup(dir);
    }

    [Fact]
    public void Both_paths_and_scanner_fails()
    {
        var dir = TempRulesDir();
        File.WriteAllText(Path.Combine(dir, "bad.json"),
            """{"id":"bad","title":"x","category":"system","safety":"safe","action":"delete-files","scanner":"hibernation","paths":[{"base":"env:TEMP","glob":"*.tmp"}]}""");
        var (a, s) = Registries();
        Assert.Throws<RuleLoadException>(() => RuleLoader.LoadDirectory(dir, a, s));
        Cleanup(dir);
    }

    [Fact]
    public void Neither_paths_nor_scanner_fails()
    {
        var dir = TempRulesDir();
        File.WriteAllText(Path.Combine(dir, "bad.json"),
            """{"id":"bad","title":"x","category":"system","safety":"safe","action":"delete-files"}""");
        var (a, s) = Registries();
        Assert.Throws<RuleLoadException>(() => RuleLoader.LoadDirectory(dir, a, s));
        Cleanup(dir);
    }

    [Fact]
    public void Unknown_field_fails()
    {
        var dir = TempRulesDir();
        File.WriteAllText(Path.Combine(dir, "bad.json"),
            """{"id":"bad","title":"x","unknown":"field","category":"system","safety":"safe","action":"delete-files","paths":[{"base":"env:TEMP","glob":"*.tmp"}]}""");
        var (a, s) = Registries();
        Assert.Throws<RuleLoadException>(() => RuleLoader.LoadDirectory(dir, a, s));
        Cleanup(dir);
    }

    private static string TempRulesDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tidybyte-rules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void Cleanup(string dir)
    {
        try { Directory.Delete(dir, true); } catch { }
    }
}

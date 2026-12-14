using Tidybyte.Engine.Actions;
using Tidybyte.Engine.Rules;
using Tidybyte.Engine.Scanners;
using Xunit;

namespace Tidybyte.Tests.Engine;

public sealed class MatchTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tidybyte-match-" + Guid.NewGuid().ToString("N"));

    public MatchTests() => Directory.CreateDirectory(_root);
    public void Dispose() { try { Directory.Delete(_root, true); } catch { } }

    private void Touch(params string[] parts)
    {
        var p = Path.Combine(new[] { _root }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, new byte[10]);
    }

    [Fact]
    public void Whole_folder_glob_returns_the_folder_once_not_every_subfolder()
    {
        Touch("Windows.old", "a.bin");
        Touch("Windows.old", "Sub", "b.bin");
        Touch("Windows.old", "Sub", "Deep", "c.bin");

        var folders = Match.GlobFolders(_root, "Windows.old/**/*").ToList();

        Assert.Single(folders);
        Assert.EndsWith("Windows.old", folders[0]);
    }

    [Fact]
    public void Wildcard_folder_glob_returns_each_matching_folder_once()
    {
        Touch("Games", "One", "cache", "x.bin");
        Touch("Games", "One", "cache", "deep", "y.bin");
        Touch("Games", "Two", "cache", "z.bin");

        var folders = Match.GlobFolders(_root, "Games/*/cache/**/*").ToList();

        Assert.Equal(2, folders.Count);
        Assert.All(folders, f => Assert.EndsWith("cache", f));
    }

    [Fact]
    public void Rule_button_field_loads()
    {
        File.WriteAllText(Path.Combine(_root, "r.json"),
            """{"id":"r","title":"x","category":"system","safety":"review","action":"hibernation-off","scanner":"hibernation","button":{"label":"Turn off","note":"n"}}""");
        var actions = new ActionRegistry();
        actions.Register(new HibernationOffAction());
        var scanners = new ScannerRegistry();
        scanners.Register(new HibernationScanner());

        var rule = Assert.Single(RuleLoader.LoadDirectory(_root, actions.Names, scanners.Names));

        Assert.NotNull(rule.Button);
        Assert.Equal("Turn off", rule.Button!.Label);
    }
}

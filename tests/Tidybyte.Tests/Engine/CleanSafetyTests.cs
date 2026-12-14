using System.Diagnostics;
using Tidybyte.App;
using Tidybyte.Engine.Actions;
using Tidybyte.Engine.Fs;
using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Xunit;

namespace Tidybyte.Tests.Engine;

public sealed class CleanSafetyTests : IDisposable
{
    private readonly string _root;

    public CleanSafetyTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "tidybyte-safe-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _root = GuardedFs.RealPath(_root) ?? _root; // expand 8.3 names in %TEMP%
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private static Rule RuleFor(string baseDir, string glob, Safety safety = Safety.Safe) => new(
        Id: "t", Title: "t", Description: null, Glyph: null, Category: "system",
        Safety: safety, Action: "delete-files", Scanner: null,
        Paths: new[] { new PathSpec(baseDir, glob) }, Filters: null,
        RequiresAdmin: false, EnabledByDefault: true);

    private static FindingItem FileItem(string p) => new(p, new FileInfo(p).Length, DateTime.UtcNow, false);

    private string Touch(params string[] parts)
    {
        var p = Path.Combine(new[] { _root }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        File.WriteAllBytes(p, new byte[1024]);
        return p;
    }

    private static bool MakeJunction(string link, string target)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
        { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
        using var p = Process.Start(psi)!;
        p.WaitForExit();
        return p.ExitCode == 0 && Directory.Exists(link);
    }

    [Fact]
    public async Task Deletes_files_and_reports_real_bytes()
    {
        var a = Touch("Cache", "a.bin");
        var b = Touch("Cache", "sub", "b.bin");
        var outcome = await new DeleteFilesAction().ExecuteAsync(
            RuleFor(_root, "Cache/**/*"), new[] { FileItem(a), FileItem(b) }, null, default);

        Assert.Equal(2048, outcome.BytesFreed);
        Assert.Equal(2, outcome.ItemsRemoved);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
    }

    [Fact]
    public async Task Prunes_emptied_subfolders_but_keeps_anchor_folder()
    {
        var a = Touch("Cache", "x", "y", "a.bin");
        await new DeleteFilesAction().ExecuteAsync(
            RuleFor(_root, "Cache/**/*"), new[] { FileItem(a) }, null, default);

        Assert.False(Directory.Exists(Path.Combine(_root, "Cache", "x")));
        Assert.True(Directory.Exists(Path.Combine(_root, "Cache")));
    }

    [Fact]
    public async Task Missing_item_does_not_stop_the_rest_of_the_rule()
    {
        var real = Touch("Cache", "keep-going.bin");
        var ghost = new FindingItem(Path.Combine(_root, "Cache", "gone.bin"), 999, DateTime.UtcNow, false);

        var outcome = await new DeleteFilesAction().ExecuteAsync(
            RuleFor(_root, "Cache/**/*"), new[] { ghost, FileItem(real) }, null, default);

        Assert.Null(outcome.FailureMessage);
        Assert.False(File.Exists(real));
        Assert.Equal(1024, outcome.BytesFreed);
    }

    [Fact]
    public async Task Never_deletes_through_a_junction()
    {
        var outside = Path.Combine(_root, "outside");
        var victim = Path.Combine(outside, "precious.txt");
        Directory.CreateDirectory(outside);
        File.WriteAllText(victim, "keep me");
        Directory.CreateDirectory(Path.Combine(_root, "Cache"));
        var link = Path.Combine(_root, "Cache", "link");
        if (!MakeJunction(link, outside)) return; // junctions unsupported here

        var viaLink = Path.Combine(link, "precious.txt");
        var outcome = await new DeleteFilesAction().ExecuteAsync(
            RuleFor(_root, "Cache/**/*"), new[] { FileItem(viaLink) }, null, default);

        Assert.True(File.Exists(victim));
        Assert.Equal(0, outcome.BytesFreed);
        Assert.Single(outcome.Skipped);
    }

    [Fact]
    public void RealPath_rejects_paths_through_junctions()
    {
        var target = Path.Combine(_root, "t");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "f.txt"), "x");
        var link = Path.Combine(_root, "j");
        if (!MakeJunction(link, target)) return;

        Assert.NotNull(GuardedFs.RealPath(Path.Combine(target, "f.txt")));
        Assert.Null(GuardedFs.RealPath(link));
        Assert.Null(GuardedFs.RealPath(Path.Combine(link, "f.txt")));
    }

    [Fact]
    public void Junction_tests_can_run_here()
    {
        // The junction tests above return early when junctions can't be made; make sure they ran.
        Directory.CreateDirectory(Path.Combine(_root, "jt"));
        Assert.True(MakeJunction(Path.Combine(_root, "jl"), Path.Combine(_root, "jt")));
    }

    [Fact]
    public void TryDelete_refuses_anything_outside_its_root()
    {
        var inside = Touch("Cache", "in.bin");
        var outside = Touch("Other", "out.bin");
        var root = Path.Combine(_root, "Cache");

        Assert.False(GuardedFs.TryDelete(outside, root));
        Assert.True(File.Exists(outside));
        Assert.True(GuardedFs.TryDelete(inside, root));
        Assert.False(File.Exists(inside));
    }

    [Fact]
    public void TryDelete_removes_read_only_files_and_leaves_full_folders()
    {
        var ro = Touch("Cache", "ro.bin");
        File.SetAttributes(ro, FileAttributes.ReadOnly);
        var full = Path.GetDirectoryName(Touch("Cache", "full", "keep.bin"))!;
        var root = Path.Combine(_root, "Cache");

        Assert.True(GuardedFs.TryDelete(ro, root));
        Assert.False(File.Exists(ro));
        Assert.False(GuardedFs.TryDelete(full, root));
        Assert.True(Directory.Exists(full));
    }

    [Fact]
    public void TryDelete_removes_a_junction_itself_not_its_target()
    {
        var target = Path.GetDirectoryName(Touch("Other", "keep.bin"))!;
        Directory.CreateDirectory(Path.Combine(_root, "Cache"));
        var link = Path.Combine(_root, "Cache", "j");
        Assert.True(MakeJunction(link, target));

        Assert.True(GuardedFs.TryDelete(link, Path.Combine(_root, "Cache")));
        Assert.False(Directory.Exists(link));
        Assert.True(File.Exists(Path.Combine(target, "keep.bin")));
    }

    [Fact]
    public void IsWithin_matches_whole_folder_names_only()
    {
        Assert.True(GuardedFs.IsWithin(@"C:\a\b", @"C:\a"));
        Assert.True(GuardedFs.IsWithin(@"C:\a", @"C:\a\"));
        Assert.True(GuardedFs.IsWithin(@"C:\a\b", @"C:\"));
        Assert.False(GuardedFs.IsWithin(@"C:\ab", @"C:\a"));
        Assert.False(GuardedFs.IsWithin(@"D:\a", @"C:\a"));
    }

    [Fact]
    public void Protected_roots_are_refused()
    {
        Assert.True(GuardedFs.IsProtected(@"C:\"));
        Assert.True(GuardedFs.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.True(GuardedFs.IsProtected(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
        Assert.False(GuardedFs.IsProtected(Path.Combine(_root, "Cache")));
    }

    [Fact]
    public async Task Steam_uninstall_never_counts_as_freed()
    {
        // Non-numeric id: nothing is launched, and nothing may be reported as freed.
        var item = new FindingItem("not-an-app", 5_000_000_000, DateTime.UtcNow, false);
        var outcome = await new SteamUninstallAction().ExecuteAsync(
            RuleFor(_root, "**/*"), new[] { item }, null, default);
        Assert.Equal(0, outcome.BytesFreed);
    }

    [Fact]
    public void Subgroup_folder_is_deepest_shared_parent()
    {
        var items = new[]
        {
            new FindingItem(@"C:\A\B\C\one.bin", 1, DateTime.UtcNow, false),
            new FindingItem(@"C:\A\B\D\two.bin", 1, DateTime.UtcNow, false),
        };
        Assert.Equal(@"C:\A\B", Subgroup.CommonFolder(items));
    }
}

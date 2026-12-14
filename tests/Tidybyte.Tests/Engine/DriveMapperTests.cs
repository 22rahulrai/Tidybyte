using System.Diagnostics;
using Tidybyte.Engine.Space;
using Xunit;

namespace Tidybyte.Tests.Engine;

public sealed class DriveMapperTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "tidybyte-map-" + Guid.NewGuid().ToString("N"));

    public DriveMapperTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private void Write(long bytes, params string[] parts)
    {
        var p = Path.Combine(new[] { _root }.Concat(parts).ToArray());
        Directory.CreateDirectory(Path.GetDirectoryName(p)!);
        using var fs = File.Create(p);
        fs.SetLength(bytes);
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
    public void Sizes_roll_up_and_children_are_biggest_first()
    {
        Write(100, "small", "a.bin");
        Write(5_000, "big", "deep", "deeper", "b.bin");
        Write(700, "big", "c.bin");
        Write(30, "loose.bin");
        Directory.CreateDirectory(Path.Combine(_root, "empty"));

        var mapper = new DriveMapper();
        var top = mapper.Map(_root);

        Assert.Equal(5_830, top.Size);
        Assert.Equal(30, top.FileBytes);
        Assert.Equal(new[] { "big", "small", "empty" }, top.Children.Select(c => c.Name));
        Assert.Equal(5_700, top.Children[0].Size);
        Assert.Equal(0, top.Children[2].Size);
        Assert.Equal(4, mapper.FilesSeen);
        Assert.Equal(5_830, mapper.BytesSeen);
        Assert.Equal("loose.bin", Assert.Single(top.TopFiles).Name);
    }

    [Fact]
    public void Wide_and_deep_trees_total_correctly()
    {
        long expected = 0;
        for (var i = 0; i < 30; i++)
            for (var j = 0; j < 4; j++)
            {
                Write(i * 10 + j + 1, $"d{i}", $"e{j}", "x", "f.bin");
                expected += i * 10 + j + 1;
            }

        var top = new DriveMapper().Map(_root);

        Assert.Equal(expected, top.Size);
        Assert.Equal(30, top.Children.Count);
        Assert.True(top.Children.Zip(top.Children.Skip(1)).All(p => p.First.Size >= p.Second.Size));
    }

    [Fact]
    public void Keeps_only_the_largest_files()
    {
        for (var i = 20; i <= 64; i++) Write(i * 1024L * 1024, $"f{i}", "file.bin");

        var mapper = new DriveMapper();
        mapper.Map(_root);
        var big = mapper.BiggestFiles;

        Assert.Equal(40, big.Count);
        Assert.Equal(64L * 1024 * 1024, big[0].Size);
        Assert.Equal(25L * 1024 * 1024, big[^1].Size);
        Assert.All(big, f => Assert.True(f.Size >= 20L * 1024 * 1024));
    }

    [Fact]
    public void Junctions_are_not_followed()
    {
        Write(4_000, "real", "data.bin");
        if (!MakeJunction(Path.Combine(_root, "link"), Path.Combine(_root, "real"))) return;

        var top = new DriveMapper().Map(_root);

        Assert.Equal(4_000, top.Size);
        Assert.DoesNotContain(top.Children, c => c.Name == "link");
    }

    [Fact]
    public void Cancelling_stops_the_walk()
    {
        Write(1, "a", "b.bin");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => new DriveMapper().Map(_root, cts.Token));
    }
}

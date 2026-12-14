using Tidybyte.Engine.Space;
using Xunit;

namespace Tidybyte.Tests.Engine;

public class FolderTreeTests
{
    [Fact]
    public void ExpandOne_measures_simple_tree()
    {
        var root = Path.Combine(Path.GetTempPath(), "tidybyte-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "a"));
            File.WriteAllBytes(Path.Combine(root, "a", "f1.bin"), new byte[1024]);
            File.WriteAllBytes(Path.Combine(root, "top.bin"), new byte[2048]);

            var node = FolderTree.ExpandOne(root);
            Assert.Equal(3072, node.Bytes);
            Assert.Equal(2, node.FileCount);
            Assert.NotNull(node.Children);
            Assert.Single(node.Children!);
            Assert.Equal("a", node.Children![0].Name);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}

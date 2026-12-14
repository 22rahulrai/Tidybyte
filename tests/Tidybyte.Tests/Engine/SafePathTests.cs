using Tidybyte.Engine.Fs;
using Tidybyte.Platform;
using Xunit;

namespace Tidybyte.Tests.Engine;

public class SafePathTests
{
    [Fact]
    public void Windows_root_is_blocked()
        => Assert.False(SafePath.IsAllowed(Env.WinDir));

    [Fact]
    public void Program_Files_is_blocked()
        => Assert.False(SafePath.IsAllowed(Path.Combine(Env.SystemDrive, "Program Files")));

    [Fact]
    public void Documents_is_blocked()
        => Assert.False(SafePath.IsAllowed(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)));

    [Fact]
    public void SystemDrive_root_is_blocked()
        => Assert.False(SafePath.IsAllowed(Env.SystemDrive));

    [Fact]
    public void Public_user_is_blocked()
        => Assert.False(SafePath.IsAllowed(@"C:\Users\Public"));

    [Fact]
    public void WindowsTemp_is_allowed()
        => Assert.True(SafePath.IsAllowed(Path.Combine(Env.WinDir, "Temp")));

    [Fact]
    public void UserTemp_is_allowed()
        => Assert.True(SafePath.IsAllowed(Env.Temp));

    [Fact]
    public void LocalAppData_app_cache_is_allowed()
    {
        var p = Path.Combine(Env.LocalAppData, "Google", "Chrome", "User Data", "Default", "Cache");
        if (!Directory.Exists(p)) return;
        Assert.True(SafePath.IsAllowed(p));
    }
}

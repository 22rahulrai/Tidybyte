using Tidybyte.Engine.Fs;
using Tidybyte.Platform;
using Microsoft.Win32;

namespace Tidybyte.Hosts;

public sealed record SteamApp(string AppId, string Name, long SizeOnDisk, DateTime LastPlayed);

public static class SteamLibrary
{
    public static IReadOnlyList<SteamApp> FindUnplayed(int minAgeDays, DateTime nowUtc, CancellationToken ct)
    {
        var steam = FindSteamRoot();
        if (steam is null) return Array.Empty<SteamApp>();
        var libs = LibraryFolders(steam);
        var apps = new List<SteamApp>();
        foreach (var lib in libs)
        {
            ct.ThrowIfCancellationRequested();
            var acf = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(acf)) continue;
            foreach (var manifest in Enumerate.SafeEnumerateFiles(acf, "appmanifest_*.acf"))
            {
                ct.ThrowIfCancellationRequested();
                var app = ParseManifest(manifest);
                if (app is null) continue;
                var ageDays = (nowUtc - app.LastPlayed).TotalDays;
                if (app.LastPlayed == DateTime.MinValue || ageDays >= minAgeDays)
                    apps.Add(app);
            }
        }
        return apps;
    }

    private static string? FindSteamRoot()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (key?.GetValue("SteamPath") is string p && Directory.Exists(p)) return p;
        }
        catch { }
        var guess = Path.Combine(Env.SystemDrive, "Program Files (x86)", "Steam");
        return Directory.Exists(guess) ? guess : null;
    }

    public static IEnumerable<string> LibraryFolders()
    {
        var steam = FindSteamRoot();
        if (steam is null) yield break;
        foreach (var lib in LibraryFolders(steam)) yield return lib;
    }

    private static IEnumerable<string> LibraryFolders(string steam)
    {
        yield return steam;
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(vdf)) yield break;
        string text;
        try { text = File.ReadAllText(vdf); }
        catch { yield break; }
        foreach (var line in text.Split('\n'))
        {
            var t = line.Trim();
            if (!t.StartsWith("\"path\"", StringComparison.OrdinalIgnoreCase)) continue;
            var parts = t.Split('"');
            if (parts.Length >= 4)
            {
                var p = parts[3].Replace(@"\\", @"\");
                if (Directory.Exists(p)) yield return p;
            }
        }
    }

    private static SteamApp? ParseManifest(string path)
    {
        try
        {
            var text = File.ReadAllText(path);
            string? appId = null, name = null;
            long size = 0; long lastPlayed = 0;
            foreach (var raw in text.Split('\n'))
            {
                var t = raw.Trim();
                if (t.StartsWith("\"appid\"", StringComparison.OrdinalIgnoreCase)) appId = Field(t);
                else if (t.StartsWith("\"name\"", StringComparison.OrdinalIgnoreCase)) name = Field(t);
                else if (t.StartsWith("\"SizeOnDisk\"", StringComparison.OrdinalIgnoreCase))
                    long.TryParse(Field(t), out size);
                else if (t.StartsWith("\"LastPlayed\"", StringComparison.OrdinalIgnoreCase))
                    long.TryParse(Field(t), out lastPlayed);
            }
            if (appId is null) return null;
            var last = lastPlayed > 0 ? DateTimeOffset.FromUnixTimeSeconds(lastPlayed).UtcDateTime : DateTime.MinValue;
            return new SteamApp(appId, name ?? appId, size, last);
        }
        catch { return null; }
    }

    private static string? Field(string line)
    {
        var parts = line.Split('"');
        return parts.Length >= 4 ? parts[3] : null;
    }
}

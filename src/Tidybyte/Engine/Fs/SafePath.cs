using Tidybyte.Platform;

namespace Tidybyte.Engine.Fs;

public static class SafePath
{
    private static readonly HashSet<string> BlockedRoots = BuildBlockedRoots();
    private static readonly HashSet<string> AllowedSystemSubpaths = BuildAllowedSystemSubpaths();
    private static readonly string[] BlockedUserChildren =
    {
        "Documents", "Desktop", "Downloads", "Pictures", "Videos", "Music",
        "source", "OneDrive"
    };

    // Written by scanners running in parallel on the thread pool.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> ScannerExceptions =
        new(StringComparer.OrdinalIgnoreCase);

    public static void AllowScannerException(string scannerName, string path)
    {
        ScannerExceptions.TryAdd(scannerName + "|" + Normalize(path), 0);
    }

    public static bool IsAllowedForScanner(string scannerName, string path)
    {
        if (ScannerExceptions.ContainsKey(scannerName + "|" + Normalize(path))) return true;
        return IsAllowed(path);
    }

    public static bool IsAllowed(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        string full;
        try { full = Path.GetFullPath(path); }
        catch { return false; }
        var norm = Normalize(full);

        if (Drives.IsMappedOrNetwork(full)) return false;

        try
        {
            var attrs = File.GetAttributes(full);
            if ((attrs & FileAttributes.ReparsePoint) != 0) return false;
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { }

        var root = Path.GetPathRoot(full)?.TrimEnd('\\') ?? "";
        if (string.Equals(norm, Normalize(root + "\\"), StringComparison.OrdinalIgnoreCase)) return false;
        if (string.Equals(norm.TrimEnd('\\'), Normalize(root), StringComparison.OrdinalIgnoreCase)) return false;

        foreach (var blocked in BlockedRoots)
        {
            if (!norm.StartsWith(blocked, StringComparison.OrdinalIgnoreCase)) continue;
            var allow = false;
            foreach (var sub in AllowedSystemSubpaths)
            {
                if (norm.Equals(sub, StringComparison.OrdinalIgnoreCase)
                    || norm.StartsWith(sub + "\\", StringComparison.OrdinalIgnoreCase))
                { allow = true; break; }
            }
            if (!allow) return false;
        }

        var up = Env.UserProfile;
        foreach (var child in BlockedUserChildren)
        {
            var guarded = Normalize(Path.Combine(up, child));
            if (norm.Equals(guarded, StringComparison.OrdinalIgnoreCase)) return false;
            if (norm.StartsWith(guarded + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        }

        var publicRoot = Normalize(@"C:\Users\Public");
        var defaultRoot = Normalize(@"C:\Users\Default");
        if (norm.StartsWith(publicRoot, StringComparison.OrdinalIgnoreCase)) return false;
        if (norm.StartsWith(defaultRoot, StringComparison.OrdinalIgnoreCase)) return false;

        return true;
    }

    public static string Normalize(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd('\\'); }
        catch { return path.TrimEnd('\\'); }
    }

    private static HashSet<string> BuildBlockedRoots()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Normalize(Env.WinDir),
            Normalize(Path.Combine(Env.SystemDrive, "Program Files")),
            Normalize(Path.Combine(Env.SystemDrive, "Program Files (x86)")),
            Normalize(Path.Combine(Env.SystemDrive, "ProgramData")),
        };
        return set;
    }

    private static HashSet<string> BuildAllowedSystemSubpaths()
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            Normalize(Path.Combine(Env.WinDir, "Temp")),
            Normalize(Path.Combine(Env.WinDir, "SoftwareDistribution", "Download")),
            Normalize(Path.Combine(Env.WinDir, "SoftwareDistribution", "DataStore", "Logs")),
            Normalize(Path.Combine(Env.WinDir, "Logs")),
            Normalize(Path.Combine(Env.WinDir, "Minidump")),
            Normalize(Path.Combine(Env.WinDir, "Prefetch")),
            Normalize(Path.Combine(Env.WinDir, "ServiceProfiles", "NetworkService", "AppData",
                "Local", "Microsoft", "Windows", "DeliveryOptimization", "Cache")),
            Normalize(Path.Combine(Env.ProgramData, "Microsoft", "Windows", "WER", "ReportArchive")),
            Normalize(Path.Combine(Env.ProgramData, "Microsoft", "Windows", "WER", "ReportQueue")),
        };
        return set;
    }
}

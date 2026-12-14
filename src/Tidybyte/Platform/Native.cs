using System.Diagnostics;

namespace Tidybyte.Platform;

public static class Native
{
    public static async Task<(int exitCode, string stdout, string stderr)> RunAsync(
        string file, string args, CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(file, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException($"start {file} failed");
        var stdout = await p.StandardOutput.ReadToEndAsync(ct);
        var stderr = await p.StandardError.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        return (p.ExitCode, stdout, stderr);
    }

    public static void OpenShell(string target)
    {
        Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
    }

    /// <summary>True when there is something real to show in File Explorer.</summary>
    public static bool CanReveal(string? path) =>
        !string.IsNullOrEmpty(path)
        && (IsRecycleBinMarker(path) || File.Exists(path) || Directory.Exists(path));

    /// <summary>Opens File Explorer: a folder is opened, a file is opened with itself selected.</summary>
    public static void RevealInExplorer(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (IsRecycleBinMarker(path)) OpenShell("shell:RecycleBinFolder");
            else if (File.Exists(path))
                Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose();
            else if (Directory.Exists(path))
                Process.Start("explorer.exe", $"\"{path}\"")?.Dispose();
        }
        catch { /* Explorer refused: nothing useful to report */ }
    }

    private static bool IsRecycleBinMarker(string path) =>
        path.StartsWith("$Recycle.Bin", StringComparison.OrdinalIgnoreCase);

    /// <summary>Names of every running process, taken in one pass (cheap to check many apps against).</summary>
    public static HashSet<string> RunningProcessNames()
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try { names.Add(p.ProcessName); } catch { }
            finally { p.Dispose(); }
        }
        return names;
    }

    /// <summary>Display names of the given apps that appear in <paramref name="running"/>.</summary>
    public static List<string> RunningOf(IEnumerable<(string Process, string Name)> apps, ISet<string> running)
    {
        var names = new List<string>();
        foreach (var (proc, name) in apps)
            if (running.Contains(proc) && !names.Contains(name)) names.Add(name);
        return names;
    }

    public static void RelaunchElevated(string? resumeFile = null)
    {
        var exe = Environment.ProcessPath ?? "";
        if (string.IsNullOrEmpty(exe)) return;
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = true,
            Verb = "runas",
        };
        if (!string.IsNullOrEmpty(resumeFile))
            psi.ArgumentList.Add($"--resume-from={resumeFile}");
        try { Process.Start(psi)?.Dispose(); } catch { }
    }
}

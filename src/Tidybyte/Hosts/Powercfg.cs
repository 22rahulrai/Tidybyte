using System.ComponentModel;
using System.Diagnostics;

namespace Tidybyte.Hosts;

public static class Powercfg
{
    /// <summary>
    /// Turns hibernation off with Windows' own powercfg, which also deletes hiberfil.sys.
    /// Windows shows its admin prompt once (no prompt if Tidybyte already runs as admin).
    /// </summary>
    /// <returns>declined = the user said No to the admin prompt.</returns>
    public static async Task<(bool ok, bool declined, string? msg)> HibernateOffAsync(CancellationToken ct = default)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(
                Path.Combine(Environment.SystemDirectory, "powercfg.exe"), "/hibernate off")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null) return (false, false, "powercfg did not start");
            await p.WaitForExitAsync(ct);
            return p.ExitCode == 0 ? (true, false, null) : (false, false, $"powercfg exit {p.ExitCode}");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return (false, true, null); } // cancelled
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { return (false, false, ex.Message); }
    }
}

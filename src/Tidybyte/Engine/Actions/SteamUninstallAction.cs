using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;
using Tidybyte.Platform;

namespace Tidybyte.Engine.Actions;

/// <summary>
/// Hands each game to Steam's own uninstall dialog. Steam does the removal and the user can
/// still cancel there, so the space is reported as "handed to Steam", never as freed.
/// </summary>
public sealed class SteamUninstallAction : IAction
{
    public string Name => "steam-uninstall";

    public Task<CleanOutcome> ExecuteAsync(Rule rule, IReadOnlyList<FindingItem> items,
        IProgress<CleanProgress>? progress, CancellationToken ct)
    {
        long handedBytes = 0;
        int handed = 0;
        foreach (var item in items)
        {
            ct.ThrowIfCancellationRequested();
            var appId = Path.GetFileName(item.Path);
            if (string.IsNullOrEmpty(appId) || !appId.All(char.IsDigit)) continue;
            Native.OpenShell($"steam://uninstall/{appId}");
            handed++;
            handedBytes += item.Size;
        }
        return Task.FromResult(CleanOutcome.HandedOff(rule.Id, handedBytes, handed));
    }
}

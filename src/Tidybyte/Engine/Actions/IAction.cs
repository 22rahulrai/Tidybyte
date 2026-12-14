using Tidybyte.Engine.Model;
using Tidybyte.Engine.Rules;

namespace Tidybyte.Engine.Actions;

public interface IAction
{
    string Name { get; }

    Task<CleanOutcome> ExecuteAsync(
        Rule rule,
        IReadOnlyList<FindingItem> items,
        IProgress<CleanProgress>? progress,
        CancellationToken ct);
}

public sealed class ActionRegistry
{
    private readonly Dictionary<string, IAction> _map = new(StringComparer.Ordinal);

    public void Register(IAction action) => _map[action.Name] = action;

    public IAction Get(string name) =>
        _map.TryGetValue(name, out var a) ? a : throw new InvalidOperationException($"unknown action '{name}'");

    public ISet<string> Names => new HashSet<string>(_map.Keys, StringComparer.Ordinal);
}

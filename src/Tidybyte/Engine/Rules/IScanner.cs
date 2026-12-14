using Tidybyte.Engine.Model;

namespace Tidybyte.Engine.Rules;

public interface IScanner
{
    string Name { get; }

    Task<Finding> ScanAsync(
        Rule rule,
        ScanContext ctx,
        IProgress<ScanProgress>? progress,
        CancellationToken ct);
}

public sealed class ScannerRegistry
{
    private readonly Dictionary<string, IScanner> _map = new(StringComparer.Ordinal);

    public void Register(IScanner s) => _map[s.Name] = s;
    public IScanner Get(string name) =>
        _map.TryGetValue(name, out var s) ? s : throw new InvalidOperationException($"unknown scanner '{name}'");
    public ISet<string> Names => new HashSet<string>(_map.Keys, StringComparer.Ordinal);
}

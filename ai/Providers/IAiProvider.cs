using WinClear.AiCore.Models;

namespace WinClear.AiCore.Providers;

public interface IAiProvider
{
    string Type { get; }
    Task<string> CompleteAsync(ProviderConfig config, string? apiKey, IReadOnlyList<ChatMessage> messages, CancellationToken ct);
    Task<ProviderTestResult> TestAsync(ProviderConfig config, string? apiKey, CancellationToken ct);
}

/// <summary>Armazenamento de segredos (implementado no desktop com o Windows Credential Manager).</summary>
public interface ISecretStore
{
    string? Get(string name);
    void Set(string name, string secret);
    void Delete(string name);
}

/// <summary>Registro de provedores por tipo. Para adicionar outro provedor, implemente IAiProvider e registre aqui.</summary>
public sealed class ProviderFactory
{
    private readonly Dictionary<string, IAiProvider> _providers = new(StringComparer.OrdinalIgnoreCase);
    public ProviderFactory(IEnumerable<IAiProvider> providers) { foreach (var p in providers) _providers[p.Type] = p; }
    public IAiProvider Get(string type) =>
        _providers.TryGetValue(type, out var p) ? p : throw new AiProviderException("PROVIDER_UNSUPPORTED", $"Tipo de provedor não suportado: {type}");
    public IEnumerable<string> Types => _providers.Keys;
}

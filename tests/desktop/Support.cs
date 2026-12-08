using System.Text.Json;
using WinClear.AiCore.Models;
using WinClear.AiCore.Providers;
using WinClear.AiCore.Services;
using WinClear.AI.Models;
using WinClear.AI.Security;
using WinClear.AI.Services;
using Xunit;

namespace WinClear.Tests;

/// <summary>Só roda no Windows (caminhos, registro, PowerShell).</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Requer Windows."; }
}

public sealed class FakeEngine : IEngine
{
    public List<(string Script, string[] Args)> Calls { get; } = new();
    public Dictionary<string, string> Responses { get; } = new();
    public Task<JsonElement> RunAsync(string script, IReadOnlyList<string> args, Action<int, string>? progress, CancellationToken ct)
    {
        Calls.Add((script, args.ToArray()));
        progress?.Invoke(50, "meio");
        var json = Responses.TryGetValue(script, out var r) ? r : "{\"ok\":true}";
        return Task.FromResult(JsonDocument.Parse(json).RootElement.Clone());
    }
}
public sealed class FakeConfirmer : IConfirmer { public bool Answer = true; public int Calls; public string? LastMessage; public bool Confirm(string t, string m) { Calls++; LastMessage = m; return Answer; } }
public sealed class FakeSecrets : ISecretStore
{
    public Dictionary<string, string> Data = new();
    public string? Get(string n) => Data.GetValueOrDefault(n); public void Set(string n, string s) => Data[n] = s; public void Delete(string n) => Data.Remove(n);
}
public sealed class FakeProvider : IAiProvider
{
    public string Type => "openai-compatible";
    public List<ChatMessage>? LastMessages; public string Reply = "Resposta de teste";
    public Task<string> CompleteAsync(ProviderConfig c, string? k, IReadOnlyList<ChatMessage> m, CancellationToken ct) { LastMessages = m.ToList(); return Task.FromResult(Reply); }
    public Task<ProviderTestResult> TestAsync(ProviderConfig c, string? k, CancellationToken ct) => Task.FromResult(new ProviderTestResult(true, "ok", 1));
}

public sealed class Fixture : IDisposable
{
    public string Dir = Path.Combine(Path.GetTempPath(), "winclear-tests-" + Guid.NewGuid().ToString("N"));
    public FakeEngine Engine = new(); public FakeConfirmer Confirmer = new(); public FakeSecrets Secrets = new(); public FakeProvider Provider = new();
    public SettingsService Settings; public OperationLog Log; public ConfirmationStore Tokens = new(); public Bridge Bridge; public AppActions Actions; public ActionRegistry Registry;

    public Fixture()
    {
        Directory.CreateDirectory(Dir);
        Settings = new SettingsService(Dir); Log = new OperationLog(Dir);
        var factory = new ProviderFactory(new IAiProvider[] { Provider });
        Actions = new AppActions(Engine, Settings, Log, Tokens, Confirmer, Secrets, new AssistantService(factory), Dir, "1.0.0");
        Actions.UseProviders(factory);
        Registry = new ActionRegistry(Log); Actions.RegisterAll(Registry); Bridge = new Bridge(Registry);
    }

    /// <summary>Envia uma mensagem pelo protocolo JSON e devolve a resposta final.</summary>
    public async Task<(JsonElement Final, List<JsonElement> All)> Send(string action, object? @params = null, string id = "t1")
    {
        var all = new List<JsonElement>();
        var msg = JsonSerializer.Serialize(new { id, action, @params });
        await Bridge.HandleAsync(msg, s => { lock (all) all.Add(JsonDocument.Parse(s).RootElement.Clone()); });
        return (all.Last(), all);
    }
    public static bool IsOk(JsonElement r) => r.GetProperty("status").GetString() == "ok";
    public static string Code(JsonElement r) => r.GetProperty("error").GetProperty("code").GetString()!;
    public void Dispose() { try { Directory.Delete(Dir, true); } catch { } }
}

using System.Text.Json;
using WinClear.AI.Models;

namespace WinClear.AI.Services;

/// <summary>Protocolo JSON entre a interface (JavaScript) e o C#. Não conhece WebView2, o que facilita os testes.</summary>
public sealed class Bridge
{
    public const int MaxMessageChars = 200_000;
    private readonly ActionRegistry _registry;
    public Bridge(ActionRegistry registry) { _registry = registry; }

    /// <summary>Processa uma mensagem recebida; 'post' envia JSON de volta (progresso e resultado).</summary>
    public async Task HandleAsync(string json, Action<string> post, CancellationToken ct = default)
    {
        BridgeRequest? req;
        try
        {
            if (json.Length > MaxMessageChars) return;
            req = JsonSerializer.Deserialize<BridgeRequest>(json, Json.Options);
        }
        catch (JsonException) { post(Serialize(BridgeResponse.Fail("", "INVALID_JSON", "Mensagem malformada."))); return; }
        if (req == null) { post(Serialize(BridgeResponse.Fail("", "INVALID_REQUEST", "Mensagem vazia."))); return; }

        if (req.Action == "operation.cancel")   // tratado aqui para não depender de fila
        {
            var target = req.Params is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("targetId", out var t) ? t.GetString() : null;
            var ok = ActionRegistry.IsValidRequestId(target) && _registry.Cancel(target!);
            post(Serialize(BridgeResponse.Ok(req.Id, new { cancelled = ok })));
            return;
        }
        var response = await _registry.DispatchAsync(req, r => post(Serialize(r)), ct).ConfigureAwait(false);
        post(Serialize(response));
    }

    public static string Serialize(BridgeResponse r) => JsonSerializer.Serialize(r, Json.Options);
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinClear.AI.Models;

/// <summary>Mensagem JSON enviada pela interface: { id, action, params }.</summary>
public sealed class BridgeRequest
{
    public string Id { get; set; } = "";
    public string Action { get; set; } = "";
    public JsonElement? Params { get; set; }
}

public sealed record BridgeError(string Code, string Message);

/// <summary>Resposta/evento para a interface. type: "result" | "progress".</summary>
public sealed class BridgeResponse
{
    public string Id { get; set; } = "";
    public string Type { get; set; } = "result";
    public string Status { get; set; } = "ok";          // ok | error
    public object? Result { get; set; }
    public BridgeError? Error { get; set; }
    public int? Percent { get; set; }
    public string? Message { get; set; }

    public static BridgeResponse Ok(string id, object? result) => new() { Id = id, Result = result };
    public static BridgeResponse Fail(string id, string code, string message) => new() { Id = id, Status = "error", Error = new BridgeError(code, message) };
    public static BridgeResponse Progress(string id, int pct, string msg) => new() { Id = id, Type = "progress", Percent = pct, Message = msg };
}

public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };
}

public sealed class AppSettings
{
    public string Theme { get; set; } = "system";          // system | light | dark
    public string Language { get; set; } = "pt-BR";
    public bool StartWithWindows { get; set; }
    public bool Notifications { get; set; } = true;
    public bool CheckUpdates { get; set; }
    public string UpdateFeedUrl { get; set; } = "";
    public bool ShareContextWithAi { get; set; }            // enviar resumo do computador à IA
    public bool AiConsentExternal { get; set; }             // autoriza enviar dados a provedores NÃO locais
    public string ActiveProvider { get; set; } = "";
    public List<WinClear.AiCore.Models.ProviderConfig> Providers { get; set; } = new();
}

public sealed class HistoryEntry
{
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public string Type { get; set; } = "";
    public List<string> Categories { get; set; } = new();
    public long FreedBytes { get; set; }
    public string Result { get; set; } = "";
    public List<string> Errors { get; set; } = new();
}

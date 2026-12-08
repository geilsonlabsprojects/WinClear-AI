namespace WinClear.AiCore.Models;

public sealed record ChatMessage(string Role, string Content);

/// <summary>Configuração de um provedor. A API Key NUNCA faz parte deste modelo (fica no Windows Credential Manager).</summary>
public sealed class ProviderConfig
{
    public string Type { get; set; } = "openai-compatible";
    public string Name { get; set; } = "";
    public string Endpoint { get; set; } = "";
    public string Model { get; set; } = "";
    public double Temperature { get; set; } = 0.3;
    public int MaxTokens { get; set; } = 700;
}

public sealed record SuggestedAction(string Id, string Label);

public sealed record AssistantReply(string Text, IReadOnlyList<SuggestedAction> SuggestedActions);

public sealed record ProviderTestResult(bool Ok, string Message, long LatencyMs);

public sealed class AiProviderException : Exception
{
    public string Code { get; }
    public AiProviderException(string code, string message) : base(message) { Code = code; }
}

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using WinClear.AiCore.Models;
using WinClear.AiCore.Services;

namespace WinClear.AiCore.Providers;

/// <summary>Provedor para APIs no padrão OpenAI (/chat/completions): OpenAI, OpenRouter, Ollama, LM Studio, etc.</summary>
public sealed class OpenAiCompatibleProvider : IAiProvider
{
    private readonly HttpClient _http;
    public string Type => "openai-compatible";

    public OpenAiCompatibleProvider(HttpClient http) { _http = http; }

    public static Uri BuildUri(string endpoint)
    {
        if (!Uri.TryCreate(endpoint?.Trim(), UriKind.Absolute, out var uri))
            throw new AiProviderException("INVALID_ENDPOINT", "Endpoint inválido.");
        var local = PrivacyPolicy.IsLoopback(uri);
        if (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && local))
            throw new AiProviderException("INVALID_ENDPOINT", "Use HTTPS (HTTP só é aceito para endereços locais).");
        if (!string.IsNullOrEmpty(uri.UserInfo))
            throw new AiProviderException("INVALID_ENDPOINT", "O endpoint não pode conter usuário/senha.");
        var s = uri.ToString().TrimEnd('/');
        if (!s.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)) s += "/chat/completions";
        return new Uri(s);
    }

    public async Task<string> CompleteAsync(ProviderConfig config, string? apiKey, IReadOnlyList<ChatMessage> messages, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.Model)) throw new AiProviderException("INVALID_CONFIG", "Modelo não configurado.");
        var uri = BuildUri(config.Endpoint);
        var payload = JsonSerializer.Serialize(new
        {
            model = config.Model,
            messages = messages.Select(m => new { role = m.Role, content = m.Content }),
            temperature = Math.Clamp(config.Temperature, 0, 2),
            max_tokens = Math.Clamp(config.MaxTokens, 16, 8000)
        });
        using var req = new HttpRequestMessage(HttpMethod.Post, uri) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        if (!string.IsNullOrWhiteSpace(apiKey)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(90));
        HttpResponseMessage resp;
        try { resp = await _http.SendAsync(req, cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new AiProviderException("TIMEOUT", "O provedor não respondeu a tempo."); }
        catch (HttpRequestException ex) { throw new AiProviderException("NETWORK", "Falha de conexão com o provedor: " + ex.Message); }
        using (resp)
        {
            var body = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new AiProviderException("HTTP_" + (int)resp.StatusCode, $"O provedor retornou {(int)resp.StatusCode}. {Redactor.Scrub(Truncate(body, 300))}");
            try
            {
                using var doc = JsonDocument.Parse(body);
                var content = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
                return content ?? "";
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
            {
                throw new AiProviderException("BAD_RESPONSE", "Resposta do provedor em formato inesperado.");
            }
        }
    }

    public async Task<ProviderTestResult> TestAsync(ProviderConfig config, string? apiKey, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var probe = new ProviderConfig { Endpoint = config.Endpoint, Model = config.Model, Temperature = 0, MaxTokens = 16 };
            await CompleteAsync(probe, apiKey, new[] { new ChatMessage("user", "Responda apenas: ok") }, ct).ConfigureAwait(false);
            return new ProviderTestResult(true, "Conexão realizada com sucesso.", sw.ElapsedMilliseconds);
        }
        catch (AiProviderException ex) { return new ProviderTestResult(false, ex.Message, sw.ElapsedMilliseconds); }
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";
}

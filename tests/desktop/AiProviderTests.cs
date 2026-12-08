using System.Net;
using System.Text;
using WinClear.AiCore.Models;
using WinClear.AiCore.Providers;
using Xunit;

namespace WinClear.Tests;

public class AiProviderTests
{
    private sealed class Stub : HttpMessageHandler
    {
        public HttpRequestMessage? Last; public string? LastBody; public HttpStatusCode Status = HttpStatusCode.OK; public string Body = "{\"choices\":[{\"message\":{\"content\":\"olá\"}}]}";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        { Last = r; LastBody = r.Content == null ? null : await r.Content.ReadAsStringAsync(ct); return new HttpResponseMessage(Status) { Content = new StringContent(Body, Encoding.UTF8, "application/json") }; }
    }
    private static ProviderConfig Cfg(string ep = "https://api.exemplo.com/v1") => new() { Name = "t", Endpoint = ep, Model = "m" };

    [Fact] public async Task Complete_ParsesContent_AndSendsBearer()
    {
        var s = new Stub(); var p = new OpenAiCompatibleProvider(new HttpClient(s));
        var r = await p.CompleteAsync(Cfg(), "chave-123456", new[] { new ChatMessage("user", "oi") }, default);
        Assert.Equal("olá", r); Assert.Equal("https://api.exemplo.com/v1/chat/completions", s.Last!.RequestUri!.ToString());
        Assert.Equal("Bearer", s.Last.Headers.Authorization!.Scheme); Assert.Contains("\"model\":\"m\"", s.LastBody!);
    }
    [Fact] public async Task HttpError_IsMappedAndKeyIsScrubbed()
    {
        var s = new Stub { Status = HttpStatusCode.Unauthorized, Body = "{\"error\":\"invalid api_key=sk-SEGREDO12345678\"}" };
        var ex = await Assert.ThrowsAsync<AiProviderException>(() => new OpenAiCompatibleProvider(new HttpClient(s)).CompleteAsync(Cfg(), "k", new[] { new ChatMessage("user", "x") }, default));
        Assert.Equal("HTTP_401", ex.Code); Assert.DoesNotContain("SEGREDO12345678", ex.Message);
    }
    [Fact] public async Task BadResponse_IsHandled()
    { var s = new Stub { Body = "{\"x\":1}" }; var ex = await Assert.ThrowsAsync<AiProviderException>(() => new OpenAiCompatibleProvider(new HttpClient(s)).CompleteAsync(Cfg(), null, new[] { new ChatMessage("user", "x") }, default)); Assert.Equal("BAD_RESPONSE", ex.Code); }
    [Fact] public void Endpoint_Rules()
    {
        Assert.Equal("http://localhost:11434/v1/chat/completions", OpenAiCompatibleProvider.BuildUri("http://localhost:11434/v1/").ToString());
        Assert.Throws<AiProviderException>(() => OpenAiCompatibleProvider.BuildUri("http://exemplo.com/v1"));
        Assert.Throws<AiProviderException>(() => OpenAiCompatibleProvider.BuildUri("https://user:pass@exemplo.com/v1"));
        Assert.Throws<AiProviderException>(() => OpenAiCompatibleProvider.BuildUri("não é url"));
    }
    [Fact] public async Task Test_ReportsFailureWithoutThrowing()
    { var s = new Stub { Status = HttpStatusCode.InternalServerError }; var r = await new OpenAiCompatibleProvider(new HttpClient(s)).TestAsync(Cfg(), null, default); Assert.False(r.Ok); }
}

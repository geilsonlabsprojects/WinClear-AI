using System.Net;
using System.Text.RegularExpressions;

namespace WinClear.AiCore.Services;

public static class PrivacyPolicy
{
    /// <summary>Endereços locais (localhost / loopback) mantêm os dados no computador.</summary>
    public static bool IsLoopback(Uri uri)
    {
        if (uri.IsLoopback) return true;
        return IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && IPAddress.IsLoopback(ip);
    }

    public static bool IsLocalEndpoint(string endpoint) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var u) && IsLoopback(u);
}

/// <summary>Remove segredos de textos antes de registrar em log ou exibir.</summary>
public static class Redactor
{
    private static readonly Regex Secrets = new(
        @"(?i)(bearer\s+[A-Za-z0-9._\-]{8,}|sk-[A-Za-z0-9_\-]{8,}|(api[_-]?key|authorization|token|secret)\s*[""':= ]+\s*[""']?[A-Za-z0-9._\-]{8,})",
        RegexOptions.Compiled);
    public static string Scrub(string? text) => string.IsNullOrEmpty(text) ? "" : Secrets.Replace(text, "[segredo removido]");
}

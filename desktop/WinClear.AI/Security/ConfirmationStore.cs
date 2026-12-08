using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace WinClear.AI.Security;

/// <summary>Tokens de uso único emitidos pela pré-visualização. Garantem que a execução só ocorra sobre o que foi pré-visualizado.</summary>
public sealed class ConfirmationStore
{
    private readonly ConcurrentDictionary<string, (string Action, string Payload, DateTime Expires)> _tokens = new();
    private readonly Func<DateTime> _now;
    public ConfirmationStore(Func<DateTime>? now = null) { _now = now ?? (() => DateTime.UtcNow); }

    public string Issue(string action, string payload, TimeSpan? ttl = null)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        _tokens[token] = (action, payload, _now() + (ttl ?? TimeSpan.FromMinutes(10)));
        return token;
    }

    public bool Consume(string? token, string action, string payload)
    {
        if (string.IsNullOrEmpty(token) || !_tokens.TryRemove(token, out var t)) return false;
        return t.Action == action && t.Payload == payload && t.Expires >= _now();
    }
}

/// <summary>Confirmação nativa fora da interface web: nem JavaScript nem a IA conseguem respondê-la.</summary>
public interface IConfirmer { bool Confirm(string title, string message); }

public sealed class UserDeclinedException : Exception { public UserDeclinedException() : base("Operação cancelada pelo usuário.") { } }

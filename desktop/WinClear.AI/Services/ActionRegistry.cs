using System.Collections.Concurrent;
using System.Security;
using System.Text.Json;
using System.Text.RegularExpressions;
using WinClear.AiCore.Models;
using WinClear.AI.Models;
using WinClear.AI.Security;

namespace WinClear.AI.Services;

public sealed class ActionContext
{
    public string RequestId { get; init; } = "";
    public JsonElement? Params { get; init; }
    public CancellationToken Ct { get; init; }
    public Action<int, string> Progress { get; init; } = (_, _) => { };

    public string? Str(string name) => Params is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    public bool Bool(string name, bool def = false) => Params is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : def;
    public double? Num(string name) => Params is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
    public List<string> StrArray(string name)
    {
        var list = new List<string>();
        if (Params is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array)
            foreach (var i in v.EnumerateArray()) if (i.ValueKind == JsonValueKind.String) list.Add(i.GetString()!);
        return list;
    }
}

/// <summary>Uma ação registrada. Validate devolve uma mensagem de erro ou null quando os parâmetros são aceitáveis.</summary>
public sealed record ActionDef(string Name, Func<ActionContext, string?> Validate, Func<ActionContext, Task<object?>> Handler);

/// <summary>Despacha apenas ações registradas. Qualquer outro nome é rejeitado.</summary>
public sealed class ActionRegistry
{
    private static readonly Regex NameRx = new(@"^[a-z]+\.[A-Za-z]+$", RegexOptions.Compiled);
    private static readonly Regex IdRx = new(@"^[A-Za-z0-9_-]{1,64}$", RegexOptions.Compiled);
    private readonly Dictionary<string, ActionDef> _actions = new();
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _running = new();
    private readonly OperationLog? _log;

    public ActionRegistry(OperationLog? log = null) { _log = log; }
    public IEnumerable<string> Names => _actions.Keys;
    public static bool IsValidRequestId(string? id) => id != null && IdRx.IsMatch(id);

    public void Register(string name, Func<ActionContext, Task<object?>> handler, Func<ActionContext, string?>? validate = null)
    {
        if (!NameRx.IsMatch(name)) throw new ArgumentException("Nome de ação inválido: " + name);
        _actions[name] = new ActionDef(name, validate ?? (_ => null), handler);
    }

    public bool Cancel(string requestId)
    {
        if (_running.TryGetValue(requestId, out var cts)) { cts.Cancel(); return true; }
        return false;
    }

    public async Task<BridgeResponse> DispatchAsync(BridgeRequest req, Action<BridgeResponse> emit, CancellationToken appCt = default)
    {
        if (!IsValidRequestId(req.Id)) return BridgeResponse.Fail("", "INVALID_REQUEST", "Identificador de requisição inválido.");
        if (string.IsNullOrEmpty(req.Action) || !NameRx.IsMatch(req.Action) || !_actions.TryGetValue(req.Action, out var def))
            return BridgeResponse.Fail(req.Id, "UNKNOWN_ACTION", "Ação não reconhecida.");

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(appCt);
        _running[req.Id] = cts;
        try
        {
            var ctx = new ActionContext { RequestId = req.Id, Params = req.Params, Ct = cts.Token, Progress = (p, m) => emit(BridgeResponse.Progress(req.Id, p, m)) };
            var invalid = def.Validate(ctx);
            if (invalid != null) return BridgeResponse.Fail(req.Id, "INVALID_PARAMS", invalid);
            var result = await def.Handler(ctx).ConfigureAwait(false);
            return BridgeResponse.Ok(req.Id, result);
        }
        catch (UserDeclinedException) { return BridgeResponse.Fail(req.Id, "DECLINED", "Operação cancelada pelo usuário."); }
        catch (OperationCanceledException) { return BridgeResponse.Fail(req.Id, "CANCELLED", "Operação cancelada."); }
        catch (SecurityException ex) { _log?.Error($"[{req.Action}] bloqueado: {ex.Message}"); return BridgeResponse.Fail(req.Id, "SECURITY_BLOCKED", ex.Message); }
        catch (EngineException ex) { _log?.Error($"[{req.Action}] {ex.Code}: {ex.Message}"); return BridgeResponse.Fail(req.Id, ex.Code, ex.Message); }
        catch (AiProviderException ex) { _log?.Error($"[{req.Action}] {ex.Code}: {ex.Message}"); return BridgeResponse.Fail(req.Id, ex.Code, ex.Message); }
        catch (UnauthorizedAccessException ex) { return BridgeResponse.Fail(req.Id, "ACCESS_DENIED", "Permissão insuficiente: " + ex.Message); }
        catch (Exception ex) { _log?.Error($"[{req.Action}] {ex}"); return BridgeResponse.Fail(req.Id, "INTERNAL_ERROR", "Erro interno: " + ex.Message); }
        finally { _running.TryRemove(req.Id, out _); }
    }
}

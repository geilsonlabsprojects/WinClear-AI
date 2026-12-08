using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace WinClear.AI.Services;

public sealed class EngineException : Exception
{
    public string Code { get; }
    public EngineException(string code, string message) : base(message) { Code = code; }
}

public interface IEngine
{
    Task<JsonElement> RunAsync(string script, IReadOnlyList<string> args, Action<int, string>? progress, CancellationToken ct);
}

/// <summary>
/// Executa scripts PowerShell do motor. Somente scripts da lista fixa; argumentos vão em ArgumentList
/// (um item por argumento, sem concatenar texto em linha de comando). A política de execução é aplicada
/// só ao processo filho (-ExecutionPolicy Bypass) e não altera nenhuma política global do Windows.
/// </summary>
public sealed class EngineRunner : IEngine
{
    public static readonly IReadOnlySet<string> AllowedScripts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "System-Information.ps1", "Analyze-TemporaryFiles.ps1", "Clean-TemporaryFiles.ps1",
        "Scan-Storage.ps1", "Analyze-Applications.ps1", "Manage-Startup.ps1"
    };

    private readonly string _engineDir;
    private readonly TimeSpan _timeout;
    public EngineRunner(string engineDir, TimeSpan? timeout = null) { _engineDir = engineDir; _timeout = timeout ?? TimeSpan.FromMinutes(10); }

    public async Task<JsonElement> RunAsync(string script, IReadOnlyList<string> args, Action<int, string>? progress, CancellationToken ct)
    {
        if (!AllowedScripts.Contains(script)) throw new EngineException("SCRIPT_NOT_ALLOWED", "Script não autorizado.");
        var path = Path.Combine(_engineDir, script);
        if (!File.Exists(path)) throw new EngineException("SCRIPT_MISSING", "Script do motor não encontrado: " + script);

        var psi = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", path }) psi.ArgumentList.Add(a);
        foreach (var a in args) psi.ArgumentList.Add(a);

        using var proc = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        proc.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data == null || !e.Data.StartsWith("PROGRESS|", StringComparison.Ordinal)) return;
            var p = e.Data.Split('|', 3);
            if (p.Length == 3 && int.TryParse(p[1], out var pct)) progress?.Invoke(Math.Clamp(pct, 0, 100), p[2]);
        };
        try { proc.Start(); }
        catch (Exception ex) { throw new EngineException("ENGINE_START_FAILED", "Não foi possível iniciar o PowerShell: " + ex.Message); }
        proc.BeginOutputReadLine(); proc.BeginErrorReadLine();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(_timeout);
        try { await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            try { proc.Kill(true); } catch { }
            if (ct.IsCancellationRequested) throw;
            throw new EngineException("TIMEOUT", "A operação demorou demais e foi interrompida.");
        }
        proc.WaitForExit(); // garante o esvaziamento dos buffers assíncronos

        var text = stdout.ToString().Trim();
        JsonElement root;
        try { using var doc = JsonDocument.Parse(text); root = doc.RootElement.Clone(); }
        catch (JsonException) { throw new EngineException("ENGINE_BAD_OUTPUT", "Saída inesperada do motor (código " + proc.ExitCode + ")."); }
        if (root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False)
        {
            var err = root.TryGetProperty("error", out var e) ? e : default;
            var code = err.ValueKind == JsonValueKind.Object && err.TryGetProperty("code", out var c) ? c.GetString() : "ENGINE_ERROR";
            var msg = err.ValueKind == JsonValueKind.Object && err.TryGetProperty("message", out var m) ? m.GetString() : "Erro no motor.";
            throw new EngineException(code ?? "ENGINE_ERROR", msg ?? "Erro no motor.");
        }
        return root;
    }
}

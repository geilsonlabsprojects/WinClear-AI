using System.Text.Json;
using WinClear.AiCore.Services;
using WinClear.AI.Models;

namespace WinClear.AI.Services;

/// <summary>Histórico de operações (history.jsonl) e log de erros (app.log). Segredos são removidos antes de gravar.</summary>
public sealed class OperationLog
{
    private readonly string _dir;
    private readonly object _lock = new();
    public OperationLog(string directory) { _dir = directory; Directory.CreateDirectory(_dir); }
    private string HistoryPath => Path.Combine(_dir, "history.jsonl");
    private string ErrorPath => Path.Combine(_dir, "app.log");

    public void Append(HistoryEntry e)
    {
        e.Errors = e.Errors.Select(x => Redactor.Scrub(x)).ToList();
        e.Result = Redactor.Scrub(e.Result);
        var line = JsonSerializer.Serialize(e, Json.Options);
        lock (_lock) File.AppendAllText(HistoryPath, line + Environment.NewLine);
    }

    public IReadOnlyList<HistoryEntry> Read(int limit = 200)
    {
        lock (_lock)
        {
            if (!File.Exists(HistoryPath)) return Array.Empty<HistoryEntry>();
            var list = new List<HistoryEntry>();
            foreach (var l in File.ReadLines(HistoryPath))
            {
                try { var e = JsonSerializer.Deserialize<HistoryEntry>(l, Json.Options); if (e != null) list.Add(e); } catch (JsonException) { }
            }
            list.Reverse();
            return list.Take(Math.Clamp(limit, 1, 1000)).ToList();
        }
    }

    public void Clear() { lock (_lock) { if (File.Exists(HistoryPath)) File.Delete(HistoryPath); } }

    public void Error(string message)
    {
        try { lock (_lock) File.AppendAllText(ErrorPath, $"{DateTime.Now:O} {Redactor.Scrub(message)}{Environment.NewLine}"); } catch { }
    }
}

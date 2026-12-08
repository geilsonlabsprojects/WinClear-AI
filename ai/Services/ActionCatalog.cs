using System.Text.Json;
using System.Text.RegularExpressions;
using WinClear.AiCore.Models;

namespace WinClear.AiCore.Services;

/// <summary>
/// Catálogo FECHADO de ações que o assistente pode sugerir. São apenas atalhos de navegação/análise
/// somente-leitura. Nenhuma ação destrutiva está aqui: apagar algo exige o fluxo de limpeza com
/// pré-visualização e confirmação nativa. A IA nunca executa nada por conta própria.
/// </summary>
public static class ActionCatalog
{
    public static readonly IReadOnlyDictionary<string, string> Actions = new Dictionary<string, string>
    {
        ["run-analysis"] = "Analisar computador",
        ["open-cleanup"] = "Abrir Limpeza inteligente",
        ["open-storage"] = "Abrir Análise de armazenamento",
        ["open-apps"] = "Abrir Aplicativos instalados",
        ["open-startup"] = "Abrir Inicialização do Windows",
        ["open-history"] = "Abrir Histórico",
    };

    private static readonly Regex Block = new(@"```winclear-actions\s*(?<json>.*?)```", RegexOptions.Singleline | RegexOptions.Compiled);

    /// <summary>Extrai o bloco de ações do texto, mantendo apenas IDs do catálogo.</summary>
    public static (string Text, IReadOnlyList<SuggestedAction> Actions) Parse(string raw)
    {
        var list = new List<SuggestedAction>();
        foreach (Match m in Block.Matches(raw))
        {
            try
            {
                var ids = JsonSerializer.Deserialize<List<string>>(m.Groups["json"].Value.Trim()) ?? new();
                foreach (var id in ids)
                    if (Actions.TryGetValue(id, out var label) && list.All(a => a.Id != id)) list.Add(new SuggestedAction(id, label));
            }
            catch (JsonException) { /* bloco malformado é ignorado */ }
        }
        return (Block.Replace(raw, "").Trim(), list);
    }
}

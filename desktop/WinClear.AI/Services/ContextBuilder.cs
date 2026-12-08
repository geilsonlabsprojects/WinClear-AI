using System.Text.Json;
using WinClear.AI.Models;

namespace WinClear.AI.Services;

/// <summary>Monta o resumo ENXUTO e anonimizado enviado à IA (somente com autorização). Sem nome do computador e sem o nome do usuário nos caminhos.</summary>
public static class ContextBuilder
{
    public static string? Build(IReadOnlyDictionary<string, JsonElement> cache, string userHome)
    {
        var o = new Dictionary<string, object?>();
        if (cache.TryGetValue("system", out var s))
        {
            var w = Obj(s, "windows"); var d = Obj(s, "drive"); var c = Obj(s, "cpu");
            o["sistema"] = new { windows = Str(w, "caption"), versao = Str(w, "version"), processador = Str(c, "name"), ramBytes = Lng(s, "ramBytes"),
                                 disco = new { total = Lng(d, "totalBytes"), livre = Lng(d, "freeBytes"), usado = Lng(d, "usedBytes") } };
        }
        if (cache.TryGetValue("temp", out var t))
            o["limpeza"] = new { analisadoEm = Str(t, "scannedAt"), categorias = Arr(t, "categories").Select(c => new { id = Str(c, "id"), nome = Str(c, "name"), arquivos = Lng(c, "fileCount"), tamanho = Lng(c, "sizeBytes"), recuperavel = Lng(c, "reclaimableBytes"), risco = Str(c, "risk") }) };
        if (cache.TryGetValue("storage", out var st))
            o["armazenamento"] = new
            {
                escopo = Str(st, "scope"), parcial = st.TryGetProperty("partial", out var pp) && pp.ValueKind == JsonValueKind.True,
                pastas = Arr(st, "folders").Take(10).Select(f => new { nome = Str(f, "name"), tamanho = Lng(f, "sizeBytes"), funcao = Str(f, "purpose") }),
                maioresArquivos = Arr(st, "largeFiles").Take(5).Select(f => new { caminho = Redact(Str(f, "path"), userHome), tamanho = Lng(f, "sizeBytes") })
            };
        if (cache.TryGetValue("apps", out var ap))
            o["aplicativos"] = new { total = Lng(ap, "count"), maioresPorTamanho = Arr(ap, "apps").Where(a => Lng(a, "sizeBytes") > 0).OrderByDescending(a => Lng(a, "sizeBytes")).Take(10).Select(a => new { nome = Str(a, "name"), fabricante = Str(a, "publisher"), tamanho = Lng(a, "sizeBytes") }) };
        if (cache.TryGetValue("startup", out var su))
            o["inicializacao"] = Arr(su, "items").Take(30).Select(i => new { nome = Str(i, "name"), estado = Str(i, "state") });
        return o.Count == 0 ? null : JsonSerializer.Serialize(o, Json.Options);
    }

    public static string Redact(string? s, string home) =>
        string.IsNullOrEmpty(s) ? "" : (string.IsNullOrEmpty(home) ? s : s.Replace(home, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase));

    internal static JsonElement Obj(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) ? v : default;
    internal static string? Str(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    internal static long Lng(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var l) ? l : 0;
    internal static IEnumerable<JsonElement> Arr(JsonElement e, string p) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();
}

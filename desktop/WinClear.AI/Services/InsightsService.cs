using System.Globalization;
using System.Text.Json;

namespace WinClear.AI.Services;

public sealed record Insight(string Severity, string Title, string Text, string Route);

/// <summary>Recomendações geradas por regras a partir dos dados REAIS já coletados (funciona sem IA). Nada é inventado: sem dado, sem recomendação.</summary>
public static class InsightsService
{
    public static string Fmt(long b)
    {
        if (b < 1024) return b + " B";
        double v = b; string[] u = { "KB", "MB", "GB", "TB" }; int i = -1;
        do { v /= 1024; i++; } while (v >= 1024 && i < u.Length - 1);
        return (v >= 100 ? v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.0", CultureInfo.InvariantCulture)).Replace('.', ',') + " " + u[i];
    }

    public static List<Insight> Build(IReadOnlyDictionary<string, JsonElement> cache)
    {
        var list = new List<Insight>();
        const long MB = 1024L * 1024, GB = 1024L * MB;

        if (cache.TryGetValue("system", out var s))
        {
            var d = ContextBuilder.Obj(s, "drive"); long total = ContextBuilder.Lng(d, "totalBytes"), free = ContextBuilder.Lng(d, "freeBytes");
            if (total > 0)
            {
                double pct = (double)free / total * 100; var letter = ContextBuilder.Str(d, "letter") ?? "C:";
                var txt = $"Restam {Fmt(free)} de {Fmt(total)} ({pct:0}%) na unidade {letter}.";
                if (pct < 10) list.Add(new("critical", "Pouco espaço livre", txt + " Abaixo de 10% o Windows pode ficar lento e falhar em atualizações.", "cleanup"));
                else if (pct < 20) list.Add(new("warning", "Espaço livre em queda", txt + " Vale revisar a limpeza.", "cleanup"));
                else list.Add(new("ok", "Espaço livre saudável", txt, "overview"));
            }
        }

        if (cache.TryGetValue("temp", out var t))
        {
            long rec = 0, recycle = 0, dlSize = 0, dlCount = 0; int n = 0;
            foreach (var c in ContextBuilder.Arr(t, "categories"))
            {
                var id = ContextBuilder.Str(c, "id"); var r = ContextBuilder.Lng(c, "reclaimableBytes");
                var cleanable = c.TryGetProperty("cleanable", out var cl) && cl.ValueKind == JsonValueKind.True;
                if (cleanable && r > 0) { rec += r; n++; }
                if (id == "recycle") recycle = ContextBuilder.Lng(c, "sizeBytes");
                if (id == "downloads-large") { dlCount = ContextBuilder.Lng(c, "fileCount"); dlSize = ContextBuilder.Lng(c, "sizeBytes"); }
            }
            if (rec >= 100 * MB) list.Add(new("info", "Espaço que pode ser recuperado", $"{Fmt(rec)} em {n} categoria(s) podem ser avaliados para limpeza. Revise os arquivos antes de confirmar.", "cleanup"));
            else list.Add(new("ok", "Pouco lixo temporário", $"Foram identificados apenas {Fmt(rec)} recuperáveis nas categorias de limpeza.", "cleanup"));
            if (recycle >= 500 * MB) list.Add(new("info", "Lixeira volumosa", $"A Lixeira ocupa {Fmt(recycle)}. Confira o conteúdo antes de esvaziar: é irreversível.", "cleanup"));
            if (dlCount > 0) list.Add(new("warning", "Arquivos grandes em Downloads", $"{dlCount} arquivo(s) acima de 100 MB somam {Fmt(dlSize)}. Nada é apagado automaticamente; você escolhe o que enviar à Lixeira.", "cleanup"));
        }

        if (cache.TryGetValue("storage", out var st))
        {
            var folders = ContextBuilder.Arr(st, "folders").ToList(); long sum = folders.Sum(f => ContextBuilder.Lng(f, "sizeBytes"));
            if (sum > 0 && folders.Count > 0)
            {
                var top = folders.OrderByDescending(f => ContextBuilder.Lng(f, "sizeBytes")).First(); long sz = ContextBuilder.Lng(top, "sizeBytes"); double share = (double)sz / sum * 100;
                if (share >= 35)
                    list.Add(new("info", "Uma pasta concentra o uso", $"\"{ContextBuilder.Str(top, "name")}\" ocupa {Fmt(sz)} ({share:0}% do que foi medido). {ContextBuilder.Str(top, "purpose")}".Trim(), "storage"));
            }
        }

        if (cache.TryGetValue("apps", out var ap))
        {
            var big = ContextBuilder.Arr(ap, "apps").Where(a => ContextBuilder.Lng(a, "sizeBytes") >= 2 * GB).OrderByDescending(a => ContextBuilder.Lng(a, "sizeBytes")).Take(3).ToList();
            if (big.Count > 0)
                list.Add(new("info", "Aplicativos grandes", string.Join("; ", big.Select(a => $"{ContextBuilder.Str(a, "name")} ({Fmt(ContextBuilder.Lng(a, "sizeBytes"))}, estimado pelo instalador)")) + ". Desinstale apenas o que não usa mais.", "apps"));
        }

        if (cache.TryGetValue("startup", out var su))
        {
            int enabled = ContextBuilder.Arr(su, "items").Count(i => ContextBuilder.Str(i, "state") == "Habilitado" && !(i.TryGetProperty("protected", out var p) && p.ValueKind == JsonValueKind.True));
            if (enabled >= 8) list.Add(new("info", "Muitos programas na inicialização", $"{enabled} programas iniciam com o Windows. Desabilitar os desnecessários pode acelerar a inicialização e é reversível.", "startup"));
        }

        if (list.Count == 0) list.Add(new("info", "Ainda sem dados", "Clique em \"Analisar computador\" na Visão geral para gerar recomendações baseadas no seu PC.", "overview"));
        var rank = new Dictionary<string, int> { ["critical"] = 0, ["warning"] = 1, ["info"] = 2, ["ok"] = 3 };
        return list.OrderBy(i => rank.GetValueOrDefault(i.Severity, 9)).ToList();
    }
}

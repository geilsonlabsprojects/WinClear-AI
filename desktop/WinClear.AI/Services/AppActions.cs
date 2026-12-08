using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.VisualBasic.FileIO;
using WinClear.AiCore.Models;
using WinClear.AiCore.Providers;
using WinClear.AiCore.Services;
using WinClear.AI.Models;
using WinClear.AI.Security;

namespace WinClear.AI.Services;

/// <summary>Catálogo de ações que a interface pode pedir. Cada uma valida entradas; as destrutivas exigem confirmação nativa.</summary>
public sealed class AppActions
{
    private static readonly Regex CategoryRx = new(@"^[a-z0-9-]{1,40}$", RegexOptions.Compiled);
    private static readonly Regex AppIdRx = new(@"^(HKLM64|HKLM32|HKCU)\|[^\\/\r\n]{1,200}$", RegexOptions.Compiled);
    private static readonly Regex StartupIdRx = new(@"^(HKCU-Run|HKLM-Run|HKLM-Run32|HKCU-Folder|HKLM-Folder)\|[^\\/:*?""<>|\r\n]{1,200}$", RegexOptions.Compiled);
    private static readonly Regex ProviderNameRx = new(@"^[\p{L}\p{N} ._-]{1,40}$", RegexOptions.Compiled);
    private static readonly HashSet<string> BlockedLaunchers = new(StringComparer.OrdinalIgnoreCase) { "cmd.exe", "powershell.exe", "pwsh.exe", "wscript.exe", "cscript.exe", "mshta.exe" };
    private static readonly Dictionary<string, string> CategoryNames = new()
    {
        ["temp-user"] = "Arquivos temporários do usuário", ["temp-windows"] = "Arquivos temporários do Windows", ["thumbs"] = "Cache de miniaturas",
        ["recycle"] = "Lixeira", ["cache-chrome"] = "Cache do Chrome", ["cache-edge"] = "Cache do Edge", ["cache-firefox"] = "Cache do Firefox"
    };

    private readonly IEngine _engine; private readonly SettingsService _settings; private readonly OperationLog _log;
    private readonly ConfirmationStore _tokens; private readonly IConfirmer _confirmer; private readonly ISecretStore _secrets;
    private readonly AssistantService _assistant; private readonly string _dataDir; private readonly string _version;
    private readonly ConcurrentDictionary<string, JsonElement> _cache = new();

    public AppActions(IEngine engine, SettingsService settings, OperationLog log, ConfirmationStore tokens, IConfirmer confirmer,
                      ISecretStore secrets, AssistantService assistant, string dataDir, string version)
    { _engine = engine; _settings = settings; _log = log; _tokens = tokens; _confirmer = confirmer; _secrets = secrets; _assistant = assistant; _dataDir = dataDir; _version = version; }

    private static string Downloads => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");

    public void RegisterAll(ActionRegistry r)
    {
        r.Register("system.info", async c => Cache("system", await _engine.RunAsync("System-Information.ps1", Array.Empty<string>(), c.Progress, c.Ct)));
        r.Register("scan.temp", async c =>
        {
            var res = Cache("temp", await _engine.RunAsync("Analyze-TemporaryFiles.ps1", Array.Empty<string>(), c.Progress, c.Ct));
            try { File.WriteAllText(Path.Combine(_dataDir, "last-analysis.json"), res.GetRawText()); } catch (IOException) { }
            return res;
        });
        r.Register("analysis.last", c => Task.FromResult<object?>(File.Exists(Path.Combine(_dataDir, "last-analysis.json")) ? JsonDocument.Parse(File.ReadAllText(Path.Combine(_dataDir, "last-analysis.json"))).RootElement.Clone() : null));
        r.Register("storage.scan", async c => Cache("storage", await _engine.RunAsync("Scan-Storage.ps1", new[] { "-Scope", c.Str("scope")! }, c.Progress, c.Ct)),
            c => c.Str("scope") is "profile" or "drive" ? null : "scope deve ser 'profile' ou 'drive'.");
        r.Register("downloads.large", async c => await _engine.RunAsync("Analyze-TemporaryFiles.ps1", new[] { "-CategoryIds", "downloads-large", "-MaxListed", "200" }, c.Progress, c.Ct));
        r.Register("clean.preview", CleanPreview, ValidateCategories);
        r.Register("clean.execute", CleanExecute, c => ValidateCategories(c) ?? (string.IsNullOrEmpty(c.Str("token")) ? "Pré-visualização obrigatória (token ausente)." : null));
        r.Register("downloads.recycle", RecycleDownloads, c => { var l = c.StrArray("paths"); return l.Count is < 1 or > 100 ? "Informe de 1 a 100 arquivos." : null; });
        r.Register("apps.list", async c => Cache("apps", await _engine.RunAsync("Analyze-Applications.ps1", Array.Empty<string>(), c.Progress, c.Ct)));
        r.Register("apps.uninstall", Uninstall, c => c.Str("id") is { } id && AppIdRx.IsMatch(id) ? null : "Identificador de aplicativo inválido.");
        r.Register("startup.list", async c => Cache("startup", await _engine.RunAsync("Manage-Startup.ps1", new[] { "-Action", "List" }, c.Progress, c.Ct)));
        r.Register("startup.set", SetStartup, c => c.Str("id") is { } id && StartupIdRx.IsMatch(id) ? null : "Identificador de item inválido.");
        r.Register("history.list", c => Task.FromResult<object?>(new { entries = _log.Read((int)(c.Num("limit") ?? 200)) }));
        r.Register("insights.get", c => { EnsureLastLoaded(); return Task.FromResult<object?>(new { insights = InsightsService.Build(_cache), basedOn = _cache.Keys.OrderBy(k => k).ToArray() }); });
        r.Register("history.clear", c =>
        {
            if (!_confirmer.Confirm("Limpar histórico", "Apagar todo o histórico de operações? Esta ação não pode ser desfeita.")) throw new UserDeclinedException();
            _log.Clear(); return Task.FromResult<object?>(new { cleared = true });
        });
        r.Register("app.info", c => Task.FromResult<object?>(new { version = _version, dataDir = _dataDir, os = Environment.OSVersion.VersionString, runtime = Environment.Version.ToString() }));
        r.Register("settings.get", c => Task.FromResult<object?>(_settings.Current));
        r.Register("settings.save", SaveSettings);
        r.Register("app.checkUpdates", CheckUpdates);
        r.Register("ai.getConfig", c => Task.FromResult<object?>(AiConfigView()));
        r.Register("ai.saveConfig", SaveAiConfig);
        r.Register("ai.removeProvider", c => { Require(ProviderNameRx, c.Str("name")); var n = c.Str("name")!; _secrets.Delete(n); _settings.Save(s => { s.Providers.RemoveAll(p => p.Name == n); if (s.ActiveProvider == n) s.ActiveProvider = s.Providers.FirstOrDefault()?.Name ?? ""; }); return Task.FromResult<object?>(AiConfigView()); });
        r.Register("ai.deleteKey", c => { Require(ProviderNameRx, c.Str("name")); _secrets.Delete(c.Str("name")!); return Task.FromResult<object?>(AiConfigView()); });
        r.Register("ai.test", TestAi);
        r.Register("ai.chat", Chat, c => c.Params is { ValueKind: JsonValueKind.Object } p && p.TryGetProperty("messages", out var m) && m.ValueKind == JsonValueKind.Array && m.GetArrayLength() is >= 1 and <= 50 ? null : "messages inválido.");
    }

    // ---------- Utilidades ----------
    private void EnsureLastLoaded()
    {
        var path = Path.Combine(_dataDir, "last-analysis.json");
        if (_cache.ContainsKey("temp") || !File.Exists(path)) return;
        try { _cache["temp"] = JsonDocument.Parse(File.ReadAllText(path)).RootElement.Clone(); } catch (Exception ex) when (ex is JsonException or IOException) { }
    }
    private JsonElement Cache(string key, JsonElement value) { _cache[key] = value; return value; }
    private static void Require(Regex rx, string? v) { if (v == null || !rx.IsMatch(v)) throw new ArgumentException("Parâmetro inválido."); }
    private static string? ValidateCategories(ActionContext c)
    {
        var ids = c.StrArray("categoryIds");
        if (ids.Count is < 1 or > 12) return "Selecione de 1 a 12 categorias.";
        return ids.All(i => CategoryRx.IsMatch(i)) ? (ids.Contains("downloads-large") ? "Arquivos de Downloads nunca são limpos automaticamente." : null) : "Identificador de categoria inválido.";
    }
    private static string Key(IEnumerable<string> ids) => string.Join(",", ids.Distinct().OrderBy(x => x, StringComparer.Ordinal));
    private static string NamesOf(IEnumerable<string> ids) => string.Join(", ", ids.Select(i => CategoryNames.GetValueOrDefault(i, i)));

    // ---------- Limpeza ----------
    private async Task<object?> CleanPreview(ActionContext c)
    {
        var ids = c.StrArray("categoryIds").Distinct().ToList();
        var analysis = await _engine.RunAsync("Analyze-TemporaryFiles.ps1", new[] { "-CategoryIds", string.Join(",", ids), "-IncludeFiles", "-MaxListed", "300" }, c.Progress, c.Ct);
        return new { token = _tokens.Issue("clean.execute", Key(ids)), analysis };
    }

    private async Task<object?> CleanExecute(ActionContext c)
    {
        var ids = c.StrArray("categoryIds").Distinct().ToList();
        if (!_tokens.Consume(c.Str("token"), "clean.execute", Key(ids)))
            throw new EngineException("PREVIEW_REQUIRED", "Faça a pré-visualização novamente antes de limpar (token ausente, usado ou expirado).");
        if (!_confirmer.Confirm("Confirmar limpeza", "Os arquivos das categorias abaixo serão excluídos e não poderão ser restaurados" + (ids.Contains("recycle") ? " (inclui esvaziar a Lixeira)" : "") + ":\n\n" + NamesOf(ids) + "\n\nDeseja continuar?"))
            throw new UserDeclinedException();
        var entry = new HistoryEntry { Type = "Limpeza", Categories = ids.Select(i => CategoryNames.GetValueOrDefault(i, i)).ToList() };
        try
        {
            var res = await _engine.RunAsync("Clean-TemporaryFiles.ps1", new[] { "-CategoryIds", string.Join(",", ids) }, c.Progress, c.Ct);
            entry.FreedBytes = res.TryGetProperty("freedBytes", out var f) && f.TryGetInt64(out var l) ? l : 0;
            entry.Result = "Concluída";
            if (res.TryGetProperty("results", out var rs))
                foreach (var x in rs.EnumerateArray())
                {
                    if (x.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.False) { entry.Result = "Concluída com falhas"; entry.Errors.Add((x.GetProperty("id").GetString() ?? "") + ": " + (x.TryGetProperty("error", out var e) ? e.GetString() : "erro")); }
                    if (x.TryGetProperty("errors", out var es) && es.ValueKind == JsonValueKind.Array) foreach (var m in es.EnumerateArray().Take(3)) entry.Errors.Add(m.GetString() ?? "");
                }
            _log.Append(entry);
            _cache.TryRemove("temp", out _);
            return res;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { entry.Result = "Falhou"; entry.Errors.Add(ex.Message); _log.Append(entry); throw; }
    }

    private Task<object?> RecycleDownloads(ActionContext c)
    {
        var files = c.StrArray("paths").Select(p => PathGuard.EnsureDeletableFile(p, new[] { Downloads })).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        long total = files.Sum(f => new FileInfo(f).Length);
        if (!_confirmer.Confirm("Enviar para a Lixeira", $"{files.Count} arquivo(s) de Downloads serão enviados à Lixeira (você poderá restaurá-los).\nTamanho total: {total / 1048576} MB.\n\nDeseja continuar?"))
            throw new UserDeclinedException();
        var entry = new HistoryEntry { Type = "Downloads → Lixeira", Categories = new() { "Arquivos grandes em Downloads" } };
        int ok = 0;
        foreach (var f in files)
        {
            c.Ct.ThrowIfCancellationRequested();
            try { var size = new FileInfo(f).Length; FileSystem.DeleteFile(f, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin); ok++; entry.FreedBytes += size; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException) { entry.Errors.Add(Path.GetFileName(f) + ": " + ex.Message); }
        }
        entry.Result = ok == files.Count ? "Concluída" : ok == 0 ? "Falhou" : "Concluída com falhas";
        _log.Append(entry);
        return Task.FromResult<object?>(new { moved = ok, failed = files.Count - ok, bytes = entry.FreedBytes, errors = entry.Errors });
    }

    // ---------- Aplicativos ----------
    public static (string Exe, string Args) ParseCommand(string cmd)
    {
        cmd = cmd.Trim();
        string exe, args;
        if (cmd.StartsWith('"')) { var end = cmd.IndexOf('"', 1); if (end < 0) throw new SecurityException("Comando de desinstalação inválido."); exe = cmd[1..end]; args = cmd[(end + 1)..].Trim(); }
        else { var i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); if (i < 0) throw new SecurityException("Comando de desinstalação não reconhecido."); exe = cmd[..(i + 4)]; args = cmd[(i + 4)..].Trim(); }
        if (exe.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase)) exe = Path.Combine(Environment.SystemDirectory, "msiexec.exe");
        if (!Path.IsPathFullyQualified(exe) || exe.StartsWith(@"\\")) throw new SecurityException("O desinstalador precisa ser um caminho local absoluto.");
        if (BlockedLaunchers.Contains(Path.GetFileName(exe))) throw new SecurityException("Este desinstalador usa um interpretador de comandos e foi bloqueado por segurança.");
        return (exe, args);
    }

    private async Task<object?> Uninstall(ActionContext c)
    {
        var id = c.Str("id")!;
        var res = await _engine.RunAsync("Analyze-Applications.ps1", new[] { "-ResolveId", id }, null, c.Ct);
        var app = res.GetProperty("app");
        var name = app.GetProperty("name").GetString() ?? "aplicativo";
        var (exe, args) = ParseCommand(app.GetProperty("uninstallString").GetString() ?? "");
        if (!File.Exists(exe)) throw new EngineException("NO_UNINSTALLER", "O desinstalador não foi encontrado em disco.");
        if (!_confirmer.Confirm("Desinstalar aplicativo", $"O desinstalador oficial de \"{name}\" será aberto e poderá pedir sua confirmação.\n\nDeseja continuar?")) throw new UserDeclinedException();
        Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false });   // sem /quiet: o próprio instalador pergunta ao usuário
        _log.Append(new HistoryEntry { Type = "Desinstalação iniciada", Categories = new() { name }, Result = "Desinstalador aberto" });
        _cache.TryRemove("apps", out _);
        return new { started = true, name };
    }

    // ---------- Inicialização ----------
    private async Task<object?> SetStartup(ActionContext c)
    {
        var id = c.Str("id")!; var enable = c.Bool("enabled");
        var label = id[(id.IndexOf('|') + 1)..];
        if (!_confirmer.Confirm(enable ? "Habilitar item" : "Desabilitar item", $"{(enable ? "Habilitar" : "Desabilitar")} \"{label}\" na inicialização do Windows?\nVocê pode reverter esta alteração a qualquer momento.")) throw new UserDeclinedException();
        var res = await _engine.RunAsync("Manage-Startup.ps1", new[] { "-Action", enable ? "Enable" : "Disable", "-Id", id }, null, c.Ct);
        _log.Append(new HistoryEntry { Type = enable ? "Inicialização: habilitado" : "Inicialização: desabilitado", Categories = new() { label }, Result = "Concluída" });
        _cache.TryRemove("startup", out _);
        return res;
    }

    // ---------- Configurações ----------
    private async Task<object?> SaveSettings(ActionContext c)
    {
        var p = c.Params; if (p is not { ValueKind: JsonValueKind.Object }) throw new ArgumentException("Parâmetros inválidos.");
        var el = p.Value;
        _settings.Save(s =>
        {
            if (el.TryGetProperty("theme", out var t) && t.GetString() is "system" or "light" or "dark") s.Theme = t.GetString()!;
            if (el.TryGetProperty("language", out var l) && l.GetString() == "pt-BR") s.Language = "pt-BR";
            if (el.TryGetProperty("startWithWindows", out var sw) && sw.ValueKind is JsonValueKind.True or JsonValueKind.False) s.StartWithWindows = sw.GetBoolean();
            if (el.TryGetProperty("notifications", out var n) && n.ValueKind is JsonValueKind.True or JsonValueKind.False) s.Notifications = n.GetBoolean();
            if (el.TryGetProperty("checkUpdates", out var cu) && cu.ValueKind is JsonValueKind.True or JsonValueKind.False) s.CheckUpdates = cu.GetBoolean();
            if (el.TryGetProperty("shareContextWithAi", out var sc) && sc.ValueKind is JsonValueKind.True or JsonValueKind.False) s.ShareContextWithAi = sc.GetBoolean();
            if (el.TryGetProperty("aiConsentExternal", out var ac) && ac.ValueKind is JsonValueKind.True or JsonValueKind.False) s.AiConsentExternal = ac.GetBoolean();
            if (el.TryGetProperty("updateFeedUrl", out var u) && u.ValueKind == JsonValueKind.String)
            { var v = u.GetString() ?? ""; if (v == "" || (Uri.TryCreate(v, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)) s.UpdateFeedUrl = v; }
        });
        SettingsService.ApplyStartWithWindows(_settings.Current.StartWithWindows);
        return await Task.FromResult<object?>(_settings.Current);
    }

    private async Task<object?> CheckUpdates(ActionContext c)
    {
        var url = _settings.Current.UpdateFeedUrl;
        if (string.IsNullOrWhiteSpace(url)) return new { status = "not_configured", message = "Nenhum endereço de atualização foi configurado.", current = _version };
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        var body = await http.GetStringAsync(url, c.Ct);
        using var doc = JsonDocument.Parse(body);
        var latest = doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() : null;
        var newer = Version.TryParse(latest, out var lv) && Version.TryParse(_version, out var cv) && lv > cv;
        return new { status = newer ? "update_available" : "up_to_date", latest, current = _version };
    }

    // ---------- IA ----------
    private object AiConfigView() => new
    {
        active = _settings.Current.ActiveProvider,
        providers = _settings.Current.Providers.Select(p => new { p.Type, p.Name, p.Endpoint, p.Model, p.Temperature, p.MaxTokens, hasKey = _secrets.Get(p.Name) != null, isLocal = PrivacyPolicy.IsLocalEndpoint(p.Endpoint) }),
        supportedTypes = new[] { "openai-compatible" }
    };

    private Task<object?> SaveAiConfig(ActionContext c)
    {
        var name = c.Str("name"); Require(ProviderNameRx, name);
        var endpoint = c.Str("endpoint") ?? ""; OpenAiCompatibleProvider.BuildUri(endpoint);   // valida (HTTPS ou loopback)
        var model = (c.Str("model") ?? "").Trim(); if (model.Length is 0 or > 100) throw new ArgumentException("Modelo inválido.");
        var cfg = new ProviderConfig { Name = name!, Endpoint = endpoint.Trim(), Model = model, Temperature = Math.Clamp(c.Num("temperature") ?? 0.3, 0, 2), MaxTokens = (int)Math.Clamp(c.Num("maxTokens") ?? 700, 16, 8000) };
        var key = c.Str("apiKey");
        if (!string.IsNullOrWhiteSpace(key)) _secrets.Set(name!, key.Trim());
        _settings.Save(s => { s.Providers.RemoveAll(p => p.Name == name); s.Providers.Add(cfg); if (c.Bool("makeActive", true) || string.IsNullOrEmpty(s.ActiveProvider)) s.ActiveProvider = name!; });
        return Task.FromResult<object?>(AiConfigView());
    }

    private async Task<object?> TestAi(ActionContext c)
    {
        var name = c.Str("name"); Require(ProviderNameRx, name);
        var cfg = new ProviderConfig { Name = name!, Endpoint = c.Str("endpoint") ?? "", Model = c.Str("model") ?? "" };
        var key = c.Str("apiKey"); if (string.IsNullOrWhiteSpace(key)) key = _secrets.Get(name!);
        return await _factory().Get(cfg.Type).TestAsync(cfg, key, c.Ct);
    }

    private ProviderFactory? _providerFactory;
    public void UseProviders(ProviderFactory f) => _providerFactory = f;
    private ProviderFactory _factory() => _providerFactory ?? throw new InvalidOperationException("Provedores não inicializados.");

    private async Task<object?> Chat(ActionContext c)
    {
        var s = _settings.Current;
        var cfg = s.Providers.FirstOrDefault(p => p.Name == s.ActiveProvider);
        if (cfg == null) throw new EngineException("AI_NOT_CONFIGURED", "Nenhum provedor de IA configurado. Abra Configurações → Assistente de IA.");
        var local = PrivacyPolicy.IsLocalEndpoint(cfg.Endpoint);
        if (!local && !s.AiConsentExternal) throw new EngineException("AI_CONSENT_REQUIRED", "O provedor configurado é externo. Autorize o envio de dados para ele em Configurações → Privacidade.");
        var msgs = new List<ChatMessage>();
        foreach (var m in c.Params!.Value.GetProperty("messages").EnumerateArray())
            msgs.Add(new ChatMessage(m.TryGetProperty("role", out var r) ? r.GetString() ?? "" : "", m.TryGetProperty("content", out var t) ? t.GetString() ?? "" : ""));
        string? ctx = null;
        if (c.Bool("includeContext") && s.ShareContextWithAi)
            ctx = ContextBuilder.Build(_cache, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var reply = await _assistant.ChatAsync(cfg, _secrets.Get(cfg.Name), msgs, ctx, c.Ct);
        return new { text = reply.Text, suggestedActions = reply.SuggestedActions, contextShared = ctx != null, provider = cfg.Name, external = !local };
    }
}


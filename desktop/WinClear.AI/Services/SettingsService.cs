using System.Text.Json;
using WinClear.AI.Models;

namespace WinClear.AI.Services;

/// <summary>Configurações em settings.json. Não contém segredos: a API Key fica no Credential Manager.</summary>
public sealed class SettingsService
{
    private readonly string _path;
    private readonly object _lock = new();
    private AppSettings _current;

    public SettingsService(string directory)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "settings.json");
        _current = Load();
    }

    public AppSettings Current { get { lock (_lock) return _current; } }

    private AppSettings Load()
    {
        try { if (File.Exists(_path)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), Json.Options) ?? new(); }
        catch (Exception ex) when (ex is JsonException or IOException) { }
        return new AppSettings();
    }

    public void Save(Action<AppSettings> mutate)
    {
        lock (_lock)
        {
            mutate(_current);
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_current, new JsonSerializerOptions(Json.Options) { WriteIndented = true }));
            File.Move(tmp, _path, true);
        }
    }

    public static void ApplyStartWithWindows(bool enabled)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
        if (key == null) return;
        if (enabled) key.SetValue("WinClearAI", "\"" + Environment.ProcessPath + "\" --minimized");
        else key.DeleteValue("WinClearAI", false);
    }
}

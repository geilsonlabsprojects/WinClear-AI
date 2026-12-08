using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using WinClear.AiCore.Providers;
using WinClear.AiCore.Services;
using WinClear.AI.Security;
using WinClear.AI.Services;

namespace WinClear.AI.WebView;

/// <summary>Confirmação nativa (fora do WebView): JavaScript e IA não conseguem respondê-la.</summary>
public sealed class WinFormsConfirmer : IConfirmer
{
    private readonly Form _owner;
    public WinFormsConfirmer(Form owner) { _owner = owner; }
    public bool Confirm(string title, string message) =>
        (bool)_owner.Invoke(() => MessageBox.Show(_owner, message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes);
}

public sealed class MainForm : Form
{
    private const string Host = "winclear.local";
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private Bridge? _bridge;
    private OperationLog? _log;
    private readonly CancellationTokenSource _appCts = new();

    public MainForm()
    {
        Text = "WinClear AI";
        MinimumSize = new Size(1000, 660);
        Size = new Size(1240, 780);
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(_web);
        Load += async (_, _) => await InitAsync();
        FormClosing += (_, _) => _appCts.Cancel();
    }

    private async Task InitAsync()
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinClear AI");
        Directory.CreateDirectory(dataDir);
        _log = new OperationLog(dataDir);
        try
        {
            var baseDir = AppContext.BaseDirectory;
            var settings = new SettingsService(dataDir);
            var secrets = new CredentialStore();
            var http = new HttpClient();
            var factory = new ProviderFactory(new IAiProvider[] { new OpenAiCompatibleProvider(http) });
            var actions = new AppActions(new EngineRunner(Path.Combine(baseDir, "engine")), settings, _log, new ConfirmationStore(),
                new WinFormsConfirmer(this), secrets, new AssistantService(factory), dataDir, "1.0.0");
            actions.UseProviders(factory);
            var registry = new ActionRegistry(_log);
            actions.RegisterAll(registry);
            _bridge = new Bridge(registry);

            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(dataDir, "webview"));
            await _web.EnsureCoreWebView2Async(env);
            var core = _web.CoreWebView2;
#if DEBUG
            core.Settings.AreDevToolsEnabled = true;
#else
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
#endif
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = false;
            core.SetVirtualHostNameToFolderMapping(Host, Path.Combine(baseDir, "interface"), CoreWebView2HostResourceAccessKind.DenyCors);
            core.NavigationStarting += (_, e) => { if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) || !u.Host.Equals(Host, StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.WebMessageReceived += OnMessage;
            core.Navigate($"https://{Host}/index.html");
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this, "O WebView2 Runtime não está instalado.\nBaixe em https://developer.microsoft.com/microsoft-edge/webview2/ e abra o WinClear AI novamente.", "WinClear AI", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
        catch (Exception ex)
        {
            _log.Error("Falha ao iniciar: " + ex);
            MessageBox.Show(this, "Falha ao iniciar o aplicativo:\n" + ex.Message, "WinClear AI", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // só aceita mensagens da página local do aplicativo
        if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var src) || !src.Host.Equals(Host, StringComparison.OrdinalIgnoreCase) || _bridge == null) return;
        string json;
        try { json = e.WebMessageAsJson; } catch { return; }
        _ = Task.Run(() => _bridge.HandleAsync(json, Post, _appCts.Token));
    }

    private void Post(string json)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(() => { if (_web.CoreWebView2 != null) _web.CoreWebView2.PostWebMessageAsJson(json); }); } catch (InvalidOperationException) { }
    }
}

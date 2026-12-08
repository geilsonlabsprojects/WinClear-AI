using WinClear.AI.WebView;

namespace WinClear.AI;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(true, @"Local\WinClearAI.SingleInstance", out var first);
        if (!first) return;                         // já existe uma instância aberta
        ApplicationConfiguration.Initialize();
        Application.ThreadException += (_, e) => MessageBox.Show(e.Exception.Message, "WinClear AI", MessageBoxButtons.OK, MessageBoxIcon.Error);
        Application.Run(new MainForm());
        // Observação: o aplicativo roda com privilégios normais. Nunca se eleva automaticamente.
    }
}

using System.Security;

namespace WinClear.AI.Security;

/// <summary>Validação de caminhos: bloqueia traversal, UNC, fluxos alternativos, links e áreas protegidas do Windows.</summary>
public static class PathGuard
{
    public static string Normalize(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new SecurityException("Caminho vazio.");
        if (path.Contains('\0')) throw new SecurityException("Caminho inválido.");
        if (path.StartsWith(@"\\", StringComparison.Ordinal)) throw new SecurityException("Caminhos de rede ou de dispositivo não são permitidos.");
        if (!Path.IsPathFullyQualified(path)) throw new SecurityException("O caminho precisa ser absoluto.");
        foreach (var seg in path.Split('\\', '/')) if (seg == "..") throw new SecurityException("Navegação para pastas superiores (..) não é permitida.");
        var full = Path.GetFullPath(path);
        if (full.IndexOf(':', 2) >= 0) throw new SecurityException("Fluxos alternativos de dados não são permitidos.");
        return full.Length > 3 ? full.TrimEnd('\\', '/') : full;
    }

    public static bool IsUnder(string path, string root)
    {
        var r = root.TrimEnd('\\', '/');
        return path.Equals(r, StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(r + "/", StringComparison.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> ProtectedTrees()
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var sys = Path.GetPathRoot(win) ?? @"C:\";
        foreach (var s in new[] { "System32", "SysWOW64", "WinSxS", "servicing", "Boot", "Fonts", "INF" }) yield return Path.Combine(win, s);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows Defender");
        yield return Path.Combine(sys, "Recovery");
        yield return Path.Combine(sys, "System Volume Information");
    }

    private static IEnumerable<string> ProtectedExact()
    {
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        yield return Path.GetPathRoot(win) ?? @"C:\";
        yield return win;
        yield return home;
        foreach (var s in new[] { "Documents", "Desktop", "Pictures", "Videos", "Music", "Downloads", "OneDrive" }) yield return Path.Combine(home, s);
    }

    public static bool IsProtected(string normalizedPath)
    {
        foreach (var t in ProtectedTrees()) if (!string.IsNullOrEmpty(t) && IsUnder(normalizedPath, t)) return true;
        foreach (var e in ProtectedExact()) if (!string.IsNullOrEmpty(e) && normalizedPath.TrimEnd('\\', '/').Equals(e.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Valida que o alvo é um arquivo real, estritamente dentro de uma raiz permitida, sem links e fora das áreas protegidas.</summary>
    public static string EnsureDeletableFile(string path, IEnumerable<string> allowedRoots)
    {
        var full = Normalize(path);
        if (IsProtected(full)) throw new SecurityException("Caminho protegido: operação bloqueada.");
        string? root = allowedRoots.Select(Normalize).FirstOrDefault(r => IsUnder(full, r) && !full.Equals(r, StringComparison.OrdinalIgnoreCase));
        if (root == null) throw new SecurityException("O arquivo está fora das pastas permitidas para esta operação.");
        var info = new FileInfo(full);
        if (!info.Exists) throw new FileNotFoundException("Arquivo não encontrado.", full);
        // nenhum componente entre a raiz e o arquivo pode ser link/junção
        for (FileSystemInfo? cur = info; cur != null && !cur.FullName.TrimEnd('\\').Equals(root, StringComparison.OrdinalIgnoreCase); cur = (cur as FileInfo)?.Directory ?? (cur as DirectoryInfo)?.Parent)
            if (cur.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new SecurityException("Links simbólicos e junções não são permitidos.");
        return full;
    }
}

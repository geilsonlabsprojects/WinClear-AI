using System.Runtime.InteropServices;
using System.Text;
using WinClear.AiCore.Providers;

namespace WinClear.AI.Security;

/// <summary>Guarda segredos (API Keys) no Windows Credential Manager. Nunca em arquivos, código ou logs.</summary>
public sealed class CredentialStore : ISecretStore
{
    private const string Prefix = "WinClearAI/provider/";
    private const uint TypeGeneric = 1, PersistLocalMachine = 2;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CREDENTIAL
    {
        public uint Flags; public uint Type; public string TargetName; public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint CredentialBlobSize; public IntPtr CredentialBlob; public uint Persist;
        public uint AttributeCount; public IntPtr Attributes; public string? TargetAlias; public string? UserName;
    }
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CredWrite(ref CREDENTIAL c, uint flags);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CredRead(string target, uint type, uint flags, out IntPtr cred);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool CredDelete(string target, uint type, uint flags);
    [DllImport("advapi32.dll")] private static extern void CredFree(IntPtr buffer);

    private static string Target(string name) => Prefix + name;

    public void Set(string name, string secret)
    {
        var bytes = Encoding.Unicode.GetBytes(secret);
        var blob = Marshal.AllocHGlobal(bytes.Length);
        try
        {
            Marshal.Copy(bytes, 0, blob, bytes.Length);
            var c = new CREDENTIAL { Type = TypeGeneric, TargetName = Target(name), CredentialBlobSize = (uint)bytes.Length, CredentialBlob = blob, Persist = PersistLocalMachine, UserName = "WinClear AI" };
            if (!CredWrite(ref c, 0)) throw new InvalidOperationException("Não foi possível gravar no Gerenciador de Credenciais (erro " + Marshal.GetLastWin32Error() + ").");
        }
        finally { Array.Clear(bytes); Marshal.FreeHGlobal(blob); }
    }

    public string? Get(string name)
    {
        if (!CredRead(Target(name), TypeGeneric, 0, out var ptr)) return null;
        try
        {
            var c = Marshal.PtrToStructure<CREDENTIAL>(ptr);
            if (c.CredentialBlob == IntPtr.Zero || c.CredentialBlobSize == 0) return null;
            var bytes = new byte[c.CredentialBlobSize];
            Marshal.Copy(c.CredentialBlob, bytes, 0, bytes.Length);
            return Encoding.Unicode.GetString(bytes);
        }
        finally { CredFree(ptr); }
    }

    public void Delete(string name) => CredDelete(Target(name), TypeGeneric, 0);
}

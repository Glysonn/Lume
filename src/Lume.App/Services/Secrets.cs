using System.Security.Cryptography;
using System.Text;

namespace Lume.App.Services;

/// <summary>Senha cifrada pelo Windows: só o mesmo usuário, neste computador, consegue ler.</summary>
public static class Secrets
{
    public static bool Available => OperatingSystem.IsWindows();

    public static string? Protect(string text) => OperatingSystem.IsWindows()
        ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser))
        : null;

    public static string? Unprotect(string? secret)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrEmpty(secret)) return null;
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(secret), null, DataProtectionScope.CurrentUser)); }
        catch (Exception ex) when (ex is CryptographicException or FormatException) { return null; }
    }
}

using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Noru.Core.Abstractions;

namespace Noru.Infrastructure.Security;

/// <summary>DPAPI, current-user scope. Values cannot be decrypted by other Windows users or on other machines.</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("NORU-GAME-HUB/secrets/v1");

    public byte[] Protect(string plainText)
    {
        ArgumentNullException.ThrowIfNull(plainText);
        return ProtectedData.Protect(Encoding.UTF8.GetBytes(plainText), Entropy, DataProtectionScope.CurrentUser);
    }

    public string Unprotect(byte[] protectedValue)
    {
        ArgumentNullException.ThrowIfNull(protectedValue);
        return Encoding.UTF8.GetString(ProtectedData.Unprotect(protectedValue, Entropy, DataProtectionScope.CurrentUser));
    }
}

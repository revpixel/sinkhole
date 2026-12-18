using System.Security.Cryptography;
using Sinkhole.Core;

namespace Sinkhole.App;

/// <summary>Windows' own data protection, tied to the signed-in user.</summary>
internal sealed class Dpapi : ISecretProtector
{
    public byte[] Protect(byte[] secret, byte[] purpose) => ProtectedData.Protect(secret, purpose, DataProtectionScope.CurrentUser);
    public byte[] Unprotect(byte[] data, byte[] purpose) => ProtectedData.Unprotect(data, purpose, DataProtectionScope.CurrentUser);
}
